using System.Collections.Generic;
using UnityEngine;

// Region 4 (도시, code region 3), game 2: the endless elevator (사용자 기획 2026-12-03, details
// proposed by Claude and accepted: "제안대로 다 만들어").
// Every floor has lost its power. Find the floor's power core (walk into it: it rides over your
// head), bring it to the pedestal and jump onto the pedestal to put it in: the lamps come on and
// the elevator button lights up. Walk into the elevator: the doors shut, the floor sign (dots,
// no words) changes and the doors open on the next floor - each a little stranger than the last.
//   1st floor: an office of partitions; nothing can go wrong.
//   2nd floor: file cabinets slide across the room; one touching the player knocks the core
//              away (back home) and the player back into the elevator.
//   3rd floor: several pedestals, wires across the floor: only the pedestal wired to the power
//              box is right. A wrong one sparks: the core goes back, the player into the elevator
//              (and the box moves to another wire).
// A cleared floor stays cleared. After the third floor the doors open on a hall of mirrors (the
// next game). Control can change hands at any time (everything stops meanwhile).
// 2026-12-07 (user chose: dark first floor, core battery, varied cabinets, detail):
//   - A floor without power is dark (CityElevatorAmbience; a lantern around the player). On the
//     first floor the core waits on one of several chargers (a new one each visit to the scene)
//     and beeps, faster when near.
//   - A carried core runs down in coreSeconds (cityCoreSeconds): empty = it drops back to its
//     charger (no other loss). Picking it up again fills it.
//   - Second floor: a single cabinet, a closing pair, a low one to jump over, two rows close
//     together; they move faster while the core is carried (carryBoost).
//   - The ride judders, the car light flickers, the floor sign flips; a chime on arrival.
// Difficulty (proposal): the cabinets' speed (cityCabinetSpeed Easy 0.75 / Normal 1 / Hard 1.3),
// the core's charge (cityCoreSeconds Easy 45 / Normal 35 / Hard 26 s).
[DefaultExecutionOrder(-100)]
public class CityElevatorStageController : ForestStageBase, ITrapStage
{
    [Header("Map (set by the builder)")]
    [SerializeField] private CityElevatorFloor[] floors = new CityElevatorFloor[3];
    [Tooltip("Where the last ride stops (the hall of mirrors).")]
    [SerializeField] private CityElevatorCar lastCar;

    [Header("Rules")]
    [SerializeField, Range(0.3f, 2f)] private float cabinetSpeed = 1f;
    [SerializeField, Min(0.5f)] private float pickUpReach = 1.3f;
    [SerializeField, Min(0.3f)] private float boardSeconds = 0.6f;
    [SerializeField, Min(5f)] private float coreSeconds = 35f;
    [Tooltip("The cabinets' clock runs this much faster while the core is carried.")]
    [SerializeField, Range(1f, 2f)] private float carryBoost = 1.3f;

    [Header("Camera on the cabinet floor (2026-12-08: dodging there and back was awkward)")]
    [SerializeField, Range(20f, 65f)] private float cabinetViewPitch = 46f;
    [SerializeField, Min(2f)] private float cabinetViewDistance = 5.5f;
    [Tooltip("Picking the core up there turns the camera back towards the elevator.")]
    [SerializeField] private bool turnBackWithCore = true;

    private int floor;
    private float boardTime;
    private bool riding;
    private float rideTime;
    private float safeLeft;
    private float charge = 1f;
    private LandingPress[] presses;
    private System.Random random;
    private bool prepared;
    private int viewFloor;              // the floor the player is on (changes halfway through a ride)
    private bool wideView;
    private float baseViewPitch, baseViewDistance;
    private float? turnTo;              // camera yaw the view turns to

    private const float DoorSeconds = 1f;
    private const float HumSeconds = 2f;

    protected override string StageId => "elevator";
    protected override string StageTitle => "도시 2 · 끝없는 엘리베이터";
    protected override string ChapterSubtitle => "불 꺼진 빌딩";
    protected override string ChapterStory => "빌딩의 전기가 나갔다. 엘리베이터도 멈춰 있다.";
    protected override string ContinueCaption => "문이 열렸다 — 사무실 대신 거울로 가득한 방";
    protected override string RegionClearText => "도시의 보물을 찾았다! 지역 클리어";
    protected override bool HoldActor => riding;

    private CityElevatorFloor Current => floor < floors.Length ? floors[floor] : null;

