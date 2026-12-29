using System.Collections.Generic;
using UnityEngine;

// The last space game follows the plotted signal from the EVA airlock to the cargo dome.
// Decided with the user (2026-12-08), kept apart from the vine canyon: no gravity - a push flies in a
// straight line until a single thruster burn. Turning the view picks the handhold (the nearest one in that
// direction, shown with a line of dots and a ring); jump starts the push (the power swings up and
// down on the dots), jump again lets go. Too hard and the hands slip off the handhold; a spinning
// panel or an antenna in the way knocks the walker off. Either way the safety line pulls them back
// to the handhold they left (no fall, only time). Air runs down all the time and is refilled at the
// airlock lights (checkpoints); out of air = back to the last one.
// The host moves the walker (runner_state free = false); the dots, ring and safety line show on every
// PC (SpacewalkLook, SpacewalkVisualSync). Control can change hands at any time.
// Difficulty: air per stretch (spaceOxygen Easy 81 / Normal 63 / Hard 45 s) and the
// fastest catch (spaceCatchSpeed 8.5 / 7.5 / 6.5 m/s).
[DefaultExecutionOrder(-100)]
public class SpacewalkStageController : ForestStageBase
{
    [Header("Map (set by the builder)")]
    [SerializeField] private SpaceHandhold[] holds = new SpaceHandhold[0];
    [SerializeField] private SpacewalkLook look;

    [SerializeField] private TreasureChestFx cargo;
    private SceneSound chargeSound;
    private float recoveryLeft = -1f;
    private string recoveryNote;
    protected override TreasureChestFx ReturnTreasure => cargo;

    [Header("Push")]
    [SerializeField] private float reach = 13f;
    [SerializeField] private float aimCone = 70f;
    [SerializeField] private float minPush = 2.5f;
    [SerializeField] private float maxPush = 10f;
    [Tooltip("Seconds for the power to rise from none to full (then it falls back).")]
    [SerializeField, Min(0.3f)] private float chargeRise = 1.1f;
    [SerializeField] private float reelSpeed = 7f;
    [SerializeField] private float bodyRadius = 0.45f;

    [Header("Rules")]
    [SerializeField, Range(20f, 200f)] private float oxygen = 63f;
    [SerializeField, Range(3f, 12f)] private float catchSpeed = 7.5f;

    private enum Mode { Holding, Charging, Flying, Slipping, Reeling }

    private Mode mode = Mode.Holding;
    private int at, target = -1, checkpointHold;
    private float chargeT, speed, air, slipLeft;
    private enum Burn { Ready, Braking, Diverted }
    private Burn burn;
    private float launchSpeed, brakeTime;
    private int divertTarget = -1;
    // Timing window width is proportional to the square of the allowed touchdown speed.
    private float LandingSpeed => 0.72f * Mathf.Min(catchSpeed, launchSpeed * 0.8f);
    private float BrakeWindowEnd => brakeTime * 0.5f;
    private float BrakeWindowStart => BrakeWindowEnd * (1f - Mathf.Pow(LandingSpeed / launchSpeed, 2f));
    private Vector3 position, direction;
    private int slips, knocks;
    private Transform launchHatch;
    private GameObject aperture;
    private Vector3 lidClosed;
    private bool emerging;
    private float arrivalTime;
    private const float ArrivalDuration = 4.2f;
    internal float HatchOpen { get; private set; }

    private Transform LaunchHatch()
    {
        if (launchHatch == null && holds.Length > 0 && holds[0] != null)
        {
            launchHatch = holds[0].transform.parent.parent.Find("Airlock Hatch");
            if (launchHatch != null) lidClosed = launchHatch.localPosition;
        }
        return launchHatch;
    }

    internal void ShowLaunchHatch(float open, bool audible = true)
    {
        if (LaunchHatch() == null) return;
        if (open > 0f && aperture == null)
        {
            aperture = Instantiate(launchHatch.gameObject, launchHatch.parent);
            aperture.name = "EVA Hatch Interior";
            aperture.transform.localPosition = lidClosed - Vector3.up * 0.015f;
            var shade = new MaterialPropertyBlock();
            shade.SetColor("_BaseColor", new Color(0.018f, 0.024f, 0.035f));
            aperture.GetComponent<Renderer>().SetPropertyBlock(shade);
        }
        if (audible && HatchOpen == 1f && open < 1f) NaWaBaAudio.PlaySpaceDoor(false, launchHatch.parent.TransformPoint(lidClosed));
        HatchOpen = Mathf.Clamp01(open);
        launchHatch.localPosition = lidClosed + new Vector3(1.8f, 0.12f, 0f) * HatchOpen;
    }

