using System.Collections.Generic;
using UnityEngine;

// Region 3 (숲, code region 2), game 2: the vine canyon. Off the boat at the dock below the
// rapids, the ruin is across the gorge; the bridge is gone and only vines hang from the branches.
//   · Jump at a vine: it catches you by itself.
//   · Hanging (user request 2026-12-02, replaces the self-driven swing of 2026-11-30):
//     W / S (forward / back) push the swing forward / back - hold one way, or swing it up by
//     pressing in rhythm; A / D (left / right) climb up / down the vine: high = short, quick
//     swing, low = long, wide swing (the swing keeps its momentum). Jump again lets go.
//     In the air the player can still steer a little.
//   · Land on the next vine or platform. A fall returns to the last checkpoint.
// The usual follow camera (behind the player). The course bends a few times; each vine swings
// along its own forward (towards the next landing).
// Course: practice vine -> rows of vines -> tree platforms in between -> the long leap.
// On the last landing the camera shows the closed stone door and the still water wheels once;
// the game is cleared in the safe courtyard at the ruin entrance.
// Control can change hands at any time (the swing / jump stops meanwhile and goes on after).
// Difficulty: how close a vine must be to catch you (vineGrabReach).
// A game player as the runner (2026-12-18, guest play: "slow to respond on the vines"): their PC
// catches, swings, lets go and flies itself (ClientUpdate, VineRunnerDriver - no round trip on the
// keys, like the river boat) and reports it (ReportFromRunner); the host's character follows the
// reported pose, the host shows the rope and keeps checkpoints, falls and the clear. If their turn
// ends mid-swing the host carries on from the last report.
[DefaultExecutionOrder(-100)]
public class VineStageController : ForestStageBase
{
    [Header("Course (set by the builder)")]
    [Tooltip("Course root (falling this far below it = fallen).")]
    [SerializeField] private Transform courseRoot;
    [SerializeField] private Transform introGoal;

    [Header("Vines")]
    [SerializeField, Range(0.5f, 2.5f)] private float grabReach = 1.15f;
    [SerializeField, Min(1f)] private float gravity = 18f;
    [Tooltip("W / S push along the swing (m/s² at the hands): forward / back.")]
    [SerializeField, Min(0f)] private float swingPush = 8f;
    [Tooltip("With no W / S the swing slowly dies down (1/s).")]
    [SerializeField, Min(0f)] private float swingDamping = 0.12f;
    [Tooltip("Climbing up / down the vine (m/s).")]
    [SerializeField, Min(0.2f)] private float climbSpeed = 1.8f;
    [Tooltip("Highest grip below the branch (m).")]
    [SerializeField, Min(0.5f)] private float highestGrip = 1.3f;
    [SerializeField, Range(30f, 85f)] private float maxSwingAngle = 75f;
    [Tooltip("Extra upward speed when letting go (m/s).")]
    [SerializeField, Min(0f)] private float releaseBoost = 1.5f;
    [Tooltip("Steering in the air after letting go (m/s²); sideways speed is kept under airSideLimit.")]
    [SerializeField, Min(0f)] private float airControl = 3f;
    [SerializeField, Min(0f)] private float airSideLimit = 3f;
    [SerializeField, Min(0f)] private float regrabDelay = 0.45f;
    [Tooltip("Below the course root by this much = fallen.")]
    [SerializeField] private float fallDepth = 7f;

    private enum Mode { Walking, Hanging, Flying }

    private Mode mode = Mode.Walking;
    // Catching / letting go of a vine: three takes each (2026-12-16 user files), a random one but
    // never the same twice in a row. Game players' PCs: VineVisualSync.
    private static readonly string[] GrabSounds = { "Vine_Grab", "Vine_Grab_02", "Vine_Grab_03" };
    private static readonly string[] ReleaseSounds = { "Vine_Release", "Vine_Release_02", "Vine_Release_03" };
    private static int lastGrab = -1, lastRelease = -1;
    private const float SoundVolume = 0.4f;   // half of the default 0.8 (2026-12-16 user)

