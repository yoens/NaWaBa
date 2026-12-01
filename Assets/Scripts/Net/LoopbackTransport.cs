using System;
using System.Collections.Generic;

// In-process transport for tests and debugging (§3.1): one host and any number of players in the
// same program. Messages are delivered on the receiver's Tick, optionally after a delay (seconds)
// to imitate a slow network; state still keeps only the newest message per stream.
public sealed class LoopbackHub
{
    internal struct Packet { public string from; public string json; public double at; }

    public double Delay { get; set; }
    public Func<double> Clock { get; set; } = () => UnityEngine.Time.realtimeSinceStartupAsDouble;

    internal readonly Dictionary<string, LoopbackTransport> endpoints = new Dictionary<string, LoopbackTransport>();
    private int nextPlayer;

    public LoopbackTransport Host { get; }

    public LoopbackHub()
    {
        Host = new LoopbackTransport(this, "host");
        endpoints["host"] = Host;
    }

    // A player joins: both sides see PeerConnected on their next Tick.
    public LoopbackTransport Join()
    {
        string id = $"00000000-0000-4000-8000-{++nextPlayer:000000000000}";
        var player = new LoopbackTransport(this, id);
        endpoints[id] = player;
        Host.Notify(() => Host.RaiseConnected(id));
        player.Notify(() => player.RaiseConnected("host"));
        return player;
    }

    internal void Leave(string id, string reason)
    {
        if (id == "host" || !endpoints.Remove(id, out LoopbackTransport player)) return;
        Host.Notify(() => Host.RaiseDisconnected(id, reason));
        player.Notify(() => { player.RaiseDisconnected("host", reason); player.RaiseClosed(reason); });
    }

    internal void Deliver(string from, string to, string json)
    {
        if (endpoints.TryGetValue(to, out LoopbackTransport target))
            target.Receive(new Packet { from = from, json = json, at = Clock() + Delay });
    }
}

public sealed class LoopbackTransport : IGameTransport
{
    private readonly LoopbackHub hub;
    private readonly GameStateOutbox outbox = new GameStateOutbox();
    private readonly Queue<LoopbackHub.Packet> inbox = new Queue<LoopbackHub.Packet>();
    private readonly Queue<Action> notices = new Queue<Action>();
    private bool closed;

    internal LoopbackTransport(LoopbackHub hub, string id)
    {
        this.hub = hub;
        LocalPeerId = id;
    }

    public bool IsHost => LocalPeerId == "host";
    public string LocalPeerId { get; }
    public bool IsOpen => !closed;
    public event Action<string> PeerConnected;
    public event Action<string, string> PeerDisconnected;
    public event Action<string, string> MessageReceived;
    public event Action<string> Closed;

    internal void Notify(Action action) => notices.Enqueue(action);
    internal void Receive(LoopbackHub.Packet packet) => inbox.Enqueue(packet);
    internal void RaiseConnected(string peer) => PeerConnected?.Invoke(peer);
    internal void RaiseDisconnected(string peer, string reason) => PeerDisconnected?.Invoke(peer, reason);
    internal void RaiseClosed(string reason) { closed = true; Closed?.Invoke(reason); }

    public void Send(string toPeerId, string json, MessageClass cls, string stream = null)
    {
        if (closed || string.IsNullOrEmpty(json)) return;
        if (!IsHost && toPeerId != "host") return;   // players only talk to the host
        if (cls == MessageClass.State) outbox.Put(toPeerId, stream, json);
        else Deliver(toPeerId, json);
    }

    public void Broadcast(string json, MessageClass cls, string stream = null)
    {
        if (!IsHost) throw new InvalidOperationException("Only the host broadcasts.");
        Send("players", json, cls, stream);
    }

    public void Disconnect(string peerId, string reason) => hub.Leave(IsHost ? peerId : LocalPeerId, reason);

    public void Tick()
    {
        while (notices.Count > 0) notices.Dequeue()();
        outbox.Flush((to, json) => { Deliver(to, json); return true; });
        double now = hub.Clock();
        while (inbox.Count > 0 && inbox.Peek().at <= now)
        {
            LoopbackHub.Packet packet = inbox.Dequeue();
            if (!closed) MessageReceived?.Invoke(packet.from, packet.json);
        }
    }

    private void Deliver(string to, string json)
    {
        if (to != "players") { hub.Deliver(LocalPeerId, to, json); return; }
        foreach (string id in new List<string>(hub.endpoints.Keys))
            if (id != "host") hub.Deliver(LocalPeerId, id, json);
    }
}
