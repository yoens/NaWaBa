using System;
using System.Collections.Generic;
using UnityEngine;

// Prototype B of the jungle temple (NAWABA_SPEC_JungleTemple.md): the clues are painted on the
// chamber roofs and only read from the watchtower in the hub, the devices sit under those roofs.
// Rooms: 0 vine gate, 1 guardians (A), 2 water (B), 3 light (C), 4 hub altar.
// Puzzle bits (solved, tablets, sockets): 0 = guardians, 1 = water, 2 = light.
[Serializable]
public sealed class TempleTowerState : IStageStatePart
{
    public int seed, fire, bag, sockets, solved, pages, escaped, exitOpen, journal, focus = -1;
    public int[] statues = new int[4], mirrors = new int[6], dials = new int[3];
    // Elephant trunks in the water chamber: 0 lowered (no water), 1 near, 2 middle, 3 far jar.
    public int[] trunks = new int[3];
    // Only the host advances the pump and the filling jars during a playing tick.
    public int pumping = -1;
    public float pumpTime;
    public float[] pourTime = new float[3];
    public float Pressure => Mathf.PingPong(pumpTime * (.75f + .16f * pumping),3f);
    public int AimedJar => 1 + Mathf.Min(2,Mathf.FloorToInt(Pressure));
    public void AdvanceWater(float dt)
    {
        if (pumping >= 0) pumpTime = Mathf.Repeat(pumpTime + dt,6f / (.75f + .16f * pumping));
        for (int i=0;i<3;i++)
            if (trunks[i] != 0) pourTime[i] = Mathf.Min(3.5f,pourTime[i]+dt);
    }
    public int revision, lastDevice, lastValue, hintUses;
    public int[] idle = new int[5], best = new int[5], usedHints = new int[5];
    [NonSerialized] public int[] facing, code, mirrorAnswer;
    [NonSerialized] public int[] jars;
    [NonSerialized] public int eagle;
    public event Action<int,int,int> Changed;

    // Light chamber grid: x east, y north, cells -2..2. The beam falls in at Source heading north.
    // The room is solved when the beam crosses every mirror tile (turned by the mirror, or straight
    // over a lowered one) and then reaches the eagle (2026-12-18 user: reaching the eagle alone
    // used to count). Mirror 6 sits at (0,1) (was (-1,1)): with these cells each eagle spot has
    // exactly one such setting (checked over all 729).
    public static readonly Vector2Int Source = new Vector2Int(0,-3);
    public static readonly Vector2Int[] MirrorCells = {
        new Vector2Int(0,0), new Vector2Int(2,-2), new Vector2Int(1,0),
        new Vector2Int(2,1), new Vector2Int(1,-2), new Vector2Int(0,1) };
    // Where the eagle may stand: north, west, east, north-east of north.
    public static readonly Vector2Int[] EagleCells = {
        new Vector2Int(0,3), new Vector2Int(-3,1), new Vector2Int(3,0), new Vector2Int(1,3) };
    public const int MirrorSlash = 0, MirrorBackslash = 1, MirrorDown = 2;

    public Vector2Int Eagle => EagleCells[eagle];

    public static TempleTowerState New(int seed)
    {
        var s = new TempleTowerState { seed = seed };
        s.Answers();
        var rng = new System.Random(seed ^ 0x6b1d);
        for (int i = 0; i < 4; i++) s.statues[i] = (s.facing[i] + rng.Next(1,4)) % 4;
        // A start that already lights the eagle would skip the room: keep drawing.
        do { for (int i = 0; i < 6; i++) s.mirrors[i] = rng.Next(3); }
        while (s.LightDone());
        for (int i = 0; i < 3; i++) s.dials[i] = (s.code[i] + 1) % 4;
        return s;
    }

    private void Answers()
    {
        var rng = new System.Random(seed ^ 3 ^ 0x2c47);
        facing = new int[4]; code = new int[3];
        for (int i = 0; i < 4; i++) facing[i] = rng.Next(4);
        for (int i = 0; i < 3; i++) code[i] = rng.Next(4);
        jars = new int[3];
        for (int i = 0; i < 3; i++) jars[i] = rng.Next(3);
        eagle = rng.Next(EagleCells.Length);
        mirrorAnswer = SolveLight(eagle);
    }

