using UnityEngine;

// The emergency power core of the elevator floors. It waits at its home spot (a charger), rides
// over the head of the character this PC shows while carried (ShownCharacter: the same on every
// PC), or sits in a pedestal once placed. The host's stage decides; CityElevatorVisualSync copies it.
// 2026-12-07: a carried core runs down (Charge 1 -> 0, set by the host's stage): its glow dims,
// turns red and blinks with a warning beep when low.
public class CityCore : MonoBehaviour
{
    public enum Where { Home = 0, Carried = 1, Placed = 2 }

    [SerializeField] private Transform model;      // spins; the object itself moves

    private static readonly Color Full = new Color(1f, 0.85f, 0.3f);
    private static readonly Color Low = new Color(1f, 0.22f, 0.12f);

    private Vector3 home;
    private Quaternion homeRotation;
    private bool ready;
    private Light glow;
    private Renderer gem;
    private float glowFull = 1.6f;
    private int shownShade = -1;
    private float warnLeft;

    public Where State { get; private set; } = Where.Home;
    public int PlacedOn { get; private set; } = -1;   // pedestal index in its floor
    public Vector3 Home { get { Ready(); return home; } }
    public float Charge { get; set; } = 1f;           // 0 .. 1, only counts while carried

    private void Ready()
    {
        if (ready) return;
        ready = true;
        home = transform.position;
        homeRotation = transform.rotation;
        glow = GetComponentInChildren<Light>(true);
        if (glow != null) glowFull = glow.intensity;
        if (model != null) gem = model.GetComponent<Renderer>();
    }

    private void Awake() => Ready();

    public void SetHome()
    {
        Ready();
        State = Where.Home;
        PlacedOn = -1;
        Charge = 1f;
        transform.SetPositionAndRotation(home, homeRotation);
    }

    // Another charger: the core waits there from now on.
    public void MoveHome(Vector3 position)
    {
        Ready();
        home = position;
        if (State == Where.Home) transform.position = home;
    }

    public void SetCarried()
    {
        Ready();
        State = Where.Carried;
        PlacedOn = -1;
    }

    public void SetPlaced(int pedestal, Vector3 position)
    {
        Ready();
        State = Where.Placed;
        PlacedOn = pedestal;
        Charge = 1f;
        transform.position = position;
    }

    private void LateUpdate()
    {
        Ready();
        float dt = Time.deltaTime;
        if (model != null) model.Rotate(0f, 120f * dt, 0f, Space.World);
        ShowCharge(dt);
        if (State != Where.Carried) return;
        Transform who = ShownCharacter.Current;
        if (who == null) return;
        Vector3 target = who.position + Vector3.up * 2.25f;
        transform.position = Vector3.Distance(transform.position, target) > 4f
            ? target : Vector3.Lerp(transform.position, target, 1f - Mathf.Exp(-20f * dt));
    }

    // Below this charge the core blinks and beeps. The stage plays one power-drop cue as it crosses,
    // and the first beep waits for that cue to finish, so the warning is one sequence.
    public const float LowCharge = 0.2f;
    private const float FirstBeepDelay = 0.6f;

    // Dimmer and redder as it runs down; under LowCharge it blinks and beeps.
    private void ShowCharge(float dt)
    {
        float c = State == Where.Carried ? Mathf.Clamp01(Charge) : 1f;
        bool low = State == Where.Carried && c < LowCharge;
        bool blinkOff = low && Mathf.Repeat(Time.time * (c < 0.1f ? 6f : 3f), 1f) > 0.6f;
        if (glow != null)
        {
            glow.intensity = blinkOff ? 0.1f : glowFull * (0.35f + 0.65f * c);
            glow.color = Color.Lerp(Low, Full, Mathf.Clamp01(c * 2.5f));
        }
        // A few shades only (RuntimeMaterials keeps one material per colour).
        int shade = blinkOff ? 0 : 1 + Mathf.RoundToInt(Mathf.Clamp01(c * 2.5f) * 4f);
        if (gem != null && shade != shownShade)
        {
            shownShade = shade;
            RuntimeMaterials.Paint(gem, shade == 0 ? new Color(0.25f, 0.08f, 0.06f) : Color.Lerp(Low, Full, (shade - 1) / 4f));
        }
        if (!low)
        {
            warnLeft = FirstBeepDelay;
            return;
        }
        warnLeft -= dt;
        if (warnLeft > 0f) return;
        warnLeft = c < 0.1f ? 0.3f : 0.6f;
        NaWaBaAudio.PlayAt(NaWaBaSfx.Tone, transform.position, 0.5f, 0.7f, 20f);
    }

    public void Configure(Transform spinning) => model = spinning;
}