    internal static void PlayGrabSound() => NaWaBaAudio.PlayFile(GrabSounds[Pick(GrabSounds.Length, ref lastGrab)], null, SoundVolume);
    internal static void PlayReleaseSound() => NaWaBaAudio.PlayFile(ReleaseSounds[Pick(ReleaseSounds.Length, ref lastRelease)], null, SoundVolume);

    private static int Pick(int count, ref int last)
    {
        int i = Random.Range(0, count);
        if (i == last && count > 1) i = (i + Random.Range(1, count)) % count;
        last = i;
        return i;
    }

    private readonly List<VineRope> vines = new List<VineRope>();
    private VineRope held;
    // The vine just let go of: not caught again until the player lands or catches another one.
    // (Letting go near the end of a swing barely moves the player, who then fell along the same
    // vine and was caught again as soon as regrabDelay ran out: "jump does not let go".)
    private VineRope released;
    private float holdLength, omega;
    private Vector3 flyVelocity;
    private float handHeight = 1.6f, footOffset, bodyRadius = 0.3f;
    private int checkpointOrder;
    private bool revealed;
    private RigidbodyInterpolation savedInterpolation;
    private const int GroundMask = 1 << 6;

    // Whose keys move the swing: the host's input (this controller running) or, on a game
    // player's PC, the keys handed in by ClientUpdate.
    private bool clientMode;
    private Vector2 clientMove;
    private bool clientJump;

    // Host: the runner PC's last vine report (while the character follows a game player's PC).
    private GameVineState runnerVine = new GameVineState();
    private VineRope runnerRope;
    private bool wasMirrored;

    protected override string StageId => "vine";
    protected override string StageTitle => "숲 2 · 덩굴 협곡";
    protected override string ChapterSubtitle => "덩굴이 걸린 협곡";
    protected override string ChapterStory => "급류 끝 선착장. 무너진 다리 대신 나무에 걸린 덩굴만 남아 있다.";
    protected override string ContinueCaption => "닫힌 석문과 멈춘 물레 — 마른 수로가 뻗어 있다";
    private const string HangingHint = "W / S: SWING FORWARD / BACK  ·  A / D: CLIMB UP / DOWN  ·  JUMP: LET GO (AT THE FRONT)";
    private const string WalkingHint = "JUMP AT A VINE: CATCH  ·  W / S: SWING  ·  A / D: CLIMB  ·  JUMP: LET GO";
    protected override string Hint => mode == Mode.Hanging ? HangingHint : WalkingHint;
    protected override bool CountingPlay => true;
    protected override bool HoldActor => mode != Mode.Walking;
    // Checkpoints and the clear count on foot (a game player's flight passes through them).
    private bool RunnerOnFoot => !actor.Mirrored || runnerVine.mode == 0;

    protected override string PlayingStatus =>
        checkpointOrder > 0 ? Loc.F("CHECKPOINT {0}", checkpointOrder) : "VINE CANYON";

    private Vector3 Facing
    {
        get
        {
            Vector3 f = actor.transform.forward;
            f.y = 0f;
            return f.sqrMagnitude > 0.0001f ? f.normalized : Vector3.forward;
        }
    }

    protected override void ApplyDifficulty(NaWaBaDifficulty difficulty) => grabReach = difficulty.VineGrabReach;

    protected override bool Setup()
    {
        vines.AddRange(AllInScene<VineRope>());
        if (vines.Count == 0 || courseRoot == null)
        {
            Debug.LogError("VineStageController: 덩굴이 없습니다. 'NaWaBa > 숲 덩굴 협곡 만들기 (Stage_Vine)'를 실행하세요.", this);
            return false;
        }
        // Hands = top of the player's collider, feet = bottom (the vine holds the hands).
        Collider body = actor.GetComponent<Collider>();
        if (body != null)
        {
            Bounds b = body.bounds;
            handHeight = b.max.y - actor.transform.position.y;
            footOffset = actor.transform.position.y - b.min.y;
            bodyRadius = Mathf.Max(0.15f, Mathf.Min(b.extents.x, b.extents.z) * 0.9f);
            VineRope.BodyHeight = Mathf.Max(0.5f, b.size.y);
            VineRope.BodyRadius = bodyRadius;
        }
        Debug.Log($"[Vine] {vines.Count} vines, grab reach {grabReach:0.00} m", this);
        return true;
    }

