using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Menu "NaWaBa/사운드 설정 (Kenney 효과음 연결)": makes Resources/NaWaBaSounds.asset (NaWaBaSoundBank)
// and fills it with the Kenney sounds in Assets/Kenney (impact / rpg / ui / interface / digital audio). Entries the user
// already set are kept unless "전부 기본값으로" is chosen. Also makes Assets/Resources/NaWaBaBGM/
// (drop music files there, see NaWaBaAudio).
public static class SoundBankBuilder
{
    private const string BankPath = "Assets/Resources/NaWaBaSounds.asset";
    private const string MusicDir = "Assets/Resources/" + NaWaBaAudio.MusicFolder;

    private const string Impact = "Assets/Kenney/kenney_impact-sounds/Audio";
    private const string Rpg = "Assets/Kenney/kenney_rpg-audio/Audio";
    private const string Ui = "Assets/Kenney/kenney_ui-audio/Audio";
    private const string Interface = "Assets/Kenney/kenney_interface-sounds/Audio";
    private const string Digital = "Assets/Kenney/kenney_digital-audio/Audio";

    private struct Def
    {
        public NaWaBaSfx id;
        public string folder;
        public string[] names;     // file name, or a prefix ending with '_' / '*'
        public float volume, pitch, jitter;
    }

    private static Def D(NaWaBaSfx id, string folder, float volume, float pitch, float jitter, params string[] names) =>
        new Def { id = id, folder = folder, names = names, volume = volume, pitch = pitch, jitter = jitter };

    // Starting choices (listen in the Inspector and change freely).
    private static readonly Def[] Defaults =
    {
        D(NaWaBaSfx.UiHover,      Ui,     0.30f, 1.00f, 0.04f, "rollover2"),
        D(NaWaBaSfx.UiClick,      Ui,     0.60f, 1.00f, 0.03f, "click1"),
        D(NaWaBaSfx.UiBack,       Interface, 0.60f, 1.00f, 0.03f, "back_002"),
        D(NaWaBaSfx.UiDeny,       Interface, 0.50f, 1.00f, 0.00f, "error_004"),
        D(NaWaBaSfx.UiMove,       Ui,     0.40f, 1.00f, 0.04f, "rollover3"),

        D(NaWaBaSfx.Footstep,     Impact, 0.26f, 1.00f, 0.05f, "footstep_carpet_"),
        D(NaWaBaSfx.Jump,         Rpg,    0.40f, 1.10f, 0.08f, "cloth1", "cloth2", "cloth3", "cloth4"),
        D(NaWaBaSfx.Land,         Impact, 0.40f, 1.00f, 0.04f, "impactSoft_heavy_000", "impactSoft_heavy_004"),

        D(NaWaBaSfx.Fail,         Impact, 0.70f, 0.90f, 0.05f, "impactPunch_heavy_"),
        D(NaWaBaSfx.Fall,         Impact, 0.70f, 0.80f, 0.05f, "impactSoft_heavy_"),
        D(NaWaBaSfx.Checkpoint,   Interface, 0.55f, 1.00f, 0.02f, "confirmation_001"),
        D(NaWaBaSfx.StageClear,   Impact, 0.70f, 1.00f, 0.00f, "impactBell_heavy_000"),
        D(NaWaBaSfx.RegionClear,  Impact, 0.80f, 0.85f, 0.00f, "impactBell_heavy_002"),
        D(NaWaBaSfx.Hit,          Impact, 0.75f, 1.00f, 0.08f, "impactWood_heavy_"),

        D(NaWaBaSfx.Button,       Ui,     0.55f, 1.00f, 0.05f, "switch2", "switch3"),
        D(NaWaBaSfx.DoorGate,     Rpg,    0.80f, 0.80f, 0.00f, "doorOpen_1", "doorOpen_2"),
        D(NaWaBaSfx.DoorStone,    Impact, 0.80f, 0.55f, 0.04f, "impactMining_"),
        D(NaWaBaSfx.DoorClose,    Rpg,    0.80f, 0.80f, 0.04f, "doorClose_"),
        D(NaWaBaSfx.Push,         Impact, 0.55f, 0.80f, 0.06f, "impactPlate_heavy_"),
        D(NaWaBaSfx.Rotate,       Rpg,    0.55f, 1.00f, 0.08f, "beltHandle1", "beltHandle2", "metalClick"),
        D(NaWaBaSfx.Reset,        Rpg,    0.55f, 1.00f, 0.00f, "bookClose"),
        D(NaWaBaSfx.Lever,        Rpg,    0.70f, 0.90f, 0.03f, "metalLatch"),
        D(NaWaBaSfx.Discover,     Impact, 0.60f, 1.10f, 0.02f, "impactGlass_medium_"),
        D(NaWaBaSfx.Tone,         Impact, 0.55f, 1.00f, 0.00f, "impactBell_heavy_001"),
        D(NaWaBaSfx.Treasure,     Impact, 0.65f, 0.90f, 0.00f, "impactBell_heavy_001"),
        D(NaWaBaSfx.Grab,         Rpg,    0.55f, 1.00f, 0.08f, "handleSmallLeather", "handleSmallLeather2"),
        D(NaWaBaSfx.Release,      Rpg,    0.50f, 1.10f, 0.08f, "clothBelt", "clothBelt2"),
        D(NaWaBaSfx.Arrow,        Rpg,    0.35f, 1.20f, 0.08f, "drawKnife*"),

        D(NaWaBaSfx.HandoffStart, Interface, 0.60f, 1.00f, 0.00f, "maximize_002"),
        D(NaWaBaSfx.HandoffGo,    Interface, 0.70f, 1.00f, 0.00f, "confirmation_003"),
        D(NaWaBaSfx.HandoffBack,  Interface, 0.60f, 1.00f, 0.00f, "minimize_002"),
        D(NaWaBaSfx.ChapterOut,   Rpg,    0.60f, 0.90f, 0.00f, "bookFlip2"),
        D(NaWaBaSfx.ChapterIn,    Rpg,    0.60f, 1.00f, 0.00f, "bookOpen"),
        D(NaWaBaSfx.MapUnlock,    Impact, 0.80f, 1.20f, 0.00f, "impactBell_heavy_003"),

        D(NaWaBaSfx.Countdown,    Interface, 0.60f, 1.00f, 0.00f, "bong_001"),
        D(NaWaBaSfx.CountdownGo,  Interface, 0.75f, 1.50f, 0.00f, "bong_001"),
        D(NaWaBaSfx.Correct,      Interface, 0.55f, 1.00f, 0.03f, "select_003"),
        D(NaWaBaSfx.Bounce,       Digital,   0.60f, 1.00f, 0.06f, "phaseJump1"),
        D(NaWaBaSfx.Select,       Interface, 0.50f, 1.00f, 0.04f, "toggle_002"),
    };

