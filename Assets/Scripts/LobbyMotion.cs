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

    private Vector3 home;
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
        home = transform.localPosition;
        homeRotation = transform.localRotation;
    }

    private void Update()
    {
        float t = Time.time * speed + phase;
        switch (mode)
        {
            case Mode.Spin:
                transform.Rotate(axis, amount * Time.deltaTime, Space.Self);
                break;
            case Mode.Bob:
                transform.localPosition = home + axis.normalized * (Mathf.Sin(t * Mathf.PI * 2f) * amount);
                break;
            case Mode.Sway:
                transform.localRotation = homeRotation * Quaternion.AngleAxis(Mathf.Sin(t * Mathf.PI * 2f) * amount, axis);
                break;
            case Mode.Drift:
                // Slides along the axis and wraps around (clouds passing the ship).
                float span = Mathf.Max(1f, amount);
                float along = Mathf.Repeat(Time.time * speed + phase * span, span) - span * 0.5f;
                transform.localPosition = home + axis.normalized * along;
                break;
        }
    }
}
