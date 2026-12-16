using System;
using System.Collections.Generic;
using UnityEngine;

public interface IStageStatePart { string Capture(); void Apply(string snapshot); }

public enum TempleDevice { Torch, Brazier, Statue, Lever, Mirror, Tablet, Socket, Dial, Readable, Hint }

[Serializable]
public sealed class TemplePuzzleState : IStageStatePart
{
    public int seed, fire, bag, sockets, solved, pages, trick, escaped, exitOpen, ticks, journal, focus = -1;
    public int[] statues = new int[4], mirrors = new int[4], dials = new int[3];
    public int valves, seenLight, revision, lastDevice, lastValue, hintUses;
    public int[] idle = new int[5], best = new int[5], usedHints = new int[5];
    [NonSerialized] public int[] facing, code;
    [NonSerialized] public int waterMask, trickSlot, trickAnswer, rotation, flip;
    public event Action<int,int,int> Changed;

    public static TemplePuzzleState New(int seed)
    {
        var s = new TemplePuzzleState { seed = seed };
        s.Answers();
        var rng = new System.Random(seed ^ 0x271e);
        for (int i = 0; i < 4; i++)
        {
            s.statues[i] = (s.facing[i] + rng.Next(1,4)) % 4;
            s.mirrors[i] = rng.Next(8);
        }
        // A vertical first mirror sends the initial beam straight past the puzzle.
        s.mirrors[0] = s.rotation * 2;
        return s;
    }

    private void Answers()
    {
        var rng = new System.Random(seed ^ 3 ^ 0x51af);
        facing = new int[4]; code = new int[3];
        for (int i = 0; i < 4; i++) facing[i] = rng.Next(4);
        for (int i = 0; i < 3; i++) code[i] = rng.Next(4);
        waterMask = rng.Next(1,8); rotation = rng.Next(4); flip = rng.Next(2);
        trickSlot = rng.Next(3); trickAnswer = (code[trickSlot] + rng.Next(1,4)) % 4;
    }

    public string Capture() => JsonUtility.ToJson(this);
    public void Apply(string snapshot)
    {
        if (string.IsNullOrEmpty(snapshot)) return;
        JsonUtility.FromJsonOverwrite(snapshot,this);
        Answers();
    }
    public static bool Has(int mask, int i) => (mask & (1 << i)) != 0;
    public static int Level(int mask, int bowl) =>
        (Has(mask,bowl) ? 2 : 0) + (Has(mask,(bowl + 2) % 3) ? 1 : 0);

    public Vector2Int Grid(Vector2Int p)
    {
        if (flip == 1) p.x = -p.x;
        for (int i = 0; i < rotation; i++) p = new Vector2Int(p.y,-p.x);
        return p;
    }
    private static readonly Vector2Int[] LocalMirrors = {
        new Vector2Int(-2,-1), new Vector2Int(2,-1), new Vector2Int(2,1), new Vector2Int(-1,1) };
    public Vector2Int MirrorCell(int n) => Grid(LocalMirrors[n]);
    public Vector2Int Receiver => Grid(new Vector2Int(-1,3));
    private static readonly Vector2Int[] Steps = { Vector2Int.up, new Vector2Int(1,1), Vector2Int.right,
        new Vector2Int(1,-1), Vector2Int.down, new Vector2Int(-1,-1), Vector2Int.left, new Vector2Int(-1,1) };

    public bool Trace(List<Vector2Int> path, out int touched)
    {
        Vector2Int p = Grid(new Vector2Int(-2,-3));
        int dir = rotation * 2;
        path.Clear(); path.Add(p); touched = 0;
        var visited = new HashSet<(Vector2Int,int)>();
        while (visited.Add((p,dir)))
        {
            p += Steps[dir];
            path.Add(p);
            if (p == Receiver) return true;
            if (Mathf.Abs(p.x) > 3 || Mathf.Abs(p.y) > 3) break;
            for (int i = 0; i < 4; i++)
                if (p == MirrorCell(i))
                {
                    touched |= 1 << i;
                    dir = (2 * mirrors[i] - dir + 16) % 8;
                    break;
                }
        }
        return false;
    }

