using System;
using System.Text;
using UnityEngine;

// Game-to-game messages (NAWABA_SPEC_GameMultiplayer_v2 §3.2). Separate from the server protocol:
// the server only relays these as opaque text.
public static class GameProtocol
{
    // Raise on any incompatible change of the game messages.
    public const int Version = 1;

    // Host and player must match exactly: the game protocol and the build's version
    // (Player Settings > Version; raise it with every build you hand out).
    public static string GameBuild
    {
        get
        {
            var text = new StringBuilder(Version + "-voyage5-");
            foreach (char c in Application.version ?? "")
                text.Append(char.IsLetterOrDigit(c) && c < 128 || c == '.' || c == '_' || c == '+' || c == '-' ? c : '_');
            string build = text.ToString();
            return build.Length > 64 ? build.Substring(0, 64) : build;
        }
    }

    // Reads only the type and the ordering numbers; the receiver then parses the concrete class.
    public static GameMessage Peek(string json)
    {
        if (string.IsNullOrEmpty(json)) return null;
        try
        {
            var message = JsonUtility.FromJson<GameMessage>(json);
            return message != null && !string.IsNullOrEmpty(message.t) ? message : null;
        }
        catch (ArgumentException) { return null; }
    }

    public static T Parse<T>(string json) where T : GameMessage
    {
        try { return JsonUtility.FromJson<T>(json); }
        catch (ArgumentException) { return null; }
    }
}

// Envelope fields of every game message. Concrete messages derive from it (JsonUtility writes
// the base fields too).
[Serializable]
public class GameMessage
{
    public string t;            // message type
    public int v = GameProtocol.Version;
    public string runId = "";
    public int stageEpoch;      // scene load / retry number
    public int authorityEpoch;  // runner handover number
    public long seq;            // sender's number (per stream for state)
    public long eventId;        // events confirmed by the host

    public string ToJson() => JsonUtility.ToJson(this);
}

// ---------- step 1: join and follow the host's scenes ----------

[Serializable]
public class GameHello : GameMessage
{
    public const string Type = "hello";
    public string gameBuild;
    public GameHello() { t = Type; }
}

[Serializable]
public class GameWelcome : GameMessage
{
    public const string Type = "welcome";
    public string difficulty;   // NaWaBaDifficulty asset name
    public string scene;        // the host's current scene
    public string phase;        // lobby / map / stage / result
    public GameWelcome() { t = Type; }
}

[Serializable]
public class GameReject : GameMessage
{
    public const string Type = "reject";
    public string reason;       // build_mismatch
    public string hostBuild;
    public GameReject() { t = Type; }
}

// Host -> players: load this scene (reliable). phase "lobby" = wait in the lobby while the host is
// in the lobby / map / results; "stage" = this game scene.
[Serializable]
public class GameLoadStage : GameMessage
{
    public const string Type = "load_stage";
    public string scene;
    public int stageIndex;
    public int runSeed;
    public string difficulty;
    public string phase;
    public int relics;   // WorldProgress.Relics of the host
    public GameLoadStage() { t = Type; }
}

[Serializable]
public class GameStageLoaded : GameMessage
{
    public const string Type = "stage_loaded";
    public string scene;
    public GameStageLoaded() { t = Type; }
}

// ---------- step 1e: the lobby, everyone walking around (decided 2026-12-01) ----------
// Not part of a run: only seq (per sender) orders them.

[Serializable]
public class GameAvatar
{
    public string id;           // "host" or the playerId
    public string nickname;
    public string character;    // CharacterDefinition.CharacterId
    public float px, py, pz;
    public float rotY;
    public float speed;         // horizontal, for the run animation
    public float vy;
    public bool grounded;

    public Vector3 Position => new Vector3(px, py, pz);
}

// Player -> host, ~12 Hz while in the lobby (state, stream "lobby").
[Serializable]
public class GameLobbyState : GameMessage
{
    public const string Type = "lobby_state";
    public GameAvatar me;
    public GameLobbyState() { t = Type; }
}

// Host -> players, ~12 Hz: everyone currently in the lobby (state, stream "lobby").
[Serializable]
public class GameLobbyRoster : GameMessage
{
    public const string Type = "lobby_roster";
    public GameAvatar[] avatars;
    public string difficulty;
    public int relics;   // WorldProgress.Relics of the host
    public GameLobbyRoster() { t = Type; }
}

