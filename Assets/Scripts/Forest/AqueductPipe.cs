using UnityEngine;

// One stone channel piece of a water puzzle (숲 3 · 유적 수로). Openings are a 4-bit mask in the
// piece's own frame (1 = north / +Z, 2 = east / +X, 4 = south, 8 = west); the piece is turned in
// 90° steps clockwise (seen from above). Rotatable pieces turn when the player jumps next to
// them; fixed ones never do. "Water" children show when water flows through the piece.
// 3D channels (2026-12-12): the piece's height in its grid is its local y (terraces, an upper
// deck over ground channels). Where its water leaves over a lower edge, through a drop hole or
// off the board, it draws the falling water itself (AqueductFall), as the grid decides (Pours).
public class AqueductPipe : MonoBehaviour
{
    public const float WaterLevel = 0.21f;   // water surface above the piece's origin (the builder's strips)
    public const int DropBit = 1 << 4;       // Pours: bits 0-3 = sides, bit 4 = down through the drop hole

    [SerializeField, Range(1, 15)] private int openings = 5;      // straight N-S
    [SerializeField] private bool rotatable = true;
    [Tooltip("A hole in the bed: the water also pours straight down into the channel under this one.")]
    [SerializeField] private bool drop;
    [SerializeField, Range(0, 3)] private int solvedTurns;         // the turn in the stored solution
    [SerializeField] private GameObject[] water = new GameObject[0];
    [SerializeField, Min(0.05f)] private float turnTime = 0.18f;

    private int startTurns, turns;
    private float shownTurns, wetDelay = -1f;
    private bool wet;
    private AqueductChannelWater surface;
    private readonly AqueductFall[] falls = new AqueductFall[5];
    private int pours;
    private static float lastFlowSound = -10f;   // a long chain fills 0.07 s apart: a few splashes, not one per piece
    private bool waterShown;   // as last shown (the host's timing, or the sync on a game player's PC)
    internal int Inlet { get; set; }

    // Sides (and the drop hole) where this piece's water falls away; set by the grid (host) or
    // the sync (game player's PC). Shown while the piece's water shows.
    internal int Pours
    {
        get => pours;
        set
        {
            if (pours == value) return;
            pours = value;
            ShowFalls(waterShown);
        }
    }

    public AqueductGrid Grid { get; private set; }
    public Vector2Int Cell { get; private set; }
    public bool Rotatable => rotatable;
    public int Turns => turns;
    public bool Frozen { get; set; }
    public bool Wet => wet;
    public bool Drop => drop;
    public float Height { get; private set; }   // in the grid's space (0 = the ruin floor)

    public bool WaterVisible => wet && wetDelay < 0f;

    public void ShowWater(bool visible)
    {
        if (surface == null && visible && water.Length > 0)
            surface = AqueductChannelWater.Create(transform, water);
        if (surface != null) surface.Show(visible, Inlet, Frozen);
        waterShown = visible;
        ShowFalls(visible);
    }

    private void ShowFalls(bool visible)
    {
        for (int i = 0; i < falls.Length; i++)
        {
            bool on = visible && (pours & (1 << i)) != 0;
            if (on && falls[i] == null) falls[i] = MakeFall(i);
            if (falls[i] != null)
            {
                falls[i].Paused = Frozen;
                falls[i].Show(on);
            }
        }
    }

    private AqueductFall MakeFall(int side)
    {
        if (Grid == null || water.Length == 0 || water[0] == null) return null;
        if (!Grid.FallShape(this, side, out Vector3 top, out float length)) return null;
        Material material = water[0].GetComponent<Renderer>().sharedMaterial;
        AqueductFall fall = AqueductFall.Create(Grid.transform, $"Fall {name} {(side == 4 ? "drop" : side.ToString())}", material, side == 4 ? 0.3f : 0.4f);
        fall.Place(top, length);
        return fall;
    }

    public void Configure(int mask, bool canTurn, int solved, GameObject[] waterParts, bool dropHole = false)
    {
        openings = mask;
        rotatable = canTurn;
        solvedTurns = solved;
        water = waterParts;
        drop = dropHole;
    }

    public void Bind(AqueductGrid grid, Vector2Int cell)
    {
        Grid = grid;
        Cell = cell;
        Height = grid.transform.InverseTransformPoint(transform.position).y;
        startTurns = Mathf.RoundToInt(Mathf.Repeat(transform.localEulerAngles.y, 360f) / 90f) % 4;
        turns = startTurns;
        shownTurns = turns;
        SetWet(false, 0f);
    }

    // Opening on a side (0 N, 1 E, 2 S, 3 W) with the current turn.
    public bool Opens(int side) => OpensAt(turns, side);

    public bool OpensAt(int turn, int side)
    {
        int local = ((side - turn) % 4 + 4) % 4;
        return (openings & (1 << local)) != 0;
    }

    public int SolvedTurns => solvedTurns % 4;

    // The two turns give the same openings (a straight piece looks the same turned 180°).
    public bool SameShape(int a, int b)
    {
        for (int side = 0; side < 4; side++) if (OpensAt(a, side) != OpensAt(b, side)) return false;
        return true;
    }

    public bool StartsSolved => SameShape(startTurns, SolvedTurns);

    // A new start turn for this run (difficulty); the reset plate returns here. Shown at once.
    public void Restart(int turn)
    {
        startTurns = turns = ((turn % 4) + 4) % 4;
        shownTurns = turns;
        transform.localRotation = Quaternion.Euler(0f, shownTurns * 90f, 0f);
    }

    public void Turn()
    {
        turns = (turns + 1) % 4;
    }

    public bool ResetTurn()
    {
        if (turns == startTurns) return false;
        turns = startTurns;
        return true;
    }

    public void Solve() => turns = solvedTurns % 4;

    public void SetWet(bool value, float delay)
    {
        if (value == wet)
        {
            ShowWater(WaterVisible);
            return;
        }
        wet = value;
        wetDelay = value ? delay : -1f;
        if (!value) ShowWater(false);
    }

    private void OnDestroy()
    {
        foreach (AqueductFall fall in falls) if (fall != null) Destroy(fall.gameObject);
    }

    private void Update()
    {
        if (surface != null) surface.Paused = Frozen;
        foreach (AqueductFall fall in falls) if (fall != null) fall.Paused = Frozen;
        if (Frozen) return;
        if (wet && wetDelay >= 0f)
        {
            wetDelay -= Time.deltaTime;
            if (wetDelay <= 0f)
            {
                if (Time.time - lastFlowSound >= .25f)
                {
                    lastFlowSound = Time.time;
                    NaWaBaAudio.Cue("Water_Flow_In", transform.position, .35f);
                }
                ShowWater(true);
                wetDelay = -1f;
            }
        }
        // Turn animation (always forward, so 3 -> 0 keeps going round).
        float target = turns;
        while (target < shownTurns - 0.01f) target += 4f;
        shownTurns = Mathf.MoveTowards(shownTurns, target, Time.deltaTime / turnTime);
        if (shownTurns >= 4f && target >= 4f) { shownTurns -= 4f; }
        transform.localRotation = Quaternion.Euler(0f, shownTurns * 90f, 0f);
    }
}
