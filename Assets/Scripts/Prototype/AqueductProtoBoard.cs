using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Test-scene prototype for a 3D water channel puzzle (숲 3 유적 수로 시안, 2026-12-12).
// Not part of the stage flow: menu "NaWaBa/수로 3D 시안 테스트 씬 만들기" builds three scenes that
// each hold one board in a different mode. Static floors / ramps / decks are scene objects made by
// the menu; the pieces, wheels and water are made here when play starts.
//
// Shared rule of all three modes: water runs only level or downhill. From an open side it goes to
// the highest piece of the next cell that is not higher than itself and that opens back toward it
// (a lower one = a small waterfall). Out of the board's edge it spills, unless a wheel hangs there:
// the wheel sits below a chute and turns only when the outlet is higher than the wheel's top, so
// the water visibly falls onto its far paddles (overshot wheel).
//   Terrace = cells on stepped terraces, turn pieces (jump next to one).
//   Layers  = a ground layer plus an upper deck; deck channels cross over ground channels, and a
//             drop piece pours straight down into the piece below (filled from the top: any shape).
//   Lift    = fixed-shape lift pieces go up / down when you jump next to them; ground pieces turn.
public enum AqueductProtoMode { Terrace, Layers, Lift }

[Serializable]
public class AqueductProtoPiece
{
    public Vector2Int cell;
    public float height;                 // top of the channel (lift pieces: low height)
    [Range(1, 15)] public int openings;  // 1 N(+Z), 2 E(+X), 4 S, 8 W, in the piece's own frame
    [Range(0, 3)] public int startTurn;
    [Range(0, 3)] public int solvedTurn; // for reference (the menu checked the puzzle with it)
    public bool rotatable;
    public bool lift;
    public float liftHeight = 1.4f;      // high position of a lift piece
    public bool startUp;
    public bool solvedUp;
    public bool drop;                    // pours down into the piece under it
}

[Serializable]
public class AqueductProtoWheel
{
    public Vector2Int cell;              // the outlet piece
    [Range(0, 3)] public int side;
    public float top;                    // world-height (board space) of the wheel's top
}

public class AqueductProtoBoard : MonoBehaviour
{
    [SerializeField] private AqueductProtoMode mode;
    [SerializeField] private string title = "";
    [SerializeField, Min(0.5f)] private float cell = 2.4f;
    [SerializeField] private int sourcePiece;
    [SerializeField] private List<AqueductProtoPiece> pieces = new List<AqueductProtoPiece>();
    [SerializeField] private List<AqueductProtoWheel> wheels = new List<AqueductProtoWheel>();
    [Tooltip("Floor cells without a piece (ramps, aprons): water off a piece toward them is blocked, not spilled.")]
    [SerializeField] private List<Vector2Int> blockedCells = new List<Vector2Int>();
    [SerializeField, Min(0.5f)] private float reach = 1.9f;
    [SerializeField, Min(0.3f)] private float wheelRadius = 1.2f;
    [SerializeField] private float flowStep = 0.08f;

    private static readonly Vector2Int[] Step = { new Vector2Int(0, 1), new Vector2Int(1, 0), new Vector2Int(0, -1), new Vector2Int(-1, 0) };
    private static readonly Color Water = new Color(0.26f, 0.62f, 0.95f);
    private static readonly Color Foam = new Color(0.85f, 0.95f, 1f);
    private static readonly Color Sand = new Color(0.82f, 0.74f, 0.56f);
    private static readonly Color DarkStone = new Color(0.42f, 0.41f, 0.40f);
    private static readonly Color Bronze = new Color(0.66f, 0.45f, 0.22f);
    private static readonly Color Wood = new Color(0.45f, 0.30f, 0.17f);
    private static readonly Color Bed = new Color(0.30f, 0.26f, 0.22f);

    private class Piece
    {
        public AqueductProtoPiece data;
        public Transform root, turn, column;
        public readonly List<GameObject> water = new List<GameObject>();
        public int turns;
        public float shownTurns;
        public bool up;
        public float shownHeight;
        public float showAt = -1f;
    }

    private class Wheel
    {
        public AqueductProtoWheel data;
        public Transform spin;
        public Vector3 axis, spout, center;
        public float speed, showAt = -1f;
        public bool powered;
    }

    private struct Pour { public Vector3 at; public float from, to; public float showAt; public bool splash; }

