using System.Collections.Generic;
using TMPro;
using UnityEngine;

// Shared frame of the forest games after the rapids (숲 2 덩굴 협곡, 숲 3 유적 수로, 숲 4 보물방),
// following the usual stage controller pattern (GateStageController):
//   Awake     - references, persistent gateway (RemoteInputGateway.ResolveForScene), difficulty
//   OnEnable  - IsCarryingControl read before BindStageInputs, events, chapter card, intro
//   Update    - handoff.Tick -> AllowRemoteApproval -> freeze / pause -> RunRecord.AddControlTime
//   Clear     - RunRecord.NoteClear + run_event, next game of the region (control carried) with a
//               "to be continued" caption and fade (StageChapter), or the region result.
// Each game only adds its own rules in Tick().
[DefaultExecutionOrder(-100)]
public abstract class ForestStageBase : MonoBehaviour, IStageFlow
{
    [Header("Connections (auto-found when empty)")]
    [SerializeField] protected ClimbActorController actor;
    [SerializeField] protected InputRouter inputRouter;
    [SerializeField] protected RemoteInputGateway gateway;
    [SerializeField] protected TMP_Text statusText;

    [Header("Flow")]
    [SerializeField, Min(0f)] protected float hostResumeDelay = 1.5f;
    [SerializeField] protected bool playIntro = true;
    [SerializeField, Min(0.5f)] protected float nextStageDelay = 4f;

    [Header("After the run")]
    [SerializeField] private string newGameSceneName = "Stage_Dodge";
    [SerializeField] private string lobbySceneName = "Lobby";

    protected enum Phase { Intro, Playing, Advancing, Returning, Finished }

    protected Phase phase = Phase.Intro;
    protected StageHandoff handoff;
    protected ClimbCameraController followCamera;
    protected Rigidbody actorBody;
    protected bool usesPersistentGateway;
    protected string stageName;

    private StageIntroCamera intro;
    internal int ArrivalFrame => intro != null ? intro.ArrivalFrame : 0;
    private RemoteInputSource stageRemoteInputSource;
    private bool initialized;
    private float advanceLeft;
    private string nextScene = "";
    private string[] resultLines;
    private TreasureReturnShot returnShot;
    private RunRecord.Player returnPlayer;
    internal int ReturnFrame => returnShot != null ? returnShot.Frame : 0;
    protected virtual TreasureChestFx ReturnTreasure => null;
    internal TreasureChestFx ReturnChest => ReturnTreasure;
    private string statusLabel = "";
    private string message = "";
    private float messageLeft;

    // ---------- what each game defines ----------

    protected abstract string StageId { get; }
    protected abstract string StageTitle { get; }            // web / record name
    protected virtual string Controls => "move,jump,look";
    protected abstract string ChapterSubtitle { get; }        // the card when the game starts
    protected abstract string ChapterStory { get; }
    protected abstract string ContinueCaption { get; }        // shown while leaving for the next game
    protected virtual string RegionClearText => "숲의 보물을 찾았다! 지역 클리어";
    protected virtual string Hint => "";
    // The player has done what this line says: it goes faint until someone else takes over.
    private readonly ControlHintFade hintFade = new ControlHintFade();
    protected void LearnHint(string line) => hintFade.Learn(line);
    protected virtual string IntroStatus => "(SPACE: SKIP)";
    protected bool IsSinglePlayer => GameSession.Mode != GameMode.Multiplayer;   // a game player (MultiplayerClient) plays locally too
    protected bool Done => phase == Phase.Advancing || phase == Phase.Returning || phase == Phase.Finished;
    protected bool IntroPlaying => intro != null && intro.IsPlaying;
    protected bool Initialized => initialized;

