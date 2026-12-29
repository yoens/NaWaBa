using UnityEngine;
using UnityEngine.SceneManagement;

// A game player's side of a room (NAWABA_SPEC_GameMultiplayer_v2 step 1, GameMode.MultiplayerClient).
// Joins with the room code, passes the host's build check, then follows the host's scenes:
// The shared map accepts proposals. Stage rules and saves stay on the host.
// Leaving: the MainMenu (back button / lobby exit), or the host closing the room.
[DisallowMultipleComponent]
public sealed class GameClientSession : MonoBehaviour
{
    public const string MainMenuScene = "MainMenu";
    public static GameClientSession Instance { get; private set; }
    // Why the last session ended (shown once by the join panel), e.g. no_room.
    public static string LastEndReason { get; private set; } = "";

    public enum Step { Connecting, CheckingBuild, InRoom, Ended }

    public Step Current { get; private set; } = Step.Connecting;
    public string RoomCode { get; private set; } = "";
    public string Nickname { get; private set; } = "";
    public int Relics { get; private set; }
    public string HostPhase { get; private set; } = "";      // lobby / map / stage
    public GameMessageGate Gate { get; } = new GameMessageGate();

    private RenderRelayClientTransport transport;
    public IGameTransport Transport => transport;
    private GameLoadStage pendingLoad;     // waiting for its scene to finish loading
    private bool loadingScene;
    private long seq;
    private int lastLoadEpoch = -1;

    public static bool Begin(string roomCode, string nickname, out string problem)
    {
        problem = "";
        if (Instance != null) { problem = "ALREADY IN A ROOM"; return false; }
        if (!GameServerAddress.TryGet(out System.Uri address, out problem)) return false;
        LastEndReason = "";
        var root = new GameObject("GameClientSession");
        DontDestroyOnLoad(root);
        GameClientSession session = root.AddComponent<GameClientSession>();
        root.AddComponent<GameTurnPanel>();
        session.RoomCode = roomCode.Trim().ToUpperInvariant();
        session.Nickname = nickname.Trim();
        session.transport = new RenderRelayClientTransport(address, session.RoomCode, session.Nickname);
        session.transport.PeerConnected += session.OnJoined;
        session.transport.MessageReceived += session.OnMessage;
        session.transport.Closed += session.OnClosed;
        Instance = session;
        Debug.Log($"[NaWaBa Game] joining room {session.RoomCode} at {address.Host}", session);
        return true;
    }

    public void Leave() => End("left", true);

    private void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;
    private void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;

    private void Update() => transport?.Tick();

    // ---------- joining ----------

    private void OnJoined(string host)
    {
        Current = Step.CheckingBuild;
        transport.Send("host", new GameHello { gameBuild = GameProtocol.GameBuild }.ToJson(), MessageClass.Reliable);
    }

