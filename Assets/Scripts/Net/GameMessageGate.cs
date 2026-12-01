using System.Collections.Generic;

// The receiving side's ordering checks (NAWABA_SPEC_GameMultiplayer_v2 §3.2):
// - a message from an older run / scene load / handover than the current one is dropped, so a late
//   packet of the previous runner never overwrites the new one;
// - state: per sender and stream, seq must grow (only the newest counts);
// - events: each eventId is applied once.
// The current numbers are set by whoever owns them (the host's session; a player from load_stage etc.).
public sealed class GameMessageGate
{
    public string RunId { get; private set; } = "";
    public int StageEpoch { get; private set; }
    public int AuthorityEpoch { get; private set; }
    public long LastEventId { get; private set; }

    private readonly Dictionary<string, long> lastStateSeq = new Dictionary<string, long>();

    public void SetRun(string runId)
    {
        if (RunId == runId) return;
        RunId = runId ?? "";
        StageEpoch = 0;
        AuthorityEpoch = 0;
        LastEventId = 0;
        lastStateSeq.Clear();
    }

    public void SetStageEpoch(int epoch)
    {
        if (epoch == StageEpoch) return;
        StageEpoch = epoch;
        lastStateSeq.Clear();
    }

    public void SetAuthorityEpoch(int epoch)
    {
        if (epoch == AuthorityEpoch) return;
        AuthorityEpoch = epoch;
        lastStateSeq.Clear();
    }

    // Only messages that carry run / stage numbers are checked against them (join messages
    // like hello / welcome come before any run exists).
    public bool Current(GameMessage m) =>
        m != null && m.v == GameProtocol.Version && m.runId == RunId &&
        m.stageEpoch == StageEpoch && m.authorityEpoch == AuthorityEpoch;

    // A newer stage or handover than ours (the sender is ahead: e.g. load_stage is about to arrive).
    public bool Newer(GameMessage m) =>
        m != null && m.runId == RunId &&
        (m.stageEpoch > StageEpoch || (m.stageEpoch == StageEpoch && m.authorityEpoch > AuthorityEpoch));

    public bool AcceptState(string from, string stream, GameMessage m)
    {
        if (!Current(m)) return false;
        string key = from + "/" + (stream ?? m.t);
        if (lastStateSeq.TryGetValue(key, out long last) && m.seq <= last) return false;
        lastStateSeq[key] = m.seq;
        return true;
    }

    // Events are numbered by the host; applying the same one twice must never happen.
    public bool AcceptEvent(GameMessage m)
    {
        if (m == null || m.runId != RunId || m.eventId <= LastEventId) return false;
        LastEventId = m.eventId;
        return true;
    }

    // After a snapshot: events up to this number are already in it.
    public void SetLastEventId(long id) { if (id > LastEventId) LastEventId = id; }
}
