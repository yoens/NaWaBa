using System.Collections.Generic;
using UnityEngine;

// Region 3 (숲, code region 2), game 3: the ruin's water channels. The great stone door is moved
// by water, but the channels are out of line and no water reaches it. Jump next to a channel
// piece to turn it 90°; the water runs at once as far as the pieces connect. The first section
// teaches it with one water wheel; the last one must split the water to both wheels beside the
// door, which then sinks. Wrong connections never fail; the blue plate resets a section.
// Control can change hands at any time (everything stops meanwhile).
// Difficulty: how many sections are played (aqueductSections 2..4; skipped middle sections
// start solved, their gates open).
[DefaultExecutionOrder(-100)]
public class AqueductStageController : ForestStageBase
{
    [Header("Course (set by the builder)")]
    [SerializeField] private RuinDoor greatDoor;
    [SerializeField] private Transform doorView;      // where the clear shot looks from

    [Header("Rules")]
    [SerializeField, Range(2, 4)] private int sectionsToPlay = 3;
    [SerializeField, Min(0.5f)] private float turnReach = 1.7f;

    private readonly List<AqueductGrid> grids = new List<AqueductGrid>();
    private bool prepared, doorOpened;
    private AqueductPipe aimed;
    private Transform marker;

    protected override string StageId => "aqueduct";
    protected override string StageTitle => "숲 3 · 유적 수로";
    protected override string ChapterSubtitle => "보물방 입구 열기";
    protected override string ChapterStory => "석문은 물의 힘으로 움직인다. 어긋난 수로를 돌려 물레를 깨우자.";
    protected override string ContinueCaption => "석문이 열렸다 — 안쪽은 여러 방으로 이어진 봉인 통로";
    protected override string IntroStatus => "MAKE THE WATER FLOW!\n(SPACE: SKIP)";
    protected override string Hint => "JUMP NEXT TO A CHANNEL: TURN IT  ·  BLUE PLATE: RESET";

    protected override string PlayingStatus
    {
        get
        {
            if (doorOpened) return "THE STONE DOOR IS OPEN!";
            int solved = 0, played = 0;
            foreach (AqueductGrid g in grids) if (Played(g)) { played++; if (g.Solved) solved++; }
            AqueductGrid current = Current;
            string wheels = current != null && current.WheelCount > 1 ? Loc.F("  WHEELS {0}/{1}", current.PoweredCount, current.WheelCount) : "";
            return Loc.F("WATER WAY {0}/{1}{2}", Mathf.Min(solved + 1, played), played, wheels);
        }
    }

    private bool Played(AqueductGrid g) => g.Rank <= sectionsToPlay - 2;

    private AqueductGrid Current
    {
        get
        {
            foreach (AqueductGrid g in grids) if (Played(g) && !g.Solved) return g;
            return null;
        }
    }

    protected override void ApplyDifficulty(NaWaBaDifficulty difficulty) => sectionsToPlay = difficulty.AqueductSections;

    protected override bool Setup()
    {
        grids.AddRange(AllInScene<AqueductGrid>());
        if (grids.Count == 0)
        {
            Debug.LogError("AqueductStageController: 수로 퍼즐이 없습니다. 'NaWaBa > 숲 유적 수로 만들기 (Stage_Aqueduct)'를 실행하세요.", this);
            return false;
        }
        return true;
    }

    protected override void OnStageEnabled()
    {
        actor.JumpPressed += OnJump;
        foreach (AqueductGrid g in grids) g.SolvedNow += OnSolved;
        if (marker == null) marker = BuildMarker();
    }

    protected override void OnStageDisabled()
    {
        if (actor != null) actor.JumpPressed -= OnJump;
        foreach (AqueductGrid g in grids) if (g != null) g.SolvedNow -= OnSolved;
        if (marker != null) marker.gameObject.SetActive(false);
    }

    private void Start()
    {
        if (!Initialized || prepared) return;
        prepared = true;
        foreach (AqueductGrid g in grids)
            if (!Played(g)) g.PresetSolved();
        Debug.Log($"[Aqueduct] playing {grids.FindAll(Played).Count} of {grids.Count} sections", this);
    }

