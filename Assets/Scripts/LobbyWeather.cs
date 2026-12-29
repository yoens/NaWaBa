using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// The sky around the lobby ship tells the difficulty (VoyageLever, 2026-12-29):
//   easy   - calm: a clear blue sky, slow white clouds, birds, a light breeze,
//   normal - wind: a fast run; clouds race past, mist and streaks sweep over the deck and now and
//            then the ship dives through a cloud,
//   hard   - storm: dark clouds, driving rain, lightning and thunder, a rolling horizon.
// Looks only, on every PC by itself. The deck never moves (people stand on it): the clouds and the
// horizon tilt instead. The flight over the world map keeps the same weather (OverTheMap): there
// the air follows the flying ship and the map's own cloud sea takes the weather's colours. Everything is made here at run time; the scene keeps its clouds and sun.
public sealed class LobbyWeather : MonoBehaviour
{
    private struct Look
    {
        public Color zenith, horizon, below, sun, cloud, fogColor;
        public float sunPower, ambient, pace, flutter, rock, fog, mist, rain, birds, wind;
    }

    private static Color C(float r, float g, float b) => new Color(r, g, b);

    private static readonly Look[] Looks =
    {
        new Look { zenith = C(0.16f, 0.46f, 0.88f), horizon = C(0.72f, 0.89f, 0.99f), below = C(0.8f, 0.92f, 1f), sun = C(1f, 0.95f, 0.84f), cloud = C(0.97f, 0.98f, 1f),
            fogColor = C(0.78f, 0.9f, 1f), sunPower = 1.25f, ambient = 1f, pace = 0.7f, flutter = 0.7f, rock = 0.5f, fog = 0.0009f, birds = 1f, wind = 0.1f },
        new Look { zenith = C(0.27f, 0.5f, 0.75f), horizon = C(0.8f, 0.87f, 0.92f), below = C(0.84f, 0.89f, 0.93f), sun = C(1f, 0.94f, 0.86f), cloud = C(0.93f, 0.95f, 0.98f),
            fogColor = C(0.86f, 0.91f, 0.95f), sunPower = 1f, ambient = 0.95f, pace = 9f, flutter = 3.2f, rock = 1.6f, fog = 0.003f, mist = 1f, wind = 0.5f },
        new Look { zenith = C(0.05f, 0.06f, 0.1f), horizon = C(0.2f, 0.23f, 0.29f), below = C(0.1f, 0.12f, 0.16f), sun = C(0.62f, 0.72f, 0.95f), cloud = C(0.24f, 0.26f, 0.32f),
            fogColor = C(0.17f, 0.2f, 0.25f), sunPower = 0.46f, ambient = 0.56f, pace = 5f, flutter = 4.2f, rock = 4f, fog = 0.0045f, mist = 0.45f, rain = 1f },
    };

    private const float BlendTime = 2.4f, DomeRadius = 22f;
    private const int SkySteps = 96, Mists = 26, Streaks = 22, Drops = 420;
    private const float RainTile = 16f, MistSpan = 130f;

    // The map drawn as a chart stays readable in every weather.
    private static readonly Look Chart = new Look { zenith = C(0.16f, 0.46f, 0.88f), horizon = C(0.4f, 0.72f, 0.96f), below = C(0.8f, 0.92f, 1f), sun = C(1f, 0.95f, 0.84f),
        cloud = Color.white, fogColor = Color.white, sunPower = 1.25f, ambient = 1f };
    // The cloud sea of the map (linear colours: lit side, shaded side, the layer far below).
    private static readonly Vector4[] SeaLit = { new Vector4(1f, 0.98f, 0.94f), new Vector4(0.8f, 0.84f, 0.88f), new Vector4(0.1f, 0.115f, 0.15f) };
    private static readonly Vector4[] SeaShade = { new Vector4(0.26f, 0.41f, 0.68f), new Vector4(0.25f, 0.36f, 0.52f), new Vector4(0.018f, 0.024f, 0.042f) };
    private static readonly Vector4[] SeaDeep = { new Vector4(0.25f, 0.54f, 0.88f), new Vector4(0.3f, 0.48f, 0.68f), new Vector4(0.012f, 0.017f, 0.03f) };

    private bool map;
    private Material sea;
    public Vector3 Centre { get; set; }   // the flying ship; the lobby ship stands at zero
    public bool ShowChart { get; set; }
    public float Hush { get; set; }       // 0..1: an island nearby is heard over the weather
    public float Rock => now.rock;
    public float Glow => Mathf.Lerp(1f, 0.55f, now.rain);   // the light around an island, in the dark