    protected override void OnStageEnabled()
    {
        mode = Mode.Walking;
        held = null;
        released = null;
        checkpointOrder = 0;
        revealed = false;
        if (actorBody != null)
        {
            savedInterpolation = actorBody.interpolation;
            actorBody.interpolation = RigidbodyInterpolation.None;
        }
    }

    protected override void OnStageDisabled()
    {
        foreach (VineRope v in vines) if (v != null) { v.Held = false; v.Frozen = false; }
        if (actor != null)
        {
            actor.ScriptedVelocity = null;
            actor.ScriptedGrounded = true;
            actor.JumpInputTakenByStage = false;
        }
        if (actorBody != null) actorBody.interpolation = savedInterpolation;
    }

    // Dock -> vines -> the ruin, shown from the goal back to the player.
    protected override List<Vector3> IntroRoute()
    {
        var route = new List<Vector3>();
        if (introGoal != null) route.Add(introGoal.position);
        for (int i = vines.Count - 1; i >= 0; i -= 2)
            route.Add(vines[i].PointAt(vines[i].Length, 0f));
        route.Add(actor.transform.position);
        return route;
    }

    protected override void OnPausedChanged(bool paused)
    {
        foreach (VineRope v in vines) if (v != null) v.Frozen = paused;
    }

    // ---------- play ----------

    protected override void Tick(float dt)
    {
        // While hanging only this controller reads the jump (letting go), for web players too.
        actor.JumpInputTakenByStage = mode == Mode.Hanging;
        switch (mode)
        {
            case Mode.Walking:
                released = null;
                actor.ScriptedVelocity = null;
                // A game player's PC catches the vines itself (ReportFromRunner).
                if (!actor.Mirrored && !actor.IsGrounded) TryGrab(actorBody != null ? actorBody.linearVelocity : Vector3.zero);
                break;
            case Mode.Hanging:
                Swing(dt);
                break;
            case Mode.Flying:
                Fly(dt);
                break;
        }
        if (courseRoot != null && actor.transform.position.y < courseRoot.position.y - fallDepth)
            FallBack();
    }

    // ---------- input (this controller's or a game player's PC's) ----------

    private Vector2 MoveNow() =>
        clientMode ? clientMove : PlayerCanAct ? inputRouter.ReadMove() : Vector2.zero;

    private bool TakeJump()
    {
        if (!clientMode) return PlayerCanAct && inputRouter.ConsumeJump();
        bool jump = clientJump;
        clientJump = false;
        return jump;
    }

    private Vector3 WishNow()
    {
        if (!clientMode) return WishDirection();
        if (followCamera == null) return Vector3.zero;
        Vector2 move = Vector2.ClampMagnitude(clientMove, 1f);
        return followCamera.PlanarRotation * new Vector3(move.x, 0f, move.y);
    }

    // ---------- the host: a game player's PC swings ----------

    protected override void Update()
    {
        if (actor != null && Initialized)
        {
            bool mirrored = actor.Mirrored;
            if (mirrored && !wasMirrored) ForgetRunner();
            else if (!mirrored && wasMirrored) CarryOnFromRunner();
            wasMirrored = mirrored;
        }
        base.Update();
    }