// ---------- the runner in a stage (spec step 2: runner display) ----------

// Host -> players, ~30 Hz while a stage is played (state, stream "runner"). The character the
// host PC computes (the host or a web guest is playing). Hazards are not in it yet (later steps).
[Serializable]
public class GameChart : GameMessage
{
    public const string Type = "chart";
    public int index;
    public string navigator;
    public string records;   // each island's best three per difficulty (IslandRecords.Raw), split by |
    public int known, trophies, helmEpoch, thrust, rudder;
    public float seaX, seaZ, bearing;
    public string fog, pilot, command;
    public bool docked;
    public GameAvatar[] crew;
    public GameChart() { t = Type; }
}

[Serializable]
public class GameRunnerState : GameMessage
{
    public string card, subtitle, story, caption;
    public float cardAge, captionAge, fade;
    public bool shot;
    public Vector3 eye;
    public Quaternion rotation;
    public float fov;
    public const string Type = "runner_state";
    public GameAvatar runner;
    // true: the character walks by physics (or follows the runner's PC); false: the host's stage
    // moves it itself (boat, vine, crypt run, frozen) - the runner's PC then shows it from here.
    public bool free;
    // The host's clock when this sample was taken (0 = unknown, older build): the watchers' PCs
    // measure the runner's speed with it and carry the drawn character on between samples.
    public float hostTime;
    public GameRunnerState() { t = Type; }
}

// ---------- turns of game players (spec step 3, with the role split decided 2026-12-01) ----------

// Player -> host: request / cancel / release a turn, or approve the request offered to me (reliable).
[Serializable]
public class GameTurnAction : GameMessage
{
    public const string Type = "turn_action";
    public string action;           // request / cancel / release / approve
    public string targetRequestId;  // approve
    public GameTurnAction() { t = Type; }
}

// Host -> one player: what the server said about their request / turn (reliable).
// kind: request_received, queue_position, request_offered (to me as requester, or to me as the
// runner when targetRequestId is set), offer_cleared, request_rejected, control_granted,
// control_started, control_revoked.
[Serializable]
public class GameTurnNotice : GameMessage
{
    public const string Type = "turn_notice";
    public string kind;
    public string reason;
    public int position, total;
    public string nickname;         // request_offered to the runner: who asks
    public string targetRequestId;  // request_offered to the runner
    public int expiresInMs;
    public bool toHost;             // request_offered to the requester: the host decides
    public GameTurnNotice() { t = Type; }
}

// Host -> the new runner (a player): take over from here (reliable). The host's character pose
// and respawn point; the player answers authority_ready once its character is in place.
[Serializable]
public class GameAuthorityGrant : GameMessage
{
    public const string Type = "authority_grant";
    public string grantId;
    public GameAvatar runner;
    public float respawnX, respawnY, respawnZ, respawnYaw;
    public int teleportSeq;
    public GameAuthorityGrant() { t = Type; }
}

[Serializable]
public class GameAuthorityReady : GameMessage
{
    public const string Type = "authority_ready";
    public string grantId;
    public string character;        // the player's chosen character (CharacterDefinition.CharacterId)
    public GameAuthorityReady() { t = Type; }
}

// Runner player -> host, ~30 Hz (state, stream "input"): the keys (the host's stage rules read
// them like a web guest's) and the character the player's PC moved.
[Serializable]
public class GameRunnerInput : GameMessage
{
    public const string Type = "runner_input";
    public float x, y, look, lookY;
    public long jump;               // presses so far in this turn
    public bool interact, journal;
    // hasBody false while the host moves the character itself (boat, vine …). JsonUtility cannot
    // send a null object (it arrives as a default one), hence the flag.
    public bool hasBody;
    public GameAvatar body;
    public float cameraYaw;         // the runner's camera direction (steering is camera-relative)
    public bool hasCameraYaw;
    public int teleportSeq;         // last teleport this pose already includes
    public string character;        // the player's chosen character (also while the host moves it)
    // The river boat while this PC steers it (2026-12-02: the runner's PC moves the boat too).
    public bool hasBoat;
    public GameBoatState boat;
    // The vine canyon while this PC swings on the vines itself (2026-12-18: the runner's PC moves
    // the character on the vines too, like the boat; the host shows the rope and keeps the rules).
    public bool hasVine;
    public GameVineState vine;
    public GameRunnerInput() { t = Type; }
}

