using System.Collections.Generic;
using UnityEngine;

// The LED floors of city game 2 (사용자 기획 2026-12-28): every storey is one long hall between two
// elevators. Red danger keeps going round the floor; before it comes, the player goes to a marked
// (green) tile, waits there while it passes, and works along the hall to the far elevator.
// Everything shown is worked out from (seed, storey, start, speed) and the shared trap clock, so the
// host and every game player's PC show the same floor without sending the tiles.
// A wave = the green tiles appear (lead), then the red front crosses the whole floor once. Waves go
// on until the player is in the far elevator.
//   Arm / TwoArms  turn round the middle, Line crosses from one side, RingOut / RingIn open / close.
//   Upper storeys "fill": what the front has crossed stays red until the wave is over.
// Touching red: the runner's PC reports it (RunnerContact "led"), the host decides (role split).
public class LedFloor : MonoBehaviour
{
    public enum FloorMode { Calm, Running }
    public enum Tile { Dark, Calm, Safe, Warn, Hot }
    private enum Kind { Arm, TwoArms, Line, RingOut, RingIn }

    [System.Serializable]
    public sealed class Hall
    {
        [Tooltip("Middle of the hall's floor; the far elevator is at +Z.")]
        public Transform frame;
        [Tooltip("Row by row from -Z, each row from -X.")]
        public Renderer[] tiles;
        public GameObject[] marks;
        [Tooltip("Parent of the tiles: only the storey being played is drawn.")]
        public GameObject lights;
        public int columns, rows;
        public CityElevatorCar entry, exit;
    }

    private sealed class HallSpec
    {
        public Kind[] waves;          // in this order, then again from the first
        public int zones, zoneA, zoneB;  // how many green spots, their size in tiles (either way round)
        public float sweep, band;
        public bool fill;
    }

    private sealed class Wave
    {
        public float start, lead, sweep, band, end;
        public bool fill;
        public bool[] safe;
        public float[] arrive;   // 0..1: when the front reaches each tile
    }

    // Proposal (2026-12-28, fewer green tiles on user request): 8 % of the floor on the first storey,
    // under 3 % on the last two. Two storeys with a passing band, then three that fill the floor.
    private static readonly HallSpec[] Specs =
    {
        new HallSpec { waves = new[] { Kind.Arm, Kind.Line }, zones = 2, zoneA = 2, zoneB = 2, sweep = 4.2f, band = 0.3f },
        new HallSpec { waves = new[] { Kind.Line, Kind.TwoArms, Kind.Arm }, zones = 3, zoneA = 2, zoneB = 1, sweep = 4f, band = 0.35f },
        new HallSpec { waves = new[] { Kind.Arm, Kind.RingOut, Kind.Line }, zones = 3, zoneA = 2, zoneB = 1, sweep = 3.8f, fill = true },
        new HallSpec { waves = new[] { Kind.TwoArms, Kind.RingIn, Kind.Line, Kind.Arm }, zones = 4, zoneA = 1, zoneB = 1, sweep = 3.6f, fill = true },
        new HallSpec { waves = new[] { Kind.Arm, Kind.RingOut, Kind.TwoArms, Kind.RingIn, Kind.Line }, zones = 4, zoneA = 1, zoneB = 1, sweep = 3.2f, fill = true },
    };

    private const float CalmBefore = 1.5f;    // the floor breathes blue before a storey's first wave
    private const float FillHold = 0.25f;     // share of the sweep a filled floor stays red
    private const float WarnSeconds = 0.8f;   // orange ahead of the front
    private const float Forgive = 0.25f;      // a foot this far (m) over a red tile's edge is fine
    private const float TouchTime = 0.1f;

    [Header("Set by the builder")]
    [SerializeField] private Hall[] halls = new Hall[0];
    [SerializeField, Min(0.5f)] private float tileSize = 1.6f;
    [SerializeField, Min(1f)] private float walkSpeed = 4f;
    [SerializeField] private Material dark, calm, safe, warn, hot;

    // The host's state, copied to game players' PCs (LedFloorVisualSync). Round = the storey (from 0).
    public FloorMode Mode { get; set; } = FloorMode.Calm;
    public int Round { get; set; }
    public int Seed { get; set; }
    public int StartMs { get; set; }
    public int SpeedPercent { get; set; } = 100;