    protected override string StageId => "spacewalk";
    protected override string StageTitle => "우주 4 · 우주 유영";
    protected override string Controls => "move,jump,look";
    protected override string ChapterSubtitle => "정거장 바깥벽";
    protected override string ChapterStory => "정거장 옆구리의 창마다 푸른빛이 어른거린다. 선체 끝에서 소행성 띠가 휘어지고, 바위 너머로 화물 돔의 쌍등이 빛난다.";
    protected override string ContinueCaption => "";
    protected override string RegionClearText => "화물 돔에서 우주의 보물을 회수했다!";
    private const string FlyingHint = "JUMP: BRAKE  ·  LEFT/RIGHT + JUMP: DIVERT TO MARKED HOLD";
    private const string HoldingHint = "TURN THE VIEW: PICK A HANDHOLD  ·  JUMP: START THE PUSH  ·  JUMP AGAIN: LET GO";
    protected override string Hint => recoveryLeft >= 0f ? "" : mode == Mode.Flying ? FlyingHint : HoldingHint;
    protected override bool CountingPlay => !emerging && recoveryLeft < 0f && mode != Mode.Reeling && mode != Mode.Slipping;
    protected override bool HoldActor => true;

    private float Power => Mathf.PingPong(chargeT / chargeRise, 1f);
    private float PushSpeed => Mathf.Lerp(minPush, maxPush, Power);

    protected override string PlayingStatus => recoveryLeft >= 0f ? Loc.T("CARGO RECOVERED") : emerging ? Loc.T("EVA · EXITING THE AIRLOCK")
        : Loc.F("AIR {0}%", Mathf.CeilToInt(100f * air / oxygen));

    protected override void DrawGameGUI() => look?.DrawPushGauge();

    protected override void ApplyDifficulty(NaWaBaDifficulty difficulty)
    {
        oxygen = difficulty.SpaceOxygen;
        catchSpeed = difficulty.SpaceCatchSpeed;
    }

    protected override bool Setup()
    {
        if (look != null) holds = look.AddRelayRoute(holds);
        if (holds.Length < 2 || System.Array.IndexOf(holds, null) >= 0)
        {
            Debug.LogError("SpacewalkStageController: 손잡이가 없습니다. 'NaWaBa > 우주 유영 만들기 (Stage_Spacewalk)'를 실행하세요.", this);
            return false;
        }
        TrapClock.Time = 0f;
        TrapClock.Delta = 0f;
        air = oxygen;
        at = 0;
        checkpointHold = 0;
        position = holds[0].BodyPoint;
        emerging = StageSceneLoader.ContinuingFrom == "Stage_Observatory" && LaunchHatch() != null;
        arrivalTime = 0f;
        return true;
    }

    protected override List<Vector3> IntroRoute()
    {
        if (emerging) return null;
        Vector3 end = holds[holds.Length - 1].transform.position;
        return new List<Vector3>
        {
            end + Vector3.up * 4f + (end - holds[0].transform.position).normalized * 4f,
            Vector3.Lerp(holds[0].transform.position, end, 0.5f) + Vector3.up * 9f,
            actor.transform.position,
        };
    }

    protected override void OnStageEnabled()
    {
        if (emerging)
        {
            ShowLaunchHatch(1f);
            position = launchHatch.parent.TransformPoint(lidClosed) - Vector3.up * 1.25f;
            if (followCamera != null) followCamera.enabled = false;
        }
        Place(position, FacingTo(holds[1].BodyPoint), Vector3.zero);
        actor.JumpInputTakenByStage = true;
    }

    protected override void OnIntroDone()
    {
        if (followCamera != null) followCamera.Yaw = FacingTo(holds[1].BodyPoint).eulerAngles.y;
        if (emerging) TickArrival(0f);
    }

    protected override void OnPausedChanged(bool paused) => TrapClock.Delta = 0f;

    protected override void OnStageDisabled()
    {
        if (emerging && followCamera != null) followCamera.enabled = true;
        TrapClock.Delta = 0f;
        if (actor == null) return;
        actor.JumpInputTakenByStage = false;
        actor.ScriptedVelocity = null;
        actor.ScriptedGrounded = true;
    }

