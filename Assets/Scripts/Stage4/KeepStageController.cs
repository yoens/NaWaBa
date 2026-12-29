using System.Collections.Generic;
using TMPro;
using UnityEngine;

// Stage 4 (inside the castle): trap corridors. Walk through the castle to the exit past
// swinging axes, saws, floor spikes and arrow traps. A hit sends the player back to the
// last checkpoint (Hard: to the entrance). Control can change hands any time; all traps
// freeze during the handoff. Reaching the exit ends the run (or moves on to the next stage).
// Time limit (user request 2026-11-30, by difficulty: keepTimeLimit): the clock runs while
// playing (also while knocked down), stops for the intro, handoffs and the treasure. Running out
// = back to the entrance with the whole time again, checkpoints reset.
// The end of the region (2026-12-11 user request): after the treasure, TreasureReturnShot carries
// the chest back to the lobby sky ship, then the result screen.
[DefaultExecutionOrder(-100)]
public class KeepStageController : MonoBehaviour, IStageFlow, ITrapStage
{
    [Header("Connections (auto-found when empty)")]
    [SerializeField] private ClimbActorController actor;
    [SerializeField] private InputRouter inputRouter;
    [SerializeField] private RemoteInputGateway gateway;
    [SerializeField] private TMP_Text statusText;

    [Header("Web display")]
    [SerializeField] private string stageId = "keep";
    [SerializeField] private string stageName = "4 · 성 안 함정 복도";

    [Header("Rules (difficulty overrides trap speed and respawn)")]
    [SerializeField, Range(0.3f, 3f)] private float trapSpeed = 1f;
    [SerializeField] private bool respawnAtEntrance;            // off = last checkpoint
    [SerializeField, Range(30f, 300f)] private float timeLimit = 120f;
    [SerializeField, Min(0.2f)] private float timeOverPause = 2.5f;
    [SerializeField, Min(0f)] private float hitFreeze = 1f;     // seconds frozen after a hit
    [SerializeField, Min(0f)] private float safeTime = 1f;      // no damage right after respawn
    [SerializeField, Min(0f)] private float hostResumeDelay = 1.5f;
    [SerializeField] private bool playIntro = true;
    [SerializeField, Min(0f)] private float nextStageDelay = 3f;
    [Tooltip("Seconds of the treasure effect at the exit chest (TreasureChestFx) before the clear.")]
    [SerializeField, Min(0f)] private float treasureDelay = 2.5f;

    [Header("After the run")]
    [SerializeField] private string newGameSceneName = "Stage_Dodge";
    [SerializeField] private string lobbySceneName = "Lobby";

    private const string StageControls = "move,jump,look";

    private enum State { Intro, Playing, Hit, TimeOver, Treasure, Returning, Finished, Advancing }

    private State state = State.Intro;
    private StageHandoff handoff;
    private StageIntroCamera intro;
    private RemoteInputSource stageRemoteInputSource;
    private readonly List<TrapCheckpoint> checkpoints = new List<TrapCheckpoint>();
    private int progress;
    private float timer, safeLeft, advanceLeft, elapsed;
    private bool initialized, usesPersistentGateway;
    private string nextScene = "";
    private string[] resultLines;
    private string statusLabel = "";
    private TreasureReturnShot returnShot;
    private RunRecord.Player returnPlayer;

    // Game players' PCs replay the treasure and the trip to the ship (KeepVisualSync).
    internal int ReturnFrame => returnShot != null ? returnShot.Frame : 0;
    private bool Done => state == State.Finished || state == State.Advancing || state == State.Returning;

    private bool IsSinglePlayer => GameSession.Mode != GameMode.Multiplayer;   // a game player (MultiplayerClient) plays locally too
    private bool IntroPlaying => intro != null && intro.IsPlaying;
    private float TimeLeft => Mathf.Max(0f, timeLimit - elapsed);

