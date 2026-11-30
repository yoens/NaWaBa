using UnityEngine;

// The water running under a water wheel (숲 3 · 유적 수로). It replaces the builder's old "Stream"
// box (a fixed block of water hanging in the air, user feedback 2026-11-30): a sheet of water at
// the channels' water height runs along the wheel's trench (local +Z), rises a little where the
// paddles dip in, ripples, carries the river's moving streaks (RiverWaterFlow), and the paddles
// throw small drops. Made at runtime by AqueductWheel, so existing scenes change without a rebuild.
// Stops while the stage is paused (handoff).
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class AqueductStream : MonoBehaviour
{
    private const int Along = 28, Across = 5, DropCount = 12;
    private const float Start = -1.1f, End = 1.1f;     // the trench (AqueductWheel's holder, local)
    private const float Width = 0.5f, Level = 0.21f;   // as the channel water (RuinAqueductBuilder)
    private const float WheelZ = 0f, Hump = 0.07f;
    private const float Speed = 2.5f;                  // m/s along the trench
    private const float StreakRepeat = Speed * 16f / 11f;   // RiverWaterFlow: 11 m/s over 16 m per repeat

    private Mesh mesh;
    private Vector3[] rest, moved;
    private Transform[] drops;
    private Vector3[] dropVelocity;
    private RiverWaterFlow flow;
    private float clock, spawn;

    private bool paused;
    public bool Paused
    {
        get => paused;
        set
        {
            paused = value;
            if (flow != null) flow.Paused = value;
        }
    }

    public static AqueductStream Create(Transform holder, Material water)
    {
        var go = new GameObject("Stream (flowing)");
        go.transform.SetParent(holder, false);
        go.SetActive(false);   // AqueductWheel shows it while powered
        go.AddComponent<MeshFilter>();
        go.AddComponent<MeshRenderer>().sharedMaterial = water;
        var stream = go.AddComponent<AqueductStream>();
        stream.Build(water);
        return stream;
    }

    private void Build(Material water)
    {
        int columns = Across + 1;
        rest = new Vector3[(Along + 1) * columns];
        var uv = new Vector2[rest.Length];
        for (int i = 0; i <= Along; i++)
        {
            float z = Mathf.Lerp(Start, End, (float)i / Along);
            float rise = Hump * Mathf.Exp(-Sq((z - WheelZ) / 0.35f));
            for (int j = 0; j <= Across; j++)
            {
                float u = (float)j / Across;
                rest[i * columns + j] = new Vector3((u - 0.5f) * Width, Level + rise, z);
                uv[i * columns + j] = new Vector2(u, (z - Start) / StreakRepeat);
            }
        }
        var triangles = new int[Along * Across * 6];
        int t = 0;
        for (int i = 0; i < Along; i++)
        for (int j = 0; j < Across; j++)
        {
            int a = i * columns + j, b = a + 1, c = a + columns, d = c + 1;   // b = +X, c = +Z
            triangles[t++] = a; triangles[t++] = c; triangles[t++] = b;     // facing up
            triangles[t++] = b; triangles[t++] = c; triangles[t++] = d;
        }
        moved = (Vector3[])rest.Clone();
        mesh = new Mesh { name = "Aqueduct Stream (runtime)" };
        mesh.MarkDynamic();
        mesh.vertices = moved;
        mesh.uv = uv;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        GetComponent<MeshFilter>().sharedMesh = mesh;

        var meshRenderer = GetComponent<MeshRenderer>();
        meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        flow = gameObject.AddComponent<RiverWaterFlow>();   // the river's moving streaks

        drops = new Transform[DropCount];
        dropVelocity = new Vector3[DropCount];
        for (int k = 0; k < DropCount; k++)
        {
            GameObject drop = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(drop.GetComponent<Collider>());
            drop.name = "Drop";
            drop.GetComponent<Renderer>().sharedMaterial = water;   // the asset, not the built-in default
            drop.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            drop.transform.SetParent(transform, false);
            drop.SetActive(false);
            drops[k] = drop.transform;
        }
    }

    private void OnDestroy()
    {
        if (mesh != null) Destroy(mesh);
    }

    private void Update()
    {
        if (paused || mesh == null) return;
        float dt = Time.deltaTime;
        clock += dt;

        // Ripples running downstream, rougher where the paddles stir the water.
        int columns = Across + 1;
        for (int i = 0; i <= Along; i++)
        for (int j = 0; j <= Across; j++)
        {
            Vector3 p = rest[i * columns + j];
            float near = Mathf.Exp(-Sq((p.z - WheelZ) / 0.5f));
            float wave = Mathf.Sin(p.z * 9f - clock * Speed * 4f + p.x * 6f) * 0.012f +
                         Mathf.Sin(p.z * 23f - clock * 11f + j * 1.7f) * 0.018f * near;
            bool edge = j == 0 || j == Across;
            moved[i * columns + j] = new Vector3(p.x, p.y + wave * (edge ? 0.4f : 1f), p.z);
        }
        mesh.vertices = moved;
        mesh.RecalculateNormals();

        // Drops kicked up and downstream by the paddles.
        spawn += dt * 16f;
        for (int k = 0; k < DropCount && spawn >= 1f; k++)
        {
            if (drops[k].gameObject.activeSelf) continue;
            spawn -= 1f;
            drops[k].localPosition = new Vector3(Random.Range(-0.2f, 0.2f), Level + 0.06f, WheelZ + Random.Range(0.05f, 0.35f));
            drops[k].localScale = Vector3.one * Random.Range(0.05f, 0.11f);
            dropVelocity[k] = new Vector3(Random.Range(-0.35f, 0.35f), Random.Range(0.9f, 1.7f), Random.Range(0.4f, 1.1f));
            drops[k].gameObject.SetActive(true);
        }
        spawn = Mathf.Min(spawn, 1f);
        for (int k = 0; k < DropCount; k++)
        {
            if (!drops[k].gameObject.activeSelf) continue;
            dropVelocity[k] += Vector3.down * (9.81f * dt);
            Vector3 p = drops[k].localPosition + dropVelocity[k] * dt;
            drops[k].localPosition = p;
            if (p.y < Level || p.z > End) drops[k].gameObject.SetActive(false);
        }
    }

    private static float Sq(float v) => v * v;
}