    public static int HallCount => Specs.Length;
    public Hall Current => halls[Mathf.Clamp(Round, 0, halls.Length - 1)];
    public Hall At(int index) => halls[Mathf.Clamp(index, 0, halls.Length - 1)];
    public float HalfLength => Current.rows * tileSize * 0.5f;
    private float HalfWidth => Current.columns * tileSize * 0.5f;
    public float RoundTime => TrapClock.Time - StartMs / 1000f;

    private readonly List<Wave> plan = new List<Wave>();
    private readonly List<Vector2> lastZones = new List<Vector2>();
    private (int round, int seed, int speed) planKey = (-1, -1, -1);
    private System.Random planRandom;
    private float planEnd;
    private Tile[] shown;
    private int drawnHall = -1;
    private float touching, nextReport;
    private int soundKey = -1;
    private LedFloorStageController stage;

    public void Configure(Hall[] storeys, float metres, float speed, Material[] looks)
    {
        halls = storeys;
        tileSize = metres;
        walkSpeed = speed;
        dark = looks[0];
        calm = looks[1];
        safe = looks[2];
        warn = looks[3];
        hot = looks[4];
    }

    public bool Ready
    {
        get
        {
            if (halls == null || halls.Length != Specs.Length || dark == null || calm == null || safe == null || warn == null || hot == null)
                return false;
            foreach (Hall h in halls)
                if (h == null || h.frame == null || h.lights == null || h.entry == null || h.exit == null || h.tiles == null ||
                    h.marks == null || h.tiles.Length != h.columns * h.rows || h.marks.Length != h.tiles.Length || h.tiles.Length == 0)
                    return false;
            return true;
        }
    }

    // The first wave of this storey is over: the far elevator arrives (running straight through without
    // using a green tile would otherwise get past the short storeys).
    public bool FirstWaveOver => Mode == FloorMode.Running && plan.Count > 0 && RoundTime >= plan[0].end;

    // How far (m) along the hall the far elevator still is.
    public float MetresToExit(Vector3 world) =>
        Mathf.Max(0f, HalfLength - Current.frame.InverseTransformPoint(world).z);

    // Host: the storey begins now, with new green tiles.
    public void Begin(int round, int seed, float speed)
    {
        Round = Mathf.Clamp(round, 0, Specs.Length - 1);
        Seed = seed;
        SpeedPercent = Mathf.Clamp(Mathf.RoundToInt(speed * 100f), 10, 400);
        StartMs = Mathf.Max(0, Mathf.RoundToInt(TrapClock.Time * 1000f));
        Mode = FloorMode.Running;
        touching = 0f;
        nextReport = Time.time + 0.6f;
    }

    private void Update()
    {
        if (!Ready) return;
        EnsurePlan();
        Draw();
        Judge();
    }

    // ---------- the plan of a storey (the same on every PC for the same numbers) ----------

    private void EnsurePlan()
    {
        var key = (Round, Seed, SpeedPercent);
        if (key != planKey)
        {
            planKey = key;
            plan.Clear();
            planRandom = new System.Random(Seed * 31 + Round);
            planEnd = CalmBefore;
            lastZones.Clear();
            lastZones.Add(new Vector2(0f, -HalfLength));   // the elevator the player comes from
        }
        // The waves go on for as long as the player needs, one after the other from the same draws.
        while (Mode == FloorMode.Running && planEnd <= RoundTime + 0.5f) AddWave();
    }

    private void AddWave()
    {
        HallSpec spec = Specs[Mathf.Clamp(Round, 0, Specs.Length - 1)];
        var wave = new Wave { start = planEnd, sweep = spec.sweep, band = spec.band, fill = spec.fill };
        wave.safe = Zones(planRandom, spec, out float walk);
        wave.arrive = Arrivals(planRandom, spec.waves[plan.Count % spec.waves.Length]);
        // Always enough time to walk there. The clock runs faster on Hard but the player does not,
        // so the walking time is scaled by the clock's speed.
        wave.lead = Mathf.Max(1.8f, (walk / walkSpeed * 1.05f + 0.4f) * SpeedPercent / 100f);
        wave.end = wave.start + wave.lead + wave.sweep * (1f + (wave.fill ? FillHold : wave.band));
        planEnd = wave.end;
        plan.Add(wave);
    }