    public bool Can(TempleDevice kind,int n)
    {
        switch (kind)
        {
            case TempleDevice.Torch: return !Has(bag,0) && fire != 3;
            case TempleDevice.Brazier: return Has(bag,0) && !Has(fire,n);
            case TempleDevice.Statue: return fire == 3 && !Has(solved,0);
            case TempleDevice.Lever: return fire == 3 && !Has(solved,1);
            case TempleDevice.Mirror: return fire == 3 && !Has(solved,2);
            case TempleDevice.Tablet: return Has(solved,n) && !Has(sockets,n) && !Has(bag,n+1);
            case TempleDevice.Socket: return Has(bag,n+1) && !Has(sockets,n);
            case TempleDevice.Dial: return sockets == 7 && exitOpen == 0;
            case TempleDevice.Readable: return n < 3 || n == 6 || Has(solved,n-3);
            case TempleDevice.Hint: return true;
        }
        return false;
    }

    public bool Use(TempleDevice kind,int n,int room)
    {
        if (!Can(kind,n)) return false;
        int value;
        switch (kind)
        {
            case TempleDevice.Torch: bag |= 1; value = bag; break;
            case TempleDevice.Brazier:
                fire |= 1 << n; value = fire; idle[0] = 0;
                if (fire == 3) { bag &= ~1; pages |= 1 << 7; } break;
            case TempleDevice.Statue:
                value = statues[n] = (statues[n]+1)%4;
                int correct = 0;
                for(int i=0;i<4;i++) if(statues[i]==facing[i]) correct++;
                Progress(1,correct); if(correct==4) Solve(0); break;
            case TempleDevice.Lever:
                valves ^= 1 << n; value = valves;
                int bowls = 0;
                for (int i=0;i<3;i++) if(Level(valves,i)==Level(waterMask,i)) bowls++;
                Progress(2,bowls); if(valves==waterMask) Solve(1); break;
            case TempleDevice.Mirror:
                value = mirrors[n] = (mirrors[n]+1)%8;
                bool hit = Trace(new List<Vector2Int>(), out int touched);
                seenLight |= touched; Progress(3,Count(touched)); if(hit) Solve(2); break;
            case TempleDevice.Tablet: bag |= 1 << (n+1); value = bag; break;
            case TempleDevice.Socket: sockets |= 1 << n; bag &= ~(1 << (n+1)); idle[4]=0; value=sockets; break;
            case TempleDevice.Dial:
                value = dials[n] = (dials[n]+1)%4;
                if (Matches())
                {
                    if (trick==0)
                    {
                        trick=1; idle[4]=0;
                        dials[trickSlot]=(code[trickSlot]+1)%4;
                        if(dials[trickSlot]==trickAnswer) dials[trickSlot]=(trickAnswer+1)%4;
                    }
                    else exitOpen=1;
                }
                break;
            case TempleDevice.Readable: pages |= 1 << n; value=pages; break;
            case TempleDevice.Hint:
                value=Math.Min(3,idle[room]/240);
                if(value>0) { hintUses++; usedHints[room]=Math.Max(usedHints[room],value); } break;
            default: return false;
        }
        lastDevice=(int)kind*10+n; lastValue=value; revision++; Changed?.Invoke(revision,lastDevice,value);
        return true;
    }

    private static int Count(int mask)
    {
        int n=0; while(mask!=0){ n+=mask&1; mask>>=1; } return n;
    }
    private void Progress(int room,int value)
    {
        if(value>best[room]) { best[room]=value; idle[room]=0; }
    }
    private void Solve(int room) { solved |= 1<<room; idle[room+1]=0; pages |= 1<<(8+room); }
    private bool Matches()
    {
        for(int i=0;i<3;i++) if(dials[i]!=(trick!=0 && i==trickSlot ? trickAnswer : code[i])) return false;
        return true;
    }
}
