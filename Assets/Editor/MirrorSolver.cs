using System;
using System.Collections.Generic;

// Shortest solution of one mirror room (무덤 3 · 거울 동굴), the same rules as MirrorRoom:
// - a size x size grid; the walkway ring around it (x or z = -1 / size) is free to walk,
//   except the light's slit and the crystal (they stand on the ring);
// - the player pushes a mirror one cell by walking into it from the opposite side: that cell
//   must be walkable and reachable from the entrance; the mirror's new cell must be a free
//   grid cell (no pillar, rock or other mirror);
// - turning a mirror is free (a jump), so a layout counts as solved when SOME '/'/'\' choice
//   sends the light from the slit to the crystal (the light runs on along the ring).
// Breadth-first over the mirror positions, so the push path found is the shortest. Every state
// before the last one on it is therefore unsolved, whichever way the mirrors face — this is
// what lets an easier difficulty start part-way along it without looking already solved.
// Plain C# (no UnityEngine) so it can be checked outside the editor too.
public sealed class MirrorSolver
{
    public struct Cell : IEquatable<Cell>
    {
        public int x, y;
        public Cell(int x, int y) { this.x = x; this.y = y; }
        public bool Equals(Cell o) => x == o.x && y == o.y;
        public override bool Equals(object o) => o is Cell c && Equals(c);
        public override int GetHashCode() => x * 73 + y;
        public static Cell operator +(Cell a, Cell b) => new Cell(a.x + b.x, a.y + b.y);
        public static Cell operator -(Cell a, Cell b) => new Cell(a.x - b.x, a.y - b.y);
        public override string ToString() => $"({x},{y})";
    }

    private readonly int size;
    private readonly bool[] blocked;            // inside cells
    private readonly Cell source, sourceDir, target, entrance;
    private static readonly Cell[] Dirs = { new Cell(1, 0), new Cell(-1, 0), new Cell(0, 1), new Cell(0, -1) };

    public int StatesSeen { get; private set; }

    public MirrorSolver(int size, IEnumerable<Cell> blockedCells, Cell source, Cell sourceDir, Cell target, Cell entrance)
    {
        this.size = size;
        blocked = new bool[size * size];
        foreach (Cell c in blockedCells) if (Inside(c)) blocked[Index(c)] = true;
        this.source = source;
        this.sourceDir = sourceDir;
        this.target = target;
        this.entrance = entrance;
    }

    private bool Inside(Cell c) => c.x >= 0 && c.y >= 0 && c.x < size && c.y < size;
    private bool Walkway(Cell c) => c.x >= -1 && c.y >= -1 && c.x <= size && c.y <= size && !Inside(c);
    private int Index(Cell c) => c.x * size + c.y;
    private Cell FromIndex(int i) => new Cell(i / size, i % size);

    // Push states from "start" to the first solved layout (start included), mirrors in the
    // order given; null when nothing within maxPushes / maxStates solves it.
    public List<Cell[]> ShortestPushes(Cell[] start, int maxPushes = 40, int maxStates = 400000)
    {
        int n = start.Length;
        if (n == 0 || n > 9) return null;
        foreach (Cell c in start) if (!Inside(c) || blocked[Index(c)]) return null;

        int[] first = Canonical(Array.ConvertAll(start, Index));
        long firstKey = Key(first);
        var parent = new Dictionary<long, long> { [firstKey] = -1 };
        var depth = new Dictionary<long, int> { [firstKey] = 0 };
        var queue = new Queue<int[]>();
        queue.Enqueue(first);
        long found = -1;
        while (queue.Count > 0 && found < 0)
        {
            int[] state = queue.Dequeue();
            long key = Key(state);
            if (Solved(state)) { found = key; break; }
            if (depth[key] >= maxPushes || parent.Count > maxStates) continue;
            foreach (int[] next in Moves(state))
            {
                long k = Key(next);
                if (parent.ContainsKey(k)) continue;
                parent[k] = key;
                depth[k] = depth[key] + 1;
                queue.Enqueue(next);
            }
        }
        StatesSeen = parent.Count;
        if (found < 0) return null;

        // Back to front, then give every mirror its identity again: between two states exactly
        // one cell is left and one is taken.
        var keys = new List<long>();
        for (long k = found; k >= 0; k = parent[k]) keys.Add(k);
        keys.Reverse();
        var path = new List<Cell[]> { (Cell[])start.Clone() };
        for (int s = 1; s < keys.Count; s++)
        {
            var before = new HashSet<int>(Decode(keys[s - 1], n));
            var after = new HashSet<int>(Decode(keys[s], n));
            int left = -1, taken = -1;
            foreach (int i in before) if (!after.Contains(i)) left = i;
            foreach (int i in after) if (!before.Contains(i)) taken = i;
            Cell[] cells = (Cell[])path[path.Count - 1].Clone();
            for (int m = 0; m < n; m++)
                if (Index(cells[m]) == left) { cells[m] = FromIndex(taken); break; }
            path.Add(cells);
        }
        return path;
    }

