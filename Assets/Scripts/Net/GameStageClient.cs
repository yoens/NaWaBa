using UnityEngine;

// A game player's PC in a stage (created per stage scene by GameClientSession).
// - The host's world: shared clocks (traps, ghosts, moving platforms) carried on by the measured
//   delay, snowballs, moving objects (WorldSync). Same for watchers and the runner.
// - Round trip: a ping every second (half of it = how far behind the host's messages are).
// - This PC's turn (decided 2026-12-01): after authority_grant the local character is put where the
//   host's is and shown; once the host starts the turn it moves with the local keys (no delay) and
//   ~30 times a second the keys and the pose go to the host (runner_input). Hazard touches and falls
//   are reported (RunnerContact); the host decides and may move the character (teleport). While the
//   host's stage moves the character itself (boat, vine, crypt run, pauses: runner_state free =
//   false) the local one is hidden and the host's is shown (the keys still go to the host).
public sealed class GameStageClient : MonoBehaviour
{
    // Which parts of the local character were visible before it was hidden: showing it again turns
    // on only those (the old placeholder cube under the character stays off - the "pink box").
    private static readonly System.Collections.Generic.Dictionary<Renderer, bool> shownBefore =
        new System.Collections.Generic.Dictionary<Renderer, bool>();

    public static void ShowCharacter(ClimbActorController who, bool show)
    {
        if (who == null) return;
        foreach (Renderer part in who.GetComponentsInChildren<Renderer>(true))
        {
            if (!shownBefore.ContainsKey(part)) shownBefore[part] = part.enabled;
            part.enabled = show && shownBefore[part];
        }
    }

    public static GameStageClient Instance { get; private set; }

    private const float InputInterval = 1f / 30f;

    private ClimbActorController actor;
    private InputRouter input;
    private ClimbCameraController followCamera;
    private SnowSlope slope;

    // Round trip (seconds, smoothed).
    private float rtt = 0.1f;
    private float nextPingAt;

    // Clocks: last value, its rate, when it came.
    private float trapAt, trapRate = 1f, graveAt, graveRate = 1f, moverAt, moverRate = 1f;
    private float lastHostTime = -1f, receivedAt = -1f, lastTrap;
    private bool clocksKnown;

    // My turn.
    public enum Turn { None, Granted, Playing }
    public Turn State { get; private set; } = Turn.None;
    private string grantId = "";
    private int teleportSeq;
    private long jumps, inputSeq;
    private float nextInputAt;
    private bool hostMoves;        // runner_state free == false
    private GameAvatar hostRunner; // the host's latest pose of the runner

    // A stage vehicle this PC moves itself during its turn (the river boat, RiverRunnerDriver):
    // the local character rides in it (shown, still), and Vehicle goes to the host with the keys.
    public bool LocalVehicle { get; set; }
    public GameBoatState Vehicle { get; set; }

    // The vine canyon while this PC swings on the vines itself (VineRunnerDriver): sent with the
    // keys and the pose. HostMoves: the host moves the character now (a pause, a swing it began).
    public GameVineState Vine { get; set; }
    public bool HostMoves => hostMoves;
    private bool capturePending;
    private bool Walking => State == Turn.Playing && !hostMoves && !LocalVehicle &&
        followCamera != null && followCamera.isActiveAndEnabled && !followCamera.FreeCursor && !ResultShowing;
    public bool NeedsPointer => Walking && Cursor.lockState != CursorLockMode.Locked;
    // The host moves the local character (a respawn, the end of a pause): where to, before it moves.
    public event System.Action<Vector3> LocalTeleporting;

    // Half the measured round trip to the host (seconds).
    public float HalfRoundTrip => rtt * 0.5f;

    public static void Ensure()
    {
        if (Instance != null) return;
        var go = new GameObject("Game Stage Client (runtime)");
        Instance = go.AddComponent<GameStageClient>();
    }