    private void Awake()
    {
        if (actor == null) actor = FindInScene<ClimbActorController>();
        if (inputRouter == null) inputRouter = FindInScene<InputRouter>();
        if (gateway == null) gateway = FindInScene<RemoteInputGateway>();
        if (actor == null || inputRouter == null)
        {
            Debug.LogError("KeepStageController: ClimbActorController와 InputRouter가 필요합니다.", this);
            enabled = false;
            return;
        }

        RemoteInputGateway configuredGateway = gateway;
        usesPersistentGateway = !IsSinglePlayer && configuredGateway != null &&
            configuredGateway.UsesGameSessionMode;
        if (usesPersistentGateway)
        {
            stageRemoteInputSource = configuredGateway.RemoteInputTarget;
            configuredGateway.enabled = false;
            gateway = RemoteInputGateway.ResolveForScene(configuredGateway);
            if (gateway == null || stageRemoteInputSource == null)
            {
                Debug.LogError("KeepStageController: 멀티플레이 세션을 찾을 수 없습니다. 로비에서 MULTI PLAY로 시작하세요.", this);
                usesPersistentGateway = false;
                gateway = null;
            }
        }

        NaWaBaDifficulty difficulty = GameSession.Difficulty;
        if (difficulty != null)
        {
            trapSpeed = difficulty.TrapSpeed;
            timeLimit = difficulty.KeepTimeLimit;
            respawnAtEntrance = !difficulty.UseCheckpoints;
            if (!string.IsNullOrEmpty(difficulty.WebLabel) && !stageName.Contains("("))
                stageName = $"{stageName} ({difficulty.WebLabel})";
        }

        foreach (TrapCheckpoint checkpoint in FindObjectsByType<TrapCheckpoint>(FindObjectsSortMode.None))
            if (checkpoint.gameObject.scene == gameObject.scene) checkpoints.Add(checkpoint);
        checkpoints.Sort((a, b) => a.Progress.CompareTo(b.Progress));
        if (FindInScene<KeepGoal>() == null)
            Debug.LogError("KeepStageController: 출구(KeepGoal)가 없습니다. " +
                "'NaWaBa > 성 내부 만들기 (Stage_Keep)'를 실행하고 씬을 저장하세요.", this);

        // Per-cell floor/wall boxes snag the player's box collider at their seams; merge them
        // unless the scene already has them merged (menu "NaWaBa/성 내부 충돌 합치기").
        // (Found through the exit: during a scene load Awake runs before scene.isLoaded is true.)
        KeepGoal exit = FindInScene<KeepGoal>();
        Transform keep = exit != null ? exit.transform.root : null;
        if (keep == null || keep.name != KeepCollision.RootName)
            Debug.LogWarning("[Keep] \"" + KeepCollision.RootName + "\" not found - collision boxes not merged.", this);
        else if (KeepCollision.IsMerged(keep))
            Debug.Log("[Keep] collision boxes already merged in the scene", this);
        else
        {
            KeepCollision.Result merged = KeepCollision.Merge(keep);
            Debug.Log($"[Keep] merged collision boxes {merged.before} -> {merged.after} (skipped {merged.skipped})", this);
        }
        KeepStuckProbe probe = actor.GetComponent<KeepStuckProbe>();
        if (probe == null) probe = actor.gameObject.AddComponent<KeepStuckProbe>();
        probe.Configure(inputRouter);

        TrapClock.Time = 0f;
        TrapClock.Delta = 0f;
        if (gateway != null) gateway.AllowRemoteApproval = false;
        handoff = new StageHandoff(usesPersistentGateway ? gateway : null, hostResumeDelay);
        initialized = true;
    }

    private void OnEnable()
    {
        if (!initialized) return;
        state = State.Intro;
        resultLines = null;
        progress = 0;
        elapsed = 0f;
        actor.ClearRespawnPoint();
        foreach (TrapCheckpoint checkpoint in checkpoints) checkpoint.MarkReached(false);
        handoff.Reset();
        actor.InputLocked = false;
        actor.Fell += OnFell;

        if (usesPersistentGateway)
        {
            bool carried = gateway.IsCarryingControl;
            if (gateway.BindStageInputs(inputRouter, stageRemoteInputSource, stageId, stageName, StageControls))
            {
                if (!carried) inputRouter.UseLocalInput();
                gateway.RemoteControlPreparing += OnRemotePreparing;
                gateway.RemoteControlStarted += OnRemoteStarted;
                gateway.RemoteControlEnded += OnRemoteEnded;
                if (carried) handoff.OnPreparing();
            }
            else
            {
                Debug.LogError("KeepStageController: 스테이지 입력을 멀티플레이 세션에 연결하지 못했습니다.", this);
                usesPersistentGateway = false;
            }
        }
        if (!usesPersistentGateway) inputRouter.UseLocalInput();

        actor.Frozen = true;
        ClimbCameraController followCamera = FindInScene<ClimbCameraController>();
        StageChapter.Arrive("4 · 성 안 함정 복도", "보물이 잠든 곳으로", "성 안 깊숙한 복도. 어딘가에 보물이 잠들어 있다.");
        intro = playIntro ? StageIntroCamera.For(followCamera) : null;
        // Over the walls, looking down into the halls: the route runs straight from checkpoint to
        // checkpoint, so a low flight went through the walls.
        if (intro != null) intro.SetShot(16f, 11f, 10f);
        if (intro != null) intro.Play(IntroRoute(), followCamera, OnIntroFinished);
        else OnIntroFinished();
    }

