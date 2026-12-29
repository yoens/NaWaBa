using System.Collections.Generic;
using TMPro;
using UnityEngine;

// Region 2 (무덤), game 2: the crypt descent. A row of left/right arrows is shown for a few
// seconds (at the start and before every retry), then the player runs down through the crypt
// on their own: at every fork only left/right can be chosen. The right way drops one level
// deeper; the wrong way is shut by a gate (fail), no choice runs into the wall (fail).
// A fail restarts from the top with the same sequence, shown again.
// Handoff rule (user decision 2026-12-01, replaces "one player per try"): approvals at any time
// during play, also mid-run - the run pauses for the handoff and the next player continues it
// exactly where it was. Not while leaving the stage (cleared / finished).
[DefaultExecutionOrder(-100)]
public class CryptRunStageController : MonoBehaviour, IStageFlow
{
    [Header("Connections (auto-found when empty)")]
    [SerializeField] private ClimbActorController actor;
    [SerializeField] private InputRouter inputRouter;
    [SerializeField] private RemoteInputGateway gateway;
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private CryptCourse course;

    [Header("Web display")]
    [SerializeField] private string stageId = "crypt";
    [SerializeField] private string stageName = "무덤 2 · 지하 갈림길";

    [Header("Rules (difficulty overrides show time and speed)")]
    [SerializeField, Range(2f, 8f)] private float showTime = 4f;
    [SerializeField, Range(4f, 20f)] private float runSpeed = 10f;
    [SerializeField, Range(0f, 0.2f)] private float speedGainPerFork = 0.05f;
    [SerializeField, Min(1f)] private float fallGravity = 25f;
    [SerializeField, Min(0.2f)] private float failPause = 1.8f;
    [SerializeField, Min(0f)] private float hostResumeDelay = 1.5f;
    [SerializeField, Min(0f)] private float nextStageDelay = 3f;

    public enum CameraView { FirstPerson, ThirdPerson }

    // Third person on trial (user, 2026-12-29); can be switched in the Inspector while playing.
    [Header("Camera (first person = the player's eyes, the body is hidden)")]
    [SerializeField] private CameraView viewMode = CameraView.ThirdPerson;
    [SerializeField] private float eyeHeight = 1.55f;
    [Tooltip("First person: how far in front of the body's centre the eyes sit (clear of the head).")]
    [SerializeField, Range(0f, 1.5f)] private float eyeForward = 0.6f;
    [SerializeField, Range(-10f, 40f)] private float lookDownRunning = 6f;   // degrees
    [SerializeField, Range(0f, 80f)] private float lookDownFalling = 45f;    // looks down while dropping
    [SerializeField] private float fovRunning = 74f;

    [Header("Arrival (coming down the stairs from the graveyard door)")]
    [Tooltip("Seconds of walking down the last steps while the chapter card shows; the arrows wait for both.")]
    [SerializeField, Range(0.5f, 8f)] private float arriveTime = 4f;
    [SerializeField] private float stairRise = 1.1f;
    [SerializeField] private float stairBack = 2f;
    [SerializeField, Range(0f, 60f)] private float stairLookDown = 26f;
    [Tooltip("Third person: the runner walks in from this far behind the start.")]
    [SerializeField, Range(0f, 6f)] private float walkIn = 3f;

    [Header("After the run")]
    [SerializeField] private string newGameSceneName = "Stage_Dodge";
    [SerializeField] private string lobbySceneName = "Lobby";

    private const string StageControls = "move";

    private enum State { Memory, Running, Failed, Advancing, Finished }
    private enum Leg { ToFork, ToGoal, ToFail }

    private State state = State.Memory;
    private StageHandoff handoff;
    private RemoteInputSource stageRemoteInputSource;
    private bool initialized, usesPersistentGateway;

    private int[] sequence = new int[0];      // -1 left, +1 right
    private int[] picks = new int[0];         // what was chosen at each fork this try
    private int forkIndex, choice, heldTurn;
    private bool failedAtWall;
    private readonly List<CryptCourse.Segment> path = new List<CryptCourse.Segment>();
    private int segment;
    private float segmentDistance, fallTime, timer, advanceLeft;
    private Leg leg;
    private Vector3 runnerLocal, headingLocal = Vector3.forward;
    private bool falling;

