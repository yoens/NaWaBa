using System;
using UnityEngine;
using UnityEngine.SceneManagement;

// The host's side of game players' turns (spec step 3, with the roles decided 2026-12-01):
// - Requests / cancels / give-backs / approvals of a player go to the server through the gateway
//   (proxy_*); what the server says about a player's request or turn (forPlayer) is passed to them.
// - When a player's turn is granted (also carried into the next stage), the host pauses as for a
//   web guest, sends authority_grant (pose, respawn point) once their PC has the stage loaded, and
//   starts the turn (proxy_started) when the PC answers authority_ready - or takes it back after 3 s.
// - During the turn the player's keys drive the host's stage rules (like a web guest's) and the
//   host's character follows the pose their PC moved (ClimbActorController.Mirrored); hazard
//   touches and falls come as reports (runner_contact) and the host decides; a respawn here is
//   sent to their PC (teleport).
// - Every player in a stage gets the world (~20 Hz): shared clocks, snowballs, moving objects.
[DisallowMultipleComponent]
public sealed class GameHostTurns : MonoBehaviour
{
    private const float AuthorityTimeout = 3f;      // spec: authority_ready within 3 s
    private const float LoadWait = 30f;             // the player's PC loading the stage first
    private const float WorldInterval = 1f / 20f;

    [Serializable]
    private class ServerTurn
    {
        public string type, controllerId, requestId, grantId, nickname, reason, targetControllerId, targetRequestId;
        public int position, total, expiresInMs;
        public bool toHost, resumed;
    }

    private GameHostNet net;
    private RemoteInputGateway gateway;

    // The turn being handed to a player: waiting for their PC.
    private string pendingPlayer = "", pendingGrant = "";
    private float pendingSince, pendingSentAt = -1f;

    private string mirroredPlayer = "";
    private ClimbActorController mirroredActor;
    private int teleportSeq;
    private float nextWorldAt;
    private SnowSlope slope;
    private int slopeFor = -1;
    private readonly System.Collections.Generic.List<SnowSlope.BallState> balls =
        new System.Collections.Generic.List<SnowSlope.BallState>();
    private long worldSeq;
    private long resultSeq;
    private float nextResultAt;
    private string sentStatus;
    private float sentStatusAt = -10f;
    private string sentHud = "";
    private float sentHudAt = -10f;

    private void Awake()
    {
        net = GetComponent<GameHostNet>();
        gateway = GetComponent<RemoteInputGateway>();
    }

    private void OnEnable()
    {
        if (net == null || gateway == null) { enabled = false; return; }
        gateway.PlayerTurnMessage += OnServerTurn;
        net.PlayerMessage += OnPlayerMessage;
        net.PlayerGone += OnPlayerGone;
    }

    private void OnDisable()
    {
        if (gateway != null) gateway.PlayerTurnMessage -= OnServerTurn;
        if (net != null)
        {
            net.PlayerMessage -= OnPlayerMessage;
            net.PlayerGone -= OnPlayerGone;
        }
        StopMirror();
        NaWaBaGUI.Relaying = false;
    }

    // ---------- server -> player ----------

    private void OnServerTurn(string playerId, string type, string json)
    {
        ServerTurn m;
        try { m = JsonUtility.FromJson<ServerTurn>(json); }
        catch (ArgumentException) { return; }
        if (m == null) return;
        var notice = new GameTurnNotice { kind = type, reason = m.reason ?? "", position = m.position, total = m.total,
            expiresInMs = m.expiresInMs, toHost = m.toHost };
        // Offered to this player as the runner (someone asks them): name and request to approve.
        if (type == "request_offered" && !string.IsNullOrEmpty(m.targetRequestId))
        {
            notice.kind = "runner_offer";
            notice.nickname = m.nickname ?? "";
            notice.targetRequestId = m.targetRequestId;
        }
        Send(playerId, notice);
        if (type == "control_granted" && gateway.IsPlayerTurn && gateway.TurnPlayerId == playerId)
            BeginHandover(playerId, m.grantId);
        if (type == "control_revoked" && pendingPlayer == playerId) ClearPending();
    }

    // ---------- player -> host ----------