    protected override string Hint
    {
        get
        {
            CityElevatorFloor f = Current;
            if (f == null) return "";
            if (f.Powered) return "WALK INTO THE ELEVATOR: NEXT FLOOR";
            return "WALK INTO THE CORE: PICK UP  ·  JUMP ONTO A PEDESTAL: PUT IN";
        }
    }

    protected override string PlayingStatus
    {
        get
        {
            string where = Loc.F("FLOOR {0}/{1}", Mathf.Min(floor + 1, floors.Length), floors.Length);
            CityElevatorFloor f = Current;
            if (f == null || f.Core.State != CityCore.Where.Carried) return where;
            return where + "   " + Loc.F("CORE {0}%", Mathf.CeilToInt(charge * 100f));
        }
    }

    protected override void ApplyDifficulty(NaWaBaDifficulty difficulty)
    {
        cabinetSpeed = difficulty.CityCabinetSpeed;
        coreSeconds = difficulty.CityCoreSeconds;
    }

    protected override bool Setup()
    {
        if (floors == null || floors.Length == 0 || System.Array.Exists(floors, f => f == null || f.Car == null || f.Core == null))
        {
            Debug.LogError("CityElevatorStageController: 층이 없습니다. 'NaWaBa > 도시 끝없는 엘리베이터 만들기 (Stage_Elevator)'를 실행하세요.", this);
            return false;
        }
        random = new System.Random(System.Environment.TickCount);
        CityElevatorAmbience.Ensure(floors[0].transform.parent);
        TrapClock.Time = 0f;
        TrapClock.Delta = 0f;
        return true;
    }

    private void Start()
    {
        if (!Initialized || prepared) return;
        prepared = true;
        for (int i = 0; i < floors.Length; i++)
        {
            CityElevatorFloor f = floors[i];
            f.SetPowered(false);
            if (f.CoreSpotCount > 0) f.PutCoreAt(random.Next(f.CoreSpotCount));
            f.Core.SetHome();
            f.Car.ShowSign(i);
            f.Car.Open = i == 0 ? 1f : 0f;
            if (f.HasWires) f.PutBoxAt(random.Next(f.WireCount));
        }
        if (lastCar != null)
        {
            lastCar.ShowSign(floors.Length);
            lastCar.Open = 0f;
            lastCar.SetButton(true);
        }
        NewPresses();
        actor.SetRespawnPoint(Entrance(), actor.transform.rotation);
        if (followCamera != null)
        {
            baseViewPitch = followCamera.DefaultPitch;
            baseViewDistance = followCamera.Distance;
        }
        viewFloor = 0;
        UpdateView();
    }

    // The cabinet floor is small and the cabinets are tall: there the camera looks down from
    // higher, so the way back stays readable. Switched while the elevator doors are shut.
    private void UpdateView()
    {
        if (followCamera == null) return;
        bool wide = viewFloor < floors.Length && floors[viewFloor] != null && floors[viewFloor].HasMovers;
        if (wide == wideView) return;
        wideView = wide;
        followCamera.DefaultPitch = wide ? cabinetViewPitch : baseViewPitch;
        followCamera.Pitch = followCamera.DefaultPitch;
        followCamera.Distance = wide ? cabinetViewDistance : baseViewDistance;
        turnTo = null;
    }

    private void TickTurn(float dt)
    {
        if (!turnTo.HasValue || followCamera == null) return;
        followCamera.Yaw = Mathf.MoveTowardsAngle(followCamera.Yaw, turnTo.Value, 300f * dt);
        if (Mathf.Abs(Mathf.DeltaAngle(followCamera.Yaw, turnTo.Value)) < 0.5f) turnTo = null;
    }

    private void NewPresses()
    {
        CityElevatorFloor f = Current;
        presses = new LandingPress[f != null ? f.PedestalCount : 0];
        for (int i = 0; i < presses.Length; i++) presses[i] = new LandingPress();
    }

    private Vector3 Entrance()
    {
        CityElevatorFloor f = Current;
        return f != null ? f.Car.Inside.position + Vector3.up * 0.05f : actor.transform.position;
    }

    protected override List<Vector3> IntroRoute()
    {
        CityElevatorFloor f = floors[0];
        // Over the office, not to the core: it is found by its beep (and its charger is picked later).
        return new List<Vector3>
        {
            f.transform.TransformPoint(new Vector3(0f, 2.9f, 12f)),
            f.transform.position + Vector3.up * 6f,
            actor.transform.position,
        };
    }

    protected override void OnPausedChanged(bool paused) => TrapClock.Delta = 0f;

    protected override void OnStageDisabled()
    {
        TrapClock.Delta = 0f;
    }

