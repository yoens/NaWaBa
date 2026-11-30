using UnityEngine;

// Moving streaks on the river surface (region 3 · game 1). The water mesh's UVs run along the
// river (v = metres / tileLength, made by the builder); this scrolls a streak texture made here
// downstream, per material slot (calm / fast / foam), through a MaterialPropertyBlock so the
// material assets are not changed. Stops while the stage is paused (handoff).
[RequireComponent(typeof(MeshRenderer))]
public class RiverWaterFlow : MonoBehaviour
{
    [Tooltip("Flow speed (m/s) per material slot of the water: calm, fast, foam.")]
    [SerializeField] private float[] slotSpeeds = { 11f, 15f, 19f };
    [Tooltip("Metres of river one texture repeat covers along the flow (must match the builder).")]
    [SerializeField, Min(1f)] private float tileLength = 16f;
    [SerializeField] private int seed = 3;

    private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
    private static readonly int BaseMapST = Shader.PropertyToID("_BaseMap_ST");
    private static readonly int MainTex = Shader.PropertyToID("_MainTex");
    private static readonly int MainTexST = Shader.PropertyToID("_MainTex_ST");

    private MeshRenderer meshRenderer;
    private MaterialPropertyBlock block;
    private Texture2D streaks;
    private float[] offsets;

    public bool Paused { get; set; }
    public float TileLength => tileLength;

    private void Awake()
    {
        meshRenderer = GetComponent<MeshRenderer>();
        block = new MaterialPropertyBlock();
        streaks = MakeStreaks(seed);
        offsets = new float[Mathf.Max(1, meshRenderer.sharedMaterials.Length)];
        Apply();
    }

    private void OnDestroy()
    {
        if (streaks != null) Destroy(streaks);
    }

    private void Update()
    {
        if (!Paused)
            for (int i = 0; i < offsets.Length; i++)
            {
                float speed = slotSpeeds != null && slotSpeeds.Length > 0 ? slotSpeeds[Mathf.Min(i, slotSpeeds.Length - 1)] : 10f;
                // The texture moves downstream = its v offset goes down.
                offsets[i] = Mathf.Repeat(offsets[i] - speed * Time.deltaTime / tileLength, 1f);
            }
        Apply();
    }

    private void Apply()
    {
        for (int i = 0; i < offsets.Length; i++)
        {
            meshRenderer.GetPropertyBlock(block, i);
            var st = new Vector4(1f, 1f, 0f, offsets[i]);
            block.SetTexture(BaseMap, streaks);
            block.SetVector(BaseMapST, st);
            block.SetTexture(MainTex, streaks);
            block.SetVector(MainTexST, st);
            meshRenderer.SetPropertyBlock(block, i);
        }
    }

    // Light, stretched streaks on a slightly darker ground (tiles in both directions).
    private static Texture2D MakeStreaks(int seed)
    {
        const int w = 64, h = 128;
        var random = new System.Random(seed);
        var value = new float[w * h];
        for (int i = 0; i < value.Length; i++) value[i] = 0.84f;
        for (int n = 0; n < 70; n++)
        {
            int x0 = random.Next(w), y0 = random.Next(h);
            int length = 10 + random.Next(36);
            float width = 0.6f + (float)random.NextDouble() * 1.4f;
            float bright = random.NextDouble() < 0.8 ? 0.16f : -0.08f;
            for (int dy = 0; dy < length; dy++)
            {
                float along = dy / (float)length;
                float fade = Mathf.Sin(along * Mathf.PI);   // soft ends
                for (int dx = -2; dx <= 2; dx++)
                {
                    float across = Mathf.Clamp01(1f - Mathf.Abs(dx) / width);
                    int x = (x0 + dx + w) % w, y = (y0 + dy) % h;
                    value[y * w + x] += bright * fade * across;
                }
            }
        }
        var pixels = new Color32[w * h];
        for (int i = 0; i < pixels.Length; i++)
        {
            byte v = (byte)(Mathf.Clamp01(value[i]) * 255f);
            pixels[i] = new Color32(v, v, v, 255);
        }
        var texture = new Texture2D(w, h, TextureFormat.RGBA32, true)
        {
            name = "River Streaks (runtime)",
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Bilinear,
            anisoLevel = 4,
            hideFlags = HideFlags.DontSave,
        };
        texture.SetPixels32(pixels);
        texture.Apply(true, false);
        return texture;
    }
}
