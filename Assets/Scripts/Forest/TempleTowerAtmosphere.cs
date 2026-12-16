using System.Collections.Generic;
using UnityEngine;

// Light inside the great temple of prototype B: dark until both braziers burn, then the wall
// sconces catch fire one after another (nearest the braziers first), the ambient light rises and
// the hanging lanterns over the roofs come on. Derived from the state only (fire), so every PC
// shows the same; the timing of the wave is local.
public sealed class TempleTowerAtmosphere : MonoBehaviour
{
    // Sconces on the walls (local position, the wall's outward normal) and lanterns over the roofs.
    public static readonly (Vector3 at, Vector3 normal)[] Sconces = {
        (new Vector3(-6.8f,3,3), Vector3.left), (new Vector3(6.8f,3,3), Vector3.right),
        (new Vector3(-6.8f,3,9.5f), Vector3.left), (new Vector3(6.8f,3,9.5f), Vector3.right),
        (new Vector3(-6,3.4f,12.2f), Vector3.back), (new Vector3(6,3.4f,12.2f), Vector3.back),
        (new Vector3(-11.8f,3.4f,17), Vector3.left), (new Vector3(11.8f,3.4f,17), Vector3.right),
        (new Vector3(-11.8f,3.4f,31), Vector3.left), (new Vector3(11.8f,3.4f,31), Vector3.right),
        // Clear of the direction glyphs in the middle of each chamber wall.
        (new Vector3(-27,3.4f,16.2f), Vector3.back), (new Vector3(-17,3.4f,31.8f), Vector3.forward),
        (new Vector3(-31.8f,3.4f,19.5f), Vector3.left),
        (new Vector3(18.75f,3.6f,31.8f), Vector3.forward), (new Vector3(28.5f,3.6f,31.8f), Vector3.forward),
        (new Vector3(31.8f,3.6f,28.5f), Vector3.right),
        (new Vector3(-11.8f,3,41), Vector3.left), (new Vector3(3.8f,3,49), Vector3.right),
    };
    public static readonly Vector3[] Lanterns = {
        new Vector3(-22,10.5f,24), new Vector3(22,10.5f,24), new Vector3(0,16,24), new Vector3(0,9,6) };

    private TempleTowerView view;
    private readonly List<(Light light, TempleFire flame, float delay, float seed)> lamps = new List<(Light, TempleFire, float, float)>();
    private readonly List<Light> suns = new List<Light>();
    private readonly List<float> sunIntensity = new List<float>();
    private float litAt = -1, shown;
    private static readonly Color dim = new Color(.06f,.07f,.08f), bright = new Color(.44f,.35f,.2f);

    public void Init(TempleTowerView owner, Material flameMat)
    {
        view = owner;
        Vector3 origin = (new Vector3(-4,1.3f,10) + new Vector3(4,1.3f,10)) * .5f;
        int n = 0;
        foreach (var s in Sconces) Lamp(s.at + s.normal * -.45f + Vector3.up * .35f,flameMat,Vector3.Distance(s.at,origin) / 9f,7.5f,2.4f,n++);
        foreach (var at in Lanterns) Lamp(at,flameMat,.9f + Vector3.Distance(at,origin) / 14f,16f,3.2f,n++);
        foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
            if (l.type == LightType.Directional) { suns.Add(l); sunIntensity.Add(l.intensity); }
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogStartDistance = 28; RenderSettings.fogEndDistance = 130;
        Apply(0);
    }

    private void Lamp(Vector3 local, Material flameMat, float delay, float range, float intensity, int seed)
    {
        var holder = new GameObject("Temple lamp").transform; holder.SetParent(transform,false); holder.localPosition = local;
        var flame = TempleFire.Make(holder,Vector3.down * .25f,range > 10 ? .7f : .55f,0,false);
        var light = holder.gameObject.AddComponent<Light>();
        light.type = LightType.Point; light.range = range; light.intensity = intensity; light.color = new Color(1,.7f,.36f);
        light.shadows = LightShadows.None;
        lamps.Add((light,flame,delay,seed * 1.37f));
    }

    private void Update()
    {
        var s = view != null ? view.State : null;
        if (s == null) return;
        bool lit = s.fire == 3;
        if (lit && litAt < 0) litAt = Time.time;
        if (!lit) litAt = -1;
        float since = litAt < 0 ? -1 : Time.time - litAt;
        foreach (var l in lamps)
        {
            float on = since < 0 ? 0 : Mathf.Clamp01((since - l.delay) / .35f);
            bool show = on > 0;
            l.flame.Lit = show;
            l.light.enabled = show;
            if (!show) continue;
            float flicker = .82f + .25f * Mathf.PerlinNoise(Time.time * 5.1f,l.seed);
            l.light.intensity = (l.light.range > 10 ? 3.2f : 2.4f) * on * flicker;
        }
        float target = since < 0 ? 0 : Mathf.Clamp01((since - .6f) / 3f);
        shown = Mathf.MoveTowards(shown,target,Time.deltaTime * .6f);
        Apply(shown);
    }

    private void Apply(float b)
    {
        RenderSettings.ambientLight = Color.Lerp(dim,bright,b);
        RenderSettings.fogColor = Color.Lerp(new Color(.02f,.025f,.03f),new Color(.2f,.15f,.07f),b);
        for (int i = 0; i < suns.Count; i++) if (suns[i] != null) suns[i].intensity = sunIntensity[i] * Mathf.Lerp(.05f,.18f,b);
    }
}