    private readonly List<Piece> board = new List<Piece>();
    private readonly List<Wheel> wheelList = new List<Wheel>();
    private readonly List<Pour> pours = new List<Pour>();
    private readonly List<Transform> streamPool = new List<Transform>();
    private readonly List<Transform> splashPool = new List<Transform>();
    private ClimbActorController actor;
    private Transform marker;
    private Piece aimed;
    private bool dirty = true, settling, wasSolved;
    private float bannerUntil;
    private RectInt bounds;

    public void Configure(AqueductProtoMode boardMode, string boardTitle, float cellSize, int source,
        List<AqueductProtoPiece> pieceList, List<AqueductProtoWheel> wheelSpecs, List<Vector2Int> blocked)
    {
        mode = boardMode; title = boardTitle; cell = cellSize; sourcePiece = source;
        pieces = pieceList; wheels = wheelSpecs; blockedCells = blocked;
    }

    public Vector3 Center(Vector2Int c) => new Vector3(c.x * cell, 0f, c.y * cell);

    // ---------- build ----------

    private void Start()
    {
        actor = FindFirstObjectByType<ClimbActorController>();
        if (actor != null) actor.JumpPressed += OnJump;

        int minX = int.MaxValue, minZ = int.MaxValue, maxX = int.MinValue, maxZ = int.MinValue;
        foreach (AqueductProtoPiece d in pieces)
        {
            minX = Mathf.Min(minX, d.cell.x); maxX = Mathf.Max(maxX, d.cell.x);
            minZ = Mathf.Min(minZ, d.cell.y); maxZ = Mathf.Max(maxZ, d.cell.y);
            board.Add(BuildPiece(d));
        }
        bounds = new RectInt(minX, minZ, maxX - minX + 1, maxZ - minZ + 1);
        foreach (AqueductProtoWheel w in wheels) wheelList.Add(BuildWheel(w));
        BuildSpring();

        marker = Box("Aim Marker", transform, Vector3.zero, Vector3.one * 0.32f, new Color(1f, 0.85f, 0.2f)).transform;
        marker.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (actor != null) actor.JumpPressed -= OnJump;
    }

    private Piece BuildPiece(AqueductProtoPiece d)
    {
        var p = new Piece { data = d, turns = d.startTurn % 4, up = d.lift && d.startUp };
        p.shownTurns = p.turns;
        p.shownHeight = HeightOf(p);
        p.root = new GameObject($"Piece {d.cell.x},{d.cell.y} ({d.height:0.#})").transform;
        p.root.SetParent(transform, false);
        p.root.localPosition = Center(d.cell) + Vector3.up * p.shownHeight;

        if (d.lift)
        {
            // Stone column under the channel; solid, so a raised lift is a block you walk around.
            p.column = Box("Lift Column", transform, Vector3.zero, Vector3.one, Bronze, true).transform;
            Box("Lift Plate", p.root, new Vector3(0f, -0.02f, 0f), new Vector3(cell * 0.96f, 0.06f, cell * 0.96f), Bronze);
            PlaceColumn(p);
        }

        p.turn = new GameObject("Turn").transform;
        p.turn.SetParent(p.root, false);
        p.turn.localRotation = Quaternion.Euler(0f, p.turns * 90f, 0f);
        Color rim = d.lift ? Bronze : d.rotatable ? Sand : DarkStone;
        float bedW = 0.78f, armLen = cell * 0.5f;
        Box("Rim", p.turn, new Vector3(0f, 0.05f, 0f), new Vector3(bedW + 0.3f, 0.1f, bedW + 0.3f), rim);
        Box("Bed", p.turn, new Vector3(0f, 0.08f, 0f), new Vector3(bedW, 0.06f, bedW), Bed);
        p.water.Add(Box("Water", p.turn, new Vector3(0f, 0.13f, 0f), new Vector3(bedW - 0.2f, 0.05f, bedW - 0.2f), Water));
        for (int side = 0; side < 4; side++)
        {
            if ((d.openings & (1 << side)) == 0) continue;
            Quaternion r = Quaternion.Euler(0f, side * 90f, 0f);
            Vector3 mid = r * new Vector3(0f, 0f, armLen * 0.5f + bedW * 0.25f);
            Vector3 size = new Vector3(bedW + 0.3f, 0.1f, armLen - bedW * 0.5f);
            GameObject rimArm = Box("Rim Arm", p.turn, mid + Vector3.up * 0.05f, size, rim);
            rimArm.transform.localRotation = r;
            GameObject bedArm = Box("Bed Arm", p.turn, mid + Vector3.up * 0.08f, new Vector3(bedW, 0.06f, size.z + 0.02f), Bed);
            bedArm.transform.localRotation = r;
            GameObject waterArm = Box("Water Arm", p.turn, mid + Vector3.up * 0.13f, new Vector3(bedW - 0.2f, 0.05f, size.z + 0.04f), Water);
            waterArm.transform.localRotation = r;
            p.water.Add(waterArm);
        }
        if (d.drop) Box("Drop Hole", p.turn, new Vector3(0f, 0.115f, 0f), new Vector3(0.5f, 0.02f, 0.5f), Color.black);
        if (d.rotatable)
        {
            // Small gold studs on the corners = this piece turns.
            for (int k = 0; k < 4; k++)
            {
                Vector3 at = Quaternion.Euler(0f, 45f + 90f * k, 0f) * new Vector3(0f, 0.14f, (bedW + 0.3f) * 0.62f);
                Box("Turn Stud", p.root, at, Vector3.one * 0.12f, new Color(1f, 0.82f, 0.25f));
            }
        }
        foreach (GameObject w in p.water) w.SetActive(false);
        return p;
    }

