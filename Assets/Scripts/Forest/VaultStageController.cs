using System.Collections.Generic;
using UnityEngine;

// Region 3 (숲, code region 2), game 4 - the region's last: a buried jungle temple behind the
// stone door. Four rooms, all solved from pictures only (no reading, no colours needed); every
// room follows the same rule: look -> work the devices (floor buttons) -> pull the lever (jump
// next to it) to give the answer.
//   1 growth mural   - turn 4 slabs to the mural's order (seed, sprout, small tree, blooming tree;
//                      the water groove starts at the first scene). Water runs, a flower blooms.
//   2 shadow devices - turn each statue until its shadow fits the outline: its lamp lights and a
//                      hidden emblem shows (wave / leaf / sun). Each device has 1-3 dots; enter
//                      the emblems in dot order at the exit (wave, leaf, sun).
//   3 guardians      - reliefs show snake in waves, monkey holding a leaf, bird before the sun;
//                      set each statue's tablet to its emblem. The middle statue slides aside:
//                      the last mural (sun, wave, leaf from top to bottom, a light falls down it).
//   4 last seal      - bird / monkey / snake buttons: the last mural's order through the guardian
//                      links = bird, snake, monkey. Roots pull back, the treasure door opens.
// Wrong lever: back to this game's entrance; doors, devices and found emblems reset, puzzles and
// answers stay (earlier games are not replayed, a door opening already seen is quick).
// Chest -> treasure effect -> region result -> the next region opens on the map.
// Control can change hands at any time except during the short "wrong answer" return.
[DefaultExecutionOrder(-100)]
public class VaultStageController : ForestStageBase
{
    [Header("Course (set by the builder)")]
    [SerializeField] private RuinDoor treasureWall;
    [SerializeField] private VaultTreasure treasure;

    [Header("Rules")]
    [SerializeField, Min(0.5f)] private float wrongPause = 1.4f;
    [SerializeField, Min(0f)] private float treasureDelay = 2.5f;

    private readonly List<VaultPuzzle> puzzles = new List<VaultPuzzle>();
    private readonly List<VaultSelector> allSelectors = new List<VaultSelector>();
    private readonly List<VaultReveal> allReveals = new List<VaultReveal>();
    private VaultLever lever;
    private float wrongLeft = -1f, treasureLeft = -1f;
    private bool resetDone;
    private int tries = 1;

    protected override string StageId => "vault";
    protected override string StageTitle => "숲 4 · 보물방";
    protected override string ChapterSubtitle => "석문 안쪽의 신전";
    protected override string ChapterStory => "벽마다 오래된 그림이 새겨진 신전. 어딘가에 숲의 보물이 있다.";
    protected override string ContinueCaption => "";
    protected override TreasureChestFx ReturnTreasure => treasure != null ? treasure.GetComponent<TreasureChestFx>() : null;
    protected override string RegionClearText => "유적의 보물을 찾았다! 숲 지역 클리어";
    protected override string Hint => lever != null
        ? "JUMP NEXT TO THE LEVER: ANSWER"
        : "JUMP ON A BUTTON: TURN / CHOOSE  ·  X BUTTON: CLEAR  ·  JUMP NEXT TO THE LEVER: ANSWER";
    protected override bool HoldActor => wrongLeft > 0f || treasureLeft > 0f;
    protected override bool ApprovalAllowedNow => wrongLeft <= 0f && treasureLeft <= 0f;

    private VaultPuzzle Current
    {
        get
        {
            foreach (VaultPuzzle p in puzzles) if (!p.Solved) return p;
            return null;
        }
    }

    protected override string PlayingStatus
    {
        get
        {
            if (treasureLeft > 0f) return "TREASURE!";
            if (wrongLeft > 0f) return "WRONG!\nBACK TO THE ENTRANCE...";
            VaultPuzzle current = Current;
            if (current == null) return "THE LAST SEAL IS OPEN!";
            return Loc.F("SEAL {0}/{1}", puzzles.IndexOf(current) + 1, puzzles.Count) + (tries > 1 ? Loc.F("  (TRY {0})", tries) : "");
        }
    }

    protected override bool Setup()
    {
        puzzles.AddRange(AllInScene<VaultPuzzle>());
        allSelectors.AddRange(AllInScene<VaultSelector>());
        allReveals.AddRange(AllInScene<VaultReveal>());
        if (treasure == null) treasure = FindInScene<VaultTreasure>();
        if (puzzles.Count == 0 || treasure == null)
        {
            Debug.LogError("VaultStageController: 봉인 방이나 보물이 없습니다. 'NaWaBa > 숲 보물방 만들기 (Stage_Vault)'를 실행하세요.", this);
            return false;
        }
        return true;
    }

    protected override void OnStageEnabled()
    {
        actor.JumpPressed += OnJump;
        wrongLeft = treasureLeft = -1f;
        lever = null;
    }

