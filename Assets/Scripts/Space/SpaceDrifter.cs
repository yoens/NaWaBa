using UnityEngine;

// Something in space that moves on the shared trap clock (TrapClock: advanced by the host's stage,
// sent to game players' PCs, so every PC sees it in the same place):
//   Slide - back and forth along "travel" (local metres, sine);
//   Gate  - shut, opening along "travel" for a share of each period, shut again (closing meteors);
//   Spin  - turning round its local "axis" (degrees per second);
//   Swing - turning to and fro round "axis" by "degrees" (sine).
// No physics: hazards are checked from their spheres (SpaceHazard).
public class SpaceDrifter : MonoBehaviour
{
    public enum Mode { Slide, Gate, Spin, Swing }

    [SerializeField] private Mode mode = Mode.Slide;
    [SerializeField] private Vector3 travel = new Vector3(3f, 0f, 0f);
    [SerializeField] private Vector3 axis = Vector3.up;
    [Tooltip("Spin: degrees per second. Swing: degrees to each side.")]
    [SerializeField] private float degrees = 30f;
    [SerializeField, Min(0.5f)] private float period = 4f;
    [SerializeField, Range(0f, 1f)] private float phase;
    [Tooltip("Gate: the share of the period it stands fully open.")]
    [SerializeField, Range(0.05f, 0.9f)] private float openShare = 0.35f;
    [Tooltip("Gate: the share of the period it takes to open (and to close).")]
    [SerializeField, Range(0.02f, 0.3f)] private float moveShare = 0.15f;

    private Vector3 restPosition;
    private Quaternion restRotation;
    private bool rested;

    public void Configure(Mode moveMode, Vector3 localTravel, Vector3 localAxis, float deg, float seconds, float startPhase,
        float open = 0.35f)
    {
        mode = moveMode;
        travel = localTravel;
        axis = localAxis;
        degrees = deg;
        period = seconds;
        phase = startPhase;
        openShare = open;
    }

    private void Awake() => Rest();

    private void Rest()
    {
        if (rested) return;
        rested = true;
        restPosition = transform.localPosition;
        restRotation = transform.localRotation;
    }

    // Spin: degrees per trap-clock second.
    public float Degrees => degrees;

    // 0 shut .. 1 open (Gate), -1 .. 1 (Slide, Swing).
    public float Amount
    {
        get
        {
            float u = TrapClock.Time / period + phase;
            if (mode != Mode.Gate) return Mathf.Sin(u * Mathf.PI * 2f);
            u -= Mathf.Floor(u);
            if (u < moveShare) return Mathf.SmoothStep(0f, 1f, u / moveShare);
            if (u < moveShare + openShare) return 1f;
            if (u < moveShare * 2f + openShare) return Mathf.SmoothStep(1f, 0f, (u - moveShare - openShare) / moveShare);
            return 0f;
        }
    }

    private void Update()
    {
        Rest();
        switch (mode)
        {
            case Mode.Slide:
            case Mode.Gate:
                transform.localPosition = restPosition + restRotation * travel * Amount;
                break;
            case Mode.Spin:
                transform.localRotation = restRotation * Quaternion.AngleAxis(TrapClock.Time * degrees + phase * 360f, axis);
                break;
            case Mode.Swing:
                transform.localRotation = restRotation * Quaternion.AngleAxis(Amount * degrees, axis);
                break;
        }
    }
}
