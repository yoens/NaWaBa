using System.Collections.Generic;

// The host's list of game players (NAWABA_SPEC_GameMultiplayer_v2 §4.2): who is connected, who
// passed the build check, and which scene load each one has finished.
public sealed class GamePeerRegistry
{
    public sealed class Peer
    {
        public string id;
        public string nickname = "";
        public string gameBuild = "";
        public bool accepted;          // hello checked, welcome sent
        public int loadedEpoch = -1;   // last stage_loaded
        public string loadedScene = "";
    }

    private readonly Dictionary<string, Peer> peers = new Dictionary<string, Peer>();

    public IEnumerable<Peer> All => peers.Values;
    public int Count => peers.Count;

    public Peer Add(string id)
    {
        if (!peers.TryGetValue(id, out Peer peer)) peers[id] = peer = new Peer { id = id };
        return peer;
    }

    public bool Remove(string id) => peers.Remove(id);

    public Peer Get(string id) => id != null && peers.TryGetValue(id, out Peer peer) ? peer : null;

    public void Clear() => peers.Clear();

    // Everyone accepted has finished loading this scene load.
    public bool AllLoaded(int stageEpoch)
    {
        foreach (Peer peer in peers.Values)
            if (peer.accepted && peer.loadedEpoch != stageEpoch) return false;
        return true;
    }
}
