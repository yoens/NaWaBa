using System;
using System.Collections.Generic;
using UnityEngine;

// The three best total times of each island on each difficulty (2026-12-29): one time for all of its
// games played in order, from the first to the last (RunRecord.Finish). Saved on the host's PC.
// Resetting the map keeps them.
public static class IslandRecords
{
    public const int Places = 3;

    public struct Entry
    {
        public int centis;   // hundredths of a second
        public int level;    // NaWaBaDifficulty.Order: 0 easy, 1 normal, 2 hard
    }

    private static readonly string[] Levels = { "EASY", "NORMAL", "HARD" };
    private static readonly string[] KoreanLevels = { "쉬움", "보통", "어려움" };

    private static string Key(int region) => "NaWaBa.IslandTimes." + region;

    // "centis:level;centis:level", fastest first, up to three of each level; also how the host sends them to the other PCs.
    public static string Raw(int region) => PlayerPrefs.GetString(Key(region), "");
    public static List<Entry> Of(int region, int level) => OfLevel(Raw(region), level);
    public static List<Entry> OfLevel(string raw, int level) => Parse(raw).FindAll(e => e.level == level);

    // The difficulty being played (on a game player's PC: the host's, sent by it).
    public static int CurrentLevel => GameSession.Difficulty != null
        ? Mathf.Clamp(GameSession.Difficulty.Order, 0, Levels.Length - 1) : 1;

    // Returns the place on that difficulty (0 = best), or -1 when it is not among its best three.
    public static int Add(int region, float seconds, int level)
    {
        if (region < 0 || seconds <= 0f) return -1;
        string raw = Insert(Raw(region), Mathf.RoundToInt(seconds * 100f), level, out int place);
        if (place < 0) return -1;
        PlayerPrefs.SetString(Key(region), raw);
        PlayerPrefs.Save();
        return place;
    }

    // An equal time goes below the one that was there first.
    public static string Insert(string raw, int centis, int level, out int place)
    {
        List<Entry> entries = Parse(raw);
        List<Entry> own = entries.FindAll(e => e.level == level);
        place = own.FindIndex(e => centis < e.centis);
        if (place < 0) place = own.Count;
        if (place >= Places)
        {
            place = -1;
            return raw;
        }
        if (own.Count >= Places) entries.Remove(own[Places - 1]);
        int at = entries.FindIndex(e => centis < e.centis);
        entries.Insert(at < 0 ? entries.Count : at, new Entry { centis = centis, level = level });
        return string.Join(";", entries.ConvertAll(e => e.centis + ":" + e.level));
    }

    public static List<Entry> Parse(string raw)
    {
        var entries = new List<Entry>();
        foreach (string item in (raw ?? "").Split(';'))
        {
            string[] part = item.Split(':');
            if (part.Length != 2 || !int.TryParse(part[0], out int centis) || !int.TryParse(part[1], out int level) || centis <= 0) continue;
            entries.Add(new Entry { centis = centis, level = Mathf.Clamp(level, 0, Levels.Length - 1) });
            if (entries.Count == Places * Levels.Length) break;
        }
        return entries;
    }

    public static string Clock(Entry entry) => RunRecord.Clock(entry.centis / 100f);
    public static string LevelName(int level, bool localized) =>
        localized ? Loc.T(Levels[level]) : KoreanLevels[level];
}
