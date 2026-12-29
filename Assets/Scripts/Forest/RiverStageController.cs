using System.Collections.Generic;
using TMPro;
using UnityEngine;

// Region 3 (숲), game 1: jungle river rapids. The boat drifts down the river on its own; the
// player steers left/right and speeds up / slows down (forward / back). In bends the current
// pushes the boat to the outside, waterfalls speed it up. Rocks and logs damage the hull; the
// run fails when the hull breaks or the time runs out, and restarts from the top.
// The river forks twice (RiverCourse lanes): one current everywhere; the short way is narrow and
// crowded, the long way wide and simple (map v2, 2026-12-16).
// Difficulty: time limit and hull points (riverTimeLimit / riverHull).
// Handoff rule (user decision 2026-12-01, replaces "one player per try", like the crypt):
// approvals at any time during play, also mid-run - everything pauses for the handoff and the
// next player steers on from the same spot. Not while leaving the stage (cleared / finished).
// A clear in time: the boat glides on across the lake and comes to rest at the dock (RiverDock,
// the dock the vine canyon starts from), then the next game fades in (user request 2026-11-30).
// A game player steering (2026-12-02, the role split of 2026-12-01: moving = the runner's PC,
// hits / time / fail / clear = the host): their PC runs the boat itself (no round trip on the
// keys) from the host's numbers (NetState, every world message), checks the obstacles against
// what it shows and reports touches (RunnerContact "river"); the host follows the reported boat
// (ReportFromRunner), confirms hits (HitFromRunner) and keeps the clock, the hull and the result.
// Obstacles sway on one shared clock (also sent), so both PCs see them in the same place.
[DefaultExecutionOrder(-100)]
public class RiverStageController : MonoBehaviour, IStageFlow
{
    [Header("Connections (auto-found when empty)")]
    [SerializeField] private ClimbActorController actor;
    [SerializeField] private InputRouter inputRouter;
    [SerializeField] private RemoteInputGateway gateway;
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private RiverCourse course;
    [Tooltip("Boat model root (moved by this script; the player stands in it).")]
    [SerializeField] private Transform boat;

    [Header("Web display")]
    [SerializeField] private string stageId = "river";
    [SerializeField] private string stageName = "숲 1 · 급류 타기";

    [Header("Rules (difficulty overrides time limit and hull)")]
    [SerializeField, Range(20f, 180f)] private float timeLimit = 80f;
    [SerializeField, Range(1, 10)] private int hull = 4;
    [SerializeField, Min(0f)] private float readyTime = 3f;
    [Tooltip("On arrival the camera flies from the end of the river back to the boat (Space skips).")]
    [SerializeField] private bool playIntro = true;
    [SerializeField, Min(0.2f)] private float failPause = 2.2f;
    [SerializeField, Min(0f)] private float hostResumeDelay = 1.5f;
    [SerializeField, Min(0f)] private float nextStageDelay = 3f;

    [Header("Boat handling")]
    [SerializeField, Min(0.5f)] private float sideSpeed = 8.5f;
    [Tooltip("How fast the sideways speed follows the steering (1/s): eases in instead of a fixed ramp.")]
    [SerializeField, Min(0.5f)] private float steerResponse = 6f;
    [Tooltip("How fast the boat glides to a stop sideways when steering is let go (1/s).")]
    [SerializeField, Min(0.5f)] private float steerRelease = 3.5f;
    [Tooltip("How fast the bend's push changes (1/s), so it does not jump where the bend changes.")]
    [SerializeField, Min(0.5f)] private float bendPushEase = 3f;
    [Tooltip("How much of the steering turns the boat's nose (the rest is drift).")]
    [SerializeField, Range(0f, 1f)] private float steerYaw = 0.75f;
    [Tooltip("How much the camera turns with the boat's nose (0 = follows the river only).")]
    [SerializeField, Range(0f, 1f)] private float cameraFollowsNose = 0.45f;
    [Tooltip("Bends push the boat to the outside: speed^2 x curvature x this (m/s sideways).")]
    [SerializeField, Range(0f, 1.5f)] private float bendPush = 0.4f;
    [SerializeField, Min(0f)] private float maxBendPush = 4.5f;
    [Tooltip("Forward held: current x (1 + this).")]
    [SerializeField, Range(0f, 1f)] private float throttleGain = 0.45f;
    [Tooltip("Back held: current x (1 - this). The boat never stops.")]
    [SerializeField, Range(0f, 0.9f)] private float brakeGain = 0.45f;
    [Tooltip("Hit shape of the boat: three circles along it (front, middle, back).")]
    [SerializeField, Min(0.1f)] private float boatRadius = 0.5f;
    [SerializeField, Min(0f)] private float boatHalfLength = 1.3f;
    [Tooltip("Banks: how close the boat's middle may come (half the hull width + a little).")]
    [SerializeField, Min(0.1f)] private float bankMargin = 0.7f;
    [SerializeField, Min(0f)] private float invulnerableTime = 1.2f;
    [Tooltip("No damage for this long after GO.")]
    [SerializeField, Min(0f)] private float startGrace = 1f;
    [SerializeField, Range(0.1f, 1f)] private float hitSlow = 0.45f;
    [SerializeField, Min(0.1f)] private float slowRecover = 1.2f;
    [Tooltip("Player height above the boat root.")]
    [SerializeField] private float seatHeight = 0.25f;

    [Header("Camera")]
    [SerializeField] private float cameraBack = 5.2f;
    [SerializeField] private float cameraUp = 2.6f;
    [SerializeField] private float cameraLookAhead = 7f;
    [SerializeField] private float cameraSmooth = 0.08f;
    [SerializeField] private float fovFast = 66f;

    [Header("After the run")]
    [SerializeField] private string newGameSceneName = "Stage_Dodge";
    [SerializeField] private string lobbySceneName = "Lobby";

    private const string StageControls = "move";

    private enum State { Intro, Ready, Running, Failed, Advancing, Finished }

    private State state = State.Ready;
    private int countdownShown = -1;   // last countdown number that ticked
    private StageHandoff handoff;
    private RemoteInputSource stageRemoteInputSource;
    private bool initialized, usesPersistentGateway;