    // The runner's PC: where it is on the vines (host only, while the character follows it).
    public void ReportFromRunner(GameVineState v)
    {
        if (!Initialized || !enabled || v == null || !actor.Mirrored || mode != Mode.Walking) return;
        if (v.mode < 0 || v.mode > 2 || v.vine < -1 || v.vine >= vines.Count || v.released < -1 || v.released >= vines.Count ||
            !Finite(v.angle) || !Finite(v.hold) || !Finite(v.omega) || !Finite(v.vx) || !Finite(v.vy) || !Finite(v.vz)) return;
        VineRope rope = v.mode == 1 && v.vine >= 0 ? vines[v.vine] : null;
        if (rope != runnerRope)
        {
            if (runnerRope != null)
            {
                runnerRope.Held = false;
                runnerRope.StopRemote();
                if (rope == null && v.mode == 2) PlayReleaseSound();
            }
            if (rope != null) PlayGrabSound();
            runnerRope = rope;
        }
        float max = maxSwingAngle * Mathf.Deg2Rad;
        runnerVine = new GameVineState {
            mode = v.mode, vine = rope != null ? v.vine : -1, released = v.released,
            angle = Mathf.Clamp(v.angle, -max, max),
            hold = rope != null ? Mathf.Clamp(v.hold, Mathf.Min(highestGrip, rope.Length), rope.Length) : 0f,
            omega = Mathf.Clamp(v.omega, -4f, 4f),
            vx = Mathf.Clamp(v.vx, -40f, 40f), vy = Mathf.Clamp(v.vy, -40f, 40f), vz = Mathf.Clamp(v.vz, -40f, 40f)
        };
        if (rope != null)
        {
            rope.Held = true;
            rope.ShowRemote(runnerVine.angle, runnerVine.hold);   // glides between reports
        }
    }

    private void ForgetRunner()
    {
        if (runnerRope != null)
        {
            runnerRope.Held = false;
            runnerRope.StopRemote();
        }
        runnerRope = null;
        runnerVine = new GameVineState();
    }

    // The game player's turn ended (handed on, taken back, left) while they swung or flew: the
    // host goes on from their last report instead of dropping the character.
    private void CarryOnFromRunner()
    {
        GameVineState v = runnerVine;
        VineRope rope = runnerRope;
        ForgetRunner();
        if (mode != Mode.Walking) return;
        if (v.mode == 1 && rope != null)
        {
            held = rope;
            released = null;
            held.Held = true;
            holdLength = v.hold;
            held.HoldAlong = holdLength;
            held.Angle = v.angle;
            omega = v.omega;
            mode = Mode.Hanging;
            actor.Frozen = true;
            PlaceOnVine();
        }
        else if (v.mode == 2)
        {
            released = v.released >= 0 ? vines[v.released] : null;
            StartFlying(new Vector3(v.vx, v.vy, v.vz));
        }
    }

    // ---------- a game player's PC (the controller itself is off there: VineRunnerDriver) ----------

    public void ClientBegin()
    {
        if (actorBody != null)
        {
            savedInterpolation = actorBody.interpolation;
            actorBody.interpolation = RigidbodyInterpolation.None;
        }
    }

    public void ClientEnd()
    {
        ClientStop();
        if (actorBody != null) actorBody.interpolation = savedInterpolation;
    }

    // Each frame. myTurn: this PC plays now; hostMoves: the host moves the character meanwhile
    // (a pause, or a swing begun before the turn) - the local swing waits.
    public void ClientUpdate(float dt, bool myTurn, bool hostMoves, Vector2 move, bool jump)
    {
        if (!Initialized || actor == null) return;
        if (!myTurn)
        {
            if (clientMode) ClientStop();
            return;
        }
        if (!clientMode)
        {
            clientMode = true;
            mode = Mode.Walking;
            held = null;
            released = null;
        }
        bool local = !hostMoves;
        if (local && !VineRope.LocalDriven)
            foreach (VineRope v in vines) if (v != null && v != held) v.Held = false;   // the host's held vine
        VineRope.LocalDriven = local;
        if (!local) return;
        clientMove = move;
        clientJump = jump;
        actor.JumpInputTakenByStage = mode == Mode.Hanging;
        switch (mode)
        {
            case Mode.Walking:
                released = null;
                if (actor.Frozen) break;
                actor.ScriptedVelocity = null;
                if (!actor.IsGrounded) TryGrab(actorBody != null ? actorBody.linearVelocity : Vector3.zero);
                break;
            case Mode.Hanging:
                actor.Frozen = true;
                Swing(dt);
                break;
            case Mode.Flying:
                actor.Frozen = true;
                Fly(dt);
                break;
        }
        clientJump = false;
        // Far below: stop flying here; the host sees the fall and sends the character back.
        if (mode != Mode.Walking && courseRoot != null && actor.transform.position.y < courseRoot.position.y - fallDepth)
            ClientDrop();
    }

