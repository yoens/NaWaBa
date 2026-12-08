using System.Collections.Generic;
using UnityEngine;

// The rules of a 3D gravity room (우주 2 중력 전환실, play feedback 2026-12-08: "3D, drop the
// crates, push them where you want, press the buttons"), shared by the stage and its checks.
// An N x N x N cube of cells in the room's own frame (x, y, z; y up at the start). Solid blocks stay
// put; crates and the player fall along the gravity. A pad on a face, lit when that face is the
// floor, rolls the room a quarter so the wall its arrow points at becomes the floor: the gravity
// in the room's frame becomes the arrow. The room's orientation (one of 24) matters for the exit:
// it lines up with the corridor only at the start orientation ("home").
// Moves (what the character can do): walk, climb one cell, jump across up to two, push a crate one
// cell (the cell beyond free), press a lit pad. Once every socket holds a core the chamber
// automatically aligns its exit with the transfer corridor.
public sealed class GravityCube
{
    public struct Pad
    {
        public Vector3Int cell;     // the block (or the wall outside the cube) the pad is on
        public Vector3Int normal;   // its face: the player stands at cell + normal
        public Vector3Int arrow;    // this wall becomes the floor
    }

    public const int MaxJump = 2;
    public readonly int N;
    public readonly Vector3Int Entry, Exit;
    public readonly List<Pad> Pads = new List<Pad>();
    public readonly Vector3Int[] Buttons;
    private readonly HashSet<Vector3Int> solid;

    public static readonly Vector3Int[] Dirs =
    {
        new Vector3Int(1, 0, 0), new Vector3Int(-1, 0, 0), new Vector3Int(0, 1, 0),
        new Vector3Int(0, -1, 0), new Vector3Int(0, 0, 1), new Vector3Int(0, 0, -1),
    };

    public GravityCube(int n, IEnumerable<Vector3Int> blocks, Vector3Int[] buttons, Vector3Int entry, Vector3Int exit)
    {
        N = n;
        solid = new HashSet<Vector3Int>(blocks);
        Buttons = buttons;
        Entry = entry;
        Exit = exit;
    }

    public bool Inside(Vector3Int p) => p.x >= 0 && p.y >= 0 && p.z >= 0 && p.x < N && p.y < N && p.z < N;
    public bool Solid(Vector3Int p) => !Inside(p) || solid.Contains(p);

    // Everything falls along "gravity" until it rests (player may be null: not in the room;
    // alsoBlocked: cells crates must not fall into, e.g. where the player's body is).
    public void Settle(ref Vector3Int? player, Vector3Int[] crates, Vector3Int gravity, ICollection<Vector3Int> alsoBlocked = null)
    {
        var taken = new HashSet<Vector3Int>(crates);
        if (player.HasValue) taken.Add(player.Value);
        if (alsoBlocked != null) foreach (Vector3Int b in alsoBlocked) taken.Add(b);
        bool moved = true;
        while (moved)
        {
            moved = false;
            if (player.HasValue)
            {
                Vector3Int q = player.Value + gravity;
                if (!Solid(q) && !taken.Contains(q))
                {
                    taken.Remove(player.Value);
                    player = q;
                    taken.Add(q);
                    moved = true;
                }
            }
            for (int i = 0; i < crates.Length; i++)
            {
                Vector3Int q = crates[i] + gravity;
                if (Solid(q) || taken.Contains(q)) continue;
                taken.Remove(crates[i]);
                crates[i] = q;
                taken.Add(q);
                moved = true;
            }
        }
    }

    public bool ButtonsDone(Vector3Int[] crates)
    {
        foreach (Vector3Int b in Buttons)
            if (System.Array.IndexOf(crates, b) < 0) return false;
        return true;
    }

    // ---------- the search ----------

    // Orientation as a snapped rotation (the room's turn from home, in the room's parent frame).
    private static Quaternion Snap(Quaternion q)
    {
        Vector3 f = Round(q * Vector3.forward), u = Round(q * Vector3.up);
        return Quaternion.LookRotation(f, u);
    }

    public static Vector3 Round(Vector3 v) => new Vector3(Mathf.Round(v.x), Mathf.Round(v.y), Mathf.Round(v.z));
    public static Vector3Int RoundInt(Vector3 v) => new Vector3Int(Mathf.RoundToInt(v.x), Mathf.RoundToInt(v.y), Mathf.RoundToInt(v.z));

