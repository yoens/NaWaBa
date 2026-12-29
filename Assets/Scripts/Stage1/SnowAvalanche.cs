using System.Collections.Generic;
using UnityEngine;

// Stage 1 (2026-12-29, user request "more of a game"): every few seconds an avalanche comes down the
// whole slope. The ground shakes first; whoever is not close behind a rock when it passes is swept
// away. The rock someone hid behind cracks, and in the end breaks - so nobody can stay in one place.
//
// The host runs the times and the rocks. Game players' PCs get them (SnowVisualSync) and roll the
// front on between two messages; the runner's PC sees whether it is caught and reports it
// (RunnerContact "avalanche"), like a snowball. Added by SnowSlope; everything here is made at run time.
[DefaultExecutionOrder(120)]   // the shake goes on top of the follow camera
public sealed class SnowAvalanche : MonoBehaviour
{
    private const float Speed = 36f;            // m/s
    private const float Body = 12f;             // metres of snow behind the front
    private const float CaughtAfter = 0.1f;     // s in the snow
    private const float SteepQuiet = 0.75f;     // shorter pauses in the upper part
    private const int Puffs = 120, Mists = 30;

    private SnowSlope slope;
    private float quiet = 4f, warning = 2.4f;
    private int rockHits = 2;

    private bool warned, passed;
    private float timer, exposed, nextReport, nextDrop;
    private SnowSlope.Blocker hiding;           // the rock the runner was behind as it came

    public bool Rolling { get; private set; }
    public float Front { get; private set; }    // metres down from the top edge
    public bool Warning => warned;
    public bool Moving { get; set; }            // false while paused (a handoff)
    // The runner has got through this many without being caught.
    public int Survived { get; private set; }
    // On its way and not past the runner yet (on every PC).
    public bool Coming => warned || Rolling && Front - Body < RunnerAt;
    private float RunnerAt
    {
        get
        {
            Transform runner = slope.Target != null ? slope.Target : ShownCharacter.Current;
            return runner != null ? slope.FromTop(runner.position) : 0f;
        }
    }

    private float Toe => slope.SlopeLength * (1f - SnowSlope.SafeShare);     // it comes to rest here

    internal void Init(SnowSlope owner)
    {
        slope = owner;
        timer = 1f;
        BuildLook();
    }

    public void Configure(float quietSeconds, float warningSeconds, int hits)
    {
        quiet = Mathf.Max(1f, quietSeconds);
        warning = Mathf.Max(0.5f, warningSeconds);
        rockHits = Mathf.Max(1, hits);
    }

    public void Clear()
    {
        warned = Rolling = passed = false;
        timer = 1f;
        exposed = 0f;
        hiding = null;
        Survived = 0;
    }

    // ---------- rules ----------

    private void FixedUpdate()
    {
        if (!Moving) return;
        float dt = Time.fixedDeltaTime;
        if (Rolling) Front += Speed * dt;
        if (slope.RemoteBalls)
        {
            if (warned) timer = Mathf.Max(0f, timer - dt);
            Judge(LocalRunner, dt);
            return;
        }
        Transform runner = slope.Target;
        if (runner == null) return;
        float at = slope.FromTop(runner.position), length = slope.SlopeLength;

        if (Rolling)
        {
            // Loose snowballs stay behind it, not close to the runner.
            if (slope.Running && Front > nextDrop && nextDrop < at - 24f)
            {
                slope.SpawnOnSlope(nextDrop);
                nextDrop += slope.BallGap;
            }
            if (!passed && Front >= at)
            {
                passed = true;
                hiding = at < Toe && at > 0f ? slope.ShelterAt(runner.position) : null;
                timer = quiet * (at < length * (1f - SnowSlope.SteepShare) ? SteepQuiet : 1f);
            }
            if (hiding != null && Front - Body > at)
            {
                if (slope.Running)
                {
                    Survived++;
                    Strike(hiding);
                }
                hiding = null;
            }
            if (Front - Body > Toe) Rolling = false;
        }
        if (!slope.Running) return;

        if (warned)
        {
            timer -= dt;
            if (timer > 0f) return;
            warned = false;
            Rolling = true;
            passed = false;
            Front = -2f;
            nextDrop = 6f;
        }
        else if (!Rolling || passed)
        {
            // Nobody up there yet: it waits.
            if (!Rolling && at > Toe + 3f) return;
            timer -= dt;
            if (timer <= 0f && !Rolling)
            {
                warned = true;
                timer = warning;
            }
        }
        ClimbActorController actor = HostRunner;
        if (!RunnerContact.HostIgnores(actor)) Judge(actor, dt);
    }

