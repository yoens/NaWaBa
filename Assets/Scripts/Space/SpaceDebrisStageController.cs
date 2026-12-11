using System.Collections.Generic;
using UnityEngine;

// Region 5 (우주, code region 4), game 1: through the debris field (사용자 기획 2026-12-08,
// "멈추는 것도 조작이다"). A small craft crosses rocks and wrecks to a spinning station.
// Play feedback 2026-12-08: dodge up / down as well as sideways (space), no rows of obstacles at the
// start (a scattered field), and docking with a spinning station (match its spin, then push in).
//   Flying: W / S = up / down, A / D = left / right (in the lane's 18 x 12 m cross section), SPACE =
//   engine on / off. The craft never goes by itself: engine off brakes it to a stop - often the
//   answer is to stop and wait. The field moves on the shared trap clock: tumbling rocks drifting
//   every which way, two satellites turning their arms like windmills, three wreck walls whose hole
//   slides about.
//   Docking (past the last beacon): the craft lines up with the station's axis by itself and holds
//   in front of the port. The station spins; A / D roll the craft (it keeps rolling: space), SPACE =
//   push in / hold. The port's slot must stay lined up with the craft's roll all the way in (both
//   the angle and the spin); off line, the craft bumps the dock (hull -1, back to the hold point).
//   The camera rolls with the craft: lined up, the station stands still and the stars turn.
//   A hit = hull -1 (knocked back, a moment safe); the last hit breaks the craft -> back to the last
//   beacon with the whole hull. No time limit. Docked = clear (next: the gravity rooms).
// The host moves the character on the craft (the runner's PC shows it, runner_state free = false);
// every PC draws the craft under the shown character (SpaceCraftRide) and rolls it by
// SpaceCraftRide.DockRoll (sent by SpaceDebrisVisualSync). Control can change hands at any time.
// Difficulty (proposal): hull (spaceHull Easy 5 / Normal 4 / Hard 3) and field / station speed
// (spaceDebrisSpeed 0.8 / 1 / 1.2).
[DefaultExecutionOrder(-100)]
public class SpaceDebrisStageController : ForestStageBase
{
    private enum Flight { Flying, Lining, Holding, Pushing, Docked }

    [Header("Map (set by the builder)")]
    [Tooltip("The lane runs along this object's +Z from its origin (the start), +Y up.")]
    [SerializeField] private Transform course;
    [SerializeField] private SpaceViewLock viewLock;
    [SerializeField] private float halfWidth = 9f;
    [SerializeField] private float halfHeight = 6f;
    [SerializeField] private float[] beacons = { 68f, 122f, 208f };
    [Tooltip("Past this the craft lines up for docking by itself.")]
    [SerializeField] private float dockStart = 208f;
    [SerializeField] private float holdZ = 216f;
    [Tooltip("Where the craft's character is when the craft's nose meets the port.")]
    [SerializeField] private float dockZ = 226f;
    [SerializeField] private SpaceDockPort port;
    [SerializeField] private SpaceDrifter stationSpin;

    [Header("Craft")]
    [SerializeField] private float thrust = 7f;
    [SerializeField] private float maxSpeed = 12f;
    [SerializeField] private float brake = 14f;
    [SerializeField] private float strafe = 11f;
    [SerializeField] private float strafeMax = 6f;
    [SerializeField] private float strafeDamp = 7f;
    [Tooltip("The craft's hit shape: two spheres this far apart along it, this high above the character's feet.")]
    [SerializeField] private float craftRadius = 0.85f;
    [SerializeField] private float craftLength = 1.5f;
    [SerializeField] private float craftCentre = -0.4f;
    [SerializeField] private float knock = 7f;
    [SerializeField] private float safeAfterHit = 1.5f;

    [Header("Docking")]
    [SerializeField] private float rollPush = 34f;        // degrees / s² with A / D held
    [SerializeField] private float rollWander = 7f;       // a slow push the pilot has to keep correcting
    [SerializeField] private float pushSpeed = 2.6f;
    [SerializeField] private float angleTolerance = 12f;
    [SerializeField] private float spinTolerance = 9f;
    [SerializeField] private float offLineGrace = 0.35f;

    [Header("Rules")]
    [SerializeField, Range(1, 10)] private int hull = 4;
    [SerializeField, Range(0.3f, 2f)] private float trapSpeed = 1f;

