using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Sound effects and music for every scene. Created automatically when the game starts and kept
// across scene loads; gameplay code only calls the static methods (Play, PlayAt, ...).
// Which clip plays is set in Resources/NaWaBaSounds.asset (NaWaBaSoundBank). Without that asset
// everything here is silent (no errors).
//
// Music (BGM): drop an audio file into Assets/Resources/NaWaBaBGM/ named after a key, or put it in
// the bank's "music" list. The first key that has a clip is played (same clip = keeps playing
// through a scene change, e.g. one track for all games of a region):
//   1. "Result" while a region's result screen shows
//   2. the scene name       (Stage_Grave, WorldMap, Lobby, MainMenu ...)
//   3. "Region<n>"          (region of the stage: Region0 cloud castle, Region1 graveyard, Region2 forest ...)
//   4. "Menu"               (MainMenu, Lobby and WorldMap)
//   5. "Default"
// No clip found = music fades out.
//
// The game's sound is heard on the host PC only: the participant's web video has no audio track.
public class NaWaBaAudio : MonoBehaviour
{
    public const string MusicFolder = "NaWaBaBGM";
    private const string BankPath = "NaWaBaSounds";
    private const string MasterKey = "NaWaBa.Volume.Master";
    private const string MusicKey = "NaWaBa.Volume.Music";
    private const string SfxKey = "NaWaBa.Volume.Sfx";
    private const int VoiceCount = 10;
    private const int SpatialCount = 8;
    private const float RepeatGuard = 0.05f;      // the same effect twice in one moment plays once

    // Pentatonic steps for the memory puzzle colours (semitones).
    private static readonly int[] ToneSteps = { 0, 3, 5, 7, 10, 12, 15, 17 };

    private static NaWaBaAudio instance;
    private static bool quitting;

    private NaWaBaSoundBank bank;
    private readonly AudioSource[] voices = new AudioSource[VoiceCount];
    private readonly AudioSource[] spatial = new AudioSource[SpatialCount];
    private int nextVoice, nextSpatial;
    private readonly Dictionary<NaWaBaSfx, float> lastPlayed = new Dictionary<NaWaBaSfx, float>();
    private readonly Dictionary<string, AudioClip> folderMusic = new Dictionary<string, AudioClip>();

    private AudioSource musicA, musicB;     // crossfade pair, musicA = current
    private float musicTarget;               // volume of the current track (before settings)
    private float fadeOutFrom;               // volume musicB started fading out from
    private float fadeT = 1f;
    private string musicOverride = "";
    private float duck = 1f;

    private float master, musicVolume, sfxVolume;

    // ---------- settings (saved on this PC) ----------

    public static float MasterVolume
    {
        get => Ensure() != null ? instance.master : 1f;
        set { NaWaBaAudio a = Ensure(); if (a != null) SetVolume(ref a.master, MasterKey, value); }
    }

    public static float MusicVolume
    {
        get => Ensure() != null ? instance.musicVolume : 1f;
        set { NaWaBaAudio a = Ensure(); if (a != null) SetVolume(ref a.musicVolume, MusicKey, value); }
    }

    public static float SfxVolume
    {
        get => Ensure() != null ? instance.sfxVolume : 1f;
        set { NaWaBaAudio a = Ensure(); if (a != null) SetVolume(ref a.sfxVolume, SfxKey, value); }
    }

    private static void SetVolume(ref float field, string key, float value)
    {
        field = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat(key, field);   // written to disk when the settings close / on quit
    }

    // ---------- effects ----------

    // A 2D effect (UI, run events, the player's own sounds).
    public static void Play(NaWaBaSfx id, float volume = 1f, float pitch = 1f)
    {
        NaWaBaAudio a = Ensure();
        if (a != null) a.PlayEffect(id, volume, pitch, null, 0f);
    }

    // An effect in the world (doors, mirrors, traps): quieter the farther the camera is.
    // range = distance (m) at which it can no longer be heard.
    public static void PlayAt(NaWaBaSfx id, Vector3 position, float volume = 1f, float pitch = 1f, float range = 45f)
    {
        NaWaBaAudio a = Ensure();
        if (a != null) a.PlayEffect(id, volume, pitch, position, range);
    }

    private readonly Dictionary<string, AudioClip> sceneEffects = new Dictionary<string, AudioClip>();

    internal static AudioClip SceneClip(string cue, bool optional = false)
    {
        var audio = Ensure();
        if (audio == null) return null;
        if (!audio.sceneEffects.TryGetValue(cue, out AudioClip clip))
        {
            clip = Resources.Load<AudioClip>("NaWaBaSFX/NaWaBa_SFX_" + cue);
            audio.sceneEffects[cue] = clip;
            if (clip == null && !optional) Debug.LogWarning("Missing NaWaBa effect: " + cue);
        }
        return clip;
    }