    protected override void OnStageDisabled()
    {
        if (actor != null) actor.JumpPressed -= OnJump;
    }

    // Treasure -> rooms (last first) -> the player at the entrance.
    protected override List<Vector3> IntroRoute()
    {
        var route = new List<Vector3> { treasure.transform.position };
        for (int i = puzzles.Count - 1; i >= 0; i--) route.Add(puzzles[i].transform.position);
        route.Add(actor.transform.position);
        return route;
    }

    protected override void OnPausedChanged(bool paused)
    {
        foreach (VaultPuzzle p in puzzles) if (p.Door != null) p.Door.Frozen = paused;
        foreach (VaultSelector s in allSelectors) s.Frozen = paused;
        foreach (VaultReveal r in allReveals) r.Frozen = paused;
        if (treasureWall != null) treasureWall.Frozen = paused;
    }

    protected override void Tick(float dt)
    {
        if (treasureLeft > 0f)
        {
            treasureLeft -= dt;
            if (treasureLeft <= 0f) Clear();
            return;
        }
        if (wrongLeft > 0f)
        {
            wrongLeft -= dt;
            // Black for a moment, then everything is back as at the start of this game.
            if (!resetDone && wrongLeft <= 0.45f)
            {
                resetDone = true;
                StageChapter.Blink(0.5f);
                ResetTry();
            }
        }
    }

    // Called by VaultSwitch.
    public void OnSwitchPressed(VaultSwitch s)
    {
        if (phase != Phase.Playing || handoff.Paused || HoldActor) return;
        if (s.Puzzle != null && s.Puzzle.Solved) return;   // a solved room's devices stay as they are
        if (s.Selector != null)
        {
            s.Selector.Turn();
            s.Flash();
            return;
        }
        if (s.Puzzle == null || s.Puzzle != Current) return;
        if (s.Clears)
        {
            // Empties the entered pictures (the only way to change a full entry).
            if (s.Puzzle.ClearEntry()) NaWaBaAudio.Play(NaWaBaSfx.Select);
            s.Flash();
            return;
        }
        if (s.Symbol < 0) return;
        if (s.Puzzle.IsFull)
        {
            Show("FULL · X BUTTON: CLEAR");
            return;
        }
        s.Puzzle.Enter(s.Symbol);
        s.Flash();
    }

    // Called by VaultLever (standing next to it).
    public void SetLever(VaultLever l) => lever = l;
    public void ClearLever(VaultLever l) { if (lever == l) lever = null; }

    private void OnJump()
    {
        if (phase != Phase.Playing || handoff.Paused || IntroPlaying || HoldActor || lever == null) return;
        lever.Pull();
        VaultPuzzle puzzle = lever.Puzzle;
        if (puzzle != null && puzzle == Current) Answer(puzzle);
    }

    private void Answer(VaultPuzzle puzzle)
    {
        if (!puzzle.IsComplete)
        {
            Show("...");
            return;
        }
        RunRecord.Player player = RunRecord.Current(gateway);
        string given = puzzle.InputText();
        if (puzzle.Confirm())
        {
            bool last = Current == null;
            Show(last ? "THE LAST SEAL BREAKS!" : "THE SEAL OPENS!", 2.5f);
            NaWaBaAudio.Play(NaWaBaSfx.Checkpoint);
            Report("checkpoint", last
                ? $"{player.Name} 마지막 봉인을 풀었다! 보물로 가는 문이 열립니다"
                : $"{player.Name} 봉인 {puzzles.IndexOf(puzzle) + 1}/{puzzles.Count} 해제! ({puzzle.Label})");
            if (last && treasureWall != null) treasureWall.Open();
            Debug.Log($"[Vault] {puzzle.name} solved by {player.Name}: {given}", this);
            return;
        }
        // Wrong: back to this game's entrance (never to an earlier game).
        RunRecord.NoteFail(gateway);
        Report("failed", $"{player.Name}의 답이 틀렸다 ({puzzle.Label}) — 보물방 입구로! 문제와 답은 그대로");
        Debug.Log($"[Vault] wrong answer in {puzzle.name} by {player.Name}: {given}", this);
        wrongLeft = wrongPause;
        resetDone = false;
    }

    private void ResetTry()
    {
        tries++;
        foreach (VaultPuzzle p in puzzles) p.ResetAll();
        foreach (VaultSelector s in allSelectors) s.ResetValue();      // the shadow statues too
        foreach (VaultReveal r in allReveals) r.ResetState();
        if (treasureWall != null) treasureWall.Close();
        lever = null;
        actor.RespawnAtStart();
        if (followCamera != null) followCamera.ResetBehindTarget();
    }

    // Called by VaultTreasure.
    public void OnTreasureReached(VaultTreasure chest)
    {
        if (phase != Phase.Playing || handoff.Paused || HoldActor || Current != null) return;
        treasureLeft = treasureDelay;
        chest.Open();
        if (treasureLeft <= 0f) Clear();
    }
}
