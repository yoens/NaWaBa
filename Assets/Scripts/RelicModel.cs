using System.Collections.Generic;
using UnityEngine;

// One island's relic, made from code (RelicMesh). About 1.5 m tall, stands on its origin, front = -Z.
// The same relic has three grades, one per difficulty (1 easy, 2 normal, 3 hard): each adds richer
// metal, more ornament and moving parts to the one before.
//   0 the king's banner, 1 the mirror crystal lantern, 2 the golden jaguar, 3 the vault dial,
//   4 the star sphere.
public sealed class RelicModel : MonoBehaviour
{
    public const int Count = 5, MaxTier = 3;
    public static readonly string[] Names =
        { "The King's Banner", "Mirror Crystal Lantern", "Golden Jaguar", "Vault Dial", "Star Sphere" };
    public static readonly string[] KoreanNames =
        { "왕의 깃발", "거울 수정 등불", "황금 재규어상", "금고 다이얼", "별자리 천구의" };

    private sealed class Cloth
    {
        public Mesh mesh;
        public MeshRenderer view;
        public Vector3[] rest, normal, moved, turned;
    }

    private readonly List<(Transform part, Vector3 axis, float speed)> spins = new List<(Transform, Vector3, float)>();
    private readonly List<Cloth> cloths = new List<Cloth>();
    private readonly List<Mesh> meshes = new List<Mesh>();
    private Light lamp;
    private float lampRange, lampPower;

    public static RelicModel Build(Transform parent, int region, int tier)
    {
        region = Mathf.Clamp(region, 0, Count - 1);
        tier = Mathf.Clamp(tier, 1, MaxTier);
        var go = new GameObject($"Relic {Names[region]} {tier}");
        go.transform.SetParent(parent, false);
        var relic = go.AddComponent<RelicModel>();
        var m = new RelicMesh();
        switch (region)
        {
            case 0: Banner(m, tier); break;
            case 1: Lantern(m, tier); break;
            case 2: Jaguar(m, tier); break;
            case 3: Dial(m, tier); break;
            default: Sphere(m, tier); break;
        }
        relic.Make(m);
        if (region == 1) relic.AddLamp(0.72f, tier == 3 ? new Color(0.78f, 0.66f, 1f) : new Color(0.6f, 0.92f, 1f), 1.6f + tier * 1.1f, 0.35f + tier * 0.22f);
        else if (region == 4 && tier == 3) relic.AddLamp(0.95f, new Color(1f, 0.8f, 0.45f), 3.2f, 0.55f);
        return relic;
    }