    private void PlaceColumn(Piece p)
    {
        if (p.column == null) return;
        float h = p.shownHeight;
        p.column.gameObject.SetActive(h > 0.05f);
        p.column.localPosition = Center(p.data.cell) + Vector3.up * (h * 0.5f);
        p.column.localScale = new Vector3(cell * 0.94f, Mathf.Max(0.05f, h), cell * 0.94f);
    }

    private Wheel BuildWheel(AqueductProtoWheel d)
    {
        var w = new Wheel { data = d };
        Vector3 dir = new Vector3(Step[d.side].x, 0f, Step[d.side].y);
        Vector3 edge = Center(d.cell) + dir * (cell * 0.5f);
        float r = wheelRadius;
        w.center = edge + dir * (r * 0.75f + 0.15f) + Vector3.up * (d.top - r);
        w.spout = edge + dir * (r * 0.75f + 0.15f + 0.45f);
        w.axis = Vector3.Cross(Vector3.up, dir).normalized;

        var holder = new GameObject($"Water Wheel {d.cell.x},{d.cell.y}").transform;
        holder.SetParent(transform, false);
        holder.localPosition = w.center;
        holder.localRotation = Quaternion.LookRotation(dir, Vector3.up);   // local X = axis (sideways)
        w.spin = new GameObject("Spin").transform;
        w.spin.SetParent(holder, false);
        GameObject hub = Primitive(PrimitiveType.Cylinder, "Hub", w.spin, Vector3.zero, new Vector3(0.45f, 0.55f, 0.45f), Wood);
        hub.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        for (int side = -1; side <= 1; side += 2)
        {
            GameObject disc = Primitive(PrimitiveType.Cylinder, "Rim Disc", w.spin, new Vector3(side * 0.5f, 0f, 0f),
                new Vector3(r * 2f, 0.03f, r * 2f), Wood);
            disc.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        }
        for (int k = 0; k < 10; k++)
        {
            Quaternion q = Quaternion.Euler(36f * k, 0f, 0f);
            GameObject paddle = Box("Bucket", w.spin, q * new Vector3(0f, r - 0.22f, 0f), new Vector3(1.0f, 0.42f, 0.1f), Wood);
            paddle.transform.localRotation = q;
        }
        // Frame posts down to the ground, axle bearings.
        for (int side = -1; side <= 1; side += 2)
        {
            float postLen = w.center.y + 6f;
            Box("Frame Post", holder, new Vector3(side * 0.7f, -postLen * 0.5f, 0f), new Vector3(0.18f, postLen, 0.18f), Wood);
        }
        Box("Axle", holder, Vector3.zero, new Vector3(1.6f, 0.12f, 0.12f), DarkStone);

        // Wooden chute from the cell's edge out over the wheel (beyond its top centre).
        Vector3 chuteFrom = edge, chuteTo = w.spout;
        float chuteY = d.top + 0.35f;
        Transform chute = new GameObject("Chute").transform;
        chute.SetParent(transform, false);
        chute.localPosition = (chuteFrom + chuteTo) * 0.5f + Vector3.up * chuteY;
        chute.localRotation = Quaternion.LookRotation(dir, Vector3.up);
        float len = Vector3.Distance(chuteFrom, chuteTo);
        Box("Chute Bed", chute, Vector3.zero, new Vector3(0.8f, 0.08f, len), Wood);
        Box("Chute Side", chute, new Vector3(0.42f, 0.12f, 0f), new Vector3(0.08f, 0.24f, len), Wood);
        Box("Chute Side", chute, new Vector3(-0.42f, 0.12f, 0f), new Vector3(0.08f, 0.24f, len), Wood);
        return w;
    }