    protected override void Update()
    {
        base.Update();
        if (!Initialized || look == null) return;
        look.Origin = at;
        look.Target = mode == Mode.Holding || mode == Mode.Charging ? target : -1;
        look.Charge = mode == Mode.Charging ? Power : -1f;
        look.SafeLimit = Mathf.InverseLerp(minPush, maxPush, catchSpeed);
        look.TooFast = mode == Mode.Charging && PushSpeed > catchSpeed;
        look.Flying = mode == Mode.Flying || mode == Mode.Slipping || mode == Mode.Reeling;
        look.Approach = mode != Mode.Flying ? SpacewalkLook.ApproachMode.None :
            burn == Burn.Braking ? SpacewalkLook.ApproachMode.Braking :
            burn == Burn.Diverted ? SpacewalkLook.ApproachMode.Coasting :
            divertTarget >= 0 ? SpacewalkLook.ApproachMode.Divert : SpacewalkLook.ApproachMode.Ready;
        if (mode == Mode.Flying)
        {
            look.Target = divertTarget >= 0 ? divertTarget : target;
            look.MetresLeft = Vector3.Distance(position, holds[target].BodyPoint);
            look.FlightSpeed = speed;
            look.WindowStart = BrakeWindowStart;
            look.WindowEnd = BrakeWindowEnd;
        }
    }

    protected override void Tick(float dt)
    {
        if (emerging)
        {
            TickArrival(dt);
            return;
        }
        TrapClock.Delta = dt;
        TrapClock.Time += dt;
        if (recoveryLeft >= 0f)
        {
            recoveryLeft -= dt;
            if (recoveryLeft <= 0f) Clear(recoveryNote);
            return;
        }
        bool jump = PlayerCanAct && inputRouter.ConsumeJump();

        air -= dt;
        if (air <= 0f)
        {
            OutOfAir();
            return;
        }

        switch (mode)
        {
            case Mode.Holding:
                target = PickTarget();
                Place(holds[at].BodyPoint, target >= 0 ? FacingTo(holds[target].BodyPoint) : actor.transform.rotation, Vector3.zero);
                if (jump && target >= 0)
                {
                    mode = Mode.Charging;
                    chargeT = 0f;
                    StageSound.Cue("EVA_Charge_Start");
                }
                break;
            case Mode.Charging:
                float previousPower = Power;
                chargeT += dt;
                float warning = .88f * Mathf.InverseLerp(minPush, maxPush, catchSpeed);
                if (previousPower < warning && Power >= warning) StageSound.Cue("EVA_Charge_Warning");
                SceneSound.Sustain(ref chargeSound, transform, "EVA_Charge_Loop", .32f, false);
                if (jump) LetGo();
                break;
            case Mode.Flying:
                if (burn == Burn.Ready)
                {
                    float steer = PlayerCanAct ? inputRouter.ReadMove().x : 0f;
                    divertTarget = Mathf.Abs(steer) > 0.5f ? PickDiversion(steer) : -1;
                    if (jump) FireThruster();
                }
                Fly(dt);
                break;
            case Mode.Slipping:
                slipLeft -= dt;
                position += direction * speed * dt;
                speed = Mathf.MoveTowards(speed, 0f, 6f * dt);
                Place(position, actor.transform.rotation, direction * speed);
                if (slipLeft <= 0f) BeginReeling();
                break;
            case Mode.Reeling:
                Reel(dt);
                break;
        }
    }

    // The handhold nearest the view's direction (turn only: a game player's camera tilt is not
    // sent to the host), within reach.
    private int PickTarget()
    {
        if (followCamera == null) return -1;
        float yaw = followCamera.Yaw;
        Vector3 from = holds[at].BodyPoint;
        int best = -1;
        float bestScore = aimCone;
        for (int i = 0; i < holds.Length; i++)
        {
            if (i == at || !holds[i].gameObject.activeInHierarchy) continue;
            Vector3 d = holds[i].BodyPoint - from;
            if (d.magnitude > reach) continue;
            var flat = new Vector3(d.x, 0f, d.z);
            if (flat.sqrMagnitude < 0.25f) continue;
            float score = Mathf.Abs(Mathf.DeltaAngle(yaw, Quaternion.LookRotation(flat).eulerAngles.y)) + d.magnitude * 0.4f;
            if (score < bestScore)
            {
                bestScore = score;
                best = i;
            }
        }
        return best;
    }