    private int tryNumber;   // a new one each time the run starts over (game players' PCs follow it)
    private int lane;
    private float s, lateral, lateralVelocity, speed, slowFactor = 1f, invulnerable, bendPushNow;
    private int hullLeft;
    private float elapsed, timer, advanceLeft, shake, hitFlash, bobClock, pitch;
    private bool failedOnTime, scraping;
    private Vector3 headingLocal = Vector3.forward;
    private readonly List<RiverObstacle> obstacles = new List<RiverObstacle>();
    private readonly List<RiverFloater> floaters = new List<RiverFloater>();
    private readonly List<RiverWaterFlow> flows = new List<RiverWaterFlow>();
    private TrailRenderer[] wakes = new TrailRenderer[0];

    // After a clear: a curve from the finish gate to the dock, travelled slowing down to a stop.
    private RiverDock dock;
    private bool onDockPath;
    private Vector3 dockP0, dockC1, dockC2, dockP1;
    private float dockLength, dockTravelled, dockSpeed;
    private readonly float[] dockTable = new float[33];   // arc length at t = i / 32

    private Camera view;
    private ClimbCameraController followCamera;
    private StageIntroCamera intro;
    private bool IntroPlaying => intro != null && intro.IsPlaying;
    private float baseFov = 60f;
    private Vector3 cameraPosition, cameraVelocity;
    private Rigidbody actorBody;
    private RigidbodyInterpolation savedInterpolation;

    private string nextScene = "";
    private string[] resultLines;
    private string statusLabel = "";

    private bool IsSinglePlayer => GameSession.Mode != GameMode.Multiplayer;   // a game player (MultiplayerClient) plays locally too
    private float TimeLeft => Mathf.Max(0f, timeLimit - elapsed);
    private bool Done => state == State.Finished || state == State.Advancing;

    private void Awake()
    {
        if (actor == null) actor = FindInScene<ClimbActorController>();
        if (inputRouter == null) inputRouter = FindInScene<InputRouter>();
        if (gateway == null) gateway = FindInScene<RemoteInputGateway>();
        if (course == null) course = FindInScene<RiverCourse>();
        if (actor == null || inputRouter == null || course == null || !course.IsValid)
        {
            Debug.LogError("RiverStageController: ClimbActorController, InputRouter, RiverCourse가 필요합니다. " +
                "'NaWaBa > 숲 급류 타기 만들기 (Stage_River)'를 실행하세요.", this);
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
                Debug.LogError("RiverStageController: 멀티플레이 세션을 찾을 수 없습니다. 로비에서 MULTI PLAY로 시작하세요.", this);
                usesPersistentGateway = false;
                gateway = null;
            }
        }

        NaWaBaDifficulty difficulty = GameSession.Difficulty;
        if (difficulty != null)
        {
            timeLimit = difficulty.RiverTimeLimit;
            hull = difficulty.RiverHull;
            if (!string.IsNullOrEmpty(difficulty.WebLabel) && !stageName.Contains("("))
                stageName = $"{stageName} ({difficulty.WebLabel})";
        }

        foreach (RiverObstacle o in FindObjectsByType<RiverObstacle>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (o.gameObject.scene == gameObject.scene) obstacles.Add(o);
        foreach (RiverFloater f in FindObjectsByType<RiverFloater>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (f.gameObject.scene == gameObject.scene) floaters.Add(f);
        foreach (RiverWaterFlow w in FindObjectsByType<RiverWaterFlow>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (w.gameObject.scene == gameObject.scene) flows.Add(w);
        if (boat != null) wakes = boat.GetComponentsInChildren<TrailRenderer>(true);
        dock = FindInScene<RiverDock>();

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
                Debug.LogError("RiverStageController: 스테이지 입력을 멀티플레이 세션에 연결하지 못했습니다.", this);
                usesPersistentGateway = false;
            }
        }
        if (!usesPersistentGateway) inputRouter.UseLocalInput();

        // The boat (and the player in it) is moved by this script: physics off, own camera.
        actor.Frozen = true;
        if (actorBody != null)
        {
            savedInterpolation = actorBody.interpolation;
            actorBody.interpolation = RigidbodyInterpolation.None;
        }
        if (followCamera != null) followCamera.enabled = false;
        BeginTry();
        // First arrival only (a retry goes straight to the countdown): the chapter card shows over
        // a flight down the river, then the countdown card, then GO.
        if (playIntro && view != null)
        {
            intro = view.GetComponent<StageIntroCamera>();
            if (intro == null) intro = view.gameObject.AddComponent<StageIntroCamera>();
            intro.SetShot(9f, 12f, 11f);
            state = State.Intro;
            if (intro.TryMapArrival(followCamera, actor, () => handoff.Paused, FinishArrival, this)) return;
            intro.Play(IntroRoute(), null, OnIntroFinished);
        }
        ShowChapter();
    }

    private static void ShowChapter() =>
        StageChapter.Arrive("숲 1 · 급류 타기", "정글의 강을 따라", "무덤 너머 깊은 숲. 보트를 타고 급류를 내려간다.");

    private void FinishArrival()
    {
        if (!isActiveAndEnabled) return;
        ShowChapter();
        OnIntroFinished();
    }

    // Points along the safe way (left at every fork) from the finish back to the boat.
    private List<Vector3> IntroRoute()
    {
        var route = new List<Vector3>();
        Transform t = course.transform;
        int lane = course.StartLane;
        for (int guard = 0; guard < 64; guard++)
        {
            RiverCourse.Lane l = course.Get(lane);
            for (float at = 0f; at < l.Length; at += 15f)
                route.Add(t.TransformPoint(course.Sample(lane, at, out _, out _)));
            if (l.IsFinish) break;
            lane = l.next[0];
        }
        route.Reverse();
        return route;
    }

    private void OnIntroFinished()
    {
        if (state != State.Intro) return;
        state = State.Ready;
        timer = readyTime;
        // The river camera takes over smoothly from where the flight ended.
        if (view != null) cameraPosition = view.transform.position;
        cameraVelocity = Vector3.zero;
    }

    private void OnDisable()
    {
        if (IntroPlaying) intro.Skip();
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
        handoff?.Reset();
    }

    public void PrepareToLeave() => enabled = false;

    // ---------- tries ----------

