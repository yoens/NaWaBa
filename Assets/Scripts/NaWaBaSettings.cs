using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

// The settings window: music (BGM) volume, sound effects volume and language. Created
// automatically and kept across scenes. A SETTINGS button sits in the top-right corner of the
// menus and the world map, and in a stage whenever the mouse is free (press ESC); F10 also opens
// it. While it is open the scene's own buttons and the camera ignore the mouse.
// Values are saved on this PC (NaWaBaAudio, Loc).
public class NaWaBaSettings : MonoBehaviour
{
    private static NaWaBaSettings instance;

    private bool open;
    private EventSystem pausedEvents;
    private bool sfxDragging;

    public static bool IsOpen => instance != null && instance.open;

    // GUI-space rectangle of the SETTINGS button (or the whole screen while open): clicks there
    // are not for the scene (world map region picking).
    public static bool BlocksPointer(Vector2 screenPixels)
    {
        if (instance == null) return false;
        if (instance.open) return true;
        return instance.buttonShown && instance.buttonRect.Contains(NaWaBaGUI.FromScreen(screenPixels));
    }

    private Rect buttonRect;
    private bool buttonShown;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (instance != null) return;
        var go = new GameObject("NaWaBa Settings");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<NaWaBaSettings>();
    }

    private void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;
    private void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode == LoadSceneMode.Single) SetOpen(false);
    }

    private static bool MenuScene
    {
        get
        {
            string scene = SceneManager.GetActiveScene().name;
            return scene == "MainMenu" || scene == "Lobby" || scene == StageSceneLoader.MapScene;
        }
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return;
        if (keyboard.f10Key.wasPressedThisFrame) SetOpen(!open);
        else if (open && keyboard.escapeKey.wasPressedThisFrame) SetOpen(false);
        if (open && Cursor.lockState != CursorLockMode.None)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    private void SetOpen(bool value)
    {
        if (open == value) return;
        open = value;
        NaWaBaAudio.Play(value ? NaWaBaSfx.UiClick : NaWaBaSfx.UiBack);
        // The scene's uGUI buttons under the window must not take the clicks.
        if (value)
        {
            pausedEvents = EventSystem.current;
            if (pausedEvents != null) pausedEvents.enabled = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        else
        {
            if (pausedEvents != null) pausedEvents.enabled = true;
            pausedEvents = null;
            PlayerPrefs.Save();
        }
    }

    private void OnGUI()
    {
        NaWaBaGUI.Begin();
        GUI.depth = -900;   // above the stage HUD, below the chapter fade
        float w = NaWaBaGUI.W, h = NaWaBaGUI.H;

        bool mouseFree = Cursor.lockState != CursorLockMode.Locked;
        buttonShown = !open && (MenuScene || mouseFree) && !StageSceneLoader.IsLoading;
        if (buttonShown)
        {
            string label = Loc.T("SETTINGS");
            float bw = Mathf.Max(130f, NaWaBaGUI.Measure(label, 17).x + 44f);
            buttonRect = new Rect(w - bw - 16f, 14f, bw, 46f);
            if (NaWaBaGUI.Button(buttonRect, label, UITone.Neutral, 17)) SetOpen(true);
        }
        if (!open) return;

        NaWaBaGUI.Fill(new Rect(0f, 0f, w, h), new Color(0.02f, 0.03f, 0.08f, 0.55f));
        float width = Mathf.Min(620f, w - 40f), height = 430f;
        var card = new Rect((w - width) / 2f, (h - height) / 2f + 16f, width, height);
        NaWaBaGUI.Panel(card);

        string title = Loc.T("SETTINGS");
        float ribbonWidth = Mathf.Min(width - 60f, Mathf.Max(300f, NaWaBaGUI.Measure(title, 32).x + 110f));
        var ribbon = new Rect((w - ribbonWidth) / 2f, card.y - 34f, ribbonWidth, 70f);
        NaWaBaGUI.Panel(ribbon, UITone.Accent);
        NaWaBaGUI.Label(new Rect(ribbon.x + 20f, ribbon.y, ribbon.width - 40f, ribbon.height - NaWaBaUIArt.Depth), title, 32, Color.white);

        float x = card.x + 36f, inner = width - 72f, y = card.y + 58f;

        // Sound
        NaWaBaGUI.Label(new Rect(x, y, inner, 28f), Loc.T("SOUND"), 20, NaWaBaUIArt.Gold, TextAnchor.MiddleLeft);
        y += 40f;
        float music = VolumeRow(new Rect(x, y, inner, 40f), Loc.T("MUSIC (BGM)"), NaWaBaAudio.MusicVolume, false);
        if (!Mathf.Approximately(music, NaWaBaAudio.MusicVolume)) NaWaBaAudio.MusicVolume = music;
        y += 52f;
        float effects = VolumeRow(new Rect(x, y, inner, 40f), Loc.T("SOUND EFFECTS"), NaWaBaAudio.SfxVolume, true);
        if (!Mathf.Approximately(effects, NaWaBaAudio.SfxVolume)) NaWaBaAudio.SfxVolume = effects;
        y += 64f;

        // Language
        NaWaBaGUI.Label(new Rect(x, y, inner, 28f), Loc.T("LANGUAGE"), 20, NaWaBaUIArt.Gold, TextAnchor.MiddleLeft);
        y += 40f;
        float half = (inner - 16f) / 2f;
        bool korean = Loc.Korean;
        if (NaWaBaGUI.Button(new Rect(x, y, half, 52f), "한국어", korean ? UITone.Primary : UITone.Neutral, 20) && !korean)
        {
            Loc.Current = GameLanguage.Korean;
            NaWaBaAudio.Play(NaWaBaSfx.UiClick);
        }
        if (NaWaBaGUI.Button(new Rect(x + half + 16f, y, half, 52f), "English", !korean ? UITone.Primary : UITone.Neutral, 20) && korean)
        {
            Loc.Current = GameLanguage.English;
            NaWaBaAudio.Play(NaWaBaSfx.UiClick);
        }

        float cw = Mathf.Min(240f, inner);
        if (NaWaBaGUI.Button(new Rect(card.x + (width - cw) / 2f, card.yMax - 76f, cw, 54f), Loc.T("CLOSE"), UITone.Success, 22))
            SetOpen(false);
    }

    // Name on the left, slider, percent on the right. Effects play a sample when let go.
    private float VolumeRow(Rect row, string name, float value, bool sample)
    {
        float nameWidth = Mathf.Min(190f, row.width * 0.34f);
        NaWaBaGUI.Label(new Rect(row.x, row.y, nameWidth, row.height), name, 18, NaWaBaUIArt.Text, TextAnchor.MiddleLeft);
        var slider = new Rect(row.x + nameWidth + 12f, row.y + 3f, row.width - nameWidth - 12f - 70f, row.height - 6f);
        float next = NaWaBaGUI.Slider(slider, value);
        NaWaBaGUI.Label(new Rect(row.xMax - 62f, row.y, 62f, row.height), $"{Mathf.RoundToInt(next * 100f)}%", 18,
            NaWaBaUIArt.SubText, TextAnchor.MiddleRight);
        if (sample)
        {
            Event e = Event.current;
            if (e.type == EventType.MouseDown && slider.Contains(e.mousePosition)) sfxDragging = true;
            if (sfxDragging && e.rawType == EventType.MouseUp)
            {
                sfxDragging = false;
                NaWaBaAudio.Play(NaWaBaSfx.Checkpoint);
            }
        }
        return Mathf.Abs(next - value) > 0.0001f ? next : value;
    }

    private void OnDestroy()
    {
        if (pausedEvents != null) pausedEvents.enabled = true;
        if (instance == this) instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => instance = null;
}