    private Vector2 Centre(int i)
    {
        int columns = Current.columns;
        return new Vector2((i % columns + 0.5f) * tileSize - HalfWidth, (i / columns + 0.5f) * tileSize - HalfLength);
    }

    // Green spots spread along the hall, the whole row of them shifted each wave.
    // walk = the longest way anyone has to go: from anywhere to the nearest spot, and from each spot
    // of the wave before to one farther along (or the far elevator) - so every wave is a step forward.
    private bool[] Zones(System.Random random, HallSpec spec, out float walk)
    {
        int columns = Current.columns, rows = Current.rows;
        var picked = new bool[columns * rows];
        var centres = new List<Vector2>();
        float gap = rows / (float)spec.zones;
        float shift = (float)random.NextDouble() * gap;
        for (int k = 0; k < spec.zones; k++)
        {
            bool turned = random.Next(2) == 1;
            int w = turned ? spec.zoneB : spec.zoneA, d = turned ? spec.zoneA : spec.zoneB;
            int x0 = random.Next(columns - w + 1);
            int z0 = Mathf.Clamp(Mathf.FloorToInt(shift + k * gap) + random.Next(-1, 2), 0, rows - d);
            for (int z = z0; z < z0 + d; z++)
                for (int x = x0; x < x0 + w; x++) picked[z * columns + x] = true;
            centres.Add(new Vector2((x0 + w * 0.5f) * tileSize - HalfWidth, (z0 + d * 0.5f) * tileSize - HalfLength));
        }
        walk = 0f;
        for (int i = 0; i < picked.Length; i++)
        {
            float near = float.MaxValue;
            foreach (Vector2 c in centres) near = Mathf.Min(near, Vector2.Distance(c, Centre(i)));
            walk = Mathf.Max(walk, near);
        }
        foreach (Vector2 from in lastZones)
        {
            float near = Vector2.Distance(from, new Vector2(0f, HalfLength + 1f));
            foreach (Vector2 c in centres)
                if (c.y > from.y + tileSize * 0.5f) near = Mathf.Min(near, Vector2.Distance(c, from));
            walk = Mathf.Max(walk, near);
        }
        lastZones.Clear();
        lastZones.AddRange(centres);
        return picked;
    }

