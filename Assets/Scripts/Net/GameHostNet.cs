using System;
using UnityEngine;
using UnityEngine.SceneManagement;

// Host side of game players (NAWABA_SPEC_GameMultiplayer_v2 step 1). Lives on the multiplayer
// session root (MultiplayerHostSession) beside the gateway, so it survives scene changes.
// - hello: same game build -> welcome (what to load); otherwise reject + removed (build_mismatch).
// - Players follow the host through the lobby, chart and stage scenes.
// - A new run (a stage entered from the lobby / map) gets a new runId and runSeed.
[DisallowMultipleComponent]
public sealed class GameHostNet : MonoBehaviour
{
    public const string LobbyScene = "Lobby";

    public static GameHostNet Instance { get; private set; }

    private RemoteInputGateway gateway;
    private RenderRelayHostTransport transport;
    public RemoteInputGateway Gateway => gateway;
    // Messages of accepted players that this class does not handle (turns: GameHostTurns).
    public event Action<GamePeerRegistry.Peer, string, string> PlayerMessage;   // peer, type, json
    public event Action<string> PlayerGone;                                     // playerId
    public IGameTransport Transport => transport;
    public GamePeerRegistry Peers { get; } = new GamePeerRegistry();
    public GameMessageGate Gate { get; } = new GameMessageGate();

    public string RunId { get; private set; } = "";
    public int RunSeed { get; private set; }
    public int StageEpoch { get; private set; }
    public string Phase { get; private set; } = "lobby";
    public string PlayerScene { get; private set; } = LobbyScene;
    private int stageIndex = -1;

    // ---------- the lobby roster (step 1e) ----------
    // Everyone walking in the lobby: the host's own character while it is in the lobby, and each
    // player's latest lobby_state. Relayed ~12 Hz, while everyone is in the lobby.
    private sealed class LobbyEntry { public GameAvatar avatar; public long seq; public float at; }
    private readonly System.Collections.Generic.Dictionary<string, LobbyEntry> lobby =
        new System.Collections.Generic.Dictionary<string, LobbyEntry>();
    private GameAvatar hostAvatar;
    private float hostAvatarAt = -10f;
    private float nextRosterAt;
    private const float LobbyStale = 1.5f;

    public void SetHostAvatar(GameAvatar avatar)
    {
        hostAvatar = avatar;
        hostAvatarAt = Time.unscaledTime;
    }

    public System.Collections.Generic.List<GameAvatar> LobbyAvatars()
    {
        float now = Time.unscaledTime;
        var list = new System.Collections.Generic.List<GameAvatar>();
        if (hostAvatar != null && now - hostAvatarAt < LobbyStale &&
            SceneManager.GetActiveScene().name == LobbyScene) list.Add(hostAvatar);
        foreach (LobbyEntry entry in lobby.Values)
            if (now - entry.at < LobbyStale) list.Add(entry.avatar);
        return list;
    }

    private long rosterSeq;

    private void TickRoster()
    {
        if (Phase != "lobby" || transport == null || Time.unscaledTime < nextRosterAt) return;
        nextRosterAt = Time.unscaledTime + LobbyPresence.SendInterval;
        bool anyoneInLobby = false;
        foreach (GamePeerRegistry.Peer peer in Peers.All)
            if (peer.accepted && peer.loadedScene == LobbyScene) anyoneInLobby = true;
        if (!anyoneInLobby) return;
        transport.Broadcast(Stamp(new GameLobbyRoster {
            avatars = LobbyAvatars().ToArray(), treasureMask = WorldProgress.TreasureMask,
            difficulty = GameSession.Difficulty != null ? GameSession.Difficulty.name : "",
            seq = ++rosterSeq
        }).ToJson(),
            MessageClass.State, "lobby");
    }