    private Camera view;
    private ClimbCameraController followCamera;
    private float baseFov = 60f;
    private Vector3 cameraPosition;
    private float shake, pitch;
    private readonly List<(Renderer renderer, UnityEngine.Rendering.ShadowCastingMode mode)> hiddenBody =
        new List<(Renderer, UnityEngine.Rendering.ShadowCastingMode)>();
    private Rigidbody actorBody;
    private RigidbodyInterpolation savedInterpolation;

    private string nextScene = "";
    private string[] resultLines;
    private string statusLabel = "";
    private Texture2D arrowTexture;
    // Entering the stage: the chapter card is on screen and the camera comes down the stairs.
    // The arrows are not shown (and their time does not run) until both are over.
    private bool arriving;
    private float arrivedFor, stepLeft;
    private bool stepFoot;

    private bool IsSinglePlayer => GameSession.Mode != GameMode.Multiplayer;   // a game player (MultiplayerClient) plays locally too

    private void Awake()
    {
        if (actor == null) actor = FindInScene<ClimbActorController>();
        if (inputRouter == null) inputRouter = FindInScene<InputRouter>();
        if (gateway == null) gateway = FindInScene<RemoteInputGateway>();
        if (course == null) course = FindInScene<CryptCourse>();
        if (actor == null || inputRouter == null || course == null)
        {
            Debug.LogError("CryptRunStageController: ClimbActorController, InputRouter, CryptCourse가 필요합니다. " +
                "'NaWaBa > 무덤 지하 갈림길 만들기 (Stage_Crypt)'를 실행하세요.", this);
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
                Debug.LogError("CryptRunStageController: 멀티플레이 세션을 찾을 수 없습니다. 로비에서 MULTI PLAY로 시작하세요.", this);
                usesPersistentGateway = false;
                gateway = null;
            }
        }

        NaWaBaDifficulty difficulty = GameSession.Difficulty;
        if (difficulty != null)
        {
            showTime = difficulty.CryptShowTime;
            runSpeed = difficulty.CryptRunSpeed;
            if (!string.IsNullOrEmpty(difficulty.WebLabel) && !stageName.Contains("("))
                stageName = $"{stageName} ({difficulty.WebLabel})";
        }

        actorBody = actor.GetComponent<Rigidbody>();
        followCamera = FindInScene<ClimbCameraController>();
        view = followCamera != null ? followCamera.GetComponent<Camera>() : null;
        if (view == null) view = Camera.main;
        if (view != null) baseFov = view.fieldOfView;