    // The host moves the local character: a respawn (far) drops the swing; the end of a pause
    // (the same place) keeps it.
    public void ClientTeleporting(Vector3 to)
    {
        if (!clientMode || mode == Mode.Walking || actor == null) return;
        if (Vector3.Distance(actor.transform.position, to) > 3f) ClientDrop();
    }

    // What goes to the host with the keys (null when this PC does not swing now).
    public GameVineState RunnerVine
    {
        get
        {
            if (!clientMode || !VineRope.LocalDriven) return null;
            return new GameVineState {
                mode = mode == Mode.Hanging ? 1 : mode == Mode.Flying ? 2 : 0,
                vine = mode == Mode.Hanging && held != null ? vines.IndexOf(held) : -1,
                released = released != null ? vines.IndexOf(released) : -1,
                angle = held != null ? held.Angle : 0f, hold = holdLength, omega = omega,
                vx = flyVelocity.x, vy = flyVelocity.y, vz = flyVelocity.z
            };
        }
    }

    private void ClientDrop(bool resumeWalking = true)
    {
        if (held != null) held.Held = false;
        held = null;
        released = null;
        mode = Mode.Walking;
        actor.ScriptedVelocity = null;
        actor.ScriptedGrounded = true;
        actor.JumpInputTakenByStage = false;
        // GameStageClient already froze the hidden spectator body when the turn ended.
        if (resumeWalking) actor.Frozen = false;
    }

    private void ClientStop()
    {
        if (actor != null && mode != Mode.Walking) ClientDrop(false);
        if (actor != null) actor.JumpInputTakenByStage = false;
        clientMode = false;
        VineRope.LocalDriven = false;
    }

    private static bool Finite(float f) => !float.IsNaN(f) && !float.IsInfinity(f);

    private Vector3 Hands => actor.transform.position + Vector3.up * handHeight;

    private bool TryGrab(Vector3 velocity)
    {
        VineRope best = null;
        float bestDistance = grabReach, bestAlong = 0f;
        foreach (VineRope v in vines)
        {
            if (v == null || v == held || v == released || Time.time < v.CooldownUntil) continue;
            float d = v.DistanceTo(Hands, out float along);
            if (d < bestDistance) { best = v; bestDistance = d; bestAlong = along; }
        }
        if (best == null) return false;

        held = best;
        released = null;
        held.Held = true;
        holdLength = Mathf.Clamp(bestAlong, Mathf.Min(highestGrip, best.Length), best.Length);
        held.HoldAlong = holdLength;
        Vector3 rel = Hands - held.Anchor;
        float z = Vector3.Dot(rel, held.Forward), y = Vector3.Dot(rel, Vector3.up);
        float theta = Mathf.Clamp(Mathf.Atan2(z, -y), -maxSwingAngle * Mathf.Deg2Rad, maxSwingAngle * Mathf.Deg2Rad);
        held.Angle = theta;
        Vector3 tangent = held.Forward * Mathf.Cos(theta) + Vector3.up * Mathf.Sin(theta);
        omega = Mathf.Clamp(Vector3.Dot(velocity, tangent) / holdLength, -3f, 3f);
        mode = Mode.Hanging;
        actor.Frozen = true;
        actor.JumpInputTakenByStage = true;
        PlaceOnVine();
        PlayGrabSound();
        return true;
    }

