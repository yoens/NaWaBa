using UnityEngine;

// The debris-field craft under the character this PC shows (ShownCharacter): the host moves the
// character, every PC draws the craft under it, banking with its sideways speed.
// Docking (the spinning station, 2026-12-08): the craft rolls round its nose by DockRoll, and the
// character with it (its model is turned round its feet). DockRoll / Docking are set by the host's
// stage and, on a game player's PC, by SpaceDebrisVisualSync; the camera (SpaceViewLock) rolls too.
// The character itself is not drawn (play feedback 2026-12-08: with the character standing on the
// craft it was not clear what gets hit): only the craft shows, the pilot is "inside" under its
// canopy. The hits are checked on the craft's shape (SpaceDebrisStageController).
[DefaultExecutionOrder(150)]
public class SpaceCraftRide : MonoBehaviour
{
    [SerializeField] private float seatHeight = 0.55f;
    [SerializeField] private float bank = 4f;
    [SerializeField] private Transform flame;
    [Tooltip("Hide the character this craft carries (only the craft shows).")]
    [SerializeField] private bool hideRider = true;

    public static bool Docking { get; set; }
    public static float DockRoll { get; set; }   // degrees round the lane (+ = anticlockwise seen from behind)

    // Game players' PCs (2026-12-18, guest play: the docking view shook): the host's roll arrives
    // ~20 times a second in steps (SpaceDebrisVisualSync); DockRoll turns to it smoothly here, carried
    // on by its measured rate between steps.
    private static bool remoteRoll, wasDocking;
    private static float remoteRollValue, remoteRollRate, remoteRollAt;
    private static int rolledFrame = -1;

    public static void ShowRemoteRoll(float degrees)
    {
        float now = Time.unscaledTime, dt = now - remoteRollAt;
        remoteRollRate = remoteRoll && dt > 0.01f && dt < 0.5f
            ? Mathf.Lerp(remoteRollRate, Mathf.Clamp(Mathf.DeltaAngle(remoteRollValue, degrees) / dt, -180f, 180f), 0.5f)
            : 0f;
        if (!remoteRoll) DockRoll = degrees;
        remoteRoll = true;
        remoteRollValue = degrees;
        remoteRollAt = now;
    }

    private static void EaseRemoteRoll()
    {
        if (!remoteRoll || rolledFrame == Time.frameCount) return;
        rolledFrame = Time.frameCount;
        if (Docking && !wasDocking) DockRoll = remoteRollValue;   // docking began: from where the host is
        wasDocking = Docking;
        float target = remoteRollValue + remoteRollRate * Mathf.Clamp(Time.unscaledTime - remoteRollAt, 0f, 0.1f);
        float k = 1f - Mathf.Exp(-14f * Time.deltaTime);
        DockRoll = Mathf.Repeat(DockRoll + Mathf.DeltaAngle(DockRoll, target) * k, 360f);
    }

    private Vector3 last;
    private float roll, pitchTilt, glow;
    private bool started;
    private Transform model;
    private Quaternion modelRest;
    private Transform hiddenFrom;
    private Renderer[] hidden = new Renderer[0];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Docking = false;
        DockRoll = 0f;
        remoteRoll = wasDocking = false;
        remoteRollRate = 0f;
        rolledFrame = -1;
    }

    public void Configure(float seat, Transform engineFlame)
    {
        seatHeight = seat;
        flame = engineFlame;
    }

    private void OnEnable()
    {
        Docking = false;
        DockRoll = 0f;
    }

    // The map arrival shot (GraveShipArrival) moves the character after this LateUpdate: it calls
    // Follow itself once it has, so the craft does not trail a frame behind.
    internal bool HeldByShot { get; set; }

    private void LateUpdate()
    {
        if (!HeldByShot) Follow();
    }

    internal void Follow()
    {
        EaseRemoteRoll();
        Transform who = ShownCharacter.Current;
        if (who == null) return;
        Vector3 at = who.position;
        float dt = Mathf.Max(0.0001f, Time.deltaTime);
        Vector3 v = started ? (at - last) / dt : Vector3.zero;
        started = true;
        last = at;
        Quaternion yaw = Quaternion.Euler(0f, who.eulerAngles.y, 0f);
        float side = Vector3.Dot(v, yaw * Vector3.right);
        float ahead = Vector3.Dot(v, yaw * Vector3.forward);
        float k = 1f - Mathf.Exp(-6f * dt);
        roll = Mathf.Lerp(roll, Docking ? 0f : Mathf.Clamp(-side * bank, -25f, 25f), k);
        pitchTilt = Mathf.Lerp(pitchTilt, Docking ? 0f : Mathf.Clamp(-v.y * 2.5f, -14f, 14f), k);
        float total = roll + (Docking ? DockRoll : 0f);
        Quaternion turn = yaw * Quaternion.Euler(pitchTilt, 0f, total);
        transform.SetPositionAndRotation(at - turn * Vector3.up * seatHeight, turn);
        RollModel(who, Docking ? DockRoll : 0f);
        if (hideRider) Hide(who);
        if (flame != null)
        {
            glow = Mathf.Lerp(glow, Mathf.Clamp01(ahead / 10f) + 0.25f, 1f - Mathf.Exp(-8f * dt));
            flame.localScale = new Vector3(1f, 1f, 0.3f + glow * 1.6f + 0.15f * Mathf.PerlinNoise(Time.time * 18f, 0f));
        }
    }

    // The character's model turns with the craft (round its feet).
    private void RollModel(Transform who, float degrees)
    {
        Animator animator = who.GetComponentInChildren<Animator>();
        Transform m = animator != null && animator.transform != who ? animator.transform : null;
        if (m != model)
        {
            if (model != null) model.localRotation = modelRest;
            model = m;
            if (model != null) modelRest = model.localRotation;
        }
        if (model != null) model.localRotation = Quaternion.Euler(0f, 0f, degrees) * modelRest;
    }

    // The rider's renderers stay off (forceRenderingOff: other scripts may switch them on and off).
    private void Hide(Transform who)
    {
        if (who != hiddenFrom)
        {
            Show();
            hiddenFrom = who;
        }
        Renderer[] now = who.GetComponentsInChildren<Renderer>(true);
        if (now.Length != hidden.Length) hidden = now;
        foreach (Renderer r in hidden)
            if (r != null) r.forceRenderingOff = true;
    }

    private void Show()
    {
        foreach (Renderer r in hidden)
            if (r != null) r.forceRenderingOff = false;
        hidden = new Renderer[0];
        hiddenFrom = null;
    }

    private void OnDisable()
    {
        HeldByShot = false;
        Show();
        if (model != null) model.localRotation = modelRest;
        model = null;
    }
}