    private void OnMessage(string from, string json)
    {
        GameMessage head = GameProtocol.Peek(json);
        if (head == null || head.v != GameProtocol.Version) return;
        switch (head.t)
        {
            case GameReject.Type:
                GameReject reject = GameProtocol.Parse<GameReject>(json);
                End(reject != null && !string.IsNullOrEmpty(reject.reason) ? reject.reason : "rejected", true);
                break;
            case GameWelcome.Type:
                if (Current != Step.CheckingBuild) return;
                Current = Step.InRoom;
                GameSession.SelectMode(GameMode.MultiplayerClient);
                Debug.Log($"[NaWaBa Game] in room {RoomCode}", this);
                break;
            case GameLoadStage.Type:
                if (Current != Step.InRoom) return;
                OnLoadStage(GameProtocol.Parse<GameLoadStage>(json));
                break;
            case GameChart.Type:
                var chart = GameProtocol.Parse<GameChart>(json);
                if (chart == null || chart.stageEpoch != Gate.StageEpoch || chart.runId != Gate.RunId) return;
                if (HostPhase == "map") FindFirstObjectByType<WorldMapController>()?.Receive(chart);
                else if (HostPhase == "lobby" && chart.index == -1) mapFadeAt = Time.unscaledTime;
                break;
            case GameRunnerState.Type:
                if (Current != Step.InRoom || RunnerView.Instance == null) return;
                GameRunnerState runner = GameProtocol.Parse<GameRunnerState>(json);
                // Only the current scene load's newest sample (§3.2).
                if (runner == null || !FromCurrentStage(runner) || !Gate.AcceptState("host", "runner", runner)) return;
                StageChapter.Mirror(runner);
                RunnerView.Instance.Apply(runner.runner, runner.hostTime);
                GameStageClient.Instance?.OnRunnerState(runner);
                break;
            case GameWorldState.Type:
                if (Current != Step.InRoom || GameStageClient.Instance == null) return;
                GameWorldState world = GameProtocol.Parse<GameWorldState>(json);
                if (world == null || !FromCurrentStage(world) || !Gate.AcceptState("host", "world", world)) return;
                GameStageClient.Instance.ApplyWorld(world);
                break;
            case GameSoundCue.Type:
                if (Current != Step.InRoom || GameStageClient.Instance == null) return;
                GameSoundCue sound = GameProtocol.Parse<GameSoundCue>(json);
                if (sound != null && FromCurrentStage(sound)) StageSound.Receive(sound.items);
                break;
            case GameResultState.Type:
                if (Current != Step.InRoom || GameStageClient.Instance == null) return;
                GameResultState result = GameProtocol.Parse<GameResultState>(json);
                if (result == null || !FromCurrentStage(result) || !Gate.AcceptState("host", "result", result)) return;
                GameStageClient.Instance.OnResult(result);
                break;
            case GamePong.Type:
                GameStageClient.Instance?.OnPong(GameProtocol.Parse<GamePong>(json));
                break;
            case GameTurnNotice.Type:
                if (Current != Step.InRoom) return;
                GameTurnNotice notice = GameProtocol.Parse<GameTurnNotice>(json);
                GameTurnPanel.Instance?.OnNotice(notice);
                GameStageClient.Instance?.OnTurnNotice(notice);
                break;
            case GameAuthorityGrant.Type:
                if (Current != Step.InRoom) return;
                GameStageClient.Instance?.OnGrant(GameProtocol.Parse<GameAuthorityGrant>(json));
                break;
            case GameTeleport.Type:
                if (Current != Step.InRoom) return;
                GameTeleport teleport = GameProtocol.Parse<GameTeleport>(json);
                if (teleport != null && FromCurrentStage(teleport)) GameStageClient.Instance?.OnTeleport(teleport);
                break;
            case GameLobbyRoster.Type:
                if (Current != Step.InRoom || LobbyPresence.Instance == null) return;
                GameLobbyRoster roster = GameProtocol.Parse<GameLobbyRoster>(json);
                if (roster == null || HostPhase != "lobby" || roster.seq < 0) return;
                // Earlier hosts sent unnumbered avatar lists without a difficulty.
                if (roster.seq > 0 && !Gate.AcceptState("host", "lobby", roster)) return;
                ApplyDifficulty(roster.difficulty);
                Relics = roster.relics & 1023;
                LobbyPresence.Instance.ApplyRoster(roster.avatars);
                break;
        }
    }

    // Same run and scene load; a newer handover number moves ours on (the host is its only source).
    private bool FromCurrentStage(GameMessage m)
    {
        if (m.runId != Gate.RunId || m.stageEpoch != Gate.StageEpoch) return false;
        if (m.authorityEpoch > Gate.AuthorityEpoch) Gate.SetAuthorityEpoch(m.authorityEpoch);
        return m.authorityEpoch == Gate.AuthorityEpoch;
    }

    private void OnClosed(string reason)
    {
        if (Current == Step.Ended) return;
        End(string.IsNullOrEmpty(transport?.FailReason) ? reason : transport.FailReason, true);
    }

    // ---------- following the host's scenes ----------

