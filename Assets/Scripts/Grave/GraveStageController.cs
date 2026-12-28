using System.Collections.Generic;
using TMPro;
using UnityEngine;

// Region 2 (무덤), game 1: the ghost patrol path. Walk through the graveyard to the crypt
// past ghosts that patrol fixed routes. Touching a ghost sends the player back to the last
// checkpoint (always, on every difficulty). Control can change hands any time; all ghosts
// freeze during the handoff. Reaching the crypt moves on to the next game of the region,
// or ends the run (result screen, then the world map) when it is the region's last game.
[DefaultExecutionOrder(-100)]
public class GraveStageController : MonoBehaviour, IStageFlow
{
    [Header("Connections (auto-found when empty)")]
    [SerializeField] private ClimbActorController actor;
    [SerializeField] private InputRouter inputRouter;
    [SerializeField] private RemoteInputGateway gateway;
    [SerializeField] private TMP_Text statusText;

    [Header("Web display")]
    [SerializeField] private string stageId = "grave";
    [SerializeField] private string stageName = "무덤 1 · 유령 순찰 길";

    [Header("Rules (difficulty overrides ghost speed)")]
    [SerializeField, Range(0.3f, 3f)] private float ghostSpeed = 1f;
    [SerializeField, Min(0f)] private float hitFreeze = 1f;     // seconds frozen after a hit
    [SerializeField, Min(0f)] private float safeTime = 1.5f;    // no hits right after respawn
    [SerializeField, Min(0f)] private float hostResumeDelay = 1.5f;
    [SerializeField] private bool playIntro = true;
    [SerializeField, Min(0f)] private float nextStageDelay = 3f;

    [Header("After the run")]
    [SerializeField] private string newGameSceneName = "Stage_Dodge";
    [SerializeField] private string lobbySceneName = "Lobby";

    private const string StageControls = "move,jump,look";

    private enum State { Intro, Playing, Hit, Finished, Advancing }

    private State state = State.Intro;
    private StageHandoff handoff;
    private StageIntroCamera intro;
    private GraveShipArrival arrival;
    internal int ArrivalFrame => arrival != null ? arrival.Frame : 0;
    private RemoteInputSource stageRemoteInputSource;
    private readonly List<GraveCheckpoint> checkpoints = new List<GraveCheckpoint>();
    private int progress;
    private float timer, safeLeft, advanceLeft;
    private bool initialized, usesPersistentGateway;
    private string nextScene = "";
    private string[] resultLines;
    private string statusLabel = "";
    // Clear: the camera looks down into the open-topped crypt, the player walks in through its
    // door and down the dark stairwell inside (the crypt descent starts by coming down those stairs).
    private CryptStairwell stairwell;
    private bool walkingIn;
    private readonly List<Vector3> walkPath = new List<Vector3>();
    private int walkLeg;
    private const float WalkInSpeed = 1.7f, WalkDownSpeed = 1.2f;

    private bool IsSinglePlayer => GameSession.Mode != GameMode.Multiplayer;   // a game player (MultiplayerClient) plays locally too
    private bool IntroPlaying => arrival != null || (intro != null && intro.IsPlaying);

    private void Awake()
    {
        if (actor == null) actor = FindInScene<ClimbActorController>();
        if (inputRouter == null) inputRouter = FindInScene<InputRouter>();
        if (gateway == null) gateway = FindInScene<RemoteInputGateway>();
        if (actor == null || inputRouter == null)
        {
            Debug.LogError("GraveStageController: ClimbActorController와 InputRouter가 필요합니다.", this);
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
                Debug.LogError("GraveStageController: 멀티플레이 세션을 찾을 수 없습니다. 로비에서 MULTI PLAY로 시작하세요.", this);
                usesPersistentGateway = false;
                gateway = null;
            }
        }

        NaWaBaDifficulty difficulty = GameSession.Difficulty;
        if (difficulty != null)
        {
            ghostSpeed = difficulty.GhostSpeed;
            if (!string.IsNullOrEmpty(difficulty.WebLabel) && !stageName.Contains("("))
                stageName = $"{stageName} ({difficulty.WebLabel})";
        }

        stairwell = CryptStairwell.Build(FindInScene<GraveGoal>());
        foreach (GraveCheckpoint checkpoint in FindObjectsByType<GraveCheckpoint>(FindObjectsSortMode.None))
            if (checkpoint.gameObject.scene == gameObject.scene) checkpoints.Add(checkpoint);
        checkpoints.Sort((a, b) => a.Progress.CompareTo(b.Progress));
        if (FindInScene<GraveGoal>() == null)
            Debug.LogError("GraveStageController: 도착 지점(GraveGoal)이 없습니다. " +
                "'NaWaBa > 무덤 유령 길 만들기 (Stage_Grave)'를 실행하세요.", this);