    public static void Cue(string cue, Vector3? position = null, float volume = .72f, float range = 40f)
    {
        var audio = Ensure();
        if (audio == null) return;
        if (position.HasValue && Camera.main != null &&
            (Camera.main.transform.position - position.Value).sqrMagnitude > range * range) return;
        audio.PlayClip(SceneClip(cue), volume * audio.EffectGain, 1f, position, range);
    }

    // A sound file in Resources/NaWaBaSFX by its own name (no "NaWaBa_SFX_" prefix), e.g.
    // "Vine_Grab_03". Loaded once.
    public static void PlayFile(string fileName, Vector3? position = null, float volume = .8f, float range = 40f)
    {
        var audio = Ensure();
        if (audio == null) return;
        string key = "file:" + fileName;
        if (!audio.sceneEffects.TryGetValue(key, out AudioClip clip))
        {
            clip = Resources.Load<AudioClip>("NaWaBaSFX/" + fileName);
            audio.sceneEffects[key] = clip;
            if (clip == null) Debug.LogWarning("Missing NaWaBa sound file: " + fileName);
        }
        audio.PlayClip(clip, volume * audio.EffectGain, 1f, position, range);
    }

    private AudioClip spaceDoorOpen, spaceDoorClose;

    public static void PlaySpaceDoor(bool opening, Vector3? position = null)
    {
        var audio = Ensure();
        if (audio == null) return;
        AudioClip clip = opening
            ? (audio.spaceDoorOpen ??= Resources.Load<AudioClip>("NaWaBaSFX/SpaceDoor_Open"))
            : (audio.spaceDoorClose ??= Resources.Load<AudioClip>("NaWaBaSFX/SpaceDoor_Close"));
        audio.PlayClip(clip, 0.8f * audio.EffectGain, 1f, position, 45f);
    }

    private AudioClip shipEngineStart, shipEngineStop;
    private AudioSource shipEngineVoice;

    // The debris craft's engine (Resources/NaWaBaSFX/ShipEngine_Start / _Stop). A new start / stop
    // cuts the one still playing, so quick SPACE presses do not stack.
    public static void PlayShipEngine(bool starting)
    {
        var audio = Ensure();
        if (audio == null) return;
        AudioClip clip = starting
            ? (audio.shipEngineStart ??= Resources.Load<AudioClip>("NaWaBaSFX/ShipEngine_Start"))
            : (audio.shipEngineStop ??= Resources.Load<AudioClip>("NaWaBaSFX/ShipEngine_Stop"));
        AudioSource last = audio.shipEngineVoice;
        if (last != null && last.isPlaying && (last.clip == audio.shipEngineStart || last.clip == audio.shipEngineStop))
            last.Stop();
        AudioSource voice = audio.PlayClip(clip, 0.8f * audio.EffectGain, 1f, null, 0f);
        // The start clip hums quietly for 0.9 s before the engine catches (felt slow, 2026-12-10):
        // skip to just before it, keeping a short wind-up.
        if (voice != null && starting && clip.length > ShipEngineStartSkip)
            voice.time = Mathf.Max(voice.time, ShipEngineStartSkip);
        audio.shipEngineVoice = voice;
    }

    private const float ShipEngineStartSkip = 0.75f;

    // Memory puzzle: one note per colour slot.
    public static void PlayTone(int index, float volume = 1f)
    {
        Play(NaWaBaSfx.Tone, volume, TonePitch(index));
    }

    public static float TonePitch(int index) => Mathf.Pow(2f, ToneSteps[Mathf.Abs(index) % ToneSteps.Length] / 12f);

    // The ground sound of the current scene (bank "footsteps", else the Footstep effect). Never
    // the same clip twice in a row (a repeated clip is what makes steps sound mechanical).
    public static void Footstep(float volume = 1f, float pitch = 1f)
    {
        NaWaBaAudio a = Ensure();
        if (a == null || a.bank == null) return;
        string scene = SceneManager.GetActiveScene().name;
        if (NaWaBaStageList.Instance?.RegionOf(scene) == 4) return;
        NaWaBaSoundBank.Footsteps set = a.bank.FootstepsFor(scene);
        if (set == null)
        {
            a.PlayEffect(NaWaBaSfx.Footstep, volume, pitch, null, 0f);
            return;
        }
        int index = Random.Range(0, set.clips.Length);
        if (set.clips.Length > 1 && index == a.lastStep) index = (index + 1 + Random.Range(0, set.clips.Length - 1)) % set.clips.Length;
        a.lastStep = index;
        a.PlayClip(set.clips[index], Mathf.Clamp01(set.volume * volume) * a.EffectGain, pitch * (1f + Random.Range(-0.05f, 0.05f)), null, 0f);
    }