    public string Capture() => JsonUtility.ToJson(this);
    public void Apply(string snapshot)
    {
        if (string.IsNullOrEmpty(snapshot)) return;
        int previousSeed = seed;
        JsonUtility.FromJsonOverwrite(snapshot,this);
        if (previousSeed != seed || jars == null) Answers();
    }

    public static bool Has(int mask, int i) => (mask & (1 << i)) != 0;

    // ---------- water chamber: elephants pour water into jars ----------
    // Each elephant's trunk height sends its jet into the near, middle or far jar of its lane; the
    // right jar (seeded, painted on the roof) raises that lane's stepping stone. The jars and
    // stones are drawn by the view; the state only knows where each trunk points.
    public bool StoneUp(int lane) => trunks[lane] == jars[lane] + 1;

    // The runner stood on the far landing: the crossing is done.
    public bool JarFull(int lane) => StoneUp(lane) && pourTime[lane] >= 1.6f;

    public bool CrossWater()
    {
        if (fire != 3 || Has(solved,1) || !JarFull(0) || !JarFull(1) || !JarFull(2)) return false;
        Solve(1);
        lastDevice = (int)TempleDevice.Lever * 10 + 9; lastValue = solved;
        revision++; Changed?.Invoke(revision,lastDevice,lastValue);
        return true;
    }
    // Follows the beam through the grid; returns the border cell it leaves by
    // (Source when it loops). path (optional) gets every cell, the source first.
    public Vector2Int Trace(List<Vector2Int> path) => Trace(mirrors, path);
    public static Vector2Int Trace(int[] states, List<Vector2Int> path)
    {
        Vector2Int p = Source, d = Vector2Int.up;
        path?.Clear(); path?.Add(p);
        for (int guard = 0; guard < 64; guard++)
        {
            p += d;
            path?.Add(p);
            if (Mathf.Abs(p.x) > 2 || Mathf.Abs(p.y) > 2) return p;
            int m = Array.IndexOf(MirrorCells, p);
            if (m < 0) continue;
            if (states[m] == MirrorSlash) d = new Vector2Int(d.y, d.x);
            else if (states[m] == MirrorBackslash) d = new Vector2Int(-d.y, -d.x);
        }
        return Source;
    }

    // Solved: the beam crossed every mirror tile and then reached the eagle.
    public bool LightDone() => LightDone(mirrors, Eagle);
    public static bool LightDone(int[] states, Vector2Int eagleCell)
    {
        var path = new List<Vector2Int>();
        return Trace(states, path) == eagleCell && TilesOnPath(path) == MirrorCells.Length;
    }

    // How many mirror tiles the beam crosses now.
    public int MirrorTilesLit()
    {
        var path = new List<Vector2Int>();
        Trace(path);
        return TilesOnPath(path);
    }

    private static int TilesOnPath(List<Vector2Int> path)
    {
        int n = 0;
        foreach (Vector2Int c in MirrorCells) if (path.Contains(c)) n++;
        return n;
    }

    // The first (in counting order) mirror setting that solves the room for the eagle cell.
    private static int[] SolveLight(int target)
    {
        var states = new int[MirrorCells.Length];
        for (int n = 0; n < 729; n++)
        {
            int v = n;
            for (int i = 0; i < states.Length; i++) { states[i] = v % 3; v /= 3; }
            if (LightDone(states, EagleCells[target])) return (int[])states.Clone();
        }
        return states;
    }