    private void Strike(SnowSlope.Blocker rock)
    {
        if (!rock.Standing) return;
        int taken = rock.rock.Taken + 1;
        bool breaks = taken >= rockHits;
        ShowRock(rock, taken, breaks);
        StageSound.Cue(breaks ? "Floor_Collapse_Impact" : "Floor_Crack", rock.rock.transform.position);
    }

    private void ShowRock(SnowSlope.Blocker rock, int taken, bool broken)
    {
        Vector3 at = rock.rock.transform.position + slope.Normal * 0.8f;
        if (!rock.rock.Show(taken, broken) || taken == 0) return;
        slope.Burst(at, broken ? 1.3f : 0.7f, broken ? 14 : 5, RuntimeMaterials.Lit(RockColor));
    }

    private void Judge(ClimbActorController actor, float dt)
    {
        bool caught = false;
        if (actor != null && !actor.Frozen && Rolling)
        {
            Vector3 p = actor.transform.position;
            float at = slope.FromTop(p);
            caught = at > 0.3f && at < Toe && at <= Front && at >= Front - Body && slope.ShelterAt(p) == null;
        }
        exposed = caught ? exposed + dt : 0f;
        if (exposed < CaughtAfter || Time.time < nextReport) return;
        nextReport = Time.time + 0.4f;
        if (!RunnerContact.Report("avalanche", slope)) slope.Sweep();
    }

    private ClimbActorController character;
    private ClimbActorController Character
    {
        get
        {
            if (character == null) character = SceneIndex.Get<ClimbActorController>(0);
            return character;
        }
    }
    private ClimbActorController HostRunner => Character;
    // A game player's PC: its own character while it is the runner.
    private ClimbActorController LocalRunner => RunnerContact.Reporter != null ? Character : null;

    // ---------- for game players' PCs (SnowVisualSync) ----------

    internal int Mode => (warned ? 1 : 0) | (Rolling ? 2 : 0) | (Moving ? 4 : 0);
    internal int FrontSent => Mathf.Clamp(Mathf.RoundToInt((Front + 10f) * 10f), 0, 4095);
    internal int TimerSent => Mathf.Clamp(Mathf.RoundToInt((warned ? timer / warning : 0f) * 60f), 0, 60);

    internal void Receive(int mode, int front, int left)
    {
        bool was = Rolling;
        warned = (mode & 1) != 0;
        Rolling = (mode & 2) != 0;
        Moving = (mode & 4) != 0;
        float at = front / 10f - 10f;
        // Between two messages this PC rolls it on by itself.
        if (!was || !Moving || Mathf.Abs(at - Front) > 6f) Front = at;
        timer = left / 60f * warning;
    }

    internal void ReceiveRock(int index, int state) =>
        ShowRock(slope.Rocks[index], state & 7, (state & 8) != 0);
    internal int RockSent(int index)
    {
        SnowObstacle rock = slope.Rocks[index].rock;
        return Mathf.Min(rock.Taken, 7) | (rock.Broken ? 8 : 0);
    }

    // ---------- look and sound ----------

    private static readonly Color RockColor = new Color(0.42f, 0.44f, 0.5f);
    private static readonly Color[] SnowColors =
        { new Color(0.95f, 0.98f, 1f), new Color(0.78f, 0.86f, 0.96f), new Color(0.62f, 0.73f, 0.88f) };

    private struct Puff { public Transform t; public float across, lag, size, phase; }

    private readonly List<Puff> puffs = new List<Puff>();
    private readonly List<Transform> lee = new List<Transform>();   // the safe snow behind each rock
    private Transform look;
    private SceneSound rumble;
    private Transform rumbleAt;
    private Camera view;

    private void BuildLook()
    {
        look = new GameObject("Avalanche").transform;
        look.SetParent(transform, false);
        rumbleAt = new GameObject("Rumble").transform;
        rumbleAt.SetParent(transform, false);
        Material glass = Resources.Load<Material>("NaWaBaSeeThrough");
        Material mist = Glass(glass, new Color(0.9f, 0.95f, 1f, 0.2f)), safe = Glass(glass, new Color(0.05f, 0.42f, 0.95f, 0.62f));
        var random = new System.Random(5);
        float half = slope.LaneWidth * 0.5f + Mathf.Min(6f, slope.SideWidth);
        float Next(float a, float b) => a + (b - a) * (float)random.NextDouble();
        for (int i = 0; i < Puffs + (mist != null ? Mists : 0); i++)
        {
            bool isMist = i >= Puffs;
            Transform t = Ball(look, isMist ? mist : RuntimeMaterials.Lit(SnowColors[i % 3]));
            puffs.Add(new Puff
            {
                t = t, across = Next(-half, half), lag = isMist ? Next(1f, Body + 3f) : Mathf.Pow(Next(0f, 1f), 1.4f) * Body,
                size = isMist ? Next(2.2f, 3.6f) : Next(0.8f, 1.9f), phase = Next(0f, 6.28f)
            });
        }
        foreach (SnowSlope.Blocker rock in slope.Rocks)
        {
            Transform t = Ball(transform, safe, PrimitiveType.Cube);
            t.name = "Lee";
            t.localScale = new Vector3(rock.xMax - rock.xMin, 0.02f, 2.8f);
            t.SetPositionAndRotation(slope.SurfacePoint((rock.xMin + rock.xMax) * 0.5f, rock.toTop + 1.4f) + slope.Normal * 0.05f, slope.Tilt);
            t.gameObject.SetActive(false);
            lee.Add(t);
        }
        look.gameObject.SetActive(false);
    }