    private void Start()
    {
        foreach (ClimbActorController a in FindObjectsByType<ClimbActorController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (a.gameObject.scene == gameObject.scene) { actor = a; break; }
        input = FindFirstObjectByType<InputRouter>(FindObjectsInactive.Include);
        followCamera = FindFirstObjectByType<ClimbCameraController>(FindObjectsInactive.Include);
        slope = FindFirstObjectByType<SnowSlope>();
        if (slope != null) slope.RemoteBalls = true;
        SetLocalCharacter(false);
        // The scene file's sample text, until the host's status arrives.
        if (StageVisualSync.StatusText != null) StageVisualSync.StatusText.text = "";
    }

    private static IGameTransport Transport =>
        GameClientSession.Instance != null ? GameClientSession.Instance.Transport : null;
    private static GameMessageGate Gate => GameClientSession.Instance != null ? GameClientSession.Instance.Gate : null;

    // ---------- the world ----------

    public void ApplyWorld(GameWorldState world)
    {
        if (world == null) return;
        float now = Time.unscaledTime;
        if (clocksKnown && world.hostTime > lastHostTime)
        {
            float dt = world.hostTime - lastHostTime;
            // How fast each clock runs on the host (0 while paused there, faster on Hard).
            trapRate = Mathf.Clamp((world.trapClock - trapAt) / dt, 0f, 4f);
            graveRate = Mathf.Clamp((world.graveClock - graveAt) / dt, 0f, 4f);
            moverRate = Mathf.Clamp((world.moverClock - moverAt) / dt, 0f, 4f);
        }
        clocksKnown = true;
        lastHostTime = world.hostTime;
        receivedAt = now;
        trapAt = world.trapClock;
        graveAt = world.graveClock;
        moverAt = world.moverClock;
        if (slope != null && world.balls != null) slope.ApplyBalls(world.balls, rtt * 0.5f);
        WorldSync.Apply(world.poses);
        if (world.hasStatus && StageVisualSync.StatusText != null) StageVisualSync.StatusText.text = world.status ?? "";
        if (world.hasVisual) StageVisualSync.Apply(world.visual ?? "");
        if (world.hasHud) SetHud(world.hud);
    }

    // The host's stage HUD lines (hints, banners, status pill) shown here as well.
    private GameHudItem[] hud = new GameHudItem[0];

    // The host's region result card (GameResultState), shown while it keeps coming.
    private string resultTitle;
    private string[] resultLines;
    private float resultAt = -10f;
    public bool ResultShowing => resultLines != null && Time.unscaledTime - resultAt < 1.5f;

    public void OnResult(GameResultState result)
    {
        if (result == null || result.lines == null || result.lines.Length > GameResultState.MaxLines ||
            string.IsNullOrEmpty(result.title) || result.title.Length > GameResultState.MaxTitle) return;
        foreach (string line in result.lines)
            if (line == null || line.Length > GameResultState.MaxLine) return;
        resultTitle = result.title;
        resultLines = result.lines;
        resultAt = Time.unscaledTime;
    }

    private void SetHud(GameHudItem[] items)
    {
        if (items == null) { hud = new GameHudItem[0]; return; }
        var kept = new System.Collections.Generic.List<GameHudItem>();
        foreach (GameHudItem item in items)
        {
            if (kept.Count >= GameHudItem.MaxItems) break;
            if (item == null || item.kind < 0 || item.kind > 2 || string.IsNullOrEmpty(item.text) ||
                float.IsNaN(item.y) || float.IsInfinity(item.y) || float.IsNaN(item.height) || float.IsInfinity(item.height)) continue;
            if (item.text.Length > GameHudItem.MaxText) item.text = item.text.Substring(0, GameHudItem.MaxText);
            kept.Add(item);
        }
        hud = kept.ToArray();
    }

    // Height of the host's status pill at the top (the room line goes below it), 0 = none.
    public float RelayedStatusBottom
    {
        get
        {
            if (StageVisualSync.ClientHudReplacesRelayed) return 0f;
            foreach (GameHudItem item in hud)
                if (item.kind == 0) return Mathf.Max(0f, item.y) + 20f + item.text.Split('\n').Length * 34f;
            return 0f;
        }
    }

    private void UpdateClocks()
    {
        if (!clocksKnown) return;
        // Where the host is now: the last values carried on by half the round trip and the time since.
        float ahead = Mathf.Min(1f, rtt * 0.5f + (Time.unscaledTime - receivedAt));
        float trap = trapAt + trapRate * ahead;
        TrapClock.Delta = Mathf.Max(0f, trap - lastTrap);
        TrapClock.Time = trap;
        lastTrap = trap;
        GraveClock.Time = graveAt + graveRate * ahead;
        GraveClock.Delta = graveRate * Time.deltaTime;
        ClimbMover.ExternalTime = moverAt + moverRate * ahead;
    }

    public void OnPong(GamePong pong)
    {
        if (pong == null) return;
        float sample = Time.unscaledTime - pong.sentAt;
        if (sample < 0f || sample > 5f) return;
        rtt = Mathf.Lerp(rtt, sample, 0.3f);
    }

    // The host's runner pose (watchers: RunnerView shows it; the runner: used while the host moves it).
    public void OnRunnerState(GameRunnerState state)
    {
        if (state == null) return;
        hostRunner = state.runner;
        bool moves = !state.free;
        if (moves == hostMoves) return;
        hostMoves = moves;
        if (State == Turn.Playing && !hostMoves && hostRunner != null)
        {
            LocalTeleporting?.Invoke(hostRunner.Position);
            actor.TeleportTo(hostRunner.Position, Quaternion.Euler(0f, hostRunner.rotY, 0f));   // back to walking here
        }
    }

    // ---------- my turn ----------

    public void OnGrant(GameAuthorityGrant grant)
    {
        if (grant == null || actor == null || Gate == null || grant.runId != Gate.RunId ||
            grant.stageEpoch != Gate.StageEpoch) return;
        Gate.SetAuthorityEpoch(grant.authorityEpoch);
        grantId = grant.grantId ?? "";
        teleportSeq = grant.teleportSeq;
        jumps = 0;
        SetLocalCharacter(true);
        actor.Frozen = true;   // until the host starts the turn (its countdown)
        actor.SetRespawnPoint(new Vector3(grant.respawnX, grant.respawnY, grant.respawnZ),
            Quaternion.Euler(0f, grant.respawnYaw, 0f));
        if (grant.runner != null)
            actor.TeleportTo(grant.runner.Position, Quaternion.Euler(0f, grant.runner.rotY, 0f));
        RunnerContact.Reporter = ReportContact;
        actor.Fell -= OnLocalFall;
        actor.Fell += OnLocalFall;
        actor.JumpPressed -= OnLocalJump;
        actor.JumpPressed += OnLocalJump;
        actor.HoldFalls = true;   // the host's teleport brings the character back
        State = Turn.Granted;
        Transport?.Send("host", Stamp(new GameAuthorityReady { grantId = grantId, character = MyCharacter }).ToJson(),
            MessageClass.Reliable);
        Debug.Log("[NaWaBa Game] my turn: ready", this);
    }

    // turn_notice from the host (what the server said about my request / turn).
    public void OnTurnNotice(GameTurnNotice notice)
    {
        if (notice == null) return;
        if (notice.kind == "control_started" && State == Turn.Granted)
        {
            State = Turn.Playing;
            capturePending = true;
            actor.Frozen = false;
        }
        else if (notice.kind == "control_revoked" && State != Turn.None) EndTurn();
    }

    public void OnTeleport(GameTeleport teleport)
    {
        if (teleport == null || State == Turn.None) return;
        if (teleport.viewOnly)
        {
            if (followCamera != null) followCamera.LookAlong(teleport.yaw);
            return;
        }
        if (teleport.teleportSeq <= teleportSeq) return;
        teleportSeq = teleport.teleportSeq;
        LocalTeleporting?.Invoke(new Vector3(teleport.x, teleport.y, teleport.z));
        actor.TeleportTo(new Vector3(teleport.x, teleport.y, teleport.z), Quaternion.Euler(0f, teleport.yaw, 0f));
    }

    private void EndTurn()
    {
        State = Turn.None;
        capturePending = false;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        grantId = "";
        RunnerContact.Reporter = null;
        if (actor != null)
        {
            actor.Fell -= OnLocalFall;
            actor.JumpPressed -= OnLocalJump;
            actor.HoldFalls = false;
        }
        SetLocalCharacter(false);
        Debug.Log("[NaWaBa Game] my turn ended", this);
    }

    private void OnLocalFall() => ReportContact("fell", -1);

    private void OnLocalJump()
    {
        if (State == Turn.Playing && !hostMoves) StageVisualSync.LocalPress(true);
    }

    private void ReportContact(string kind, int index)
    {
        if (State != Turn.Playing) return;
        Transport?.Send("host", Stamp(new GameRunnerContact { kind = kind, index = index, teleportSeq = teleportSeq }).ToJson(), MessageClass.Reliable);
    }

    // The local character: hidden and still while watching (the host's runner is drawn instead).
    private void SetLocalCharacter(bool mine)
    {
        if (actor == null) return;
        ShowCharacter(actor, mine);
        foreach (Collider c in actor.GetComponentsInChildren<Collider>(true)) c.enabled = mine;
        // OnDisable resets the actor locks. Apply spectator constraints afterwards.
        actor.enabled = mine;
        actor.InputLocked = !mine;
        actor.Frozen = true;
        if (RunnerView.Instance != null)
        {
            RunnerView.Instance.Hidden = mine;
            RunnerView.Instance.ForgetCameraTarget();
        }
        if (mine && followCamera != null)
        {
            followCamera.SetTarget(actor.transform);
            if (!followCamera.enabled) followCamera.enabled = true;
        }
    }

    // The stage's own HUD where it matters for playing (e.g. the crypt's arrows): IClientHud.
    private void OnGUI()
    {
        NaWaBaGUI.Begin();
        if (!StageVisualSync.ClientHudReplacesRelayed) NaWaBaGUI.DrawRelayed(hud);
        StageVisualSync.DrawClientHud();
        if (ResultShowing && !NaWaBaSettings.IsOpen) NaWaBaGUI.ResultView(resultTitle, resultLines);
        // My turn, my character: my nickname above it.
        if (State != Turn.None && actor != null && (!hostMoves || LocalVehicle) && GameClientSession.Instance != null &&
            !NameTag.HiddenForPilot)
            NameTag.Draw(actor.transform, GameClientSession.Instance.Nickname, NaWaBaUIArt.Gold);
    }

    private void Update()
    {
        UpdateClocks();
        WorldSync.Tick(Time.deltaTime);
        IGameTransport transport = Transport;
        if (transport == null) return;
        if (Time.unscaledTime >= nextPingAt)
        {
            nextPingAt = Time.unscaledTime + 1f;
            transport.Send("host", new GamePing { sentAt = Time.unscaledTime }.ToJson(), MessageClass.State, "ping");
        }
        if (State != Turn.Playing || actor == null) return;

        // While the host moves the character (vine, crypt run …): show the host's, keep sending keys.
        // A vehicle this PC moves (the river boat): the local character, in it.
        bool local = !hostMoves || LocalVehicle;
        if (RunnerView.Instance != null && RunnerView.Instance.Hidden == !local)
        {
            RunnerView.Instance.Hidden = local;
            RunnerView.Instance.ForgetCameraTarget();
            ShowCharacter(actor, local);
            actor.Frozen = !local || LocalVehicle;
            if (local && !LocalVehicle && followCamera != null) followCamera.SetTarget(actor.transform);
        }

        if (capturePending && Walking && Application.isFocused && !NaWaBaSettings.IsOpen)
        {
            capturePending = false;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        // Every press counts (the host's rules read jumps like a web guest's).
        if (input != null && input.isActiveAndEnabled && input.ConsumeJump()) jumps++;
        // A press caught from the input events counts even when it was released in the same frame
        // (IME): it is sent as held for one message, the host reads the rising edge.
        bool interactTap = InputRouter.TakeLocalInteract(), journalTap = InputRouter.TakeLocalJournal();
        if (interactTap && !hostMoves) StageVisualSync.LocalPress(false);
        bool actionEdge = interactTap || journalTap || interactSent || journalSent;
        if (!actionEdge && Time.unscaledTime < nextInputAt) return;
        bool interactNow = interactTap, journalNow = journalTap;
        nextInputAt = Time.unscaledTime + InputInterval;
        Vector2 move = input != null && input.isActiveAndEnabled ? Vector2.ClampMagnitude(input.ReadMove(), 1f) : Vector2.zero;
        var message = new GameRunnerInput {
            x = move.x, y = move.y, jump = jumps, teleportSeq = teleportSeq, seq = ++inputSeq,
            interact = interactNow, journal = journalNow,
            hasBody = local && !LocalVehicle, body = local && !LocalVehicle ? RemoteAvatar.Sample(actor, "runner", "") : null,
            hasBoat = LocalVehicle && Vehicle != null, boat = LocalVehicle ? Vehicle : null,
            hasVine = local && !LocalVehicle && Vine != null, vine = local && !LocalVehicle ? Vine : null,
            hasCameraYaw = followCamera != null, cameraYaw = followCamera != null ? followCamera.Yaw : 0f,
            character = MyCharacter
        };
        transport.Send("host", Stamp(message).ToJson(), MessageClass.State, "input");
        // After a true, the next message carries false so the host sees a fresh edge next time.
        interactSent = interactNow;
        journalSent = journalNow;
    }
    private bool interactSent, journalSent;

    private static string MyCharacter =>
        GameSession.SelectedCharacter != null ? GameSession.SelectedCharacter.CharacterId : "";

    private static T Stamp<T>(T message) where T : GameMessage
    {
        GameMessageGate gate = Gate;
        if (gate == null) return message;
        message.runId = gate.RunId;
        message.stageEpoch = gate.StageEpoch;
        message.authorityEpoch = gate.AuthorityEpoch;
        return message;
    }

    private void OnDestroy()
    {
        shownBefore.Clear();
        if (State != Turn.None) RunnerContact.Reporter = null;
        ClimbMover.ExternalTime = null;
        if (Instance == this) Instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => Instance = null;
}