    private void LetGo()
    {
        launchSpeed = speed = PushSpeed;
        position = holds[at].BodyPoint;
        Vector3 leg = holds[target].BodyPoint - position;
        direction = leg.normalized;
        brakeTime = Mathf.Min(1.65f, 1.5f * leg.magnitude / speed);
        burn = Burn.Ready;
        divertTarget = -1;
        mode = Mode.Flying;
        chargeSound?.Silence();
        StageSound.Cue("EVA_Thrust_Release");
    }

    private int PickDiversion(float side)
    {
        Vector3 heading = Flat(direction);
        int best = -1;
        float bestScore = float.PositiveInfinity;
        for (int i = 0; i < holds.Length; i++)
        {
            if (i == at || i == target || !holds[i].gameObject.activeInHierarchy) continue;
            Vector3 leg = holds[i].BodyPoint - position;
            float distance = leg.magnitude;
            if (distance < 1f || distance > reach || Vector3.Angle(direction, leg) > 85f) continue;
            float angle = Vector3.SignedAngle(heading, Flat(leg), Vector3.up) * Mathf.Sign(side);
            if (angle < 12f || angle > 85f) continue;
            float score = angle + distance * 0.4f;
            if (score < bestScore) { best = i; bestScore = score; }
        }
        return best;
    }

    private void FireThruster()
    {
        if (burn != Burn.Ready) return;
        if (divertTarget >= 0)
        {
            target = divertTarget;
            divertTarget = -1;
            direction = (holds[target].BodyPoint - position).normalized;
            speed *= 0.8f;
            burn = Burn.Diverted;
        }
        else burn = Burn.Braking;
        StageSound.Cue("EVA_Thrust_Release", null, .62f);
    }

    private void Fly(float dt)
    {
        Vector3 goal = holds[target].BodyPoint;
        float left = Vector3.Distance(position, goal);
        float deceleration = burn == Burn.Braking ? launchSpeed / brakeTime : 0f;
        float nextSpeed = Mathf.Max(0f, speed - deceleration * dt);
        float step = deceleration > 0f ? (speed + nextSpeed) * 0.5f * Mathf.Min(dt, speed / deceleration) : speed * dt;
        if (step + 0.0001f >= left)
        {
            speed = Mathf.Sqrt(Mathf.Max(0f, speed * speed - 2f * deceleration * left));
            if ((burn == Burn.Braking && speed <= LandingSpeed + 0.001f) ||
                (burn == Burn.Diverted && speed <= catchSpeed))
            {
                bool closeCatch = burn == Burn.Braking && speed > LandingSpeed * 0.9f;
                Grab(target);
                if (closeCatch && !holds[at].Checkpoint && !holds[at].Final)
                    Show("CLOSE LANDING!", 1.2f);
                return;
            }
            // Too fast: the hands slip off and the walker drifts on a little.
            slips++;
            position = goal;
            mode = Mode.Slipping;
            slipLeft = 0.6f;
            StageSound.Play(NaWaBaSfx.Fail, 0.7f);
            Show(burn == Burn.Ready ? "MISSED THE LANDING BURN" : "TOO FAST! YOUR HANDS SLIPPED", 2f);
            return;
        }
        position += direction * step;
        speed = nextSpeed;
        Place(position, Quaternion.LookRotation(Flat(direction), Vector3.up), direction * speed);
        if (SpaceHazard.Touching(position + Vector3.up * 0.9f, bodyRadius) != null)
        {
            knocks++;
            StageSound.Play(NaWaBaSfx.Hit);
            Show("KNOCKED OFF! THE SAFETY LINE PULLS YOU BACK", 2f);
            BeginReeling();
        }
        else if (speed <= 0f)
        {
            slips++;
            BeginReeling();
            Show("BRAKED TOO EARLY", 2f);
            StageSound.Play(NaWaBaSfx.Fail, 0.7f);
        }
    }

    private void BeginReeling()
    {
        mode = Mode.Reeling;
        StageSound.Cue("EVA_Tether_Tension");
    }

    private void Reel(float dt)
    {
        Vector3 home = holds[at].BodyPoint;
        position = Vector3.MoveTowards(position, home, reelSpeed * dt);
        Place(position, actor.transform.rotation, (home - position).normalized * reelSpeed);
        if ((position - home).sqrMagnitude < 0.0001f)
        {
            mode = Mode.Holding;
            StageSound.Play(NaWaBaSfx.Grab, 0.8f);
        }
    }

