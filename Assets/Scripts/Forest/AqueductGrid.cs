using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// One water puzzle of the ruin (숲 3 · 유적 수로). A grid of cells lies around this object
// (local space, +X = columns, +Z = rows, cell (0,0) at the front left). Water enters the source
// piece through one of its sides and runs through every channel piece (AqueductPipe) whose
// openings meet; a T piece sends it two ways. All wheels turning = solved: the gate sinks.
// Wrong connections never fail; the reset plate puts the pieces back as they were.
// Pieces are read from the children's positions on Awake, so moving them changes the puzzle.
//
// 3D channels (2026-12-12, user choice of the terrace + layers mock-ups): a piece's height is its
// local y, and a cell may hold two pieces (a deck channel over a ground one). Water runs only level
// or downhill: from an open side it goes to the highest piece of the next cell that is not higher
// than itself and opens back toward it (lower = a small waterfall). A drop piece also pours straight
// down into the piece under it (filled from above, so any shape takes it). A water wheel hangs
// beyond a cell's side below a chute and turns only when the outlet is higher than the wheel's top,
// so the water visibly falls onto it (overshot wheel).
public class AqueductGrid : MonoBehaviour
{
    [SerializeField, Min(0.5f)] private float cell = 2.4f;
    [SerializeField, Min(1)] private int columns = 4;
    [SerializeField, Min(1)] private int rows = 4;
    [SerializeField] private Vector2Int sourceCell;
    [Tooltip("Side of the source cell the water comes in through (0 N, 1 E, 2 S, 3 W). The source is the cell's highest piece.")]
    [SerializeField, Range(0, 3)] private int sourceSide = 3;
    [SerializeField] private AqueductWheel[] wheels = new AqueductWheel[0];
    [SerializeField] private RuinDoor gate;
    [Tooltip("Lower = played on easier difficulties too (0 = always played).")]
    [SerializeField, Range(0, 3)] private int rank;
    [SerializeField] private string label = "";
    [SerializeField, Min(0f)] private float flowStep = 0.07f;   // seconds per piece

    private const float Level = 0.05f;   // heights closer than this count as level

    private readonly List<AqueductPipe> pieces = new List<AqueductPipe>();
    private readonly Dictionary<Vector2Int, List<AqueductPipe>> byCell = new Dictionary<Vector2Int, List<AqueductPipe>>();
    private readonly Dictionary<AqueductPipe, int> depth = new Dictionary<AqueductPipe, int>();
    private readonly Dictionary<AqueductPipe, int> inlet = new Dictionary<AqueductPipe, int>();
    private readonly Dictionary<AqueductPipe, int> pours = new Dictionary<AqueductPipe, int>();
    private readonly HashSet<AqueductWheel> poweredWheels = new HashSet<AqueductWheel>();
    private readonly Queue<AqueductPipe> queue = new Queue<AqueductPipe>();
    private bool dirty = true, frozen;
    private float solveDelay = -1f;

    private static readonly Vector2Int[] Step = { new Vector2Int(0, 1), new Vector2Int(1, 0), new Vector2Int(0, -1), new Vector2Int(-1, 0) };

    public bool Solved { get; private set; }
    public int Rank => rank;
    public string Label => label;
    public RuinDoor Gate => gate;
    public float Cell => cell;
    public IEnumerable<AqueductPipe> Pieces => pieces;
    public int WheelCount => wheels.Length;
    public int PoweredCount { get; private set; }
    // Read from the wheels, which are also right on a game player's PC (the counts above are not).
    public bool EveryWheelTurns => wheels.Length > 0 && Array.TrueForAll(wheels, w => w != null && w.Powered);
    public event Action<AqueductGrid> SolvedNow;

    public bool Frozen
    {
        get => frozen;
        set
        {
            frozen = value;
            foreach (AqueductPipe p in pieces) p.Frozen = value;
            foreach (AqueductWheel w in wheels) if (w != null) w.Frozen = value;
            if (gate != null) gate.Frozen = value;
        }
    }

    public void Configure(float cellSize, int cols, int rowCount, Vector2Int source, int side,
        AqueductWheel[] wheelList, RuinDoor door, int playRank, string name)
    {
        cell = cellSize; columns = cols; rows = rowCount; sourceCell = source; sourceSide = side;
        wheels = wheelList; gate = door; rank = playRank; label = name;
    }

