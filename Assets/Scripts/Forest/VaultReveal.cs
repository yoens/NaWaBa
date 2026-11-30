using UnityEngine;

// Something in the vault that moves when a seal is solved (or a shadow emblem is found):
//   Grow  - from startScale x its scale to its scale (water running along a groove, the flower
//           blooming, a hidden emblem appearing); hidden (scale 0 in the shrunk axes) until then,
//   Slide - moves by "offset" (a guardian statue sliding aside, roots pulling back into the floor).
// After "delay" it takes "duration". ResetState puts it back as it was built.
public class VaultReveal : MonoBehaviour
{
    public enum Kind { Grow, Slide }

    [SerializeField] private Kind kind = Kind.Grow;
    [SerializeField, Min(0f)] private float delay;
    [SerializeField, Min(0.05f)] private float duration = 0.8f;
    [Tooltip("Grow: scale multiplier at the start (0,0,0 = from nothing; 0,1,1 = grows along X).")]
    [SerializeField] private Vector3 startScale = Vector3.zero;
    [Tooltip("Slide: local movement.")]
    [SerializeField] private Vector3 offset;

    private Vector3 homeScale, homePosition;
    private bool known, playing;
    private float t;

    public bool Frozen { get; set; }

    public void Configure(Kind type, float wait, float seconds, Vector3 fromScale, Vector3 move)
    {
        kind = type; delay = wait; duration = seconds; startScale = fromScale; offset = move;
    }

    private void Awake()
    {
        Remember();
        ResetState();
    }

    private void Remember()
    {
        if (known) return;
        homeScale = transform.localScale;
        homePosition = transform.localPosition;
        known = true;
    }

    public void Play()
    {
        Remember();
        playing = true;
        t = -delay;
    }

    public void ResetState()
    {
        Remember();
        playing = false;
        t = 0f;
        Apply(0f);
    }

    private void Update()
    {
        if (!playing || Frozen) return;
        t += Time.deltaTime;
        float k = Mathf.Clamp01(t / duration);
        Apply(k * k * (3f - 2f * k));
        if (t >= duration) playing = false;
    }

    private void Apply(float k)
    {
        if (kind == Kind.Grow)
        {
            Vector3 from = Vector3.Scale(homeScale, startScale);
            transform.localScale = Vector3.Lerp(from, homeScale, k);
        }
        else transform.localPosition = homePosition + offset * k;
    }
}
