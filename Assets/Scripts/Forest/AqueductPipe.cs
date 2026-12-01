using UnityEngine;

// One stone channel piece of a water puzzle (숲 3 · 유적 수로). Openings are a 4-bit mask in the
// piece's own frame (1 = north / +Z, 2 = east / +X, 4 = south, 8 = west); the piece is turned in
// 90° steps clockwise (seen from above). Rotatable pieces turn when the player jumps next to
// them; fixed ones never do. "Water" children show when water flows through the piece.
public class AqueductPipe : MonoBehaviour
{
    [SerializeField, Range(1, 15)] private int openings = 5;      // straight N-S
    [SerializeField] private bool rotatable = true;
    [SerializeField, Range(0, 3)] private int solvedTurns;         // the turn in the stored solution
    [SerializeField] private GameObject[] water = new GameObject[0];
    [SerializeField, Min(0.05f)] private float turnTime = 0.18f;

    private int startTurns, turns;
    private float shownTurns, wetAt = -1f;
    private bool wet;

    public AqueductGrid Grid { get; private set; }
    public Vector2Int Cell { get; private set; }
    public bool Rotatable => rotatable;
    public int Turns => turns;
    public bool Frozen { get; set; }
    public bool Wet => wet;

    public bool WaterVisible => wet && wetAt < 0f;

    public void ShowWater(bool visible)
    {
        foreach (GameObject part in water)
            if (part != null) part.SetActive(visible);
    }

    public void Configure(int mask, bool canTurn, int solved, GameObject[] waterParts)
    {
        openings = mask;
        rotatable = canTurn;
        solvedTurns = solved;
        water = waterParts;
    }

    public void Bind(AqueductGrid grid, Vector2Int cell)
    {
        Grid = grid;
        Cell = cell;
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
        if (value == wet && (value || wetAt < 0f)) return;
        wet = value;
        wetAt = value ? Time.time + delay : -1f;
        if (!value) foreach (GameObject w in water) if (w != null) w.SetActive(false);
    }

    private void Update()
    {
        if (wet && wetAt >= 0f && Time.time >= wetAt)
        {
            foreach (GameObject w in water) if (w != null) w.SetActive(true);
            wetAt = -1f;
        }
        if (Frozen) return;
        // Turn animation (always forward, so 3 -> 0 keeps going round).
        float target = turns;
        while (target < shownTurns - 0.01f) target += 4f;
        shownTurns = Mathf.MoveTowards(shownTurns, target, Time.deltaTime / turnTime);
        if (shownTurns >= 4f && target >= 4f) { shownTurns -= 4f; }
        transform.localRotation = Quaternion.Euler(0f, shownTurns * 90f, 0f);
    }
}
