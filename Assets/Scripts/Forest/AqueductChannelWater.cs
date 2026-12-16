using UnityEngine;

// One continuous skin over the hub and its open arms. UV distance follows the inlet
// into the centre, then increases down every outlet, including both sides of a fork.
public class AqueductChannelWater : MonoBehaviour
{
    private static Texture2D streaks;
    private static int users;
    private static readonly int Map = Shader.PropertyToID("_BaseMap");
    private static readonly int MapST = Shader.PropertyToID("_BaseMap_ST");
    private readonly float[] reach = new float[4];
    private readonly Vector3[] vertices = new Vector3[20];
    private readonly Vector2[] uv = new Vector2[20];
    private Mesh mesh;
    private MeshRenderer waterRenderer;
    private MaterialPropertyBlock block;
    private float halfWidth, fill, offset;
    private int inlet;
    public bool Paused { get; set; }

    public static AqueductChannelWater Create(Transform parent, GameObject[] parts)
    {
        var go = new GameObject("Channel current");
        go.transform.SetParent(parent, false);
        var surface = go.AddComponent<AqueductChannelWater>();
        surface.Build(parts);
        return surface;
    }

    private void Build(GameObject[] parts)
    {
        Transform hub = parts[0].transform;
        transform.localPosition = hub.localPosition + Vector3.up * (hub.localScale.y * 0.5f);
        halfWidth = hub.localScale.x * 0.5f;
        waterRenderer = gameObject.AddComponent<MeshRenderer>();
        waterRenderer.sharedMaterial = hub.GetComponent<Renderer>().sharedMaterial;
        waterRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        for (int i = 1; i < parts.Length; i++)
        {
            Transform arm = parts[i].transform;
            Vector3 p = arm.localPosition - hub.localPosition;
            bool alongX = Mathf.Abs(p.x) > Mathf.Abs(p.z);
            int side = alongX ? (p.x > 0 ? 1 : 3) : (p.z > 0 ? 0 : 2);
            reach[side] = alongX ? Mathf.Abs(p.x) + arm.localScale.x / 2f : Mathf.Abs(p.z) + arm.localScale.z / 2f;
        }
        foreach (GameObject part in parts) part.SetActive(false);
        if (streaks == null) streaks = RiverWaterFlow.MakeSurface(5, 0);
        users++;
        block = new MaterialPropertyBlock();
        block.SetTexture(Map, streaks);
        block.SetColor("_BaseColor", new Color(0.32f, 0.72f, 0.76f));
        block.SetVector(MapST, new Vector4(1f, 1f, 0f, 0f));
        waterRenderer.SetPropertyBlock(block);
        gameObject.SetActive(false);
        mesh = new Mesh { name = "Channel surface" };
        mesh.MarkDynamic();
        mesh.vertices = vertices;
        var indices = new int[30];
        var normals = new Vector3[20];
        for (int i = 0; i < 5; i++)
        {
            int v = i * 4, t = i * 6;
            indices[t] = v; indices[t + 1] = v + 2; indices[t + 2] = v + 1;
            indices[t + 3] = v + 1; indices[t + 4] = v + 2; indices[t + 5] = v + 3;
            for (int j = 0; j < 4; j++) normals[v + j] = Vector3.up;
        }
        mesh.triangles = indices;
        mesh.normals = normals;
        gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
    }

    internal void Show(bool visible, int entry, bool paused)
    {
        Paused = paused;
        if (!visible || !gameObject.activeSelf) fill = visible && paused ? 1f : 0f;
        inlet = entry;
        gameObject.SetActive(visible);
        if (visible) Draw();
    }

    private void Update()
    {
        if (Paused) return;
        offset = Mathf.Repeat(offset - Time.deltaTime * 0.95f, 1f);
        block.SetVector(MapST, new Vector4(1f, 1f, 0f, offset));
        waterRenderer.SetPropertyBlock(block);
        if (fill >= 1f) return;
        fill = Mathf.Min(1f, fill + Time.deltaTime / 0.09f);
        Draw();
    }

    private void Draw()
    {
        Vector3 entryDirection = Quaternion.Euler(0, inlet * 90f, 0) * Vector3.forward;
        float hubFill = Mathf.InverseLerp(0.38f, 0.62f, fill);
        Quad(0, -entryDirection, -halfWidth, Mathf.Lerp(-halfWidth, halfWidth, hubFill), halfWidth, 1f);
        for (int side = 0; side < 4; side++)
        {
            bool incoming = side == inlet;
            float end = reach[side];
            float start = end == 0f ? 0f : halfWidth;
            float near = incoming ? Mathf.Lerp(end, start, Mathf.Clamp01(fill / 0.38f)) : start;
            float far = incoming ? end : Mathf.Lerp(start, end, Mathf.InverseLerp(0.62f, 1f, fill));
            Quad(side + 1, Quaternion.Euler(0, side * 90f, 0) * Vector3.forward,
                near, far, Mathf.Min(halfWidth, 0.25f), incoming ? -1f : 1f);
        }
        mesh.vertices = vertices;
        mesh.uv = uv;
        mesh.RecalculateBounds();
    }

    private void Quad(int quad, Vector3 forward, float start, float end, float width, float flow)
    {
        Vector3 right = Vector3.Cross(Vector3.up, forward) * width;
        int i = quad * 4;
        vertices[i] = forward * start - right;
        vertices[i + 1] = forward * start + right;
        vertices[i + 2] = forward * end - right;
        vertices[i + 3] = forward * end + right;
        uv[i] = new Vector2(0, start * flow);
        uv[i + 1] = new Vector2(1, start * flow);
        uv[i + 2] = new Vector2(0, end * flow);
        uv[i + 3] = new Vector2(1, end * flow);
    }

    private void OnDestroy()
    {
        if (mesh == null) return;
        Destroy(mesh);
        if (--users == 0) Destroy(streaks);
    }
}
