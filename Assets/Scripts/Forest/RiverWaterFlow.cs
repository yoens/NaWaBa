using UnityEngine;

// Moving streaks on the river surface (region 3 · game 1). The water mesh's UVs run along the
// river (v = metres / tileLength, made by the builder); this scrolls a streak texture made here
// downstream, per material slot (calm / fast / foam), through a MaterialPropertyBlock so the
// material assets are not changed. Stops while the stage is paused (handoff).
[RequireComponent(typeof(MeshRenderer))]
public class RiverWaterFlow : MonoBehaviour
{
    [Tooltip("Metres of river one texture repeat covers along the flow (must match the builder).")]
    [SerializeField, Min(1f)] private float tileLength = 16f;
    [SerializeField] private int seed = 3;
    [Tooltip("Surface style per material slot (0 calm, 1 rapids, 2 foam). Empty = the slot index.")]
    [SerializeField] private int[] styles = new int[0];

    public void SetStyles(params int[] perSlot) => styles = perSlot;

    private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
    private static readonly int BaseMapST = Shader.PropertyToID("_BaseMap_ST");
    private static readonly int MainTex = Shader.PropertyToID("_MainTex");
    private static readonly int MainTexST = Shader.PropertyToID("_MainTex_ST");

    private MeshRenderer meshRenderer;
    private MaterialPropertyBlock block;
    private Texture2D[] surfaces;
    private float[] offsets;

    public bool Paused { get; set; }
    public float TileLength => tileLength;

    private void Awake()
    {
        meshRenderer = GetComponent<MeshRenderer>();
        block = new MaterialPropertyBlock();
        offsets = new float[Mathf.Max(1, meshRenderer.sharedMaterials.Length)];
        surfaces = new Texture2D[offsets.Length];
        for (int i = 0; i < surfaces.Length; i++)
            surfaces[i] = MakeSurface(seed, styles != null && i < styles.Length ? Mathf.Clamp(styles[i], 0, 2) : i);
        Apply();
    }

    private void OnDestroy()
    {
        if (surfaces != null)
            foreach (Texture2D surface in surfaces) Destroy(surface);
    }

    private void Update()
    {
        if (!Paused)
            for (int i = 0; i < offsets.Length; i++)
            {
                // The texture moves downstream = its v offset goes down.
                offsets[i] = Mathf.Repeat(offsets[i] - RiverCourse.CurrentSpeed * Time.deltaTime / tileLength, 1f);
            // All slots move together, so the streaks line up across a slot change (no seam).
            }
        Apply();
    }

    private void Apply()
    {
        for (int i = 0; i < offsets.Length; i++)
        {
            meshRenderer.GetPropertyBlock(block, i);
            var st = new Vector4(1f, 1f, 0f, offsets[i]);
            block.SetTexture(BaseMap, surfaces[i]);
            block.SetVector(BaseMapST, st);
            block.SetTexture(MainTex, surfaces[i]);
            block.SetVector(MainTexST, st);
            meshRenderer.SetPropertyBlock(block, i);
        }
    }

    // Periodic waves meet at the UV seams. Narrow ribbons break into short whitecaps in
    // the rapids and join into a broader lace of aerated water over the falls.
    internal static Texture2D MakeSurface(int seed, int slot)
    {
        const int width = 128, height = 256;
        const float turn = 2f * Mathf.PI;
        float phase = (seed % 101) * 0.37f;
        float turbulence = slot == 0 ? 0.25f : slot == 1 ? 0.7f : 1f;
        Color trough = new Color(0.46f, 0.70f, 0.76f);
        Color crest = new Color(0.9f, 0.98f, 1f);
        var pixels = new Color32[width * height];
        for (int y = 0; y < height; y++)
        {
            float v = turn * y / height;
            for (int x = 0; x < width; x++)
            {
                float u = turn * x / width;
                float eddy = Mathf.Sin(2f * v + Mathf.Sin(u + v) + phase);
                float ribbon = 0.5f + 0.5f * Mathf.Cos(4f * u + 1.8f * eddy + Mathf.Sin(u - v));
                float swell = 0.5f + 0.5f * Mathf.Sin(u + 3f * v + 1.4f * ribbon);
                Color water = Color.Lerp(trough, crest, 0.18f + 0.42f * swell + 0.25f * ribbon);
                // Longer, narrower crests reveal downstream movement from the moving boat.
                float ripple = slot == 1
                    ? Mathf.Cos(8f * u + 2f * v + 1.6f * eddy + 2f * ribbon)
                    : Mathf.Cos(9f * v + 2f * Mathf.Sin(3f * u + eddy) + 3f * ribbon);
                float breaker = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.96f - 0.27f * turbulence, 1f, ripple));
                float foam = breaker * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.85f - 0.65f * turbulence, 1f, ribbon));
                pixels[y * width + x] = Color.Lerp(water, Color.white, foam);
            }
        }
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, true)
        {
            name = "River Surface " + slot,
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Trilinear,
            anisoLevel = 4,
            hideFlags = HideFlags.DontSave,
        };
        texture.SetPixels32(pixels);
        texture.Apply(true, true);
        return texture;
    }
}