    // Back to the top with a full hull and the whole time.
    private void BeginTry()
    {
        state = State.Ready;
        timer = readyTime;
        tryNumber++;
        lane = course.StartLane;
        s = 0f;
        lateral = 0f;
        lateralVelocity = 0f;
        bendPushNow = 0f;
        speed = 0f;
        slowFactor = 1f;
        invulnerable = 0f;
        leaningOn = null;
        hullLeft = hull;
        elapsed = 0f;
        failedOnTime = false;
        onDockPath = false;
        foreach (RiverObstacle o in obstacles) if (o != null) o.ResetSway();
        PlaceBoat(0f, true);
        // No wake line from where the boat broke back to the start.
        foreach (TrailRenderer wake in wakes) if (wake != null) wake.Clear();
        SnapCamera();
    }

    private SceneSound waterSound;

    private void Update()
    {
        if (!initialized) return;
        float dt = Time.deltaTime;
        handoff.Tick(dt);

        // Handoff at any time while playing (the boat pauses and goes on as it was).
        if (usesPersistentGateway)
            gateway.AllowRemoteApproval = gateway.isActiveAndEnabled && inputRouter.isActiveAndEnabled && !Done;

        actor.Frozen = true;
        if (ArrivalFrame == 0)
        {
            actor.ScriptedVelocity = Vector3.zero;   // standing in the boat (idle pose)
            actor.ScriptedGrounded = true;
        }
        bool paused = handoff.Paused && !Done;
        if (!paused && state == State.Running && boat != null)
            SceneSound.Sustain(ref waterSound, boat, "Boat_Water_Loop", .38f);
        foreach (RiverObstacle o in obstacles) if (o != null) o.Paused = paused;
        foreach (RiverFloater f in floaters)
        {
            if (f == null) continue;
            f.Paused = paused;
            if (!paused && state == State.Running && boat != null)
                f.CheckBoatContact(boat, boatRadius, boatHalfLength);
        }
        foreach (RiverWaterFlow w in flows) if (w != null) w.Paused = paused;
        if (paused)
        {
            SetStatus(handoff.Label);
            return;
        }
        if (state == State.Running && ArrivalFrame == 0) RunRecord.AddControlTime(gateway, dt);
        if (shake > 0f) shake = Mathf.Max(0f, shake - dt * 2.5f);
        if (hitFlash > 0f) hitFlash = Mathf.Max(0f, hitFlash - dt * 2f);
        bobClock += dt;

        switch (state)
        {
            case State.Intro:
                if (ArrivalFrame == 0) PlaceBoat(dt, false);
                SetStatus("(SPACE: SKIP)");
                break;
            case State.Ready:
                PlaceBoat(dt, false);
                // The title card covers the river: the countdown starts once it is gone.
                if (StageChapter.Showing)
                {
                    timer = readyTime;
                    SetStatus("READY");
                    break;
                }
                timer -= dt;
                // The countdown card in the middle shows the number; the top line stays short.
                SetStatus(timer > 0f ? "READY" : "GO!");
                int number = Mathf.CeilToInt(timer);
                if (timer > 0f && number != countdownShown)
                {
                    countdownShown = number;   // also ticks again when the countdown restarts
                    StageSound.Play(NaWaBaSfx.Countdown);
                }
                if (timer <= 0f)
                {
                    countdownShown = -1;
                    StageSound.Play(NaWaBaSfx.CountdownGo);
                    state = State.Running;
                    speed = RiverCourse.CurrentSpeed;
                    invulnerable = startGrace;
                }
                break;
            case State.Running:
                elapsed += dt;
                if (FollowsRunner) FollowRunner(dt);
                else Drive(dt, inputRouter.isActiveAndEnabled ? Vector2.ClampMagnitude(inputRouter.ReadMove(), 1f) : Vector2.zero);
                if (state == State.Running && TimeLeft <= 0f)
                {
                    failedOnTime = true;
                    Fail();
                }
                // Time, hull and speed in the top line (2026-12-16 user request, no side panel).
                if (state == State.Running)
                    SetStatus(Loc.F("TIME {0:0.0}s  ·  HULL {1}/{2}  ·  SPEED {3:0} km/h", TimeLeft, hullLeft, hull, speed * 3.6f));
                break;
            case State.Failed:
                timer -= dt;
                // The broken boat drifts on slowly.
                speed = Mathf.MoveTowards(speed, 0f, dt * 6f);
                Move(dt, 0f);
                PlaceBoat(dt, false);
                SetStatus(failedOnTime ? "TIME OVER!" : "BOAT BROKE!");
                if (timer <= 0f) BeginTry();
                break;
            case State.Advancing:
                advanceLeft -= dt;
                if (onDockPath) GlideToDock(dt);
                else
                {
                    speed = Mathf.MoveTowards(speed, 0f, dt * 4f);
                    PlaceBoat(dt, false);
                }
                SetStatus(advanceLeft > 0f ? Loc.F("CLEAR!\nNEXT STAGE IN {0}", Mathf.CeilToInt(advanceLeft)) : "LOADING...");
                if (advanceLeft <= 0f && !StageSceneLoader.IsLoading &&
                    !StageSceneLoader.Load(nextScene, this, this, carryControl: true))
                    FinishRun(RunRecord.Current(gateway));
                break;
            case State.Finished:
                speed = Mathf.MoveTowards(speed, 0f, dt * 4f);
                PlaceBoat(dt, false);
                SetStatus("REGION CLEAR!");
                break;
        }
    }

    // ---------- boat ----------

    private void Drive(float dt, Vector2 move)
    {
        float throttle = Mathf.Clamp(move.y, -1f, 1f);
        float factor = throttle >= 0f ? 1f + throttle * throttleGain : 1f + throttle * brakeGain;
        slowFactor = Mathf.MoveTowards(slowFactor, 1f, dt / slowRecover);
        float wanted = RiverCourse.CurrentSpeed * factor * slowFactor * (scraping ? 0.8f : 1f);
        speed = Mathf.MoveTowards(speed, wanted, dt * 9f);
        if (leanLeft > 0f) leanLeft -= dt;
        if (invulnerable > 0f) invulnerable = Mathf.Max(0f, invulnerable - dt);

        Move(dt, move.x);
        if (state != State.Running) return;
        PlaceBoat(dt, false);
        CheckObstacles();
        // Never stuck: whatever it rubs against, the current keeps the boat going.
        if (state == State.Running) speed = Mathf.Max(speed, RiverCourse.CurrentSpeed * 0.35f);
    }

