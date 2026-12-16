using System.Collections.Generic;
using UnityEngine;

// A living flame built at run time without particle shaders (build-safe): layered tongues of a
// generated flame texture that face the camera and lick upward, sparks that rise and fade, soft
// smoke above and an optional flickering light. Set Lit to light it (it flares, then settles).
public sealed class TempleFire : MonoBehaviour
{
    public bool Lit = true;
    public float size = 1;
    private Light glow;
    private float baseIntensity, shown, flare;
    private readonly List<(Transform t, float seed, float height, float width)> tongues = new List<(Transform, float, float, float)>();
    private readonly List<(Transform t, float seed)> sparks = new List<(Transform, float)>(), smoke = new List<(Transform, float)>();
    private readonly List<Renderer> smokeRenderers = new List<Renderer>();
    private MaterialPropertyBlock block;
    private static Texture2D flameTex, puffTex;
    private static Material outer, inner, sparkMat, smokeMat;

    public static TempleFire Make(Transform parent, Vector3 local, float size, float light, bool lit)
    {
        var go = new GameObject("Fire"); go.transform.SetParent(parent,false); go.transform.localPosition = local;
        var fire = go.AddComponent<TempleFire>();
        fire.size = size; fire.Lit = lit; fire.shown = lit ? 1 : 0;
        fire.Build(light);
        return fire;
    }

    private void Build(float light)
    {
        Materials();
        // Outer orange tongues, then a hot yellow core.
        for (int i = 0; i < 4; i++) Tongue(outer,1f - i * .08f,.62f - i * .05f,i * 1.7f);
        for (int i = 0; i < 2; i++) Tongue(inner,.55f,.34f,10 + i * 2.3f);
        for (int i = 0; i < 9; i++)
        {
            var s = Quad("Spark",sparkMat); s.localScale = Vector3.one * .045f * size;
            sparks.Add((s,i * .113f + Random.value));
        }
        block = new MaterialPropertyBlock();
        for (int i = 0; i < 4; i++)
        {
            var s = Quad("Smoke",smokeMat);
            smoke.Add((s,i * .25f)); smokeRenderers.Add(s.GetComponent<Renderer>());
        }
        if (light > 0)
        {
            var l = new GameObject("Fire light").AddComponent<Light>();
            l.transform.SetParent(transform,false); l.transform.localPosition = Vector3.up * .45f * size;
            l.type = LightType.Point; l.color = new Color(1,.6f,.28f); l.range = 7 * size + 3; l.shadows = LightShadows.None;
            glow = l; baseIntensity = light;
        }
        Draw(0);
    }

    private void Tongue(Material mat, float height, float width, float seed)
    {
        var t = Quad("Flame",mat);
        tongues.Add((t,seed,height,width));
    }

