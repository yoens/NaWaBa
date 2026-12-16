using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

// The settings window: music (BGM) volume, sound effects volume and language. Created
// automatically and kept across scenes. A SETTINGS button sits in the top-right corner of the
// menus and the world map; in a stage it is a uGUI button in the HUD bar next to APPROVE
// (ConnectionHUD, registered with RegisterHudButton) so it never covers APPROVE / TAKE BACK, and
// the corner button is only a fallback for a stage without that HUD. F10 also opens it. While it is open the scene's own buttons and the camera ignore the mouse.
// Values are saved on this PC (NaWaBaAudio, Loc).
public class NaWaBaSettings : MonoBehaviour
{
    private static NaWaBaSettings instance;

    private bool open;
    private EventSystem pausedEvents;

    public static bool IsOpen => instance != null && instance.open;

    // Open the window from a scene button (the stage HUD's SETTINGS button).
    public static void Open()
    {
        if (instance != null) instance.SetOpen(true);
    }

    // Stage HUDs that show their own SETTINGS button; while one is enabled the corner button hides.
    private static int hudButtons;
    public static void RegisterHudButton(bool present) => hudButtons = Mathf.Max(0, hudButtons + (present ? 1 : -1));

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
        if (!value && NaWaBaAudio.SceneClip("Settings_Close", optional: true) != null)
            NaWaBaAudio.Cue("Settings_Close");
        else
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
        buttonShown = !open && (MenuScene || (mouseFree && hudButtons == 0)) && !StageSceneLoader.IsLoading;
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
        // Changing a setting makes no sound (user request 2026-11-30): no sample, no click.
        float music = VolumeRow(new Rect(x, y, inner, 40f), Loc.T("MUSIC (BGM)"), NaWaBaAudio.MusicVolume);
        if (!Mathf.Approximately(music, NaWaBaAudio.MusicVolume)) NaWaBaAudio.MusicVolume = music;
        y += 52f;
        float effects = VolumeRow(new Rect(x, y, inner, 40f), Loc.T("SOUND EFFECTS"), NaWaBaAudio.SfxVolume);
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
        }
        if (NaWaBaGUI.Button(new Rect(x + half + 16f, y, half, 52f), "English", !korean ? UITone.Primary : UITone.Neutral, 20) && korean)
        {
            Loc.Current = GameLanguage.English;
        }

        float cw = Mathf.Min(240f, inner);
        if (NaWaBaGUI.Button(new Rect(card.x + (width - cw) / 2f, card.yMax - 76f, cw, 54f), Loc.T("CLOSE"), UITone.Success, 22))
            SetOpen(false);
    }

    // Name on the left, slider, percent on the right.
    private float VolumeRow(Rect row, string name, float value)
    {
        float nameWidth = Mathf.Min(190f, row.width * 0.34f);
        NaWaBaGUI.Label(new Rect(row.x, row.y, nameWidth, row.height), name, 18, NaWaBaUIArt.Text, TextAnchor.MiddleLeft);
        var slider = new Rect(row.x + nameWidth + 12f, row.y + 3f, row.width - nameWidth - 12f - 70f, row.height - 6f);
        float next = NaWaBaGUI.Slider(slider, value);
        NaWaBaGUI.Label(new Rect(row.xMax - 62f, row.y, 62f, row.height), $"{Mathf.RoundToInt(next * 100f)}%", 18,
            NaWaBaUIArt.SubText, TextAnchor.MiddleRight);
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