    private void OnPlayerMessage(GamePeerRegistry.Peer peer, string type, string json)
    {
        switch (type)
        {
            case GameTurnAction.Type:
                GameTurnAction action = GameProtocol.Parse<GameTurnAction>(json);
                if (action == null) return;
                switch (action.action)
                {
                    case "request": gateway.SendProxy("proxy_request", peer.id); break;
                    case "cancel": gateway.SendProxy("proxy_cancel", peer.id); break;
                    case "release": gateway.SendProxy("proxy_release", peer.id); break;
                    case "approve":
                        if (!string.IsNullOrEmpty(action.targetRequestId) && action.targetRequestId.Length <= 64)
                            gateway.SendProxy("proxy_approve", peer.id, null, action.targetRequestId);
                        break;
                }
                break;
            case GameAuthorityReady.Type:
                GameAuthorityReady ready = GameProtocol.Parse<GameAuthorityReady>(json);
                if (ready == null || peer.id != pendingPlayer || ready.grantId != pendingGrant ||
                    !net.Gate.Current(ready)) return;
                StartMirror(peer.id);
                ShowPlayerCharacter(ready.character);
                gateway.SendProxy("proxy_started", peer.id, pendingGrant);
                Debug.Log($"[NaWaBa Game] {peer.nickname}'s PC took over", this);
                ClearPending();
                break;
            case GameRunnerInput.Type:
                OnRunnerInput(peer, GameProtocol.Parse<GameRunnerInput>(json));
                break;
            case GameRunnerContact.Type:
                OnContact(peer, GameProtocol.Parse<GameRunnerContact>(json));
                break;
            case GamePing.Type:
                GamePing ping = GameProtocol.Parse<GamePing>(json);
                if (ping != null)
                    net.Transport.Send(peer.id, new GamePong { sentAt = ping.sentAt }.ToJson(), MessageClass.State, "pong");
                break;
        }
    }

    private void OnPlayerGone(string playerId)
    {
        if (pendingPlayer == playerId) ClearPending();
        if (mirroredPlayer == playerId) StopMirror();
    }

    // ---------- handing the turn to a player's PC ----------

    private void BeginHandover(string playerId, string grantId)
    {
        StopMirror();
        pendingPlayer = playerId;
        pendingGrant = grantId ?? "";
        pendingSince = Time.unscaledTime;
        pendingSentAt = -1f;
    }

    private void ClearPending()
    {
        pendingPlayer = "";
        pendingGrant = "";
        pendingSentAt = -1f;
    }

    private void TickHandover()
    {
        if (pendingPlayer.Length == 0) return;
        float now = Time.unscaledTime;
        // The turn moved on, or nobody waits any more.
        if (!gateway.IsPlayerTurn || gateway.TurnPlayerId != pendingPlayer) { ClearPending(); return; }
        GamePeerRegistry.Peer peer = net.Peers.Get(pendingPlayer);
        ClimbActorController actor = net.StageActor;
        bool ready = peer != null && peer.accepted && peer.loadedEpoch == net.StageEpoch && actor != null &&
                     !StageSceneLoader.IsLoading;
        if (pendingSentAt < 0f)
        {
            if (ready)
            {
                // A new handover number: late messages of the previous runner no longer count.
                net.Gate.SetAuthorityEpoch(net.Gate.AuthorityEpoch + 1);
                Vector3 r = actor.RespawnPosition;
                var grant = new GameAuthorityGrant {
                    grantId = pendingGrant, runner = RemoteAvatar.Sample(actor, pendingPlayer, peer.nickname),
                    respawnX = r.x, respawnY = r.y, respawnZ = r.z, respawnYaw = actor.RespawnRotation.eulerAngles.y,
                    teleportSeq = teleportSeq
                };
                net.Transport.Send(pendingPlayer, net.Stamp(grant).ToJson(), MessageClass.Reliable);
                pendingSentAt = now;
            }
            else if (now - pendingSince > LoadWait) Fail("the player's PC did not load the stage");
            return;
        }
        if (now - pendingSentAt > AuthorityTimeout) Fail("no authority_ready within 3 s");
    }

    // The handover did not work: the host keeps the turn (like R7); they can ask again.
    private void Fail(string why)
    {
        Debug.LogWarning($"[NaWaBa Game] handover to {pendingPlayer} failed: {why}", this);
        ClearPending();
        gateway.ReclaimControl();
    }