    // The obstacle hit last hurts again only after the boat was clear of it for this long.
    private const float LeanGap = 2f;
    private RiverObstacle leaningOn;
    private float leanLeft;

    // Downstream by the speed, sideways by the steering (and the bend's push); changes lane at the ends.
    private void Move(float dt, float steer)
    {
        // Eased: picks up quickly when steering, glides out when let go (a fixed ramp felt stiff).
        float target = steer * sideSpeed;
        bool harder = Mathf.Abs(target) > Mathf.Abs(lateralVelocity) || Mathf.Sign(target) != Mathf.Sign(lateralVelocity);
        float rate = Mathf.Abs(steer) > 0.05f && harder ? steerResponse : steerRelease;
        lateralVelocity = Mathf.Lerp(lateralVelocity, target, 1f - Mathf.Exp(-rate * dt));
        float push = Mathf.Clamp(-course.Curvature(lane, s) * speed * speed * bendPush, -maxBendPush, maxBendPush);
        bendPushNow = Mathf.Lerp(bendPushNow, push, 1f - Mathf.Exp(-bendPushEase * dt));
        push = bendPushNow + course.ForkCrossCurrent(lane, s, steer, speed, bankMargin);
        float before = lateral;
        lateral += (lateralVelocity + push) * dt;
        // The inside of a bend is really shorter (same current everywhere, map v3).
        s += speed * dt * course.Progress(lane, s, before);

        while (s >= course.Get(lane).Length)
        {
            RiverCourse.Lane current = course.Get(lane);
            if (current.IsFinish)
            {
                s = current.Length;
                // A game player's PC waits there for the host to call the clear.
                if (runnerSim) parked = true;
                else if (state == State.Running) Clear();
                break;
            }
            float over = s - current.Length;
            s = over;
            if (current.IsFork)
            {
                course.Sample(lane, current.Length, out Vector3 incoming, out _);
                Vector3 displacement = incoming * over + RiverCourse.Right(incoming) * lateral;
                bool goLeft = lateral < 0f || (lateral == 0f && steer < 0f);
                lane = current.next[goLeft ? 0 : 1];
                course.Sample(lane, 0f, out Vector3 outgoing, out _);
                s = Mathf.Max(0f, Vector3.Dot(displacement, outgoing));
                lateral = Vector3.Dot(displacement, RiverCourse.Right(outgoing));
            }
            else lane = current.next[0];
        }

        course.FollowFork(ref lane, ref s, ref lateral, bankMargin);
        course.Sample(lane, s, out _, out float halfWidth);
        float limit = Mathf.Max(0f, halfWidth - bankMargin);
        scraping = false;
        if (Mathf.Abs(lateral) > limit)
        {
            scraping = Mathf.Sign(lateralVelocity + push) == Mathf.Sign(lateral);
            lateral = Mathf.Clamp(lateral, -limit, limit);
            if (Mathf.Sign(lateralVelocity) == Mathf.Sign(lateral)) lateralVelocity = 0f;
        }
        // The island in a bend: slides the boat along its side, never slows it (the side it came
        // from is kept, so nothing picks a way for the player).
        if (course.KeepOffIsland(lane, s, ref lateral, before, bankMargin))
        {
            course.IslandAt(lane, s, out _, out _, out float center);
            if ((lateral < center) == (lateralVelocity > 0f)) lateralVelocity = 0f;
        }
    }

    // The boat is three circles along its length. Touching an obstacle's shape (BlockRadius, about
    // what is seen) pushes it out and damages the hull; scenery (Harmless) only pushes.
    private void CheckObstacles()
    {
        Vector3 middle = boat != null ? boat.position : actor.transform.position;
        Vector3 forward = boat != null ? boat.forward : actor.transform.forward;
        forward.y = 0f;
        forward = forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward;
        course.Sample(lane, s, out Vector3 tangentLocal, out _);
        Vector3 tangent = course.transform.TransformDirection(tangentLocal);
        Vector3 right = course.transform.TransformDirection(RiverCourse.Right(tangentLocal));
        foreach (RiverObstacle o in obstacles)
        {
            if (o == null || !o.isActiveAndEnabled) continue;
            float best = 0f;
            Vector3 normal = Vector3.zero;
            float block = o.BlockRadius + boatRadius;
            for (int k = -1; k <= 1; k++)
            {
                Vector3 at = middle + forward * (boatHalfLength * k);
                Vector3 q = o.Closest(at);
                Vector3 d = at - q;
                d.y = 0f;
                if (d.sqrMagnitude >= block * block) continue;
                float dist = d.magnitude;
                float overlap = block - dist;
                if (overlap <= best) continue;
                best = overlap;
                normal = dist > 0.001f ? d / dist : (lateral >= 0f ? right : -right);
            }
            if (best <= 0f) continue;
            // Pushed out sideways (and back when it runs straight into it).
            float side = Vector3.Dot(normal, right);
            float sign = Mathf.Abs(side) > 0.05f ? Mathf.Sign(side) : (lateral >= 0f ? 1f : -1f);
            lateral += sign * best * Mathf.Max(0.5f, Mathf.Abs(side));
            float back = Mathf.Max(0f, -Vector3.Dot(normal, tangent));
            s = Mathf.Max(0f, s - best * back);
            if (o.Harmless)
            {
                // Only a scrape: kept out, loses a little speed.
                if (Mathf.Sign(lateralVelocity) != sign) lateralVelocity = 0f;
                speed *= 1f - 0.5f * back;
                scraping = true;
                continue;
            }
            lateralVelocity = sign * sideSpeed * 0.6f;
            // Leaning on the obstacle that was just hit: one crash, not another one every time the
            // short safety runs out.
            if (o == leaningOn && leanLeft > 0f) leanLeft = LeanGap;
            else if (invulnerable <= 0f)
            {
                leaningOn = o;
                leanLeft = LeanGap;
                Hit(o);
            }
            if (state != State.Running) return;
        }
    }

    private void Hit(RiverObstacle o)
    {
        if (runnerSim)
        {
            RunnerHit(o);
            return;
        }
        hullLeft = Mathf.Max(0, hullLeft - 1);
        invulnerable = invulnerableTime;
        slowFactor = hitSlow;
        speed *= hitSlow;
        shake = 0.7f;
        hitFlash = 1f;
        o.Flash();
        o.PlayImpact();
        Debug.Log($"[River] hit {o.name}, hull {hullLeft}/{hull}", this);
        if (hullLeft <= 0) Fail();
    }