    public static LobbyWeather OverTheMap(Camera camera, Material cloudSea)
    {
        var weather = new GameObject("Voyage Weather").AddComponent<LobbyWeather>();
        weather.map = true;
        weather.view = camera;
        weather.sea = cloudSea;
        return weather;
    }

    private Look from, to, now;
    private int level = -1, lastLevel;
    private float blend = 1f, flash, sinceBolt = 99f, nextBolt, thunderAt = -1f, thunderVolume, clock;
    private Transform dome, disc, clouds, scud, ceiling, rain, flock;
    private Quaternion cloudsHome;
    private Texture2D gradient;
    private Mesh mistQuad;
    private readonly Vector3[] mistNormals = new Vector3[4];
    private readonly Color[] steps = new Color[SkySteps];
    private Material cloudPaint, mistPaint, streakPaint, rainPaint, boltPaint;
    private Light sun;
    private Camera view;
    private MaterialPropertyBlock block;
    private readonly List<LobbyMotion> drifts = new List<LobbyMotion>(), cloths = new List<LobbyMotion>();
    private readonly List<Object> made = new List<Object>();
    private readonly LineRenderer[] bolts = new LineRenderer[3];
    // One bed at a time: wind, or the storm (its file holds rain and wind together). Two hiss-like
    // loops at once sounded like the same sound twice (user, 2026-12-29).
    private AudioSource windSound, stormSound, thunder;
    private AudioClip[] thunders;

    private struct Puff { public Renderer view; public Transform body; public Vector3 at; public float speed, size, roll; }
    private readonly Puff[] mists = new Puff[Mists];
    private struct Streak { public LineRenderer line; public Vector3 at; public float speed, length; }
    private readonly Streak[] streaks = new Streak[Streaks];
    private Transform[] birds;

    // Pure number from an index, so nothing here touches the game's own random series.
    private static float Rnd(int i, int k) => Mathf.Repeat(Mathf.Sin(i * 127.1f + k * 311.7f) * 43758.547f, 1f);
    private static float Rnd(int i, int k, float a, float b) => Mathf.Lerp(a, b, Rnd(i, k));

    private void Start()
    {
        GameObject ship = GameObject.Find("LobbyShip (built)");
        if (ship == null && !map) { enabled = false; return; }
        block = new MaterialPropertyBlock();
        foreach (Light light in FindObjectsByType<Light>(FindObjectsSortMode.None))
            if (light.type == LightType.Directional) sun = light;
        FindShipParts(ship != null ? ship.transform : null);
        MakeSky();
        MakeAir();
        MakeBirds();
        windSound = Loop("Lobby_Wind_Loop");
        stormSound = Loop("Lobby_Storm_Loop");
        thunder = gameObject.AddComponent<AudioSource>();
        thunder.playOnAwake = false;
        thunders = new[] { NaWaBaAudio.SceneClip("Lobby_Thunder_1"), NaWaBaAudio.SceneClip("Lobby_Thunder_2") };
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Exponential;
        level = lastLevel = VoyageLever.Level;
        from = to = now = Looks[level];
        nextBolt = 2.5f;
        Apply();
    }

    private void OnEnable() => RenderPipelineManager.beginCameraRendering += OnCamera;

    private void OnDisable() => RenderPipelineManager.beginCameraRendering -= OnCamera;

    private void OnDestroy()
    {
        foreach (Object o in made) if (o != null) Destroy(o);
    }

    // The sky stands around whichever camera draws (the character mirror has its own).
    private void OnCamera(ScriptableRenderContext context, Camera camera)
    {
        if (dome != null && dome.gameObject.activeSelf) dome.position = camera.transform.position;
    }

    private void Update()
    {
        int wanted = VoyageLever.Level;
        if (wanted != level)
        {
            lastLevel = level;
            level = wanted;
            from = now;
            to = Looks[level];
            blend = 0f;
            nextBolt = 1.6f;   // the storm answers soon after the lever
        }
        blend = Mathf.Min(1f, blend + Time.deltaTime / BlendTime);
        now = Mix(from, to, Mathf.SmoothStep(0f, 1f, blend));
        clock += Time.deltaTime;
        Lightning();
        Apply();
    }