    // ---------- playing ----------

    protected override void Tick(float dt)
    {
        CityElevatorFloor f = Current;
        bool carrying = !riding && f != null && f.Core.State == CityCore.Where.Carried;
        TrapClock.Delta = dt * cabinetSpeed * (carrying ? carryBoost : 1f);
        TrapClock.Time += TrapClock.Delta;
        if (safeLeft > 0f) safeLeft -= dt;
        if (riding)
        {
            TickRide(dt);
            return;
        }
        if (f == null) return;
        TickTurn(dt);

        // The carried core runs down.
        if (carrying)
        {
            float before = charge;
            charge = Mathf.Max(0f, charge - dt / Mathf.Max(5f, coreSeconds));
            f.Core.Charge = charge;
            if (before >= CityCore.LowCharge && charge < CityCore.LowCharge) NaWaBaAudio.Cue("Core_Battery_Low");
            if (charge <= 0f)
            {
                CoreRanOut(f);
                return;
            }
        }

        // Pick the core up.
        if (f.Core.State == CityCore.Where.Home && !f.Powered &&
            Vector3.Distance(actor.transform.position + Vector3.up * 0.8f, f.Core.transform.position) < pickUpReach)
        {
            charge = 1f;
            f.Core.Charge = 1f;
            f.Core.SetCarried();
            if (wideView && turnBackWithCore)
            {
                Vector3 back = f.Car.Inside.position - actor.transform.position;
                back.y = 0f;
                if (back.sqrMagnitude > 1f) turnTo = Quaternion.LookRotation(back, Vector3.up).eulerAngles.y;
            }
            NaWaBaAudio.Play(NaWaBaSfx.Grab);
            Show("GOT THE POWER CORE!", 1.8f);
        }

        // Put it in: a landing on a pedestal.
        for (int i = 0; i < f.PedestalCount; i++)
        {
            Transform p = f.Pedestal(i);
            Collider c = p.GetComponent<Collider>();
            Vector3 a = actor.transform.position;
            bool on = c != null && a.x > c.bounds.min.x - 0.1f && a.x < c.bounds.max.x + 0.1f &&
                      a.z > c.bounds.min.z - 0.1f && a.z < c.bounds.max.z + 0.1f && a.y > c.bounds.max.y - 0.3f;
            PressButton button = f.SocketButton(i);
            if (!on)
            {
                presses[i].Exit();
                if (button != null) button.SetHeld(false);
                continue;
            }
            bool pressed = presses[i].Stay(actor, button);
            if (button != null) button.SetHeld(presses[i].Held);
            if (!pressed) continue;
            if (f.Core.State != CityCore.Where.Carried) continue;
            PutCore(f, i);
            break;
        }

        // Board the lit elevator.
        bool inCar = f.Powered && InsideCar(f.Car);
        boardTime = inCar ? boardTime + dt : 0f;
        if (boardTime >= boardSeconds) StartRide();
    }

    private bool InsideCar(CityElevatorCar car)
    {
        Vector3 p = car.Inside.InverseTransformPoint(actor.transform.position);
        return Mathf.Abs(p.x) < 1.3f && Mathf.Abs(p.z) < 1.3f && Mathf.Abs(p.y) < 1.5f;
    }

    private void PutCore(CityElevatorFloor f, int pedestal)
    {
        RunRecord.Player player = RunRecord.Current(gateway);
        if (!f.HasWires || pedestal == f.RightPedestal)
        {
            f.Core.SetPlaced(pedestal, f.SocketTop(pedestal));
            f.SetPowered(true);
            NaWaBaAudio.Cue("Core_Socket_Lock");
            Show("THE POWER IS BACK!", 2.6f);
            Report("checkpoint", $"{player.Name} {floor + 1}층 전원 복구!");
            return;
        }
        // A wrong pedestal on the wired floor.
        RunRecord.NoteFail(gateway);
        NaWaBaAudio.Play(NaWaBaSfx.Fail);
        Show("SPARKS! WRONG PEDESTAL - BACK TO THE ELEVATOR", 2.8f);
        Report("failed", $"{player.Name} 전선이 끊긴 받침대! {floor + 1}층 입구에서 다시");
        int box;
        do box = random.Next(f.WireCount); while (f.WireCount > 1 && box == f.BoxAt);
        f.PutBoxAt(box);
        BackToEntrance(f);
    }