    protected virtual void ApplyDifficulty(NaWaBaDifficulty difficulty) { }
    protected virtual bool Setup() => true;                   // false = missing map (logged)
    protected virtual void OnStageEnabled() { }
    protected virtual void OnStageDisabled() { }
    protected virtual List<Vector3> IntroRoute() => null;     // goal first, player last
    protected virtual void AfterIntroStarted() { }
    protected virtual void OnIntroDone() { }
    // Scripted movement can still be interactive (flight, vines, telescope).
    protected virtual bool CountingPlay => !HoldActor;
    protected virtual bool HoldActor => false;                // the game moves the player itself
    protected virtual bool ApprovalAllowedNow => true;        // new handoffs (Take Back always works)
    protected abstract void Tick(float dt);                   // only while playing, not paused
    protected virtual void OnPausedChanged(bool paused) { }
    protected virtual void OnClearOutro() { }
    protected virtual void TickOutro(float dt) { }                // each frame between the clear and the next game                 // e.g. a camera shot of what comes next
    protected virtual string PlayingStatus => "";
    protected virtual void DrawGameGUI() { }
    // false: Show() messages are not put on the status line (the stage draws them itself, e.g. in its
    // bottom HUD stack via ShownMessage), so the status keeps PlayingStatus.
    protected virtual bool MessagesOnStatus => true;
    protected string ShownMessage => messageLeft > 0f ? message : "";

    // ---------- lifetime ----------

