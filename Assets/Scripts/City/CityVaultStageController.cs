using System.Collections.Generic;
using UnityEngine;

// Region 4 (도시, code region 3), game 4 - the last city game: the moving vault (사용자 기획
// 2026-12-03; 2026-12-03 피드백: set on the rooftops, running to the vault tower). Past the last
// mirror is a rooftop high over the city; the vault tower with its giant gold door stands ahead.
// At the first steps the roof behind starts falling away (always a few metres behind the furthest
// point reached - it never chases).
// One route (2026-12-28, user: longer and not simple, no forks), about 250 m in seven legs that turn at
// every corner roof: containers and scaffolding down, a ledge and signs up, shutters, (checkpoint)
// vanishing gondolas, crane platforms, a ramp to a narrow roof, the skybridge to the treasure.
// Rules decided by the user (2026-12-03): a fall fails, back to the start (or the checkpoint), no
// time limit, and the fallen floor is all there again for the new run. Control can change hands
// at any time (everything stops meanwhile).
// Difficulty (proposal): the speed of shelves, doors and tiles (cityVaultSpeed Easy 0.8 /
// Normal 1 / Hard 1.2).
[DefaultExecutionOrder(-100)]
public class CityVaultStageController : ForestStageBase
{
    [Header("Map (set by the builder)")]
    [Tooltip("The start: its origin, facing the first way (+Z).")]
    [SerializeField] private Transform runFrame;
    [Tooltip("The legs of the run, each facing its own way; local z = the distance along the whole run. " +
             "Empty = one straight run along Run Frame.")]
    [SerializeField] private Transform[] legs = new Transform[0];
    [SerializeField] private float[] legFrom = new float[0], legTo = new float[0];
    [SerializeField] private TreasureChestFx treasure;
    [Tooltip("The lamp on the checkpoint roof (empty = no checkpoint: a fall goes back to the start).")]
    [SerializeField] private CityLamp checkpoint;
    [Tooltip("The distance along the run where the checkpoint roof begins.")]
    [SerializeField] private float checkpointAlong;
    [SerializeField, Min(1f)] private float checkpointReach = 7.5f;

    [Header("Rules")]
    [SerializeField, Range(0.3f, 2f)] private float trapSpeed = 1f;
    [Tooltip("The floor falls this far (m) behind the furthest point reached.")]
    [SerializeField, Min(2f)] private float collapseBehind = 5f;
    [Tooltip("The collapse starts after the first steps (m along the run).")]
    [SerializeField, Min(0f)] private float collapseStart = 3f;
    [SerializeField, Min(0.5f)] private float treasureReach = 1.8f;
    [SerializeField, Min(0f)] private float treasureDelay = 2.5f;

    private const float LegHalfWidth = 11.5f;
    private float furthest, lastAlong;
    private bool opening;
    private float openLeft;
    private int runs = 1;

    public bool CheckpointReached { get; private set; }

    // Everything along the run below this has fallen (-1 = nothing yet).
    public float CollapsedTo { get; private set; } = -1f;

    protected override string StageId => "cityvault";
    protected override string StageTitle => "도시 4 · 움직이는 보물고";
    protected override string ChapterSubtitle => "도시 꼭대기";
    protected override string ChapterStory => "거울 너머는 도시 꼭대기의 옥상. 저 앞에 금고 빌딩이 보인다.";
    protected override string ContinueCaption => "";
    protected override string RegionClearText => "도시의 보물을 찾았다! 지역 클리어";
    protected override string Hint => "";
    protected override string FallText => CheckpointReached ? "추락! 체크포인트 옥상부터" : "추락! 첫 옥상부터";
    protected override bool HoldActor => opening;
    protected override TreasureChestFx ReturnTreasure => treasure;

    protected override string PlayingStatus =>
        opening ? "THE TREASURE!" : Loc.F("TO THE TREASURE {0} m", Mathf.Max(0, Mathf.CeilToInt(GoalAlong - Along(actor.transform.position, lastAlong))));

    private float GoalAlong => treasure != null ? Along(treasure.transform.position, 0f) : 100f;

    // How far along the run a place is. On a corner roof (between two legs), or off the course, it
    // is "otherwise": the last known distance, so a roof does not fall while the player is on it.
    private float Along(Vector3 world, float otherwise)
    {
        if (legs == null || legs.Length == 0) return runFrame.InverseTransformPoint(world).z;
        for (int i = 0; i < legs.Length; i++)
        {
            Vector3 p = legs[i].InverseTransformPoint(world);
            if (p.z >= legFrom[i] && p.z <= legTo[i] && Mathf.Abs(p.x) <= LegHalfWidth) return p.z;
        }
        return otherwise;
    }