    private float[] Arrivals(System.Random random, Kind kind)
    {
        var arrive = new float[Current.tiles.Length];
        int turn = random.Next(4);
        bool reverse = random.Next(2) == 1;
        // The outermost tile centres: positions as -1..1 both ways, so the front takes the same time
        // to cross a long hall as a square one.
        float reachX = HalfWidth - tileSize * 0.5f, reachZ = HalfLength - tileSize * 0.5f;
        for (int i = 0; i < arrive.Length; i++)
        {
            Vector2 p = Centre(i);
            p = new Vector2(p.x / reachX, p.y / reachZ);
            float a;
            switch (kind)
            {
                case Kind.Arm:
                case Kind.TwoArms:
                    a = Mathf.Repeat(Mathf.Atan2(p.x, p.y) / (Mathf.PI * 2f) + turn * 0.25f, 1f);
                    if (reverse) a = 1f - a;
                    if (kind == Kind.TwoArms) a = Mathf.Repeat(a * 2f, 1f);
                    break;
                case Kind.Line:
                    float along = turn == 0 ? p.x : turn == 1 ? -p.x : turn == 2 ? p.y : -p.y;
                    a = (along + 1f) * 0.5f;
                    break;
                default:
                    a = Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.y));
                    if (kind == Kind.RingIn) a = 1f - a;
                    break;
            }
            arrive[i] = Mathf.Clamp01(a);
        }
        return arrive;
    }

    // ---------- what each tile is now ----------

    private Wave WaveNow(out int index)
    {
        float t = RoundTime;
        for (index = 0; index < plan.Count; index++)
            if (t < plan[index].end) return t >= plan[index].start ? plan[index] : null;
        return null;
    }

    private Tile Look(Wave wave, int i)
    {
        if (Mode == FloorMode.Calm || wave == null) return Tile.Calm;
        if (wave.safe[i]) return Tile.Safe;
        float front = (RoundTime - wave.start - wave.lead) / wave.sweep;
        float past = front - wave.arrive[i];
        if (past >= 0f) return wave.fill || past < wave.band ? Tile.Hot : Tile.Dark;
        return past > -WarnSeconds / wave.sweep ? Tile.Warn : Tile.Dark;
    }

    private void Draw()
    {
        Hall hall = Current;
        Wave wave = WaveNow(out int index);
        bool first = drawnHall != Round || shown == null || shown.Length != hall.tiles.Length;
        if (first)
        {
            drawnHall = Round;
            shown = new Tile[hall.tiles.Length];
            foreach (Hall h in halls) h.lights.SetActive(h == hall);
        }
        for (int i = 0; i < hall.tiles.Length; i++)
        {
            Tile look = Look(wave, i);
            if (!first && look == shown[i]) continue;
            shown[i] = look;
            hall.tiles[i].sharedMaterial = look == Tile.Hot ? hot : look == Tile.Warn ? warn : look == Tile.Safe ? safe :
                look == Tile.Calm ? calm : dark;
            // A white mark as well as the colour: safe tiles can be told without seeing red / green.
            hall.marks[i].SetActive(look == Tile.Safe);
        }
        // Zones appear: a note. The front starts: a tick.
        int step = wave == null ? 0 : RoundTime < wave.start + wave.lead ? 1 : 2;
        int key = Mode == FloorMode.Running ? 1 + (StartMs % 100000) * 100 + index * 3 + step : 0;
        if (key == soundKey) return;
        soundKey = key;
        if (Mode != FloorMode.Running) return;
        if (step == 1) NaWaBaAudio.PlayTone(index % 4, 0.8f);
        else if (step == 2) NaWaBaAudio.Play(NaWaBaSfx.Countdown, 0.8f);
    }

    // ---------- touching red ----------

    private void Judge()
    {
        ClimbActorController actor = SceneIndex.Get<ClimbActorController>(0);
        if (Mode != FloorMode.Running || actor == null || actor.Frozen || RunnerContact.HostIgnores(actor) ||
            !OnRed(actor.transform.position))
        {
            touching = 0f;
            return;
        }
        touching += Time.deltaTime;
        if (touching < TouchTime || Time.time < nextReport) return;
        nextReport = Time.time + 0.8f;
        touching = 0f;
        if (RunnerContact.Report("led", this)) return;   // a game player's PC: the host decides
        Hit();
    }

    // The runner's PC reported touching red.
    public void HitFromRunner() => Hit();

    private void Hit()
    {
        // Reports from before a restart may still arrive: the calm start of a storey takes no hits.
        if (Mode != FloorMode.Running || RoundTime < CalmBefore) return;
        if (stage == null) stage = SceneIndex.Get<LedFloorStageController>(0);
        if (stage != null && stage.isActiveAndEnabled) stage.OnRedTouched();
    }

    // Over red with the feet and a little around them (jumping does not help).
    private bool OnRed(Vector3 world)
    {
        if (shown == null) return false;
        Vector3 p = Current.frame.InverseTransformPoint(world);
        return Red(p.x, p.z) && Red(p.x - Forgive, p.z) && Red(p.x + Forgive, p.z) &&
               Red(p.x, p.z - Forgive) && Red(p.x, p.z + Forgive);
    }

    private bool Red(float x, float z)
    {
        // Beyond the ends of the hall = in an elevator.
        if (Mathf.Abs(z) > HalfLength || shown.Length != Current.tiles.Length) return false;
        int columns = Current.columns;
        int cx = Mathf.Clamp(Mathf.FloorToInt((x + HalfWidth) / tileSize), 0, columns - 1);
        int cz = Mathf.Clamp(Mathf.FloorToInt((z + HalfLength) / tileSize), 0, Current.rows - 1);
        return shown[cz * columns + cx] == Tile.Hot;
    }
}