    // ---------- during the turn ----------

    private void StartMirror(string playerId)
    {
        ClimbActorController actor = net.StageActor;
        if (actor == null) return;
        StopMirror();
        mirroredPlayer = playerId;
        mirroredActor = actor;
        mirroredActor.SetMirrored(true);
        mirroredActor.Teleported += OnTeleported;
        ClimbCameraController.ViewReset += OnViewReset;
    }

    private void StopMirror()
    {
        if (mirroredActor != null)
        {
            mirroredActor.Teleported -= OnTeleported;
            mirroredActor.SetMirrored(false);
            SetVisual(mirroredActor, null);   // the host's own character again
        }
        ClimbCameraController.ViewReset -= OnViewReset;
        shownCharacter = null;
        mirroredActor = null;
        mirroredPlayer = "";
    }

    // The game player plays with the character they chose (the host's screen and the web video
    // show it; runner_state carries it to the other players).
    private string shownCharacter;

    private void ShowPlayerCharacter(string id)
    {
        if (mirroredActor == null || string.IsNullOrEmpty(id) || id.Length > 40 || id == shownCharacter) return;
        shownCharacter = id;
        CharacterDefinition character = GameCharacters.FindExact(id);
        if (character != null) SetVisual(mirroredActor, character);
    }

    private static void SetVisual(ClimbActorController actor, CharacterDefinition character)
    {
        PlayerCharacterVisual visual = actor != null ? actor.GetComponentInChildren<PlayerCharacterVisual>(true) : null;
        if (visual != null) visual.ShowOverride(character);
    }

    // A respawn decided here: move the runner's PC there too. Poses from before it are ignored.
    private void OnTeleported(Vector3 position, Quaternion rotation)
    {
        if (mirroredPlayer.Length == 0) return;
        teleportSeq++;
        teleportFrame = Time.frameCount;
        teleportYaw = rotation.eulerAngles.y;
        net.Transport.Send(mirroredPlayer, net.Stamp(new GameTeleport {
            teleportSeq = teleportSeq, x = position.x, y = position.y, z = position.z, yaw = rotation.eulerAngles.y
        }).ToJson(), MessageClass.Reliable);
    }

    private int teleportFrame = -1;
    private float teleportYaw;

    // The stage turned the host's camera behind the player (after a fall, a fail ...): the runner's too.
    private void OnViewReset(ClimbCameraController view)
    {
        if (mirroredPlayer.Length == 0) return;
        // Right after a respawn the followed transform may still have the old direction.
        float yaw = teleportFrame == Time.frameCount ? teleportYaw : view.Yaw;
        net.Transport.Send(mirroredPlayer, net.Stamp(new GameTeleport {
            teleportSeq = teleportSeq, yaw = yaw, viewOnly = true
        }).ToJson(), MessageClass.Reliable);
    }

