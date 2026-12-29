using TMPro;
using UnityEngine;
using UnityEngine.UI;


[DefaultExecutionOrder(-100)]
public class SnowClimbStageController : MonoBehaviour, IStageFlow
{
    // Leave empty to find them in this scene automatically.
    [Header("Connections (auto-found when empty)")]
    [SerializeField] private ClimbActorController actor;
    [SerializeField] private InputRouter inputRouter;
    [SerializeField] private RemoteInputGateway gateway;
    [SerializeField] private SnowSlope slope;
    [SerializeField] private ClimbCameraController followCamera;
    // Optional: status line and the host's START / RETRY button.
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private Button retryButton;

    [Header("Rules")]
    [SerializeField, Min(0f)] private float retryDelay = 2f;
    [SerializeField, Min(0f)] private float hostResumeDelay = 1.5f;
    [SerializeField] private bool playIntro = true;

    [Header("Flow")]
    [SerializeField] private string nextStageSceneName = "Stage_Climb";
    [SerializeField, Min(0f)] private float nextStageDelay = 3f;

    private const string StageId = "dodge";
    private const string BaseStageName = "1 · 눈덩이 피하며 오르기";
    private const string StageControls = "move,jump,look";

    // Sliding: a snowball knocked the player down the slope; it ends a few metres lower (2026-12-29).
    private enum StageState { Intro, Ready, Playing, Failed, Cleared, Advancing, Sliding }

    private const string ShelterHint = "BEHIND A ROCK: THE AVALANCHE PASSES";
    private readonly ControlHintFade hintFade = new ControlHintFade();
    private const float SlideMetres = 10f, SlideSpeed = 11f;     // after a snowball
    private const float SweepMetres = 32f, SweepSpeed = 24f;     // with the avalanche
    private const float SafeAfterSlide = 1.2f;
    private float slideFrom, slideTo, slideAcross, slideAcrossTo, slideLift, slideTime, slideLasts, safeUntil;
    private bool swept;
    private Rigidbody actorBody;

    private StageState state;
    private StageHandoff handoff;
    private StageIntroCamera intro;
    internal int ArrivalFrame => intro != null ? intro.ArrivalFrame : 0;
    private TMP_Text retryLabel;
    private RemoteInputSource stageRemoteInputSource;
    private string stageName = BaseStageName;
    private float summitMeters = 300f;
    private float retryLeft, advanceLeft;
    private string nextScene = "";
    private bool initialized, usesPersistentGateway;
    private string statusLabel = "";

    private bool IsSinglePlayer => GameSession.Mode != GameMode.Multiplayer;   // a game player (MultiplayerClient) plays locally too
    private bool Multiplayer => usesPersistentGateway;
    private bool IntroPlaying => intro != null && intro.IsPlaying;

    private void Awake()
    {
        if (actor == null) actor = FindInScene<ClimbActorController>();
        if (inputRouter == null) inputRouter = FindInScene<InputRouter>();
        if (gateway == null) gateway = FindInScene<RemoteInputGateway>();
        if (slope == null) slope = FindInScene<SnowSlope>();
        if (followCamera == null) followCamera = FindInScene<ClimbCameraController>();

        if (actor == null || inputRouter == null || slope == null)
        {
            Debug.LogError("SnowClimbStageController: ClimbActorController, InputRouter, SnowSlope가 필요합니다.", this);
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
                Debug.LogError("SnowClimbStageController: 멀티플레이 세션 또는 RemoteInputSource를 찾을 수 없습니다. " +
                    "로비에서 MULTI PLAY로 시작했는지 확인하세요.", this);
                usesPersistentGateway = false;
                gateway = null;
            }
        }
        if (gateway != null) gateway.AllowRemoteApproval = false;

        if (retryButton != null) retryLabel = retryButton.GetComponentInChildren<TMP_Text>();
        handoff = new StageHandoff(usesPersistentGateway ? gateway : null, hostResumeDelay);
        slope.Target = actor.transform;
        actorBody = actor.GetComponent<Rigidbody>();
        ApplyDifficulty();

