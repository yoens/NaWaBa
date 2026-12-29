using System;
using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class ClimbActorController : MonoBehaviour
{
    [SerializeField] private InputRouter inputRouter;
    [SerializeField] private ClimbCameraController climbCamera;
    [SerializeField] private LayerMask groundMask;

    [SerializeField] private float moveSpeed = 4f;
    [SerializeField] private float turnSpeed = 720f;
    [SerializeField] private float jumpHeight = 2f;

    [SerializeField, Min(1f)]
    private float gravityMultiplier = 2.5f;

    [SerializeField] private float fallResetY = -5f;
    [Tooltip("Lobby: walk with the keys while the mouse stays free for the menus.")]
    [SerializeField] private bool moveWithoutCursorLock;

    // Ground colliders touched last physics step and the surface normal under each.
    private readonly Dictionary<Collider, Vector3> groundContacts = new();
    private readonly List<Collider> staleContacts = new();

    private Rigidbody body;
    private Vector3 startPosition;
    private Quaternion startRotation;
    private Vector3 respawnPosition;
    private Quaternion respawnRotation;

    private bool jumpRequested;
    private float ignoreGroundUntil;

    // Footstep / landing sounds.
    private const float LandAfterAir = 0.3f;
    private bool soundGrounded = true, leftFoot;
    private bool jumpAwaitingLanding;
    // Landing thud timed by the animation (ClimbCharacterAnimator.OnAnimationLanded): the body
    // touching down only arms it, the switch from the air pose to the ground pose plays it.
    private const float LandWaitForAnimation = 0.25f;
    private bool animationLandings, landPending;
    private float landPendingAir, landPendingAt = -10f, animationLandedAt = -10f;
    private float airTime, stepClock, soundSpeed, measuredSpeed, landedAt = -10f;
    private bool walking, animationSteps;
    private Vector3 lastSoundPosition;

    // Walking up a slope moves the body upward, so the allowed vertical speed grows with
    // the slope (a jump is still far faster than that).
    public bool IsGrounded => mirrored ? mirrorGrounded :
        body != null &&
        groundContacts.Count > 0 &&
        Time.fixedTime >= ignoreGroundUntil &&
        body.linearVelocity.y <= 0.1f + moveSpeed * SlopeTangent(GroundNormal);

    // Average normal of the ground being touched (Vector3.up when none).
    public Vector3 GroundNormal
    {
        get
        {
            if (groundContacts.Count == 0) return Vector3.up;
            Vector3 sum = Vector3.zero;
            foreach (Vector3 normal in groundContacts.Values) sum += normal;
            return sum.sqrMagnitude > 0.0001f ? sum.normalized : Vector3.up;
        }
    }

    private static float SlopeTangent(Vector3 normal)
    {
        float y = Mathf.Clamp(normal.y, 0.05f, 1f);
        return Mathf.Sqrt(Mathf.Max(0f, 1f - y * y)) / y;
    }

    private bool defaultUseGravity = true;
    private Vector3 carryVelocity;

    private Vector3 GroundMoverVelocity()
    {
        foreach (Collider c in groundContacts.Keys)
        {
            if (c == null) continue;
            ClimbMover mover = c.GetComponentInParent<ClimbMover>();
            if (mover != null) return mover.Velocity;
        }
        return Vector3.zero;
    }

    // 원격 조작 준비(영상 연결·카운트다운) 중에는 스테이지가 입력을 잠급니다.
    public bool InputLocked { get; set; }

    // Stages that move the frozen player along a scripted path (the crypt run) set this so the
    // character animator shows running / falling. Null = animate from the rigidbody as usual.
    public Vector3? ScriptedVelocity { get; set; }
    public bool ScriptedGrounded { get; set; } = true;

    // 맵 밖으로 떨어져 시작점(또는 체크포인트)으로 돌아갈 때 (기여 기록용).
    public event Action Fell;

    // The runner's own PC (a game player's turn): the host decides where a fall leads, so the
    // character stops where it fell and waits for the host's teleport instead of going to a
    // respawn point of its own first. Fell is raised again every FallRetry seconds until then
    // (the host drops reports while the game is paused).
    public bool HoldFalls { get; set; }
    private const float FallRetry = 1f;
    private float fallReportedAt = -1f;

    // Jump pressed while the player could act (stages that use jump for something else too,
    // e.g. turning a mirror, listen here; the jump itself still happens).
    public event Action JumpPressed;

    // True after a checkpoint was reached: falls return there instead of the start.
    public bool HasCheckpoint { get; private set; }

    // Called by ClimbCheckpoint. The point is where the player's body will be placed.
    public void SetRespawnPoint(Vector3 position, Quaternion rotation)
    {
        respawnPosition = position;
        respawnRotation = rotation;
        HasCheckpoint = true;
    }

    // Back to the stage start (new run or no checkpoints).
    public void ClearRespawnPoint()
    {
        respawnPosition = startPosition;
        respawnRotation = startRotation;
        HasCheckpoint = false;
    }

    // 교대 중 정지: 그 자리에 멈추고(중력 포함), 풀리면 멈추기 직전 속도로 이어서 움직입니다.
    private bool frozen;
    private bool frozenWasKinematic;
    private Vector3 frozenVelocity;
    public bool Frozen
    {
        get => frozen;
        set
        {
            if (frozen == value || body == null) { frozen = value; return; }
            frozen = value;
            if (value)
            {
                frozenWasKinematic = body.isKinematic;
                frozenVelocity = body.isKinematic ? Vector3.zero : body.linearVelocity;
                if (!body.isKinematic)
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }
                body.isKinematic = true;
                jumpRequested = false;
            }
            else
            {
                body.isKinematic = frozenWasKinematic;
                if (!body.isKinematic) body.linearVelocity = frozenVelocity;
                if (mirrored)
                {
                    // The stage may have moved the character while frozen (vine, landing): follow
                    // from here, and move the runner's PC here too (older poses then no longer count).
                    mirrorPosition = body.position;
                    mirrorRotation = body.rotation;
                    mirrorVelocity = Vector3.zero;
                    Teleported?.Invoke(body.position, body.rotation);
                }
            }
        }
    }

    // 원격 조작자는 호스트 창의 포커스·마우스 잠금과 무관하게 조작합니다.
    private bool RemoteActive =>
        inputRouter.isActiveAndEnabled &&
        inputRouter.IsRemoteControl;

    private bool LocalActive =>
        Application.isFocused &&
        (Cursor.lockState == CursorLockMode.Locked || (moveWithoutCursorLock && !NaWaBaSettings.IsOpen)) &&
        inputRouter.isActiveAndEnabled &&
        !inputRouter.IsRemoteControl &&
        climbCamera.isActiveAndEnabled;

    private bool CanControl =>
        !InputLocked && !frozen && (RemoteActive || LocalActive);

    private void Awake()
    {
        body = GetComponent<Rigidbody>();

        if (inputRouter == null || climbCamera == null ||
            groundMask.value == 0)
        {
            Debug.LogError(
                "ClimbActorController: 참조와 Ground Mask를 확인하세요.",
                this);
            enabled = false;
            return;
        }

        startPosition = body.position;
        startRotation = body.rotation;
        lastSoundPosition = startPosition;
        defaultUseGravity = body.useGravity;
        ClearRespawnPoint();

        // The stage controller runs first and may already have asked for a freeze
        // (a participant carried over from stage 1): apply it now that the body exists.
        if (frozen)
        {
            frozen = false;
            Frozen = true;
        }
    }

    private void Start()
    {
        inputRouter.UseLocalInput();
    }

    // A stage that reads the jump key itself while it moves the player (e.g. letting go of a vine).
    // The actor then leaves the jump alone: a web jump is consumed once, and the actor (frozen)
    // used to take and drop it when it ran after the gateway in the same frame.
    public bool JumpInputTakenByStage { get; set; }

    private void Update()
    {
        UpdateSounds(Time.deltaTime);

        if (JumpInputTakenByStage)
        {
            jumpRequested = false;
            return;
        }

        // 조작할 수 없는 동안 눌린 점프는 버립니다(나중에 갑자기 점프하지 않도록).
        bool jumpPressed = inputRouter.isActiveAndEnabled && inputRouter.ConsumeJump();

        if (!CanControl)
        {
            jumpRequested = false;
            return;
        }

        if (jumpPressed)
        {
            jumpRequested = true;
            JumpPressed?.Invoke();
        }
    }

    // ---------- following a game player's PC (host side, decided 2026-12-01) ----------
    // While a game player is the runner, their PC moves the character (movement, jumps, walls)
    // and the host's character only follows the reported pose: kinematic, so the host's triggers
    // (checkpoints, goals, plates, puzzles) still see it and the host confirms them. Falls and
    // hazard contacts are detected on the runner's PC and reported (RunnerContact). Any respawn
    // here (ResetPosition) is announced with Teleported so the runner's PC is moved too.
    private bool mirrored, mirrorGrounded;
    private Vector3 mirrorPosition, mirrorVelocity;
    private Quaternion mirrorRotation = Quaternion.identity;
    public bool Mirrored => mirrored;
    public event Action<Vector3, Quaternion> Teleported;

    // Velocity for animation and sound: the reported one while following.
    public Vector3 MotionVelocity => mirrored ? mirrorVelocity : body != null ? body.linearVelocity : Vector3.zero;

    public Vector3 RespawnPosition => respawnPosition;
    public Quaternion RespawnRotation => respawnRotation;

    // A game player's PC: the host moved the character (a respawn there).
    public void TeleportTo(Vector3 position, Quaternion rotation)
    {
        if (body == null) return;
        if (!body.isKinematic)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }
        frozenVelocity = Vector3.zero;
        carryVelocity = Vector3.zero;
        body.position = position;
        body.rotation = rotation;
        transform.SetPositionAndRotation(position, rotation);
        fallReportedAt = -1f;
        groundContacts.Clear();
        jumpRequested = false;
        ignoreGroundUntil = Time.fixedTime + 0.1f;
        jumpAwaitingLanding = false;
        landPending = false;
        airTime = 0f;
        lastSoundPosition = position;
    }

    public void SetMirrored(bool on)
    {
        if (mirrored == on || body == null) return;
        mirrored = on;
        mirrorPosition = body.position;
        mirrorRotation = body.rotation;
        mirrorVelocity = Vector3.zero;
        groundContacts.Clear();
        if (!frozen)
        {
            body.isKinematic = on;
            if (!on) body.linearVelocity = Vector3.zero;
        }
        else
        {
            // Frozen now (a handoff pause): unfreezing must give the right body back, not the one
            // remembered while following (else the host's character stays kinematic and stuck).
            frozenWasKinematic = on;
            frozenVelocity = Vector3.zero;
        }
    }

    public void MirrorTo(Vector3 position, float yaw, Vector3 velocity, bool grounded)
    {
        if (!mirrored) return;
        mirrorPosition = position;
        mirrorRotation = Quaternion.Euler(0f, yaw, 0f);
        mirrorVelocity = velocity;
        mirrorGrounded = grounded;
    }

    // The runner's PC saw the character fall out of the level: the same as falling here.
    public void ReportedFall()
    {
        if (body == null || frozen) return;
        ResetPosition();
        Fell?.Invoke();
    }

    // ---------- landings (user request 2026-12-02) ----------
    // Floor buttons press on a landing (after a jump or a drop), not when walked onto: LandedAt is
    // when the character last touched down after at least MinAirForLanding in the air (small bumps
    // while walking do not count). Works for the host's character following a game player too.
    private const float MinAirForLanding = 0.2f;
    private bool landingGrounded = true;
    private float airborneSince;
    public float LandedAt { get; private set; } = -10f;
    public Vector3 LandingPosition { get; private set; }

    private void TrackLanding()
    {
        if (frozen) return;
        bool grounded = IsGrounded;
        if (!grounded && landingGrounded) airborneSince = Time.time;
        else if (grounded && !landingGrounded && Time.time - airborneSince >= MinAirForLanding)
        {
            LandedAt = Time.time;
            LandingPosition = mirrored ? mirrorPosition : body.position;
        }
        landingGrounded = grounded;
    }

    private void FixedUpdate()
    {
        TrackLanding();
        bool wantsJump = jumpRequested;
        jumpRequested = false;
        if (mirrored && !frozen && body != null)
        {
            if (!body.isKinematic) body.isKinematic = true;
            body.MovePosition(mirrorPosition);
            body.MoveRotation(mirrorRotation);
            return;
        }

        // How far the body really moved during the last physics step (footsteps). Measured here,
        // not per frame: the body only moves in physics steps, so a fast frame rate saw "no
        // movement" on most frames and the steps went silent.
        Vector3 bodyNow = body.position;
        Vector3 step = bodyNow - lastSoundPosition - carryVelocity * Time.fixedDeltaTime;
        measuredSpeed = frozen ? 0f : new Vector2(step.x, step.z).magnitude / Mathf.Max(0.0001f, Time.fixedDeltaTime);
        lastSoundPosition = bodyNow;

        if (frozen) return;

        if (body.position.y < fallResetY)
        {
            if (HoldFalls)
            {
                body.useGravity = false;   // set again by the next normal step
                if (!body.isKinematic) body.linearVelocity = Vector3.zero;
                if (fallReportedAt >= 0f && Time.unscaledTime - fallReportedAt < FallRetry) return;
                fallReportedAt = Time.unscaledTime;
                Fell?.Invoke();
                return;
            }
            ResetPosition();
            Fell?.Invoke();
            return;
        }

        staleContacts.Clear();
        foreach (Collider c in groundContacts.Keys)
            if (c == null || !c.enabled || !c.gameObject.activeInHierarchy) staleContacts.Add(c);
        foreach (Collider c in staleContacts) groundContacts.Remove(c);

        Vector2 input = CanControl
            ? Vector2.ClampMagnitude(inputRouter.ReadMove(), 1f)
            : Vector2.zero;

        Vector3 direction = climbCamera.PlanarRotation *
            new Vector3(input.x, 0f, input.y);

        Vector3 velocity = body.linearVelocity;
        velocity.x = direction.x * moveSpeed;
        velocity.z = direction.z * moveSpeed;

        bool grounded = IsGrounded;
        Vector3 groundNormal = GroundNormal;
        bool onSlope = grounded && groundNormal.y < 0.999f;

        // Ride moving platforms; the platform's speed is kept through a jump off it.
        if (grounded) carryVelocity = GroundMoverVelocity();
        velocity.x += carryVelocity.x;
        velocity.z += carryVelocity.z;

        float gravityScale = Mathf.Max(1f, gravityMultiplier);

        if (CanControl && wantsJump && grounded)
        {
            onSlope = false;
            float gravity = Mathf.Abs(Physics.gravity.y) * gravityScale;
            velocity.y = Mathf.Sqrt(2f * gravity * jumpHeight);
            jumpAwaitingLanding = true;

            // 점프 직전의 접촉 정보로 다시 점프하지 않도록 제거합니다.
            groundContacts.Clear();
            ignoreGroundUntil = Time.fixedTime + 0.1f;
        }

        if (onSlope)
        {
            // Walk along the slope surface at full speed and stay put when idle
            // (no sliding down, no bouncing off the slope).
            Vector3 planar = new Vector3(velocity.x, 0f, velocity.z);
            Vector3 along = Vector3.ProjectOnPlane(planar, groundNormal);
            if (along.sqrMagnitude > 0.0001f) along = along.normalized * planar.magnitude;
            velocity = along - groundNormal * 0.5f;
        }
        body.useGravity = onSlope ? false : defaultUseGravity;
        body.linearVelocity = velocity;

        // 기본 중력에 추가 중력을 더합니다(경사면 위에서는 미끄러지지 않도록 생략).
        if (!onSlope)
            body.AddForce(
                Physics.gravity * (gravityScale - 1f),
                ForceMode.Acceleration);

        if (direction.sqrMagnitude > 0.001f)
        {
            Quaternion desiredRotation =
                Quaternion.LookRotation(direction, Vector3.up);

            body.MoveRotation(Quaternion.RotateTowards(
                body.rotation,
                desiredRotation,
                turnSpeed * Time.fixedDeltaTime));
        }
    }

    private void OnCollisionEnter(Collision collision)
    {
        UpdateGroundContact(collision);
    }

    private void OnCollisionStay(Collision collision)
    {
        UpdateGroundContact(collision);
    }

    private void OnCollisionExit(Collision collision)
    {
        groundContacts.Remove(collision.collider);
    }

    private void UpdateGroundContact(Collision collision)
    {
        Collider other = collision.collider;
        groundContacts.Remove(other);

        if (!isActiveAndEnabled ||
            Time.fixedTime < ignoreGroundUntil)
            return;

        if (other.isTrigger)
            return;

        if ((groundMask.value & (1 << other.gameObject.layer)) == 0)
            return;

        if (other.attachedRigidbody == body)
            return;

        for (int i = 0; i < collision.contactCount; i++)
        {
            ContactPoint contact = collision.GetContact(i);

            // 아래쪽에서 받쳐 주는 표면만 바닥으로 인정합니다.
            if (contact.normal.y >= 0.65f &&
                contact.point.y < body.worldCenterOfMass.y)
            {
                groundContacts[other] = contact.normal;
                return;
            }
        }
    }

    // Back to the current respawn point (the last checkpoint, or the start).
    // Thrown straight up so the feet rise by about "height" metres (a spring). Sideways steering
    // in the air works as after a jump.
    public void Launch(float height)
    {
        if (body == null || frozen || body.isKinematic) return;
        float gravity = Mathf.Abs(Physics.gravity.y) * Mathf.Max(1f, gravityMultiplier);
        Vector3 v = body.linearVelocity;
        v.y = Mathf.Sqrt(2f * gravity * Mathf.Max(0f, height));
        body.linearVelocity = v;
        groundContacts.Clear();
        ignoreGroundUntil = Time.fixedTime + 0.15f;
        jumpAwaitingLanding = true;
        jumpRequested = false;
    }

    public void Respawn()
    {
        if (body != null) ResetPosition();
    }

    // The stage put the character down somewhere else (the end of a slide): the runner's PC is told
    // too. Not a respawn point.
    public void PutAt(Vector3 position, Quaternion rotation)
    {
        if (body == null) return;
        (Vector3 at, Quaternion facing) = (respawnPosition, respawnRotation);
        respawnPosition = position;
        respawnRotation = rotation;
        ResetPosition();
        respawnPosition = at;
        respawnRotation = facing;
    }

    // Back to the start of the stage (also forgets any checkpoint).
    public void RespawnAtStart()
    {
        ClearRespawnPoint();
        if (body != null) ResetPosition();
    }

    private void ResetPosition()
    {
        if (!body.isKinematic)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }
        frozenVelocity = Vector3.zero;
        carryVelocity = Vector3.zero;
        body.position = respawnPosition;
        body.rotation = respawnRotation;
        if (mirrored)
        {
            mirrorPosition = respawnPosition;
            mirrorRotation = respawnRotation;
            mirrorVelocity = Vector3.zero;
        }
        Teleported?.Invoke(respawnPosition, respawnRotation);

        groundContacts.Clear();
        jumpRequested = false;
        ignoreGroundUntil = Time.fixedTime + 0.1f;
        soundGrounded = true;
        jumpAwaitingLanding = false;
        landPending = false;
        airTime = 0f;
        soundSpeed = 0f;
        lastSoundPosition = respawnPosition;   // a teleport is not a run
    }

    // Steps while walking on the ground, a thud after a real fall or jump. The pace follows how
    // fast the player really moves (position change, so pushing into a wall is silent), feet
    // alternate a little in pitch, and no step lands on top of a landing thud. A scripted path
    // (the crypt run, a vine) uses the scripted speed; a frozen player (handoff pause) is silent.
    private void UpdateSounds(float dt)
    {
        if (body == null || dt <= 0f) return;
        float speed;
        bool grounded;
        if (ScriptedVelocity.HasValue)
        {
            Vector3 v = ScriptedVelocity.Value;
            speed = new Vector2(v.x, v.z).magnitude;
            grounded = ScriptedGrounded;
        }
        else
        {
            if (frozen || body.isKinematic) { soundSpeed = 0f; return; }
            speed = measuredSpeed;
            grounded = IsGrounded;
        }
        soundSpeed = Mathf.Lerp(soundSpeed, Mathf.Min(speed, moveSpeed * 2f), 1f - Mathf.Exp(-dt * 15f));
        // Start / stop with a little hysteresis so the pace does not reset on a slow frame.
        if (soundSpeed > 1.0f) walking = true;
        else if (soundSpeed < 0.5f) walking = false;

        if (grounded)
        {
            // A jump (or a trampoline launch) makes no sound at all, its landing neither (user
            // request 2026-11-30); only a real fall (walking off an edge) still thuds.
            if (jumpAwaitingLanding)
            {
                jumpAwaitingLanding = false;
                landedAt = Time.time;   // the first step right after it stays quiet too
            }
            else if (!soundGrounded && airTime > LandAfterAir)
            {
                if (!animationLandings || Time.time - animationLandedAt < LandWaitForAnimation)
                    PlayLand(airTime);   // no animation timing, or the pose already landed
                else
                {
                    landPending = true;
                    landPendingAir = airTime;
                    landPendingAt = Time.time;
                    landedAt = Time.time;   // no footstep before the thud
                }
            }
            // The animation never switched (scripted pose, missing state): do not lose the thud.
            if (landPending && Time.time - landPendingAt > LandWaitForAnimation) PlayLand(landPendingAir);
            airTime = 0f;
            // The run animation calls AnimationFootstep on each foot contact; then the steps
            // follow the feet and this timed pace is only the fallback (no events in the clip).
            if (walking && !animationSteps)
            {
                float interval = Mathf.Clamp(NaWaBaAudio.Stride / Mathf.Max(0.5f, soundSpeed), 0.26f, 0.6f);
                stepClock += dt;
                if (stepClock >= interval)
                {
                    stepClock = Mathf.Min(stepClock - interval, interval * 0.5f);
                    leftFoot = !leftFoot;
                    float loud = Mathf.Lerp(0.75f, 1f, Mathf.InverseLerp(1f, moveSpeed, soundSpeed));
                    PlayGroundFootstep(loud, leftFoot ? 0.95f : 1.05f);
                }
            }
            else
            {
                stepClock = 0.15f;   // the first step comes shortly after starting to walk
            }
        }
        else
        {
            airTime += dt;
        }
        soundGrounded = grounded;
    }

    private void PlayLand(float air)
    {
        landPending = false;
        NaWaBaAudio.Play(NaWaBaSfx.Land, Mathf.Clamp01(0.5f + air));
        stepClock = -0.2f;   // the landing is the step
        landedAt = Time.time;
    }

    // The character animation went from the jump / fall pose back to a ground pose
    // (ClimbCharacterAnimator): the landing thud plays now, on the visible landing.
    public void AnimationLanded()
    {
        animationLandings = true;
        animationLandedAt = Time.time;
        if (landPending && !(frozen && !ScriptedVelocity.HasValue)) PlayLand(landPendingAir);
    }

    private void PlayGroundFootstep(float volume, float pitch)
    {
        foreach (Collider surface in groundContacts.Keys)
        {
            if (surface != null && surface.transform.parent != null && surface.transform.parent.name == "Skybridge")
                return;
        }
        NaWaBaAudio.Footstep(volume, pitch);
    }

    // A foot of the run animation touches the ground (ClimbCharacterAnimator.OnFootstep).
    public void AnimationFootstep(int foot)
    {
        animationSteps = true;
        bool grounded = ScriptedVelocity.HasValue ? ScriptedGrounded : IsGrounded;
        if (!grounded || !walking || jumpAwaitingLanding || landPending || (frozen && !ScriptedVelocity.HasValue)) return;
        if (Time.time - landedAt < 0.15f) return;   // the landing thud is this step
        float loud = Mathf.Lerp(0.75f, 1f, Mathf.InverseLerp(1f, moveSpeed, soundSpeed));
        PlayGroundFootstep(loud, foot == 0 ? 0.95f : 1.05f);
    }

    private void OnDisable()
    {
        Frozen = false;
        InputLocked = false;
        jumpRequested = false;
        groundContacts.Clear();
        if (body != null) body.useGravity = defaultUseGravity;

        if (body != null && !body.isKinematic)
        {
            Vector3 velocity = body.linearVelocity;
            velocity.x = 0f;
            velocity.z = 0f;
            body.linearVelocity = velocity;
        }
    }
}
