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
            var text = new StringBuilder(Version + "-");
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
    public GameLoadStage() { t = Type; }
}

[Serializable]
public class GameStageLoaded : GameMessage
{
    public const string Type = "stage_loaded";
    public string scene;
    public GameStageLoaded() { t = Type; }
}