    private void PlaceBoat(float dt, bool snap)
    {
        Vector3 center = course.Sample(lane, s, out Vector3 tangent, out _);
        Vector3 right = RiverCourse.Right(tangent);
        Vector3 local = center + right * lateral;
        Vector3 wantedHeading = (tangent * Mathf.Max(2f, speed) + right * (lateralVelocity * steerYaw)).normalized;
        headingLocal = snap ? tangent : Vector3.Slerp(headingLocal, wantedHeading, Mathf.Clamp01(dt * 6f));

        Transform t = course.transform;
        float wantedPitch = -Mathf.Atan(course.Slope(lane, s)) * Mathf.Rad2Deg;
        pitch = snap ? wantedPitch : Mathf.Lerp(pitch, wantedPitch, Mathf.Clamp01(dt * 8f));
        float roll = -lateralVelocity * 1.4f + (state == State.Failed ? 12f : 0f);
        SetBoatPose(t.TransformPoint(local), t.TransformDirection(headingLocal), roll);
    }

    // Boat at a world point (on the water), facing along forward; the player stands in it.
    private void SetBoatPose(Vector3 water, Vector3 forward, float roll)
    {
        float bob = Mathf.Sin(bobClock * 2.3f) * 0.05f + (state == State.Failed ? -0.15f : 0f);
        Vector3 position = water + Vector3.up * bob;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
        Quaternion yaw = Quaternion.LookRotation(forward.normalized, Vector3.up);
        roll += Mathf.Sin(bobClock * 1.7f) * 1.5f;
        Quaternion boatRotation = yaw * Quaternion.Euler(pitch, 0f, roll);
        if (boat != null) boat.SetPositionAndRotation(position, boatRotation);

        Vector3 seat = boat != null ? boat.position + boat.up * seatHeight : position + Vector3.up * seatHeight;
        actor.transform.SetPositionAndRotation(seat, yaw);
        if (actorBody != null)
        {
            actorBody.position = seat;
            actorBody.rotation = yaw;
        }
    }

    // ---------- results ----------

    private void Fail()
    {
        state = State.Failed;
        timer = failPause;
        shake = 0.8f;
        RunRecord.Player player = RunRecord.NoteFail(gateway);
        Debug.Log($"[River] {player.Name} failed ({(failedOnTime ? "time" : "hull")}) at {RouteName}", this);
        if (usesPersistentGateway)
            gateway.ReportRunEvent("failed", failedOnTime
                ? $"{player.Name} 시간 안에 도착하지 못했다! 처음부터 다시"
                : $"{player.Name}의 보트가 부서졌다! 처음부터 다시");
    }

    private void Clear()
    {
        RunRecord.Player player = RunRecord.NoteClear(gateway, stageName);
        Debug.Log($"[River] {player.Name} reached the finish in {elapsed:0.0}s, hull {hullLeft}/{hull}", this);
        nextScene = StageSceneLoader.NextStage(gameObject.scene.name, "");
        if (StageSceneLoader.CanLoad(nextScene))
        {
            state = State.Advancing;
            // On to the dock first (when the scene has one), then the next game.
            advanceLeft = BeginDocking() + nextStageDelay;
            StageChapter.Continue("급류 끝 선착장에 닿았다 — 건너편 절벽 위에 유적이 보인다", advanceLeft);
            if (usesPersistentGateway)
                gateway.ReportRunEvent("stage_cleared", $"{player.Name}님이 {stageName} 클리어! ({elapsed:0}초) 다음 게임으로 이어집니다");
            return;
        }
        StageSceneLoader.CompleteRegion(gameObject.scene.name, nextScene);
        FinishRun(player);
    }

    // ---------- to the dock ----------

    // Sets up the glide from where the boat crossed the finish to the dock. Returns how long it
    // takes at most (0 without a dock).
    private float BeginDocking()
    {
        onDockPath = false;
        if (dock == null) return 0f;
        Transform t = course.transform;
        Vector3 center = course.Sample(lane, s, out Vector3 tangent, out _);
        dockP0 = t.TransformPoint(center + RiverCourse.Right(tangent) * lateral);
        Vector3 d0 = t.TransformDirection(headingLocal);
        d0.y = 0f;
        d0 = d0.sqrMagnitude > 0.0001f ? d0.normalized : Vector3.forward;
        dockP1 = dock.transform.position;
        Vector3 d1 = dock.transform.forward;
        d1.y = 0f;
        d1 = d1.sqrMagnitude > 0.0001f ? d1.normalized : d0;
        float straight = Vector3.Distance(dockP0, dockP1);
        if (straight < 1f) return 0f;
        dockC1 = dockP0 + d0 * straight * 0.4f;
        dockC2 = dockP1 - d1 * straight * 0.4f;
        dockTable[0] = 0f;
        Vector3 previous = dockP0;
        for (int i = 1; i < dockTable.Length; i++)
        {
            Vector3 p = DockCurve(i / (float)(dockTable.Length - 1));
            dockTable[i] = dockTable[i - 1] + Vector3.Distance(previous, p);
            previous = p;
        }
        dockLength = dockTable[dockTable.Length - 1];
        dockTravelled = 0f;
        dockSpeed = Mathf.Clamp(speed, 8f, 14f);
        onDockPath = true;
        Debug.Log($"[River] gliding to the dock ({dockLength:0} m)", this);
        return 2f * dockLength / dockSpeed;   // slowing down evenly to a stop
    }

    private Vector3 DockCurve(float u)
    {
        float v = 1f - u;
        return v * v * v * dockP0 + 3f * v * v * u * dockC1 + 3f * v * u * u * dockC2 + u * u * u * dockP1;
    }

    private float DockParameter(float distance)
    {
        for (int i = 1; i < dockTable.Length; i++)
        {
            if (dockTable[i] < distance) continue;
            float span = dockTable[i] - dockTable[i - 1];
            float k = span > 0.0001f ? (distance - dockTable[i - 1]) / span : 0f;
            return (i - 1 + k) / (dockTable.Length - 1);
        }
        return 1f;
    }

