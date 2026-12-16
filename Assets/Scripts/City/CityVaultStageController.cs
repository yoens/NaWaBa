using System.Collections.Generic;
using UnityEngine;

// Region 4 (도시, code region 3), game 4 - the last city game: the moving vault (사용자 기획
// 2026-12-03; 2026-12-03 피드백: set on the rooftops, running to the vault tower). Past the last
// mirror is a rooftop high over the city; the vault tower with its giant gold door stands ahead.
// At the first steps the roof behind starts falling away (always a few metres behind the furthest
// point reached - it never chases).
//   1 crane containers slide across a narrow girder between two roofs (pushed off = a fall),
//   2 security shutters on the next roof open for a moment one after another (wait, then go),
//   3 hanging gondolas over a gap vanish in turn (short jumps),
//   4 the skybridge to the vault tower's terrace and the treasure chest.
// Rules decided by the user (2026-12-03): a fall fails, back to the start (no checkpoints), no
// time limit, and the fallen floor is all there again for the new run. Control can change hands
// at any time (everything stops meanwhile).
// Difficulty (proposal): the speed of shelves, doors and tiles (cityVaultSpeed Easy 0.8 /
// Normal 1 / Hard 1.2).
[DefaultExecutionOrder(-100)]
public class CityVaultStageController : ForestStageBase
{
    [Header("Map (set by the builder)")]
    [Tooltip("The run goes along this object's +Z from its origin (the start).")]
    [SerializeField] private Transform runFrame;
    [SerializeField] private TreasureChestFx treasure;

    [Header("Rules")]
    [SerializeField, Range(0.3f, 2f)] private float trapSpeed = 1f;
    [Tooltip("The floor falls this far (m) behind the furthest point reached.")]
    [SerializeField, Min(2f)] private float collapseBehind = 5f;
    [Tooltip("The collapse starts after the first steps (m along the run).")]
    [SerializeField, Min(0f)] private float collapseStart = 3f;
    [SerializeField, Min(0.5f)] private float treasureReach = 1.8f;
    [SerializeField, Min(0f)] private float treasureDelay = 2.5f;

    private float furthest;
    private bool opening;
    private float openLeft;
    private int runs = 1;

    // Everything along the run below this has fallen (-1 = nothing yet).
    public float CollapsedTo { get; private set; } = -1f;

    protected override string StageId => "cityvault";
    protected override string StageTitle => "도시 4 · 움직이는 보물고";
    protected override string ChapterSubtitle => "도시 꼭대기";
    protected override string ChapterStory => "거울 너머는 도시 꼭대기의 옥상. 저 앞에 금고 빌딩이 보인다.";
    protected override string ContinueCaption => "";
    protected override string RegionClearText => "도시의 보물을 찾았다! 지역 클리어";
    protected override string Hint => "";
    protected override string FallText => "추락! 첫 옥상부터";
    protected override bool HoldActor => opening;
    protected override TreasureChestFx ReturnTreasure => treasure;

    protected override string PlayingStatus =>
        opening ? "THE TREASURE!" : Loc.F("TO THE TREASURE {0} m", Mathf.Max(0, Mathf.CeilToInt(GoalAlong - Along(actor.transform.position))));

    private float GoalAlong => treasure != null ? Along(treasure.transform.position) : 100f;

    private float Along(Vector3 world) => runFrame.InverseTransformPoint(world).z;

    protected override void ApplyDifficulty(NaWaBaDifficulty difficulty) => trapSpeed = difficulty.CityVaultSpeed;

    protected override bool Setup()
    {
        if (runFrame == null || treasure == null)
        {
            Debug.LogError("CityVaultStageController: 보물고가 없습니다. 'NaWaBa > 도시 움직이는 보물고 만들기 (Stage_CityVault)'를 실행하세요.", this);
            return false;
        }
        TrapClock.Time = 0f;
        TrapClock.Delta = 0f;
        return true;
    }

    protected override List<Vector3> IntroRoute() => new List<Vector3>
    {
        treasure.transform.position + Vector3.up * 3f + runFrame.forward * 3f,
        runFrame.TransformPoint(new Vector3(0f, 8f, GoalAlong * 0.5f)),
        actor.transform.position,
    };

    protected override void OnPausedChanged(bool paused) => TrapClock.Delta = 0f;
    protected override void OnStageDisabled() => TrapClock.Delta = 0f;

    protected override void Tick(float dt)
    {
        TrapClock.Delta = dt * trapSpeed;
        TrapClock.Time += TrapClock.Delta;
        if (opening)
        {
            openLeft -= dt;
            if (openLeft <= 0f) Clear(runs > 1 ? $" ({runs}번째 도전)" : "");
            return;
        }

        float along = Along(actor.transform.position);
        if (along > furthest) furthest = along;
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

    private void OpenTreasure()
    {
        opening = true;
        openLeft = treasureDelay;
        treasure.Open();
        RunRecord.Player player = RunRecord.Current(gateway);
        Report("checkpoint", $"{player.Name} 도시의 보물상자를 열었다!");
    }

    // A fall (here, or reported by a game player's PC): back to the start, the floor whole again.
    protected override void OnFell()
    {
        runs++;
        furthest = 0f;
        CollapsedTo = -1f;
        CityCollapse.ShowUpTo(CollapsedTo);
        Show("YOU FELL! BACK TO THE START", 2.4f);
        if (followCamera != null) followCamera.ResetBehindTarget();
    }
}
