using UnityEngine;

// Video quality presets for the guests' stream (NAWABA_SPEC_v9 V8 / 3.7). Every guest gets the same
// one (V3). Picked in the multiplayer lobby, remembered in PlayerPrefs; the video hub reads only
// these values. A room keeps the preset it started streaming with (Locked) until it is closed: a
// change then applies to the next room.
public static class NaWaBaVideoQuality
{
    public readonly struct Preset
    {
        public readonly string id, label;
        public readonly int width, height, fps, maxBitrate;

        public Preset(string id, string label, int width, int height, int fps, int maxBitrate)
        {
            this.id = id;
            this.label = label;
            this.width = width;
            this.height = height;
            this.fps = fps;
            this.maxBitrate = maxBitrate;
        }
    }

    public static readonly Preset[] All =
    {
        new Preset("720p30", "720p 30fps", 1280, 720, 30, 3000000),
        new Preset("720p60", "720p 60fps", 1280, 720, 60, 5000000),
        new Preset("1080p30", "1080p 30fps", 1920, 1080, 30, 6000000),
    };

    private const string PrefKey = "NaWaBa.VideoQuality";

    // What the lobby shows / the next room uses.
    public static Preset Selected
    {
        get
        {
            string id = PlayerPrefs.GetString(PrefKey, All[0].id);
            foreach (Preset preset in All) if (preset.id == id) return preset;
            return All[0];
        }
    }

    public static void SelectNext()
    {
        string id = Selected.id;
        int index = 0;
        for (int i = 0; i < All.Length; i++) if (All[i].id == id) index = i;
        PlayerPrefs.SetString(PrefKey, All[(index + 1) % All.Length].id);
        PlayerPrefs.Save();
    }

    // The preset the current room streams with (set by the hub when the room's video starts).
    public static bool Locked { get; private set; }
    public static Preset Active { get; private set; } = All[0];

    public static Preset LockForRoom()
    {
        if (!Locked)
        {
            Active = Selected;
            Locked = true;
        }
        return Active;
    }

    public static void UnlockForNewRoom() => Locked = false;

    // "Window is smaller than 1080p": the stream is scaled up from the window then.
    public static bool WindowSmallerThan(Preset preset) => Screen.height < preset.height;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Locked = false;
        Active = All[0];
    }
}
