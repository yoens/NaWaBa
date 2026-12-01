using System;
using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

// Player side of the Render relay: the player's own connection to /player (protocol 10).
// player_hello (room code, nickname, game build) -> player_welcome; then game_msg to/from the host.
// The socket runs on a worker task; everything reaches the game in Tick (main thread).
public sealed class RenderRelayClientTransport : IGameTransport
{
    public const int ServerProtocol = 10;
    private const int MaxIncoming = 4096;
    private const int MaxOutgoing = 256;
    private const int StateBacklog = 48;

    public enum Phase { Connecting, Joined, Failed, Closed }

    [Serializable]
    private class ServerMessage
    {
        public int protocolVersion;
        public string type;
        public string roomId;
        public string playerId;
        public string reason;
        public string from;
        public string cls;
        public string payload;
    }

    [Serializable]
    private class HelloMessage
    {
        public string type = "player_hello";
        public int protocolVersion = ServerProtocol;
        public string roomCode;
        public string nickname;
        public string gameBuild;
    }

    [Serializable]
    private class RelayMessage
    {
        public string type = "game_msg";
        public int protocolVersion = ServerProtocol;
        public string roomId;
        public string to = "host";
        public string cls;
        public string payload;
    }

    private readonly ConcurrentQueue<string> incoming = new ConcurrentQueue<string>();
    private readonly ConcurrentQueue<string> outgoing = new ConcurrentQueue<string>();
    private readonly SemaphoreSlim sendSignal = new SemaphoreSlim(0);
    private readonly CancellationTokenSource cancellation = new CancellationTokenSource();
    private readonly GameStateOutbox outbox = new GameStateOutbox();
    private volatile bool socketFinished;
    private volatile string socketError = "";
    private string roomId = "";

    public Phase State { get; private set; } = Phase.Connecting;
    // join_failed / removed / close reason, for the join screen (no_room, room_full, build_mismatch …).
    public string FailReason { get; private set; } = "";
    public string PlayerId { get; private set; } = "";

    public bool IsHost => false;
    public string LocalPeerId => PlayerId;
    public bool IsOpen => State == Phase.Joined;
    public event Action<string> PeerConnected;
    public event Action<string, string> PeerDisconnected;
    public event Action<string, string> MessageReceived;
    public event Action<string> Closed;

    public RenderRelayClientTransport(Uri address, string roomCode, string nickname)
    {
        string hello = JsonUtility.ToJson(new HelloMessage {
            roomCode = (roomCode ?? "").Trim().ToUpperInvariant(),
            nickname = (nickname ?? "").Trim(),
            gameBuild = GameProtocol.GameBuild
        });
        Task.Run(() => RunAsync(address, hello, cancellation.Token));
    }

    public void Send(string toPeerId, string json, MessageClass cls, string stream = null)
    {
        if (toPeerId != "host" || string.IsNullOrEmpty(json) || State != Phase.Joined) return;
        if (cls == MessageClass.State) { outbox.Put("host", stream, json); return; }
        Enqueue("reliable", json);
    }

    public void Broadcast(string json, MessageClass cls, string stream = null) =>
        throw new InvalidOperationException("Only the host broadcasts.");

    public void Disconnect(string peerId, string reason) => Finish(Phase.Closed, "left");

    public void Tick()
    {
        for (int i = 0; i < 512 && incoming.TryDequeue(out string json); i++)
        {
            if (State == Phase.Failed || State == Phase.Closed) break;
            Handle(json);
        }
        if (State == Phase.Joined)
            outbox.Flush((to, json) => outgoing.Count < StateBacklog && Enqueue("state", json));
        else outbox.Clear();
        if (socketFinished && (State == Phase.Connecting || State == Phase.Joined))
            Finish(State == Phase.Connecting ? Phase.Failed : Phase.Closed,
                string.IsNullOrEmpty(FailReason) ? (string.IsNullOrEmpty(socketError) ? "connection_lost" : socketError) : FailReason);
    }

