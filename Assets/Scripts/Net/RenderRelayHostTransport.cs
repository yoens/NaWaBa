using System;
using System.Collections.Generic;
using UnityEngine;

// Host side of the Render relay (the spec's RenderRelayTransport, host half): game messages ride
// on the host's existing server connection (RemoteInputGateway, game_msg). Gateway events already
// arrive on the main thread; they are passed on during Tick so all transports behave alike.
public sealed class RenderRelayHostTransport : IGameTransport
{
    private readonly RemoteInputGateway gateway;
    private readonly GameStateOutbox outbox = new GameStateOutbox();
    private readonly Queue<Action> inbox = new Queue<Action>();
    private readonly HashSet<string> peers = new HashSet<string>();

    public RenderRelayHostTransport(RemoteInputGateway gateway)
    {
        this.gateway = gateway ?? throw new ArgumentNullException(nameof(gateway));
        gateway.PlayerJoined += OnPlayerJoined;
        gateway.PlayerLeft += OnPlayerLeft;
        gateway.GameMessageReceived += OnGameMessage;
    }

    public bool IsHost => true;
    public string LocalPeerId => "host";
    public bool IsOpen => gateway != null && gateway.IsConnected;
    public event Action<string> PeerConnected;
    public event Action<string, string> PeerDisconnected;
    public event Action<string, string> MessageReceived;
    // The host never "leaves" its own room: nothing to raise.
    public event Action<string> Closed { add { } remove { } }

    public void Dispose()
    {
        gateway.PlayerJoined -= OnPlayerJoined;
        gateway.PlayerLeft -= OnPlayerLeft;
        gateway.GameMessageReceived -= OnGameMessage;
        outbox.Clear();
        inbox.Clear();
        peers.Clear();
    }

    private void OnPlayerJoined(string playerId, string nickname, string gameBuild) =>
        inbox.Enqueue(() => { if (peers.Add(playerId)) PeerConnected?.Invoke(playerId); });

    private void OnPlayerLeft(string playerId, string reason) =>
        inbox.Enqueue(() => { if (peers.Remove(playerId)) PeerDisconnected?.Invoke(playerId, reason); });

    private void OnGameMessage(string from, string cls, string payload) =>
        inbox.Enqueue(() => { if (peers.Contains(from)) MessageReceived?.Invoke(from, payload); });

    public void Send(string toPeerId, string json, MessageClass cls, string stream = null) =>
        Post(toPeerId, json, cls, stream);

    public void Broadcast(string json, MessageClass cls, string stream = null) =>
        Post("players", json, cls, stream);

    private void Post(string to, string json, MessageClass cls, string stream)
    {
        if (string.IsNullOrEmpty(json)) return;
        if (cls == MessageClass.State) { outbox.Put(to, stream, json); return; }
        bool anyone = to == "players" ? peers.Count > 0 : peers.Contains(to);
        if (!anyone) return;
        if (!gateway.SendGameMessage(to, "reliable", json))
            Debug.LogWarning($"[NaWaBa Game] reliable message to {to} was not sent (connection down or too large).");
    }

    public void Disconnect(string peerId, string reason) => gateway.RemovePlayer(peerId, reason);

    public void Tick()
    {
        // Events first (a join before its first message), then this frame's newest state.
        for (int i = inbox.Count; i > 0 && inbox.Count > 0; i--) inbox.Dequeue()();
        if (!IsOpen)
        {
            outbox.Clear();
            return;
        }
        outbox.Flush((to, json) => (to == "players" && peers.Count == 0) || gateway.SendGameMessage(to, "state", json));
    }
}