        // The run normally begins on the world map; this covers starting the scene directly.
        RunRecord.BeginRunIfIdle();
        GraveClock.Time = 0f;
        GraveClock.Delta = 0f;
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
        actor.ClearRespawnPoint();
        foreach (GraveCheckpoint checkpoint in checkpoints) checkpoint.MarkReached(false);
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
                Debug.LogError("GraveStageController: 스테이지 입력을 멀티플레이 세션에 연결하지 못했습니다.", this);
                usesPersistentGateway = false;
            }
        }
        if (!usesPersistentGateway) inputRouter.UseLocalInput();

        actor.Frozen = true;
        ClimbCameraController followCamera = FindInScene<ClimbCameraController>();
        if (GraveShipArrival.ConsumeRequest(gameObject.scene.name) && playIntro && followCamera != null)
            arrival = GraveShipArrival.Begin(followCamera, actor, true);
        if (arrival != null) return;
        ShowChapter();
        intro = playIntro ? StageIntroCamera.For(followCamera) : null;
        if (intro != null) intro.Play(IntroRoute(), followCamera, OnIntroFinished);
        else OnIntroFinished();
    }

    private void OnDisable()
    {
        GraveClock.Delta = 0f;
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
        if (arrival != null)
        {
            arrival.EndShot();
            arrival = null;
        }
        if (actor != null)
        {
            if (walkingIn) actor.ScriptedVelocity = null;
            actor.Frozen = false;
            actor.InputLocked = false;
        }
        walkingIn = false;
        handoff?.Reset();
    }

    public void PrepareToLeave() => enabled = false;

    // Crypt -> checkpoints (far to near) -> start.
    private List<Vector3> IntroRoute()
    {
        var route = new List<Vector3>();
        GraveGoal goal = FindInScene<GraveGoal>();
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

    private static void ShowChapter() =>
        StageChapter.Arrive("무덤 1 · 유령 순찰 길", "성 뒤편의 묘지", "성 뒤편의 밤 묘지. 유령들이 길을 돌고 있다.");

    private void Update()
    {
        if (!initialized) return;
        float dt = Time.deltaTime;
        handoff.Tick(dt);

        bool done = state == State.Finished || state == State.Advancing;
        if (usesPersistentGateway)
            gateway.AllowRemoteApproval = gateway.isActiveAndEnabled && !done && inputRouter.isActiveAndEnabled;

        bool paused = handoff.Paused && !done;
        bool arriving = arrival != null;
        if (!paused && arriving && arrival.Advance(dt))
        {
            arrival.EndShot();
            arrival = null;
            ShowChapter();
            OnIntroFinished();
        }
        // Ghosts patrol during the intro too (the watchers see the routes), but stop for handoffs.
        bool ghostsMove = !paused && !done;
        actor.Frozen = paused || arriving || IntroPlaying || done || state == State.Hit;
        GraveClock.Delta = ghostsMove ? dt * ghostSpeed : 0f;
        GraveClock.Time += GraveClock.Delta;

        if (paused)
        {
            SetStatus(handoff.Label);
            return;
        }
        if (state == State.Playing && !arriving) RunRecord.AddControlTime(gateway, dt);
        if (safeLeft > 0f) safeLeft -= dt;

        switch (state)
        {
            case State.Intro:
                SetStatus("(SPACE: SKIP)");
                break;
            case State.Playing:
                SetStatus(progress > 0 ? Loc.F("CHECKPOINT {0}/{1}", CheckpointNumber(), checkpoints.Count) : Loc.StageName(stageName));
                break;
            case State.Hit:
                timer -= dt;
                SetStatus("BOO!");
                if (timer <= 0f) Respawn();
                break;
            case State.Advancing:
                TickWalkIn(dt);
                advanceLeft -= dt;
                SetStatus(advanceLeft > 0f ? Loc.F("CLEAR!\nNEXT STAGE IN {0}", Mathf.CeilToInt(advanceLeft)) : "LOADING...");
                if (advanceLeft <= 0f && !StageSceneLoader.IsLoading &&
                    !StageSceneLoader.Load(nextScene, this, this, carryControl: true))
                    FinishRun(RunRecord.Current(gateway));
                break;
            case State.Finished:
                SetStatus("REGION CLEAR!");
                break;
        }
    }

    private int CheckpointNumber()
    {
        int number = 0;
        foreach (GraveCheckpoint checkpoint in checkpoints)
            if (checkpoint.Progress <= progress) number++;
        return number;
    }

    // ---------- ghosts, checkpoints, goal ----------

    // Called by GraveGhost when it touches the player.
    public void OnGhostHit(GraveGhost ghost)
    {
        if (state != State.Playing || handoff.Paused || IntroPlaying || safeLeft > 0f) return;
        RunRecord.Player player = RunRecord.NoteFail(gateway);
        state = State.Hit;
        timer = hitFreeze;
        Debug.Log($"[Grave] {player.Name} caught by {ghost.name}", this);
        if (usesPersistentGateway)
            gateway.ReportRunEvent("failed", progress == 0
                ? $"{player.Name} 유령에게 잡힘! 입구에서 다시 시작"
                : $"{player.Name} 유령에게 잡힘! 체크포인트 {CheckpointNumber()}에서 다시 시작");
    }

    private void Respawn()
    {
        actor.Respawn();
        safeLeft = safeTime;
        state = State.Playing;
    }

    // Called by GraveCheckpoint. True when it became the new respawn point.
    public bool ReachCheckpoint(GraveCheckpoint checkpoint)
    {
        if (state != State.Playing || checkpoint.Progress <= progress) return false;
        progress = checkpoint.Progress;
        actor.SetRespawnPoint(checkpoint.RespawnPosition, actor.transform.rotation);
        RunRecord.Player player = RunRecord.Current(gateway);
        Debug.Log($"[Grave] checkpoint {CheckpointNumber()} by {player.Name}", this);
        NaWaBaAudio.Play(NaWaBaSfx.Checkpoint);
        if (usesPersistentGateway)
            gateway.ReportRunEvent("checkpoint", $"{player.Name} 체크포인트 {CheckpointNumber()}/{checkpoints.Count} 도착!");
        return true;
    }

    // Called by GraveGoal.
    public void OnReachedGoal()
    {
        if (state != State.Playing || handoff.Paused) return;
        RunRecord.Player player = RunRecord.NoteClear(gateway, stageName);
        nextScene = StageSceneLoader.NextStage(gameObject.scene.name, "");
        if (StageSceneLoader.CanLoad(nextScene))
        {
            state = State.Advancing;
            advanceLeft = Mathf.Max(nextStageDelay, BeginWalkIn() + 0.4f);
            StageChapter.Continue("큰 무덤 문이 열렸다 — 계단 아래로 지하 갈림길이 이어진다", advanceLeft);
            if (usesPersistentGateway)
                gateway.ReportRunEvent("stage_cleared", $"{player.Name}님이 {stageName} 클리어! 다음 스테이지로 이동합니다");
            return;
        }
        StageSceneLoader.CompleteRegion(gameObject.scene.name, nextScene);
        FinishRun(player);
    }

    // The end shot: the camera looks down into the crypt (it has no roof) while the player walks
    // in through the door and down the stairwell. Returns how long the walk takes.
    // (A game player's runner is moved by its own PC: then only the shot.)
    private float BeginWalkIn()
    {
        if (stairwell == null) return 0f;
        stairwell.Open();
        ClimbCameraController followCamera = FindInScene<ClimbCameraController>();
        if (followCamera != null)
            StageOutroShot.For(followCamera).Play(stairwell.ViewFrom, stairwell.ViewAt, 1.3f, 30f, followCamera, false, false, null);
        if (actor.Mirrored) return 0f;

        walkPath.Clear();
        walkPath.AddRange(stairwell.PathFrom(actor.transform.position));
        walkLeg = 1;
        walkingIn = walkPath.Count > 1;
        float time = 0f;
        for (int i = 1; i < walkPath.Count; i++)
            time += Vector3.Distance(walkPath[i - 1], walkPath[i]) / (walkPath[i].y < walkPath[i - 1].y - 0.05f ? WalkDownSpeed : WalkInSpeed);
        return time;
    }

    private void TickWalkIn(float dt)
    {
        if (!walkingIn) return;
        if (walkLeg >= walkPath.Count)
        {
            actor.ScriptedVelocity = Vector3.zero;
            return;
        }
        Vector3 p = actor.transform.position;
        Vector3 to = walkPath[walkLeg];
        bool down = to.y < walkPath[walkLeg - 1].y - 0.05f;
        float step = (down ? WalkDownSpeed : WalkInSpeed) * dt;
        Vector3 next = Vector3.MoveTowards(p, to, step);
        if ((next - to).sqrMagnitude < 0.0001f) walkLeg++;
        Vector3 flat = to - p;
        flat.y = 0f;
        Quaternion face = flat.sqrMagnitude > 0.0004f ? Quaternion.LookRotation(flat, Vector3.up) : actor.transform.rotation;
        face = Quaternion.Slerp(actor.transform.rotation, face, 1f - Mathf.Exp(-10f * dt));
        actor.transform.SetPositionAndRotation(next, face);
        if (actor.TryGetComponent(out Rigidbody body))
        {
            body.position = next;
            body.rotation = face;
        }
        actor.ScriptedVelocity = dt > 0f ? (next - p) / dt : Vector3.zero;
        actor.ScriptedGrounded = true;
    }

    private void FinishRun(RunRecord.Player player)
    {
        state = State.Finished;
        RunRecord.Finish();
        resultLines = RunRecord.SummaryLines();
        StageSceneLoader.ResultShowing = true;
        Debug.Log("[Grave] REGION CLEAR, last: " + player.Name, this);
        if (usesPersistentGateway)
        {
            if (gateway.HasAuthority) gateway.EndRunControl();
            gateway.ReportRunEvent("run_result", $"무덤을 지나왔다! 지역 클리어 · 마지막: {player.Name}", resultLines);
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
        if (state == State.Finished || state == State.Advancing)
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
        Debug.Log("[Grave] 원격 조작 시작: " + gateway.PlayerName, this);
    }

    private void OnRemoteEnded()
    {
        if (state == State.Finished || state == State.Advancing) handoff.Reset();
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

        switch (NaWaBaGUI.Result("REGION CLEAR!", RunRecord.DisplayLines()))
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