    private void Swing(float dt)
    {
        if (held == null) { StartFlying(Vector3.zero); return; }
        float theta = held.Angle;

        // A / D (left / right): climb up (shorter) / down. A shorter pendulum keeps its angular
        // momentum (L²ω), so climbing up speeds the swing up, like on a real swing.
        Vector2 move = MoveNow();
        float climb = -move.x;
        if (Mathf.Abs(climb) > 0.2f)
        {
            float shortest = Mathf.Min(highestGrip, held.Length), longest = held.Length - 0.15f;
            float next = Mathf.Clamp(holdLength - climb * climbSpeed * dt, shortest, Mathf.Max(shortest, longest));
            omega = Mathf.Clamp(omega * (holdLength * holdLength) / (next * next), -4f, 4f);
            holdLength = next;
            held.HoldAlong = holdLength;
        }

        // W / S push the swing forward (+, the vine's forward) / back; let go, it slowly dies down.
        float push = Mathf.Clamp(move.y, -1f, 1f);
        float alpha = -(gravity / holdLength) * Mathf.Sin(theta) + swingPush * push / holdLength;
        omega += alpha * dt;
        if (Mathf.Abs(push) < 0.2f) omega *= Mathf.Exp(-swingDamping * dt);
        theta += omega * dt;
        float max = maxSwingAngle * Mathf.Deg2Rad;
        if (Mathf.Abs(theta) > max)
        {
            theta = Mathf.Sign(theta) * max;
            omega = 0f;
        }
        held.Angle = theta;
        PlaceOnVine();

        if (TakeJump())
        {
            Vector3 tangent = held.Forward * Mathf.Cos(theta) + Vector3.up * Mathf.Sin(theta);
            Vector3 v = tangent * (omega * holdLength) + Vector3.up * releaseBoost;
            held.CooldownUntil = Time.time + regrabDelay;
            released = held;
            PlayReleaseSound();
            StartFlying(v);
        }
    }

    private void PlaceOnVine()
    {
        Vector3 hands = held.PointAt(holdLength, held.Angle);
        Vector3 at = hands - Vector3.up * handHeight;
        Vector3 facing = held.Forward;
        Quaternion rotation = Quaternion.LookRotation(facing, Vector3.up);
        actor.transform.SetPositionAndRotation(at, rotation);
        if (actorBody != null)
        {
            actorBody.position = at;
            actorBody.rotation = rotation;
        }
        Vector3 tangent = held.Forward * Mathf.Cos(held.Angle) + Vector3.up * Mathf.Sin(held.Angle);
        actor.ScriptedVelocity = tangent * (omega * holdLength);
        actor.ScriptedGrounded = false;
    }

    private void StartFlying(Vector3 velocity)
    {
        if (held != null) held.Held = false;
        held = null;
        flyVelocity = velocity;
        mode = Mode.Flying;
        actor.Frozen = true;
    }