    private int lastStep = -1;

    public static float Stride => Ensure() != null && instance.bank != null ? instance.bank.stride : 1.6f;

    // ---------- music ----------

    // The region's result screen is showing (RunRecord.Finish).
    public static void OnRunFinished()
    {
        NaWaBaAudio a = Ensure();
        if (a == null) return;
        a.PlayEffect(NaWaBaSfx.RegionClear, 1f, 1f, null, 0f);
        a.musicOverride = "Result";
        // No result track: keep the stage music, but quieter.
        if (a.FindMusic("Result", out _, out _)) a.RefreshMusic();
        else a.duck = 0.4f;
    }

    // ---------- lifetime ----------

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        NaWaBaAudio a = Ensure();
        if (a != null) a.OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
    }

    private static NaWaBaAudio Ensure()
    {
        if (instance != null || quitting || !Application.isPlaying) return instance;
        var go = new GameObject("NaWaBa Audio");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<NaWaBaAudio>();
        return instance;
    }

    private void Awake()
    {
        bank = Resources.Load<NaWaBaSoundBank>(BankPath);
        if (bank == null)
            Debug.LogWarning("[NaWaBa Audio] Resources/NaWaBaSounds.asset 없음: 메뉴 'NaWaBa/사운드 설정 (Kenney 효과음 연결)'을 실행하세요. (소리 없이 진행)");
        master = PlayerPrefs.GetFloat(MasterKey, 1f);
        musicVolume = PlayerPrefs.GetFloat(MusicKey, 0.8f);
        sfxVolume = PlayerPrefs.GetFloat(SfxKey, 1f);

        for (int i = 0; i < VoiceCount; i++) voices[i] = NewSource("Sfx", 0f);
        for (int i = 0; i < SpatialCount; i++) spatial[i] = NewSource("Sfx 3D", 0.85f);
        musicA = NewSource("Music A", 0f);
        musicB = NewSource("Music B", 0f);
        musicA.loop = musicB.loop = true;
        musicA.priority = musicB.priority = 0;
    }

    private AudioSource NewSource(string label, float spatialBlend)
    {
        var go = new GameObject(label);
        go.transform.SetParent(transform, false);
        AudioSource s = go.AddComponent<AudioSource>();
        s.playOnAwake = false;
        s.spatialBlend = spatialBlend;
        s.rolloffMode = AudioRolloffMode.Linear;
        s.minDistance = 6f;
        s.maxDistance = 45f;
        s.dopplerLevel = 0f;
        return s;
    }

    private void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;
    private void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;
    private void OnApplicationQuit() => quitting = true;

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single) return;
        musicOverride = "";
        duck = 1f;
        RefreshMusic();
        HookUi();
        Invoke(nameof(HookUi), 0.5f);   // panels a scene builds in Start
    }

    // Buttons and toggles of the scene's uGUI play hover / click sounds.
    private void HookUi()
    {
        foreach (Selectable s in FindObjectsByType<Selectable>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if ((s is Button || s is Toggle) && s.GetComponent<NaWaBaUISound>() == null)
                s.gameObject.AddComponent<NaWaBaUISound>();
    }

    // ---------- playing ----------

    private float EffectGain => master * sfxVolume;

    private AudioSource Voice()
    {
        // Prefer a free voice; otherwise take the oldest.
        for (int i = 0; i < VoiceCount; i++)
        {
            AudioSource v = voices[(nextVoice + i) % VoiceCount];
            if (!v.isPlaying)
            {
                nextVoice = (nextVoice + i + 1) % VoiceCount;
                v.pitch = 1f;
                return v;
            }
        }
        AudioSource oldest = voices[nextVoice];
        nextVoice = (nextVoice + 1) % VoiceCount;
        oldest.Stop();
        oldest.pitch = 1f;
        return oldest;
    }

    private void PlayEffect(NaWaBaSfx id, float volume, float pitch, Vector3? position, float range)
    {
        if (bank == null || id == NaWaBaSfx.None) return;
        NaWaBaSoundBank.Effect e = bank.Find(id);
        if (e == null || e.clips == null || e.clips.Length == 0) return;
        float now = Time.unscaledTime;
        if (lastPlayed.TryGetValue(id, out float last) && now - last < RepeatGuard) return;
        lastPlayed[id] = now;

        AudioClip clip = e.clips[Random.Range(0, e.clips.Length)];
        float p = e.pitch * pitch * (1f + Random.Range(-e.pitchJitter, e.pitchJitter));
        PlayClip(clip, Mathf.Clamp01(e.volume * volume) * EffectGain, p, position, range);
    }

    private AudioSource PlayClip(AudioClip clip, float gain, float pitch, Vector3? position, float range)
    {
        if (clip == null || gain <= 0f) return null;
        AudioSource source;
        if (position.HasValue)
        {
            source = spatial[nextSpatial];
            nextSpatial = (nextSpatial + 1) % SpatialCount;
            source.Stop();
            source.transform.position = position.Value;
            source.maxDistance = Mathf.Max(2f, range);
            source.minDistance = Mathf.Min(6f, source.maxDistance * 0.3f);
        }
        else
        {
            source = Voice();
        }
        // One clip per source so each can have its own pitch.
        source.clip = clip;
        source.pitch = Mathf.Clamp(pitch, 0.1f, 3f);
        source.volume = gain;
        // Start where the sound really begins (some clips open with a little silence, which
        // makes steps and hits feel late).
        source.time = SoundStart(clip);
        source.Play();
        return source;
    }

    private readonly Dictionary<AudioClip, float> soundStart = new Dictionary<AudioClip, float>();

    private float SoundStart(AudioClip clip)
    {
        if (soundStart.TryGetValue(clip, out float start)) return start;
        start = 0f;
        try
        {
            if (clip.loadType == AudioClipLoadType.DecompressOnLoad && clip.loadState == AudioDataLoadState.Loaded)
            {
                int frames = Mathf.Min(clip.samples, Mathf.CeilToInt(clip.frequency * 0.25f));
                var data = new float[frames * clip.channels];
                if (frames > 0 && clip.GetData(data, 0))
                {
                    for (int i = 0; i < data.Length; i++)
                        if (Mathf.Abs(data[i]) > 0.02f)
                        {
                            // A hair before the first audible sample, so the attack is kept.
                            start = Mathf.Max(0f, (float)(i / clip.channels) / clip.frequency - 0.005f);
                            break;
                        }
                }
            }
        }
        catch (System.Exception) { start = 0f; }
        soundStart[clip] = start;
        return start;
    }

    // ---------- music ----------

    internal static void SetTempleEscapeTempo(bool escaping)
    {
        if (instance != null && instance.musicA != null) instance.musicA.pitch = escaping ? 1.14f : 1f;
    }

    private void RefreshMusic()
    {
        string scene = SceneManager.GetActiveScene().name;
        var keys = new List<string>(5);
        if (!string.IsNullOrEmpty(musicOverride)) keys.Add(musicOverride);
        keys.Add(scene);
        NaWaBaStageList list = NaWaBaStageList.Instance;
        int region = list != null ? list.RegionOf(scene) : -1;
        if (JungleTempleStage.IsPrototype(scene)) region = 2;
        if (region >= 0) keys.Add("Region" + region);
        if (scene == "MainMenu" || scene == "Lobby" || scene == "WorldMap") keys.Add("Menu");
        keys.Add("Default");

        foreach (string key in keys)
        {
            if (FindMusic(key, out AudioClip clip, out float volume))
            {
                StartMusic(clip, volume);
                return;
            }
        }
        StartMusic(null, 0f);
    }

    private bool FindMusic(string key, out AudioClip clip, out float volume)
    {
        clip = null;
        volume = 0f;
        NaWaBaSoundBank.Music m = bank != null ? bank.MusicFor(key) : null;
        if (m != null)
        {
            clip = m.clip;
            volume = m.volume;
            return true;
        }
        if (!folderMusic.TryGetValue(key, out clip))
        {
            clip = Resources.Load<AudioClip>(MusicFolder + "/" + key);
            folderMusic[key] = clip;
        }
        volume = bank != null ? bank.folderMusicVolume : 0.6f;
        return clip != null;
    }

    private void StartMusic(AudioClip clip, float volume)
    {
        if (clip != null && musicA.clip == clip && musicA.isPlaying)
        {
            musicTarget = volume;   // same track: keep playing
            return;
        }
        // Current track fades out on B, the new one fades in on A.
        (musicA, musicB) = (musicB, musicA);
        fadeOutFrom = musicB.isPlaying ? musicB.volume : 0f;
        musicA.Stop();
        musicA.clip = clip;
        musicA.volume = 0f;
        musicTarget = volume;
        fadeT = 0f;
        if (clip != null) musicA.Play();
    }

    private void Update()
    {
        float fade = bank != null ? bank.musicFade : 1.2f;
        fadeT = Mathf.Min(1f, fadeT + Time.unscaledDeltaTime / Mathf.Max(0.05f, fade));
        float gain = master * musicVolume * duck;
        if (musicA.clip != null) musicA.volume = musicTarget * gain * fadeT;
        if (musicB.isPlaying)
        {
            musicB.volume = fadeOutFrom * (1f - fadeT);
            if (fadeT >= 1f) { musicB.Stop(); musicB.clip = null; }
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
        quitting = false;
    }
}
