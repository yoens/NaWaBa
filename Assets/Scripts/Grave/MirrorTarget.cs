using UnityEngine;

// The crystal a MirrorRoom's light must reach. Stands on the walkway next to the grid.
// Until it is hit it pulses (light and markers: floor ring, light pillar, aim diamond) so the
// goal is easy to spot; lit = its renderers use the glowing material, the markers go away.
public class MirrorTarget : MonoBehaviour
{
    [SerializeField] private Material litMaterial;
    [SerializeField] private Light glow;
    [SerializeField] private Transform[] markers = new Transform[0];
    [SerializeField] private float spinWhenLit = 40f;
    [SerializeField] private float pulseSpeed = 3f;
    [SerializeField] private float idleIntensity = 1.4f, litIntensity = 3.5f;

    private Renderer[] renderers;
    private Material[][] original;
    private Vector3[] markerScale;
    private bool lit;
    private Transform lens, iris, wave;
    private float struckAt;
    private float chimedAt = -10f;   // a beam swept on and off while pushing mirrors rings once

    public bool Lit => lit;

    public void Configure(Material glowing, Light light, Transform[] marks)
    {
        litMaterial = glowing;
        glow = light;
        markers = marks;
    }

    private void Awake()
    {
        renderers = GetComponentsInChildren<Renderer>(true);
        original = new Material[renderers.Length][];
        for (int i = 0; i < renderers.Length; i++) original[i] = renderers[i].sharedMaterials;
        markerScale = new Vector3[markers.Length];
        for (int i = 0; i < markers.Length; i++) if (markers[i] != null) markerScale[i] = markers[i].localScale;
        if (glow != null) glow.enabled = true;
        if (markers.Length < 3 || markers[2] == null) return;
        var aim = markers[2];
        var face = aim.GetComponent<Renderer>();
        if (face == null) return;
        Material tracer = face.sharedMaterial;
        face.enabled = false;
        if (markers[1] != null) markers[1].gameObject.SetActive(false);
        lens = new GameObject("Crystal receiver").transform;
        lens.SetParent(transform, false);
        lens.localPosition = aim.localPosition;
        Vector3 normal = Vector3.ProjectOnPlane(aim.localPosition, Vector3.up);
        lens.localRotation = Quaternion.LookRotation(normal.sqrMagnitude > 0.01f ? normal : Vector3.forward);
        Material bronze = RuntimeMaterials.Lit(new Color(0.58f, 0.39f, 0.18f));
        MirrorEngraving.Arc(lens, "Bronze bezel", bronze, 0.105f, 0.58f, 0f, 360f);
        MirrorEngraving.Arc(lens, "Light channel", tracer, 0.038f, 0.49f, 0f, 360f);
        iris = new GameObject("Iris").transform;
        iris.SetParent(lens, false);
        for (int i = 0; i < 4; i++)
        {
            Transform facet = MirrorEngraving.Stroke(iris, "Facet", tracer, 0.045f, new[] {
                new Vector3(-0.14f, 0.38f, 0), new Vector3(0, 0.23f, 0), new Vector3(0.14f, 0.38f, 0) });
            facet.localRotation = Quaternion.Euler(0, 0, i * 90f);
        }
        wave = MirrorEngraving.Arc(lens, "Arrival pulse", tracer, 0.065f, 0.5f, 0f, 360f);
        wave.gameObject.SetActive(false);
    }

    public void SetLit(bool on)
    {
        if (lit == on || renderers == null) return;
        lit = on;
        if (on)
        {
            struckAt = Time.time;
            if (Time.time - chimedAt >= 2.5f)
            {
                chimedAt = Time.time;
                NaWaBaAudio.Cue("Lens_Resonance", transform.position);
            }
        }
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] == null || IsMarker(renderers[i].transform)) continue;
            if (!on || litMaterial == null) { renderers[i].sharedMaterials = original[i]; continue; }
            var glowing = new Material[original[i].Length];
            for (int m = 0; m < glowing.Length; m++) glowing[m] = litMaterial;
            renderers[i].sharedMaterials = glowing;
        }
        foreach (Transform marker in markers) if (marker != null) marker.gameObject.SetActive(!on && (markers.Length < 2 || marker != markers[1] || lens == null));
    }

    private bool IsMarker(Transform t)
    {
        foreach (Transform marker in markers)
            if (marker != null && t.IsChildOf(marker)) return true;
        return false;
    }

    private void Update()
    {
        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * pulseSpeed);
        if (glow != null) glow.intensity = lit ? litIntensity : idleIntensity * (0.6f + 0.8f * pulse);
        if (iris != null)
        {
            iris.Rotate(0, 0, (lit ? spinWhenLit : 9f) * Time.deltaTime);
            float impact = Mathf.Clamp01((Time.time - struckAt) / 0.8f);
            iris.localScale = Vector3.one * (lit ? Mathf.Lerp(0.5f, 0.85f, impact) : 0.85f + 0.15f * pulse);
            wave.gameObject.SetActive(lit && impact < 1f);
            if (wave.gameObject.activeSelf) wave.localScale = Vector3.one * (1f + impact * 1.8f);
        }
        if (lit) return;
        for (int i = 0; i < markers.Length; i++)
        {
            if (markers[i] == null) continue;
            Vector3 s = markerScale[i];
            // The floor ring breathes; the pillar and the diamond swell a little.
            markers[i].localScale = i == 0
                ? new Vector3(s.x * (0.85f + 0.3f * pulse), s.y, s.z * (0.85f + 0.3f * pulse))
                : s * (0.85f + 0.3f * pulse);
        }
    }
}