    private static Look Mix(Look a, Look b, float t) => new Look
    {
        zenith = Color.Lerp(a.zenith, b.zenith, t), horizon = Color.Lerp(a.horizon, b.horizon, t), below = Color.Lerp(a.below, b.below, t),
        sun = Color.Lerp(a.sun, b.sun, t), cloud = Color.Lerp(a.cloud, b.cloud, t), fogColor = Color.Lerp(a.fogColor, b.fogColor, t),
        sunPower = Mathf.Lerp(a.sunPower, b.sunPower, t), ambient = Mathf.Lerp(a.ambient, b.ambient, t), pace = Mathf.Lerp(a.pace, b.pace, t),
        flutter = Mathf.Lerp(a.flutter, b.flutter, t), rock = Mathf.Lerp(a.rock, b.rock, t), fog = Mathf.Lerp(a.fog, b.fog, t),
        mist = Mathf.Lerp(a.mist, b.mist, t), rain = Mathf.Lerp(a.rain, b.rain, t), birds = Mathf.Lerp(a.birds, b.birds, t), wind = Mathf.Lerp(a.wind, b.wind, t),
    };

    // ---------- each frame ----------

    private void Apply()
    {
        Look weather = now;
        float bright = flash;
        if (ShowChart) { now = Chart; flash = 0f; }
        Show();
        now = weather;
        flash = bright;
    }

    private void Show()
    {
        Look heard = ShowChart ? Mix(from, to, Mathf.SmoothStep(0f, 1f, blend)) : now;
        if (dome.gameObject.activeSelf == ShowChart) dome.gameObject.SetActive(!ShowChart);
        if (clouds.gameObject.activeSelf == ShowChart) clouds.gameObject.SetActive(!ShowChart);
        if (map) clouds.position = Centre;
        if (sea != null)
        {
            Vector4 glare = new Vector4(0.5f, 0.56f, 0.7f) * (flash * 0.3f);
            sea.SetVector("_Lit", (ShowChart ? SeaLit[0] : Sea(SeaLit)) + glare);
            sea.SetVector("_Shade", (ShowChart ? SeaShade[0] : Sea(SeaShade)) + glare * 0.5f);
            sea.SetVector("_Deep", (ShowChart ? SeaDeep[0] : Sea(SeaDeep)) + glare * 0.3f);
        }
        if (view == null || !view.isActiveAndEnabled) view = Camera.main;
        if (view != null && view.farClipPlane < 700f) view.farClipPlane = 700f;   // the scene's 100 m cuts the clouds off

        // Every nine seconds a run with the wind goes straight through a cloud.
        float through = Mathf.Pow(Mathf.Clamp01(Mathf.Sin(clock * Mathf.PI * 2f / 9f) * 1.25f - 0.25f), 1.5f) * now.mist * (1f - now.rain) * (map ? 0.35f : 1f);   // whoever steers must see
        Color white = new Color(0.82f, 0.87f, 1f);
        Color fogColor = Color.Lerp(now.fogColor, white, flash * 0.35f);
        RenderSettings.fogColor = fogColor;
        RenderSettings.fogDensity = now.fog + through * 0.02f;
        RenderSettings.ambientSkyColor = Color.Lerp(now.horizon, now.zenith, 0.3f) * now.ambient * 0.62f + white * (flash * 0.3f);
        RenderSettings.ambientEquatorColor = now.horizon * now.ambient * 0.5f + white * (flash * 0.2f);
        RenderSettings.ambientGroundColor = now.below * now.ambient * 0.36f;
        if (sun != null)
        {
            sun.color = Color.Lerp(now.sun, white, flash);
            sun.intensity = now.sunPower * (1f - 0.35f * through) + flash * 1.1f;
        }
        for (int i = 0; i < SkySteps; i++)
        {
            float h = i / (SkySteps - 1f) * 2f - 1f;
            Color c = h < 0f ? Color.Lerp(now.horizon, now.below, Mathf.Clamp01(-h * 4f)) : Color.Lerp(now.horizon, now.zenith, Mathf.Pow(h, 0.55f));
            c = Color.Lerp(c, white, flash * (0.4f - 0.2f * Mathf.Abs(h)));
            steps[i] = Color.Lerp(c, fogColor, through * 0.85f);
        }
        gradient.SetPixels(steps);
        gradient.Apply(false);
        if (sea != null) sea.SetColor("_Sky", Color.Lerp(Color.Lerp(now.horizon, white, flash * 0.4f), fogColor, through * 0.85f));
        disc.localScale = Vector3.one * (DomeRadius * 0.075f * now.birds);
        disc.gameObject.SetActive(now.birds > 0.02f);
        cloudPaint.SetColor("_BaseColor", now.cloud);
        cloudPaint.SetColor("_EmissionColor", Color.Lerp(now.cloud, now.horizon, 0.5f) * (0.3f * now.ambient * (1f - 0.85f * now.rain)) + white * (flash * 0.12f));

        // The horizon rolls instead of the ship.
        Quaternion rock = Quaternion.Euler(Mathf.Sin(clock * 0.5f) * now.rock * 0.6f, 0f, Mathf.Sin(clock * 0.72f + 1f) * now.rock);
        clouds.localRotation = cloudsHome * rock;
        dome.rotation = rock;
        // The storm's ceiling sinks down over the ship.
        float driven = Mathf.Max(now.mist, now.rain);
        bool racing = driven > 0.01f;
        if (scud.gameObject.activeSelf != racing) scud.gameObject.SetActive(racing);
        scud.localPosition = Vector3.up * (110f * (1f - driven));
        bool heavy = now.rain > 0.01f;
        if (ceiling.gameObject.activeSelf != heavy) ceiling.gameObject.SetActive(heavy);
        ceiling.localPosition = Vector3.up * (150f * (1f - now.rain));
        foreach (LobbyMotion m in drifts) m.Pace = now.pace;
        foreach (LobbyMotion m in cloths) { m.Pace = now.flutter; m.Reach = 0.7f + now.flutter * 0.22f; }

        if (view != null) Air(view.transform);
        Birds();
        float volume = NaWaBaAudio.MasterVolume * NaWaBaAudio.SfxVolume, bed = volume * (1f - 0.65f * Hush);
        if (windSound != null) windSound.volume = heard.wind * (1f - heard.rain) * bed * (1f + 0.3f * through);
        if (stormSound != null) stormSound.volume = heard.rain * 0.45f * bed;
        thunder.volume = thunderVolume * heard.rain * volume;
    }