    // Ground sound per scene (scenes not listed use the Footstep effect).
    private static readonly (string scene, string folder, string prefix, float volume)[] SceneSteps =
    {
        // Under the other sounds but heard (0.2 too quiet with the old timing, 0.4 too loud, 2026-11-29).
        ("Stage_Dodge",    Impact, "footstep_snow_",     0.26f),
        ("Stage_Climb",    Impact, "footstep_grass_",    0.26f),   // grass blocks above the clouds
        ("Stage_Gate",     Impact, "footstep_snow_",     0.26f),   // smooth snow courtyard
        ("Stage_Keep",     Impact, "footstep_concrete_", 0.22f),
        ("Stage_Grave",    Impact, "footstep_grass_",    0.26f),
        ("Stage_Crypt",    Impact, "footstep_concrete_", 0.22f),
        ("Stage_Mirror",   Impact, "footstep_concrete_", 0.22f),
        ("Stage_Vine",     Impact, "footstep_grass_",    0.26f),
        ("Stage_Aqueduct", Impact, "footstep_concrete_", 0.22f),
        ("Stage_Vault",    Impact, "footstep_concrete_", 0.22f),
        ("Lobby",          Impact, "footstep_wood_",     0.22f),   // the sky ship's deck
        // City (2026-12-08: they had none and used the soft carpet step): street and rooftop = concrete,
        // offices and the mirror room = wood.
        ("Stage_CityStreets", Impact, "footstep_concrete_", 0.22f),
        ("Stage_Elevator",    Impact, "footstep_wood_",     0.22f),
        ("Stage_LedFloor",    Impact, "footstep_concrete_", 0.22f),
        ("Stage_FalseMirror", Impact, "footstep_wood_",     0.22f),
        ("Stage_CityVault",   Impact, "footstep_concrete_", 0.22f),
    };

