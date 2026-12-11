using UnityEngine;

// Host advances travel time. Clients display the same fraction, including during handoffs.
public sealed class StationHatch : MonoBehaviour
{
    [SerializeField] private Transform shutter;
    [SerializeField] private Vector3 closedPosition;
    [SerializeField] private float travel;
    [SerializeField] private Renderer indicator;
    [SerializeField] private Material sealedLight, openLight;
    [SerializeField, Range(0f, 1f)] private float fraction;
    private int motionDirection;
    public float Fraction => fraction;

    public void Configure(Transform leaf, float distance, Renderer lamp, Material red, Material green, bool open)
    {
        shutter = leaf;
        closedPosition = leaf.localPosition;
        travel = distance;
        indicator = lamp;
        sealedLight = red;
        openLight = green;
        SetFraction(open ? 1f : 0f);
    }

    public void Advance(bool open, float dt)
    {
        float next = Mathf.MoveTowards(fraction, open ? 1f : 0f, dt / 0.85f);
        if (next != fraction) SetFraction(next, true);
    }

    public void SetFraction(float value, bool audible = false)
    {
        int direction = value.CompareTo(fraction);
        if (audible && direction != 0 && direction != motionDirection)
            NaWaBaAudio.PlaySpaceDoor(direction > 0, transform.position);
        if (direction != 0 || !audible) motionDirection = direction;
        fraction = Mathf.Clamp01(value);
        shutter.localPosition = closedPosition + Vector3.up * (travel * Mathf.SmoothStep(0f, 1f, fraction));
        indicator.sharedMaterial = fraction >= 1f ? openLight : sealedLight;
    }
}