    private void OnLobbyState(GamePeerRegistry.Peer peer, GameLobbyState state)
    {
        GameAvatar me = state != null ? state.me : null;
        if (me == null || peer.loadedScene != LobbyScene || PlayerScene != LobbyScene) return;
        if (!float.IsFinite(me.px) || !float.IsFinite(me.py) || !float.IsFinite(me.pz) ||
            Mathf.Abs(me.px) > 1000f || Mathf.Abs(me.py) > 1000f || Mathf.Abs(me.pz) > 1000f) return;
        if (lobby.TryGetValue(peer.id, out LobbyEntry entry) && state.seq <= entry.seq) return;
        // Identity and name come from the host's records, never from the message.
        me.id = peer.id;
        me.nickname = peer.nickname;
        me.character = me.character != null && me.character.Length <= 40 ? me.character : "";
        me.speed = Mathf.Clamp(float.IsFinite(me.speed) ? me.speed : 0f, 0f, 30f);
        me.vy = Mathf.Clamp(float.IsFinite(me.vy) ? me.vy : 0f, -50f, 50f);
        lobby[peer.id] = new LobbyEntry { avatar = me, seq = state.seq, at = Time.unscaledTime };
    }

    private void Awake()
    {
        gateway = GetComponent<RemoteInputGateway>();
    }

    private void OnEnable()
    {
        if (gateway == null) { enabled = false; return; }
        Instance = this;
        transport = new RenderRelayHostTransport(gateway);
        transport.PeerConnected += OnPeerConnected;
        transport.PeerDisconnected += OnPeerDisconnected;
        transport.MessageReceived += OnMessage;
        SceneManager.sceneLoaded += OnSceneLoaded;
        ReadScene(SceneManager.GetActiveScene().name);
        if (SceneManager.GetActiveScene().name == LobbyScene) LobbyPresence.Ensure(true, "host");
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        if (transport != null)
        {
            transport.PeerConnected -= OnPeerConnected;
            transport.PeerDisconnected -= OnPeerDisconnected;
            transport.MessageReceived -= OnMessage;
            transport.Dispose();
            transport = null;
        }
        Peers.Clear();
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        transport?.Tick();
        TickRoster();
        TickRunner();
    }

    // ---------- the runner (spec step 2: what the players watch in a stage) ----------
    public const float RunnerInterval = 1f / 30f;
    private float nextRunnerAt;
    private long runnerSeq;
    private ClimbActorController stageActor;

    // The stage's character (found once per stage scene).
    public ClimbActorController StageActor
    {
        get
        {
            if (Phase != "stage") return null;
            if (stageActor == null)
                foreach (ClimbActorController candidate in FindObjectsByType<ClimbActorController>(FindObjectsSortMode.None))
                    if (candidate.isActiveAndEnabled) { stageActor = candidate; break; }
            return stageActor;
        }
    }

    // Someone accepted has loaded the current stage scene.
    public bool AnyoneInStage
    {
        get
        {
            foreach (GamePeerRegistry.Peer peer in Peers.All)
                if (peer.accepted && peer.loadedEpoch == StageEpoch) return true;
            return false;
        }
    }

    private void TickRunner()
    {
        if (transport == null || Phase != "stage" || Time.unscaledTime < nextRunnerAt) return;
        nextRunnerAt = Time.unscaledTime + RunnerInterval;
        if (!AnyoneInStage || StageActor == null) return;
        // Who plays: a web guest or game player (their nickname) or the host.
        string name = gateway.HasAuthority ? gateway.PlayerName : GameSession.HostDisplayName;
        GameAvatar runner = RemoteAvatar.Sample(stageActor, "runner", name);
        var sample = new GameRunnerState { runner = runner, free = !stageActor.Frozen,
            hostTime = Time.unscaledTime, seq = ++runnerSeq };
        StageChapter.Capture(sample);
        transport.Broadcast(Stamp(sample).ToJson(), MessageClass.State, "runner");
    }