    private void Awake()
    {
        foreach (AqueductPipe pipe in GetComponentsInChildren<AqueductPipe>(true))
        {
            Vector3 local = transform.InverseTransformPoint(pipe.transform.position);
            Vector2Int at = CellOf(local);
            if (!byCell.TryGetValue(at, out List<AqueductPipe> stack)) byCell[at] = stack = new List<AqueductPipe>();
            if (!Inside(at) || stack.Exists(q => Mathf.Abs(q.transform.position.y - pipe.transform.position.y) < 0.5f))
            {
                Debug.LogWarning($"[Aqueduct] {name}: {pipe.name} is not on a free cell ({at}); left out.", pipe);
                continue;
            }
            pipe.Bind(this, at);
            stack.Add(pipe);
            pieces.Add(pipe);
        }
    }

    public Vector2Int CellOf(Vector3 local) =>
        new Vector2Int(Mathf.RoundToInt(local.x / cell + (columns - 1) * 0.5f), Mathf.RoundToInt(local.z / cell + (rows - 1) * 0.5f));

    public Vector3 Center(Vector2Int c) =>
        new Vector3((c.x - (columns - 1) * 0.5f) * cell, 0f, (c.y - (rows - 1) * 0.5f) * cell);

    private bool Inside(Vector2Int c) => c.x >= 0 && c.y >= 0 && c.x < columns && c.y < rows;

    // The highest piece of a cell that is not above "notAbove" (and is not "except").
    private AqueductPipe Highest(Vector2Int c, float notAbove, AqueductPipe except = null)
    {
        if (!byCell.TryGetValue(c, out List<AqueductPipe> stack)) return null;
        AqueductPipe best = null;
        foreach (AqueductPipe p in stack)
            if (p != except && p.Height <= notAbove && (best == null || p.Height > best.Height)) best = p;
        return best;
    }

    private bool AnyIn(Vector2Int c) => byCell.TryGetValue(c, out List<AqueductPipe> stack) && stack.Count > 0;

    private AqueductWheel WheelAt(Vector2Int c, int side)
    {
        foreach (AqueductWheel w in wheels) if (w != null && w.Cell == c && w.Side == side) return w;
        return null;
    }

    // ---------- player actions ----------

    public bool TryTurn(AqueductPipe pipe)
    {
        if (Solved || frozen || pipe == null || !pipe.Rotatable) return false;
        pipe.Turn();
        StageSound.PlayAt(NaWaBaSfx.Rotate, pipe.transform.position);
        dirty = true;
        return true;
    }

    public bool ResetPieces()
    {
        if (Solved) return false;
        bool changed = false;
        foreach (AqueductPipe p in pieces) changed |= p.ResetTurn();
        dirty |= changed;
        if (changed) StageSound.Play(NaWaBaSfx.Reset);
        return changed;
    }

