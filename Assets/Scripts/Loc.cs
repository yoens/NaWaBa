using System;
using System.Collections.Generic;
using UnityEngine;

public enum GameLanguage
{
    Korean = 0,
    English = 1,
}

// The game's language (한국어 / English), chosen in the settings and saved on this PC.
// Text in code is written once, in either language, and looked up in NaWaBaStrings:
//   Loc.T("REACH THE EXIT!")          -> "출구까지 가자!" in Korean
//   Loc.F("CHECKPOINT {0}/{1}", a, b) -> formatted after translating
// Text that is not in the table is shown as written. Messages for the web page (run_event,
// stage_status) are not translated: the web page stays Korean.
public static class Loc
{
    private const string PrefKey = "NaWaBa.Language";

    private static bool loaded;
    private static GameLanguage current;
    private static Dictionary<string, string> toKorean, toEnglish;

    // Raised after the language changed (menus refresh their texts).
    public static event Action Changed;

    // Bumped on every change, so cached texts can tell they are stale.
    public static int Version { get; private set; }

    public static GameLanguage Current
    {
        get
        {
            Load();
            return current;
        }
        set
        {
            Load();
            if (current == value) return;
            current = value;
            PlayerPrefs.SetInt(PrefKey, (int)value);
            PlayerPrefs.Save();
            Version++;
            Changed?.Invoke();
        }
    }

    public static bool Korean => Current == GameLanguage.Korean;

    public static string T(string text)
    {
        if (string.IsNullOrEmpty(text)) return text ?? "";
        EnsureTable();
        Dictionary<string, string> table = Korean ? toKorean : toEnglish;
        return table.TryGetValue(text, out string translated) ? translated : text;
    }

    public static string F(string format, params object[] args)
    {
        string pattern = T(format);
        try { return string.Format(pattern, args); }
        catch (FormatException) { return string.Format(format, args); }
    }

    // A stage name as the controllers keep it ("숲 1 · 급류 타기 (보통)"): the title and the
    // difficulty in brackets are translated separately.
    public static string StageName(string name)
    {
        if (string.IsNullOrEmpty(name)) return "";
        int open = name.LastIndexOf(" (", StringComparison.Ordinal);
        if (open > 0 && name.EndsWith(")"))
        {
            string title = name.Substring(0, open);
            string inner = name.Substring(open + 2, name.Length - open - 3);
            return $"{T(title)} ({T(inner)})";
        }
        return T(name);
    }

    // The player name shown for the host.
    public static string Player(string name) => name == RunRecord.HostName ? T("HOST") : name;

    // RemoteInputGateway.ControlState ("REMOTE", "START IN 3", ...).
    public static string ControlState(string state)
    {
        if (string.IsNullOrEmpty(state)) return "";
        const string startIn = "START IN ";
        if (state.StartsWith(startIn, StringComparison.Ordinal))
            return F("START IN {0}", state.Substring(startIn.Length));
        return T(state);
    }

    private static void Load()
    {
        if (loaded) return;
        loaded = true;
        GameLanguage fallback = Application.systemLanguage == SystemLanguage.Korean ? GameLanguage.Korean : GameLanguage.English;
        int saved = PlayerPrefs.GetInt(PrefKey, (int)fallback);
        current = Enum.IsDefined(typeof(GameLanguage), saved) ? (GameLanguage)saved : fallback;
    }

    private static void EnsureTable()
    {
        if (toKorean != null) return;
        toKorean = new Dictionary<string, string>();
        toEnglish = new Dictionary<string, string>();
        foreach ((string en, string ko) in NaWaBaStrings.Pairs)
        {
            if (!toKorean.ContainsKey(en)) toKorean.Add(en, ko);
            if (!toEnglish.ContainsKey(ko)) toEnglish.Add(ko, en);
            // A text written in the shown language stays as it is.
            if (!toKorean.ContainsKey(ko)) toKorean.Add(ko, ko);
            if (!toEnglish.ContainsKey(en)) toEnglish.Add(en, en);
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        loaded = false;
        Changed = null;
        toKorean = toEnglish = null;
    }
}