    private Vector3 pos, vel;    // x = sideways, y = up, z = along (course space)
    private bool engine;
    private Flight flight;
    private float roll, rollRate, offLine;
    private bool wasMatched;
    private int hullLeft, beaconReached = -1, breaks, bumps;
    private float safeLeft;

    protected override string StageId => "spacedebris";
    protected override string StageTitle => "우주 1 · 잔해 지대 돌파";
    protected override string Controls => "move,jump";
    protected override string ChapterSubtitle => "부서진 위성들의 바다";
    protected override string ChapterStory => "도시의 로켓이 멈춘 곳. 작은 탐사선 앞으로 잔해와 운석이 떠다니고, 그 너머에서 커다란 정거장이 천천히 돈다.";
    protected override string ContinueCaption => "정거장 도킹 완료 · 중력 구획의 기압이 오른다";
    protected override string Hint => flight == Flight.Flying
        ? "W / S: UP / DOWN  ·  A / D: LEFT / RIGHT  ·  SPACE: ENGINE ON / OFF"
        : "A / D: ROLL  ·  SPACE: PUSH IN / HOLD";
    protected override bool HoldActor => true;

    private bool Docking => flight != Flight.Flying;
    private float SpinRate => stationSpin != null ? stationSpin.Degrees * trapSpeed : 0f;
    private float SlotAngle => port != null ? port.Angle : 0f;

    protected override string PlayingStatus
    {
        get
        {
            string hullText = Loc.F("HULL {0}/{1}", hullLeft, hull);
            if (!Docking)
                return hullText + "  ·  " + Loc.T(engine ? "ENGINE ON" : "ENGINE OFF") + "  ·  " +
                       Loc.F("TO THE STATION {0} m", Mathf.Max(0, Mathf.CeilToInt(dockZ - pos.z)));
            if (Matched) return hullText + "  ·  " + Loc.T("SPIN MATCHED");
            float spin = rollRate - SpinRate;
            float angle = SpaceDockPort.Difference(roll, SlotAngle);
            return hullText + "  ·  " + Loc.F("SPIN {0}°/s  ·  ANGLE {1}°",
                (spin >= 0f ? "+" : "") + Mathf.RoundToInt(spin), Mathf.RoundToInt(Mathf.Abs(angle)));
        }
    }

    private bool Matched =>
        Mathf.Abs(SpaceDockPort.Difference(roll, SlotAngle)) < angleTolerance && Mathf.Abs(rollRate - SpinRate) < spinTolerance;

    protected override void ApplyDifficulty(NaWaBaDifficulty difficulty)
    {
        hull = difficulty.SpaceHull;
        trapSpeed = difficulty.SpaceDebrisSpeed;
    }

    protected override bool Setup()
    {
        if (course == null)
        {
            Debug.LogError("SpaceDebrisStageController: 잔해 지대가 없습니다. 'NaWaBa > 우주 잔해 지대 만들기 (Stage_Debris)'를 실행하세요.", this);
            return false;
        }
        TrapClock.Time = 0f;
        TrapClock.Delta = 0f;
        hullLeft = hull;
        pos = course.InverseTransformPoint(actor.transform.position);
        pos.y = 0f;
        flight = Flight.Flying;
        SpaceCraftRide.Docking = false;
        SpaceCraftRide.DockRoll = 0f;
        return true;
    }

    protected override List<Vector3> IntroRoute() => new List<Vector3>
    {
        course.TransformPoint(new Vector3(0f, 3f, dockZ - 14f)),
        course.TransformPoint(new Vector3(9f, 12f, dockZ * 0.5f)),
        actor.transform.position,
    };

    protected override void OnPausedChanged(bool paused) => TrapClock.Delta = 0f;

    protected override void OnStageDisabled()
    {
        TrapClock.Delta = 0f;
        SpaceCraftRide.Docking = false;
        SpaceCraftRide.DockRoll = 0f;
        if (actor != null)
        {
            actor.ScriptedVelocity = null;
            actor.ScriptedGrounded = true;
            actor.JumpInputTakenByStage = false;
        }
    }

    protected override void Update()
    {
        base.Update();
        if (viewLock != null) viewLock.Hold = IntroPlaying;
        if (actor != null) actor.JumpInputTakenByStage = true;
        if (Initialized && !IntroPlaying) Place();
        SpaceCraftRide.Docking = Docking;
        SpaceCraftRide.DockRoll = roll;
    }