    // Slows down evenly (v^2 falls with the distance) and rests at the dock, bobbing.
    private void GlideToDock(float dt)
    {
        float left = Mathf.Max(0f, 1f - dockTravelled / dockLength);
        speed = left > 0f ? Mathf.Max(0.6f, dockSpeed * Mathf.Sqrt(left)) : 0f;
        dockTravelled = Mathf.Min(dockLength, dockTravelled + speed * dt);
        float u = DockParameter(dockTravelled);
        Vector3 at = DockCurve(u);
        Vector3 ahead = DockCurve(Mathf.Min(1f, u + 0.02f)) - DockCurve(Mathf.Max(0f, u - 0.02f));
        pitch = Mathf.Lerp(pitch, 0f, Mathf.Clamp01(dt * 4f));
        lateralVelocity = Mathf.Lerp(lateralVelocity, 0f, Mathf.Clamp01(dt * 3f));
        SetBoatPose(at, ahead.sqrMagnitude > 0.0001f ? ahead : dock.transform.forward, -lateralVelocity * 1.4f);
    }

    private void FinishRun(RunRecord.Player player)
    {
        state = State.Finished;
        RunRecord.Finish();
        resultLines = RunRecord.SummaryLines();
        StageSceneLoader.ResultShowing = true;
        Debug.Log("[River] REGION CLEAR, last: " + player.Name, this);
        if (usesPersistentGateway)
        {
            if (gateway.HasAuthority) gateway.EndRunControl();
            gateway.ReportRunEvent("run_result", $"급류를 건너 숲에 도착했다! 지역 클리어 · 마지막: {player.Name}", resultLines);
        }
    }

    private string RouteName => course.Get(lane).label ?? "";

    // ---------- camera ----------

    internal int ArrivalFrame => intro != null ? intro.ArrivalFrame : 0;

    internal void CameraPose(out Vector3 position, out Quaternion rotation)
    {
        Transform t = course.transform;
        course.Sample(lane, s, out Vector3 tangentLocal, out _);
        Vector3 along = onDockPath && boat != null ? boat.forward
            : t.TransformDirection(Vector3.Slerp(tangentLocal, headingLocal, cameraFollowsNose));
        along.y = 0f;
        along = along.sqrMagnitude > 0.0001f ? along.normalized : Vector3.forward;
        Vector3 at = boat != null ? boat.position : actor.transform.position;
        position = at - along * cameraBack + Vector3.up * cameraUp;
        Vector3 look = at + along * cameraLookAhead + Vector3.up * 0.8f;
        rotation = Quaternion.LookRotation(look - position, Vector3.up);
    }

    private void SnapCamera()
    {
        if (view == null) return;
        CameraPose(out cameraPosition, out Quaternion rotation);
        cameraVelocity = Vector3.zero;
        view.transform.SetPositionAndRotation(cameraPosition, rotation);
    }

    private void LateUpdate()
    {
        if (!initialized || view == null || IntroPlaying) return;
        UpdateCamera(state == State.Running && !handoff.Paused);
    }

    private void UpdateCamera(bool fast)
    {
        CameraPose(out Vector3 target, out Quaternion rotation);
        cameraPosition = Vector3.SmoothDamp(cameraPosition, target, ref cameraVelocity, cameraSmooth);
        Vector3 jitter = shake > 0f ? Random.insideUnitSphere * shake * 0.25f : Vector3.zero;
        Quaternion smooth = Quaternion.Slerp(view.transform.rotation, rotation, Mathf.Clamp01(Time.deltaTime * 8f));
        view.transform.SetPositionAndRotation(cameraPosition + jitter, smooth);
        float k = Mathf.InverseLerp(6f, 16f, speed);
        float wanted = fast ? Mathf.Lerp(baseFov, fovFast, k) : baseFov;
        view.fieldOfView = Mathf.Lerp(view.fieldOfView, wanted, Time.deltaTime * 3f);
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
        // The new player gets the whole countdown.
        if (state == State.Ready) timer = readyTime;
        Debug.Log("[River] 원격 조작 시작: " + gateway.PlayerName, this);
    }

    private void OnRemoteEnded()
    {
        if (Done) handoff.Reset();
        else handoff.OnEnded();
        if (state == State.Ready) timer = readyTime;
        inputRouter.UseLocalInput();
    }

    // ---------- a game player steering: the host's side ----------

    // The boat as the runner's PC last reported it (GameHostTurns), and when.
    private GameBoatState report;
    private float reportAt = -10f;

    // The host's character follows a game player's PC and their boat reports are fresh.
    private bool FollowsRunner => actor.Mirrored && report != null && report.tryNumber == tryNumber &&
                                  Time.unscaledTime - reportAt < 0.6f;

    public void ReportFromRunner(GameBoatState b)
    {
        if (!initialized || !enabled || b == null || state != State.Running || b.tryNumber != tryNumber) return;
        if (b.lane < 0 || b.lane >= course.LaneCount || !Finite(b.s) || !Finite(b.lateral) || !Finite(b.lv) || !Finite(b.speed)) return;
        RiverCourse.Lane l = course.Get(b.lane);
        float at = Mathf.Clamp(b.s, 0f, l.Length);
        course.Sample(b.lane, at, out _, out float halfWidth);
        report = new GameBoatState {
            tryNumber = b.tryNumber, lane = b.lane, s = at,
            lateral = Mathf.Clamp(b.lateral, -halfWidth, halfWidth), lv = Mathf.Clamp(b.lv, -30f, 30f),
            speed = Mathf.Clamp(b.speed, 0f, 60f)
        };
        reportAt = Time.unscaledTime;
    }

    private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

    // Where the runner's PC has the boat (carried on by the time since the report, smoothed so the
    // web video does not step at the message rate). The finish reached there = the clear here.
    private void FollowRunner(float dt)
    {
        if (invulnerable > 0f) invulnerable = Mathf.Max(0f, invulnerable - dt);
        RiverCourse.Lane l = course.Get(report.lane);
        float age = Mathf.Min(0.15f, Time.unscaledTime - reportAt);
        float targetS = Mathf.Min(l.Length, report.s + report.speed * age);
        if (report.lane != lane || Mathf.Abs(targetS - s) > 10f)
        {
            lane = report.lane;
            s = targetS;
            lateral = report.lateral;
        }
        else
        {
            float k = 1f - Mathf.Exp(-12f * dt);
            s = Mathf.Lerp(s, targetS, k);
            lateral = Mathf.Lerp(lateral, report.lateral, k);
        }
        lateralVelocity = report.lv;
        speed = report.speed;
        PlaceBoat(dt, false);
        if (l.IsFinish && report.s >= l.Length - 0.01f) Clear();
    }

