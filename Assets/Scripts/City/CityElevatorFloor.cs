using UnityEngine;

// One floor of the endless elevator: its car, the power core, the pedestal(s) the core goes
// into and what comes on when the power is back. The third floor has several pedestals and wires
// on the floor: only the pedestal whose wire starts at the power box is right; the box stands at
// one of the wire starts (moved for every try). Look only, on every PC.
// 2026-12-07 (user: more fun and detail):
//   - Without power a floor is dark (CityElevatorAmbience reads Darkness / PowerLevel).
//   - The core may wait on one of several chargers (coreSpots, picked by the host's stage); while
//     it waits there a floor with "beeper" beeps from it, faster the nearer the shown character.
//   - Power back: the ceiling lamps come on one after another from the door with a flicker, then
//     the screens; ceiling fans start turning.
public class CityElevatorFloor : MonoBehaviour
{
    [SerializeField] private CityElevatorCar car;
    [SerializeField] private CityCore core;
    [SerializeField] private Transform[] pedestals = new Transform[1];
    [Tooltip("Ceiling lamps in the order they come on (from the door).")]
    [SerializeField] private CityLamp[] powerLamps = new CityLamp[0];
    [Header("Wires (third floor)")]
    [SerializeField] private Transform powerBox;
    [SerializeField] private Transform[] wireStarts = new Transform[0];
    [Tooltip("For each wire start, the pedestal its wire runs to.")]
    [SerializeField] private int[] pedestalOfStart = new int[0];
    [Header("Dark floor (2026-12-07)")]
    [Tooltip("Share of the normal ambient light while the floor has no power (0 = black).")]
    [SerializeField, Range(0f, 1f)] private float darkness = 0.35f;
    [Tooltip("Chargers the core may wait on (empty = it stays where it was built).")]
    [SerializeField] private Transform[] coreSpots = new Transform[0];
    [Tooltip("The waiting core beeps (faster when near).")]
    [SerializeField] private bool beeper;
    [Header("Power back")]
    [SerializeField] private CityLamp[] screens = new CityLamp[0];
    [SerializeField] private Transform[] fans = new Transform[0];
    [SerializeField, Min(0.05f)] private float lampStep = 0.28f;

    private float poweredFor = -1f;     // seconds since the power came back (-1 = off)
    private float beepLeft;
    private float fanSpeed;

    private int hasMovers = -1;

    // Moving cabinets on this floor (the stage looks down from higher here).
    public bool HasMovers
    {
        get
        {
            if (hasMovers < 0) hasMovers = GetComponentInChildren<CityMover>(true) != null ? 1 : 0;
            return hasMovers == 1;
        }
    }

    public CityElevatorCar Car => car;
    public CityCore Core => core;
    public int PedestalCount => pedestals.Length;
    public Transform Pedestal(int i) => pedestals[i];
    private PressButton[] socketButtons;
    public PressButton SocketButton(int i) => socketButtons[i];

    private void Awake()
    {
        socketButtons = new PressButton[pedestals.Length];
        for (int i = 0; i < pedestals.Length; i++)
        {
            Transform stand = pedestals[i];
            if (stand == null) continue;
            foreach (Transform sibling in stand.parent)
            {
                if (sibling.name != "Socket") continue;
                Vector3 offset = stand.InverseTransformPoint(sibling.position);
                if (new Vector2(offset.x, offset.z).sqrMagnitude > 0.01f) continue;
                sibling.SetParent(stand, true);
                break;
            }
            socketButtons[i] = stand.gameObject.AddComponent<PressButton>();
            socketButtons[i].Configure(stand, 0.08f);
        }
    }
    public bool HasWires => powerBox != null && wireStarts.Length > 0 && wireStarts.Length == pedestalOfStart.Length;
    public int WireCount => wireStarts.Length;
    public int BoxAt { get; private set; } = -1;
    public bool Powered { get; private set; }
    public float Darkness => darkness;
    public int CoreSpotCount => coreSpots != null ? coreSpots.Length : 0;
    public int CoreSpot { get; private set; } = -1;

    // 0 dark .. 1 all lamps on (follows the lamp sequence).
    public float PowerLevel
    {
        get
        {
            if (!Powered) return 0f;
            float all = lampStep * Mathf.Max(1, powerLamps.Length) + 0.3f;
            return Mathf.Clamp01(poweredFor / all);
        }
    }

