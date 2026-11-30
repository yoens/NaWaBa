using System;
using System.Collections.Generic;
using UnityEngine;

// Every sound effect the game asks for. The numbers are stored in the bank asset: never renumber,
// only add new values at the end.
public enum NaWaBaSfx
{
    None = 0,
    // UI
    UiHover = 1,
    UiClick = 2,
    UiBack = 3,
    UiDeny = 4,
    UiMove = 5,
    // character
    Footstep = 10,
    Jump = 11,
    Land = 12,
    // run events
    Fail = 20,
    Fall = 21,
    Checkpoint = 22,
    StageClear = 23,
    RegionClear = 24,
    Hit = 25,
    // devices
    Button = 30,
    DoorGate = 31,
    DoorStone = 32,
    DoorClose = 33,
    Push = 34,
    Rotate = 35,
    Reset = 36,
    Lever = 37,
    Discover = 38,
    Tone = 39,
    Treasure = 40,
    Grab = 41,
    Release = 42,
    Arrow = 43,
    // flow
    HandoffStart = 50,
    HandoffGo = 51,
    HandoffBack = 52,
    ChapterOut = 53,
    ChapterIn = 54,
    MapUnlock = 55,
    Countdown = 56,     // start countdown tick (3, 2, 1)
    CountdownGo = 57,   // GO / the run starts
    Correct = 58,       // a right choice (not a whole stage)
    Bounce = 59,        // trampoline
    Select = 60,        // a choice changed (lobby station, crypt turn)
}

// Which clips play for each sound (Resources/NaWaBaSounds.asset). Made and filled with the Kenney
// sounds by the menu "NaWaBa/사운드 설정 (Kenney 효과음 연결)"; change any entry in the Inspector.
// Music: put a clip in the "music" list here, or just drop an audio file named after its key into
// Assets/Resources/NaWaBaBGM/ (see NaWaBaAudio for the keys).
[CreateAssetMenu(menuName = "NaWaBa/Sound Bank", fileName = "NaWaBaSounds")]
public class NaWaBaSoundBank : ScriptableObject
{
    [Serializable]
    public class Effect
    {
        public NaWaBaSfx id;
        [Tooltip("One of these is picked at random each time.")]
        public AudioClip[] clips = new AudioClip[0];
        [Range(0f, 1f)] public float volume = 0.7f;
        [Range(0.1f, 3f)] public float pitch = 1f;
        [Tooltip("Random pitch change each time (+/-).")]
        [Range(0f, 0.5f)] public float pitchJitter = 0.06f;
    }

    [Serializable]
    public class Footsteps
    {
        [Tooltip("Scene name (e.g. Stage_Dodge).")]
        public string scene;
        public AudioClip[] clips = new AudioClip[0];
        [Range(0f, 1f)] public float volume = 0.35f;
    }

    [Serializable]
    public class Music
    {
        [Tooltip("Scene name, Region0..RegionN, Menu, Result or Default.")]
        public string key;
        public AudioClip clip;
        [Range(0f, 1f)] public float volume = 0.6f;
    }

    public List<Effect> effects = new List<Effect>();
    [Tooltip("Footsteps per scene. Scenes not listed use the Footstep effect.")]
    public List<Footsteps> footsteps = new List<Footsteps>();
    [Tooltip("Music set here wins over files in Resources/NaWaBaBGM.")]
    public List<Music> music = new List<Music>();

    [Tooltip("Volume of music found in Resources/NaWaBaBGM (not listed above).")]
    [Range(0f, 1f)] public float folderMusicVolume = 0.6f;
    [Range(0.1f, 5f)] public float musicFade = 1.2f;
    [Tooltip("Metres walked per footstep.")]
    [Range(0.5f, 3f)] public float stride = 1.6f;
    [Tooltip("Footstep sound starts this many seconds before the foot lands in the run animation " +
             "(sound output delay). Run 'NaWaBa/발소리를 애니메이션에 맞추기' again after changing it.")]
    [Range(0f, 0.2f)] public float footstepLead = 0.06f;

    private Dictionary<NaWaBaSfx, Effect> byId;

    public Effect Find(NaWaBaSfx id)
    {
        if (byId == null)
        {
            byId = new Dictionary<NaWaBaSfx, Effect>();
            foreach (Effect e in effects) if (e != null && !byId.ContainsKey(e.id)) byId.Add(e.id, e);
        }
        return byId.TryGetValue(id, out Effect found) ? found : null;
    }

    public Footsteps FootstepsFor(string scene) =>
        footsteps.Find(f => f != null && f.scene == scene && f.clips != null && f.clips.Length > 0);

    public Music MusicFor(string key) =>
        music.Find(m => m != null && m.clip != null && string.Equals(m.key, key, StringComparison.OrdinalIgnoreCase));

    private void OnValidate() => byId = null;
}