    // Empty: back to its charger; the player stays where they are.
    private void CoreRanOut(CityElevatorFloor f)
    {
        RunRecord.Player player = RunRecord.NoteFail(gateway);
        // Back to another charger (2026-12-08, user: the core's place random): search again by the beep.
        if (f.CoreSpotCount > 1)
        {
            int spot;
            do spot = random.Next(f.CoreSpotCount); while (spot == f.CoreSpot);
            f.PutCoreAt(spot);
        }
        f.Core.SetHome();
        charge = 1f;
        NaWaBaAudio.Play(NaWaBaSfx.Release);
        NaWaBaAudio.PlayAt(NaWaBaSfx.Fail, f.Core.transform.position, 0.8f);
        Show("THE CORE RAN OUT!", 2.4f);
        Report("failed", $"{player.Name} 코어 방전! {floor + 1}층 코어가 충전기로 돌아감");
    }

    // Called by TrapHazard on the file cabinets (or a runner's reported contact).
    public void OnTrapHit(TrapHazard hazard)
    {
        if (phase != Phase.Playing || handoff.Paused || IntroPlaying || riding || safeLeft > 0f) return;
        CityElevatorFloor f = Current;
        if (f == null) return;
        RunRecord.Player player = RunRecord.NoteFail(gateway);
        NaWaBaAudio.Play(NaWaBaSfx.Hit);
        Show("KNOCKED DOWN! BACK TO THE ELEVATOR", 2.4f);
        Report("failed", $"{player.Name} 서류장에 부딪혔다! {floor + 1}층 입구에서 다시");
        BackToEntrance(f);
    }

    private void BackToEntrance(CityElevatorFloor f)
    {
        if (!f.Powered) f.Core.SetHome();
        charge = 1f;
        safeLeft = 1.2f;
        turnTo = null;
        actor.SetRespawnPoint(Entrance(), f.Car.Inside.rotation);
        actor.Respawn();
        if (followCamera != null) followCamera.ResetBehindTarget();
    }

    // ---------- riding ----------

    private CityElevatorCar NextCar => floor + 1 < floors.Length ? floors[floor + 1].Car : lastCar;

    private void StartRide()
    {
        riding = true;
        rideTime = 0f;
        boardTime = 0f;
        NaWaBaAudio.Play(NaWaBaSfx.DoorClose);
        Current.Car.Riding = true;
    }

    private void TickRide(float dt)
    {
        rideTime += dt;
        CityElevatorCar from = Current.Car;
        CityElevatorCar to = NextCar;
        if (rideTime < DoorSeconds)
        {
            from.Open = 1f - rideTime / DoorSeconds;
            return;
        }
        from.Open = 0f;
        if (rideTime < DoorSeconds + HumSeconds)
        {
            // Halfway: the sign turns to the next floor and the rider is moved to the next car.
            if (rideTime - dt < DoorSeconds + HumSeconds * 0.5f && rideTime >= DoorSeconds + HumSeconds * 0.5f)
                Arrive(from, to);
            return;
        }
        float open = Mathf.Clamp01((rideTime - DoorSeconds - HumSeconds) / DoorSeconds);
        if (to != null)
        {
            if (to.Riding)
            {
                // Arrived: the car steadies and chimes before the doors open.
                to.Riding = false;
                NaWaBaAudio.Play(NaWaBaSfx.Tone, 0.8f, 1.6f);
            }
            to.Open = open;
        }
        if (to == lastCar)
        {
            if (rideTime >= DoorSeconds + HumSeconds + 0.4f) Clear();
            return;
        }
        if (open >= 1f)
        {
            riding = false;
            floor++;
            NewPresses();
            actor.SetRespawnPoint(Entrance(), to.Inside.rotation);
            Show(Loc.F("FLOOR {0}", floor + 1), 2f);
        }
    }

    private void Arrive(CityElevatorCar from, CityElevatorCar to)
    {
        if (to == null) return;
        from.Riding = false;
        to.Riding = true;
        from.ShowSign(floor + 1);
        NaWaBaAudio.Play(NaWaBaSfx.Button);
        Vector3 offset = from.Inside.InverseTransformPoint(actor.transform.position);
        Quaternion turn = to.Inside.rotation * Quaternion.Inverse(from.Inside.rotation);
        actor.TeleportTo(to.Inside.TransformPoint(offset), turn * actor.transform.rotation);
        viewFloor = floor + 1;
        UpdateView();
        if (followCamera != null) followCamera.ResetBehindTarget();
    }

    // The last doors stay open while the next game is announced.
    protected override void TickOutro(float dt)
    {
        if (lastCar != null) lastCar.Open = Mathf.MoveTowards(lastCar.Open, 1f, dt);
    }
}