    private void OnDisable()
    {
        TrapClock.Delta = 0f;
        if (actor != null) actor.Fell -= OnFell;
        if (usesPersistentGateway && gateway != null)
        {
            gateway.RemoteControlPreparing -= OnRemotePreparing;
            gateway.RemoteControlStarted -= OnRemoteStarted;
            gateway.RemoteControlEnded -= OnRemoteEnded;
            gateway.AllowRemoteApproval = false;
            if (gateway.HasAuthority && !gateway.IsCarryingControl) gateway.ReclaimControl();
            gateway.UnbindStageInputs(inputRouter);
        }
        if (intro != null) intro.Skip();
        if (actor != null)
        {
            actor.Frozen = false;
            actor.InputLocked = false;
        }
        handoff?.Reset();
    }

    public void PrepareToLeave() => enabled = false;

    // Exit -> checkpoints (far to near) -> entrance.
    private List<Vector3> IntroRoute()
    {
        var route = new List<Vector3>();
        KeepGoal goal = FindInScene<KeepGoal>();
        if (goal != null) route.Add(goal.transform.position);
        for (int i = checkpoints.Count - 1; i >= 0; i--) route.Add(checkpoints[i].RespawnPosition);
        route.Add(actor.transform.position);
        return route;
    }

    private void OnIntroFinished()
    {
        if (!isActiveAndEnabled || state != State.Intro) return;
        state = State.Playing;
    }

    private void Update()
    {
        if (!initialized) return;
        float dt = Time.deltaTime;
        handoff.Tick(dt);

        bool done = Done;
        if (usesPersistentGateway)
            gateway.AllowRemoteApproval = gateway.isActiveAndEnabled && !done && inputRouter.isActiveAndEnabled;

        bool paused = handoff.Paused && !done;
        bool running = !paused && !IntroPlaying && !done;
        actor.Frozen = paused || IntroPlaying || done || state == State.Hit || state == State.TimeOver ||
                       state == State.Treasure;

        // Traps keep moving while the player is knocked down, but stop for handoffs.
        TrapClock.Delta = running ? dt * trapSpeed : 0f;
        TrapClock.Time += TrapClock.Delta;

        if (paused)
        {
            SetStatus(handoff.Label);
            return;
        }
        if (running && state == State.Playing) RunRecord.AddControlTime(gateway, dt);
        if (safeLeft > 0f) safeLeft -= dt;
        if (running && (state == State.Playing || state == State.Hit))
        {
            elapsed += dt;
            if (TimeLeft <= 0f) OnTimeOver();
        }

        switch (state)
        {
            case State.Intro:
                SetStatus("(SPACE: SKIP)");
                break;
            case State.Playing:
                int seconds = Mathf.CeilToInt(TimeLeft);
                SetStatus(progress > 0 ? Loc.F("TIME {0}s  ·  CHECKPOINT {1}/{2}", seconds, CheckpointNumber(), checkpoints.Count)
                                       : Loc.StageName(stageName) + "\n" + Loc.F("TIME {0}s", seconds));
                break;
            case State.TimeOver:
                timer -= dt;
                SetStatus("TIME OVER!\nBACK TO THE ENTRANCE");
                if (timer <= 0f) RestartFromEntrance();
                break;
            case State.Hit:
                timer -= dt;
                SetStatus("OUCH!");
                if (timer <= 0f) Respawn();
                break;
            case State.Treasure:
                timer -= dt;
                SetStatus("TREASURE!");
                if (timer <= 0f) ClearStage();
                break;
            case State.Advancing:
                advanceLeft -= dt;
                SetStatus(advanceLeft > 0f ? Loc.F("CLEAR!\nNEXT STAGE IN {0}", Mathf.CeilToInt(advanceLeft)) : "LOADING...");
                if (advanceLeft <= 0f && !StageSceneLoader.IsLoading &&
                    !StageSceneLoader.Load(nextScene, this, this, carryControl: true))
                    FinishRun(RunRecord.Current(gateway));
                break;
            case State.Returning:
                SetStatus(returnShot.Frame > 4 ? "(SPACE: SKIP)" : "");
                if (returnShot.Advance(dt)) FinishAfterReturn();
                break;
            case State.Finished:
                SetStatus("ALL CLEAR!");
                break;
        }
    }