        // The run normally begins on the world map; this covers starting the scene directly.
        RunRecord.BeginRunIfIdle();
        if (gateway != null) gateway.AllowRemoteApproval = false;
        handoff = new StageHandoff(usesPersistentGateway ? gateway : null, hostResumeDelay);
        initialized = true;
    }

    private void OnEnable()
    {
        if (!initialized) return;
        resultLines = null;
        handoff.Reset();
        actor.InputLocked = false;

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
                Debug.LogError("CryptRunStageController: 스테이지 입력을 멀티플레이 세션에 연결하지 못했습니다.", this);
                usesPersistentGateway = false;
            }
        }
        if (!usesPersistentGateway) inputRouter.UseLocalInput();
        StageChapter.Arrive("무덤 2 · 지하 갈림길", "무덤 아래로", "큰 무덤 아래, 갈림길이 끝없이 이어진 지하 통로.");

        // The player is moved along the path by this script: physics off, own chase camera.
        actor.Frozen = true;
        if (actorBody != null)
        {
            savedInterpolation = actorBody.interpolation;
            actorBody.interpolation = RigidbodyInterpolation.None;
        }
        ApplyView();

        // A new order every time the stage is entered; the same order for every retry.
        var random = new System.Random(System.Environment.TickCount);
        sequence = new int[course.ForkCount];
        for (int i = 0; i < sequence.Length; i++)
        {
            int side = random.Next(2) == 0 ? -1 : 1;
            // At most three of the same in a row.
            if (i >= 3 && sequence[i - 1] == side && sequence[i - 2] == side && sequence[i - 3] == side) side = -side;
            sequence[i] = side;
        }
        picks = new int[sequence.Length];
        BeginTry();
        arriving = true;
        arrivedFor = 0f;
        stepLeft = 0.3f;
    }

    private void Start()
    {
        if (initialized && isActiveAndEnabled) ApplyView();
    }

    private void OnDisable()
    {
        if (usesPersistentGateway && gateway != null)
        {
            gateway.RemoteControlPreparing -= OnRemotePreparing;
            gateway.RemoteControlStarted -= OnRemoteStarted;
            gateway.RemoteControlEnded -= OnRemoteEnded;
            gateway.AllowRemoteApproval = false;
            if (gateway.HasAuthority && !gateway.IsCarryingControl) gateway.ReclaimControl();
            gateway.UnbindStageInputs(inputRouter);
        }
        if (actor != null)
        {
            actor.ScriptedVelocity = null;
            actor.ScriptedGrounded = true;
            actor.Frozen = false;
            actor.InputLocked = false;
        }
        if (actorBody != null) actorBody.interpolation = savedInterpolation;
        if (view != null) view.fieldOfView = baseFov;
        if (followCamera != null) followCamera.enabled = true;
        CryptChaseView.Set(followCamera, false);
        HideBody(false);
        handoff?.Reset();
    }

    private void OnDestroy()
    {
        if (arrowTexture != null) Destroy(arrowTexture);
    }

    public void PrepareToLeave() => enabled = false;

    // ---------- tries ----------

    // Back to the top: show the arrows again, then run.
    private void BeginTry()
    {
        state = State.Memory;
        timer = showTime;
        forkIndex = 0;
        choice = 0;
        failedAtWall = false;
        System.Array.Clear(picks, 0, picks.Length);
        course.ResetGates();
        course.FirstLeg(path);
        leg = Leg.ToFork;
        segment = 0;
        segmentDistance = 0f;
        fallTime = 0f;
        falling = false;
        runnerLocal = course.StartPoint;
        headingLocal = Vector3.forward;
        ApplyRunner(Vector3.zero, true);
        SnapCamera();
    }

    private void Update()
    {
        if (!initialized) return;
        float dt = Time.deltaTime;
        handoff.Tick(dt);

        bool done = state == State.Finished || state == State.Advancing;
        // Handoff at any time while playing (the run pauses and goes on as it was).
        if (usesPersistentGateway)
            gateway.AllowRemoteApproval = gateway.isActiveAndEnabled && inputRouter.isActiveAndEnabled && !done;

        actor.Frozen = true;
        bool paused = handoff.Paused && !done;
        if (paused)
        {
            actor.ScriptedVelocity = Vector3.zero;
            SetStatus(handoff.Label);
            return;
        }
        if (state == State.Running) RunRecord.AddControlTime(gateway, dt);
        if (shake > 0f) shake = Mathf.Max(0f, shake - dt * 2.5f);

        switch (state)
        {
            case State.Memory:
                actor.ScriptedVelocity = Vector3.zero;
                if (arriving)
                {
                    TickArrival(dt);
                    break;
                }
                timer -= dt;
                SetStatus("THE WAY DOWN");
                if (timer <= 0f)
                {
                    state = State.Running;
                    StageSound.Play(NaWaBaSfx.CountdownGo);
                }
                break;
            case State.Running:
                ReadChoice();
                Advance(dt);
                if (state == State.Running) SetStatus(Loc.F("FORK {0}/{1}", Mathf.Min(forkIndex + 1, sequence.Length), sequence.Length));
                break;
            case State.Failed:
                timer -= dt;
                actor.ScriptedVelocity = Vector3.zero;
                SetStatus(failedAtWall ? "NO TURN!" : "BLOCKED!");
                if (timer <= 0f) BeginTry();
                break;
            case State.Advancing:
                advanceLeft -= dt;
                actor.ScriptedVelocity = Vector3.zero;
                SetStatus(advanceLeft > 0f ? Loc.F("CLEAR!\nNEXT STAGE IN {0}", Mathf.CeilToInt(advanceLeft)) : "LOADING...");
                if (advanceLeft <= 0f && !StageSceneLoader.IsLoading &&
                    !StageSceneLoader.Load(nextScene, this, this, carryControl: true))
                    FinishRun(RunRecord.Current(gateway));
                break;
            case State.Finished:
                actor.ScriptedVelocity = Vector3.zero;
                SetStatus("REGION CLEAR!");
                break;
        }
    }

    // Down the last steps from the graveyard door (footsteps on the stone), then the arrows.
    private void TickArrival(float dt)
    {
        arrivedFor += dt;
        timer = showTime;
        SetStatus("");
        if (ThirdPerson)
        {
            Vector3 before = runnerLocal;
            runnerLocal = course.StartPoint - Vector3.forward * (walkIn * ArrivalDown);
            ApplyRunner(before == runnerLocal ? Vector3.zero : course.transform.TransformVector(runnerLocal - before) / Mathf.Max(0.0001f, dt), false);
        }
        if (ArrivalDown > 0.05f)
        {
            stepLeft -= dt;
            if (stepLeft <= 0f)
            {
                stepLeft = 0.45f;
                stepFoot = !stepFoot;
                NaWaBaAudio.Footstep(0.9f, stepFoot ? 0.95f : 1.05f);
            }
        }
        // The card may stay longer than the walk; never wait forever.
        if (arrivedFor >= arriveTime && (!StageChapter.Showing || arrivedFor > arriveTime + 8f)) arriving = false;
    }

    // 1 at the top of the stairs .. 0 at the bottom (eye height in the start room).
    private float ArrivalDown => arriving ? 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(arrivedFor / Mathf.Max(0.1f, arriveTime))) : 0f;

    // The last left/right held before the turn counts; it can be changed until then.
    private void ReadChoice()
    {
        if (leg == Leg.ToFail) return;
        float x = inputRouter.ReadMove().x;
        int held = x > 0.5f ? 1 : x < -0.5f ? -1 : 0;
        // Click on a new press only (a held key re-picks after every fork without a sound).
        if (held != 0 && held != heldTurn && held != choice) StageSound.Play(NaWaBaSfx.Select);
        heldTurn = held;
        if (held != 0) choice = held;
    }

    private float Speed => runSpeed * (1f + speedGainPerFork * Mathf.Min(forkIndex, sequence.Length));

    private void Advance(float dt)
    {
        Vector3 before = runnerLocal;
        float remaining = Speed * dt;
        while (state == State.Running && remaining > 0f)
        {
            if (segment >= path.Count)
            {
                EndOfLeg();
                continue;
            }
            CryptCourse.Segment seg = path[segment];
            if (seg.fall)
            {
                // Gravity drop: the time is used, not the distance.
                falling = true;
                fallTime += dt;
                float height = Mathf.Max(0.1f, seg.a.y - seg.b.y);
                float duration = Mathf.Sqrt(2f * height / fallGravity);
                float u = Mathf.Clamp01(fallTime / duration);
                Vector3 flat = Vector3.Lerp(seg.a, seg.b, u);
                float fallen = 0.5f * fallGravity * (u * duration) * (u * duration);
                runnerLocal = new Vector3(flat.x, seg.a.y - Mathf.Min(height, fallen), flat.z);
                Vector3 across = seg.b - seg.a;
                across.y = 0f;
                if (across.sqrMagnitude > 0.0001f) headingLocal = across.normalized;
                if (u >= 1f)
                {
                    falling = false;
                    fallTime = 0f;
                    segment++;
                    shake = 0.35f;
                }
                break;
            }

            float length = Vector3.Distance(seg.a, seg.b);
            Vector3 direction = (seg.b - seg.a) / Mathf.Max(0.0001f, length);
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.0001f) headingLocal = direction.normalized;
            if (segmentDistance + remaining < length)
            {
                segmentDistance += remaining;
                runnerLocal = Vector3.Lerp(seg.a, seg.b, segmentDistance / length);
                remaining = 0f;
            }
            else
            {
                remaining -= length - segmentDistance;
                runnerLocal = seg.b;
                segment++;
                segmentDistance = 0f;
            }
        }
        Vector3 velocity = dt > 0f ? course.transform.TransformVector(runnerLocal - before) / dt : Vector3.zero;
        ApplyRunner(velocity, false);
    }

    private void EndOfLeg()
    {
        segment = 0;
        segmentDistance = 0f;
        switch (leg)
        {
            case Leg.ToFork: Decide(forkIndex); break;
            case Leg.ToGoal: Clear(); break;
            default: Fail(); break;
        }
    }

    private void Decide(int k)
    {
        int picked = choice;
        choice = 0;
        picks[k] = picked;
        if (picked == 0)
        {
            failedAtWall = true;
            course.WallLeg(k, path);
            leg = Leg.ToFail;
            return;
        }
        bool correct = picked == sequence[k];
        course.ForkLeg(k, picked, correct, path);
        if (!correct)
        {
            course.CloseGate(k, picked);
            StageSound.Play(NaWaBaSfx.DoorClose);   // the gate slams shut ahead
            leg = Leg.ToFail;
            return;
        }
        StageSound.Play(NaWaBaSfx.Correct);
        forkIndex = k + 1;
        leg = k >= sequence.Length - 1 ? Leg.ToGoal : Leg.ToFork;
    }

    private void Fail()
    {
        state = State.Failed;
        timer = failPause;
        shake = 0.6f;
        actor.ScriptedVelocity = Vector3.zero;
        RunRecord.Player player = RunRecord.NoteFail(gateway);
        int fork = Mathf.Min(forkIndex + 1, sequence.Length);
        Debug.Log($"[Crypt] {player.Name} failed at fork {fork} ({(failedAtWall ? "no turn" : "wrong way")})", this);
        if (usesPersistentGateway)
            gateway.ReportRunEvent("failed", failedAtWall
                ? $"{player.Name} {fork}번째 갈림길에서 방향을 못 골랐다! 처음부터 다시"
                : $"{player.Name} {fork}번째 갈림길에서 막혔다! 처음부터 다시");
    }

    private void Clear()
    {
        RunRecord.Player player = RunRecord.NoteClear(gateway, stageName);
        actor.ScriptedVelocity = Vector3.zero;
        nextScene = StageSceneLoader.NextStage(gameObject.scene.name, "");
        if (StageSceneLoader.CanLoad(nextScene))
        {
            state = State.Advancing;
            advanceLeft = nextStageDelay;
            StageChapter.Continue("가장 깊은 곳 — 빛이 새어 드는 거울 동굴이 나타났다", nextStageDelay);
            if (usesPersistentGateway)
                gateway.ReportRunEvent("stage_cleared", $"{player.Name}님이 {stageName} 클리어! 다음 스테이지로 이동합니다");
            return;
        }
        StageSceneLoader.CompleteRegion(gameObject.scene.name, nextScene);
        FinishRun(player);
    }

    private void FinishRun(RunRecord.Player player)
    {
        state = State.Finished;
        RunRecord.Finish();
        resultLines = RunRecord.SummaryLines();
        StageSceneLoader.ResultShowing = true;
        Debug.Log("[Crypt] REGION CLEAR, last: " + player.Name, this);
        if (usesPersistentGateway)
        {
            if (gateway.HasAuthority) gateway.EndRunControl();
            gateway.ReportRunEvent("run_result", $"무덤 아래에 도착했다! 지역 클리어 · 마지막: {player.Name}", resultLines);
        }
    }

    // ---------- player and camera ----------

    private void ApplyRunner(Vector3 worldVelocity, bool snap)
    {
        Transform t = course.transform;
        Vector3 position = t.TransformPoint(runnerLocal);
        Vector3 forward = t.TransformDirection(headingLocal);
        forward.y = 0f;
        Quaternion face = forward.sqrMagnitude > 0.0001f
            ? Quaternion.LookRotation(forward.normalized, Vector3.up) : actor.transform.rotation;
        Quaternion rotation = snap ? face : Quaternion.Slerp(actor.transform.rotation, face, 0.35f);
        actor.transform.SetPositionAndRotation(position, rotation);
        if (actorBody != null)
        {
            actorBody.position = position;
            actorBody.rotation = rotation;
        }
        actor.ScriptedVelocity = worldVelocity;
        actor.ScriptedGrounded = !falling;
    }

    // First person: the body still casts its shadow but is not drawn (it would fill the view).
    // Called again from Start: the character model (PlayerCharacterVisual) is created in its own
    // Awake, which runs after this controller's OnEnable (execution order -100).
    private void HideBody(bool hide)
    {
        if (hide && actor != null)
        {
            foreach (Renderer r in actor.GetComponentsInChildren<Renderer>(true))
            {
                if (hiddenBody.Exists(h => h.renderer == r)) continue;
                hiddenBody.Add((r, r.shadowCastingMode));
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
            }
        }
        else if (!hide)
        {
            foreach (var (r, mode) in hiddenBody)
                if (r != null) r.shadowCastingMode = mode;
            hiddenBody.Clear();
        }
    }

    public bool ThirdPerson => viewMode == CameraView.ThirdPerson;
    private CameraView shownMode;
    private void ApplyView()
    {
        shownMode = viewMode;
        HideBody(false);
        HideBody(!ThirdPerson);
        if (followCamera != null) followCamera.enabled = ThirdPerson;
        CryptChaseView.Set(followCamera, ThirdPerson);
        if (!ThirdPerson) SnapCamera();
    }

    private float WantedPitch => falling ? lookDownFalling : state == State.Running ? lookDownRunning : 2f + stairLookDown * ArrivalDown;

    // First person: the player's eyes.
    private void CameraPose(out Vector3 position, out Quaternion rotation)
    {
        Transform t = actor.transform;
        Vector3 forward = t.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
        forward.Normalize();
        rotation = Quaternion.LookRotation(forward, Vector3.up) * Quaternion.Euler(pitch, 0f, 0f);
        position = t.position + Vector3.up * eyeHeight + forward * eyeForward;
        float down = ArrivalDown;
        if (down > 0f) position += Vector3.up * (stairRise * down) - forward * (stairBack * down);
    }

    private void SnapCamera()
    {
        if (view == null || ThirdPerson) return;
        pitch = WantedPitch;
        CameraPose(out cameraPosition, out Quaternion rotation);
        view.transform.SetPositionAndRotation(cameraPosition, rotation);
    }

    private void LateUpdate()
    {
        if (!initialized || view == null) return;
        if (shownMode != viewMode) ApplyView();
        if (ThirdPerson) return;   // CryptChaseView
        pitch = Mathf.Lerp(pitch, WantedPitch, Time.deltaTime * (falling ? 9f : 5f));
        CameraPose(out Vector3 target, out Quaternion rotation);
        // First person sits on the eyes (no lag, or it would clip the walls in the turns).
        cameraPosition = target;
        Vector3 jitter = shake > 0f ? Random.insideUnitSphere * shake * 0.2f : Vector3.zero;
        view.transform.SetPositionAndRotation(cameraPosition + jitter, rotation);
        bool fast = state == State.Running && !handoff.Paused;
        float speedFactor = Mathf.InverseLerp(4f, 20f, Speed);
        float wanted = fast ? Mathf.Lerp(baseFov, fovRunning + speedFactor * 6f, 0.85f) : baseFov;
        view.fieldOfView = Mathf.Lerp(view.fieldOfView, wanted, Time.deltaTime * 4f);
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
        // The new player sees the whole row of arrows from the beginning.
        if (state == State.Memory) timer = showTime;
        Debug.Log("[Crypt] 원격 조작 시작: " + gateway.PlayerName, this);
    }

    private void OnRemoteEnded()
    {
        if (state == State.Finished || state == State.Advancing) handoff.Reset();
        else handoff.OnEnded();
        if (state == State.Memory) timer = showTime;
        inputRouter.UseLocalInput();
    }

    // ---------- HUD ----------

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
        DrawHud();
        if (state == State.Finished && resultLines != null)
        {
            switch (NaWaBaGUI.Result("REGION CLEAR!", RunRecord.DisplayLines()))
            {
                case 1: StageSceneLoader.LoadMap(this, this, newGameSceneName); break;
                case 2: StageSceneLoader.Load(lobbySceneName, this, this); break;
            }
        }
    }

    // The arrows, the progress row and the fail banner (also drawn on a game player's PC, where
    // this controller is off, from the host's values: HudState / ShowHud).
    public void DrawHud()
    {
        if (!initialized) return;
        EnsureArrow();
        if (statusText == null && !string.IsNullOrEmpty(statusLabel))
            NaWaBaGUI.Status(statusLabel);
        bool paused = handoff.Paused && state != State.Finished && state != State.Advancing;
        // Not under the chapter card (it covers the arrow row), not while still coming down.
        bool waiting = arriving || StageChapter.Showing;
        if (!paused && state == State.Memory && !waiting) DrawSequence();
        else if (state == State.Running || state == State.Failed || paused) DrawProgress();
        if (state == State.Failed)
            NaWaBaGUI.Banner(Loc.T(failedAtWall ? "NO TURN!" : "BLOCKED!") + "  ·  " + Loc.T("BACK TO THE START"), UITone.Danger, NaWaBaGUI.H * 0.42f);
    }

    // ---------- game players' PCs (decided 2026-12-01: the host runs the stage) ----------
    // What the HUD shows, as short text: state, wall, leg, fork, choice, timer (1/100 s), arrows, picks.
    public string HudState
    {
        get
        {
            var text = new System.Text.StringBuilder();
            text.Append((int)state).Append(',').Append(failedAtWall ? 1 : 0).Append(',').Append((int)leg).Append(',')
                .Append(forkIndex).Append(',').Append(choice).Append(',').Append(Mathf.RoundToInt(Mathf.Max(0f, timer) * 100f)).Append(',');
            foreach (int s in sequence) text.Append(s < 0 ? 'L' : 'R');
            text.Append(',');
            foreach (int p in picks) text.Append(p < 0 ? 'L' : p > 0 ? 'R' : '0');
            return text.ToString();
        }
    }

    public void ShowHud(string hud)
    {
        string[] part = (hud ?? "").Split(',');
        if (part.Length != 8 || !int.TryParse(part[0], out int s) || !int.TryParse(part[2], out int l) ||
            !int.TryParse(part[3], out int fork) || !int.TryParse(part[4], out int pick) ||
            !int.TryParse(part[5], out int centis) || part[6].Length > 32 || part[7].Length > 32) return;
        if (!System.Enum.IsDefined(typeof(State), s) || !System.Enum.IsDefined(typeof(Leg), l)) return;
        state = (State)s;
        failedAtWall = part[1] == "1";
        leg = (Leg)l;
        forkIndex = Mathf.Clamp(fork, 0, 64);
        choice = Mathf.Clamp(pick, -1, 1);
        timer = centis / 100f;
        sequence = new int[part[6].Length];
        for (int i = 0; i < sequence.Length; i++) sequence[i] = part[6][i] == 'L' ? -1 : 1;
        picks = new int[part[7].Length];
        for (int i = 0; i < picks.Length; i++) picks[i] = part[7][i] == 'L' ? -1 : part[7][i] == 'R' ? 1 : 0;
    }

    // The whole row of arrows with a countdown bar.
    private void DrawSequence()
    {
        float w = NaWaBaGUI.W;
        int n = sequence.Length;
        float size = Mathf.Clamp((w - 80f) / Mathf.Max(1, n) - 10f, 36f, 96f);
        float rowWidth = n * (size + 10f) - 10f;
        float x = (w - rowWidth) / 2f;
        float y = NaWaBaGUI.H * 0.38f;
        var panel = new Rect(x - 30f, y - 40f, rowWidth + 60f, size + 110f);
        NaWaBaGUI.Panel(panel);
        var ribbon = new Rect((w - 420f) / 2f, panel.y - 38f, 420f, 66f);
        NaWaBaGUI.Panel(ribbon, UITone.Accent);
        NaWaBaGUI.Label(new Rect(ribbon.x, ribbon.y, ribbon.width, ribbon.height - NaWaBaUIArt.Depth), Loc.T("REMEMBER!"), 28, Color.white);
        for (int i = 0; i < n; i++)
        {
            var cell = new Rect(x + i * (size + 10f), y, size, size);
            NaWaBaGUI.Panel(cell, UITone.Inset);
            DrawArrow(cell, sequence[i], NaWaBaUIArt.Gold);
            NaWaBaGUI.Label(new Rect(cell.x, cell.yMax + 2f, size, 22f), (i + 1).ToString(), 16, NaWaBaUIArt.SubText);
        }
        float left = Mathf.Clamp01(timer / Mathf.Max(0.01f, showTime));
        var bar = new Rect(x, y + size + 32f, rowWidth, 10f);
        NaWaBaGUI.Fill(bar, new Color(0.06f, 0.08f, 0.12f, 0.95f));
        NaWaBaGUI.Fill(new Rect(bar.x, bar.y, bar.width * left, bar.height), NaWaBaUIArt.Gold);
    }

    // Small row at the top: passed forks green, the current one shows the held choice.
    private void DrawProgress()
    {
        float w = NaWaBaGUI.W;
        int n = sequence.Length;
        const float size = 38f;
        float rowWidth = n * (size + 6f) - 6f;
        float x = (w - rowWidth) / 2f, y = 96f;
        NaWaBaGUI.Panel(new Rect(x - 14f, y - 10f, rowWidth + 28f, size + 26f));
        for (int i = 0; i < n; i++)
        {
            var cell = new Rect(x + i * (size + 6f), y, size, size);
            bool passed = i < forkIndex;
            bool current = i == forkIndex && state == State.Running && leg == Leg.ToFork;
            bool failedHere = state == State.Failed && i == forkIndex;
            UITone tone = passed ? UITone.Success : failedHere ? UITone.Danger : current ? UITone.Neutral : UITone.Inset;
            NaWaBaGUI.Panel(cell, tone);
            if (passed) DrawArrow(cell, picks[i], Color.white);
            else if (failedHere && picks[i] != 0) DrawArrow(cell, picks[i], Color.white);
            else NaWaBaGUI.Label(new Rect(cell.x, cell.y, cell.width, cell.height - 4f), "?", 18, NaWaBaUIArt.SubText);
        }

        // Big indicator of the held direction for the next fork.
        if (state != State.Running || leg == Leg.ToFail) return;
        float big = 80f;
        var spot = new Rect((w - big) / 2f, NaWaBaGUI.H - big - 40f, big, big);
        NaWaBaGUI.Panel(spot);
        if (choice != 0) DrawArrow(spot, choice, NaWaBaUIArt.Gold);
        else NaWaBaGUI.Label(new Rect(spot.x, spot.y, spot.width, spot.height - 4f), "?", 32, NaWaBaUIArt.Gold);
    }

    private void DrawArrow(Rect cell, int side, Color color)
    {
        if (Event.current.type != EventType.Repaint) return;
        Rect inner = new Rect(cell.x + cell.width * 0.18f, cell.y + cell.height * 0.15f, cell.width * 0.64f, cell.height * 0.64f);
        Color old = GUI.color;
        GUI.color = color;
        // The texture points right; flip it for left.
        GUI.DrawTextureWithTexCoords(inner, arrowTexture, side < 0 ? new Rect(1f, 0f, -1f, 1f) : new Rect(0f, 0f, 1f, 1f));
        GUI.color = old;
    }

    private void EnsureArrow()
    {
        if (arrowTexture != null) return;
        // Arrow pointing right: a shaft and a head, white on transparent.
        const int s = 64;
        arrowTexture = new Texture2D(s, s, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color32[s * s];
        for (int py = 0; py < s; py++)
            for (int px = 0; px < s; px++)
            {
                float u = (px + 0.5f) / s, v = (py + 0.5f) / s;
                bool shaft = u >= 0.08f && u <= 0.55f && Mathf.Abs(v - 0.5f) <= 0.13f;
                bool head = u > 0.5f && u <= 0.95f && Mathf.Abs(v - 0.5f) <= (0.95f - u) * 0.95f;
                pixels[py * s + px] = shaft || head ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0);
            }
        arrowTexture.SetPixels32(pixels);
        arrowTexture.Apply();
    }

    private T FindInScene<T>() where T : Component
    {
        foreach (T candidate in FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (candidate.gameObject.scene == gameObject.scene) return candidate;
        return null;
    }
}