    // The gravity in the room's frame at orientation q.
    public static Vector3Int GravityAt(Quaternion q) => RoundInt(Quaternion.Inverse(q) * Vector3.down);

    // The orientation after a pad's arrow (room frame) becomes down.
    public static Quaternion Tip(Quaternion q, Vector3Int arrow)
    {
        Vector3 a = Round(q * (Vector3)arrow);
        return Snap(Quaternion.FromToRotation(a, Vector3.down) * q);
    }

    public static bool IsHome(Quaternion q) => Quaternion.Angle(q, Quaternion.identity) < 1f;

    private static int OrientationKey(Quaternion q)
    {
        Vector3Int f = RoundInt(q * Vector3.forward), u = RoundInt(q * Vector3.up);
        return ((f.x + 1) * 9 + (f.y + 1) * 3 + (f.z + 1)) * 27 + (u.x + 1) * 9 + (u.y + 1) * 3 + (u.z + 1);
    }

    private long Key(int orientation, Vector3Int p, Vector3Int[] crates)
    {
        long key = orientation;
        key = key * 128 + Index(p);
        var cells = new int[crates.Length];
        for (int i = 0; i < crates.Length; i++) cells[i] = Index(crates[i]);
        System.Array.Sort(cells);
        foreach (int c in cells) key = key * 128 + c;
        return key;
    }

    private int Index(Vector3Int p) => (p.z * N + p.y) * N + p.x;

    private struct State
    {
        public Quaternion q;
        public Vector3Int p;
        public Vector3Int[] crates;
    }

    // True when the goal can still be reached from here (the player standing at "player").
    public bool Solvable(Quaternion orientation, Vector3Int player, Vector3Int[] crates, int limit = 30000)
    {
        Quaternion q0 = Snap(orientation);
        Vector3Int? p0 = player;
        var c0 = (Vector3Int[])crates.Clone();
        Settle(ref p0, c0, GravityAt(q0));
        var seen = new HashSet<long> { Key(OrientationKey(q0), p0.Value, c0) };
        var queue = new Queue<State>();
        queue.Enqueue(new State { q = q0, p = p0.Value, crates = c0 });
        var moves = new List<(Vector3Int p, Vector3Int[] c, Quaternion q)>();
        while (queue.Count > 0 && seen.Count < limit)
        {
            State s = queue.Dequeue();
            if (ButtonsDone(s.crates)) return true;
            Vector3Int g = GravityAt(s.q), u = -g;
            var crateSet = new HashSet<Vector3Int>(s.crates);
            bool Blocked(Vector3Int c) => Solid(c) || crateSet.Contains(c);
            moves.Clear();
            foreach (Vector3Int h in Dirs)
            {
                if (h == g || h == u) continue;
                Vector3Int q = s.p + h;
                if (!Blocked(q)) moves.Add((q, s.crates, s.q));
                else
                {
                    if (!Blocked(s.p + u) && !Blocked(q + u)) moves.Add((q + u, s.crates, s.q));
                    if (crateSet.Contains(q) && Inside(q + h) && !Blocked(q + h))
                    {
                        var pushed = (Vector3Int[])s.crates.Clone();
                        pushed[System.Array.IndexOf(pushed, q)] = q + h;
                        moves.Add((s.p, pushed, s.q));
                    }
                }
                if (Blocked(s.p + u)) continue;
                for (int d = 1; d <= MaxJump; d++)
                {
                    if (Blocked(s.p + u + h * d)) break;
                    Vector3Int land = s.p + h * d;
                    if (!Blocked(land)) moves.Add((land, s.crates, s.q));
                    else
                    {
                        moves.Add((land + u, s.crates, s.q));
                        break;
                    }
                }
            }
            foreach (Pad pad in Pads)
                if (pad.normal == u && pad.cell + pad.normal == s.p) moves.Add((s.p, s.crates, Tip(s.q, pad.arrow)));
            foreach (var (to, c, nq) in moves)
            {
                Vector3Int? np = to;
                var nc = (Vector3Int[])c.Clone();
                Settle(ref np, nc, GravityAt(nq));
                long key = Key(OrientationKey(nq), np.Value, nc);
                if (seen.Add(key)) queue.Enqueue(new State { q = nq, p = np.Value, crates = nc });
            }
        }
        return queue.Count > 0;   // ran out of budget: do not call it jammed
    }
}
