using UnityEngine;

// 도시 1 반복되는 거리: the mist that thickens down every street, so the jump from the end of
// one street back to the start of another (the loop) cannot be seen. Runs on every PC with the
// character it shows (ShownCharacter), so the runner's PC hides its own loop the same way.
public class CityFog : MonoBehaviour
{
    [SerializeField, Min(0f)] private float baseDensity = 0.006f;
    [SerializeField, Min(0f)] private float streetDensity = 0.4f;
    [Tooltip("Distance (m, square measure from the crossroads' centre) where the mist starts / is thickest.")]
    [SerializeField] private float from = 13f, to = 27f;
    [SerializeField] private Color color = new Color(0.16f, 0.18f, 0.24f);

    private void OnEnable()
    {
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Exponential;
        RenderSettings.fogColor = color;
        RenderSettings.fogDensity = baseDensity;
    }

    private void LateUpdate()
    {
        Transform who = ShownCharacter.Current;
        if (who == null) return;
        Vector3 p = transform.InverseTransformPoint(who.position);
        float d = Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.z));
        float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, d));
        RenderSettings.fogDensity = Mathf.Lerp(baseDensity, streetDensity, k);
    }
}
