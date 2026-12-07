using UnityEngine;

// A raised floor button that goes down when stepped on and comes back up afterwards.
// The cap is a child that sticks out of the floor (its placed position = up). The owner calls
// SetHeld(true) while someone stands on it (it stays down) and Press() for a short push.
// Used by stage 3's memory plates (MemoryPlate) and the forest vault's buttons.
public class PressButton : MonoBehaviour
{
    [SerializeField] private Transform cap;
    [SerializeField, Min(0.01f)] private float depth = 0.12f;
    [SerializeField, Min(0.01f)] private float downTime = 0.06f;
    [SerializeField, Min(0.01f)] private float upTime = 0.2f;
    [Tooltip("A press keeps it down at least this long (so a quick step is seen).")]
    [SerializeField, Min(0f)] private float minDown = 0.18f;

    private Vector3 home;
    private bool homeKnown, held;
    private float t, downUntil;

    public Transform Cap => cap;
    public bool IsDown => t > 0.5f;

    public void Configure(Transform capPart, float pressDepth)
    {
        cap = capPart;
        depth = pressDepth;
        homeKnown = false;
        EnsureHome();
    }

    private void Awake() => EnsureHome();

    private void EnsureHome()
    {
        if (homeKnown || cap == null) return;
        home = cap.localPosition;
        homeKnown = true;
    }

    public void Press()
    {
        if (!IsDown && !held) NaWaBaAudio.PlayAt(NaWaBaSfx.Button, transform.position);
        downUntil = Time.time + minDown;
    }

    public void SetHeld(bool value) => held = value;

    private void Update()
    {
        if (cap == null) return;
        EnsureHome();
        bool down = held || Time.time < downUntil;
        t = Mathf.MoveTowards(t, down ? 1f : 0f, Time.deltaTime / (down ? downTime : upTime));
        float e = down ? t : t * t * (3f - 2f * t);
        cap.localPosition = home + Vector3.down * (depth * e);
    }
}

// When a floor button / plate is pressed (user request 2026-12-02: walking over buttons pressed
// them too easily): only by landing on it - after a jump or a drop (ClimbActorController.LandedAt),
// once per landing. Walking onto it does nothing and does not push the cap down either; after a
// press the cap stays down while the player stands on it. Call Stay from OnTriggerStay and Exit
// from OnTriggerExit.
public sealed class LandingPress
{
    private const float Window = 0.2f;   // the landing counts this long (the trigger sees it a step later)
    private float handledLanding = -10f;
    private bool down;

    public bool Held => down;

    // True once for each landing on it.
    public bool Stay(ClimbActorController actor)
    {
        if (actor == null) return false;
        bool grounded = actor.IsGrounded && !actor.Frozen;
        bool landed = grounded && actor.LandedAt > handledLanding && Time.time - actor.LandedAt <= Window;
        if (landed)
        {
            handledLanding = actor.LandedAt;
            down = true;
        }
        else if (!grounded) down = false;
        return landed;
    }

    public void Exit() => down = false;
}