    // The map colours between two weathers, like Mix.
    private Vector4 Sea(Vector4[] looks) => Vector4.Lerp(looks[lastLevel], looks[level], Mathf.SmoothStep(0f, 1f, blend));

    // Air that the ship has left behind comes in again ahead of it.
    private static float Around(float at, float centre, float span) => centre + Mathf.Repeat(at - centre + span * 0.5f, span) - span * 0.5f;

    private void Air(Transform eye)
    {
        // Around the small ship of the map the air passes lower, where the camera looks.
        Vector3 rise = Vector3.up * (Centre.y - (map ? 4f : 0f)), low = Vector3.up * (Centre.y - (map ? 7f : 0f));
        float dt = Time.deltaTime;
        bool misty = now.mist > 0.02f;
        if (misty)
        {
            // Mist has no lit and dark side: every sheet takes the light as if it faced the sky.
            Vector3 up = Quaternion.Inverse(eye.rotation) * (sun != null ? (Vector3.up - sun.transform.forward).normalized : Vector3.up);
            for (int i = 0; i < 4; i++) mistNormals[i] = up;
            mistQuad.normals = mistNormals;
        }
        for (int i = 0; i < Mists; i++)
        {
            Puff p = mists[i];
            if (p.view.enabled != misty) p.view.enabled = misty;
            if (!misty) continue;
            p.at.z -= p.speed * dt * (0.4f + 0.6f * now.mist);
            p.at.z = Around(p.at.z, Centre.z, MistSpan);
            p.at.x = Around(p.at.x, Centre.x, MistSpan);
            mists[i] = p;
            p.body.SetPositionAndRotation(p.at + rise, eye.rotation * Quaternion.Euler(0f, 0f, p.roll));
            float near = Mathf.InverseLerp(4f, 16f, Vector3.Distance(eye.position, p.at + rise));
            float ends = Mathf.Clamp01((MistSpan * 0.5f - Mathf.Max(Mathf.Abs(p.at.x - Centre.x), Mathf.Abs(p.at.z - Centre.z))) / 14f);
            Color c = Color.Lerp(now.fogColor, Color.white, 0.75f * (1f - now.rain));
            c = new Color(c.r * 0.92f, c.g * 0.97f, c.b * 1.06f);
            c.a = 0.6f * now.mist * near * ends;
            block.SetColor("_BaseColor", c);
            p.view.SetPropertyBlock(block);
        }
        for (int i = 0; i < Streaks; i++)
        {
            Streak s = streaks[i];
            if (s.line.enabled != misty) s.line.enabled = misty;
            if (!misty) continue;
            s.at.z -= s.speed * dt;
            s.at.z = Around(s.at.z, Centre.z, 120f);
            s.at.x = Around(s.at.x, Centre.x, 120f);
            streaks[i] = s;
            Color c = new Color(1f, 1f, 1f, 0.5f * now.mist * Mathf.Clamp01((60f - Mathf.Max(Mathf.Abs(s.at.x - Centre.x), Mathf.Abs(s.at.z - Centre.z))) / 15f));
            s.line.SetPosition(0, s.at + low);
            s.line.SetPosition(1, s.at + low + Vector3.forward * s.length);
            block.SetColor("_BaseColor", c);
            s.line.SetPropertyBlock(block);
        }
        bool wet = now.rain > 0.02f;
        if (rain.gameObject.activeSelf != wet) rain.gameObject.SetActive(wet);
        if (!wet) return;
        Quaternion slant = Quaternion.Euler(14f, 0f, 4f);
        rain.SetPositionAndRotation(eye.position + slant * Vector3.up * (-24f - Mathf.Repeat(clock * 27f, RainTile)), slant);
        rainPaint.SetColor("_BaseColor", new Color(0.72f, 0.82f, 0.95f, 0.34f * now.rain));
    }

