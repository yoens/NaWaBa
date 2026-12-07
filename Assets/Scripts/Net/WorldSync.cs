using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// Stage objects the host moves (doors, mirrors, pipes, stone dials, levers, floor buttons,
// reveals) shown the same on game players' PCs - so the runner's PC walks into the same doors
// and pushes against the same mirrors the host has (decided 2026-12-01: doors / puzzles = host).
// The host sends the local pose of the moving part of each one that changed (~20 Hz) and a few
// unchanged ones in turn (every object at least about once a second for late joiners). On a player's
// PC those components are switched off, so they do not move the parts back.
// Objects are numbered by type and SceneIndex order: identical on every PC (same scene file).
public static class WorldSync
{
    [Serializable]
    public struct Pose
    {
        public int i;
        public float px, py, pz, rx, ry, rz, rw, sx, sy, sz;
    }

    private sealed class Entry
    {
        public Transform part;
        public Behaviour owner;
        public Vector3 sentPosition, sentScale;
        public Quaternion sentRotation;
        public bool sent;
        // Player's PC: where the host has it; the part glides there (20 Hz would look jerky).
        public bool hasTarget;
        public Vector3 targetPosition, targetScale;
        public Quaternion targetRotation;
    }

    private static readonly List<Entry> entries = new List<Entry>();
    private static int builtFor = -1;
    private static int roundRobin;
    private static bool ownersOff;
    private const int RefreshPerMessage = 6;
    private const int MaxPerMessage = 30;

    // The moving part of each kind (null = the object itself).
    // Parts this PC moves itself for now (the river boat while this PC steers it): left alone here.
    private static readonly HashSet<Transform> held = new HashSet<Transform>();

    public static void Hold(Transform part, bool on)
    {
        if (part == null) return;
        if (on) held.Add(part);
        else held.Remove(part);
    }

    private static void Collect()
    {
        entries.Clear();
        held.Clear();
        ownersOff = false;
        Add<GateDoor>(c => c.transform);
        Add<RuinDoor>(c => c.transform);
        Add<MirrorPiece>(c => c.transform);
        Add<MirrorPiece>(c => c.transform.childCount > 0 ? FindChildPart(c, "pane") : null);
        Add<AqueductPipe>(c => c.transform);
        Add<VaultSelector>(c => FindChildPart(c, "rotor"));
        Add<VaultLever>(c => FindChildPart(c, "handle"));
        Add<VaultReveal>(c => c.transform);
        Add<PressButton>(c => FindChildPart(c, "cap"));
        Add<RiverStageController>(c => FindChildPart(c, "boat"));
        Add<CityWalker>(c => c.transform);   // the crowd at the repeating streets (hidden = scale 0)
    }

    private static void Add<T>(Func<T, Transform> part) where T : Behaviour
    {
        foreach (Component c in SceneIndex.All<T>())
        {
            Transform t = part((T)c);
            entries.Add(new Entry { part = t, owner = (Behaviour)c });
        }
    }

    // The serialized Transform field of that name (pane / rotor / handle / cap), else null.
    private static Transform FindChildPart(Component c, string field)
    {
        var info = c.GetType().GetField(field, System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
        return info != null ? info.GetValue(c) as Transform : null;
    }

    private static void EnsureBuilt()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (builtFor == scene.handle) return;
        builtFor = scene.handle;
        roundRobin = 0;
        Collect();
    }

    public static bool HasObjects { get { EnsureBuilt(); return entries.Count > 0; } }

