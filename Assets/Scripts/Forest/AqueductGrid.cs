using System;
using System.Collections.Generic;
using UnityEngine;

// One water puzzle of the ruin (숲 3 · 유적 수로). A grid of cells lies around this object
// (local space, +X = columns, +Z = rows, cell (0,0) at the front left). Water enters the source
// cell through one of its sides and runs through every channel piece (AqueductPipe) whose
// openings meet; a T piece sends it two ways. Each water wheel (AqueductWheel) at a cell side
// turns when water comes out of that side. All wheels turning = solved: the gate sinks.
// Wrong connections never fail; the reset plate puts the pieces back as they were.
// Pieces are read from the children's positions on Awake, so moving them changes the puzzle.
public class AqueductGrid : MonoBehaviour
{
    [SerializeField, Min(0.5f)] private float cell = 2.4f;
    [SerializeField, Min(1)] private int columns = 4;
    [SerializeField, Min(1)] private int rows = 4;
    [SerializeField] private Vector2Int sourceCell;
    [Tooltip("Side of the source cell the water comes in through (0 N, 1 E, 2 S, 3 W).")]
    [SerializeField, Range(0, 3)] private int sourceSide = 3;
    [SerializeField] private AqueductWheel[] wheels = new AqueductWheel[0];
    [SerializeField] private RuinDoor gate;
    [Tooltip("Lower = played on easier difficulties too (0 = always played).")]
    [SerializeField, Range(0, 3)] private int rank;
    [SerializeField] private string label = "";
    [SerializeField, Min(0f)] private float flowStep = 0.07f;   // seconds per piece

    private readonly Dictionary<Vector2Int, AqueductPipe> pieces = new Dictionary<Vector2Int, AqueductPipe>();
    private readonly Dictionary<Vector2Int, int> depth = new Dictionary<Vector2Int, int>();
    private readonly Queue<Vector2Int> queue = new Queue<Vector2Int>();
    private bool dirty = true, frozen;
    private float poweredAt = -1f;

    private static readonly Vector2Int[] Step = { new Vector2Int(0, 1), new Vector2Int(1, 0), new Vector2Int(0, -1), new Vector2Int(-1, 0) };

    public bool Solved { get; private set; }
    public int Rank => rank;
    public string Label => label;
    public RuinDoor Gate => gate;
    public float Cell => cell;
    public IEnumerable<AqueductPipe> Pieces => pieces.Values;
    public int WheelCount => wheels.Length;
    public int PoweredCount { get; private set; }
    public event Action<AqueductGrid> SolvedNow;

    public bool Frozen
    {
        get => frozen;
        set
        {
            frozen = value;
            foreach (AqueductPipe p in pieces.Values) p.Frozen = value;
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
            Vector2Int at = CellOf(transform.InverseTransformPoint(pipe.transform.position));
            if (!Inside(at) || pieces.ContainsKey(at))
            {
                Debug.LogWarning($"[Aqueduct] {name}: {pipe.name} is not on a free cell ({at}); left out.", pipe);
                continue;
            }
            pipe.Bind(this, at);
            pieces[at] = pipe;
        }
    }

    public Vector2Int CellOf(Vector3 local) =>
        new Vector2Int(Mathf.RoundToInt(local.x / cell + (columns - 1) * 0.5f), Mathf.RoundToInt(local.z / cell + (rows - 1) * 0.5f));

    public Vector3 Center(Vector2Int c) =>
        new Vector3((c.x - (columns - 1) * 0.5f) * cell, 0f, (c.y - (rows - 1) * 0.5f) * cell);

    private bool Inside(Vector2Int c) => c.x >= 0 && c.y >= 0 && c.x < columns && c.y < rows;

    // ---------- player actions ----------

    public bool TryTurn(AqueductPipe pipe)
    {
        if (Solved || frozen || pipe == null || !pipe.Rotatable) return false;
        pipe.Turn();
        NaWaBaAudio.PlayAt(NaWaBaSfx.Rotate, pipe.transform.position);
        dirty = true;
        return true;
    }

    public bool ResetPieces()
    {
        if (Solved) return false;
        bool changed = false;
        foreach (AqueductPipe p in pieces.Values) changed |= p.ResetTurn();
        dirty |= changed;
        if (changed) NaWaBaAudio.Play(NaWaBaSfx.Reset);
        return changed;
    }

    // Sections the difficulty skips: pieces in their solved turn, gate already open.
    public void PresetSolved()
    {
        foreach (AqueductPipe p in pieces.Values) p.Solve();
        Flow(0f);
        if (PoweredCount < wheels.Length)
            Debug.LogWarning($"[Aqueduct] {name}: the stored solution does not reach every wheel; gate opened anyway.", this);
        Solved = true;
        if (gate != null) gate.Open(true);
    }

    // ---------- water ----------

    private void Update()
    {
        if (dirty)
        {
            dirty = false;
            Flow(flowStep);
        }
        if (Solved || frozen) return;
        if (poweredAt >= 0f && Time.time >= poweredAt)
        {
            Solved = true;
            if (gate != null) gate.Open();
            SolvedNow?.Invoke(this);
        }
    }

    // Follows the water from the source; wheels whose side gets water turn. When every wheel
    // turns, the section is solved once the water has visibly reached the last one.
    private void Flow(float step)
    {
        depth.Clear();
        queue.Clear();
        if (pieces.TryGetValue(sourceCell, out AqueductPipe first) && first.Opens(sourceSide))
        {
            depth[sourceCell] = 0;
            queue.Enqueue(sourceCell);
        }
        while (queue.Count > 0)
        {
            Vector2Int at = queue.Dequeue();
            AqueductPipe p = pieces[at];
            for (int side = 0; side < 4; side++)
            {
                if (!p.Opens(side)) continue;
                Vector2Int next = at + Step[side];
                if (depth.ContainsKey(next) || !pieces.TryGetValue(next, out AqueductPipe q)) continue;
                if (!q.Opens((side + 2) % 4)) continue;
                depth[next] = depth[at] + 1;
                queue.Enqueue(next);
            }
        }
        foreach (KeyValuePair<Vector2Int, AqueductPipe> kv in pieces)
            kv.Value.SetWet(depth.TryGetValue(kv.Key, out int d), d * step);

        int powered = 0, last = 0;
        foreach (AqueductWheel w in wheels)
        {
            if (w == null) continue;
            bool on = depth.TryGetValue(w.Cell, out int d) && pieces[w.Cell].Opens(w.Side);
            w.Powered = on;
            if (on) { powered++; last = Mathf.Max(last, d); }
        }
        PoweredCount = powered;
        poweredAt = powered == wheels.Length && wheels.Length > 0 && !Solved ? Time.time + (last + 1) * step + 0.3f : -1f;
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