    private int CheckpointNumber()
    {
        int number = 0;
        foreach (TrapCheckpoint checkpoint in checkpoints)
            if (checkpoint.Progress <= progress) number++;
        return number;
    }

    // ---------- traps, checkpoints, goal ----------

    // Called by TrapHazard when a trap touches the player.
    public void OnTrapHit(TrapHazard hazard)
    {
        if (state != State.Playing || handoff.Paused || IntroPlaying || safeLeft > 0f) return;
        RunRecord.Player player = RunRecord.NoteFail(gateway);
        state = State.Hit;
        timer = hitFreeze;
        Debug.Log($"[Keep] {player.Name} hit by {hazard.name}", this);
        if (usesPersistentGateway)
            gateway.ReportRunEvent("failed", respawnAtEntrance || progress == 0
                ? $"{player.Name} 함정에 걸림! 입구에서 다시 시작"
                : $"{player.Name} 함정에 걸림! 체크포인트 {CheckpointNumber()}에서 다시 시작");
    }

    private void OnTimeOver()
    {
        RunRecord.Player player = RunRecord.NoteFail(gateway);
        state = State.TimeOver;
        timer = timeOverPause;
        Debug.Log($"[Keep] {player.Name} ran out of time", this);
        if (usesPersistentGateway)
            gateway.ReportRunEvent("failed", $"{player.Name} 시간 초과! 입구에서 다시 시작");
    }

    // The whole time again from the entrance; checkpoints are reached again on the way.
    private void RestartFromEntrance()
    {
        progress = 0;
        foreach (TrapCheckpoint checkpoint in checkpoints) checkpoint.MarkReached(false);
        actor.ClearRespawnPoint();
        actor.RespawnAtStart();
        elapsed = 0f;
        safeLeft = safeTime;
        state = State.Playing;
    }

    private void Respawn()
    {
        if (respawnAtEntrance)
        {
            progress = 0;
            foreach (TrapCheckpoint checkpoint in checkpoints) checkpoint.MarkReached(false);
            actor.RespawnAtStart();
        }
        else actor.Respawn();
        safeLeft = safeTime;
        state = State.Playing;
    }

    // Called by TrapCheckpoint. True when it became the new respawn point.
    public bool ReachCheckpoint(TrapCheckpoint checkpoint)
    {
        if (state != State.Playing || respawnAtEntrance || checkpoint.Progress <= progress) return false;
        progress = checkpoint.Progress;
        actor.SetRespawnPoint(checkpoint.RespawnPosition, actor.transform.rotation);
        RunRecord.Player player = RunRecord.Current(gateway);
        Debug.Log($"[Keep] checkpoint {CheckpointNumber()} by {player.Name}", this);
        StageSound.Play(NaWaBaSfx.Checkpoint);
        if (usesPersistentGateway)
            gateway.ReportRunEvent("checkpoint", $"{player.Name} 체크포인트 {CheckpointNumber()}/{checkpoints.Count} 도착!");
        return true;
    }

    // Called by KeepGoal.
    public void OnReachedGoal()
    {
        if (state != State.Playing || handoff.Paused) return;
        TreasureChestFx treasure = FindInScene<TreasureChestFx>();
        if (treasure != null && !treasure.IsOpen && treasureDelay > 0f)
        {
            // The treasure moment first (coins, light), then the clear.
            state = State.Treasure;
            timer = treasureDelay;
            treasure.Open();
            return;
        }
        ClearStage();
    }