    // The pedestal that brings the power back.
    public int RightPedestal => HasWires && BoxAt >= 0 ? pedestalOfStart[BoxAt] : 0;

    public void PutBoxAt(int start)
    {
        if (!HasWires) return;
        BoxAt = Mathf.Clamp(start, 0, wireStarts.Length - 1);
        Transform at = wireStarts[BoxAt];
        powerBox.SetPositionAndRotation(at.position, at.rotation);
    }

    // The charger the core waits on (also moves it there if it is waiting).
    public void PutCoreAt(int spot)
    {
        if (CoreSpotCount == 0 || core == null) return;
        CoreSpot = Mathf.Clamp(spot, 0, coreSpots.Length - 1);
        Transform at = coreSpots[CoreSpot];
        if (at != null) core.MoveHome(at.position);
    }

    public void SetPowered(bool on)
    {
        if (on == Powered && (on || poweredFor < 0f)) return;
        Powered = on;
        poweredFor = on ? 0f : -1f;
        if (!on)
        {
            foreach (CityLamp lamp in powerLamps) if (lamp != null) lamp.SetLit(false);
            foreach (CityLamp screen in screens) if (screen != null) screen.SetLit(false);
        }
        if (car != null) car.SetButton(on);
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (Powered) StepPowerUp(dt);
        fanSpeed = Mathf.MoveTowards(fanSpeed, Powered && poweredFor > 0.5f ? 1f : 0f, dt * 0.4f);
        if (fanSpeed > 0f)
            foreach (Transform fan in fans)
                if (fan != null) fan.Rotate(0f, 360f * fanSpeed * dt, 0f, Space.Self);
        if (beeper) Beep(dt);
    }

    private void LateUpdate()
    {
        if (core != null && core.State == CityCore.Where.Placed)
            core.transform.position = SocketTop(core.PlacedOn);
    }

    // The lamps one after another from the door, each with a short fluorescent flicker.
    private void StepPowerUp(float dt)
    {
        float before = poweredFor;
        poweredFor += dt;
        for (int i = 0; i < powerLamps.Length; i++)
        {
            CityLamp lamp = powerLamps[i];
            if (lamp == null) continue;
            float t = poweredFor - i * lampStep;
            bool on = t >= 0.18f || (t >= 0f && t < 0.05f) || (t >= 0.1f && t < 0.13f);
            if (lamp.Lit != on) lamp.SetLit(on);
            float tBefore = before - i * lampStep;
            if (tBefore < 0f && t >= 0f)
                NaWaBaAudio.PlayAt(NaWaBaSfx.Button, lamp.transform.position, 0.45f, 0.75f + 0.05f * i, 25f);
        }
        float screensAt = powerLamps.Length * lampStep + 0.2f;
        if (before < screensAt && poweredFor >= screensAt)
            foreach (CityLamp screen in screens) if (screen != null) screen.SetLit(true);
    }

    // Hot / cold: the waiting core beeps, faster and higher the nearer the shown character.
    private void Beep(float dt)
    {
        if (Powered || core == null || core.State != CityCore.Where.Home) return;
        Transform who = ShownCharacter.Current;
        if (who == null) return;
        float d = Vector3.Distance(who.position, core.transform.position);
        if (d > 24f) return;
        beepLeft -= dt;
        if (beepLeft > 0f) return;
        float near = 1f - Mathf.Clamp01((d - 1.5f) / 16f);
        beepLeft = Mathf.Lerp(1.5f, 0.22f, near);
        NaWaBaAudio.PlayAt(NaWaBaSfx.Tone, core.transform.position, 0.55f, Mathf.Lerp(1.1f, 1.8f, near), 26f);
    }

    // Top centre of a pedestal (where a placed core sits).
    public Vector3 SocketTop(int i)
    {
        Transform p = pedestals[i];
        Collider c = p.GetComponent<Collider>();
        Vector3 top = c != null ? new Vector3(c.bounds.center.x, c.bounds.max.y, c.bounds.center.z) : p.position;
        return top + Vector3.up * 0.45f;
    }
}
