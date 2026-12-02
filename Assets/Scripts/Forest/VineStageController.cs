using System.Collections.Generic;
using UnityEngine;

// Region 3 (숲, code region 2), game 2: the vine canyon. Off the boat at the dock below the
// rapids, the ruin is across the gorge; the bridge is gone and only vines hang from the branches.
//   · Jump at a vine: it catches you by itself.
//   · The swing goes by itself (2026-11-30, user choice); forward / back climbs up / down the
//     vine: high = short, quick swing, low = long, wide swing (the swing keeps its momentum).
//     Jump again lets go.
//     In the air the player can still steer a little.
//   · Land on the next vine or platform. A fall returns to the last checkpoint.
// The usual follow camera (behind the player). The course bends a few times; each vine swings
// along its own forward (towards the next landing).
// Course: practice vine -> rows of vines -> tree platforms in between -> the long leap.
// On the last landing the camera shows the closed stone door and the still water wheels once;
// the game is cleared in the safe courtyard at the ruin entrance.
// Control can change hands at any time (the swing / jump stops meanwhile and goes on after).
// Difficulty: how close a vine must be to catch you (vineGrabReach).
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
    [Tooltip("How hard the swing drives itself towards Swing Amplitude (rad/s²).")]
    [SerializeField, Min(0f)] private float pump = 1.7f;
    [Tooltip("The swing settles at this angle by itself (degrees).")]
    [SerializeField, Range(20f, 80f)] private float swingAmplitude = 62f;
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

    private enum Mode { Walking, Hanging, Flying, Reveal }

    private Mode mode = Mode.Walking;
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

    protected override string StageId => "vine";
    protected override string StageTitle => "숲 2 · 덩굴 협곡";
    protected override string ChapterSubtitle => "유적에 접근하기";
    protected override string ChapterStory => "급류 끝 선착장. 무너진 다리 대신 나무에 걸린 덩굴만 남아 있다.";
    protected override string ContinueCaption => "닫힌 석문과 멈춘 수로 장치 — 물을 다시 흐르게 해야 문이 열린다";
    protected override string IntroStatus => "CROSS THE CANYON!\n(SPACE: SKIP)";
    protected override string Hint => mode == Mode.Hanging
        ? "FORWARD / BACK: CLIMB UP / DOWN  ·  JUMP: LET GO (AT THE FRONT OF THE SWING)"
        : "JUMP AT A VINE TO CATCH IT  ·  FORWARD / BACK: CLIMB  ·  JUMP: LET GO";
    protected override bool HoldActor => mode != Mode.Walking;

    protected override string PlayingStatus =>
        mode == Mode.Reveal ? "THE RUIN..." : checkpointOrder > 0 ? Loc.F("CHECKPOINT {0}", checkpointOrder) : "VINE CANYON";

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
                if (!actor.IsGrounded) TryGrab(actorBody != null ? actorBody.linearVelocity : Vector3.zero);
                break;
            case Mode.Hanging:
                Swing(dt);
                break;
            case Mode.Flying:
                Fly(dt);
                break;
            case Mode.Reveal:
                return;
        }
        if (mode != Mode.Reveal && courseRoot != null && actor.transform.position.y < courseRoot.position.y - fallDepth)
            FallBack();
    }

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
        NaWaBaAudio.Play(NaWaBaSfx.Grab);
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
        return true;
    }

    private void Swing(float dt)
    {
        if (held == null) { StartFlying(Vector3.zero); return; }
        float theta = held.Angle;

        // Climb: forward = up (shorter), back = down. A shorter pendulum keeps its angular
        // momentum (L²ω), so climbing up speeds the swing up, like on a real swing.
        float climb = PlayerCanAct ? inputRouter.ReadMove().y : 0f;
        if (Mathf.Abs(climb) > 0.2f)
        {
            float shortest = Mathf.Min(highestGrip, held.Length), longest = held.Length - 0.15f;
            float next = Mathf.Clamp(holdLength - climb * climbSpeed * dt, shortest, Mathf.Max(shortest, longest));
            omega = Mathf.Clamp(omega * (holdLength * holdLength) / (next * next), -4f, 4f);
            holdLength = next;
            held.HoldAlong = holdLength;
        }

        // The swing drives itself towards swingAmplitude (pushes with the motion below it,
        // brakes above it); from rest it starts towards the vine's forward.
        float energy = 0.5f * (omega * holdLength) * (omega * holdLength) + gravity * holdLength * (1f - Mathf.Cos(theta));
        float amplitude = Mathf.Acos(Mathf.Clamp(1f - energy / (gravity * holdLength), -1f, 1f));
        float drive = Mathf.Clamp((swingAmplitude * Mathf.Deg2Rad - amplitude) * 4f, -1f, 1f);
        float direction = Mathf.Abs(omega) > 0.05f ? Mathf.Sign(omega) : 1f;
        float alpha = -(gravity / holdLength) * Mathf.Sin(theta) + pump * drive * direction;
        omega += alpha * dt;
        theta += omega * dt;
        float max = maxSwingAngle * Mathf.Deg2Rad;
        if (Mathf.Abs(theta) > max)
        {
            theta = Mathf.Sign(theta) * max;
            omega = 0f;
        }
        held.Angle = theta;
        PlaceOnVine();

        if (PlayerCanAct && inputRouter.ConsumeJump())
        {
            Vector3 tangent = held.Forward * Mathf.Cos(theta) + Vector3.up * Mathf.Sin(theta);
            Vector3 v = tangent * (omega * holdLength) + Vector3.up * releaseBoost;
            held.CooldownUntil = Time.time + regrabDelay;
            released = held;
            NaWaBaAudio.Play(NaWaBaSfx.Release);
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
        Vector3 wish = WishDirection();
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
        if (phase != Phase.Playing || mode != Mode.Walking || checkpoint.Order <= checkpointOrder) return false;
        checkpointOrder = checkpoint.Order;
        actor.SetRespawnPoint(checkpoint.RespawnPosition, checkpoint.transform.rotation);
        Show(Loc.F("CHECKPOINT {0}", checkpointOrder));
        NaWaBaAudio.Play(NaWaBaSfx.Checkpoint);
        RunRecord.Player player = RunRecord.Current(gateway);
        Report("checkpoint", $"{player.Name} 체크포인트 {checkpointOrder} 도착!");
        return true;
    }

    // Called by VineTrigger.
    public void OnTrigger(VineTrigger trigger)
    {
        if (phase != Phase.Playing || mode != Mode.Walking || handoff.Paused) return;
        if (trigger.Type == VineTrigger.Kind.Reveal)
        {
            if (revealed) return;
            revealed = true;
            actor.SetRespawnPoint(actor.transform.position, Quaternion.LookRotation(Facing));
            StageOutroShot shot = StageOutroShot.For(followCamera);
            if (shot == null || trigger.LookAt == null || trigger.ViewFrom == null) return;
            mode = Mode.Reveal;
            Report("checkpoint", $"{RunRecord.Current(gateway).Name} 협곡을 건넜다! 유적의 석문이 보인다");
            shot.Play(trigger.ViewFrom.position, trigger.LookAt.position, 1.6f, 2.4f, followCamera, true, true, () =>
            {
                if (mode == Mode.Reveal) mode = Mode.Walking;
                Show("TO THE RUIN COURTYARD!");
            });
            return;
        }
        Clear();
    }

    protected override void OnClearOutro()
    {
        // Ahead of the player, slowly up: the courtyard and the closed door the next game starts at.
        if (followCamera == null || introGoal == null) return;
        StageOutroShot shot = StageOutroShot.For(followCamera);
        Vector3 eye = actor.transform.position - Facing * 4f + Vector3.up * 5f;
        shot.Play(eye, introGoal.position + Vector3.up * 3f, 2.2f, nextStageDelay, followCamera, false, false, null);
    }
}