    private void OnRunnerInput(GamePeerRegistry.Peer peer, GameRunnerInput input)
    {
        if (input == null || peer.id != gateway.TurnPlayerId || !net.Gate.AcceptState(peer.id, "input", input)) return;
        if (!Finite(input.x) || !Finite(input.y) || !Finite(input.look) || !Finite(input.lookY) || input.jump < 0) return;
        gateway.ApplyPlayerInput(peer.id, Vector2.ClampMagnitude(new Vector2(input.x, input.y), 1f),
            Mathf.Clamp(input.look, -1f, 1f), Mathf.Clamp(input.lookY, -1f, 1f), input.jump, input.interact, input.journal);
        if (input.hasCameraYaw) FollowCamera(input.cameraYaw);
        if (peer.id == mirroredPlayer) ShowPlayerCharacter(input.character);
        // The river boat their PC steers (2026-12-02): the host's boat follows it.
        if (input.hasBoat && input.boat != null && peer.id == mirroredPlayer && mirroredActor != null)
        {
            RiverStageController river = SceneIndex.Get<RiverStageController>(0);
            if (river != null && river.isActiveAndEnabled) river.ReportFromRunner(input.boat);
        }
        // The vine their PC swings on (2026-12-18): the host shows the rope and keeps the rules.
        if (input.hasVine && input.vine != null && peer.id == mirroredPlayer && mirroredActor != null &&
            input.teleportSeq >= teleportSeq)
        {
            VineStageController vine = SceneIndex.Get<VineStageController>(0);
            if (vine != null && vine.isActiveAndEnabled) vine.ReportFromRunner(input.vine);
        }
        GameAvatar body = input.hasBody ? input.body : null;
        if (body == null || mirroredActor == null || peer.id != mirroredPlayer || input.teleportSeq < teleportSeq) return;
        if (!Finite(body.px) || !Finite(body.py) || !Finite(body.pz) || !Finite(body.rotY) ||
            Mathf.Abs(body.px) > 5000f || Mathf.Abs(body.py) > 5000f || Mathf.Abs(body.pz) > 5000f) return;
        // A pose far from the last one (no teleport between) is not believable: ignored, logged.
        if (!mirroredActor.Frozen && Vector3.Distance(mirroredActor.transform.position, body.Position) > 25f)
        {
            Debug.LogWarning($"[NaWaBa Game] {peer.nickname}: pose jumped {Vector3.Distance(mirroredActor.transform.position, body.Position):0} m - ignored", this);
            return;
        }
        var velocity = new Vector3(0f, Mathf.Clamp(Finite(body.vy) ? body.vy : 0f, -60f, 60f), 0f);
        float speed = Mathf.Clamp(Finite(body.speed) ? body.speed : 0f, 0f, 30f);
        Quaternion facing = Quaternion.Euler(0f, body.rotY, 0f);
        velocity += facing * Vector3.forward * speed;
        mirroredActor.MirrorTo(body.Position, body.rotY, velocity, body.grounded);
    }

    // The runner's camera direction: steering in the host's rules is relative to the camera, and
    // the web guests' picture should look where the runner looks.
    private ClimbCameraController hostCamera;
    private int hostCameraFor = -1;

    private void FollowCamera(float yaw)
    {
        Scene scene = SceneManager.GetActiveScene();
        if (hostCameraFor != scene.handle)
        {
            hostCameraFor = scene.handle;
            hostCamera = FindFirstObjectByType<ClimbCameraController>();
        }
        if (hostCamera != null && Finite(yaw)) hostCamera.Yaw = Mathf.Repeat(yaw, 360f);
    }

    private void OnContact(GamePeerRegistry.Peer peer, GameRunnerContact contact)
    {
        if (contact == null || peer.id != mirroredPlayer || mirroredActor == null || !net.Gate.Current(contact)) return;
        // The boat touched an obstacle (the character stands frozen in the boat, so before that check).
        if (contact.kind == "river")
        {
            RiverStageController river = SceneIndex.Get<RiverStageController>(0);
            if (river != null && river.isActiveAndEnabled) river.HitFromRunner(SceneIndex.Get<RiverObstacle>(contact.index));
            return;
        }
        if (mirroredActor.Frozen) return;
        switch (contact.kind)
        {
            case "trap": SceneIndex.Get<TrapHazard>(contact.index)?.HitFromRunner(); break;
            case "ghost": SceneIndex.Get<GraveGhost>(contact.index)?.HitFromRunner(); break;
            case "snowball": SceneIndex.Get<SnowSlope>(contact.index)?.HitFromRunner(); break;
            case "avalanche": SceneIndex.Get<SnowSlope>(contact.index)?.Sweep(); break;
            case "led": SceneIndex.Get<LedFloor>(contact.index)?.HitFromRunner(); break;
            case "fell":
                // Sent before my last teleport arrived there: that fall was already answered.
                if (contact.teleportSeq < 0 || contact.teleportSeq >= teleportSeq) mirroredActor.ReportedFall();
                break;
        }
    }

    // ---------- the world for every player in the stage ----------