    private void OnLoadStage(GameLoadStage load)
    {
        if (load == null || string.IsNullOrEmpty(load.scene)) return;
        // The host's scene-load number only grows (across runs too): an older one arriving late is ignored.
        if (load.stageEpoch < lastLoadEpoch) return;
        lastLoadEpoch = load.stageEpoch;
        Gate.SetRun(load.runId);
        Gate.SetStageEpoch(load.stageEpoch);
        Gate.SetAuthorityEpoch(load.authorityEpoch);
        Relics = load.relics & 1023;
        HostPhase = load.phase ?? "";
        ApplyDifficulty(load.difficulty);
        if (!Application.CanStreamedLevelBeLoaded(load.scene))
        {
            Debug.LogError($"[NaWaBa Game] the host's scene '{load.scene}' is not in this build.", this);
            End("missing_scene", true);
            return;
        }
        if (SceneManager.GetActiveScene().name == load.scene && !loadingScene)
        {
            // Already here (e.g. the host went from the lobby to the map): just confirm.
            pendingLoad = null;
            if (load.phase == "stage") GuardStageScene(SceneManager.GetActiveScene());
            ReportLoaded(load);
            return;
        }
        pendingLoad = load;
        loadingScene = true;
        SceneManager.LoadSceneAsync(load.scene, LoadSceneMode.Single);
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single) return;
        if (scene.name == MainMenuScene && Current != Step.Ended)
        {
            // The player went back to the main menu: leave the room.
            End("left", false);
            return;
        }
        if (pendingLoad == null || scene.name != pendingLoad.scene) return;
        loadingScene = false;
        GameLoadStage load = pendingLoad;
        pendingLoad = null;
        if (load.phase == "stage") GuardStageScene(scene);
        ReportLoaded(load);
    }

    private void ReportLoaded(GameLoadStage load)
    {
        if (load.scene == GameHostNet.LobbyScene) LobbyPresence.Ensure(false, transport.PlayerId);
        var loaded = new GameStageLoaded {
            scene = load.scene, runId = load.runId, stageEpoch = load.stageEpoch,
            authorityEpoch = load.authorityEpoch, seq = ++seq
        };
        transport.Send("host", loaded.ToJson(), MessageClass.Reliable);
    }

    private static void ApplyDifficulty(string name)
    {
        if (string.IsNullOrEmpty(name) || (GameSession.Difficulty != null && GameSession.Difficulty.name == name)) return;
        var difficulty = Resources.Load<NaWaBaDifficulty>(NaWaBaDifficulty.ResourceFolder + "/" + name);
        if (difficulty != null) GameSession.SelectDifficulty(difficulty);
    }

    // A watcher's stage. The host runs the game; here the scene is shown with the runner's
    // character (RunnerView, followed by the camera). Stage rules (judging, records, saves, input)
    // and the local character are switched off; hazards are not synced yet (later steps).
    // Scene files are not changed.
    private static void GuardStageScene(Scene scene)
    {
        RunnerView.Ensure();
        GameStageClient.Ensure();
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (MonoBehaviour behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (behaviour == null) continue;
                // The stage HUD stays: its SETTINGS button (else the corner one shows on top of it).
                if (behaviour is IStageFlow || behaviour is RemoteInputGateway)
                    behaviour.enabled = false;
            }
            foreach (ClimbActorController actor in root.GetComponentsInChildren<ClimbActorController>(true))
            {
                actor.Frozen = true;
                actor.InputLocked = true;
                GameStageClient.ShowCharacter(actor, false);   // remembers what was visible
                actor.enabled = false;
            }
        }
    }

    // ---------- leaving ----------

    private void End(string reason, bool toMenu)
    {
        if (Current == Step.Ended) return;
        Current = Step.Ended;
        LastEndReason = reason ?? "";
        Debug.Log($"[NaWaBa Game] left room {RoomCode}: {LastEndReason}", this);
        if (transport != null)
        {
            transport.PeerConnected -= OnJoined;
            transport.MessageReceived -= OnMessage;
            transport.Closed -= OnClosed;
            transport.Disconnect("host", "left");
        }
        if (GameSession.Mode == GameMode.MultiplayerClient) GameSession.SelectMode(GameMode.SinglePlayer);
        if (Instance == this) Instance = null;
        if (toMenu && SceneManager.GetActiveScene().name != MainMenuScene &&
            Application.CanStreamedLevelBeLoaded(MainMenuScene))
            SceneManager.LoadScene(MainMenuScene);
        Destroy(gameObject);
    }

    // A small line at the top: where the host is (step 1 has no other game display for players).
    private float mapFadeAt = -10f;
    private void OnGUI()
    {
        if (HostPhase == "map" || Current != Step.InRoom || SceneManager.GetActiveScene().name == MainMenuScene) return;
        NaWaBaGUI.Begin();
        if (HostPhase == "lobby" && Time.unscaledTime - mapFadeAt < 4f)
        {
            GUI.depth = -90;
            NaWaBaGUI.Fill(new Rect(0, 0, NaWaBaGUI.W, NaWaBaGUI.H),
                new Color(0, 0, 0, Mathf.Clamp01((Time.unscaledTime - mapFadeAt) / .4f)));
            return;
        }
        // The stage HUD already displays the room code.
        if (HostPhase == "stage") return;
        string where =
            HostPhase == "map" ? Loc.T("HOST IS CHOOSING A REGION") : Loc.T("WAITING FOR THE HOST");
        NaWaBaGUI.Status($"{Loc.T("ROOM")} {RoomCode} · {where}", 18f);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
        LastEndReason = "";
    }
}