    private void Handle(string json)
    {
        ServerMessage message;
        try { message = JsonUtility.FromJson<ServerMessage>(json); }
        catch (ArgumentException) { message = null; }
        if (message == null || message.protocolVersion != ServerProtocol)
        {
            Finish(Phase.Failed, "protocol_mismatch");
            return;
        }
        switch (message.type)
        {
            case "join_failed":
                FailReason = Short(message.reason);
                break;   // the server closes the socket next
            case "player_welcome":
                if (State != Phase.Connecting || string.IsNullOrEmpty(message.playerId)) return;
                PlayerId = message.playerId;
                roomId = message.roomId ?? "";
                State = Phase.Joined;
                PeerConnected?.Invoke("host");
                break;
            case "game_msg":
                if (State == Phase.Joined && message.from == "host" && !string.IsNullOrEmpty(message.payload))
                    MessageReceived?.Invoke("host", message.payload);
                break;
            case "removed":
                FailReason = Short(message.reason);
                break;
            case "room_closed":
                FailReason = "room_closed";
                break;
        }
    }

    private bool Enqueue(string cls, string payload)
    {
        if (outgoing.Count >= MaxOutgoing)
        {
            // Never drop reliable data silently: the link is too slow, so leave.
            Finish(Phase.Closed, "slow_link");
            return false;
        }
        outgoing.Enqueue(JsonUtility.ToJson(new RelayMessage { roomId = roomId, cls = cls, payload = payload }));
        sendSignal.Release();
        return true;
    }

    private void Finish(Phase phase, string reason)
    {
        if (State == Phase.Failed || State == Phase.Closed) return;
        bool wasJoined = State == Phase.Joined;
        State = phase;
        if (string.IsNullOrEmpty(FailReason)) FailReason = reason;
        cancellation.Cancel();
        outbox.Clear();
        if (wasJoined) PeerDisconnected?.Invoke("host", FailReason);
        Closed?.Invoke(FailReason);
    }

    private static string Short(string text) =>
        string.IsNullOrEmpty(text) ? "" : text.Length > 40 ? text.Substring(0, 40) : text;

    // ---------- worker ----------

    private async Task RunAsync(Uri address, string hello, CancellationToken token)
    {
        try
        {
            using (var socket = new ClientWebSocket())
            using (var linked = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                linked.CancelAfter(TimeSpan.FromSeconds(20));
                await socket.ConnectAsync(address, linked.Token).ConfigureAwait(false);
                linked.CancelAfter(Timeout.Infinite);
                byte[] first = Encoding.UTF8.GetBytes(hello);
                await socket.SendAsync(new ArraySegment<byte>(first), WebSocketMessageType.Text, true, linked.Token)
                    .ConfigureAwait(false);
                Task receive = ReceiveAsync(socket, linked.Token);
                Task send = SendAsync(socket, linked.Token);
                await Task.WhenAny(receive, send).ConfigureAwait(false);
                linked.Cancel();
                if (socket.State == WebSocketState.Open)
                {
                    try
                    {
                        using (var closing = new CancellationTokenSource(TimeSpan.FromSeconds(1)))
                            await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "left", closing.Token)
                                .ConfigureAwait(false);
                    }
                    catch (Exception) { socket.Abort(); }
                }
                else socket.Abort();
                try { await Task.WhenAll(receive, send).ConfigureAwait(false); }
                catch (Exception) { }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error) { if (string.IsNullOrEmpty(socketError)) socketError = "connect_failed: " + error.Message; }
        finally { socketFinished = true; }
    }

    private async Task ReceiveAsync(ClientWebSocket socket, CancellationToken token)
    {
        byte[] buffer = new byte[65536];
        while (!token.IsCancellationRequested)
        {
            int length = 0;
            WebSocketReceiveResult result;
            do
            {
                if (length >= buffer.Length) throw new InvalidOperationException("Message too large.");
                result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer, length, buffer.Length - length), token)
                    .ConfigureAwait(false);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    socketError = string.IsNullOrEmpty(result.CloseStatusDescription) ? "closed" : result.CloseStatusDescription;
                    return;
                }
                if (result.MessageType != WebSocketMessageType.Text) throw new InvalidOperationException("Text only.");
                length += result.Count;
            } while (!result.EndOfMessage);
            if (incoming.Count >= MaxIncoming) { socketError = "incoming_overflow"; return; }
            incoming.Enqueue(Encoding.UTF8.GetString(buffer, 0, length));
        }
    }

    private async Task SendAsync(ClientWebSocket socket, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            await sendSignal.WaitAsync(token).ConfigureAwait(false);
            if (!outgoing.TryDequeue(out string json)) continue;
            byte[] bytes = Encoding.UTF8.GetBytes(json);
            await socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, token)
                .ConfigureAwait(false);
        }
    }
}