    [MenuItem("NaWaBa/사운드 설정 (Kenney 효과음 연결)")]
    public static void Build()
    {
        EnsureFolder("Assets/Resources");
        EnsureFolder(MusicDir);

        NaWaBaSoundBank bank = AssetDatabase.LoadAssetAtPath<NaWaBaSoundBank>(BankPath);
        bool created = bank == null;
        bool overwrite = false;
        if (!created)
        {
            int choice = EditorUtility.DisplayDialogComplex("NaWaBa 사운드 설정",
                "이미 NaWaBaSounds 에셋이 있습니다.\n\n" +
                "· 빈 항목만 채우기: 직접 바꾼 소리는 그대로 두고, 비어 있는 효과음만 Kenney 기본값으로 채웁니다.\n" +
                "· 전부 기본값으로: 모든 효과음·발소리를 Kenney 기본값으로 되돌립니다(음악 목록은 유지).",
                "빈 항목만 채우기", "취소", "전부 기본값으로");
            if (choice == 1) return;
            overwrite = choice == 2;
        }

        if (created)
        {
            bank = ScriptableObject.CreateInstance<NaWaBaSoundBank>();
            AssetDatabase.CreateAsset(bank, BankPath);
        }
        Undo.RecordObject(bank, "NaWaBa 사운드 설정");

        var missing = new List<string>();
        int filled = 0;
        foreach (Def def in Defaults)
        {
            NaWaBaSoundBank.Effect entry = bank.effects.Find(e => e != null && e.id == def.id);
            bool empty = entry == null || entry.clips == null || entry.clips.All(c => c == null) ||
                          (def.id == NaWaBaSfx.Footstep && (Mathf.Approximately(entry.volume, 0.35f) || Mathf.Approximately(entry.volume, 0.22f) || Mathf.Approximately(entry.volume, 0.40f)));   // untouched earlier defaults
            if (!empty && !overwrite) continue;
            AudioClip[] clips = Load(def.folder, def.names);
            if (clips.Length == 0) { missing.Add($"{def.id} ({string.Join(", ", def.names)})"); continue; }
            if (entry == null)
            {
                entry = new NaWaBaSoundBank.Effect { id = def.id };
                bank.effects.Add(entry);
            }
            entry.clips = clips;
            entry.volume = def.volume;
            entry.pitch = def.pitch;
            entry.pitchJitter = def.jitter;
            filled++;
        }
        bank.effects.Sort((a, b) => ((int)a.id).CompareTo((int)b.id));

        foreach (var step in SceneSteps)
        {
            NaWaBaSoundBank.Footsteps entry = bank.footsteps.Find(f => f != null && f.scene == step.scene);
            bool empty = entry == null || entry.clips == null || entry.clips.All(c => c == null) ||
                          IsOldStepDefault(entry.volume);   // untouched earlier defaults
            if (!empty && !overwrite) continue;
            AudioClip[] clips = Load(step.folder, new[] { step.prefix });
            if (step.prefix == "footstep_grass_")
                clips = clips.OrderBy(clip => clip.length).Take(3).ToArray();
            if (clips.Length == 0) { missing.Add($"footsteps {step.scene} ({step.prefix})"); continue; }
            if (entry == null)
            {
                entry = new NaWaBaSoundBank.Footsteps { scene = step.scene };
                bank.footsteps.Add(entry);
            }
            entry.clips = clips;
            entry.volume = step.volume;
            filled++;
        }

        EditorUtility.SetDirty(bank);
        AssetDatabase.SaveAssets();
        Selection.activeObject = bank;
        EditorGUIUtility.PingObject(bank);

        string music = MusicFiles();
        Debug.Log($"[NaWaBa Sound] {(created ? "만듦" : "갱신")}: {BankPath} · 채운 항목 {filled}개" +
                  (missing.Count > 0 ? $" · 못 찾은 소리 {missing.Count}개: {string.Join(" / ", missing)}" : "") +
                  $"\n음악(BGM): {MusicDir}/ 에 파일 이름을 키로 넣으면 바로 재생됩니다 " +
                  "(예: MainMenu, Lobby, Menu, WorldMap, Region0, Region1, Region2, Stage_Vault, Result, Default). " +
                  $"현재 들어 있는 음악: {music}", bank);
        if (missing.Count > 0)
            Debug.LogWarning("[NaWaBa Sound] Kenney 소리 파일을 못 찾았습니다 (Assets/Kenney/kenney_*-audio 폴더 확인): " +
                             string.Join(" / ", missing), bank);
    }

    // Volumes the earlier versions of this menu wrote (not changed by hand).
    private static bool IsOldStepDefault(float v) =>
        Mathf.Approximately(v, 0.30f) || Mathf.Approximately(v, 0.35f) || Mathf.Approximately(v, 0.24f) ||
        Mathf.Approximately(v, 0.22f) || Mathf.Approximately(v, 0.20f) || Mathf.Approximately(v, 0.40f);

    private static AudioClip[] Load(string folder, string[] names)
    {
        if (!AssetDatabase.IsValidFolder(folder)) return new AudioClip[0];
        var result = new List<AudioClip>();
        string[] paths = AssetDatabase.FindAssets("t:AudioClip", new[] { folder })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => Path.GetDirectoryName(p).Replace('\\', '/') == folder)
            .OrderBy(p => p, System.StringComparer.Ordinal)
            .ToArray();
        foreach (string name in names)
        {
            bool prefix = name.EndsWith("_") || name.EndsWith("*");
            string stem = name.TrimEnd('*');
            foreach (string path in paths)
            {
                string file = Path.GetFileNameWithoutExtension(path);
                bool match = prefix ? file.StartsWith(stem, System.StringComparison.Ordinal) : file == name;
                if (!match) continue;
                AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip != null && !result.Contains(clip)) result.Add(clip);
            }
        }
        return result.ToArray();
    }

    private static string MusicFiles()
    {
        if (!AssetDatabase.IsValidFolder(MusicDir)) return "없음";
        string[] files = AssetDatabase.FindAssets("t:AudioClip", new[] { MusicDir })
            .Select(g => Path.GetFileNameWithoutExtension(AssetDatabase.GUIDToAssetPath(g))).ToArray();
        return files.Length == 0 ? "없음" : string.Join(", ", files);
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