    public bool Can(TempleDevice kind, int n)
    {
        switch (kind)
        {
            case TempleDevice.Torch: return !Has(bag,0) && fire != 3;
            case TempleDevice.Brazier: return Has(bag,0) && !Has(fire,n);
            case TempleDevice.Statue: return fire == 3 && !Has(solved,0);
            case TempleDevice.Lever: return fire == 3 && !Has(solved,1) && !JarFull(n) && (n == 0 || JarFull(n-1));
            case TempleDevice.Mirror: return fire == 3 && !Has(solved,2);
            case TempleDevice.Tablet: return Has(solved,n) && !Has(sockets,n) && !Has(bag,n+1);
            case TempleDevice.Socket: return Has(bag,n+1) && !Has(sockets,n);
            case TempleDevice.Dial: return sockets == 7 && exitOpen == 0;
            case TempleDevice.Readable: return fire == 3 && n < 3;
            case TempleDevice.Hint: return true;
        }
        return false;
    }

    // Journal pages: 0-2 roof clues (guardians, water, light), 3-5 dial clues on the same roofs,
    // 6 monkey mosaic, 7 fire, 8-10 rooms solved.
    public int PageOf(int post) => post;

    public bool Use(TempleDevice kind, int n, int room)
    {
        if (!Can(kind,n)) return false;
        int value;
        switch (kind)
        {
            case TempleDevice.Torch: bag |= 1; value = bag; break;
            case TempleDevice.Brazier:
                fire |= 1 << n; value = fire; idle[0] = 0;
                if (fire == 3) { bag &= ~1; } break;
            case TempleDevice.Statue:
                value = statues[n] = (statues[n] + 1) % 4;
                int correct = 0;
                for (int i = 0; i < 4; i++) if (statues[i] == facing[i]) correct++;
                Progress(1,correct); if (correct == 4) Solve(0); break;
            case TempleDevice.Lever:
                if (pumping != n)
                {
                    pumping = n; pumpTime = 0; trunks[n] = 0; pourTime[n] = 0;
                    value = 0; break;
                }
                value = trunks[n] = AimedJar;
                pumping = -1; pourTime[n] = 0;
                int stones = 0;
                for (int i = 0; i < 3; i++) if (StoneUp(i)) stones++;
                Progress(2,stones); break;
            case TempleDevice.Mirror:
                value = mirrors[n] = (mirrors[n] + 1) % 3;
                MirrorChanged(); break;
            case TempleDevice.Tablet: bag |= 1 << (n+1); value = bag; break;
            case TempleDevice.Socket: sockets |= 1 << n; bag &= ~(1 << (n+1)); idle[4] = 0; value = sockets; break;
            case TempleDevice.Dial:
                value = dials[n] = (dials[n] + 1) % 4;
                if (Matches()) exitOpen = 1;
                break;
            case TempleDevice.Readable: value = pages |= 1 << PageOf(n); break;
            case TempleDevice.Hint:
                value = Math.Min(3, idle[room] / 240);
                if (value > 0) { hintUses++; usedHints[room] = Math.Max(usedHints[room], value); }
                // The light room's last hint sets one wrong mirror right instead of telling it.
                if (value == 3 && room == 3 && !Has(solved,2))
                    for (int i = 0; i < mirrors.Length; i++)
                        if (mirrors[i] != mirrorAnswer[i]) { mirrors[i] = mirrorAnswer[i]; MirrorChanged(); break; }
                break;
            default: return false;
        }
        lastDevice = (int)kind * 10 + n; lastValue = value;
        revision++;   // not inside ?.Invoke: with no listener C# would skip the increment
        Changed?.Invoke(revision, lastDevice, value);
        return true;
    }

    private void MirrorChanged()
    {
        var path = new List<Vector2Int>();
        Vector2Int exit = Trace(path);
        int lit = 0;
        for (int i = 0; i < MirrorCells.Length; i++) if (path.Contains(MirrorCells[i]) && mirrors[i] != MirrorDown) lit++;
        Progress(3, lit);
        if (exit == Eagle && TilesOnPath(path) == MirrorCells.Length) Solve(2);
    }

    private void Progress(int room, int value)
    {
        if (value > best[room]) { best[room] = value; idle[room] = 0; }
    }
    private void Solve(int puzzle) { solved |= 1 << puzzle; idle[puzzle + 1] = 0; }
    private bool Matches()
    {
        for (int i = 0; i < 3; i++) if (dials[i] != code[i]) return false;
        return true;
    }
}