    // Host: the poses to send now.
    public static Pose[] Capture()
    {
        EnsureBuilt();
        var list = new List<Pose>();
        for (int i = 0; i < entries.Count; i++)
        {
            Entry e = entries[i];
            if (e.part == null) continue;
            bool changed = !e.sent ||
                (e.part.localPosition - e.sentPosition).sqrMagnitude > 0.000025f ||
                Quaternion.Angle(e.part.localRotation, e.sentRotation) > 0.3f ||
                (e.part.localScale - e.sentScale).sqrMagnitude > 0.000025f;
            // At most MaxPerMessage per message (game messages are limited to 8 KB); the rest are
            // still "changed" next time.
            if (changed && list.Count < MaxPerMessage) list.Add(Remember(i, e));
        }
        // A few unchanged ones in turn, so a player who missed one (or came late) catches up.
        for (int n = 0; n < RefreshPerMessage && entries.Count > 0; n++)
        {
            roundRobin = (roundRobin + 1) % entries.Count;
            Entry e = entries[roundRobin];
            if (e.part != null && !list.Exists(p => p.i == roundRobin)) list.Add(Remember(roundRobin, e));
        }
        return list.ToArray();
    }

    private static Pose Remember(int index, Entry e)
    {
        e.sent = true;
        e.sentPosition = e.part.localPosition;
        e.sentRotation = e.part.localRotation;
        e.sentScale = e.part.localScale;
        Vector3 p = e.sentPosition, s = e.sentScale;
        Quaternion r = e.sentRotation;
        return new Pose { i = index, px = p.x, py = p.y, pz = p.z, rx = r.x, ry = r.y, rz = r.z, rw = r.w,
            sx = s.x, sy = s.y, sz = s.z };
    }

    // Player: show the host's poses.
    public static void Apply(Pose[] poses)
    {
        EnsureBuilt();
        if (!ownersOff)
        {
            ownersOff = true;
            foreach (Entry e in entries) if (e.owner != null) e.owner.enabled = false;
        }
        if (poses == null) return;
        foreach (Pose p in poses)
        {
            if (p.i < 0 || p.i >= entries.Count) continue;
            Entry e = entries[p.i];
            if (e.part == null) continue;
            var rotation = new Quaternion(p.rx, p.ry, p.rz, p.rw);
            if (!IsFinite(p) || Mathf.Abs(Quaternion.Dot(rotation, rotation) - 1f) > 0.05f) continue;
            e.targetPosition = new Vector3(p.px, p.py, p.pz);
            e.targetRotation = rotation;
            e.targetScale = new Vector3(p.sx, p.sy, p.sz);
            if (!e.hasTarget && !held.Contains(e.part)) Snap(e);
            e.hasTarget = true;
        }
    }

    // Player's PC, every frame: glide toward the host's poses (a far jump snaps: a reset).
    public static void Tick(float dt)
    {
        if (!ownersOff) return;
        float k = 1f - Mathf.Exp(-18f * dt);
        foreach (Entry e in entries)
        {
            if (!e.hasTarget || e.part == null || held.Contains(e.part)) continue;
            if ((e.part.localPosition - e.targetPosition).sqrMagnitude > 16f) { Snap(e); continue; }
            e.part.localPosition = Vector3.Lerp(e.part.localPosition, e.targetPosition, k);
            e.part.localRotation = Quaternion.Slerp(e.part.localRotation, e.targetRotation, k);
            e.part.localScale = Vector3.Lerp(e.part.localScale, e.targetScale, k);
        }
    }

    private static void Snap(Entry e)
    {
        e.part.localPosition = e.targetPosition;
        e.part.localRotation = e.targetRotation;
        e.part.localScale = e.targetScale;
    }

    private static bool IsFinite(Pose p) =>
        float.IsFinite(p.px) && float.IsFinite(p.py) && float.IsFinite(p.pz) &&
        float.IsFinite(p.rx) && float.IsFinite(p.ry) && float.IsFinite(p.rz) && float.IsFinite(p.rw) &&
        float.IsFinite(p.sx) && float.IsFinite(p.sy) && float.IsFinite(p.sz) &&
        Mathf.Abs(p.px) < 5000f && Mathf.Abs(p.py) < 5000f && Mathf.Abs(p.pz) < 5000f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        entries.Clear();
        held.Clear();
        builtFor = -1;
        roundRobin = 0;
        ownersOff = false;
    }
}
