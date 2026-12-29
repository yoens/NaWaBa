using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// One run (한 판) = the stages of one region picked on the world map, then the result screen.
// Lives across scene loads; reset when the map starts a region. Players are identified by the server's
// per-connection ID, never by nickname; the host is "host".
public static class RunRecord
{
    public const string HostId = "host";
    public const string HostName = "호스트";

    public sealed class Player
    {
        public string Id;
        public string Name;
        public float ControlSeconds;
        public int TempleDevices, TempleRoomsWithoutHint, TempleHints, TempleTricks;
        public int Turns;      // times this player took control
        public int Fails;      // stage 1 hits
        public int Falls;      // stage 2 falls off the map
        public readonly List<string> Clears = new List<string>();
    }

    private static readonly List<Player> players = new List<Player>();
    private static readonly List<string> clearedScenes = new List<string>();   // in the order played
    private static int region = -1, level, place = -1;   // of the finished run: island, difficulty, place among the best
    private static string lastControllerId = "";
    private static float elapsed;
    public static string Clock(float time)
    {
        int ticks = Mathf.RoundToInt(time * 100f);
        return $"{ticks / 6000:00}:{ticks / 100 % 60:00}.{ticks % 100:00}";
    }
    private static float finishedAt = -1f;

    public static bool IsFinished => finishedAt >= 0f;

    // For a stage scene started without the world map (e.g. Play in the editor).
    public static void BeginRunIfIdle()
    {
        if (!begun || IsFinished) BeginRun();
    }
    public static IReadOnlyList<Player> Players => players;

    public static int RunSeed { get; private set; }
    private static bool begun;

    // The world map calls this when a region is picked.
    public static void BeginRun()
    {
        begun = true;
        RunSeed = System.Guid.NewGuid().GetHashCode();
        players.Clear();
        clearedScenes.Clear();
        region = place = -1;
        displayVersion = -1;
        lastControllerId = "";
        elapsed = 0f;
        finishedAt = -1f;
    }

    // Who has the controls right now.
    public static Player Current(RemoteInputGateway gateway)
    {
        bool remote = gateway != null && gateway.IsControlling && !string.IsNullOrEmpty(gateway.ControllerId);
        string id = remote ? gateway.ControllerId : HostId;
        string name = remote ? gateway.PlayerName :
            GameSession.Mode == GameMode.Multiplayer && GameSession.Nickname.Length > 0 ? GameSession.Nickname : HostName;
        Player player = players.Find(p => p.Id == id);
        if (player == null)
        {
            player = new Player { Id = id, Name = name };
            players.Add(player);
        }
        else if (!string.IsNullOrEmpty(name)) player.Name = name;
        return player;
    }

    // Call every frame the game actually runs (not while paused for a handoff).
    public static void AddControlTime(RemoteInputGateway gateway, float deltaTime)
    {
        if (IsFinished || StageChapter.Showing || StageSceneLoader.IsLoading || GameSession.IsGamePlayer) return;
        elapsed += deltaTime;
        Player player = Current(gateway);
        if (player.Id != lastControllerId)
        {
            player.Turns++;
            lastControllerId = player.Id;
        }
        player.ControlSeconds += deltaTime;
    }

    public static Player NoteFail(RemoteInputGateway gateway)
    {
        Player player = Current(gateway);
        player.Fails++;
        StageSound.Play(NaWaBaSfx.Fail);
        return player;
    }

    public static Player NoteFall(RemoteInputGateway gateway)
    {
        Player player = Current(gateway);
        player.Falls++;
        StageSound.Play(NaWaBaSfx.Fall);
        return player;
    }