    private static int[] Canonical(int[] cells)
    {
        var copy = (int[])cells.Clone();
        Array.Sort(copy);
        return copy;
    }

    private static long Key(int[] sorted)
    {
        long k = 0;
        foreach (int i in sorted) k = (k << 7) | (long)(i + 1);
        return k;
    }

    private static int[] Decode(long key, int n)
    {
        var cells = new int[n];
        for (int i = n - 1; i >= 0; i--) { cells[i] = (int)(key & 127) - 1; key >>= 7; }
        return cells;
    }

    private IEnumerable<int[]> Moves(int[] state)
    {
        var occupied = new bool[size * size];
        foreach (int i in state) occupied[i] = true;
        bool[,] reach = Reachable(occupied);
        for (int m = 0; m < state.Length; m++)
        {
            Cell c = FromIndex(state[m]);
            foreach (Cell d in Dirs)
            {
                Cell to = c + d, stand = c - d;
                if (!Inside(to) || blocked[Index(to)] || occupied[Index(to)]) continue;
                if (stand.x < -1 || stand.y < -1 || stand.x > size || stand.y > size || !reach[stand.x + 1, stand.y + 1]) continue;
                var next = (int[])state.Clone();
                next[m] = Index(to);
                yield return Canonical(next);
            }
        }
    }

    // Cells the player can walk to from the entrance (ring + free grid cells).
    private bool[,] Reachable(bool[] occupied)
    {
        var reach = new bool[size + 2, size + 2];
        if (!Walkable(entrance, occupied)) return reach;
        var queue = new Queue<Cell>();
        queue.Enqueue(entrance);
        reach[entrance.x + 1, entrance.y + 1] = true;
        while (queue.Count > 0)
        {
            Cell c = queue.Dequeue();
            foreach (Cell d in Dirs)
            {
                Cell to = c + d;
                if (to.x < -1 || to.y < -1 || to.x > size || to.y > size || reach[to.x + 1, to.y + 1]) continue;
                if (!Walkable(to, occupied)) continue;
                reach[to.x + 1, to.y + 1] = true;
                queue.Enqueue(to);
            }
        }
        return reach;
    }

    private bool Walkable(Cell c, bool[] occupied)
    {
        if (c.Equals(source) || c.Equals(target)) return false;
        if (Walkway(c)) return true;
        return Inside(c) && !blocked[Index(c)] && !occupied[Index(c)];
    }

    // Some '/'/'\' choice of the mirrors sends the light to the crystal.
    public bool Solved(int[] state)
    {
        var at = new Dictionary<int, int>();
        for (int i = 0; i < state.Length; i++) at[state[i]] = i;
        for (int mask = 0; mask < (1 << state.Length); mask++)
            if (Trace(at, mask)) return true;
        return false;
    }

    public bool Solved(Cell[] cells) => Solved(Array.ConvertAll(cells, Index));

    // MirrorRoom.Trace: '/' turns (dx,dz) -> (dz,dx), '\' -> (-dz,-dx).
    private bool Trace(Dictionary<int, int> mirrors, int mask)
    {
        Cell c = source, d = sourceDir;
        var visited = new HashSet<(int, int, int, int)>();
        int limit = (size + 2) * (size + 2) * 4;
        for (int step = 0; step < limit; step++)
        {
            c = c + d;
            if (c.Equals(target)) return true;
            if (!Inside(c))
            {
                if (Walkway(c)) continue;
                return false;
            }
            int i = Index(c);
            if (blocked[i]) return false;
            if (!mirrors.TryGetValue(i, out int m)) continue;
            bool slash = (mask & (1 << m)) != 0;
            d = slash ? new Cell(d.y, d.x) : new Cell(-d.y, -d.x);
            if (!visited.Add((c.x, c.y, d.x, d.y))) return false;
        }
        return false;
    }
}