    protected virtual void Awake()
    {
        stageName = StageTitle;
        if (actor == null) actor = FindInScene<ClimbActorController>();
        if (inputRouter == null) inputRouter = FindInScene<InputRouter>();
        if (gateway == null) gateway = FindInScene<RemoteInputGateway>();
        // The status goes in the HUD bar's centre text; a scene that lost the link (a builder that
        // added a fresh controller) would otherwise draw a second status pill over the bar.
        if (statusText == null)
            foreach (TMP_Text text in FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (text.gameObject.scene == gameObject.scene && text.name == "StageStatusText") { statusText = text; break; }
        if (actor == null || inputRouter == null)
        {
            Debug.LogError(GetType().Name + ": ClimbActorController와 InputRouter가 필요합니다.", this);
            enabled = false;
            return;
        }

        RemoteInputGateway configuredGateway = gateway;
        usesPersistentGateway = !IsSinglePlayer && configuredGateway != null && configuredGateway.UsesGameSessionMode;
        if (usesPersistentGateway)
        {
            stageRemoteInputSource = configuredGateway.RemoteInputTarget;
            configuredGateway.enabled = false;
            gateway = RemoteInputGateway.ResolveForScene(configuredGateway);
            if (gateway == null || stageRemoteInputSource == null)
            {
                Debug.LogError(GetType().Name + ": 멀티플레이 세션을 찾을 수 없습니다. 로비에서 MULTI PLAY로 시작하세요.", this);
                usesPersistentGateway = false;
                gateway = null;
            }
        }

        NaWaBaDifficulty difficulty = GameSession.Difficulty;
        if (difficulty != null)
        {
            ApplyDifficulty(difficulty);
            if (!string.IsNullOrEmpty(difficulty.WebLabel) && !stageName.Contains("("))
                stageName = $"{stageName} ({difficulty.WebLabel})";
        }

        actorBody = actor.GetComponent<Rigidbody>();
        followCamera = FindInScene<ClimbCameraController>();
        if (!Setup())
        {
            enabled = false;
            return;
        }

        RunRecord.BeginRunIfIdle();
        if (gateway != null) gateway.AllowRemoteApproval = false;
        handoff = new StageHandoff(usesPersistentGateway ? gateway : null, hostResumeDelay);
        initialized = true;
    }

    protected virtual void OnEnable()
    {
        if (!initialized) return;
        phase = Phase.Intro;
        resultLines = null;
        message = "";
        actor.ClearRespawnPoint();
        handoff.Reset();
        actor.InputLocked = false;
        actor.Fell += OnActorFell;

        if (usesPersistentGateway)
        {
            bool carried = gateway.IsCarryingControl;
            if (gateway.BindStageInputs(inputRouter, stageRemoteInputSource, StageId, stageName, Controls))
            {
                if (!carried) inputRouter.UseLocalInput();
                gateway.RemoteControlPreparing += OnRemotePreparing;
                gateway.RemoteControlStarted += OnRemoteStarted;
                gateway.RemoteControlEnded += OnRemoteEnded;
                if (carried) handoff.OnPreparing();
            }
            else
            {
                Debug.LogError(GetType().Name + ": 스테이지 입력을 멀티플레이 세션에 연결하지 못했습니다.", this);
                usesPersistentGateway = false;
            }
        }
        if (!usesPersistentGateway) inputRouter.UseLocalInput();

        OnStageEnabled();
        actor.Frozen = true;
        List<Vector3> route = playIntro ? IntroRoute() : null;
        intro = route != null && route.Count >= 2 ? StageIntroCamera.For(followCamera) : null;
        if (intro != null && intro.TryMapArrival(followCamera, actor, () => handoff.Paused, FinishArrival))
        {
            AfterIntroStarted();
            return;
        }
        StageChapter.Arrive(StageTitle, ChapterSubtitle, ChapterStory);
        if (intro != null)
        {
            intro.Play(route, followCamera, OnIntroFinished);
            AfterIntroStarted();
        }
        else
        {
            AfterIntroStarted();
            OnIntroFinished();
        }
    }

    protected virtual void OnDisable()
    {
        if (actor != null) actor.Fell -= OnActorFell;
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
        OnStageDisabled();
        if (actor != null)
        {
            actor.Frozen = false;
            actor.InputLocked = false;
        }
        handoff?.Reset();
    }

    public void PrepareToLeave() => enabled = false;

    private void FinishArrival()
    {
        if (!isActiveAndEnabled) return;
        StageChapter.Arrive(StageTitle, ChapterSubtitle, ChapterStory);
        OnIntroFinished();
    }

    private void OnIntroFinished()
    {
        if (!isActiveAndEnabled || phase != Phase.Intro) return;
        phase = Phase.Playing;
        OnIntroDone();
    }

    private bool wasPaused;

    protected virtual void Update()
    {
        if (!initialized) return;
        float dt = Time.deltaTime;
        handoff.Tick(dt);

        if (usesPersistentGateway)
            gateway.AllowRemoteApproval = gateway.isActiveAndEnabled && !Done && inputRouter.isActiveAndEnabled &&
                (phase == Phase.Intro || ApprovalAllowedNow);

        bool paused = handoff.Paused && !Done;
        if (paused != wasPaused)
        {
            wasPaused = paused;
            OnPausedChanged(paused);
        }
        actor.Frozen = paused || IntroPlaying || Done || HoldActor;

        if (paused)
        {
            SetStatus(handoff.Label);
            return;
        }
        if (phase == Phase.Playing && CountingPlay) RunRecord.AddControlTime(gateway, dt);
        if (messageLeft > 0f) messageLeft -= dt;

        switch (phase)
        {
            case Phase.Intro:
                SetStatus(IntroStatus);
                break;
            case Phase.Playing:
                Tick(dt);
                if (phase == Phase.Playing) SetStatus(messageLeft > 0f && MessagesOnStatus ? message : PlayingStatus);
                break;
            case Phase.Advancing:
                advanceLeft -= dt;
                TickOutro(dt);
                SetStatus(advanceLeft > 0f ? "CLEAR!" : "LOADING...");
                if (advanceLeft <= 0f && !StageSceneLoader.IsLoading &&
                    !StageSceneLoader.Load(nextScene, this, this, carryControl: true))
                    FinishRun(RunRecord.Current(gateway));
                break;
            case Phase.Returning:
                SetStatus("(SPACE: SKIP)");
                if (returnShot.Advance(dt))
                {
                    FinishRun(returnPlayer);
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
                break;
            case Phase.Finished:
                SetStatus("REGION CLEAR!");
                break;
        }
    }

    // ---------- results ----------

    protected void Clear(string clearNote = "", bool playChapterSound = true)
    {
        if (Done) return;
        RunRecord.Player player = RunRecord.NoteClear(gateway, stageName);
        nextScene = StageSceneLoader.NextStage(gameObject.scene.name, "");
        if (StageSceneLoader.CanLoad(nextScene))
        {
            phase = Phase.Advancing;
            advanceLeft = nextStageDelay;
            StageChapter.Continue(ContinueCaption, nextStageDelay, playChapterSound);
            OnClearOutro();
            Report("stage_cleared", $"{player.Name}님이 {stageName} 클리어!{clearNote} 다음 게임으로 이어집니다");
            return;
        }
        StageSceneLoader.CompleteRegion(gameObject.scene.name, nextScene);
        TreasureChestFx treasure = ReturnTreasure;
        if (treasure != null && treasure.IsOpen)
        {
            returnShot = TreasureReturnShot.Begin(followCamera, actor, treasure, true);
            if (returnShot != null)
            {
                returnPlayer = player;
                phase = Phase.Returning;
                return;
            }
        }
        FinishRun(player);
    }

    private void FinishRun(RunRecord.Player player)
    {
        phase = Phase.Finished;
        RunRecord.Finish();
        resultLines = RunRecord.SummaryLines();
        StageSceneLoader.ResultShowing = true;
        Debug.Log($"[{StageId}] REGION CLEAR, last: {player.Name}", this);
        if (usesPersistentGateway)
        {
            if (gateway.HasAuthority) gateway.EndRunControl();
            gateway.ReportRunEvent("run_result", $"{RegionClearText} · 마지막: {player.Name}", resultLines);
        }
    }

    protected void Report(string kind, string text)
    {
        // The server drops the host's connection for a run_event text over 100 characters.
        if (text != null && text.Length > 100) text = text.Substring(0, 100);
        if (usesPersistentGateway) gateway.ReportRunEvent(kind, text);
    }

    protected void Show(string text, float seconds = 2.2f)
    {
        message = text;
        messageLeft = seconds;
    }

    private void OnActorFell() => NoteFall();

    protected void NoteFall()
    {
        RunRecord.Player player = RunRecord.NoteFall(gateway);
        Report("fell", $"{player.Name} {FallText}");
        OnFell();
    }

    protected virtual void OnFell() { }
    protected virtual string FallText => "추락! 체크포인트에서 다시";   // run_event text after the name

    // The player can act right now (the same checks the actor makes for its own keys).
    protected bool PlayerCanAct =>
        !handoff.Paused && !IntroPlaying && !Done && inputRouter.isActiveAndEnabled &&
        (inputRouter.IsRemoteControl || (Application.isFocused && Cursor.lockState == CursorLockMode.Locked));

    protected Vector3 WishDirection()
    {
        if (!PlayerCanAct || followCamera == null) return Vector3.zero;
        Vector2 move = Vector2.ClampMagnitude(inputRouter.ReadMove(), 1f);
        return followCamera.PlanarRotation * new Vector3(move.x, 0f, move.y);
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
        hintFade.Forget();
        Debug.Log($"[{StageId}] 원격 조작 시작: " + gateway.PlayerName, this);
    }

    private void OnRemoteEnded()
    {
        if (Done) handoff.Reset();
        else handoff.OnEnded();
        hintFade.Forget();
        inputRouter.UseLocalInput();
    }

    // ---------- status and result ----------

    protected void SetStatus(string text)
    {
        text = Loc.T(text);
        statusLabel = text;
        if (statusText != null && statusText.text != text) statusText.text = text;
    }

    protected virtual void OnGUI()
    {
        NaWaBaGUI.Begin();
        if (!initialized) return;
        if (statusText == null && !string.IsNullOrEmpty(statusLabel))
            NaWaBaGUI.Status(statusLabel);
        if (phase == Phase.Playing && !handoff.Paused)
        {
            string hint = Hint;
            NaWaBaGUI.Hint(hint, -1f, hintFade.Faint(hint));
            DrawGameGUI();
        }
        if (phase != Phase.Finished || resultLines == null) return;

        switch (NaWaBaGUI.Result("REGION CLEAR!", RunRecord.DisplayLines()))
        {
            case 1: StageSceneLoader.LoadMap(this, this, newGameSceneName); break;
            case 2: StageSceneLoader.Load(lobbySceneName, this, this); break;
        }
    }


    protected T FindInScene<T>() where T : Component
    {
        foreach (T candidate in FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (candidate.gameObject.scene == gameObject.scene) return candidate;
        return null;
    }

    protected List<T> AllInScene<T>() where T : Component
    {
        var list = new List<T>();
        foreach (T candidate in FindObjectsByType<T>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (candidate.gameObject.scene == gameObject.scene) list.Add(candidate);
        list.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        return list;
    }
}
