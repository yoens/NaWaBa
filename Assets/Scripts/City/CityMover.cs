using UnityEngine;

// A city stage object that moves on the shared trap clock (TrapClock: advanced by the host's
// stage, sent to game players' PCs, so the runner's PC walks into the same shelves and doors):
//   Slide - back and forth along "travel" (storage shelves, file cabinets);
//   Gate  - shut, opening along "travel" for a share of each period, shut again (vault doors).
// With a kinematic Rigidbody it moves in physics steps and pushes the player properly.
public class CityMover : MonoBehaviour
{
    public enum Mode { Slide, Gate }

    [SerializeField] private Mode mode = Mode.Slide;
    [Tooltip("Local metres: to each side (Slide) or to fully open (Gate).")]
    [SerializeField] private Vector3 travel = new Vector3(3f, 0f, 0f);
    [SerializeField, Min(0.5f)] private float period = 4f;
    [SerializeField, Range(0f, 1f)] private float phase;
    [Tooltip("Gate: the share of the period it stands fully open.")]
    [SerializeField, Range(0.1f, 0.8f)] private float openShare = 0.35f;
    [Tooltip("Gate: the share of the period it takes to open (and to close).")]
    [SerializeField, Range(0.02f, 0.3f)] private float moveShare = 0.12f;

    private Vector3 rest;
    private Rigidbody body;

    public void Configure(Mode moveMode, Vector3 localTravel, float seconds, float startPhase, float open = 0.35f)
    {
        mode = moveMode;
        travel = localTravel;
        period = seconds;
        phase = startPhase;
        openShare = open;
    }

    // 0 shut .. 1 open (Gate), or -1 .. 1 (Slide), at the shared clock's time.
    public float Amount
    {
        get
        {
            float u = TrapClock.Time / period + phase;
            if (mode == Mode.Slide) return Mathf.Sin(u * Mathf.PI * 2f);
            u -= Mathf.Floor(u);
            if (u < moveShare) return Mathf.SmoothStep(0f, 1f, u / moveShare);
            if (u < moveShare + openShare) return 1f;
            if (u < moveShare * 2f + openShare) return Mathf.SmoothStep(1f, 0f, (u - moveShare - openShare) / moveShare);
            return 0f;
        }
    }

    private void Awake()
    {
        rest = transform.localPosition;
        body = GetComponent<Rigidbody>();
        if (body != null)
        {
            body.isKinematic = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;
        }
    }

    private Vector3 LocalTarget => rest + transform.localRotation * travel * Amount;

    private void Update()
    {
        if (body == null) transform.localPosition = LocalTarget;
    }

    private void FixedUpdate()
    {
        if (body == null) return;
        Transform parent = transform.parent;
        body.MovePosition(parent != null ? parent.TransformPoint(LocalTarget) : LocalTarget);
    }
}