// The runner's PC in the vine canyon (VineStageController): on foot (0), hanging (1) or flying
// after letting go (2); the vine held (-1 = none) and the one just let go of, the swing angle
// (radians), where the hands are (m from the anchor), the swing speed (rad/s), the flight speed.
[Serializable]
public class GameVineState
{
    public int mode, vine = -1, released = -1;
    public float angle, hold, omega, vx, vy, vz;
}

// The river boat as the runner's PC has it (RiverStageController): the try it belongs to, the
// lane of the river, how far down it, how far to the side, sideways speed, speed downstream.
[Serializable]
public class GameBoatState
{
    public int tryNumber, lane;
    public float s, lateral, lv, speed;
}

// Host -> runner player: move the character here (a respawn decided by the host) (reliable).
[Serializable]
public class GameTeleport : GameMessage
{
    public const string Type = "teleport";
    public int teleportSeq;
    public float x, y, z, yaw;
    // true: do not move, only turn the runner's camera to yaw (the host's stage reset its camera).
    public bool viewOnly;
    public GameTeleport() { t = Type; }
}

// Runner player -> host: the character touched a hazard or fell (reliable); the host decides.
[Serializable]
public class GameRunnerContact : GameMessage
{
    public const string Type = "runner_contact";
    public string kind;             // trap / ghost / snowball / avalanche / river (boat touched an obstacle) / fell
    public int index;               // SceneIndex of the hazard (-1 for fell)
    public int teleportSeq = -1;    // last teleport seen there: a repeated "fell" is not counted twice
    public GameRunnerContact() { t = Type; }
}

// Host -> players, ~20 Hz (state, stream "world"): what moves in the stage besides the runner -
// the shared clocks, snowballs and moving / changed objects (WorldSync).
[Serializable]
public class GameWorldState : GameMessage
{
    public const string Type = "world";
    public float hostTime;          // the host's Time.unscaledTime when sent
    public float trapClock, graveClock, moverClock;
    public SnowSlope.BallState[] balls;
    public WorldSync.Pose[] poses;  // only changed ones, or all every second
    public bool full;
    // JsonUtility cannot send null (a null string arrives as ""), so "changed" is a flag.
    public bool hasStatus, hasVisual, hasHud;
    public string status;           // the host's stage status line (when hasStatus)
    public string visual;           // StageVisualSync text (when hasVisual)
    public GameHudItem[] hud;       // the host's stage HUD lines (when hasHud; empty = none now)
    public GameWorldState() { t = Type; }
}

// Host -> players (reliable): stage sounds that only the host's rules play (StageSound).
[Serializable]
public class GameSoundCue : GameMessage
{
    public const string Type = "sound";
    public const int MaxItems = 12;
    public StageSound.Item[] items;
    public GameSoundCue() { t = Type; }
}

// The host's region result card (NaWaBaGUI.Result), so game players see it too (multiplayer test
// 2026-12-09). State on its own stream: sent about twice a second while the card shows; the
// player's PC drops it a moment after the last one. Lines are the host's (in the host's language).
[Serializable]
public class GameResultState : GameMessage
{
    public const string Type = "result";
    public const int MaxLines = 14, MaxLine = 90, MaxTitle = 60;
    public string title;
    public string[] lines;
    public GameResultState() { t = Type; }
}

// One line of the host's stage HUD drawn with NaWaBaGUI (Status / Hint / Banner), so game players'
// PCs (stage controllers off) show the same hints and banners. y: Status = GUI units from the top,
// Hint / Banner = share of the screen height (-1 = the default place).
[Serializable]
public class GameHudItem
{
    public const int MaxItems = 6, MaxText = 200;
    public int kind;                // 0 = Status, 1 = Hint, 2 = Banner
    public string text;
    public int tone;                // UITone (Banner)
    public float y, height;
    public int size;

    public string Key => kind + "|" + text + "|" + tone + "|" + y.ToString("0.000") + "|" + height + "|" + size;
}

// Round trip (state): the player measures the delay to move snowballs / clocks on by half of it.
[Serializable]
public class GamePing : GameMessage
{
    public const string Type = "ping";
    public float sentAt;
    public GamePing() { t = Type; }
}

[Serializable]
public class GamePong : GameMessage
{
    public const string Type = "pong";
    public float sentAt;
    public GamePong() { t = Type; }
}