    protected override void Tick(float dt)
    {
        TrapClock.Delta = dt * trapSpeed;
        TrapClock.Time += TrapClock.Delta;
        bool jump = PlayerCanAct && inputRouter.ConsumeJump();
        Vector2 move = PlayerCanAct ? Vector2.ClampMagnitude(inputRouter.ReadMove(), 1f) : Vector2.zero;

        if (flight == Flight.Flying) Fly(move, jump, dt);
        else Dock(move, jump, dt);

        if (flight == Flight.Flying)
        {
            if (safeLeft > 0f) safeLeft -= dt;
            else
            {
                // The craft's shape (it is drawn under the hidden character): two spheres, front and back.
                foreach (float along in new[] { craftLength * 0.5f, -craftLength * 0.5f })
                {
                    Vector3 centre = course.TransformPoint(pos + new Vector3(0f, craftCentre, along));
                    SpaceHazard hazard = SpaceHazard.Touching(centre, craftRadius);
                    if (hazard == null) continue;
                    Hit(hazard, centre);
                    break;
                }
            }
        }

        for (int i = beaconReached + 1; i < beacons.Length; i++)
        {
            if (pos.z < beacons[i]) break;
            beaconReached = i;
            NaWaBaAudio.Play(NaWaBaSfx.Checkpoint);
            Show(Loc.F("BEACON {0}/{1}", i + 1, beacons.Length));
            RunRecord.Player player = RunRecord.Current(gateway);
            Report("checkpoint", $"{player.Name} 항로 표지 {i + 1}/{beacons.Length} 통과");
        }
        if (flight == Flight.Flying && pos.z >= dockStart)
        {
            flight = Flight.Lining;
            engine = false;
            roll = 0f;
            rollRate = 0f;
            Show("THE STATION IS SPINNING", 2.4f);
        }
    }

    private void Fly(Vector2 move, bool jump, float dt)
    {
        if (jump)
        {
            engine = !engine;
            NaWaBaAudio.PlayShipEngine(engine);
        }
        vel.z = engine ? Mathf.MoveTowards(vel.z, maxSpeed, thrust * dt) : Mathf.MoveTowards(vel.z, 0f, brake * dt);
        vel.x = Side(vel.x, move.x, dt);
        vel.y = Side(vel.y, move.y, dt);
        pos += vel * dt;
        if (Mathf.Abs(pos.x) > halfWidth)
        {
            pos.x = Mathf.Sign(pos.x) * halfWidth;
            vel.x = -vel.x * 0.3f;
        }
        if (Mathf.Abs(pos.y) > halfHeight)
        {
            pos.y = Mathf.Sign(pos.y) * halfHeight;
            vel.y = -vel.y * 0.3f;
        }
        if (pos.z < -3f)
        {
            pos.z = -3f;
            vel.z = Mathf.Max(0f, vel.z);
        }
    }

    private float Side(float v, float input, float dt)
    {
        if (Mathf.Abs(input) > 0.1f) v = Mathf.Clamp(v + strafe * input * dt, -strafeMax, strafeMax);
        else v = Mathf.MoveTowards(v, 0f, strafeDamp * dt);
        // After a knock: back to the steering speed.
        if (Mathf.Abs(v) > strafeMax) v = Mathf.MoveTowards(v, Mathf.Sign(v) * strafeMax, strafeDamp * 2f * dt);
        return v;
    }