    // ---------- scenes ----------

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single) return;
        string previousPhase = Phase;
        ReadScene(scene.name);
        stageActor = null;
        if (Phase == "stage" && previousPhase != "stage") NewRun();
        StageEpoch++;
        Gate.SetRun(RunId);
        Gate.SetStageEpoch(StageEpoch);
        Debug.Log($"[NaWaBa Game] scene {scene.name} ({Phase}), players load {PlayerScene}, epoch {StageEpoch}", this);
        transport?.Broadcast(LoadMessage().ToJson(), MessageClass.Reliable);
        if (PlayerScene != LobbyScene) lobby.Clear();   // everyone goes into the stage
        if (scene.name == LobbyScene) LobbyPresence.Ensure(true, "host");
    }

    private void ReadScene(string sceneName)
    {
        NaWaBaStageList list = NaWaBaStageList.Instance;
        stageIndex = list != null ? list.IndexOf(sceneName) : -1;
        if (stageIndex >= 0 || JungleTempleStage.IsPrototype(sceneName)) { Phase = "stage"; PlayerScene = sceneName; }
        else
        {
            Phase = sceneName == StageSceneLoader.MapScene ? "map" : "lobby";
            PlayerScene = Phase == "map" ? sceneName : LobbyScene;
        }
    }

    private void NewRun()
    {
        RunId = Guid.NewGuid().ToString("N").Substring(0, 12);
        RunSeed = new System.Random().Next(1, int.MaxValue);
    }

    private GameLoadStage LoadMessage() => Stamp(new GameLoadStage {
        treasureMask = WorldProgress.TreasureMask, scene = PlayerScene, stageIndex = stageIndex, runSeed = RunSeed, phase = Phase,
        difficulty = GameSession.Difficulty != null ? GameSession.Difficulty.name : ""
    });

    // The envelope numbers of the current run / scene load.
    public T Stamp<T>(T message) where T : GameMessage
    {
        message.runId = RunId;
        message.stageEpoch = StageEpoch;
        message.authorityEpoch = Gate.AuthorityEpoch;
        return message;
    }

    // ---------- players ----------

    private void OnPeerConnected(string id)
    {
        Peers.Add(id);
        Debug.Log($"[NaWaBa Game] player {Short(id)} connected", this);
    }

    private void OnPeerDisconnected(string id, string reason)
    {
        Peers.Remove(id);
        lobby.Remove(id);
        PlayerGone?.Invoke(id);
        Debug.Log($"[NaWaBa Game] player {Short(id)} left ({reason})", this);
    }

    private void OnMessage(string from, string json)
    {
        GamePeerRegistry.Peer peer = Peers.Get(from);
        GameMessage head = GameProtocol.Peek(json);
        if (peer == null || head == null) return;
        if (head.t == GameHello.Type) { OnHello(peer, GameProtocol.Parse<GameHello>(json)); return; }
        if (!peer.accepted) return;   // nothing counts before the build check
        if (head.t == GameChart.Type)
        {
            var pick = GameProtocol.Parse<GameChart>(json);
            if (Phase == "map" && peer.loadedEpoch == StageEpoch && pick != null &&
                pick.stageEpoch == StageEpoch && pick.runId == RunId)
                FindFirstObjectByType<WorldMapController>()?.Propose(pick.index, peer.nickname);
            return;
        }
        if (head.t == GameLobbyState.Type)
        {
            OnLobbyState(peer, GameProtocol.Parse<GameLobbyState>(json));
            return;
        }
        if (head.t == GameStageLoaded.Type)
        {
            var loaded = GameProtocol.Parse<GameStageLoaded>(json);
            // An older load is ignored (the handover number may have moved on meanwhile).
            if (loaded == null || loaded.runId != RunId || loaded.stageEpoch != StageEpoch) return;
            peer.loadedEpoch = loaded.stageEpoch;
            peer.loadedScene = loaded.scene ?? "";
            if (Phase == "map") FindFirstObjectByType<WorldMapController>()?.Publish(peer.id);
            Debug.Log($"[NaWaBa Game] {peer.nickname} loaded {peer.loadedScene} (epoch {peer.loadedEpoch})", this);
            return;
        }
        PlayerMessage?.Invoke(peer, head.t, json);
    }

    private void OnHello(GamePeerRegistry.Peer peer, GameHello hello)
    {
        if (hello == null || peer.accepted) return;
        string mine = GameProtocol.GameBuild;
        peer.gameBuild = hello.gameBuild ?? "";
        peer.nickname = gateway.GamePlayerName(peer.id);
        if (hello.v != GameProtocol.Version || peer.gameBuild != mine)
        {
            Debug.LogWarning($"[NaWaBa Game] {peer.nickname}: other game build {peer.gameBuild} (this is {mine}) - removed", this);
            transport.Send(peer.id, new GameReject { reason = "build_mismatch", hostBuild = mine }.ToJson(), MessageClass.Reliable);
            transport.Disconnect(peer.id, "build_mismatch");
            return;
        }
        peer.accepted = true;
        transport.Send(peer.id, Stamp(new GameWelcome {
            difficulty = GameSession.Difficulty != null ? GameSession.Difficulty.name : "",
            scene = PlayerScene, phase = Phase
        }).ToJson(), MessageClass.Reliable);
        // What to load now (the same as for everyone at the last scene change).
        transport.Send(peer.id, LoadMessage().ToJson(), MessageClass.Reliable);
        Debug.Log($"[NaWaBa Game] {peer.nickname} accepted ({peer.gameBuild})", this);
    }

    // Lobby: the room code, large, and who is in the room (web guests by count, game players by name).
    private void OnGUI()
    {
        // A stage: whoever plays has their name above the character (the host's nickname when the
        // host plays) - the web guests' picture shows it too.
        if (Phase == "stage" && StageActor != null && !StageSceneLoader.ResultShowing)
        {
            // This screen is the pilot's when the host or a web guest (who sees this picture) plays.
            if (NameTag.HiddenForPilot && (gateway == null || !gateway.IsPlayerTurn)) return;
            NaWaBaGUI.Begin();
            string runner = gateway != null && gateway.HasAuthority && !string.IsNullOrEmpty(gateway.PlayerName)
                ? gateway.PlayerName : GameSession.HostDisplayName;
            NameTag.Draw(StageActor.transform, runner, NaWaBaUIArt.Gold);
            return;
        }
        if (gateway == null || !gateway.IsConnected || string.IsNullOrEmpty(gateway.RoomCode) ||
            SceneManager.GetActiveScene().name != LobbyScene || NaWaBaSettings.IsOpen) return;
        NaWaBaGUI.Begin();
        float w = NaWaBaGUI.W;
        var names = new System.Text.StringBuilder();
        foreach (GamePeerRegistry.Peer peer in Peers.All)
            if (peer.accepted) names.Append(names.Length > 0 ? ", " : "").Append(peer.nickname);
        string who = Loc.F("WEB GUESTS: {0}", gateway.ParticipantCount) +
            (names.Length > 0 ? "  ·  " + Loc.T("GAME") + ": " + names : "");
        var card = new Rect((w - 520f) / 2f, 14f, 520f, 118f);
        NaWaBaGUI.Panel(card);
        NaWaBaGUI.Label(new Rect(card.x, card.y + 8f, card.width, 26f), Loc.T("ROOM CODE"), 17, NaWaBaUIArt.Text);
        NaWaBaGUI.Label(new Rect(card.x, card.y + 30f, card.width, 52f), gateway.RoomCode, 44, NaWaBaUIArt.Gold);
        NaWaBaGUI.Label(new Rect(card.x + 16f, card.y + 82f, card.width - 32f, 26f), who, 15, NaWaBaUIArt.Text);
    }

    private static string Short(string id) => string.IsNullOrEmpty(id) || id.Length < 4 ? id : id.Substring(0, 4);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => Instance = null;
}
