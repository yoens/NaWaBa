using System;

// NAWABA_SPEC_GameMultiplayer_v2 §3.1 / §3.3. Game code talks to other game PCs only through this,
// so the Render relay (now) can later be replaced by Steam networking without touching game logic.
//   State:    may be lost; only the newest message of a stream is kept while waiting to be sent.
//   Reliable: never dropped and sent in order (an overloaded link is closed instead).
public enum MessageClass { State, Reliable }

public interface IGameTransport
{
    bool IsHost { get; }
    string LocalPeerId { get; }                         // the host is "host"
    bool IsOpen { get; }
    event Action<string> PeerConnected;                 // host: a player joined; player: joined the host
    event Action<string, string> PeerDisconnected;      // (peerId, reason)
    event Action<string, string> MessageReceived;       // (fromPeerId, json), main thread only (in Tick)
    event Action<string> Closed;                        // player: room closed / connection lost (reason)
    void Send(string toPeerId, string json, MessageClass cls, string stream = null);
    void Broadcast(string json, MessageClass cls, string stream = null);   // host only
    // Host: turn a player away (reason: build_mismatch / removed). Player: leave.
    void Disconnect(string peerId, string reason);
    void Tick();                                        // main thread, once per frame
}