    // The runner's PC touched an obstacle: the host decides (same rules as its own hits).
    public void HitFromRunner(RiverObstacle o)
    {
        if (!initialized || !enabled || o == null || o.Harmless || !obstacles.Contains(o) ||
            state != State.Running || handoff.Paused || invulnerable > 0f) return;
        // Not believable that far from the boat (the report is a little late, so not too strict).
        Vector3 at = boat != null ? boat.position : actor.transform.position;
        Vector3 d = o.Closest(at) - at;
        d.y = 0f;
        if (d.magnitude > o.BlockRadius + boatRadius + boatHalfLength + 4f) return;
        Hit(o);
    }

    // Host -> game players (RiverVisualSync), every world message while it changes.
    public string NetState
    {
        get
        {
            if (!initialized) return "";
            var c = System.Globalization.CultureInfo.InvariantCulture;
            float clock = obstacles.Count > 0 && obstacles[0] != null ? obstacles[0].Clock : 0f;
            return string.Join(";", "R1", tryNumber.ToString(c), ((int)state).ToString(c),
                handoff.Paused && !Done ? "1" : "0", hullLeft.ToString(c), hull.ToString(c),
                elapsed.ToString("0.00", c), timeLimit.ToString("0.0", c), timer.ToString("0.00", c), clock.ToString("0.000", c),
                lane.ToString(c), s.ToString("0.00", c), lateral.ToString("0.00", c), lateralVelocity.ToString("0.00", c),
                speed.ToString("0.00", c), invulnerable.ToString("0.00", c), ArrivalFrame.ToString(c));
        }
    }

    // ---------- a game player steering: their PC (this controller is switched off there) ----------

    private struct HostLook
    {
        public int tryNumber, hullLeft, hull, lane;
        public State state;
        public bool paused;
        public float elapsed, timeLimit, timer, clock, s, lateral, lv, speed, invulnerable, at;
    }

    private HostLook look;
    private GraveShipArrival clientArrival;
    private bool lookKnown, runnerSim, parked;
    private int simTry, parkedTry = -1;   // parkedTry: the try this PC already brought to the finish
    private float halfTrip = 0.05f;

    public bool RunnerDriving => runnerSim;

    // What this PC sends with the keys while it steers.
    public GameBoatState RunnerBoat => runnerSim
        ? new GameBoatState { tryNumber = simTry, lane = lane, s = s, lateral = lateral, lv = lateralVelocity, speed = speed }
        : null;

    public void ShowHostState(string text)
    {
        if (!initialized || string.IsNullOrEmpty(text)) return;
        string[] f = text.Split(';');
        if ((f.Length != 16 && f.Length != 17) || f[0] != "R1") return;
        int arrivalFrame = 0;
        if (f.Length == 17 && (!int.TryParse(f[16], out arrivalFrame) ||
            arrivalFrame < 0 || arrivalFrame > GraveShipArrival.LastFrame)) return;
        var c = System.Globalization.CultureInfo.InvariantCulture;
        const System.Globalization.NumberStyles n = System.Globalization.NumberStyles.Float;
        var l = new HostLook { at = Time.unscaledTime, paused = f[3] == "1" };
        if (!int.TryParse(f[1], n, c, out l.tryNumber) || !int.TryParse(f[2], n, c, out int st) ||
            !int.TryParse(f[4], n, c, out l.hullLeft) || !int.TryParse(f[5], n, c, out l.hull) ||
            !float.TryParse(f[6], n, c, out l.elapsed) || !float.TryParse(f[7], n, c, out l.timeLimit) ||
            !float.TryParse(f[8], n, c, out l.timer) || !float.TryParse(f[9], n, c, out l.clock) ||
            !int.TryParse(f[10], n, c, out l.lane) || !float.TryParse(f[11], n, c, out l.s) ||
            !float.TryParse(f[12], n, c, out l.lateral) || !float.TryParse(f[13], n, c, out l.lv) ||
            !float.TryParse(f[14], n, c, out l.speed) || !float.TryParse(f[15], n, c, out l.invulnerable)) return;
        if (st < 0 || st > (int)State.Finished || l.lane < 0 || l.lane >= course.LaneCount || l.hull < 1 || l.hull > 20 ||
            !Finite(l.s) || !Finite(l.lateral) || !Finite(l.lv) || !Finite(l.speed) || !Finite(l.clock) ||
            !Finite(l.elapsed) || !Finite(l.timer) || !Finite(l.timeLimit) || !Finite(l.invulnerable)) return;
        l.state = (State)st;
        look = l;
        lookKnown = true;
        GraveArrivalVisualSync.Show(ref clientArrival, arrivalFrame, this);
        hullLeft = Mathf.Clamp(l.hullLeft, 0, l.hull);
        hull = l.hull;
        timeLimit = l.timeLimit;

        // The obstacles' shared clock, where the host is now (half the round trip ahead while it runs).
        float clock = l.clock + (l.paused ? 0f : halfTrip);
        foreach (RiverObstacle o in obstacles)
        {
            if (o == null) continue;
            o.Paused = l.paused;
            if (Mathf.Abs(o.Clock - clock) > 0.12f) o.Clock = clock;
        }
        foreach (RiverFloater fl in floaters) if (fl != null) fl.Paused = l.paused;
        foreach (RiverWaterFlow w in flows) if (w != null) w.Paused = l.paused;
    }

