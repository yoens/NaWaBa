using UnityEngine;

[RequireComponent(typeof(Animator))]
public class ClimbCharacterAnimator : MonoBehaviour
{
    private static readonly int SpeedId =
        Animator.StringToHash("Speed");

    private static readonly int GroundedId =
        Animator.StringToHash("Grounded");

    private static readonly int VerticalSpeedId =
        Animator.StringToHash("VerticalSpeed");

    // Air poses of NaWaBaCharacterAnimator.controller: leaving them = the visible landing.
    private static readonly int JumpStateId = Animator.StringToHash("jump");
    private static readonly int FallStateId = Animator.StringToHash("fall");
    private bool wasInAir;

    // Losing ground contact for a moment (tile seams, small bumps) should not flash the fall
    // animation; rising (a jump) still shows the air pose at once.
    [SerializeField, Min(0f)] private float groundedGrace = 0.15f;

    private Animator animator;
    private float lastGroundedTime = float.NegativeInfinity;
    private ClimbActorController actor;
    private Rigidbody body;

    private void Awake()
    {
        animator = GetComponent<Animator>();
        animator.applyRootMotion = false;
        // Switched off mid-stride, it would otherwise come back with that pose as its rest pose:
        // the bones the idle and jump clips do not move stayed bent.
        animator.writeDefaultValuesOnDisable = true;
    }

    // Every character model passes here: the space walk dresses it in the suit (SpaceSuit).
    private void OnEnable() => SpaceSuit.Track(this);
    private void OnDisable() => SpaceSuit.Untrack(this);

    private void Start()
    {
        // 게임 시작 시 생성된 비주얼에서 부모 Player를 찾습니다.
        actor = GetComponentInParent<ClimbActorController>();

        if (actor != null)
            body = actor.GetComponent<Rigidbody>();
    }

    // Animation event on the run clip's foot contacts (menu "NaWaBa/발소리를 애니메이션에 맞추기").
    // foot: 0 left, 1 right. Lobby previews (no actor) stay silent.
    public void OnFootstep(int foot)
    {
        if (actor != null && actor.isActiveAndEnabled) actor.AnimationFootstep(foot);
    }

    // Another room member's character in the lobby (LobbyPresence): the values come from the
    // network, not from a local actor. The component stays for the footstep animation events.
    public bool ExternallyDriven { get; set; }

    public void Drive(float horizontalSpeed, bool grounded, float verticalSpeed)
    {
        if (animator == null || !animator.isActiveAndEnabled) return;
        animator.SetFloat(SpeedId, horizontalSpeed);
        animator.SetBool(GroundedId, grounded);
        animator.SetFloat(VerticalSpeedId, verticalSpeed);
    }

    private void Update()
    {
        if (animator == null || !animator.isActiveAndEnabled || ExternallyDriven)
            return;

        // 대기실이나 1스테이지에서는 우선 Idle을 유지합니다.
        if (actor == null || body == null ||
            !actor.isActiveAndEnabled)
        {
            animator.SetFloat(SpeedId, 0f);
            animator.SetBool(GroundedId, true);
            animator.SetFloat(VerticalSpeedId, 0f);
            return;
        }

        if (actor.ScriptedVelocity.HasValue)
        {
            Vector3 scripted = actor.ScriptedVelocity.Value;
            animator.SetFloat(SpeedId, new Vector2(scripted.x, scripted.z).magnitude);
            animator.SetBool(GroundedId, actor.ScriptedGrounded);
            animator.SetFloat(VerticalSpeedId, scripted.y);
            return;
        }

        // The reported velocity while the character follows a game player's PC (kinematic here).
        Vector3 velocity = actor.MotionVelocity;

        float horizontalSpeed = new Vector2(
            velocity.x,
            velocity.z
        ).magnitude;

        bool grounded = actor.IsGrounded;
        if (grounded) lastGroundedTime = Time.time;
        else if (velocity.y <= 0.5f && Time.time - lastGroundedTime < groundedGrace) grounded = true;

        animator.SetFloat(SpeedId, horizontalSpeed);
        animator.SetBool(GroundedId, grounded);
        animator.SetFloat(VerticalSpeedId, velocity.y);
        TrackLanding();
    }

    // The landing sound follows the pose: it plays when the animator starts blending from the
    // jump / fall state to a ground state (ClimbActorController.AnimationLanded).
    private void TrackLanding()
    {
        bool inAir = IsAirState(animator.GetCurrentAnimatorStateInfo(0).shortNameHash);
        if (animator.IsInTransition(0))
            inAir = IsAirState(animator.GetNextAnimatorStateInfo(0).shortNameHash);
        if (wasInAir && !inAir) actor.AnimationLanded();
        wasInAir = inAir;
    }

    private static bool IsAirState(int hash) => hash == JumpStateId || hash == FallStateId;
}