    // Any other object made with the same kit and metals (the lobby's voyage lever).
    internal static Transform FromMesh(Transform parent, string name, RelicMesh m)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<RelicModel>().Make(m);
        return go.transform;
    }

    private void Make(RelicMesh m)
    {
        foreach (RelicMesh.Group g in m.groups)
        {
            if (g.vertices.Count == 0) continue;
            var part = new GameObject(g.name, typeof(MeshFilter), typeof(MeshRenderer));
            part.transform.SetParent(transform, false);
            part.transform.localPosition = g.pivot;
            var mesh = new Mesh { name = "Relic " + g.name };
            if (g.vertices.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(g.vertices);
            mesh.SetNormals(g.normals);
            mesh.subMeshCount = g.triangles.Count;
            var materials = new Material[g.triangles.Count];
            int i = 0;
            foreach (KeyValuePair<string, List<int>> set in g.triangles)
            {
                mesh.SetTriangles(set.Value, i);
                materials[i++] = Paint(set.Key);
            }
            mesh.RecalculateBounds();
            meshes.Add(mesh);
            part.GetComponent<MeshFilter>().sharedMesh = mesh;
            part.GetComponent<MeshRenderer>().sharedMaterials = materials;
            if (g.speed != 0f) spins.Add((part.transform, g.axis, g.speed));
            if (g.cloth)
            {
                Bounds b = mesh.bounds;
                b.Expand(0.3f);
                mesh.bounds = b;
                mesh.MarkDynamic();
                cloths.Add(new Cloth { mesh = mesh, view = part.GetComponent<MeshRenderer>(), rest = mesh.vertices, normal = mesh.normals,
                    moved = new Vector3[g.vertices.Count], turned = new Vector3[g.vertices.Count] });
            }
        }
    }

    private void AddLamp(float height, Color color, float range, float power)
    {
        lamp = new GameObject("Glow").AddComponent<Light>();
        lamp.transform.SetParent(transform, false);
        lamp.transform.localPosition = Vector3.up * height;
        lamp.type = LightType.Point;
        lamp.color = color;
        lamp.shadows = LightShadows.None;
        lampRange = range;
        lampPower = power;
    }

    private void Update()
    {
        float time = Time.time;
        foreach ((Transform part, Vector3 axis, float speed) in spins) part.localRotation = Quaternion.AngleAxis(Mathf.Repeat(time * speed, 360f), axis);
        if (lamp != null)
        {
            // A light does not scale with its object: a bigger relic lights a bigger part of the deck.
            float scale = transform.lossyScale.y;
            lamp.range = lampRange * scale;
            lamp.intensity = lampPower * Mathf.Max(0.3f, scale * scale) * (1f + 0.08f * Mathf.Sin(time * 2.3f));
        }
        foreach (Cloth c in cloths)
        {
            if (c.view == null || !c.view.isVisible) continue;
            for (int i = 0; i < c.rest.Length; i++)
            {
                Vector3 p = c.rest[i], n = c.normal[i];
                float loose = Mathf.Clamp01((ClothTop - p.y) / 0.9f), a = time * 2.6f + p.y * 6f + p.x * 3.2f;
                p.z += Mathf.Sin(a) * 0.055f * loose;
                p.x += Mathf.Sin(time * 1.7f + p.y * 3f) * 0.018f * loose;
                float slope = Mathf.Cos(a) * 0.055f * loose;
                n.x -= slope * 3.2f * n.z;
                n.y -= slope * 6f * n.z;
                c.moved[i] = p;
                c.turned[i] = n.normalized;
            }
            c.mesh.vertices = c.moved;
            c.mesh.normals = c.turned;
        }
    }

    private void OnDestroy()
    {
        foreach (Mesh mesh in meshes) if (mesh != null) Destroy(mesh);
    }

    // ---------- materials ----------

    private static readonly Dictionary<string, Material> paints = new Dictionary<string, Material>();

    private static Material Paint(string key)
    {
        if (paints.TryGetValue(key, out Material made) && made != null) return made;
        Color c;
        float metal = 0f, smooth = 0.25f, glow = 0f;
        switch (key)
        {
            case "iron": c = new Color(0.27f, 0.29f, 0.33f); metal = 0.35f; smooth = 0.4f; break;
            case "steel": c = new Color(0.6f, 0.65f, 0.72f); metal = 0.4f; smooth = 0.55f; break;
            case "silver": c = new Color(0.84f, 0.88f, 0.95f); metal = 0.4f; smooth = 0.7f; glow = 0.05f; break;
            case "bronze": c = new Color(0.62f, 0.4f, 0.2f); metal = 0.35f; smooth = 0.42f; break;
            case "brass": c = new Color(0.86f, 0.64f, 0.3f); metal = 0.4f; smooth = 0.6f; glow = 0.05f; break;
            case "gold": c = new Color(1f, 0.74f, 0.2f); metal = 0.42f; smooth = 0.76f; glow = 0.13f; break;
            case "wood": c = new Color(0.4f, 0.25f, 0.14f); break;
            case "ebony": c = new Color(0.13f, 0.09f, 0.1f); smooth = 0.6f; break;
            case "stone": c = new Color(0.5f, 0.5f, 0.47f); smooth = 0.1f; break;
            case "basalt": c = new Color(0.2f, 0.23f, 0.25f); smooth = 0.35f; break;
            case "onyx": c = new Color(0.07f, 0.06f, 0.07f); smooth = 0.8f; break;
            case "jade": c = new Color(0.1f, 0.5f, 0.34f); smooth = 0.75f; glow = 0.08f; break;
            case "ivory": c = new Color(0.94f, 0.9f, 0.8f); break;
            case "blue cloth": c = new Color(0.18f, 0.34f, 0.7f); smooth = 0.08f; break;
            case "royal cloth": c = new Color(0.1f, 0.19f, 0.56f); smooth = 0.3f; break;
            case "red cloth": c = new Color(0.68f, 0.1f, 0.14f); smooth = 0.3f; break;
            case "blue enamel": c = new Color(0.12f, 0.3f, 0.62f); smooth = 0.8f; break;
            case "red enamel": c = new Color(0.62f, 0.1f, 0.1f); smooth = 0.8f; break;
            case "night": c = new Color(0.07f, 0.09f, 0.24f); smooth = 0.8f; glow = 0.05f; break;
            case "violet": c = new Color(0.3f, 0.14f, 0.5f); smooth = 0.8f; glow = 0.06f; break;
            case "mirror": c = new Color(0.8f, 0.92f, 1f); metal = 0.3f; smooth = 0.95f; glow = 0.25f; break;
            case "crystal": c = new Color(0.2f, 0.55f, 0.8f); smooth = 0.9f; glow = 0.45f; break;
            case "crystal bright": c = new Color(0.12f, 0.68f, 0.85f); smooth = 0.9f; glow = 0.75f; break;
            case "amethyst": c = new Color(0.46f, 0.16f, 0.9f); smooth = 0.9f; glow = 0.7f; break;
            case "ruby": c = new Color(0.85f, 0.03f, 0.08f); smooth = 0.95f; glow = 0.35f; break;
            case "emerald": c = new Color(0.03f, 0.72f, 0.3f); smooth = 0.95f; glow = 0.5f; break;
            case "amber": c = new Color(1f, 0.62f, 0.12f); smooth = 0.9f; glow = 0.7f; break;
            case "star": c = new Color(1f, 0.85f, 0.45f); smooth = 0.6f; glow = 0.7f; break;
            case "sun": c = new Color(1f, 0.55f, 0.1f); smooth = 0.5f; glow = 0.8f; break;
            default: c = Color.magenta; break;
        }
        var m = new Material(RuntimeMaterials.Template) { name = "Relic " + key, color = c };
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Metallic", metal);
        m.SetFloat("_Smoothness", smooth);
        if (glow > 0f)
        {
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            m.SetColor("_EmissionColor", c * glow);
        }
        paints[key] = m;
        return m;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => paints.Clear();

    private static string Pick(int tier, string easy, string normal, string hard) => tier == 1 ? easy : tier == 2 ? normal : hard;
    private static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);
    private static Vector2 P(float x, float y) => new Vector2(x, y);
    private static Vector3 Around(float degrees, float r, float y = 0f) =>
        new Vector3(Mathf.Cos(degrees * Mathf.Deg2Rad) * r, y, Mathf.Sin(degrees * Mathf.Deg2Rad) * r);

    // ---------- 0: the king's banner ----------

    private const float ClothTop = 1.31f, ClothHalf = 0.37f;

    // Lower edge of the cloth: a swallow tail, three points on the finest one.
    private static float Hem(float x, int tier)
    {
        float s = Mathf.Abs(x) / ClothHalf;
        return tier < 3 ? 0.36f + 0.16f * (1f - s) : 0.3f + 0.13f * Mathf.Abs(Mathf.Sin(s * Mathf.PI * 1.5f + Mathf.PI * 0.5f + Mathf.PI * 0.5f));
    }

    private static void Banner(RelicMesh m, int tier)
    {
        string metal = Pick(tier, "iron", "silver", "gold"), trim = Pick(tier, "ivory", "gold", "gold");
        // Foot and pole.
        if (tier == 1) m.Turn("wood", 8, 0f, 0f, 0.24f, 0f, 0.24f, 0.05f, 0.1f, 0.1f, 0.05f, 0.16f, 0f, 0.16f);
        else
        {
            m.Turn(tier == 2 ? "steel" : "royal cloth", 8, 0f, 0f, 0.27f, 0f, 0.27f, 0.045f, 0.2f, 0.075f, 0.2f, 0.11f, 0f, 0.11f);
            m.Turn("gold", 24, 0.12f, 0.11f, 0.13f, 0.13f, 0.06f, 0.17f, 0.045f, 0.24f, 0.065f, 0.26f, 0f, 0.28f);
        }
        m.Turn(tier == 1 ? "wood" : tier == 2 ? "ebony" : "ivory", 12, 0.028f, 0.1f, 0.024f, 1.5f, 0f, 1.5f);
        if (tier > 1) for (int i = 0; i < (tier == 2 ? 3 : 5); i++) m.Ring("gold", 0.03f, 0.011f, 0.34f + i * (tier == 2 ? 0.42f : 0.22f), 1.4f, 16);
        // Crossbar.
        m.Tube(tier == 1 ? "wood" : "gold", 0.02f, 0.02f, 2, V(-0.44f, 1.34f, -0.03f), V(0.44f, 1.34f, -0.03f));
        for (int s = -1; s <= 1; s += 2)
        {
            if (tier == 1) m.Ball(metal, s * 0.45f, 1.34f, -0.03f, 0.036f);
            else
            {
                m.At(s * 0.44f, 1.34f, -0.03f, 0f, 0f, -s * 90f).Turn("gold", 16, 0f, 0f, 0.045f, 0.01f, 0.03f, 0.03f, 0.05f, 0.06f, 0f, 0.14f);
                m.At(0f, 0f, 0f);
                // Tassels.
                m.Tube("gold", 0.006f, 0.006f, 6, V(s * 0.46f, 1.33f, -0.03f), V(s * 0.475f, 1.2f, -0.035f), V(s * 0.46f, 1.12f, -0.03f));
                m.At(s * 0.46f, 0.98f, -0.03f).Turn(tier == 2 ? "royal cloth" : "red cloth", 12, 0f, 0f, 0.034f, 0f, 0.022f, 0.1f, 0f, 0.12f);
                m.At(s * 0.46f, 1.1f, -0.03f).Ball("gold", 0f, 0f, 0f, 0.022f);
                m.At(0f, 0f, 0f);
            }
        }
        // Finial.
        if (tier == 1) m.At(0f, 1.5f, 0f).Turn(metal, 4, 0.02f, 0f, 0.05f, 0.05f, 0f, 0.2f);
        else if (tier == 2)
        {
            m.At(0f, 1.5f, 0f).Turn("gold", 16, 0.02f, 0f, 0.05f, 0.02f, 0.02f, 0.05f, 0f, 0.06f);
            m.At(0f, 1.54f, 0f).Plate("gold", 0.018f, 0.018f, P(-0.02f, 0f), P(0.02f, 0f), P(0.075f, 0.09f), P(0f, 0.25f), P(-0.075f, 0.09f));
            m.At(0f, 1.63f, -0.022f).Ball("blue enamel", 0f, 0f, 0f, 0.02f);
        }
        else
        {
            m.At(0f, 1.5f, 0f).Turn("gold", 24, 0.024f, 0f, 0.09f, 0.03f, 0.115f, 0.05f, 0.115f, 0.085f, 0.1f, 0.085f, 0.1f, 0.05f);
            m.At(0f, 1.52f, 0f).Ball("red cloth", V(0f, 0.06f, 0f), V(0.1f, 0.12f, 0.1f));
            for (int i = 0; i < 8; i++)
            {
                Vector3 p = Around(i * 45f + 22.5f, 0.108f, 1.58f);
                m.At(p, Quaternion.LookRotation(-new Vector3(p.x, 0f, p.z))).Plate("gold", 0.014f, 0.006f, P(-0.035f, 0f), P(0.035f, 0f), P(0.012f, 0.05f), P(0f, 0.1f), P(-0.012f, 0.05f));
                m.At(0f, 0f, 0f).Ball("ivory", p.x, 1.685f, p.z, 0.015f, 8);
                Vector3 q = Around(i * 45f, 0.118f, 1.567f);
                m.Ball(i % 2 == 0 ? "ruby" : "emerald", q.x, q.y, q.z, 0.015f, 8);
            }
            m.At(0f, 1.7f, 0f).Gem("ruby", 0.035f, 0f, 0.05f, 0.065f, 0.12f);
            m.Begin("Stars around the crown", V(0f, 1.63f, 0f), Vector3.up, 40f);
            for (int i = 0; i < 5; i++)
            {
                Vector3 p = Around(i * 72f, 0.24f, Mathf.Sin(i * 2.4f) * 0.05f);
                m.At(p, Quaternion.LookRotation(-new Vector3(p.x, 0f, p.z))).Plate("star", 0.008f, 0.012f, RelicMesh.Star(5, 0.036f, 0.015f));
            }
        }

        // The cloth: field, border, emblem; everything on it waves together.
        const float z = -0.035f;
        m.Begin("Cloth", default, default, 0f, true);
        string field = Pick(tier, "blue cloth", "royal cloth", "royal cloth");
        Vector3 On(float x, float v, float lift) => V(x, Mathf.Lerp(ClothTop, Hem(x, tier), v), z + lift);
        m.Sheet(field, 28, 18, (u, v) => On((u * 2f - 1f) * ClothHalf, v, 0f));
        float edge = Pick(tier, "a", "b", "c") == "a" ? 0.022f : 0.036f;
        foreach (float lift in new[] { -0.007f, 0.007f })
        {
            for (int s = -1; s <= 1; s += 2)
                m.Sheet(trim, 2, 18, (u, v) => On(s * (ClothHalf - edge * u), v, lift));
            m.Sheet(trim, 28, 2, (u, v) =>
            {
                float x = (u * 2f - 1f) * ClothHalf;
                return V(x, Hem(x, tier) + v * edge * 1.25f, z + lift);
            });
            if (tier == 3)
            {
                // Inner red panel with its own thin gold line.
                m.Sheet("gold", 20, 14, (u, v) => V((u * 2f - 1f) * 0.262f, Mathf.Lerp(1.255f, 0.535f, v), z + lift * 0.75f));
                m.Sheet("red cloth", 20, 14, (u, v) => V((u * 2f - 1f) * 0.25f, Mathf.Lerp(1.243f, 0.547f, v), z + lift * 1.1f));
            }
        }
        if (tier > 1)
            for (int i = 0; i < 27; i++)
            {
                float x = (i / 13f - 1f) * (ClothHalf - 0.008f), y = Hem(x, tier);
                m.At(x, y - 0.045f, z).Turn("gold", 6, 0f, 0f, 0.011f, 0.003f, 0.006f, 0.05f);
            }
        // Emblem: the cloud keep's tower.
        string sign = Pick(tier, "ivory", "gold", "gold");
        float c = tier == 1 ? 0.84f : 0.8f, k = tier == 1 ? 1f : 0.92f;
        m.At(0f, c, z, 0f, 0f, 0f, k).Plate(sign, 0.022f, 0.002f, P(-0.12f, -0.17f), P(0.12f, -0.17f), P(0.1f, 0.06f), P(-0.1f, 0.06f));
        m.Block(sign, V(0f, 0.085f, 0f), V(0.27f, 0.05f, 0.022f), 0.004f);
        for (int i = -1; i <= 1; i++) m.Block(sign, V(i * 0.1f, 0.135f, 0f), V(0.062f, 0.06f, 0.022f), 0.004f);
        m.Plate(tier == 1 ? "blue cloth" : "ebony", 0.03f, 0f, P(-0.035f, -0.17f), P(0.035f, -0.17f), P(0.035f, -0.07f), P(0f, -0.035f), P(-0.035f, -0.07f));
        if (tier > 1)
        {
            m.At(0f, 1.055f, z).Plate("gold", 0.024f, 0.004f, P(-0.09f, 0f), P(0.09f, 0f), P(0.11f, 0.1f), P(0.05f, 0.05f), P(0f, 0.12f), P(-0.05f, 0.05f), P(-0.11f, 0.1f));
            foreach (float s in new[] { -0.11f, 0f, 0.11f }) m.Ball(tier == 2 ? "silver" : "ruby", s, s == 0f ? 0.13f : 0.11f, 0f, 0.016f, 10);
        }
        if (tier == 3)
        {
            for (int s = -1; s <= 1; s += 2)
                for (int i = 0; i < 6; i++)
                {
                    float a = -70f + i * 25f;
                    Vector3 p = V(s * Mathf.Cos(a * Mathf.Deg2Rad) * 0.205f, 0.8f + Mathf.Sin(a * Mathf.Deg2Rad) * 0.2f, z);
                    m.At(p.x, p.y, p.z, 0f, 0f, s * (a + 35f)).Plate("gold", 0.02f, 0.004f, RelicMesh.Leaf(0.085f, 0.04f));
                }
            m.At(0f, 0.68f, z - 0.018f).Ball("ruby", 0f, 0f, 0f, 0.022f, 10);
            // Long streamers at both sides.
            for (int s = -1; s <= 1; s += 2)
                m.At(0f, 0f, 0f).Sheet("red cloth", 2, 16, (u, v) => V(s * (0.405f + 0.05f * u + 0.03f * v), Mathf.Lerp(1.3f, 0.42f + 0.05f * Mathf.Abs(u - 0.5f), v), z + 0.03f));
        }
    }

    // ---------- 1: the mirror crystal lantern ----------

    private static void Lantern(RelicMesh m, int tier)
    {
        string frame = Pick(tier, "iron", "silver", "gold"), trim = Pick(tier, "bronze", "gold", "violet"), glass = Pick(tier, "crystal", "crystal bright", "amethyst");
        // Foot and floor.
        m.Turn(frame, 6, 0f, 0f, 0.36f, 0f, 0.36f, 0.05f, 0.27f, 0.09f, 0.24f, 0.15f, 0.36f, 0.2f, 0.36f, 0.24f, 0f, 0.24f);
        if (tier > 1) m.Turn(trim, 6, 0.255f, 0.095f, 0.262f, 0.1f, 0.235f, 0.145f, 0.23f, 0.14f);
        // Posts and roof.
        for (int i = 0; i < 6; i++)
        {
            Vector3 p = Around(i * 60f, 0.315f);
            m.At(0f, 0f, 0f).Tube(frame, 0.018f, 0.018f, 2, V(p.x, 0.22f, p.z), V(p.x, 1.03f, p.z));
            if (tier > 1)
            {
                foreach (float y in new[] { 0.27f, 0.63f, 0.98f }) m.Ball(tier == 2 ? "gold" : "gold", p.x, y, p.z, 0.028f, 10);
                m.Tube("gold", 0.012f, 0.006f, 8, V(p.x, 0.86f, p.z), Around(i * 60f + 9f, 0.29f, 0.96f), Around(i * 60f + 30f, 0.272f, 1f));
                m.Tube("gold", 0.012f, 0.006f, 8, V(p.x, 0.86f, p.z), Around(i * 60f - 9f, 0.29f, 0.96f), Around(i * 60f - 30f, 0.272f, 1f));
            }
        }
        m.Turn(frame, 6, 0.3f, 1.02f, 0.4f, 1.02f, 0.4f, 1.06f, 0.24f, 1.2f, 0.12f, 1.28f, 0.12f, 1.32f, 0f, 1.36f);
        if (tier > 1)
            for (int i = 0; i < 6; i++)
            {
                m.Tube("gold", 0.014f, 0.01f, 4, Around(i * 60f, 0.4f, 1.065f), Around(i * 60f, 0.24f, 1.205f), Around(i * 60f, 0.12f, 1.29f));
                Vector3 p = Around(i * 60f, 0.41f, 1.06f);
                m.At(p.x, p.y, p.z).Turn("gold", 10, 0.018f, 0f, 0.03f, 0.03f, 0f, 0.11f);
                m.At(p.x, p.y - 0.1f, p.z).Gem(glass, 0.02f, 0f, 0.04f, 0.055f, 0.09f);
                m.At(0f, 0f, 0f);
            }
        // Hanging ring, or a moon on the finest one.
        if (tier < 3) m.At(0f, 1.45f, 0f, 90f).Ring(tier == 1 ? frame : "gold", 0.085f, 0.016f, 0f, 1f, 24);
        else
        {
            m.At(0f, 1.35f, 0f).Turn("gold", 16, 0.05f, 0f, 0.06f, 0.02f, 0.02f, 0.06f, 0f, 0.07f);
            var moon = new List<Vector2>();
            for (int i = 0; i <= 14; i++) { float a = (-150f + i * 300f / 14f - 90f) * Mathf.Deg2Rad; moon.Add(P(Mathf.Cos(a) * 0.12f, Mathf.Sin(a) * 0.12f)); }
            // The crescent as a tapering bent bar.
            for (int s = -1; s <= 1; s += 2)
                m.At(0f, 1.53f, 0f).Tube("gold", 0.026f, 0.003f, 12, V(0f, -0.12f, 0f), V(s * 0.085f, -0.085f, 0f), V(s * 0.12f, 0f, 0f), V(s * 0.075f, 0.09f, 0f));
            m.At(0f, 1.53f, 0f).Plate("star", 0.012f, 0.014f, RelicMesh.Star(4, 0.06f, 0.018f));
        }
        // The crystal.
        if (tier == 1) m.At(0f, 0.24f, 0f, 0f, 15f).Gem(glass, 0.105f, 0f, 0.13f, 0.4f, 0.6f);
        else
        {
            for (int i = 0; i < (tier == 2 ? 5 : 8); i++)
            {
                float a = i * 360f / (tier == 2 ? 5 : 8);
                Vector3 p = Around(a, tier == 2 ? 0.13f : 0.17f, 0.22f);
                m.At(p, Quaternion.AngleAxis(24f, Vector3.Cross(Vector3.up, new Vector3(p.x, 0f, p.z)))).Gem(tier == 3 && i % 2 == 0 ? "crystal bright" : glass, 0.042f, 0f, 0.06f, 0.15f + (i % 3) * 0.04f, 0.24f + (i % 3) * 0.05f);
            }
            m.Begin("Crystal", V(0f, tier == 2 ? 0.63f : 0.7f, 0f), Vector3.up, tier == 2 ? 20f : 34f);
            m.Gem(glass, tier == 2 ? 0.125f : 0.14f, -0.3f, -0.1f, 0.12f, 0.29f);
            if (tier == 3)
            {
                m.At(0f, 0f, 0f, 18f).Ring("gold", 0.205f, 0.008f, 0f, 1f, 40, 6);
                for (int i = 0; i < 6; i++) { Vector3 p = Around(i * 60f, 0.205f); m.At(0f, 0f, 0f, 18f).Ball("star", p.x, p.y, p.z, 0.016f, 8); }
            }
        }
        // Mirrors: standing between the posts, circling outside on the finest one.
        if (tier == 2)
            for (int i = 0; i < 6; i += 2)
            {
                Vector3 p = Around(i * 60f + 90f, 0.275f, 0.46f);
                m.At(p, Quaternion.LookRotation(new Vector3(p.x, 0.12f, p.z)));
                m.Plate("gold", 0.02f, 0f, RelicMesh.Star(10, 0.105f, 0.104f)).Plate("mirror", 0.034f, 0.002f, RelicMesh.Star(10, 0.085f, 0.084f));
            }
        if (tier == 3)
        {
            m.Begin("Mirror shards", V(0f, 0.68f, 0f), Vector3.up, -24f);
            for (int i = 0; i < 8; i++)
            {
                Vector3 p = Around(i * 45f, 0.5f, Mathf.Sin(i * 1.9f) * 0.2f);
                float s = 0.75f + (i % 3) * 0.22f;
                Quaternion q = Quaternion.LookRotation(new Vector3(p.x, 0f, p.z)) * Quaternion.Euler(0f, 0f, i * 37f);
                m.At(p, q).Plate("gold", 0.014f, 0f, P(-0.05f * s, -0.02f * s), P(0f, -0.11f * s), P(0.055f * s, 0.01f * s), P(0.01f * s, 0.12f * s));
                m.Plate("mirror", 0.024f, 0.004f, P(-0.038f * s, -0.015f * s), P(0f, -0.088f * s), P(0.043f * s, 0.008f * s), P(0.008f * s, 0.096f * s));
            }
        }
    }

    // ---------- 2: the golden jaguar ----------

    private static void Jaguar(RelicMesh m, int tier)
    {
        string coat = Pick(tier, "bronze", "gold", "gold"), mark = Pick(tier, "basalt", "onyx", "onyx"), eye = Pick(tier, "amber", "emerald", "emerald");
        // Plinth.
        if (tier == 1)
        {
            m.Block("stone", V(0f, 0.06f, 0.04f), V(0.86f, 0.12f, 1.02f), 0.03f);
            m.Block("stone", V(0f, 0.19f, 0.04f), V(0.7f, 0.14f, 0.86f), 0.03f);
        }
        else
        {
            m.Block(tier == 2 ? "basalt" : "jade", V(0f, 0.05f, 0.04f), V(0.92f, 0.1f, 1.08f), 0.025f);
            m.Block("gold", V(0f, 0.115f, 0.04f), V(0.83f, 0.035f, 0.99f), 0.01f);
            m.Block(tier == 2 ? "basalt" : "jade", V(0f, 0.19f, 0.04f), V(0.76f, 0.12f, 0.92f), 0.02f);
            m.Block("gold", V(0f, 0.25f, 0.04f), V(0.8f, 0.03f, 0.96f), 0.01f);
            // Step fret on the front and the sides.
            for (int i = -2; i <= 2; i++)
            {
                m.Block("gold", V(i * 0.14f, 0.18f, -0.425f), V(0.075f, 0.06f, 0.02f), 0.004f).Block(tier == 2 ? "jade" : "ruby", V(i * 0.14f, 0.18f, -0.437f), V(0.03f, 0.03f, 0.012f), 0.003f);
                for (int s = -1; s <= 1; s += 2) m.Block("gold", V(s * 0.385f, 0.18f, 0.04f + i * 0.17f), V(0.02f, 0.06f, 0.09f), 0.004f);
            }
        }
        m.At(0f, -0.02f, 0f);
        // Seated body.
        m.Ball(coat, V(0f, 0.6f, 0.15f), V(0.26f, 0.32f, 0.32f), -18f);
        m.Ball(coat, V(0f, 0.86f, -0.07f), V(0.215f, 0.32f, 0.22f), 14f);
        m.Ball(coat, V(0f, 1.08f, -0.13f), V(0.165f, 0.2f, 0.17f));
        for (int s = -1; s <= 1; s += 2)
        {
            m.Ball(coat, V(s * 0.215f, 0.5f, 0.12f), V(0.125f, 0.22f, 0.26f), 12f);
            m.Ball(coat, V(s * 0.245f, 0.33f, -0.1f), V(0.075f, 0.055f, 0.16f));
            m.Tube(coat, 0.092f, 0.062f, 8, V(s * 0.13f, 0.86f, -0.16f), V(s * 0.14f, 0.62f, -0.25f), V(s * 0.125f, 0.34f, -0.27f));
            m.Ball(coat, V(s * 0.125f, 0.33f, -0.32f), V(0.075f, 0.052f, 0.11f));
            for (int t = -1; t <= 1; t++)
            {
                m.Ball(tier == 1 ? mark : "ivory", s * 0.125f + t * 0.04f, 0.315f, -0.425f, 0.014f, 8);
                m.Ball(tier == 1 ? mark : "ivory", s * 0.245f + t * 0.038f, 0.315f, -0.255f, 0.013f, 8);
            }
        }
        // Head.
        m.Ball(coat, V(0f, 1.29f, -0.2f), V(0.2f, 0.17f, 0.19f));
        m.Ball(coat, V(0f, 1.235f, -0.35f), V(0.085f, 0.06f, 0.09f));
        m.Ball(mark, V(0f, 1.285f, -0.425f), V(0.04f, 0.026f, 0.024f), 0f, 0f, 10);
        m.Ball(coat, V(0f, 1.175f, -0.32f), V(0.075f, 0.04f, 0.085f));
        for (int s = -1; s <= 1; s += 2)
        {
            m.Ball(coat, V(s * 0.05f, 1.235f, -0.395f), V(0.056f, 0.045f, 0.05f));
            m.Ball(coat, V(s * 0.12f, 1.23f, -0.25f), V(0.08f, 0.085f, 0.1f));
            m.Ball(coat, V(s * 0.145f, 1.43f, -0.15f), V(0.062f, 0.075f, 0.035f), 0f, -s * 18f);
            m.Ball(mark, V(s * 0.147f, 1.43f, -0.172f), V(0.036f, 0.047f, 0.022f), 0f, -s * 18f, 10);
            m.Ball(mark, V(s * 0.088f, 1.325f, -0.355f), V(0.047f, 0.028f, 0.03f), 0f, s * 16f, 12);
            m.Ball(eye, V(s * 0.088f, 1.325f, -0.374f), V(0.03f, 0.02f, 0.02f), 0f, s * 16f, 12);
            m.Ball(coat, V(s * 0.09f, 1.365f, -0.352f), V(0.062f, 0.018f, 0.035f), 0f, s * 16f, 12);
            // Fangs.
            m.At(s * 0.04f, 1.145f, -0.4f).Turn("ivory", 8, 0f, 0f, 0.012f, 0.045f, 0.012f, 0.055f);
            m.At(0f, -0.02f, 0f);
        }
        m.Tube(coat, 0.055f, 0.03f, 22, V(0f, 0.36f, 0.42f), V(0.24f, 0.32f, 0.44f), V(0.36f, 0.32f, 0.2f), V(0.355f, 0.33f, -0.08f), V(0.31f, 0.36f, -0.24f));
        m.Ball(mark, V(0.318f, 0.352f, -0.225f), V(0.038f, 0.038f, 0.07f), -12f, 0f, 12);
        // Coat pattern, on the surface of the body's own shapes.
        void Spot(Vector3 c, Vector3 r, float yaw, float pitch, float tilt, float size)
        {
            Vector3 d = Quaternion.Euler(-pitch, yaw, 0f) * Vector3.back;
            Quaternion t = Quaternion.Euler(tilt, 0f, 0f);
            Vector3 p = c + t * Vector3.Scale(r, d), n = t * new Vector3(d.x / r.x, d.y / r.y, d.z / r.z).normalized;
            m.At(p + Vector3.up * -0.02f, Quaternion.FromToRotation(Vector3.up, n));
            if (tier == 1) m.Ball(mark, Vector3.zero, V(size, 0.006f, size * 0.8f), 0f, 0f, 10);
            else
            {
                m.Ring(mark, size, size * 0.3f, 0f, 0.45f, 12, 6);
                m.Ball(tier == 2 ? mark : "jade", Vector3.zero, V(size * 0.5f, 0.008f, size * 0.5f), 0f, 0f, 8);
            }
        }
        for (int s = -1; s <= 1; s += 2)
        {
            foreach ((float yaw, float pitch) in new[] { (92f, 36f), (112f, 22f), (128f, 44f), (138f, 12f), (155f, 28f), (165f, 52f), (174f, 6f) })
                Spot(V(0f, 0.6f, 0.15f), V(0.26f, 0.32f, 0.32f), s * yaw, pitch, -18f, 0.036f);
            foreach ((float yaw, float pitch) in new[] { (22f, 30f), (48f, 12f), (52f, 40f), (78f, 24f), (84f, 0f), (104f, 34f), (112f, 8f), (138f, 22f), (160f, 40f), (166f, 8f) })
                Spot(V(0f, 0.86f, -0.07f), V(0.215f, 0.32f, 0.22f), s * yaw, pitch, 14f, 0.033f);
            foreach ((float yaw, float pitch) in new[] { (28f, 22f), (54f, 42f), (58f, 4f), (84f, 24f), (90f, 54f), (96f, -8f), (112f, 34f), (124f, 8f), (148f, 24f) })
                Spot(V(s * 0.215f, 0.5f, 0.12f), V(0.125f, 0.22f, 0.26f), s * yaw, pitch, 12f, 0.034f);
            Spot(V(0f, 1.29f, -0.2f), V(0.2f, 0.17f, 0.19f), s * 35f, 58f, 0f, 0.018f);
            Spot(V(0f, 1.29f, -0.2f), V(0.2f, 0.17f, 0.19f), s * 110f, 25f, 0f, 0.022f);
        }
        m.At(0f, -0.02f, 0f);
        if (tier == 1) return;

        // Collar.
        m.At(0f, 1.05f, -0.12f, 12f).Ring(tier == 2 ? "jade" : "royal cloth", 0.178f, 0.03f, 0f, 1f, 32).Ring("gold", 0.182f, 0.014f, 0.035f, 1f, 32).Ring("gold", 0.182f, 0.014f, -0.035f, 1f, 32);
        for (int i = 0; i < 7; i++)
        {
            Vector3 p = Around(-90f + (i - 3) * 19f, 0.208f, -0.045f);
            m.Ball(tier == 2 ? "gold" : i % 2 == 0 ? "ruby" : "emerald", p.x, p.y, p.z, i == 3 ? 0.026f : 0.017f, 10);
        }
        if (tier == 2) return;

        // The finest: sun disc behind, feather crown, breast plate, corner jewels.
        m.At(0f, 1.0f, -0.292f, -12f).Plate("gold", 0.02f, 0.02f, RelicMesh.Star(8, 0.085f, 0.05f));
        m.At(0f, 1.0f, -0.322f).Ball("ruby", 0f, 0f, 0f, 0.026f, 12);
        for (int i = -4; i <= 4; i++)
        {
            float a = i * 19f, length = 0.36f - Mathf.Abs(i) * 0.018f;
            m.At(0f, 1.36f, -0.06f, 12f, 0f, -a).Plate(i % 2 == 0 ? "jade" : "red cloth", 0.012f, 0.006f, Shift(RelicMesh.Leaf(length, 0.095f), 0.1f));
            m.Plate("gold", 0.026f, 0.004f, Shift(RelicMesh.Leaf(length * 0.45f, 0.034f), 0.1f));
            m.Ball("gold", 0f, 0.1f + length * 0.84f, 0f, 0.016f, 8);
        }
        m.At(0f, 1.43f, -0.1f, 90f).Ring("gold", 0.105f, 0.02f, 0f, 1f, 28);
        m.At(0f, 1.52f, -0.17f).Gem("emerald", 0.03f, -0.045f, -0.005f, 0.005f, 0.045f);
        for (int x = -1; x <= 1; x += 2)
            foreach (float cz in new[] { -0.38f, 0.46f })
                m.At(x * 0.37f, 0.265f, cz).Turn("gold", 12, 0.045f, 0f, 0.05f, 0.03f, 0.03f, 0.04f, 0f, 0.045f).Gem("emerald", 0.03f, 0.03f, 0.07f, 0.085f, 0.13f);
        m.Begin("Sun disc", V(0f, 1.02f, 0.5f), Vector3.forward, 9f);
        m.At(0f, 0f, 0f, 90f).Turn("gold", 40, 0f, -0.02f, 0.3f, -0.02f, 0.33f, 0f, 0.3f, 0.02f, 0f, 0.02f).Ring("jade", 0.235f, 0.02f, 0f, 1.6f, 40);
        for (int i = 0; i < 16; i++)
            m.At(0f, 0f, 0f, 0f, 0f, i * 22.5f).Plate(i % 2 == 0 ? "gold" : "sun", 0.02f, 0.004f, P(-0.045f, 0.32f), P(0.045f, 0.32f), P(0f, i % 2 == 0 ? 0.52f : 0.43f));
    }

    private static Vector2[] Shift(Vector2[] shape, float up)
    {
        for (int i = 0; i < shape.Length; i++) shape[i].y += up;
        return shape;
    }

    // ---------- 3: the vault dial ----------

    private static void Dial(RelicMesh m, int tier)
    {
        string body = Pick(tier, "steel", "brass", "gold"), dark = Pick(tier, "iron", "red enamel", "night"), trim = Pick(tier, "iron", "silver", "gold");
        const float y = 0.92f, r = 0.47f;
        // Stand.
        m.Block(tier == 1 ? "iron" : tier == 2 ? "ebony" : "night", V(0f, 0.06f, 0f), V(0.86f, 0.12f, 0.46f), 0.03f);
        if (tier > 1) m.Block("gold", V(0f, 0.13f, 0f), V(0.78f, 0.03f, 0.38f), 0.01f);
        for (int s = -1; s <= 1; s += 2)
        {
            m.Tube(trim, 0.05f, 0.035f, 12, V(s * 0.2f, 0.1f, 0f), V(s * 0.42f, 0.36f, 0f), V(s * 0.585f, 0.66f, 0f), V(s * 0.575f, y, 0f));
            m.At(s * 0.5f, y, 0f, 0f, 0f, s * 90f).Turn(tier == 1 ? "iron" : "gold", 16, 0f, -0.13f, 0.05f, -0.12f, 0.06f, -0.09f, 0.045f, -0.06f, 0.03f, 0.05f);
            m.At(0f, 0f, 0f);
            for (int f = -1; f <= 1; f += 2) m.At(s * 0.34f, 0.12f, f * 0.14f).Turn(tier == 1 ? "steel" : "gold", 8, 0.04f, 0f, 0.035f, 0.025f, 0f, 0.03f);
            m.At(0f, 0f, 0f);
        }
        // The door plate, the same on both sides.
        m.At(0f, y, 0f, 90f).Turn(body, 48, 0f, -0.055f, 0.4f, -0.055f, 0.42f, -0.075f, r, -0.075f, r + 0.02f, -0.05f, r + 0.02f, 0.05f, r, 0.075f, 0.42f, 0.075f, 0.4f, 0.055f, 0f, 0.055f);
        int marks = tier == 1 ? 12 : tier == 2 ? 24 : 36;
        for (int side = -1; side <= 1; side += 2)
        {
            m.At(0f, y, 0f, 90f).Turn(dark, 48, 0.3f, side * 0.056f, 0.385f, side * 0.056f, 0.385f, side * 0.06f, 0.3f, side * 0.06f);
            m.Ring(tier == 1 ? "iron" : "gold", 0.295f, 0.012f, side * 0.058f, 1f, 48, 6);
            if (tier > 1) m.Ring("gold", 0.445f, 0.012f, side * 0.076f, 1f, 48, 6);
            for (int i = 0; i < marks; i++)
            {
                bool big = i % (marks / 12) == 0;
                m.At(0f, y, 0f, 0f, 0f, i * 360f / marks).Block(tier == 3 && big ? "sun" : tier == 1 ? "ivory" : "silver", V(0f, big ? 0.343f : 0.36f, side * 0.063f), V(big ? 0.016f : 0.008f, big ? 0.07f : 0.035f, 0.012f), 0.002f);
            }
            // Pointer at the top.
            m.At(0f, y + 0.455f, side * 0.085f).Plate(tier == 1 ? "red enamel" : "ruby", 0.02f, 0.006f, P(-0.035f, 0.03f), P(0.035f, 0.03f), P(0f, -0.045f));
        }
        for (int i = 0; i < (tier == 1 ? 8 : 12); i++)
        {
            float a = i * 360f / (tier == 1 ? 8 : 12) + 15f;
            Vector3 p = V(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad), 0f) * (r + 0.02f);
            if (tier < 3) m.At(p.x, y + p.y, 0f, 0f, 0f, a - 90f).Turn(tier == 1 ? "iron" : "gold", 10, 0.036f, -0.005f, 0.034f, 0.018f, 0f, 0.026f);
        }

        // Turning handle.
        int spokes = tier == 1 ? 4 : tier == 2 ? 5 : 6;
        m.Begin("Handle", V(0f, y, 0f), Vector3.forward, tier == 1 ? 14f : 22f);
        for (int side = -1; side <= 1; side += 2)
        {
            float z = side * 0.15f;
            m.At(0f, 0f, side * 0.05f, side * 90f).Turn(tier == 1 ? "iron" : "gold", 24, 0.12f, 0f, 0.11f, 0.03f, 0.07f, 0.045f, 0.065f, 0.12f, 0.085f, 0.13f, 0.06f, 0.155f, 0f, 0.16f);
            if (tier > 1) m.At(0f, 0f, side * 0.21f).Ball(tier == 2 ? "red enamel" : "ruby", Vector3.zero, V(0.045f, 0.045f, 0.03f));
            for (int i = 0; i < spokes; i++)
            {
                float a = i * 360f / spokes * Mathf.Deg2Rad;
                Vector3 d = V(Mathf.Sin(a), Mathf.Cos(a), 0f);
                m.At(0f, 0f, 0f).Tube(tier == 1 ? "steel" : body, 0.022f, 0.015f, 2, d * 0.05f + Vector3.forward * z, d * 0.27f + Vector3.forward * z);
                m.Ball(tier == 1 ? "iron" : tier == 2 ? "ebony" : "gold", d * 0.28f + Vector3.forward * z, Vector3.one * 0.034f, 0f, 0f, 12);
                if (tier == 3) m.Ball(i % 2 == 0 ? "ruby" : "amber", d * 0.28f + Vector3.forward * (z + side * 0.03f), Vector3.one * 0.016f, 0f, 0f, 8);
            }
            if (tier > 1) m.At(0f, 0f, z, 90f).Ring("gold", 0.2f, 0.012f, 0f, 1f, 40, 8);
        }
        if (tier == 1) return;

        if (tier == 2)
        {
            // A crest over the dial.
            m.Begin("Crest").At(0f, y + 0.5f, 0f).Plate("gold", 0.05f, 0.01f, P(-0.14f, 0f), P(0.14f, 0f), P(0.09f, 0.06f), P(0.04f, 0.05f), P(0f, 0.13f), P(-0.04f, 0.05f), P(-0.09f, 0.06f));
            return;
        }
        // The finest: a gear ring turning the other way, small wheels, the city's towers on the stand.
        m.Begin("Gear ring", V(0f, y, 0f), Vector3.forward, -12f);
        m.At(0f, 0f, 0f, 90f).Ring("gold", r + 0.045f, 0.022f, 0f, 1.6f, 60);
        for (int i = 0; i < 24; i++)
            m.At(0f, 0f, 0f, 0f, 0f, i * 15f).Block(i % 2 == 0 ? "gold" : "silver", V(0f, r + 0.08f, 0f), V(0.05f, 0.055f, 0.06f), 0.01f);
        for (int s = -1; s <= 1; s += 2)
        {
            m.Begin("Small wheel", V(s * 0.3f, 0.36f, 0f), Vector3.forward, s * 48f);
            m.At(0f, 0f, 0f, 90f).Turn("silver", 24, 0f, -0.025f, 0.09f, -0.025f, 0.09f, 0.025f, 0f, 0.025f).Ring("gold", 0.055f, 0.01f, -0.026f).Ring("gold", 0.055f, 0.01f, 0.026f);
            for (int i = 0; i < 10; i++) m.At(0f, 0f, 0f, 0f, 0f, i * 36f).Block("silver", V(0f, 0.1f, 0f), V(0.03f, 0.03f, 0.05f), 0.006f);
        }
        m.Begin("City");
        float[] heights = { 0.12f, 0.2f, 0.15f, 0.27f, 0.17f, 0.23f, 0.13f };
        for (int i = 0; i < heights.Length; i++)
            for (int side = -1; side <= 1; side += 2)
            {
                float x = (i - 3) * 0.095f, h = heights[side < 0 ? i : 6 - i], z = side * 0.135f;
                m.At(0f, 0f, 0f).Block("night", V(x, 0.14f + h * 0.5f, z), V(0.075f, h, 0.075f), 0.006f);
                m.At(x, 0.14f + h, z).Turn("gold", 4, 0.045f, 0f, 0.03f, 0.012f, 0f, 0.05f);
                m.At(0f, 0f, 0f);
                for (int w = 0; w < Mathf.FloorToInt(h / 0.045f); w++)
                    for (int c = -1; c <= 1; c += 2)
                        if ((w * 3 + i + c) % 4 != 0) m.Block("star", V(x + c * 0.017f, 0.17f + w * 0.042f, z + side * 0.037f), V(0.014f, 0.02f, 0.008f), 0.001f);
            }
        // A fixed arch over the gear carries the top jewel.
        m.At(0f, 0f, 0f).Tube("gold", 0.024f, 0.024f, 28, V(-0.62f, y, 0f), V(-0.57f, y + 0.36f, 0f), V(-0.32f, y + 0.6f, 0f), V(0f, y + 0.68f, 0f), V(0.32f, y + 0.6f, 0f), V(0.57f, y + 0.36f, 0f), V(0.62f, y, 0f));
        m.At(0f, y + 0.69f, 0f).Turn("gold", 20, 0.07f, 0f, 0.09f, 0.02f, 0.03f, 0.04f, 0f, 0.045f).Gem("ruby", 0.055f, 0.03f, 0.09f, 0.11f, 0.19f, 8);
    }

    // ---------- 4: the star sphere ----------

    private static void Sphere(RelicMesh m, int tier)
    {
        string metal = Pick(tier, "bronze", "silver", "gold"), trim = Pick(tier, "bronze", "gold", "gold");
        const float y = 0.98f;
        // Foot.
        if (tier == 1) m.Turn("wood", 8, 0f, 0f, 0.28f, 0f, 0.28f, 0.05f, 0.2f, 0.09f, 0f, 0.09f).Turn("bronze", 20, 0.12f, 0.09f, 0.05f, 0.15f, 0.035f, 0.3f, 0.06f, 0.34f, 0.035f, 0.38f, 0.045f, 0.48f, 0f, 0.48f);
        else
        {
            m.Turn(tier == 2 ? "blue enamel" : "night", 32, 0f, 0.05f, 0.31f, 0.05f, 0.31f, 0.09f, 0.24f, 0.13f, 0f, 0.13f);
            m.Ring("gold", 0.31f, 0.016f, 0.09f).Ring("gold", 0.24f, 0.012f, 0.13f);
            m.Turn(trim, 28, 0.17f, 0.12f, 0.15f, 0.15f, 0.06f, 0.2f, 0.04f, 0.27f, 0.075f, 0.31f, 0.075f, 0.335f, 0.04f, 0.37f, 0.05f, 0.47f, 0f, 0.48f);
            int feet = tier == 2 ? 3 : 4;
            for (int i = 0; i < feet; i++)
            {
                float a = i * 360f / feet + 45f;
                m.Tube("gold", 0.035f, 0.022f, 8, Around(a, 0.22f, 0.1f), Around(a, 0.32f, 0.11f), Around(a, 0.38f, 0.03f));
                Vector3 p = Around(a, 0.385f, 0.03f);
                m.Ball(tier == 2 ? "gold" : "amethyst", p.x, p.y, p.z, 0.036f, 12);
            }
            for (int i = 0; i < 12; i++)
            {
                Vector3 p = Around(i * 30f, 0.275f, 0.113f);
                m.At(p, Quaternion.FromToRotation(Vector3.back, new Vector3(p.x, 0.9f, p.z).normalized)).Plate(tier == 2 ? "silver" : "star", 0.008f, 0.006f, RelicMesh.Star(4, 0.024f, 0.009f));
            }
        }
        m.At(0f, 0f, 0f);
        // Fixed rings: the meridian and the horizon, held by arms.
        m.At(0f, y, 0f, 90f).Ring(metal, 0.5f, 0.02f, 0f, 1.5f, 60);
        m.At(0f, y, 0f).Ring(metal, 0.5f, 0.022f, 0f, 0.6f, 60);
        for (int i = 0; i < (tier == 1 ? 12 : 36); i++)
        {
            Vector3 p = Around(i * (tier == 1 ? 30f : 10f), 0.52f);
            m.Block(tier == 1 ? "iron" : i % 3 == 0 ? "gold" : "ebony", p, Vector3.one * (i % 3 == 0 && tier > 1 ? 0.024f : 0.014f), 0.003f);
        }
        m.At(0f, 0f, 0f);
        for (int s = -1; s <= 1; s += 2)
        {
            m.Tube(trim, 0.024f, 0.016f, 10, V(0f, 0.42f, 0f), V(s * 0.3f, 0.5f, 0f), V(s * 0.5f, 0.74f, 0f), V(s * 0.52f, y, 0f));
            m.Tube(trim, 0.024f, 0.016f, 10, V(0f, 0.42f, 0f), V(0f, 0.5f, s * 0.3f), V(0f, 0.74f, s * 0.5f), V(0f, y, s * 0.52f));
        }
        m.At(0f, y + 0.5f, 0f).Turn(trim, 16, 0.03f, 0f, 0.045f, 0.02f, 0.02f, 0.045f, 0.03f, 0.06f, 0f, tier == 1 ? 0.09f : 0.13f);
        if (tier == 3) m.At(0f, y + 0.68f, 0f).Plate("star", 0.014f, 0.022f, RelicMesh.Star(8, 0.085f, 0.03f));

        // The world in the middle.
        Vector3 centre = V(0f, y, 0f);
        m.Begin("Axis").At(0f, y, 0f, 0f, 0f, 23f).Tube(trim, 0.008f, 0.008f, 2, V(0f, -0.47f, 0f), V(0f, 0.47f, 0f));
        m.Begin("Globe", centre, Quaternion.Euler(0f, 0f, 23f) * Vector3.up, 26f);
        if (tier < 3)
        {
            m.Ball("blue enamel", 0f, 0f, 0f, tier == 1 ? 0.13f : 0.15f, 28);
            float g = tier == 1 ? 0.13f : 0.15f;
            foreach ((float yaw, float pitch, float size) in new[] { (10f, 20f, 0.06f), (60f, 35f, 0.045f), (100f, -10f, 0.07f), (170f, 25f, 0.055f), (215f, -25f, 0.06f), (280f, 15f, 0.07f), (320f, -35f, 0.045f) })
            {
                Vector3 d = Quaternion.Euler(-pitch, yaw, 0f) * Vector3.back;
                m.At(d * g * 0.97f, Quaternion.FromToRotation(Vector3.up, d)).Ball(tier == 1 ? "bronze" : "gold", Vector3.zero, V(size, 0.014f, size * 0.7f), 0f, 0f, 10);
            }
        }
        else
        {
            m.Ball("sun", 0f, 0f, 0f, 0.115f, 24);
            for (int i = 0; i < 20; i++)
            {
                float h = 1f - (i + 0.5f) / 10f, a = i * 137.5f;
                Vector3 d = Around(a, Mathf.Sqrt(1f - h * h), h);
                m.At(d * 0.1f, Quaternion.FromToRotation(Vector3.up, d)).Turn("gold", 6, 0.024f, 0f, 0f, i % 2 == 0 ? 0.105f : 0.07f);
            }
        }
        // Turning rings with what travels on them.
        m.Begin("Orbit", centre, Vector3.up, 24f).At(0f, 0f, 0f, 0f, 0f, 24f);
        if (tier == 1) m.Ring("brass", 0.4f, 0.012f, 0f, 1.6f, 48).Ball("ivory", 0.4f, 0f, 0f, 0.036f);
        else
        {
            // The ecliptic: a wide band with stars.
            m.Turn(tier == 2 ? "blue enamel" : "night", 60, 0.405f, -0.045f, 0.415f, -0.045f, 0.415f, 0.045f, 0.405f, 0.045f, 0.405f, -0.045f);
            m.Ring("gold", 0.41f, 0.009f, 0.047f, 1f, 60, 6).Ring("gold", 0.41f, 0.009f, -0.047f, 1f, 60, 6);
            for (int i = 0; i < 12; i++)
            {
                Vector3 p = Around(i * 30f, 0.418f);
                Quaternion tilt = Quaternion.Euler(0f, 0f, 24f);
                m.At(tilt * p, tilt * Quaternion.LookRotation(-p)).Plate(tier == 2 ? "gold" : "star", 0.006f, 0.005f, RelicMesh.Star(5, 0.03f, 0.012f));
            }
        }
        if (tier > 1)
        {
            m.Begin("Moon ring", centre, new Vector3(0.35f, 1f, 0.2f).normalized, -38f).At(0f, 0f, 0f, 62f, 20f);
            m.Ring(tier == 2 ? "silver" : "gold", 0.31f, 0.009f, 0f, 1.4f, 48).Ball("ivory", 0.31f, 0f, 0f, 0.04f);
            if (tier == 3) m.Ball("ruby", -0.31f, 0f, 0f, 0.028f).Ball("crystal bright", 0f, 0f, 0.31f, 0.024f);
        }
        if (tier < 3) return;
        m.Begin("Ringed planet", centre, new Vector3(-0.3f, 1f, 0.4f).normalized, 55f).At(0f, 0f, 0f, -48f, 70f);
        m.Ring("silver", 0.235f, 0.007f, 0f, 1f, 40).Ball("amber", 0.235f, 0f, 0f, 0.034f);
        m.At(Quaternion.Euler(-48f, 70f, 0f) * V(0.235f, 0f, 0f), Quaternion.Euler(20f, 0f, 30f)).Ring("ivory", 0.055f, 0.007f, 0f, 0.3f, 20, 6);
        // Constellations on an unseen outer shell: Cassiopeia, Cygnus, Lyra (the observatory's own).
        m.Begin("Constellations", centre, new Vector3(0.15f, 1f, 0f).normalized, 7f);
        Vector3 Sky(float yaw, float pitch) => Quaternion.Euler(-pitch, yaw, 0f) * Vector3.back * 0.6f;
        void Figure(float yaw, float pitch, Vector2[] stars, int[] lines)
        {
            for (int i = 0; i + 1 < lines.Length; i += 2)
                m.At(0f, 0f, 0f).Tube("crystal", 0.0035f, 0.0035f, 3, Sky(yaw + stars[lines[i]].x, pitch + stars[lines[i]].y), Sky(yaw + stars[lines[i + 1]].x, pitch + stars[lines[i + 1]].y));
            for (int i = 0; i < stars.Length; i++)
            {
                Vector3 p = Sky(yaw + stars[i].x, pitch + stars[i].y);
                m.At(p, Quaternion.LookRotation(-p)).Plate("star", 0.008f, 0.014f, RelicMesh.Star(4, i % 2 == 0 ? 0.034f : 0.025f, 0.009f));
            }
        }
        Figure(0f, 32f, new[] { P(-24f, 8f), P(-13f, -4f), P(0f, 5f), P(12f, -5f), P(24f, 7f) }, new[] { 0, 1, 1, 2, 2, 3, 3, 4 });
        Figure(120f, 8f, new[] { P(0f, 20f), P(0f, 7f), P(0f, -20f), P(-18f, 10f), P(18f, 4f), P(0f, -6f) }, new[] { 0, 1, 1, 5, 5, 2, 3, 1, 1, 4 });
        Figure(240f, 22f, new[] { P(0f, 16f), P(-7f, 4f), P(7f, 3f), P(-5f, -12f), P(8f, -13f) }, new[] { 0, 1, 1, 2, 2, 0, 1, 3, 3, 4, 4, 2 });
    }
}