    private static Material Glass(Material template, Color color)
    {
        if (template == null) return null;
        var made = new Material(template);
        made.SetColor("_BaseColor", color);
        return made;
    }

    private static Transform Ball(Transform parent, Material material, PrimitiveType shape = PrimitiveType.Sphere)
    {
        GameObject go = GameObject.CreatePrimitive(shape);
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        Renderer r = go.GetComponent<Renderer>();
        r.sharedMaterial = material != null ? material : RuntimeMaterials.Lit(Color.white);
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go.transform;
    }

    private void LateUpdate()
    {
        if (slope == null) return;
        bool shown = warned || Rolling;
        if (look.gameObject.activeSelf != shown) look.gameObject.SetActive(shown);
        float at = RunnerAt;
        bool coming = Coming;
        for (int i = 0; i < lee.Count; i++)
        {
            bool on = coming && slope.Rocks[i].Standing && slope.Rocks[i].fromTop < Toe && slope.Rocks[i].toTop > at - 40f;
            if (lee[i].gameObject.activeSelf != on) lee[i].gameObject.SetActive(on);
        }
        if (!shown) return;

        if (view == null || !view.isActiveAndEnabled) view = Camera.main;
        Vector3 eye = view != null ? view.transform.position : Vector3.one * 9999f;
        float gather = warned ? 1f - Mathf.Clamp01(timer / warning) : 1f;
        foreach (Puff p in puffs)
        {
            // While it gathers, the snow stands and trembles at the edge of the summit.
            float s = Rolling ? Front - p.lag : -p.lag * 0.5f;
            float size = p.size * (Rolling ? 1f : gather);
            size *= Mathf.Clamp01((Toe - s) / 7f);
            if (Rolling) size *= Wake(p.across, s);
            float bob = Mathf.Sin(Time.time * (Rolling ? 11f : 26f) + p.phase);
            Vector3 place = s < 0f
                ? slope.SurfacePoint(p.across, 0f) + new Vector3(0f, 0f, -s)
                : slope.SurfacePoint(p.across, s);
            // Never a wall of snow right in front of the camera.
            size = Mathf.Min(size, Mathf.Max(0f, Vector3.Distance(place, eye) - 1.5f) * 0.4f);
            p.t.localScale = Vector3.one * Mathf.Max(0.001f, size * 2f);
            p.t.position = place + slope.Normal * (size * 0.45f + bob * (Rolling ? 0.4f : 0.08f) * size);
        }

        float near = Rolling ? Mathf.Clamp01(1f - Mathf.Max(0f, Mathf.Abs(Front - Body * 0.5f - at) - Body * 0.5f) / 60f) : 0.25f * gather;
        rumbleAt.position = slope.SurfacePoint(0f, Rolling ? Mathf.Max(0f, Front) : 0f);
        if (!Moving) return;
        SceneSound.Sustain(ref rumble, rumbleAt, "Avalanche_Loop", Mathf.Lerp(0.35f, 1f, near), true, 190f);
        if (view == null) return;
        float shake = 0.02f + 0.11f * near * near, time = Time.time * 23f;
        view.transform.position += view.transform.rotation *
            new Vector3(Mathf.PerlinNoise(time, 0f) - 0.5f, Mathf.PerlinNoise(0f, time) - 0.5f, 0f) * (2f * shake);
    }

    // The rocks split it: no snow close behind one that stands.
    private float Wake(float across, float s)
    {
        float open = 1f;
        foreach (SnowSlope.Blocker rock in slope.Rocks)
        {
            if (!rock.Standing || s < rock.fromTop || s > rock.toTop + 8f) continue;
            float half = (rock.xMax - rock.xMin) * 0.5f + 0.7f;
            half *= 1f - 0.6f * Mathf.Clamp01((s - rock.toTop - 3f) / 5f);
            float away = Mathf.Abs(across - (rock.xMin + rock.xMax) * 0.5f) - half;
            open = Mathf.Min(open, Mathf.Clamp01(away / 0.8f));
        }
        return open;
    }
}
