using UnityEngine;

// A floor tile of the moving vault that is there for part of each period and gone for the rest
// (shared trap clock, the same on every PC). It shakes just before it goes.
public class CityBlinkFloor : MonoBehaviour
{
    [SerializeField, Min(0.5f)] private float period = 2.6f;
    [SerializeField, Range(0f, 1f)] private float phase;
    [SerializeField, Range(0.2f, 0.9f)] private float solidShare = 0.6f;
    [SerializeField, Min(0f)] private float warnSeconds = 0.5f;

    private Collider[] colliders;
    private Renderer[] renderers;
    private Vector3 rest;
    private bool shown = true;

    public void Configure(float seconds, float startPhase, float solid)
    {
        period = seconds;
        phase = startPhase;
        solidShare = solid;
    }

    private void Awake()
    {
        colliders = GetComponentsInChildren<Collider>(true);
        renderers = GetComponentsInChildren<Renderer>(true);
        rest = transform.localPosition;
    }

    private void Update()
    {
        float u = TrapClock.Time / period + phase;
        u -= Mathf.Floor(u);
        bool solid = u < solidShare;
        if (solid != shown)
        {
            shown = solid;
            foreach (Collider c in colliders) c.enabled = solid;
            foreach (Renderer r in renderers) r.enabled = solid;
        }
        float warnFrom = solidShare - warnSeconds / period;
        Vector3 shake = Vector3.zero;
        if (solid && u > warnFrom)
        {
            float k = (u - warnFrom) / Mathf.Max(0.001f, solidShare - warnFrom);
            shake = new Vector3(Mathf.Sin(TrapClock.Time * 61f), -k * 0.12f, Mathf.Cos(TrapClock.Time * 53f)) * 0.04f * (0.5f + k);
            shake.y = -k * 0.1f;
        }
        transform.localPosition = rest + shake;
    }
}