    public static Player NoteClear(RemoteInputGateway gateway, string stageName)
    {
        Player player = Current(gateway);
        player.Clears.Add(stageName);
        clearedScenes.Add(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
        displayVersion = -1;
        StageSound.Play(NaWaBaSfx.StageClear);
        return player;
    }

    public static void Finish()
    {
        if (IsFinished) return;
        finishedAt = Time.unscaledTime;
        SaveIslandRecord();
        StageSound.RunFinished();
    }

    // Only a run through every game of the island, from the first one, counts (not one started in the
    // middle in the editor).
    private static void SaveIslandRecord()
    {
        NaWaBaStageList list = NaWaBaStageList.Instance;
        if (list == null || clearedScenes.Count == 0 || GameSession.IsGamePlayer) return;
        region = list.RegionOf(clearedScenes[clearedScenes.Count - 1]);
        if (region < 0) return;
        level = IslandRecords.CurrentLevel;
        List<string> games = list.stages.FindAll(s => s != null && s.region == region).ConvertAll(s => s.sceneName);
        if (!games.SequenceEqual(clearedScenes)) return;
        place = IslandRecords.Add(region, elapsed, level);
    }

    public static int TotalHandoffs => Mathf.Max(0, players.Sum(p => p.Turns) - 1);

    public static string Duration => Clock(elapsed);

    // Short lines for the web result panel (each well under 100 characters, always Korean:
    // the web page is Korean).
    public static string[] SummaryLines() => Lines(false);

    // The same lines in the game's language, for the result screen in Unity (cached until the
    // language or the record changes).
    public static string[] DisplayLines()
    {
        if (displayLines == null || displayVersion != Loc.Version || IsFinished != displayFinished)
        {
            displayLines = Lines(true);
            displayVersion = Loc.Version;
            displayFinished = IsFinished;
        }
        return displayLines;
    }

    private static string[] displayLines;
    private static int displayVersion = -1;
    private static bool displayFinished;

    private static string[] Lines(bool localized)
    {
        var lines = new List<string>();
        lines.Add(localized ? Loc.F("Total {0} · {1} handoffs", Duration, TotalHandoffs) : $"총 {Duration} · 교대 {TotalHandoffs}회");
        if (region >= 0)
        {
            List<IslandRecords.Entry> best = IslandRecords.Of(region, level);
            for (int i = 0; i < best.Count; i++)
            {
                string time = IslandRecords.Clock(best[i]), name = IslandRecords.LevelName(level, localized);
                string line = localized ? Loc.F("Island record ({0}) #{1} · {2}", name, i + 1, time) : $"섬 기록({name}) {i + 1}위 · {time}";
                if (i == place) line += localized ? "  ·  " + Loc.T("NEW!") : "  ·  새 기록!";
                lines.Add(line);
            }
        }
        if (region >= 0 && region < RelicModel.Count && WorldProgress.RelicRegion == region)
        {
            int before = WorldProgress.TierIn(WorldProgress.RelicsBefore, region);
            if (level + 1 > before)
            {
                string relic = localized ? Loc.T(RelicModel.Names[region]) : RelicModel.KoreanNames[region];
                string grade = IslandRecords.LevelName(level, localized);
                string from = before > 0 ? IslandRecords.LevelName(before - 1, localized) : "";
                lines.Add(before > 0
                    ? localized ? Loc.F("Relic upgraded · {0} ({1} → {2})", relic, from, grade) : $"유물 업그레이드 · {relic} ({from} → {grade})"
                    : localized ? Loc.F("Relic found · {0} ({1})", relic, grade) : $"유물 획득 · {relic} ({grade})");
            }
        }
        var keeper = players.OrderByDescending(p => p.TempleDevices).FirstOrDefault();
        if (keeper != null && keeper.TempleDevices > 0)
        {
            lines.Add($"신전 장치지기 · {keeper.Name} ({keeper.TempleDevices}회 해결)");
            var unaided = players.Where(p => p.TempleRoomsWithoutHint > 0).Select(p => p.Name);
            if (unaided.Any()) lines.Add("단서 사냥꾼 · " + string.Join(", ", unaided));
            var trick = players.FirstOrDefault(p => p.TempleTricks > 0);
            if (trick != null) lines.Add("원숭이의 맞수 · " + trick.Name);
        }
        foreach (Player p in players.OrderByDescending(p => p.ControlSeconds).Take(Mathf.Clamp(GameResultState.MaxLines - lines.Count, 0, 8)))
        {
            string name = p.Name.Length > 20 ? p.Name.Substring(0, 20) : p.Name;
            int seconds = Mathf.RoundToInt(p.ControlSeconds);
            lines.Add(localized
                ? Loc.F("{0} — played {1}s · took over {2}x · hits {3} · falls {4}", Loc.Player(name), seconds, p.Turns, p.Fails, p.Falls)
                : $"{name} — 조작 {seconds}초 · 넘겨받음 {p.Turns}회 · 피격 {p.Fails} · 추락 {p.Falls}");
        }
        return lines.ToArray();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        begun = false;
        players.Clear();
        clearedScenes.Clear();
        region = place = -1;
        displayLines = null;
        displayVersion = -1;
        lastControllerId = "";
        elapsed = 0f;
        finishedAt = -1f;
    }
}