    private void ClearStage()
    {
        RunRecord.Player player = RunRecord.NoteClear(gateway, stageName);
        nextScene = StageSceneLoader.NextStage(gameObject.scene.name, "");
        if (StageSceneLoader.CanLoad(nextScene))
        {
            state = State.Advancing;
            advanceLeft = nextStageDelay;
            StageChapter.Continue("성의 보물을 지나 더 안쪽으로", nextStageDelay);
            if (usesPersistentGateway)
                gateway.ReportRunEvent("stage_cleared", $"{player.Name}님이 {stageName} 클리어! 다음 스테이지로 이동합니다");
            return;
        }
        StageSceneLoader.CompleteRegion(gameObject.scene.name, nextScene);
        if (BeginReturn(player)) return;
        FinishRun(player);
    }

    // The opened chest goes back to the lobby ship with the character before the result screen.
    private bool BeginReturn(RunRecord.Player player)
    {
        TreasureChestFx treasure = FindInScene<TreasureChestFx>();
        if (treasure == null || !treasure.IsOpen) return false;
        returnShot = TreasureReturnShot.Begin(FindInScene<ClimbCameraController>(), actor, treasure, true);
        if (returnShot == null) return false;
        returnPlayer = player;
        state = State.Returning;
        if (usesPersistentGateway)
            gateway.ReportRunEvent("stage_cleared", $"{player.Name}님이 보물을 배로 가져갑니다!");
        return true;
    }

    private void FinishAfterReturn()
    {
        FinishRun(returnPlayer);
        // The follow camera is off for the last shot and does not free the mouse: do it here so
        // the result buttons can be clicked.
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private void FinishRun(RunRecord.Player player)
    {
        state = State.Finished;
        RunRecord.Finish();
        resultLines = RunRecord.SummaryLines();
        StageSceneLoader.ResultShowing = true;
        Debug.Log("[Keep] ALL CLEAR, last: " + player.Name, this);
        if (usesPersistentGateway)
        {
            if (gateway.HasAuthority) gateway.EndRunControl();
            gateway.ReportRunEvent("run_result", $"성을 돌파했다! 전체 클리어 · 마지막: {player.Name}", resultLines);
        }
    }

    private void OnFell()
    {
        RunRecord.Player player = RunRecord.NoteFall(gateway);
        if (usesPersistentGateway) gateway.ReportRunEvent("fell", $"{player.Name} 추락! 다시 시작");
    }

    // ---------- handoff ----------

    private void OnRemotePreparing()
    {
        if (Done)
        {
            gateway.ReclaimControl();
            return;
        }
        handoff.OnPreparing();
    }

    private void OnRemoteStarted()
    {
        if (!handoff.Paused || !gateway.IsControlling || !inputRouter.IsRemoteControl)
        {
            gateway.ReclaimControl();
            return;
        }
        handoff.OnStarted();
        Debug.Log("[Keep] 원격 조작 시작: " + gateway.PlayerName, this);
    }

    private void OnRemoteEnded()
    {
        if (Done) handoff.Reset();
        else handoff.OnEnded();
        inputRouter.UseLocalInput();
    }

    // ---------- status and result ----------

    private void SetStatus(string text)
    {
        text = Loc.T(text);
        statusLabel = text;
        if (statusText != null && statusText.text != text) statusText.text = text;
    }

    private void OnGUI()
    {
        NaWaBaGUI.Begin();
        if (!initialized) return;
        if (statusText == null && !string.IsNullOrEmpty(statusLabel))
            NaWaBaGUI.Status(statusLabel);
        if (state != State.Finished || resultLines == null) return;

        switch (NaWaBaGUI.Result("ALL CLEAR!", RunRecord.DisplayLines()))
        {
            case 1: StageSceneLoader.LoadMap(this, this, newGameSceneName); break;
            case 2: StageSceneLoader.Load(lobbySceneName, this, this); break;
        }
    }


    private T FindInScene<T>() where T : Component
    {
        foreach (T candidate in FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (candidate.gameObject.scene == gameObject.scene) return candidate;
        return null;
    }
}