    private void Fly(float dt)
    {
        // Steering: along the flight it can brake or add a little, sideways only up to a limit.
        Vector3 wish = WishNow();
        Vector3 planar = new Vector3(flyVelocity.x, 0f, flyVelocity.z);
        Vector3 along = planar.sqrMagnitude > 0.01f ? planar.normalized : Facing;
        Vector3 side = Vector3.Cross(Vector3.up, along);
        float wishAlong = Vector3.Dot(wish, along), wishSide = Vector3.Dot(wish, side);
        float speedAlong = Vector3.Dot(flyVelocity, along), speedSide = Vector3.Dot(flyVelocity, side);
        if (speedAlong < 9f || wishAlong < 0f) flyVelocity += along * (wishAlong * airControl * dt);
        if (Mathf.Abs(speedSide) < airSideLimit || Mathf.Sign(wishSide) != Mathf.Sign(speedSide))
            flyVelocity += side * (wishSide * airControl * dt);
        flyVelocity += Vector3.down * (gravity * dt);

        Vector3 move = flyVelocity * dt;
        Vector3 feetSphere = actor.transform.position + Vector3.up * (bodyRadius - footOffset + 0.05f);
        if (move.sqrMagnitude > 0.000001f &&
            Physics.SphereCast(feetSphere, bodyRadius, move.normalized, out RaycastHit hit, move.magnitude,
                GroundMask, QueryTriggerInteraction.Ignore))
        {
            if (hit.normal.y > 0.6f && flyVelocity.y <= 0.5f)
            {
                Vector3 landed = actor.transform.position + move.normalized * Mathf.Max(0f, hit.distance - 0.02f);
                Land(landed);
                return;
            }
            // A wall: lose the speed into it and keep falling.
            Vector3 n = hit.normal;
            n.y = 0f;
            if (n.sqrMagnitude > 0.0001f)
            {
                n.Normalize();
                float into = Vector3.Dot(flyVelocity, n);
                if (into < 0f) flyVelocity -= n * into;
            }
            move = flyVelocity * dt;
        }

        Vector3 at = actor.transform.position + move;
        planar = new Vector3(flyVelocity.x, 0f, flyVelocity.z);
        Quaternion rotation = planar.sqrMagnitude > 0.01f ? Quaternion.LookRotation(planar, Vector3.up) : actor.transform.rotation;
        actor.transform.SetPositionAndRotation(at, rotation);
        if (actorBody != null)
        {
            actorBody.position = at;
            actorBody.rotation = rotation;
        }
        actor.ScriptedVelocity = flyVelocity;
        actor.ScriptedGrounded = false;
        TryGrab(flyVelocity);
    }

    private void Land(Vector3 at)
    {
        actor.transform.position = at;
        if (actorBody != null) actorBody.position = at;
        mode = Mode.Walking;
        actor.ScriptedVelocity = null;
        actor.ScriptedGrounded = true;
        actor.Frozen = false;
        if (actorBody != null && !actorBody.isKinematic) actorBody.linearVelocity = Vector3.zero;
    }

    private void FallBack()
    {
        ForgetRunner();
        if (held != null) held.Held = false;
        held = null;
        mode = Mode.Walking;
        actor.ScriptedVelocity = null;
        actor.ScriptedGrounded = true;
        actor.Frozen = false;
        actor.Respawn();
        NoteFall();
        Show(checkpointOrder > 0 ? "FELL! BACK TO THE CHECKPOINT" : "FELL! BACK TO THE DOCK");
    }

    protected override void OnFell()
    {
        // The actor's own fall reset (very low maps) lands here too.
        if (held != null) held.Held = false;
        held = null;
        mode = Mode.Walking;
    }

    // Called by VineCheckpoint.
    public bool ReachCheckpoint(VineCheckpoint checkpoint)
    {
        if (phase != Phase.Playing || mode != Mode.Walking || !RunnerOnFoot || checkpoint.Order <= checkpointOrder) return false;
        checkpointOrder = checkpoint.Order;
        actor.SetRespawnPoint(checkpoint.RespawnPosition, checkpoint.transform.rotation);
        LearnHint(HangingHint);
        LearnHint(WalkingHint);
        Show(Loc.F("CHECKPOINT {0}", checkpointOrder));
        StageSound.Play(NaWaBaSfx.Checkpoint);
        RunRecord.Player player = RunRecord.Current(gateway);
        Report("checkpoint", $"{player.Name} 체크포인트 {checkpointOrder} 도착!");
        return true;
    }

    // Called by VineTrigger.
    public void OnTrigger(VineTrigger trigger)
    {
        if (phase != Phase.Playing || mode != Mode.Walking || !RunnerOnFoot || handoff.Paused) return;
        if (trigger.Type == VineTrigger.Kind.Reveal)
        {
            if (revealed) return;
            revealed = true;
            actor.SetRespawnPoint(actor.transform.position, Quaternion.LookRotation(Facing));
            Report("checkpoint", $"{RunRecord.Current(gateway).Name} 협곡을 건넜다! 유적의 석문이 보인다");
            return;
        }
        Clear();
    }

}