    private void Birds()
    {
        bool there = now.birds > 0.02f;
        if (flock.gameObject.activeSelf != there) flock.gameObject.SetActive(there);
        if (!there) return;
        for (int i = 0; i < birds.Length; i++)
        {
            float a = clock * 0.22f + i * 0.34f + (i % 2) * 0.15f, r = 27f + (i % 3) * 4f;
            var at = new Vector3(Mathf.Cos(a) * r, 19f + i * 1.3f + Mathf.Sin(clock * 0.6f + i) * 1.2f + (1f - now.birds) * 40f, 34f + Mathf.Sin(a) * r);
            birds[i].SetPositionAndRotation(Centre + at, Quaternion.LookRotation(new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a))) * Quaternion.Euler(0f, 0f, 18f));
            // Some strokes, then a glide.
            float beat = Mathf.Sin(clock * 9f + i * 1.7f) * Mathf.Clamp01(Mathf.Sin(clock * 0.8f + i * 2f) + 0.45f) * 32f + 8f;
            birds[i].GetChild(0).localRotation = Quaternion.Euler(0f, 0f, beat);
            birds[i].GetChild(1).localRotation = Quaternion.Euler(0f, 0f, -beat);
        }
    }

    // ---------- lightning ----------

    // One strike every seven to twelve seconds (a thunder has died away before the next) with two soft pulses: a mood, not a strobe.
    private void Lightning()
    {
        sinceBolt += Time.deltaTime;
        flash = 0f;
        if (sinceBolt < 1.2f)
            flash = Mathf.Max(Mathf.Exp(-sinceBolt * 9f), sinceBolt > 0.16f ? 0.75f * Mathf.Exp(-(sinceBolt - 0.16f) * 5f) : 0f) * now.rain;
        bool lit = sinceBolt < 0.42f && !ShowChart;
        foreach (LineRenderer line in bolts) if (line.enabled != lit) line.enabled = lit;
        if (thunderAt >= 0f && clock >= thunderAt)
        {
            thunderAt = -1f;
            if (level == 2)
            {
                thunder.clip = thunders[Random.value < 0.5f ? 0 : 1];
                thunder.Play();
            }
        }
        if (level != 2 || now.rain < 0.4f) return;
        nextBolt -= Time.deltaTime;
        if (nextBolt > 0f) return;
        nextBolt = Random.Range(7f, 12f);
        sinceBolt = 0f;
        // Most strikes where somebody looks, the rest anywhere.
        float heading = view != null && Random.value < 0.7f ? view.transform.eulerAngles.y + Random.Range(-32f, 32f) : Random.Range(0f, 360f);
        float distance = Random.Range(110f, 260f);
        Vector3 foot = Centre + Quaternion.Euler(0f, heading, 0f) * Vector3.forward * distance;
        Vector3 top = foot + new Vector3(Random.Range(-30f, 30f), distance * 0.62f, Random.Range(-30f, 30f)), bottom = foot + Vector3.down * 45f;
        Strike(bolts[0], top, bottom, 18, distance * 0.0085f);
        for (int i = 1; i < bolts.Length; i++)
        {
            Vector3 fork = bolts[0].GetPosition(3 + i * 4);
            Strike(bolts[i], fork, fork + new Vector3(Random.Range(-1f, 1f), -0.7f, Random.Range(-1f, 1f)) * (distance * 0.22f), 8, distance * 0.004f);
        }
        thunderAt = clock + distance / 340f;
        thunderVolume = Mathf.Lerp(0.9f, 0.5f, Mathf.InverseLerp(110f, 260f, distance));
    }

    private static void Strike(LineRenderer line, Vector3 a, Vector3 b, int points, float width)
    {
        line.positionCount = points;
        line.widthMultiplier = width;
        float jag = Vector3.Distance(a, b) / points * 0.75f;
        for (int i = 0; i < points; i++)
            line.SetPosition(i, Vector3.Lerp(a, b, i / (points - 1f)) + (i == 0 ? Vector3.zero : Random.insideUnitSphere * jag));
    }

    // ---------- made once ----------

    private void FindShipParts(Transform ship)
    {
        if (ship != null) clouds = ship.Find("Clouds");
        cloudPaint = Keep(new Material(RuntimeMaterials.Template));
        cloudPaint.SetFloat("_Smoothness", 0f);
        cloudPaint.EnableKeyword("_EMISSION");   // light from all around: no grey undersides on a clear day
        cloudPaint.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        if (clouds == null) clouds = new GameObject("Clouds").transform;
        cloudsHome = clouds.localRotation;
        foreach (Renderer r in clouds.GetComponentsInChildren<Renderer>()) r.sharedMaterial = cloudPaint;
        // The scene's clouds lie beside and under the ship, behind the high bulwarks: more overhead.
        // A few on a calm day; the wind brings the rest.
        scud = new GameObject("Racing Clouds").transform;
        scud.SetParent(clouds, false);
        ceiling = new GameObject("Storm Ceiling").transform;
        ceiling.SetParent(clouds, false);
        Mesh ball = BallMesh();
        for (int i = 0; i < 24; i++)
            Overhead(i < 5 ? clouds : scud, ball, i, new Vector3((i % 2 == 0 ? -1f : 1f) * Rnd(i, 20, 34f, 135f), Rnd(i, 21, 42f, 84f), 0f), Rnd(i, 22, 13f, 22f), 0.72f, Rnd(i, 23, 5f, 8f));
        for (int i = 0; i < 40; i++)
            Overhead(ceiling, ball, 50 + i, new Vector3((i % 5 - 2) * 62f + Rnd(i, 24, -14f, 14f), Rnd(i, 25, 88f, 112f), 0f), Rnd(i, 26, 30f, 42f), 0.38f, 4f);
        drifts.AddRange(clouds.GetComponentsInChildren<LobbyMotion>(true));
        if (ship == null) return;
        foreach (LobbyMotion m in ship.GetComponentsInChildren<LobbyMotion>())
            if (m.name.StartsWith("sail") || m.name.StartsWith("flag-") || m.name == "Propeller") cloths.Add(m);
    }

    private void Overhead(Transform parent, Mesh ball, int i, Vector3 at, float size, float flat, float speed)
    {
        Transform puff = new GameObject("High Cloud").transform;
        puff.SetParent(parent, false);
        puff.localPosition = at;
        for (int k = 0; k < 6; k++)
        {
            Transform part = Thing("Puff", ball, cloudPaint, puff).transform;
            float s = size * Rnd(i * 6 + k, 30, 0.8f, 1.1f) * (1.1f - Mathf.Abs(k - 2.5f) * 0.18f);
            part.localPosition = new Vector3((k - 2.5f) * 0.36f, Rnd(i * 6 + k, 32, -0.06f, 0.16f), Rnd(i * 6 + k, 33, -0.45f, 0.45f)) * size;
            part.localScale = new Vector3(s, s * flat, s);
        }
        puff.gameObject.AddComponent<LobbyMotion>().Configure(LobbyMotion.Mode.Drift, Vector3.back, 460f, speed, Mathf.Repeat(i * 0.618f, 1f));
    }

    private static Mesh BallMesh()
    {
        GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Mesh mesh = sphere.GetComponent<MeshFilter>().sharedMesh;
        Destroy(sphere);
        return mesh;
    }

    private T Keep<T>(T thing) where T : Object
    {
        made.Add(thing);
        return thing;
    }

    private Material Behind(Texture map, Color glow, int queue)
    {
        Material m = Keep(new Material(RuntimeMaterials.Template));
        m.SetColor("_BaseColor", Color.black);
        m.SetFloat("_Smoothness", 0f);
        m.EnableKeyword("_EMISSION");
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        if (map != null) m.SetTexture("_EmissionMap", map);
        m.SetColor("_EmissionColor", glow);
        // Painted first and never in front of anything.
        m.renderQueue = queue;
        m.SetFloat("_ZWrite", 0f);
        m.SetShaderPassEnabled("DepthOnly", false);
        m.SetShaderPassEnabled("DepthNormals", false);
        return m;
    }

    private GameObject Thing(string name, Mesh mesh, Material paint, Transform parent)
    {
        var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(parent, false);
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = paint;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        return go;
    }

    private void MakeSky()
    {
        const int around = 32, up = 32;
        gradient = Keep(new Texture2D(1, SkySteps, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp });
        var v = new List<Vector3>();
        var uv = new List<Vector2>();
        var t = new List<int>();
        for (int y = 0; y <= up; y++)
            for (int x = 0; x <= around; x++)
            {
                float a = x * Mathf.PI * 2f / around, b = (y / (float)up - 0.5f) * Mathf.PI;
                v.Add(new Vector3(Mathf.Cos(a) * Mathf.Cos(b), Mathf.Sin(b), Mathf.Sin(a) * Mathf.Cos(b)) * DomeRadius);
                uv.Add(new Vector2(0.5f, Mathf.Sin(b) * 0.5f + 0.5f));
            }
        for (int y = 0; y < up; y++)
            for (int x = 0; x < around; x++)
            {
                int i = y * (around + 1) + x;
                t.AddRange(new[] { i, i + 1, i + around + 1, i + 1, i + around + 2, i + around + 1 });   // seen from inside
            }
        Mesh mesh = Keep(new Mesh { name = "Lobby Sky" });
        mesh.SetVertices(v);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(t, 0);
        mesh.RecalculateNormals();
        dome = Thing("Sky", mesh, Behind(gradient, Color.white, 1000), transform).transform;

        Vector3 toSun = sun != null ? -sun.transform.forward : new Vector3(0.4f, 0.6f, 0.7f).normalized;
        disc = Thing("Sun", BallMesh(), Behind(null, new Color(1f, 0.97f, 0.86f) * 1.2f, 1001), dome).transform;
        disc.localPosition = toSun * (DomeRadius * 0.9f);

        boltPaint = Keep(new Material(RuntimeMaterials.Template));
        boltPaint.EnableKeyword("_EMISSION");
        boltPaint.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        boltPaint.SetColor("_EmissionColor", new Color(0.85f, 0.92f, 1f) * 2.6f);
        for (int i = 0; i < bolts.Length; i++) bolts[i] = Line("Lightning", boltPaint);
        foreach (LineRenderer b in bolts) b.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0.35f);
    }

    private LineRenderer Line(string name, Material paint)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var line = go.AddComponent<LineRenderer>();
        line.sharedMaterial = paint;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.enabled = false;
        return line;
    }

    private Material Clear(Texture2D map)
    {
        Material template = Resources.Load<Material>("NaWaBaSeeThrough");
        Material m = Keep(new Material(template != null ? template : RuntimeMaterials.Template));
        m.SetFloat("_Smoothness", 0f);
        if (map != null) m.SetTexture("_BaseMap", map);
        return m;
    }

    private void MakeAir()
    {
        const int n = 64;
        Texture2D soft = Keep(new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp });
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                float edge = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                float cloudy = 0.45f + 0.55f * (0.65f * Mathf.PerlinNoise(x * 0.07f + 3f, y * 0.07f + 8f) + 0.35f * Mathf.PerlinNoise(x * 0.17f, y * 0.17f + 5f)) * 1.5f;
                soft.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(edge * edge * (3f - 2f * edge) * cloudy)));
            }
        soft.Apply();
        mistPaint = Clear(soft);
        streakPaint = Clear(null);
        rainPaint = Clear(null);
        Mesh quad = mistQuad = Keep(new Mesh { name = "Mist" });
        quad.vertices = new[] { new Vector3(-0.5f, -0.5f), new Vector3(-0.5f, 0.5f), new Vector3(0.5f, 0.5f), new Vector3(0.5f, -0.5f) };
        quad.uv = new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) };
        quad.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
        quad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        for (int i = 0; i < Mists; i++)
        {
            float size = Rnd(i, 1, 11f, 26f);
            GameObject go = Thing("Mist", quad, mistPaint, transform);
            go.transform.localScale = new Vector3(size * 1.5f, size * 0.7f, 1f);
            // Over the deck, not through it (a sheet cut off by the bulwark shows its edge), along both sides and clear of the masts.
            mists[i] = new Puff { view = go.GetComponent<Renderer>(), body = go.transform, size = size, roll = Rnd(i, 2, -25f, 25f), speed = Rnd(i, 3, 26f, 44f),
                at = new Vector3((i % 2 == 0 ? -1f : 1f) * (size * 0.75f + Rnd(i, 4, 1.5f, 24f)), Rnd(i, 5, 9f, 26f) + size * 0.3f, Rnd(i, 6, -0.5f, 0.5f) * MistSpan) };
        }
        for (int i = 0; i < Streaks; i++)
        {
            LineRenderer line = Line("Wind Streak", streakPaint);
            line.widthMultiplier = 0.06f;
            line.widthCurve = new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(0.35f, 1f), new Keyframe(1f, 0f));
            streaks[i] = new Streak { line = line, speed = Rnd(i, 7, 55f, 85f), length = Rnd(i, 8, 5f, 11f), at = new Vector3(Rnd(i, 9, -20f, 20f), Rnd(i, 10, 7f, 24f), Rnd(i, 11, -60f, 60f)) };
        }

        var v = new List<Vector3>();
        var normals = new List<Vector3>();
        var t = new List<int>();
        for (int copy = 0; copy < 4; copy++)
            for (int i = 0; i < Drops; i++)
            {
                float a = Rnd(i, 12) * Mathf.PI * 2f, r = 3f + 23f * Mathf.Sqrt(Rnd(i, 13)), length = Rnd(i, 14, 0.5f, 1.1f);
                var p = new Vector3(Mathf.Cos(a) * r, (Rnd(i, 15) + copy) * RainTile, Mathf.Sin(a) * r);
                Vector3 side = new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a)) * (0.006f + r * 0.0007f);   // facing the middle
                int k = v.Count;
                v.AddRange(new[] { p - side, p - side + Vector3.up * length, p + side + Vector3.up * length, p + side });
                for (int q = 0; q < 4; q++) normals.Add(Vector3.up);
                t.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3, k, k + 2, k + 1, k, k + 3, k + 2 });
            }
        Mesh drops = Keep(new Mesh { name = "Rain" });
        drops.SetVertices(v);
        drops.SetNormals(normals);
        drops.SetTriangles(t, 0);
        rain = Thing("Rain", drops, rainPaint, transform).transform;
        rain.gameObject.SetActive(false);
    }

    private void MakeBirds()
    {
        Mesh wing = Keep(new Mesh { name = "Wing" });
        var v = new[] { new Vector3(0f, 0f, 0.22f), new Vector3(0f, 0f, -0.22f), new Vector3(0.75f, 0.12f, 0.12f), new Vector3(0.7f, 0.1f, -0.12f), new Vector3(1.5f, 0f, -0.25f) };
        wing.vertices = v;
        wing.triangles = new[] { 0, 2, 1, 1, 2, 3, 2, 4, 3, 0, 1, 2, 1, 3, 2, 2, 3, 4 };
        wing.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up, Vector3.up };
        Material white = RuntimeMaterials.Lit(new Color(0.96f, 0.97f, 1f));
        flock = new GameObject("Birds").transform;
        flock.SetParent(transform, false);
        birds = new Transform[6];
        for (int i = 0; i < birds.Length; i++)
        {
            birds[i] = new GameObject("Bird").transform;
            birds[i].SetParent(flock, false);
            Thing("Wing", wing, white, birds[i]);
            Thing("Wing", wing, white, birds[i]).transform.localScale = new Vector3(-1f, 1f, 1f);
        }
    }

    private AudioSource Loop(string cue)
    {
        AudioClip clip = Resources.Load<AudioClip>("NaWaBaSFX/NaWaBa_SFX_" + cue);
        if (clip == null) return null;
        AudioSource source = gameObject.AddComponent<AudioSource>();
        source.clip = clip;
        source.loop = true;
        source.spatialBlend = 0f;
        source.volume = 0f;
        source.Play();
        return source;
    }
}