    // Difficulty (2026-11-30, user choice): every section is played. Of the turnable pieces that
    // start wrong, only "share" of them stay wrong (1 = as built); the others start in their solved
    // turn. The ones kept wrong are spread along the water's way in the solution, and the section
    // never starts solved (one more wrong piece is put back until a wheel is dry).
    public void StartPartWay(float share)
    {
        var wrong = new List<AqueductPipe>();
        foreach (AqueductPipe p in pieces) if (p.Rotatable && !p.StartsSolved) wrong.Add(p);
        int keep = Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(share) * wrong.Count), 1, Mathf.Max(1, wrong.Count));
        if (wrong.Count == 0 || keep >= wrong.Count) { WrongAtStart = wrong.Count; return; }

        // Order: on the solved water way first (by distance from the source), then the rest.
        Spread(p => p.SolvedTurns, depth);
        var onWay = wrong.Where(p => depth.ContainsKey(p)).OrderBy(p => depth[p]).ToList();
        var offWay = wrong.Where(p => !depth.ContainsKey(p)).ToList();
        var order = onWay.Concat(offWay).ToList();
        var kept = new HashSet<AqueductPipe>();
        int spread = Mathf.Min(keep, onWay.Count);
        for (int i = 0; i < spread; i++)
            kept.Add(onWay[Mathf.Min(onWay.Count - 1, Mathf.FloorToInt((i + 0.5f) * onWay.Count / spread))]);
        foreach (AqueductPipe p in order)
        {
            if (kept.Count >= keep) break;
            kept.Add(p);
        }
        var original = wrong.ToDictionary(p => p, p => p.Turns);
        foreach (AqueductPipe p in wrong) if (!kept.Contains(p)) p.Restart(p.SolvedTurns);
        // Never solved at the start: put pieces back as built until some wheel is dry.
        foreach (AqueductPipe p in order)
        {
            if (Spread(q => q.Turns, depth) < wheels.Length) break;
            if (kept.Add(p)) p.Restart(original[p]);
        }
        WrongAtStart = kept.Count;
        dirty = true;
    }

    // Wrong pieces at the start of this run (for the log).
    public int WrongAtStart { get; private set; } = -1;

    // ---------- water ----------

    private void Update()
    {
        if (dirty)
        {
            dirty = false;
            Flow(flowStep);
        }
        if (Solved || frozen) return;
        if (solveDelay < 0f) return;
        solveDelay -= Time.deltaTime;
        if (solveDelay <= 0f)
        {
            Solved = true;
            if (gate != null) gate.Open();
            SolvedNow?.Invoke(this);
        }
    }

    // Follows the water from the source; wheels whose chute gets water turn. When every wheel
    // turns, the section is solved once the water has visibly reached the last one.
    private void Flow(float step)
    {
        Spread(p => p.Turns, depth, inlet, pours);
        foreach (AqueductPipe p in pieces)
        {
            bool reached = depth.TryGetValue(p, out int d);
            if (reached)
            {
                int entry = inlet[p];
                if (entry < 0) entry = FirstOpenSide(p);   // filled from above through a drop hole
                p.Inlet = (entry - p.Turns + 4) % 4;
            }
            p.Pours = reached && pours.TryGetValue(p, out int mask) ? mask : 0;
            p.SetWet(reached, d * step);
        }

        int powered = 0, last = 0;
        foreach (AqueductWheel w in wheels)
        {
            if (w == null) continue;
            AqueductPipe outlet = OutletOf(w);
            bool on = outlet != null && poweredWheels.Contains(w);
            int d = on ? depth[outlet] : 0;
            w.Supply(on, (d + 1) * step);
            if (on) { powered++; last = Mathf.Max(last, d); }
        }
        PoweredCount = powered;
        solveDelay = powered == wheels.Length && wheels.Length > 0 && !Solved ? (last + 1) * step + 0.3f : -1f;
    }

    private static int FirstOpenSide(AqueductPipe p)
    {
        for (int side = 0; side < 4; side++) if (p.Opens(side)) return side;
        return 0;
    }

    // The wet piece that feeds a wheel (the highest one of its cell above the wheel's top).
    private AqueductPipe OutletOf(AqueductWheel w)
    {
        if (!byCell.TryGetValue(w.Cell, out List<AqueductPipe> stack)) return null;
        AqueductPipe best = null;
        foreach (AqueductPipe p in stack)
            if (depth.ContainsKey(p) && p.Height > w.Top && (best == null || p.Height > best.Height)) best = p;
        return best;
    }

    // Where the water gets to with the pieces turned by "turnOf" (depth = pieces from the
    // source); returns how many wheels would turn. Changes nothing but the given tables
    // (and poweredWheels).
    private int Spread(Func<AqueductPipe, int> turnOf, Dictionary<AqueductPipe, int> reached,
        Dictionary<AqueductPipe, int> entrySides = null, Dictionary<AqueductPipe, int> falls = null)
    {
        reached.Clear();
        entrySides?.Clear();
        falls?.Clear();
        poweredWheels.Clear();
        queue.Clear();
        AqueductPipe first = Highest(sourceCell, float.MaxValue);
        if (first != null && first.OpensAt(turnOf(first), sourceSide))
        {
            reached[first] = 0;
            if (entrySides != null) entrySides[first] = sourceSide;
            queue.Enqueue(first);
        }
        while (queue.Count > 0)
        {
            AqueductPipe p = queue.Dequeue();
            float h = p.Height;
            int mask = 0;
            for (int side = 0; side < 4; side++)
            {
                if (!p.OpensAt(turnOf(p), side)) continue;
                if (p == first && side == sourceSide) continue;   // the spring's side
                Vector2Int next = p.Cell + Step[side];
                AqueductPipe q = Highest(next, h + Level);
                if (q != null)
                {
                    if (!q.OpensAt(turnOf(q), (side + 2) % 4)) continue;   // its wall stops the water
                    if (q.Height < h - Level) mask |= 1 << side;           // a small waterfall
                    if (reached.ContainsKey(q)) continue;
                    reached[q] = reached[p] + 1;
                    if (entrySides != null) entrySides[q] = (side + 2) % 4;
                    queue.Enqueue(q);
                    continue;
                }
                AqueductWheel wheel = WheelAt(p.Cell, side);
                if (wheel != null && h > wheel.Top) poweredWheels.Add(wheel);   // down the chute onto the wheel
                else if (!AnyIn(next)) mask |= 1 << side;                       // spills off the edge
            }
            if (p.Drop)
            {
                AqueductPipe below = Highest(p.Cell, h - Level, p);
                if (below != null)
                {
                    mask |= AqueductPipe.DropBit;
                    if (!reached.ContainsKey(below))
                    {
                        reached[below] = reached[p] + 1;
                        if (entrySides != null) entrySides[below] = -1;
                        queue.Enqueue(below);
                    }
                }
            }
            if (falls != null && mask != 0) falls[p] = mask;
        }
        return poweredWheels.Count;
    }

    // ---------- falling water (shape only; whether it runs is the piece's Pours) ----------

    private readonly Dictionary<(AqueductPipe, int), (bool ok, Vector3 top, float length)> shapes =
        new Dictionary<(AqueductPipe, int), (bool, Vector3, float)>();

    // Where the water of a piece falls when it leaves through "side" (0-3) or its drop hole (4):
    // the top (grid space) and how far it falls. False when there is nothing to show.
    public bool FallShape(AqueductPipe p, int side, out Vector3 top, out float length)
    {
        if (!shapes.TryGetValue((p, side), out var shape))
        {
            shape = MeasureFall(p, side);
            shapes[(p, side)] = shape;
        }
        top = shape.top;
        length = shape.length;
        return shape.ok;
    }

    private (bool, Vector3, float) MeasureFall(AqueductPipe p, int side)
    {
        float lip = p.Height + AqueductPipe.WaterLevel;
        Vector3 center = Center(p.Cell);
        if (side == 4)
        {
            AqueductPipe below = Highest(p.Cell, p.Height - Level, p);
            if (below == null) return (false, Vector3.zero, 0f);
            return (true, center + Vector3.up * lip, lip - below.Height - AqueductPipe.WaterLevel);
        }
        Vector3 dir = new Vector3(Step[side].x, 0f, Step[side].y);
        Vector3 at = center + dir * (cell * 0.5f + 0.1f) + Vector3.up * lip;
        AqueductPipe q = Highest(p.Cell + Step[side], p.Height + Level);
        if (q != null) return (true, at, lip - q.Height - AqueductPipe.WaterLevel);
        // Off the edge: down to whatever floor is there.
        at += dir * 0.15f;
        float floor = 0f;
        Vector3 from = transform.TransformPoint(at + Vector3.up * 0.05f);
        float best = float.MaxValue;
        foreach (RaycastHit hit in Physics.RaycastAll(from, -transform.up, 30f, 1 << 6, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider.GetComponentInParent<AqueductWheel>() != null) continue;
            if (hit.distance < best) { best = hit.distance; floor = transform.InverseTransformPoint(hit.point).y; }
        }
        float length = lip - floor;
        return (length > 0.3f, at, length);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(0.3f, 0.7f, 1f, 0.6f);
        for (int x = 0; x < columns; x++)
            for (int z = 0; z < rows; z++)
                Gizmos.DrawWireCube(Center(new Vector2Int(x, z)) + Vector3.up * 0.02f, new Vector3(cell * 0.95f, 0.02f, cell * 0.95f));
    }
}