    private void Dock(Vector2 move, bool jump, float dt)
    {
        // Roll: A / D push the roll (it keeps turning), with a slow wander to correct.
        float wander = (Mathf.PerlinNoise(Time.time * 0.35f, 7.1f) - 0.5f) * 2f * rollWander;
        rollRate += (-move.x * rollPush + (flight == Flight.Lining ? 0f : wander)) * dt;
        rollRate = Mathf.Clamp(rollRate, -120f, 120f);
        roll = Mathf.Repeat(roll + rollRate * dt + 180f, 360f) - 180f;
        bool lined = flight != Flight.Lining && Matched;
        if (lined && !wasMatched) NaWaBaAudio.Play(NaWaBaSfx.Correct);
        wasMatched = lined;

        // The craft keeps on the station's axis by itself.
        float ease = 1f - Mathf.Exp(-2.2f * dt);
        pos.x = Mathf.Lerp(pos.x, 0f, ease);
        pos.y = Mathf.Lerp(pos.y, 0f, ease);
        vel = Vector3.zero;

        switch (flight)
        {
            case Flight.Lining:
                pos.z = Mathf.MoveTowards(pos.z, holdZ, Mathf.Max(1.2f, Mathf.Abs(holdZ - pos.z) * 1.2f) * dt);
                if (Mathf.Abs(pos.z - holdZ) < 0.05f && Mathf.Abs(pos.x) < 0.3f && Mathf.Abs(pos.y) < 0.3f) flight = Flight.Holding;
                break;
            case Flight.Holding:
                pos.z = Mathf.MoveTowards(pos.z, holdZ, 3f * dt);
                if (jump)
                {
                    flight = Flight.Pushing;
                    offLine = 0f;
                    NaWaBaAudio.PlayShipEngine(true);
                }
                break;
            case Flight.Pushing:
                if (jump)
                {
                    flight = Flight.Holding;
                    NaWaBaAudio.PlayShipEngine(false);
                    break;
                }
                pos.z += pushSpeed * dt;
                offLine = Matched ? 0f : offLine + dt;
                if (offLine > offLineGrace && pos.z > dockZ - 3.5f) Bump();
                else if (pos.z >= dockZ)
                {
                    if (Matched) DockNow();
                    else Bump();
                }
                break;
        }
    }

    // Off line at the port: bounced back to the hold point.
    private void Bump()
    {
        hullLeft--;
        bumps++;
        NaWaBaAudio.Play(NaWaBaSfx.Hit);
        rollRate += (Random.value < 0.5f ? -1f : 1f) * 25f;
        flight = Flight.Lining;
        if (hullLeft > 0)
        {
            Show(Loc.F("BUMPED THE DOCK! HULL {0}/{1}", hullLeft, hull), 1.8f);
            return;
        }
        Break();
        flight = Flight.Lining;
    }

    internal bool IsDocked => flight == Flight.Docked;

    private void DockNow()
    {
        flight = Flight.Docked;
        rollRate = SpinRate;
        roll = SlotAngle;
        NaWaBaAudio.PlaySpaceDoor(true);
        Clear(breaks > 0 ? $" (탐사선 {breaks}번 고장)" : bumps > 0 ? $" (도킹 충돌 {bumps}번)" : "");
    }

    private void Hit(SpaceHazard hazard, Vector3 centre)
    {
        hullLeft--;
        safeLeft = safeAfterHit;
        NaWaBaAudio.Play(NaWaBaSfx.Hit);
        Vector3 away = course.InverseTransformDirection(centre - hazard.NearestCentre(centre));
        if (away.sqrMagnitude < 0.01f) away = Vector3.back;
        vel = away.normalized * knock;
        if (hullLeft > 0)
        {
            Show(Loc.F("HIT! HULL {0}/{1}", hullLeft, hull), 1.6f);
            return;
        }
        Break();
    }

    // Broken: back to the last beacon with the whole hull.
    private void Break()
    {
        breaks++;
        RunRecord.Player player = RunRecord.NoteFail(gateway);
        Report("failed", $"{player.Name} 탐사선 고장! 마지막 표지에서 다시");
        NaWaBaAudio.Play(NaWaBaSfx.Fail);
        Show("THE CRAFT BROKE! BACK TO THE LAST BEACON", 2.4f);
        hullLeft = hull;
        pos = new Vector3(0f, 0f, beaconReached >= 0 ? beacons[beaconReached] : 0f);
        vel = Vector3.zero;
        engine = false;
        safeLeft = 2f;
        roll = 0f;
        rollRate = 0f;
        if (pos.z < dockStart) flight = Flight.Flying;
    }

    protected override void TickOutro(float dt)
    {
        // Locked on: the craft turns with the station and slides into the port.
        TrapClock.Delta = dt * trapSpeed;
        TrapClock.Time += TrapClock.Delta;
        roll = SlotAngle;
        pos.z = Mathf.MoveTowards(pos.z, dockZ + 1.5f, 0.8f * dt);
    }

    private void Place()
    {
        Vector3 at = course.TransformPoint(pos);
        Quaternion facing = course.rotation;
        actor.transform.SetPositionAndRotation(at, facing);
        if (actorBody != null)
        {
            actorBody.position = at;
            actorBody.rotation = facing;
        }
        actor.ScriptedVelocity = Vector3.zero;
        actor.ScriptedGrounded = true;
    }
}
