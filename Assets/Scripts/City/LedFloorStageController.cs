using UnityEngine;

// Region 4 (도시, code region 3), game 2 (사용자 기획 2026-12-28, instead of the endless elevator):
// the player gets out of an elevator, crosses a long LED floor from green tile to green tile while
// red danger goes round it (LedFloor), and gets into the elevator at the far end
// (it arrives once the first wave has passed). Its doors shut, it
// rides up and opens on the other side: the next, longer storey. Five storeys.
// Proposals (the user may change them): touching red = this storey again from its elevator with new
// green tiles (storeys below stay done); no time limit.
// Control can change hands at any time (everything stops meanwhile).
// Difficulty: cityLedSpeed (Easy 0.85 / Normal 1 / Hard 1.2), how fast the red goes round.
[DefaultExecutionOrder(-100)]
public class LedFloorStageController : ForestStageBase
{
    [Header("Map (set by the builder)")]
    [SerializeField] private LedFloor floor;

    [Header("Rules")]
    [SerializeField, Range(0.3f, 2f)] private float ledSpeed = 1f;
    [Tooltip("How far the follow camera looks down (degrees): the floor has to be readable.")]
    [SerializeField, Range(0f, 60f)] private float viewPitch = 36f;

    private const float DoorSeconds = 0.7f;
    private const float RideSeconds = 2.4f;     // doors shut, going up
    private const float LastRideSeconds = 1.3f; // after the last storey: then the next game
    private const float ShutBehind = 6f;        // the first elevator shuts once the player is this far (m)

    private enum Step { Ride, Open, Cross, Shut }

    private System.Random random;
    private Step step;
    private float rideLeft, boarded;
    private bool moved, leaving;
    private int tries;

    protected override string StageId => "ledfloor";
    protected override string StageTitle => "도시 2 · 빛나는 바닥";
    protected override string ChapterSubtitle => "빌딩 엘리베이터";
    protected override string ChapterStory => "층마다 긴 복도의 바닥 전체가 화면처럼 빛나고, 맞은편 끝에 또 하나의 엘리베이터가 서 있다.";
    protected override string ContinueCaption => "엘리베이터가 맨 위층에 멈춘다 — 문 너머는 거울로 가득한 방";
    protected override string RegionClearText => "도시의 보물을 찾았다! 지역 클리어";
    protected override string Hint => "GREEN FLOOR: SAFE  ·  RED FLOOR: BACK TO THE ELEVATOR";

    protected override string PlayingStatus => step == Step.Ride
        ? Loc.F("FLOOR {0}/{1}  ·  GOING UP", floor.Round + 1, LedFloor.HallCount)
        : Loc.F("FLOOR {0}/{1}  ·  ELEVATOR {2} m", floor.Round + 1, LedFloor.HallCount,
            Mathf.CeilToInt(floor.MetresToExit(actor.transform.position)));

    protected override void ApplyDifficulty(NaWaBaDifficulty difficulty) => ledSpeed = difficulty.CityLedSpeed;

    protected override bool Setup()
    {
        if (floor == null) floor = FindInScene<LedFloor>();
        if (floor == null || !floor.Ready)
        {
            Debug.LogError("LedFloorStageController: LED 바닥이 없습니다. 'NaWaBa > 도시 빛나는 바닥 만들기 (Stage_LedFloor)'를 실행하세요.", this);
            return false;
        }
        // Here, not only in the scene's camera: the intro resets the camera before the camera's own
        // Awake has read its tilt, which would leave it level (also on a game player's PC).
        ClimbCameraController view = FindInScene<ClimbCameraController>();
        if (view != null) view.DefaultPitch = viewPitch;
        TrapClock.Time = 0f;
        TrapClock.Delta = 0f;
        random = new System.Random(System.Environment.TickCount);
        for (int i = 0; i < LedFloor.HallCount; i++)
        {
            LedFloor.Hall hall = floor.At(i);
            hall.entry.Open = 0f;
            hall.exit.Open = 0f;
            hall.entry.ShowSign(i);
            hall.exit.ShowSign(i);
        }
        return true;
    }

    // The game starts inside the elevator, on its way: no camera flight. It opens once the title card is gone.
    protected override void OnIntroDone()
    {
        floor.Round = 0;
        floor.Mode = LedFloor.FloorMode.Calm;
        actor.SetRespawnPoint(floor.Current.entry.Inside.position + Vector3.up * 0.05f, floor.Current.frame.rotation);
        floor.Current.entry.Riding = true;
        step = Step.Ride;
        rideLeft = RideSeconds * 0.5f;
        moved = true;
    }

    private void StartStorey() => floor.Begin(floor.Round, random.Next(1, 1000000), ledSpeed);

    protected override void OnPausedChanged(bool paused) => TrapClock.Delta = 0f;
    protected override void OnStageDisabled() => TrapClock.Delta = 0f;