    private Transform Quad(string name, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Quad); go.name = name;
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(transform,false);
        var r = go.GetComponent<Renderer>(); r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        return go.transform;
    }

    private void Update() => Draw(Time.deltaTime);

    private void Draw(float dt)
    {
        float was = shown;
        shown = Mathf.MoveTowards(shown,Lit ? 1 : 0,dt * 2.5f);
        if (Lit && was < .01f && shown > 0) flare = 1;           // catching fire: a short burst
        flare = Mathf.MoveTowards(flare,0,dt * 1.4f);
        bool on = shown > 0;
        float time = Time.time, k = size * shown * (1 + flare * .6f);
        var cam = Camera.main;
        Vector3 toCam = cam != null ? cam.transform.position - transform.position : Vector3.back;
        toCam.y = 0;
        Quaternion face = toCam.sqrMagnitude > .001f ? Quaternion.LookRotation(-toCam) : Quaternion.identity;
        foreach (var (t,seed,height,width) in tongues)
        {
            t.gameObject.SetActive(on);
            if (!on) continue;
            float n = Mathf.PerlinNoise(time * 4.3f,seed), m = Mathf.PerlinNoise(seed,time * 3.1f);
            float h = height * (.75f + .5f * n) * k, w = width * (.85f + .3f * m) * k;
            t.localScale = new Vector3(w,h,1);
            t.position = transform.position + (face * new Vector3((m - .5f) * .12f * k,0,0)) + Vector3.up * h * .45f;
            t.rotation = face * Quaternion.Euler(0,(seed * 47) % 50 - 25,(n - .5f) * 14);
        }
        for (int i = 0; i < sparks.Count; i++)
        {
            var (t,seed) = sparks[i];
            float u = Mathf.Repeat(time * .7f + seed,1);
            t.gameObject.SetActive(on && u < .85f);
            if (!t.gameObject.activeSelf) continue;
            float a = seed * 40 + u * 3;
            t.position = transform.position + new Vector3(Mathf.Sin(a) * .25f * u,.3f + u * 1.6f,Mathf.Cos(a * 1.3f) * .25f * u) * size;
            t.rotation = face;
            t.localScale = Vector3.one * .05f * size * (1 - u);
        }
        for (int i = 0; i < smoke.Count; i++)
        {
            var (t,seed) = smoke[i];
            float u = Mathf.Repeat(time * .22f + seed,1);
            t.gameObject.SetActive(on);
            if (!on) continue;
            t.position = transform.position + new Vector3(Mathf.Sin(seed * 9 + u * 2) * .2f,.9f + u * 2.2f,0) * size;
            t.rotation = face * Quaternion.Euler(0,0,seed * 300 + u * 60);
            t.localScale = Vector3.one * (.5f + u * 1.2f) * size;
            block.SetColor("_BaseColor",new Color(.13f,.11f,.1f,.32f * Mathf.Sin(u * Mathf.PI) * shown));
            smokeRenderers[i].SetPropertyBlock(block);
        }
        if (glow != null)
        {
            glow.enabled = on;
            glow.intensity = baseIntensity * shown * (.8f + .35f * Mathf.PerlinNoise(time * 6,transform.position.x)) * (1 + flare);
        }
    }

    // ---------- generated textures and materials ----------
    private static void Materials()
    {
        if (outer != null) return;
        flameTex = FlameTexture(); puffTex = PuffTexture();
        outer = Additive(flameTex,new Color(1,.55f,.18f),2.2f);
        inner = Additive(flameTex,new Color(1,.88f,.55f),3f);
        sparkMat = Additive(puffTex,new Color(1,.7f,.3f),4f);
        smokeMat = Blended(puffTex);
    }

    private static Material Base(Texture2D tex)
    {
        var mat = new Material(RuntimeMaterials.Template) { name = "Temple fire" };
        mat.SetFloat("_Surface",1); mat.SetFloat("_Cull",0); mat.SetFloat("_ZWrite",0);
        mat.SetOverrideTag("RenderType","Transparent");
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap",tex);
        mat.mainTexture = tex;
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness",0);
        if (mat.HasProperty("_SpecularHighlights")) mat.SetFloat("_SpecularHighlights",0);
        return mat;
    }
    private static Material Additive(Texture2D tex, Color tint, float glow)
    {
        var mat = Base(tex);
        mat.SetFloat("_Blend",2);
        mat.SetFloat("_SrcBlend",(float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend",(float)UnityEngine.Rendering.BlendMode.One);
        mat.color = tint; if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor",tint);
        mat.EnableKeyword("_EMISSION");
        if (mat.HasProperty("_EmissionMap")) mat.SetTexture("_EmissionMap",tex);
        if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor",tint * glow);
        return mat;
    }
    private static Material Blended(Texture2D tex)
    {
        var mat = Base(tex);
        mat.SetFloat("_Blend",0);
        mat.SetFloat("_SrcBlend",(float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend",(float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        var c = new Color(.13f,.11f,.1f,.3f);
        mat.color = c; if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor",c);
        return mat;
    }

    // A teardrop of fire: white-yellow at the root, orange, a red ragged tip; alpha fades out.
    private static Texture2D FlameTexture()
    {
        const int W = 64, H = 128;
        var tex = new Texture2D(W,H,TextureFormat.RGBA32,false) { wrapMode = TextureWrapMode.Clamp, name = "Flame" };
        var px = new Color[W * H];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float v = y / (H - 1f), u = (x / (W - 1f) - .5f) * 2;
                // Width: round bottom, tapering tip with a little ragged noise.
                float widthAt = Mathf.Sqrt(Mathf.Clamp01(v / .22f)) * Mathf.Pow(1 - v,.85f) * 1.15f;
                widthAt *= .85f + .3f * Mathf.PerlinNoise(v * 7,3.3f);
                float edge = widthAt <= 0 ? 0 : 1 - Mathf.Abs(u) / widthAt;
                float a = Mathf.Clamp01(edge * 2.2f) * Mathf.Clamp01((1 - v) * 1.6f);
                float hot = Mathf.Clamp01(edge * 1.4f) * Mathf.Clamp01(1 - v * 1.4f);
                Color c = Color.Lerp(new Color(.85f,.18f,.04f),new Color(1,.62f,.15f),Mathf.Clamp01(edge * 1.5f));
                c = Color.Lerp(c,new Color(1,.96f,.78f),hot * hot);
                c.a = a;
                px[y * W + x] = c;
            }
        tex.SetPixels(px); tex.Apply(false,true);
        return tex;
    }
    private static Texture2D PuffTexture()
    {
        const int S = 32;
        var tex = new Texture2D(S,S,TextureFormat.RGBA32,false) { wrapMode = TextureWrapMode.Clamp, name = "Puff" };
        var px = new Color[S * S];
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float d = Vector2.Distance(new Vector2(x,y),new Vector2(S - 1,S - 1) * .5f) / (S * .5f);
                float a = Mathf.Clamp01(1 - d); a *= a * (.8f + .4f * Mathf.PerlinNoise(x * .3f,y * .3f));
                px[y * S + x] = new Color(1,1,1,a);
            }
        tex.SetPixels(px); tex.Apply(false,true);
        return tex;
    }
}