    // Every frame on a game player's PC (RiverRunnerDriver): steer while it is this PC's turn and
    // the host's boat runs, otherwise follow the host's numbers (camera, HUD).
    public void ClientUpdate(float dt, bool myTurn, Vector2 move, float halfRoundTrip)
    {
        if (!initialized || !lookKnown) return;
        halfTrip = Mathf.Clamp(halfRoundTrip, 0f, 0.5f);
        bool running = look.state == State.Running && !look.paused;
        if (running && boat != null)
            foreach (RiverFloater floater in floaters)
                if (floater != null) floater.CheckBoatContact(boat, boatRadius, boatHalfLength);
        if (running && boat != null) SceneSound.Sustain(ref waterSound, boat, "Boat_Water_Loop", .38f);
        if (runnerSim && (!myTurn || !running || look.tryNumber != simTry)) StopRunnerSim();
        if (!runnerSim && myTurn && running && look.tryNumber != parkedTry) StartRunnerSim();

        float since = Time.unscaledTime - look.at;
        elapsed = look.elapsed + (running ? Mathf.Min(1f, since + halfTrip) : 0f);
        timer = look.timer - (look.paused ? 0f : since);
        if (shake > 0f) shake = Mathf.Max(0f, shake - dt * 2.5f);
        if (hitFlash > 0f) hitFlash = Mathf.Max(0f, hitFlash - dt * 2f);
        bobClock += dt;

        if (runnerSim)
        {
            actor.Frozen = true;
            actor.ScriptedVelocity = Vector3.zero;   // standing in the boat (idle pose)
            actor.ScriptedGrounded = true;
            if (parked)
            {
                parkedTry = simTry;
                speed = Mathf.MoveTowards(speed, 0f, dt * 4f);
                PlaceBoat(dt, false);
            }
            else Drive(dt, move);
            return;
        }
        // Watching (or the host moves the boat): the host's boat, shown by WorldSync.
        state = look.state;
        lane = look.lane;
        s = look.s;
        speed = look.speed;
        onDockPath = look.state == State.Advancing || look.state == State.Finished;
        if (boat != null)
        {
            Vector3 f = course.transform.InverseTransformDirection(boat.forward);
            f.y = 0f;
            if (f.sqrMagnitude > 0.0001f) headingLocal = f.normalized;
        }
    }

    private void StartRunnerSim()
    {
        runnerSim = true;
        parked = false;
        simTry = look.tryNumber;
        state = State.Running;
        lane = look.lane;
        s = look.s;
        lateral = look.lateral;
        lateralVelocity = look.lv;
        speed = look.speed;
        invulnerable = look.invulnerable;
        leaningOn = null;
        slowFactor = 1f;
        bendPushNow = 0f;
        scraping = false;
        onDockPath = false;
        if (boat != null)
        {
            Vector3 f = course.transform.InverseTransformDirection(boat.forward);
            f.y = 0f;
            if (f.sqrMagnitude > 0.0001f) headingLocal = f.normalized;
        }
        if (actorBody != null) actorBody.interpolation = RigidbodyInterpolation.None;
        WorldSync.Hold(boat, true);
        Debug.Log($"[River] steering on this PC from {RouteName} {s:0} m", this);
    }

    private void StopRunnerSim()
    {
        runnerSim = false;
        parked = false;
        WorldSync.Hold(boat, false);
        if (actorBody != null) actorBody.interpolation = savedInterpolation;
    }

    // A touch here: felt at once (slow down, shake); the hull is the host's to take.
    private void RunnerHit(RiverObstacle o)
    {
        invulnerable = invulnerableTime;
        slowFactor = hitSlow;
        speed *= hitSlow;
        shake = 0.7f;
        hitFlash = 1f;
        o.Flash();
        o.PlayImpact(predicted: true);
        RunnerContact.Report("river", o);
    }

    public void ClientBegin()
    {
        if (view != null) cameraPosition = view.transform.position;
        cameraVelocity = Vector3.zero;
    }

    public void ClientEnd()
    {
        if (runnerSim) StopRunnerSim();
    }

    // The river camera on game players' PCs too (their follow camera stays off in this stage).
    public void ClientLateUpdate()
    {
        if (!initialized || view == null || !lookKnown || clientArrival != null) return;
        if (followCamera != null && followCamera.enabled) followCamera.enabled = false;
        UpdateCamera(look.state == State.Running && (runnerSim || !look.paused));
    }

    // The gauges and the countdown card on game players' PCs (banners and the status come relayed).
    public void DrawClientHud()
    {
        if (!initialized || !lookKnown) return;
        float w = NaWaBaGUI.W, h = NaWaBaGUI.H;
        if (hitFlash > 0f) NaWaBaGUI.Fill(new Rect(0, 0, w, h), new Color(0.8f, 0f, 0f, 0.28f * hitFlash));
        if (!look.paused && look.state == State.Ready) DrawReady();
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
        if (statusText == null && !string.IsNullOrEmpty(statusLabel))
            NaWaBaGUI.Status(statusLabel);

        float w = NaWaBaGUI.W, h = NaWaBaGUI.H;
        if (hitFlash > 0f) NaWaBaGUI.Fill(new Rect(0, 0, w, h), new Color(0.8f, 0f, 0f, 0.28f * hitFlash));
        bool paused = handoff.Paused && !Done;
        if (!paused && state == State.Ready) DrawReady();
        if (state == State.Failed)
            NaWaBaGUI.Banner(Loc.T(failedOnTime ? "TIME OVER!" : "BOAT BROKE!") + "  ·  " + Loc.T("BACK TO THE START"), UITone.Danger, h * 0.42f);
        if (state == State.Finished && resultLines != null)
        {
            switch (NaWaBaGUI.Result("REGION CLEAR!", RunRecord.DisplayLines()))
            {
                case 1: StageSceneLoader.LoadMap(this, this, newGameSceneName); break;
                case 2: StageSceneLoader.Load(lobbySceneName, this, this); break;
            }
        }
    }

    private void DrawReady()
    {
        if (StageChapter.Showing) return;
        float w = NaWaBaGUI.W;
        float cw = Mathf.Min(720f, w - 40f);
        var card = new Rect((w - cw) / 2f, NaWaBaGUI.H * 0.44f, cw, 135f);
        NaWaBaGUI.Panel(card);
        NaWaBaGUI.Label(new Rect(card.x, card.y + 10f, card.width, 72f), timer > 0f ? Mathf.CeilToInt(timer).ToString() : Loc.T("GO!"), 56, NaWaBaUIArt.Gold);
        NaWaBaGUI.Label(new Rect(card.x, card.y + 86f, card.width, 30f), Loc.T("LEFT / RIGHT = steer   ·   UP = faster   ·   DOWN = slower"), 18, NaWaBaUIArt.Text);
    }

    private T FindInScene<T>() where T : Component
    {
        foreach (T candidate in FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (candidate.gameObject.scene == gameObject.scene) return candidate;
        return null;
    }
}
