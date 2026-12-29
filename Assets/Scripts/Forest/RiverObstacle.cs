using UnityEngine;

// A rock or a log in the river (region 3 · game 1). The boat checks itself against every
// obstacle (no physics): a circle (rock) or a capsule along the local X axis (log).
// The boat touching the shape (BlockRadius = the larger of radius / blockRadius, about what is
// seen) is pushed out and damaged. "harmless" = scenery (canyon walls, the island tip): it only
// blocks, never damages.
// "sway" moves it back and forth along its own local X (a drifting log); it stops while the
// stage is paused. Position, rotation and size are read live, so obstacles can be moved freely.
public class RiverObstacle : MonoBehaviour
{
    [Tooltip("Radius of the shape (metres, world); blockRadius overrides it when larger.")]
    [SerializeField, Min(0.1f)] private float radius = 1f;
    [Tooltip("Radius the boat touches = is pushed out of and hit by (0 = radius).")]
    [SerializeField, Min(0f)] private float blockRadius;
    [Tooltip("Scenery: blocks the boat but never damages it.")]
    [SerializeField] private bool harmless;
    [Tooltip("Log: half length along the local X axis (0 = round rock).")]
    [SerializeField, Min(0f)] private float halfLength;
    [Tooltip("Back-and-forth movement along local X (metres each way, 0 = still).")]
    [SerializeField, Min(0f)] private float sway;
    [SerializeField, Min(0.5f)] private float swayPeriod = 4f;
    [SerializeField, Range(0f, 1f)] private float swayPhase;

    private Vector3 home;
    private bool homeKnown;
    private float clock;
    private float flash;

    public bool Paused { get; set; }

    // The sway clock (all obstacles start and pause together); game players' PCs set it to the
    // host's so a drifting log is in the same place there.
    public float Clock
    {
        get => clock;
        set
        {
            clock = value;
            Apply();
        }
    }
    public float Radius => radius;
    public float BlockRadius => Mathf.Max(radius, blockRadius);
    public bool IsLog => halfLength > 0f;
    // predicted: on the runner's own PC, before the host confirms the hit.
    internal void PlayImpact(bool predicted = false)
    {
        float volume = IsLog && halfLength <= 1.2f ? 1f : .72f;
        string cue = IsLog ? "Boat_Hit_Log" : "Boat_Hit_Rock";
        Vector3? at = IsLog ? (Vector3?)null : transform.position;
        if (predicted) StageSound.PredictCue(cue, at, volume);
        else StageSound.Cue(cue, at, volume);
    }

    public bool Harmless => harmless;

    public void Configure(float hitRadius, float logHalfLength, float swayMetres, float period, float phase)
    {
        radius = hitRadius;
        halfLength = logHalfLength;
        sway = swayMetres;
        swayPeriod = period;
        swayPhase = phase;
    }

    public void ConfigureBlock(float block, bool scenery)
    {
        blockRadius = block;
        harmless = scenery;
    }

    // The built position, taken before the first move. The stage controller (execution order -100)
    // calls ResetSway from its OnEnable, which can run before this object's Awake.
    private void EnsureHome()
    {
        if (homeKnown) return;
        home = transform.localPosition;
        homeKnown = true;
    }

    private void Awake() => EnsureHome();

    public void ResetSway()
    {
        clock = 0f;
        Apply();
    }

    private void Update()
    {
        if (!Paused) clock += Time.deltaTime;
        Apply();
        if (flash > 0f)
        {
            flash = Mathf.Max(0f, flash - Time.deltaTime);
            float k = 1f + Mathf.Sin(flash * 40f) * 0.06f * (flash / 0.4f);
            transform.localScale = baseScale * k;
            if (flash <= 0f) transform.localScale = baseScale;
        }
    }

    private Vector3 baseScale = Vector3.one;
    private bool scaleKnown;

    private void Apply()
    {
        if (sway <= 0f) return;
        EnsureHome();
        float t = (clock / swayPeriod + swayPhase) * Mathf.PI * 2f;
        Vector3 axis = transform.parent != null
            ? transform.parent.InverseTransformDirection(transform.right)
            : transform.right;
        transform.localPosition = home + axis * (Mathf.Sin(t) * sway);
    }

    // Short wobble when the boat hits it.
    public void Flash()
    {
        if (!scaleKnown) { baseScale = transform.localScale; scaleKnown = true; }
        flash = 0.4f;
    }

    // Closest point of the hit shape to "point" (world, flat) and the hit radius.
    public Vector3 Closest(Vector3 point)
    {
        Vector3 c = transform.position;
        if (halfLength <= 0f) return new Vector3(c.x, point.y, c.z);
        Vector3 axis = transform.right;
        axis.y = 0f;
        float lengthScale = axis.magnitude;
        if (lengthScale < 0.0001f) return new Vector3(c.x, point.y, c.z);
        axis /= lengthScale;
        Vector3 d = point - c;
        d.y = 0f;
        float along = Mathf.Clamp(Vector3.Dot(d, axis), -halfLength, halfLength);
        Vector3 q = c + axis * along;
        return new Vector3(q.x, point.y, q.z);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.4f, 0.2f, 0.8f);
        Vector3 c = transform.position;
        Vector3 axis = transform.right;
        axis.y = 0f;
        axis = axis.sqrMagnitude > 0.0001f ? axis.normalized : Vector3.right;
        Vector3 a = c - axis * halfLength, b = c + axis * halfLength;
        Gizmos.DrawWireSphere(a, radius);
        Gizmos.DrawWireSphere(b, radius);
        Gizmos.DrawLine(a, b);
        if (sway > 0f)
        {
            Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.6f);
            Gizmos.DrawLine(c - axis * sway, c + axis * sway);
        }
    }
}