        // The world map begins the run; this only covers starting the scene directly.
        RunRecord.BeginRunIfIdle();
        initialized = true;
    }

    private void ApplyDifficulty()
    {
        NaWaBaDifficulty difficulty = GameSession.Difficulty;
        if (difficulty == null) return;
        slope.Configure(difficulty.SpawnInterval, difficulty.SpawnHalfWidth, difficulty.SnowballSpeed);
        slope.ConfigurePatterns(difficulty.DoubleChance, difficulty.AimedChance);
        slope.Avalanche.Configure(difficulty.AvalancheQuiet, difficulty.AvalancheWarning, difficulty.AvalancheRockHits);
        summitMeters = difficulty.SummitMeters;
        if (!string.IsNullOrEmpty(difficulty.WebLabel))
            stageName = $"{BaseStageName} ({difficulty.WebLabel})";
        Debug.Log($"[Snow] difficulty {difficulty.DisplayName}: every {difficulty.SpawnInterval:0.##}s, " +
            $"speed {difficulty.SnowballSpeed:0.#}, double {difficulty.DoubleChance:0.##}, " +
            $"aimed {difficulty.AimedChance:0.##}", this);
    }

    private void OnEnable()
    {
        if (!initialized) return;

        slope.PlayerHit += OnPlayerHit;
        slope.SweptAway += OnSweptAway;
        slope.ReachedSummit += OnReachedSummit;
        actor.Fell += OnFell;
        if (retryButton != null) retryButton.onClick.AddListener(OnRetryClicked);

        if (usesPersistentGateway)
        {
            bool carried = gateway.IsCarryingControl;
            if (!gateway.BindStageInputs(inputRouter, stageRemoteInputSource, StageId, stageName, StageControls))
            {
                Debug.LogError("SnowClimbStageController: 스테이지 입력을 멀티플레이 세션에 연결하지 못했습니다.", this);
                usesPersistentGateway = false;
            }
            else
            {
                if (!carried) inputRouter.UseLocalInput();
                gateway.RemoteControlPreparing += OnRemotePreparing;
                gateway.RemoteControlStarted += OnRemoteStarted;
                gateway.RemoteControlEnded += OnRemoteEnded;
            }
        }
        if (!usesPersistentGateway) inputRouter.UseLocalInput();

        handoff.Reset();
        slope.ClearSnowballs();
        slope.Running = false;
        actor.InputLocked = false;
        actor.Frozen = true;
        state = StageState.Intro;

        intro = playIntro ? StageIntroCamera.For(followCamera) : null;
        if (intro == null || !intro.TryMapArrival(followCamera, actor, () => handoff.Paused, FinishArrival))
        {
            ShowChapter();
            if (intro != null) intro.Play(slope.IntroRoute(actor.transform.position), followCamera, OnIntroFinished);
            else OnIntroFinished();
        }
        RefreshAvailability();
    }

    private void OnDisable()
    {
        if (slope != null)
        {
            slope.PlayerHit -= OnPlayerHit;
            slope.SweptAway -= OnSweptAway;
            slope.Avalanche.Moving = false;
            slope.ReachedSummit -= OnReachedSummit;
            slope.Running = false;
        }
        if (actor != null) actor.Fell -= OnFell;
        if (retryButton != null)
        {
            retryButton.onClick.RemoveListener(OnRetryClicked);
            retryButton.interactable = false;
        }
        if (usesPersistentGateway && gateway != null)
        {
            gateway.RemoteControlPreparing -= OnRemotePreparing;
            gateway.RemoteControlStarted -= OnRemoteStarted;
            gateway.RemoteControlEnded -= OnRemoteEnded;
            gateway.AllowRemoteApproval = false;
            // A controller carried into the next stage keeps their turn.
            if (gateway.HasAuthority && !gateway.IsCarryingControl) gateway.ReclaimControl();
            gateway.UnbindStageInputs(inputRouter);
        }
        if (intro != null) intro.Skip();
        if (actor != null)
        {
            actor.ScriptedVelocity = null;
            actor.Frozen = false;
            actor.InputLocked = false;
        }
        handoff?.Reset();
    }

    public void PrepareToLeave()
    {
        enabled = false;
    }

    private static void ShowChapter() =>
        StageChapter.Arrive("1 · 설산 오르기", "구름 위의 성을 향해", "눈 덮인 산비탈. 그 위 구름 속에 성이 보인다.");

    private void FinishArrival()
    {
        if (!isActiveAndEnabled) return;
        ShowChapter();
        OnIntroFinished();
    }

    private void OnIntroFinished()
    {
        if (!isActiveAndEnabled || state != StageState.Intro) return;
        // Starts at once, single or multiplayer (multiplayer test 2026-12-09: the host had to press
        // START LOCAL first). Without a guest in control the host plays; a guest approved during the
        // intro (or carried over) plays from here.
        StartRound();
    }

    private void Update()
    {
        if (!initialized) return;
        float deltaTime = Time.deltaTime;
        handoff.Tick(deltaTime);
        RefreshAvailability();

        bool paused = handoff.Paused && state != StageState.Advancing;
        bool running = state == StageState.Playing && !paused && !IntroPlaying;
        actor.Frozen = !running;
        slope.Running = running || state == StageState.Sliding && !paused;
        slope.Avalanche.Moving = !paused && !IntroPlaying &&
            (state == StageState.Playing || state == StageState.Sliding || state == StageState.Failed);
        if (slope.Avalanche.Survived > 0) hintFade.Learn(ShelterHint);

        if (paused && state != StageState.Intro)
        {
            SetStatus(handoff.Label);
            if (state == StageState.Sliding || state == StageState.Failed) actor.ScriptedVelocity = Vector3.zero;
            return;
        }

        switch (state)
        {
            case StageState.Intro:
                SetStatus("(SPACE: SKIP)");
                break;
            case StageState.Ready:
                SetStatus("READY");
                break;
            case StageState.Playing:
                RunRecord.AddControlTime(gateway, deltaTime);
                SetStatus(Loc.F("ALT {0}m", Mathf.RoundToInt(slope.Progress(actor.transform.position) * summitMeters)));
                break;
            case StageState.Sliding:
                RunRecord.AddControlTime(gateway, deltaTime);
                SetStatus("KNOCKED DOWN!");
                if (Slide(deltaTime)) EndSlide();
                break;
            case StageState.Failed:
                if (swept) Slide(deltaTime);
                retryLeft -= deltaTime;
                SetStatus(Loc.F("SWEPT AWAY!\nRESTART IN {0}", Mathf.Max(1, Mathf.CeilToInt(retryLeft))));
                if (retryLeft <= 0f) StartRound();
                break;
            case StageState.Cleared:
                SetStatus("SUMMIT!");
                break;
            case StageState.Advancing:
                UpdateAdvance(deltaTime);
                break;
        }
    }

    private void StartRound()
    {
        swept = false;
        actor.ScriptedVelocity = null;
        actor.RespawnAtStart();
        slope.BeginTry();
        safeUntil = 0f;
        if (followCamera != null) followCamera.ResetBehindTarget();
        state = StageState.Playing;
    }

    private void OnPlayerHit()
    {
        if (state != StageState.Playing || handoff.Paused || Time.time < safeUntil) return;
        RunRecord.Player player = RunRecord.NoteFall(gateway);
        state = StageState.Sliding;
        actor.Frozen = true;
        BeginSlide(SlideMetres, SlideSpeed);
        Debug.Log($"[Snow] HIT by snowball: {player.Name}, down {slideTo - slideFrom:0.0} m", this);
        if (Multiplayer) gateway.ReportRunEvent("fell", $"{player.Name} 눈덩이에 맞아 미끄러졌다!");
    }

    private void OnSweptAway()
    {
        if (state != StageState.Playing || handoff.Paused || Time.time < safeUntil) return;
        RunRecord.Player player = RunRecord.NoteFail(gateway);
        state = StageState.Failed;
        retryLeft = retryDelay;
        slope.Running = false;
        actor.Frozen = true;
        swept = true;
        BeginSlide(SweepMetres, SweepSpeed);
        Debug.Log("[Snow] SWEPT AWAY: " + player.Name, this);
        if (Multiplayer)
            gateway.ReportRunEvent("failed", $"{player.Name} 눈사태에 휩쓸림! {retryDelay:0}초 후 아래에서 다시 시작");
    }

    // ---------- sliding down (the host moves the character, also a game player's) ----------

    private void BeginSlide(float metres, float speed)
    {
        Vector3 at = actor.transform.position;
        slideFrom = slope.FromTop(at);
        // The avalanche carries over the rocks; after a snowball the next rock stops the slide.
        slideAcross = slope.Across(at);
        slideAcrossTo = swept ? slideAcross : slope.SlideAcross(at);
        slideTo = swept ? Mathf.Min(slideFrom + metres, slope.SlopeLength - 0.5f) : slope.SlideEnd(slideAcrossTo, slideFrom, metres);
        slideTo = Mathf.Max(slideTo, slideFrom);
        slideLift = slope.Above(at);
        slideTime = 0f;
        slideLasts = 0.35f + (slideTo - slideFrom) / speed;
    }

    // True when it has come to rest.
    private bool Slide(float dt)
    {
        slideTime += dt;
        float t = Mathf.Clamp01(slideTime / slideLasts), eased = 1f - (1f - t) * (1f - t);
        Vector3 before = actor.transform.position;
        Vector3 to = slope.SurfacePoint(Mathf.Lerp(slideAcross, slideAcrossTo, t * 5f), Mathf.Lerp(slideFrom, slideTo, eased)) +
            slope.Normal * Mathf.Lerp(slideLift, 0.03f, Mathf.Clamp01(t * 3f));
        actor.transform.position = to;
        if (actorBody != null) actorBody.position = to;
        actor.ScriptedVelocity = t < 1f ? (to - before) / Mathf.Max(0.0001f, dt) : Vector3.zero;
        actor.ScriptedGrounded = t >= 1f;
        return t >= 1f;
    }

    private void EndSlide()
    {
        actor.ScriptedVelocity = null;
        actor.ScriptedGrounded = true;
        actor.PutAt(actor.transform.position + Vector3.up * 0.05f, actor.transform.rotation);
        safeUntil = Time.time + SafeAfterSlide;
        state = StageState.Playing;
    }

    private void OnFell()
    {
        if (state != StageState.Playing) return;
        RunRecord.Player player = RunRecord.NoteFall(gateway);
        if (Multiplayer) gateway.ReportRunEvent("fell", $"{player.Name} 추락! 아래에서 다시 시작합니다");
    }

    private void OnReachedSummit()
    {
        if (state != StageState.Playing || handoff.Paused) return;
        RunRecord.Player player = RunRecord.NoteClear(gateway, stageName);
        slope.ClearSnowballs();
        Debug.Log("[Snow] SUMMIT by " + player.Name, this);
        if (Multiplayer)
            gateway.ReportRunEvent("stage_cleared", $"{player.Name}님이 {stageName} 클리어! 다음 스테이지로 이동합니다");

        // Next stage from the stage list (Resources/NaWaBaStages); the Inspector name is the fallback.
        nextScene = StageSceneLoader.NextStage(gameObject.scene.name, nextStageSceneName);
        if (StageSceneLoader.CanLoad(nextScene))
        {
            state = StageState.Advancing;
            advanceLeft = nextStageDelay;
            StageChapter.Continue("정상에 올랐다 — 구름 너머 성으로 이어진 발판 길이 보인다", nextStageDelay);
        }
        else state = StageState.Cleared;
    }

    private void UpdateAdvance(float deltaTime)
    {
        advanceLeft -= deltaTime;
        if (advanceLeft > 0f)
        {
            SetStatus(Loc.F("SUMMIT! {0}m\nNEXT STAGE IN {1}", Mathf.RoundToInt(summitMeters), Mathf.CeilToInt(advanceLeft)));
            return;
        }
        SetStatus("LOADING...");
        if (!StageSceneLoader.Load(nextScene, this, this, carryControl: true))
            state = StageState.Cleared;
    }

    // ---------- handoff ----------

    private void OnRemotePreparing()
    {
        if (state == StageState.Advancing || state == StageState.Cleared)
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
        if (intro != null && intro.IsPlaying) intro.Skip();
        if (state == StageState.Ready) StartRound();
        Debug.Log("[Snow] 원격 조작 시작: " + gateway.PlayerName, this);
    }

    private void OnRemoteEnded()
    {
        if (state == StageState.Ready || state == StageState.Intro ||
            state == StageState.Advancing || state == StageState.Cleared)
            handoff.Reset();
        else
            handoff.OnEnded();
        hintFade.Forget();
        inputRouter.UseLocalInput();
    }

    // ---------- host button ----------

    private bool CanHostStartRound => initialized && isActiveAndEnabled &&
        (state == StageState.Ready || state == StageState.Failed) && !handoff.Paused &&
        (gateway == null || !gateway.HasAuthority) && inputRouter.isActiveAndEnabled;

    private void OnRetryClicked()
    {
        if (!CanHostStartRound) return;
        inputRouter.UseLocalInput();
        StartRound();
    }

    private void RefreshAvailability()
    {
        if (Multiplayer)
            gateway.AllowRemoteApproval = gateway.isActiveAndEnabled &&
                state != StageState.Advancing && state != StageState.Cleared;
        if (retryButton == null) return;
        retryButton.interactable = CanHostStartRound;
        if (retryLabel != null)
            retryLabel.text = Loc.T(IsSinglePlayer
                ? (state == StageState.Ready ? "START" : "RETRY")
                : (state == StageState.Ready ? "START" : "RETRY LOCAL"));
    }

    // ---------- status ----------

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
        if (statusText == null && !string.IsNullOrEmpty(statusLabel)) NaWaBaGUI.Status(statusLabel);
        if (state != StageState.Playing && state != StageState.Sliding || handoff.Paused || IntroPlaying) return;
        // Once the first rumble comes, and until this player has got through one.
        SnowAvalanche snow = slope.Avalanche;
        if (snow.Warning || snow.Rolling || snow.Survived > 0)
            NaWaBaGUI.Hint(ShelterHint, -1f, hintFade.Faint(ShelterHint));
        if (snow.Coming) NaWaBaGUI.Banner("AVALANCHE!", UITone.Danger, NaWaBaGUI.H * 0.1f + 12f, 50f, 26);
    }

    private T FindInScene<T>() where T : Component
    {
        foreach (T candidate in FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (candidate.gameObject.scene == gameObject.scene) return candidate;
        return null;
    }
}
