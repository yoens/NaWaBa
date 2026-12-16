using UnityEngine;

// A column of falling water (숲 3 · 유적 수로, 3D channels 2026-12-12): from a channel's lip down to
// a lower channel, out of a drop hole, off a chute onto a water wheel, or spilled onto the floor.
// A box of water whose streaks run down, a slight wobble, and a foam splash where it lands.
// Made at runtime (by AqueductPipe and AqueductWheel), so it needs no scene data.
public class AqueductFall : MonoBehaviour
{
    private static Texture2D streaks;
    private static int users;
    private static Material foam;
    private static readonly int Map = Shader.PropertyToID("_BaseMap");
    private static readonly int MapST = Shader.PropertyToID("_BaseMap_ST");

    private Transform column, splash;
    private MeshRenderer columnRenderer;
    private MaterialPropertyBlock block;
    private float width, length, offset, seed;

    public bool Paused { get; set; }

    // top = where the water leaves (parent space), length = how far it falls.
    public static AqueductFall Create(Transform parent, string name, Material water, float fallWidth)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var fall = go.AddComponent<AqueductFall>();
        fall.Build(water, fallWidth);
        go.SetActive(false);
        return fall;
    }

    private void Build(Material water, float fallWidth)
    {
        width = fallWidth;
        seed = Random.value * 10f;
        GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(box.GetComponent<Collider>());
        box.name = "Falling water";
        box.transform.SetParent(transform, false);
        column = box.transform;
        columnRenderer = box.GetComponent<MeshRenderer>();
        columnRenderer.sharedMaterial = water;
        columnRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        if (streaks == null) streaks = RiverWaterFlow.MakeSurface(7, 0);
        users++;
        block = new MaterialPropertyBlock();
        block.SetTexture(Map, streaks);
        block.SetColor("_BaseColor", new Color(0.42f, 0.78f, 0.84f));
        block.SetVector(MapST, new Vector4(1f, 1f, 0f, 0f));
        columnRenderer.SetPropertyBlock(block);

        if (foam == null) foam = RuntimeMaterials.Lit(new Color(0.8f, 0.95f, 0.96f));
        GameObject drop = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(drop.GetComponent<Collider>());
        drop.name = "Splash";
        drop.transform.SetParent(transform, false);
        drop.GetComponent<Renderer>().sharedMaterial = foam;
        drop.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        splash = drop.transform;
    }

    // Places the fall: it leaves at "top" (parent space) and lands "fallLength" lower.
    public void Place(Vector3 top, float fallLength, bool withSplash = true)
    {
        transform.localPosition = top;
        transform.localRotation = Quaternion.identity;
        length = Mathf.Max(0.05f, fallLength);
        column.localPosition = new Vector3(0f, -length * 0.5f, 0f);
        splash.gameObject.SetActive(withSplash);
        splash.localPosition = new Vector3(0f, -length + 0.03f, 0f);
        Animate();
    }

    public void Show(bool visible)
    {
        if (gameObject.activeSelf != visible) gameObject.SetActive(visible);
    }

    private void Update()
    {
        if (Paused) return;
        offset = Mathf.Repeat(offset + Time.deltaTime * 1.6f, 1f);
        Animate();
    }

    private void Animate()
    {
        float t = Time.time + seed;
        float wobble = 1f + Mathf.Sin(t * 13f) * 0.07f;
        column.localScale = new Vector3(width * wobble, length, width * 0.7f * (2f - wobble));
        block.SetVector(MapST, new Vector4(1f, Mathf.Max(1f, length * 0.6f), 0f, offset));
        columnRenderer.SetPropertyBlock(block);
        float pulse = width * (1.25f + Mathf.PingPong(t * 2.4f, 0.5f));
        splash.localScale = new Vector3(pulse, width * 0.3f, pulse);
    }

    private void OnDestroy()
    {
        if (streaks != null && --users == 0) { Destroy(streaks); streaks = null; }
    }
}