    protected override void Tick(float dt)
    {
        TrapClock.Delta = dt * ledSpeed;
        TrapClock.Time += TrapClock.Delta;
        LedFloor.Hall hall = floor.Current;
        switch (step)
        {
            case Step.Ride:
                TickRide(dt, hall);
                break;
            case Step.Open:
                hall.entry.Open = Mathf.MoveTowards(hall.entry.Open, 1f, dt / DoorSeconds);
                if (hall.entry.Open >= 1f) step = Step.Cross;
                break;
            case Step.Cross:
                float walked = floor.HalfLength * 2f - floor.MetresToExit(actor.transform.position);
                if (walked > ShutBehind && hall.entry.Open >= 1f) StageSound.PlayAt(NaWaBaSfx.DoorClose, hall.entry.Inside.position, 0.7f);
                if (walked > ShutBehind || hall.entry.Open < 1f)
                    hall.entry.Open = Mathf.MoveTowards(hall.entry.Open, 0f, dt / DoorSeconds);
                if (floor.FirstWaveOver && hall.exit.Open <= 0f) StageSound.PlayAt(NaWaBaSfx.Tone, hall.exit.Inside.position, 1f);
                hall.exit.Open = Mathf.MoveTowards(hall.exit.Open, floor.FirstWaveOver ? 1f : 0f, dt / DoorSeconds);
                boarded = InCar(hall.exit) ? boarded + dt : 0f;
                if (boarded < 0.2f) break;
                step = Step.Shut;
                StageSound.Play(NaWaBaSfx.DoorClose);
                break;
            case Step.Shut:
                // Stepped out again before the doors met: they open again.
                if (!InCar(hall.exit))
                {
                    boarded = 0f;
                    step = Step.Cross;
                    break;
                }
                hall.exit.Open = Mathf.MoveTowards(hall.exit.Open, 0f, dt / DoorSeconds);
                if (hall.exit.Open <= 0f) StoreyDone(hall);
                break;
        }
    }

    private bool InCar(CityElevatorCar car)
    {
        Vector3 p = car.Inside.InverseTransformPoint(actor.transform.position);
        return Mathf.Abs(p.x) < 1.9f && Mathf.Abs(p.z) < 1.2f && Mathf.Abs(p.y) < 2.5f;
    }

    private void StoreyDone(LedFloor.Hall hall)
    {
        int done = floor.Round + 1;
        floor.Mode = LedFloor.FloorMode.Calm;
        hall.exit.Riding = true;
        leaving = done >= LedFloor.HallCount;
        hall.exit.ShowSign(done);       // the last sign = the treasure's mark
        step = Step.Ride;
        rideLeft = leaving ? LastRideSeconds : RideSeconds;
        moved = false;
        boarded = 0f;
        StageSound.Play(NaWaBaSfx.Checkpoint);
        RunRecord.Player player = RunRecord.Current(gateway);
        Report("checkpoint", $"{player.Name} 빛나는 바닥 {done}층 통과! ({done}/{LedFloor.HallCount})");
    }

    private void TickRide(float dt, LedFloor.Hall hall)
    {
        rideLeft -= dt;
        if (leaving)
        {
            // The car keeps humming behind shut doors until the next game takes over.
            if (rideLeft <= 0f) Clear(tries > 0 ? $" ({tries + 1}번째 도전)" : "");
            return;
        }
        if (!moved && rideLeft <= RideSeconds * 0.5f)
        {
            moved = true;
            MoveUp(hall, floor.At(floor.Round + 1));
            return;
        }
        if (rideLeft > 0f || StageChapter.Showing) return;
        hall.entry.Riding = false;
        StageSound.Play(NaWaBaSfx.Tone, 0.8f, 1.6f);
        Show(Loc.F("FLOOR {0}", floor.Round + 1), 1.5f);
        StartStorey();
        step = Step.Open;
    }

    // Behind shut doors: the same spot of the next storey's elevator, which looks the same inside.
    // Nobody turns round: it opens on the other side.
    private void MoveUp(LedFloor.Hall from, LedFloor.Hall to)
    {
        from.exit.Riding = false;
        Vector3 offset = from.frame.InverseTransformDirection(actor.transform.position - from.exit.Inside.position);
        offset = new Vector3(Mathf.Clamp(offset.x, -1.4f, 1.4f), Mathf.Max(0.03f, offset.y), Mathf.Clamp(offset.z, -1.2f, 1.2f));
        Quaternion turn = to.frame.rotation * Quaternion.Inverse(from.frame.rotation);
        Vector3 there = to.entry.Inside.position + to.frame.TransformDirection(offset);
        Quaternion facing = turn * actor.transform.rotation;
        if (actor.Mirrored)
        {
            // Following a game player's PC: a respawn there moves their character too.
            actor.SetRespawnPoint(there, facing);
            actor.Respawn();
        }
        else actor.TeleportTo(there, facing);
        to.entry.Riding = true;
        floor.Round++;
        LearnHint(Hint);
        actor.SetRespawnPoint(to.entry.Inside.position + Vector3.up * 0.05f, to.frame.rotation);
    }

    // Red under the player (here, or reported by a game player's PC): this storey again.
    public void OnRedTouched()
    {
        if (phase != Phase.Playing || handoff.Paused || step == Step.Ride || step == Step.Shut ||
            floor.Mode != LedFloor.FloorMode.Running) return;
        tries++;
        RunRecord.Player player = RunRecord.NoteFail(gateway);
        Report("failed", $"{player.Name} 빨간 바닥에 닿았다! {floor.Round + 1}층 엘리베이터에서 다시");
        StageChapter.Blink(0.35f);
        actor.Respawn();
        if (followCamera != null) followCamera.ResetBehindTarget();
        Show("RED FLOOR! BACK TO THE ELEVATOR", 2f);
        floor.Current.entry.Open = 1f;
        boarded = 0f;
        step = Step.Cross;
        StartStorey();
    }
}