    private void Grab(int hold)
    {
        at = hold;
        position = holds[hold].BodyPoint;
        mode = Mode.Holding;
        StageSound.Play(NaWaBaSfx.Grab);
        LearnHint(FlyingHint);
        LearnHint(HoldingHint);
        Place(position, actor.transform.rotation, Vector3.zero);
        if (holds[hold].Final)
        {
            string note = slips + knocks > 0 ? $" (미끄러짐 {slips}, 부딪힘 {knocks})" : "";
            if (cargo != null)
            {
                StageSound.Cue("Cargo_Clamp_Lock", cargo.transform.position);
                cargo.Open();
                Vector3 chest = cargo.transform.position + Vector3.up * 0.6f;
                Vector3 eye = chest - cargo.transform.forward * 3.8f + cargo.transform.right * 2f + Vector3.up * 1.4f;
                StageOutroShot.For(followCamera)?.Play(eye, chest, 0.55f, 2f, followCamera, false, false, null);
            }
            recoveryLeft = 2.4f;
            recoveryNote = note;
            target = -1;
            return;
        }
        if (holds[hold].Checkpoint && hold != checkpointHold)
        {
            checkpointHold = hold;
            air = oxygen;
            StageSound.Play(NaWaBaSfx.Checkpoint);
            Show("AIR REFILLED");
            RunRecord.Player player = RunRecord.Current(gateway);
            Report("checkpoint", $"{player.Name} 에어록 표지 도착, 산소 보충");
        }
    }

    private void OutOfAir()
    {
        RunRecord.Player player = RunRecord.NoteFail(gateway);
        Report("failed", $"{player.Name} 산소 부족! 마지막 에어록 표지로");
        StageSound.Play(NaWaBaSfx.Fail);
        Show("OUT OF AIR! BACK TO THE LAST AIRLOCK LIGHT", 2.4f);
        air = oxygen;
        at = checkpointHold;
        mode = Mode.Holding;
        position = holds[at].BodyPoint;
        Place(position, actor.transform.rotation, Vector3.zero);
    }

    protected override void TickOutro(float dt) =>
        Place(holds[at].BodyPoint, actor.transform.rotation, Vector3.zero);

    private Quaternion FacingTo(Vector3 point)
    {
        Vector3 d = Flat(point - actor.transform.position);
        return d.sqrMagnitude > 0.001f ? Quaternion.LookRotation(d, Vector3.up) : actor.transform.rotation;
    }

    private static Vector3 Flat(Vector3 v)
    {
        v.y = 0f;
        return v.sqrMagnitude > 0.0001f ? v.normalized : Vector3.forward;
    }

    private void TickArrival(float dt)
    {
        arrivalTime += dt;
        Transform frame = launchHatch.parent;
        Vector3 opening = frame.TransformPoint(lidClosed);
        Vector3 grip = holds[0].BodyPoint;
        float rise = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1.85f, arrivalTime));
        float drift = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.65f, 3.35f, arrivalTime));
        Vector3 point = Vector3.Lerp(opening + Vector3.up * Mathf.Lerp(-1.25f, 0.95f, rise), grip, drift);
        Place(point, FacingTo(holds[1].BodyPoint), (point - position) / Mathf.Max(0.001f, dt));
        position = point;
        ShowLaunchHatch(1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2.95f, 3.9f, arrivalTime)));
        if (followCamera != null)
        {
            Vector3 eye = opening + frame.right * 3.4f - frame.forward * 3f + Vector3.up * 2.7f;
            Quaternion aim = Quaternion.LookRotation(Vector3.Lerp(opening, grip, drift) + Vector3.up * 0.6f - eye);
            followCamera.GetFollowPose(out Vector3 followEye, out Quaternion followAim);
            float blend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2.8f, ArrivalDuration, arrivalTime));
            followCamera.transform.SetPositionAndRotation(Vector3.Lerp(eye, followEye, blend), Quaternion.Slerp(aim, followAim, blend));
        }
        if (arrivalTime < ArrivalDuration) return;
        emerging = false;
        if (followCamera != null) followCamera.enabled = true;
    }

    private void Place(Vector3 point, Quaternion facing, Vector3 velocity)
    {
        actor.transform.SetPositionAndRotation(point, facing);
        if (actorBody != null)
        {
            actorBody.position = point;
            actorBody.rotation = facing;
        }
        actor.ScriptedVelocity = velocity;
        actor.ScriptedGrounded = velocity.sqrMagnitude < 0.01f;
    }

    // ---------- for SpacewalkVisualSync ----------

    public SpacewalkLook Look => look;
}
