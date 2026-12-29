using System;
using System.Collections.Generic;
using UnityEngine;

// Stage sounds decided by the host's rules (checkpoint, fail, handoff, puzzle devices ...). The rules
// are off on game players' PCs, so these sounds go to them too: call StageSound instead of
// NaWaBaAudio from code that runs on the host only. Do NOT use it for things that also move on a
// game player's PC and already sound there (traps, water wheels, chests, buttons, *VisualSync).
// The host sends them in small reliable batches (GameHostTurns -> GameSoundCue).
//
// Predict...: on the runner's own PC, a press whose result is known at once is heard without the
// round trip; the host's copy of the same sound, arriving a moment later, is then skipped.
public static class StageSound
{
    private const int Effect = 0, Named = 1, Engine = 2, RunEnd = 3;
    private const float PredictionLife = 1f;
    private const int MaxQueued = 24;

    [Serializable]
    public class Item
    {
        public int kind, id;
        public string cue = "";
        public bool placed;
        public float x, y, z, volume = 1f, pitch = 1f, range;

        internal Vector3 Position => new Vector3(x, y, z);
        internal bool Same(Item other) => kind == other.kind && id == other.id && (cue ?? "") == (other.cue ?? "");
    }

    // Host with game players in the stage (GameHostTurns).
    public static bool Relaying
    {
        get => relaying;
        set
        {
            relaying = value;
            if (!value) queue.Clear();
        }
    }

    private static bool relaying;
    private static readonly List<Item> queue = new List<Item>();
    private static readonly List<(Item item, float until)> predicted = new List<(Item, float)>();

    // ---------- the host's rules ----------

    public static void Play(NaWaBaSfx id, float volume = 1f, float pitch = 1f) => Share(Make(id, null, volume, pitch, 0f));

    public static void PlayAt(NaWaBaSfx id, Vector3 position, float volume = 1f, float pitch = 1f, float range = 45f) =>
        Share(Make(id, position, volume, pitch, range));

    public static void Cue(string cue, Vector3? position = null, float volume = .72f, float range = 40f) =>
        Share(Make(cue, position, volume, range));

    public static void PlayTone(int index, float volume = 1f) => Play(NaWaBaSfx.Tone, volume, NaWaBaAudio.TonePitch(index));

    public static void PlayShipEngine(bool starting) => Share(new Item { kind = Engine, id = starting ? 1 : 0 });

    // The region's result screen: its jingle, and the music steps back.
    public static void RunFinished() => Share(new Item { kind = RunEnd });

    private static void Share(Item item)
    {
        Emit(item);
        if (relaying && queue.Count < MaxQueued) queue.Add(item);
    }

    // The sounds since the last call, at most "max" (null = none).
    public static Item[] TakeQueued(int max)
    {
        if (queue.Count == 0) return null;
        int count = Mathf.Min(max, queue.Count);
        Item[] taken = queue.GetRange(0, count).ToArray();
        queue.RemoveRange(0, count);
        return taken;
    }

    public static void ClearQueue() => queue.Clear();

    // ---------- a game player's PC ----------

    public static void Predict(NaWaBaSfx id, Vector3 position) => PlayAhead(Make(id, position, 1f, 1f, 45f));

    public static void PredictCue(string cue, Vector3? position = null, float volume = .72f) =>
        PlayAhead(Make(cue, position, volume, 40f));

    private static void PlayAhead(Item item)
    {
        Emit(item);
        predicted.Add((item, Time.unscaledTime + PredictionLife));
    }

    public static void Receive(Item[] items)
    {
        if (items == null || items.Length > GameSoundCue.MaxItems) return;
        predicted.RemoveAll(p => Time.unscaledTime > p.until);
        foreach (Item item in items)
        {
            if (!Valid(item)) continue;
            int heard = predicted.FindIndex(p => p.item.Same(item));
            if (heard >= 0) predicted.RemoveAt(heard);
            else Emit(item);
        }
    }

    private static bool Valid(Item item)
    {
        if (item == null || !Finite(item.x) || !Finite(item.y) || !Finite(item.z) || !Finite(item.volume) ||
            !Finite(item.pitch) || !Finite(item.range)) return false;
        item.volume = Mathf.Clamp01(item.volume);
        item.pitch = Mathf.Clamp(item.pitch, 0.1f, 3f);
        item.range = Mathf.Clamp(item.range, 0f, 100f);
        if (item.kind == Effect) return Enum.IsDefined(typeof(NaWaBaSfx), item.id);
        if (item.kind != Named) return item.kind == Engine || item.kind == RunEnd;
        if (string.IsNullOrEmpty(item.cue) || item.cue.Length > 48) return false;
        foreach (char c in item.cue)
            if (!(c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '_')) return false;
        return true;
    }

    // ---------- both ----------

    private static void Emit(Item item)
    {
        switch (item.kind)
        {
            case Effect:
                if (item.placed) NaWaBaAudio.PlayAt((NaWaBaSfx)item.id, item.Position, item.volume, item.pitch, item.range);
                else NaWaBaAudio.Play((NaWaBaSfx)item.id, item.volume, item.pitch);
                break;
            case Named:
                NaWaBaAudio.Cue(item.cue, item.placed ? item.Position : (Vector3?)null, item.volume, item.range);
                break;
            case Engine:
                NaWaBaAudio.PlayShipEngine(item.id != 0);
                break;
            case RunEnd:
                NaWaBaAudio.OnRunFinished();
                break;
        }
    }

    private static Item Make(NaWaBaSfx id, Vector3? at, float volume, float pitch, float range) =>
        Place(new Item { kind = Effect, id = (int)id, volume = volume, pitch = pitch, range = range }, at);

    private static Item Make(string cue, Vector3? at, float volume, float range) =>
        Place(new Item { kind = Named, cue = cue, volume = volume, range = range }, at);

    private static Item Place(Item item, Vector3? at)
    {
        if (!at.HasValue) return item;
        item.placed = true;
        item.x = at.Value.x; item.y = at.Value.y; item.z = at.Value.z;
        return item;
    }

    private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        relaying = false;
        queue.Clear();
        predicted.Clear();
    }
}