    protected override void ApplyDifficulty(NaWaBaDifficulty difficulty) => trapSpeed = difficulty.CityVaultSpeed;

    protected override bool Setup()
    {
        if (runFrame == null || treasure == null || legs.Length != legFrom.Length || legs.Length != legTo.Length)
        {
            Debug.LogError("CityVaultStageController: 보물고가 없습니다. 'NaWaBa > 도시 움직이는 보물고 만들기 (Stage_CityVault)'를 실행하세요.", this);
            return false;
        }
        TrapClock.Time = 0f;
        TrapClock.Delta = 0f;
        ClimbMover.Paused = true;
        ClimbMover.SpeedScale = trapSpeed;
        return true;
    }

    protected override List<Vector3> IntroRoute() => new List<Vector3>
    {
        treasure.transform.position + Vector3.up * 3f + runFrame.forward * 3f,
        checkpoint != null ? checkpoint.transform.position + Vector3.up * 14f : runFrame.TransformPoint(new Vector3(0f, 8f, GoalAlong * 0.5f)),
        actor.transform.position,
    };

    // The crane platforms (ClimbMover) hold still whenever Tick does not run.
    protected override void OnPausedChanged(bool paused)
    {
        TrapClock.Delta = 0f;
        if (paused) ClimbMover.Paused = true;
    }

    protected override void OnStageDisabled()
    {
        TrapClock.Delta = 0f;
        ClimbMover.Paused = false;
        ClimbMover.SpeedScale = 1f;
    }

    // The checkpoint lamp (also called on game players' PCs, where this controller is off).
    public void ShowCheckpoint(bool reached)
    {
        CheckpointReached = reached;
        if (checkpoint == null) return;
        checkpoint.SetLit(reached);
        // In front of the lamp post, facing the gondolas. On a game player's PC too: a fall there puts
        // the runner straight back here instead of on the start roof until the host's answer comes.
        ClimbActorController who = actor != null ? actor : SceneIndex.Get<ClimbActorController>(0);
        if (reached && who != null)
            who.SetRespawnPoint(checkpoint.transform.TransformPoint(new Vector3(0f, 0.05f, 1.5f)), checkpoint.transform.rotation);
    }

    protected override void Tick(float dt)
    {
        TrapClock.Delta = dt * trapSpeed;
        TrapClock.Time += TrapClock.Delta;
        ClimbMover.Paused = false;
        if (opening)
        {
            openLeft -= dt;
            if (openLeft <= 0f) Clear(runs > 1 ? $" ({runs}번째 도전)" : "");
            return;
        }

        float along = lastAlong = Along(actor.transform.position, lastAlong);
        if (along > furthest) furthest = along;
        if (checkpoint != null && !CheckpointReached && actor.IsGrounded && AtCheckpoint()) ReachCheckpoint();
        if (furthest > collapseStart)
        {
            float to = furthest - collapseBehind;
            if (to > CollapsedTo)
            {
                CollapsedTo = to;
                CityCollapse.ShowUpTo(CollapsedTo);
            }
        }

        Vector3 d = treasure.transform.position - actor.transform.position;
        d.y = 0f;
        if (d.magnitude < treasureReach) OpenTreasure();
    }

    private bool AtCheckpoint()
    {
        Vector3 d = checkpoint.transform.position - actor.transform.position;
        d.y = 0f;
        return d.magnitude < checkpointReach;
    }

    private void ReachCheckpoint()
    {
        ShowCheckpoint(true);
        NaWaBaAudio.Play(NaWaBaSfx.Checkpoint);
        Show("CHECKPOINT ROOFTOP!", 2f);
        Report("checkpoint", $"{RunRecord.Current(gateway).Name} 체크포인트 옥상 도착!");
    }

    private void OpenTreasure()
    {
        opening = true;
        openLeft = treasureDelay;
        treasure.Open();
        RunRecord.Player player = RunRecord.Current(gateway);
        Report("checkpoint", $"{player.Name} 도시의 보물상자를 열었다!");
    }

    // A fall (here, or reported by a game player's PC): back to the start or the checkpoint roof, the
    // floor from there on whole again.
    protected override void OnFell()
    {
        runs++;
        furthest = lastAlong = CheckpointReached ? checkpointAlong : 0f;
        CollapsedTo = CheckpointReached ? checkpointAlong - collapseBehind : -1f;
        CityCollapse.ShowUpTo(CollapsedTo);
        Show(CheckpointReached ? "YOU FELL! BACK TO THE CHECKPOINT ROOFTOP" : "YOU FELL! BACK TO THE START", 2.4f);
        if (followCamera != null) followCamera.ResetBehindTarget();
    }
}
