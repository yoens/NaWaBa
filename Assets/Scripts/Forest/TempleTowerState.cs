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
    // Water chamber (rules further down). Only the host advances it, during a playing tick.
    public int pumping = -1;                       // the elephant being steered, -1 none
    public float aimYaw, aimReach = AimStart;      // where its jet lands: degrees off north, metres from the trunk
    public float turnSpeed, reachSpeed;            // eased steering, m/s at the landing point
    public float waterTime, release;               // drifting jars; time left to watch the stone rise
    public float[] water = new float[9];           // lane * 3 + jar, 0..1
    public int lanes;                              // bits: stones raised for good
    public int revision, lastDevice, lastValue, hintUses;
    public int[] idle = new int[5], best = new int[5], usedHints = new int[5];
    [NonSerialized] public int[] facing, code, mirrorAnswer;
    [NonSerialized] public int[] wanted;           // per lane: bits of the jars painted on the roof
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
        // One jar for the first and third elephant, two for the second.
        wanted = new int[3];
        for (int i = 0; i < 3; i++) { int jar = 1 << rng.Next(3); wanted[i] = i == 1 ? 7 & ~jar : jar; }
        eagle = rng.Next(EagleCells.Length);
        mirrorAnswer = SolveLight(eagle);
    }

    public string Capture() => JsonUtility.ToJson(this);
    public void Apply(string snapshot)
    {
        if (string.IsNullOrEmpty(snapshot)) return;
        int previousSeed = seed;
        JsonUtility.FromJsonOverwrite(snapshot,this);
        if (previousSeed != seed || wanted == null) Answers();
    }

    public static bool Has(int mask, int i) => (mask & (1 << i)) != 0;

    // ---------- water chamber: the runner steers an elephant's jet into jars ----------
    // The jet lands where it is aimed and fills the jar under it; every jar of a lane loses water
    // again while it is not being filled. A lane's stone rises for good once all its wanted jars
    // (painted on the roof) are above the line at the same time and the others are nearly empty.
    // 1: standing jars, one wanted. 2: two wanted, one jet. 3: the jars drift sideways.
    public const float FillSeconds = 2.4f, DriftFillSeconds = 5f, FullLine = .75f, StrayLine = .3f;
    public const float MinReach = 2.8f, MaxReach = 12.6f, MaxYaw = 42f, AimStart = 7f;
    private const float AimSpeed = 4.8f, AimEase = 16f, WatchSeconds = 2.6f;

    public bool LaneDone(int lane) => Has(lanes,lane);
    public bool Jetting => pumping >= 0 && release <= 0;

    // Where a jet aimed like this comes down (local x, z of the temple).
    public static Vector2 Landing(int lane, float yaw, float reach) =>
        new Vector2(TempleTowerView.StoneX[lane] + Mathf.Sin(yaw * Mathf.Deg2Rad) * reach, TempleTowerView.TrunkZ + Mathf.Cos(yaw * Mathf.Deg2Rad) * reach);

    // The jar the jet falls into now, -1 none.
    public int JarUnderJet()
    {
        if (!Jetting) return -1;
        Vector2 at = Landing(pumping,aimYaw,aimReach);
        for (int j = 0; j < 3; j++)
            if (Vector2.Distance(at,TempleTowerView.JarAt(pumping,j,waterTime)) < TempleTowerView.JarCatch) return j;
        return -1;
    }

    // 0..1 while the lane is being worked on: its lowest wanted jar, held down by water in the others.
    public float LaneLevel(int lane)
    {
        float least = 1, stray = 0;
        for (int j = 0; j < 3; j++)
            if (Has(wanted[lane],j)) least = Mathf.Min(least,water[lane * 3 + j] / FullLine);
            else stray = Mathf.Max(stray,water[lane * 3 + j]);
        return Mathf.Clamp01(least - stray);
    }

    // One playing step; steer = the runner's keys (x turn, y nearer / farther). True: a stone was raised.
    public bool AdvanceWater(float dt, Vector2 steer)
    {
        waterTime += dt;
        if (pumping >= 0 && release > 0)
        {
            release -= dt;
            if (release <= 0) { release = 0; pumping = -1; }
        }
        else if (pumping >= 0)
        {
            turnSpeed = Mathf.MoveTowards(turnSpeed,steer.x * AimSpeed,AimEase * dt);
            reachSpeed = Mathf.MoveTowards(reachSpeed,steer.y * AimSpeed,AimEase * dt);
            // The same speed over the water near and far.
            aimYaw = Mathf.Clamp(aimYaw + turnSpeed / aimReach * Mathf.Rad2Deg * dt,-MaxYaw,MaxYaw);
            aimReach = Mathf.Clamp(aimReach + reachSpeed * dt,MinReach,MaxReach);
        }
        int under = JarUnderJet();
        for (int lane = 0; lane < 3; lane++)
        {
            if (LaneDone(lane)) continue;
            for (int j = 0; j < 3; j++)
            {
                int i = lane * 3 + j;
                water[i] = lane == pumping && j == under ? Mathf.Min(1,water[i] + dt / (lane == 2 ? DriftFillSeconds : FillSeconds)) : Mathf.Max(0,water[i] - dt / 12f);
            }
        }
        if (under < 0 || !Ready(pumping)) return false;
        lanes |= 1 << pumping;
        for (int j = 0; j < 3; j++) water[pumping * 3 + j] = Has(wanted[pumping],j) ? 1 : 0;
        release = WatchSeconds;
        int stones = 0; for (int i = 0; i < 3; i++) if (LaneDone(i)) stones++;
        Progress(2,stones);
        lastDevice = (int)TempleDevice.Lever * 10 + pumping; lastValue = 2;
        revision++; Changed?.Invoke(revision,lastDevice,lastValue);
        return true;
    }
    private bool Ready(int lane)
    {
        for (int j = 0; j < 3; j++)
            if (Has(wanted[lane],j) ? water[lane * 3 + j] < FullLine : water[lane * 3 + j] >= StrayLine) return false;
        return true;
    }

    // The keys that bring the jet onto a jar (automatic play in the editor).
    public Vector2 SteerTo(int jar)
    {
        Vector2 d = TempleTowerView.JarAt(pumping,jar,waterTime + .15f) - new Vector2(TempleTowerView.StoneX[pumping],TempleTowerView.TrunkZ);
        float side = (Mathf.Atan2(d.x,d.y) - aimYaw * Mathf.Deg2Rad) * aimReach, far = d.magnitude - aimReach;
        return new Vector2(Mathf.Clamp((side - turnSpeed * .1f) * 3,-1,1),Mathf.Clamp((far - reachSpeed * .1f) * 3,-1,1));
    }
    // The jar to fill next: the one being filled until it is brim-full, then the emptiest wanted one.
    public int NextJar()
    {
        int under = JarUnderJet(), best = 0; float least = 9;
        if (under >= 0 && Has(wanted[pumping],under) && water[pumping * 3 + under] < 1) return under;
        for (int j = 0; j < 3; j++)
            if (Has(wanted[pumping],j) && water[pumping * 3 + j] < least) { least = water[pumping * 3 + j]; best = j; }
        return best;
    }

    // The runner stood on the far landing: the crossing is done.
    public bool CrossWater()
    {
        if (fire != 3 || Has(solved,1) || lanes != 7) return false;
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
            case TempleDevice.Lever: return fire == 3 && !Has(solved,1) && !LaneDone(n) && (n == 0 || LaneDone(n-1));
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
                if (pumping == n) { pumping = -1; value = 0; break; }
                pumping = n; release = 0; aimYaw = 0; aimReach = AimStart; turnSpeed = reachSpeed = 0;
                value = 1; break;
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
