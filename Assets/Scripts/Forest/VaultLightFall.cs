using UnityEngine;

// The final mural's falling light: an orb (with a light) that drops from the top picture to the
// bottom one again and again, so the reading order (top to bottom) is shown without words.
public class VaultLightFall : MonoBehaviour
{
    [SerializeField] private Transform orb;
    [SerializeField] private float top = 3.2f, bottom = 0.5f;
    [SerializeField, Min(0.5f)] private float period = 3f;
    [SerializeField, Range(0f, 0.8f)] private float pause = 0.35f;   // part of the period spent waiting at the top

    public float ShownFraction => orb == null ? 0f : Mathf.InverseLerp(top, bottom, orb.localPosition.y);

    public void ShowFraction(float fraction)
    {
        enabled = false;
        if (orb == null) return;
        Vector3 position = orb.localPosition;
        position.y = Mathf.Lerp(top, bottom, fraction);
        orb.localPosition = position;
    }

    public void Configure(Transform orbPart, float from, float to)
    {
        orb = orbPart;
        top = from;
        bottom = to;
    }

    private void Update()
    {
        if (orb == null) return;
        float u = Mathf.Repeat(Time.time / period, 1f);
        float k = u < pause ? 0f : (u - pause) / (1f - pause);
        Vector3 p = orb.localPosition;
        p.y = Mathf.Lerp(top, bottom, k);
        orb.localPosition = p;
    }
}