    private void TickWorld()
    {
        if (net.Phase != "stage" || Time.unscaledTime < nextWorldAt || !net.AnyoneInStage) return;
        nextWorldAt = Time.unscaledTime + WorldInterval;
        Scene scene = SceneManager.GetActiveScene();
        if (slopeFor != scene.handle)
        {
            slopeFor = scene.handle;
            slope = FindFirstObjectByType<SnowSlope>();
        }
        SnowSlope.BallState[] ballArray = null;
        if (slope != null)
        {
            slope.CaptureBalls(balls);
            ballArray = balls.ToArray();
        }
        TMPro.TMP_Text status = StageVisualSync.StatusText;
        string statusNow = status != null ? status.text : null;
        bool statusChanged = statusNow != sentStatus || Time.unscaledTime - sentStatusAt > 1f;
        if (statusChanged) { sentStatus = statusNow; sentStatusAt = Time.unscaledTime; }
        GameHudItem[] hud = NaWaBaGUI.TakeRelayed();
        var hudKey = new System.Text.StringBuilder();
        foreach (GameHudItem item in hud) hudKey.Append(item.Key).Append('\n');
        bool hudChanged = hudKey.ToString() != sentHud || Time.unscaledTime - sentHudAt > 1f;
        if (hudChanged) { sentHud = hudKey.ToString(); sentHudAt = Time.unscaledTime; }
        var world = new GameWorldState {
            hostTime = Time.unscaledTime, trapClock = TrapClock.Time, graveClock = GraveClock.Time,
            moverClock = ClimbMover.SharedTime, balls = ballArray, poses = WorldSync.Capture(), seq = ++worldSeq,
            hasStatus = statusChanged && statusNow != null, status = statusChanged ? statusNow : null,
            hasHud = hudChanged, hud = hudChanged ? hud : null
        };
        string visual = StageVisualSync.CaptureIfChanged();
        world.hasVisual = visual != null;
        world.visual = visual;
        net.Transport.Broadcast(net.Stamp(world).ToJson(), MessageClass.State, "world");
        TickResult();
    }

    // The region result card, while it shows (its own small message: the world one stays small).
    private void TickResult()
    {
        if (Time.unscaledTime < nextResultAt || !NaWaBaGUI.TakeResult(out string title, out string[] lines)) return;
        nextResultAt = Time.unscaledTime + 0.5f;
        int count = Mathf.Min(lines != null ? lines.Length : 0, GameResultState.MaxLines);
        var sent = new string[count];
        for (int i = 0; i < count; i++) sent[i] = Clip(lines[i], GameResultState.MaxLine);
        var result = new GameResultState { title = Clip(title, GameResultState.MaxTitle), lines = sent, seq = ++resultSeq };
        net.Transport.Broadcast(net.Stamp(result).ToJson(), MessageClass.State, "result");
    }

    private static string Clip(string text, int max) =>
        string.IsNullOrEmpty(text) ? "" : text.Length > max ? text.Substring(0, max) : text;

    private void Update()
    {
        // The stage HUD's hints / banners go to game players watching or playing this stage.
        NaWaBaGUI.Relaying = net.Phase == "stage" && net.AnyoneInStage;
        StageSound.Relaying = NaWaBaGUI.Relaying;
        TickHandover();
        TickWorld();
        // The turn ended (Take Back, handed on, left, all clear): the character walks here again.
        if (mirroredPlayer.Length > 0 && (!gateway.IsPlayerTurn || gateway.TurnPlayerId != mirroredPlayer ||
            mirroredActor == null))
            StopMirror();
    }

    // This frame's stage sounds, at most ten batches a second (the server closes a sender of too
    // many reliable messages); the first one after a quiet moment goes out at once.
    private const float SoundInterval = 0.1f;
    private float nextSoundAt;
    private int soundEpoch = -1;

    private void LateUpdate()
    {
        if (soundEpoch != net.StageEpoch)
        {
            soundEpoch = net.StageEpoch;
            StageSound.ClearQueue();   // of the scene that is gone
        }
        if (net.Transport == null || Time.unscaledTime < nextSoundAt) return;
        StageSound.Item[] items = StageSound.TakeQueued(GameSoundCue.MaxItems);
        if (items == null) return;
        nextSoundAt = Time.unscaledTime + SoundInterval;
        net.Transport.Broadcast(net.Stamp(new GameSoundCue { items = items }).ToJson(), MessageClass.Reliable);
    }

    private void Send(string playerId, GameMessage message)
    {
        if (net.Transport == null) return;
        net.Transport.Send(playerId, net.Stamp(message).ToJson(), MessageClass.Reliable);
    }

    private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
}
