using UnityEngine;

// Small idle motion for the lobby ship's exhibits and scenery: spin (coins, a water wheel,
// propellers), bob (a ghost, the balloon, clouds), sway (a vine, flags) and drift (clouds sailing
// past). Purely visual; local transform only, from where it was placed.
public class LobbyMotion : MonoBehaviour
{
    public enum Mode { Spin, Bob, Sway, Drift }

    [SerializeField] private Mode mode = Mode.Spin;
    [SerializeField] private Vector3 axis = Vector3.up;
    [SerializeField] private float amount = 90f;     // degrees/s (Spin), metres (Bob, Drift span), degrees (Sway)
    [SerializeField] private float speed = 1f;       // cycles per second (Bob, Sway), m/s (Drift)
    [SerializeField] private float phase;

    // The lobby's weather (LobbyWeather) hurries or widens a motion.
    internal float Pace { get; set; } = 1f;
    internal float Reach { get; set; } = 1f;

    private float clock;
    private Vector3 home, size;
    private Quaternion homeRotation;

    public void Configure(Mode motion, Vector3 motionAxis, float motionAmount, float motionSpeed, float startPhase)
    {
        mode = motion;
        axis = motionAxis;
        amount = motionAmount;
        speed = motionSpeed;
        phase = startPhase;
    }

    private void Awake()
    {
        clock = Time.time;
        size = transform.localScale;
        home = transform.localPosition;
        homeRotation = transform.localRotation;
    }

    private void Update()
    {
        clock += Time.deltaTime * Pace;
        float t = clock * speed + phase;
        switch (mode)
        {
            case Mode.Spin:
                transform.Rotate(axis, amount * Time.deltaTime * Pace, Space.Self);
                break;
            case Mode.Bob:
                transform.localPosition = home + axis.normalized * (Mathf.Sin(t * Mathf.PI * 2f) * amount);
                break;
            case Mode.Sway:
                transform.localRotation = homeRotation * Quaternion.AngleAxis(Mathf.Sin(t * Mathf.PI * 2f) * amount * Reach, axis);
                break;
            case Mode.Drift:
                // Slides along the axis and wraps around (clouds passing the ship).
                float span = Mathf.Max(1f, amount);
                float along = Mathf.Repeat(clock * speed + phase * span, span) - span * 0.5f;
                transform.localPosition = home + axis.normalized * along;
                // Grows out of nothing and back at the two ends, so the wrap is not seen.
                transform.localScale = size * Mathf.SmoothStep(0f, 1f, (span * 0.5f - Mathf.Abs(along)) / (span * 0.1f));
                break;
        }
    }
}