    private void BuildSpring()
    {
        if (sourcePiece < 0 || sourcePiece >= board.Count) return;
        Piece src = board[sourcePiece];
        Vector3 at = Center(src.data.cell) + Vector3.up * (HeightOf(src) + 2.6f);
        Box("Spring Rock", transform, at + Vector3.up * 0.5f, new Vector3(1.4f, 1.0f, 1.4f), DarkStone);
        Box("Spring Mouth", transform, at + new Vector3(0f, 0.02f, 0f), new Vector3(0.6f, 0.06f, 0.6f), Water);
    }

    // ---------- play ----------

    private float HeightOf(Piece p) => p.data.lift ? (p.up ? p.data.liftHeight : p.data.height) : p.data.height;
    private float BaseOf(Piece p) => p.data.height;

    private bool Opens(Piece p, int side)
    {
        int local = ((side - p.turns) % 4 + 4) % 4;
        return (p.data.openings & (1 << local)) != 0;
    }

    private void Update()
    {
        if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame) ResetBoard();
        SwitchPrototype();

        bool moving = false;
        foreach (Piece p in board)
        {
            float target = p.turns;
            while (target < p.shownTurns - 0.01f) target += 4f;
            p.shownTurns = Mathf.MoveTowards(p.shownTurns, target, Time.deltaTime / 0.18f);
            if (p.shownTurns >= 4f && target >= 4f) p.shownTurns -= 4f;
            p.turn.localRotation = Quaternion.Euler(0f, p.shownTurns * 90f, 0f);

            float h = HeightOf(p);
            if (!Mathf.Approximately(p.shownHeight, h))
            {
                moving = true;
                p.shownHeight = Mathf.MoveTowards(p.shownHeight, h, Time.deltaTime * 3.2f);
                p.root.localPosition = Center(p.data.cell) + Vector3.up * p.shownHeight;
                PlaceColumn(p);
            }
        }
        if (settling && !moving) { settling = false; dirty = true; }
        if (dirty && !settling) { dirty = false; Flow(); }

        float now = Time.time;
        foreach (Piece p in board)
        {
            bool show = p.showAt >= 0f && now >= p.showAt && !settling;
            foreach (GameObject w in p.water) if (w.activeSelf != show) w.SetActive(show);
        }
        ShowPours(now);

        int turning = 0;
        foreach (Wheel w in wheelList)
        {
            bool on = w.powered && now >= w.showAt && !settling;
            w.speed = Mathf.MoveTowards(w.speed, on ? 120f : 0f, Time.deltaTime * (on ? 90f : 45f));
            w.spin.localRotation *= Quaternion.Euler(w.speed * Time.deltaTime, 0f, 0f);
            if (on) turning++;
        }
        bool solved = wheelList.Count > 0 && turning == wheelList.Count;
        if (solved && !wasSolved)
        {
            NaWaBaAudio.Play(NaWaBaSfx.Correct);
            bannerUntil = now + 3f;
        }
        wasSolved = solved;