    // The great door -> the sections (last first) -> the player.
    protected override List<Vector3> IntroRoute()
    {
        var route = new List<Vector3>();
        if (greatDoor != null) route.Add(greatDoor.transform.position);
        for (int i = grids.Count - 1; i >= 0; i--) route.Add(grids[i].transform.position);
        route.Add(actor.transform.position);
        return route;
    }

    protected override void OnPausedChanged(bool paused)
    {
        foreach (AqueductGrid g in grids) g.Frozen = paused;
        if (greatDoor != null) greatDoor.Frozen = paused;
    }

    protected override void Tick(float dt)
    {
        aimed = Nearest();
        if (marker == null) return;
        marker.gameObject.SetActive(aimed != null);
        if (aimed != null)
        {
            // A small spinning gem over the piece a jump would turn.
            marker.position = aimed.transform.position + Vector3.up * (1.5f + Mathf.Sin(Time.time * 5f) * 0.12f);
            marker.rotation = Quaternion.Euler(45f, Time.time * 120f, 45f);
        }
    }

    private AqueductPipe Nearest()
    {
        AqueductPipe best = null;
        float bestSq = turnReach * turnReach;
        Vector3 p = actor.transform.position;
        foreach (AqueductGrid g in grids)
        {
            if (g.Solved || !Played(g)) continue;
            foreach (AqueductPipe pipe in g.Pieces)
            {
                if (!pipe.Rotatable) continue;
                Vector3 d = pipe.transform.position - p;
                d.y = 0f;
                if (d.sqrMagnitude < bestSq) { bestSq = d.sqrMagnitude; best = pipe; }
            }
        }
        return best;
    }

    private void OnJump()
    {
        if (phase != Phase.Playing || handoff.Paused || IntroPlaying) return;
        AqueductPipe pipe = Nearest();
        if (pipe != null) pipe.Grid.TryTurn(pipe);
    }

    public void OnGridReset(AqueductGrid grid)
    {
        if (phase == Phase.Playing) Show("CHANNELS RESET");
    }

    private void OnSolved(AqueductGrid grid)
    {
        if (!isActiveAndEnabled) return;
        RunRecord.Player player = RunRecord.Current(gateway);
        actor.SetRespawnPoint(actor.transform.position, actor.transform.rotation);
        if (Current == null)
        {
            doorOpened = true;
            if (greatDoor != null) greatDoor.Open();
            Show("THE WHEELS TURN... THE STONE DOOR OPENS!", 3f);
            NaWaBaAudio.Play(NaWaBaSfx.Checkpoint);
            Report("checkpoint", $"{player.Name} 마지막 물길을 이었다! 석문이 열립니다");
        }
        else
        {
            Show("THE WHEEL TURNS! A GATE OPENS", 2.5f);
            NaWaBaAudio.Play(NaWaBaSfx.Checkpoint);
            Report("checkpoint", $"{player.Name} 물레 작동! ({grid.Label})");
        }
        Debug.Log($"[Aqueduct] {grid.name} solved by {player.Name}", this);
    }

    // Called by AqueductExit.
    public void OnExitReached()
    {
        if (phase != Phase.Playing || handoff.Paused || !doorOpened) return;
        Clear();
    }

    protected override void OnClearOutro()
    {
        if (followCamera == null || greatDoor == null) return;
        Vector3 inside = greatDoor.transform.position + greatDoor.transform.forward * 8f + Vector3.up * 1.5f;
        Vector3 eye = doorView != null ? doorView.position : actor.transform.position - actor.transform.forward * 5f + Vector3.up * 3f;
        StageOutroShot.For(followCamera).Play(eye, inside, 2f, nextStageDelay, followCamera, false, false, null);
    }

    private Transform BuildMarker()
    {
        GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ring.name = "Channel Marker";
        ring.transform.localScale = Vector3.one * 0.35f;
        Destroy(ring.GetComponent<Collider>());
        RuntimeMaterials.Paint(ring.GetComponent<Renderer>(), new Color(1f, 0.9f, 0.35f));
        ring.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ring.SetActive(false);
        return ring.transform;
    }
}