        aimed = Nearest();
        marker.gameObject.SetActive(aimed != null);
        if (aimed != null)
        {
            marker.localPosition = aimed.root.localPosition + Vector3.up * (1.5f + Mathf.Sin(now * 5f) * 0.12f);
            marker.localRotation = Quaternion.Euler(45f, now * 120f, 45f);
        }
    }

    private Piece Nearest()
    {
        if (actor == null || settling) return null;
        Vector3 feet = transform.InverseTransformPoint(actor.transform.position);
        Piece best = null;
        float bestSq = reach * reach;
        foreach (Piece p in board)
        {
            if (!p.data.rotatable && !p.data.lift) continue;
            Vector3 c = Center(p.data.cell);
            float sq = (c.x - feet.x) * (c.x - feet.x) + (c.z - feet.z) * (c.z - feet.z);
            float dy = (p.data.lift ? BaseOf(p) : HeightOf(p)) - feet.y;
            if (dy < -1.3f || dy > 1.6f) continue;
            if (p.data.lift && sq < 1.1f * 1.1f) continue;   // standing on it
            if (sq < bestSq) { bestSq = sq; best = p; }
        }
        return best;
    }

    private void OnJump()
    {
        Piece p = Nearest();
        if (p == null) return;
        if (p.data.lift)
        {
            p.up = !p.up;
            settling = true;
            NaWaBaAudio.PlayAt(NaWaBaSfx.Button, p.root.position);
        }
        else
        {
            p.turns = (p.turns + 1) % 4;
            dirty = true;
            NaWaBaAudio.PlayAt(NaWaBaSfx.Rotate, p.root.position);
        }
    }

    private void ResetBoard()
    {
        foreach (Piece p in board)
        {
            p.turns = p.data.startTurn % 4;
            if (p.data.lift && p.up != p.data.startUp) { p.up = p.data.startUp; settling = true; }
        }
        dirty = true;
        NaWaBaAudio.Play(NaWaBaSfx.Reset);
    }

    // ---------- water ----------

    private Piece Highest(Vector2Int c, float notAbove, Piece except = null)
    {
        Piece best = null;
        foreach (Piece p in board)
        {
            if (p == except || p.data.cell != c) continue;
            float h = HeightOf(p);
            if (h > notAbove) continue;
            if (best == null || h > HeightOf(best)) best = p;
        }
        return best;
    }

    private bool AnyIn(Vector2Int c)
    {
        foreach (Piece p in board) if (p.data.cell == c) return true;
        return false;
    }

    private void Flow()
    {
        float now = Time.time;
        var depth = new Dictionary<Piece, int>();
        var queue = new Queue<Piece>();
        pours.Clear();
        foreach (Wheel w in wheelList) w.powered = false;

        if (sourcePiece >= 0 && sourcePiece < board.Count)
        {
            Piece src = board[sourcePiece];
            depth[src] = 0;
            queue.Enqueue(src);
            float h = HeightOf(src);
            pours.Add(new Pour { at = Center(src.data.cell), from = h + 2.6f, to = h + 0.12f, showAt = now, splash = true });
        }

        while (queue.Count > 0)
        {
            Piece p = queue.Dequeue();
            int d = depth[p];
            float h = HeightOf(p);
            float t = now + (d + 1) * flowStep;
            for (int side = 0; side < 4; side++)
            {
                if (!Opens(p, side)) continue;
                Vector3 dir = new Vector3(Step[side].x, 0f, Step[side].y);
                Vector3 edge = Center(p.data.cell) + dir * (cell * 0.5f);
                Vector2Int next = p.data.cell + Step[side];
                Piece q = Highest(next, h + 0.05f);
                if (q != null)
                {
                    if (!Opens(q, (side + 2) % 4)) continue;   // blocked by its wall
                    float qh = HeightOf(q);
                    if (qh < h - 0.05f)
                        pours.Add(new Pour { at = edge + dir * 0.12f, from = h + 0.12f, to = qh + 0.12f, showAt = t, splash = true });
                    if (!depth.ContainsKey(q)) { depth[q] = d + 1; queue.Enqueue(q); }
                    continue;
                }
                Wheel wheel = wheelList.Find(w => w.data.cell == p.data.cell && w.data.side == side);
                if (wheel != null && h > wheel.data.top)
                {
                    // Chute → falls past the wheel's top centre onto the far buckets, then runs off below.
                    if (!wheel.powered || t < wheel.showAt) wheel.showAt = t;
                    wheel.powered = true;
                    pours.Add(new Pour { at = wheel.spout, from = wheel.data.top + 0.4f, to = wheel.center.y, showAt = t, splash = true });
                    pours.Add(new Pour { at = wheel.spout - dir * 0.2f, from = wheel.center.y - wheelRadius, to = wheel.center.y - wheelRadius - 3f, showAt = t + 0.3f });
                }
                else if (wheel != null || !bounds.Contains(next) && !AnyIn(next) && !blockedCells.Contains(next))
                {
                    // Too low for the wheel, or off the board's edge: it just spills down.
                    pours.Add(new Pour { at = edge + dir * 0.12f, from = h + 0.12f, to = h - 4f, showAt = t });
                }
            }
            if (p.data.drop)
            {
                Piece below = Highest(p.data.cell, h - 0.05f, p);
                if (below != null)
                {
                    pours.Add(new Pour { at = Center(p.data.cell), from = h + 0.1f, to = HeightOf(below) + 0.12f, showAt = now + (d + 1) * flowStep, splash = true });
                    if (!depth.ContainsKey(below)) { depth[below] = d + 1; queue.Enqueue(below); }
                }
            }
        }

        foreach (Piece p in board) p.showAt = depth.TryGetValue(p, out int pd) ? now + pd * flowStep : -1f;
    }

    private void ShowPours(float now)
    {
        int used = 0, splashes = 0;
        foreach (Pour pour in pours)
        {
            if (settling || now < pour.showAt) continue;
            Transform s = Pooled(streamPool, used++, "Falling Water", Water);
            float len = Mathf.Max(0.05f, pour.from - pour.to);
            float wobble = 1f + Mathf.Sin(now * 13f + pour.at.x * 3f) * 0.06f;
            s.localPosition = new Vector3(pour.at.x, (pour.from + pour.to) * 0.5f, pour.at.z);
            s.localScale = new Vector3(0.42f * wobble, len, 0.42f * wobble);
            if (!pour.splash) continue;
            Transform f = Pooled(splashPool, splashes++, "Splash", Foam);
            float pulse = 0.55f + Mathf.PingPong(now * 2.5f + pour.at.z, 0.35f);
            f.localPosition = new Vector3(pour.at.x, pour.to + 0.05f, pour.at.z);
            f.localScale = new Vector3(pulse, 0.12f, pulse);
        }
        for (int i = used; i < streamPool.Count; i++) if (streamPool[i].gameObject.activeSelf) streamPool[i].gameObject.SetActive(false);
        for (int i = splashes; i < splashPool.Count; i++) if (splashPool[i].gameObject.activeSelf) splashPool[i].gameObject.SetActive(false);
    }

    private Transform Pooled(List<Transform> pool, int index, string name, Color color)
    {
        while (pool.Count <= index)
        {
            PrimitiveType type = pool == splashPool ? PrimitiveType.Sphere : PrimitiveType.Cube;
            pool.Add(Primitive(type, name, transform, Vector3.zero, Vector3.one, color).transform);
        }
        Transform t = pool[index];
        if (!t.gameObject.activeSelf) t.gameObject.SetActive(true);
        return t;
    }

    // Keys 1 / 2 / 3 = the other test scenes (editor play mode only; they are not in the Build Profile).
    private static readonly string[] Prototypes =
    {
        "Assets/Scenes/Prototype/Proto_Aqueduct_A_Terrace.unity",
        "Assets/Scenes/Prototype/Proto_Aqueduct_B_Layers.unity",
        "Assets/Scenes/Prototype/Proto_Aqueduct_C_Lift.unity",
    };

    private void SwitchPrototype()
    {
#if UNITY_EDITOR
        Keyboard k = Keyboard.current;
        if (k == null) return;
        int pick = k.digit1Key.wasPressedThisFrame ? 0 : k.digit2Key.wasPressedThisFrame ? 1 : k.digit3Key.wasPressedThisFrame ? 2 : -1;
        if (pick < 0 || (int)mode == pick) return;
        UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(Prototypes[pick],
            new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
#endif
    }

    // ---------- HUD ----------

    private void OnGUI()
    {
        NaWaBaGUI.Begin();
        int turning = 0;
        foreach (Wheel w in wheelList) if (w.powered && Time.time >= w.showAt) turning++;
        NaWaBaGUI.Status($"{title}\n물레 {turning}/{wheelList.Count}   ·   1 계단식  2 여러 층  3 높이 조작");
        string hint = mode == AqueductProtoMode.Lift
            ? "옆에서 점프: 돌리기(금색 점) · 올리기/내리기(구리색 기둥)   R: 처음 상태"
            : mode == AqueductProtoMode.Layers
                ? "옆에서 점프: 돌리기(금색 점) · 계단으로 위층   R: 처음 상태"
                : "옆에서 점프: 돌리기(금색 점) · 비탈로 윗단   R: 처음 상태";
        NaWaBaGUI.Hint(hint);
        if (Time.time < bannerUntil) NaWaBaGUI.Banner("물레가 모두 돈다!", UITone.Success, NaWaBaGUI.H * 0.3f);
    }

    // ---------- helpers ----------

    private static GameObject Box(string name, Transform parent, Vector3 local, Vector3 scale, Color color, bool solid = false)
    {
        GameObject go = Primitive(PrimitiveType.Cube, name, parent, local, scale, color, solid);
        if (solid) go.layer = 6;   // Ground
        return go;
    }

    private static GameObject Primitive(PrimitiveType type, string name, Transform parent, Vector3 local, Vector3 scale, Color color,
        bool keepCollider = false)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        Collider c = go.GetComponent<Collider>();
        if (c != null && !keepCollider) Destroy(c);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = local;
        go.transform.localScale = scale;
        Renderer r = go.GetComponent<Renderer>();
        RuntimeMaterials.Paint(r, color);
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        return go;
    }
}
