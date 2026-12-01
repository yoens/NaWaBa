using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

// Main menu "JOIN ROOM" (NAWABA_SPEC_GameMultiplayer_v2 §4.2): room code (6 characters, upper case,
// I/O/0/1 are not used) + nickname -> GameClientSession. Drawn with NaWaBaGUI, created
// automatically (no scene change). While open the menu's own buttons ignore the mouse.
public sealed class GameJoinPanel : MonoBehaviour
{
    private const string NicknameKey = "NaWaBa.Nickname";
    private const string CodeChars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private static GameJoinPanel instance;

    private bool open;
    private string code = "";
    private string nickname = "";
    private string message = "";
    private EventSystem pausedEvents;
    private GUIStyle fieldStyle;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (instance != null) return;
        var go = new GameObject("NaWaBa Join Panel");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<GameJoinPanel>();
    }

    private void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;
    private void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;

    private void Start() => nickname = PlayerPrefs.GetString(NicknameKey, "");

    private static bool InMainMenu => SceneManager.GetActiveScene().name == GameClientSession.MainMenuScene;

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single) return;
        SetOpen(false);
        // Back in the menu after a session ended (refused, room closed …): say why, once.
        if (InMainMenu && !string.IsNullOrEmpty(GameClientSession.LastEndReason) && GameClientSession.Instance == null)
        {
            message = ReasonText(GameClientSession.LastEndReason);
            if (GameClientSession.LastEndReason != "left") SetOpen(true);
        }
    }

    private void Update()
    {
        if (!open) return;
        if (!InMainMenu) { SetOpen(false); return; }
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame && GameClientSession.Instance == null) SetOpen(false);
        if (Cursor.lockState != CursorLockMode.None) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
    }

    private void SetOpen(bool value)
    {
        if (open == value) return;
        open = value;
        if (value)
        {
            pausedEvents = EventSystem.current;
            if (pausedEvents != null) pausedEvents.enabled = false;
        }
        else
        {
            if (pausedEvents != null) pausedEvents.enabled = true;
            pausedEvents = null;
        }
    }

    private void OnGUI()
    {
        if (!InMainMenu || NaWaBaSettings.IsOpen) return;
        NaWaBaGUI.Begin();
        GUI.depth = -800;
        float w = NaWaBaGUI.W, h = NaWaBaGUI.H;
        GameClientSession session = GameClientSession.Instance;

        if (!open)
        {
            string label = Loc.T("JOIN ROOM");
            float bw = Mathf.Max(150f, NaWaBaGUI.Measure(label, 17).x + 44f);
            if (NaWaBaGUI.Button(new Rect(16f, 14f, bw, 46f), label, UITone.Primary, 17))
            {
                message = "";
                SetOpen(true);
            }
            return;
        }

        NaWaBaGUI.Fill(new Rect(0f, 0f, w, h), new Color(0.02f, 0.03f, 0.08f, 0.6f));
        var panel = new Rect((w - 560f) / 2f, (h - 420f) / 2f, 560f, 420f);
        NaWaBaGUI.Panel(panel);
        NaWaBaGUI.Label(new Rect(panel.x, panel.y + 20f, panel.width, 44f), Loc.T("JOIN ROOM"), 30, NaWaBaUIArt.Gold);

        EnsureStyles();
        bool busy = session != null;
        GUI.enabled = !busy;
        NaWaBaGUI.Label(new Rect(panel.x + 40f, panel.y + 80f, 200f, 30f), Loc.T("ROOM CODE"), 18, NaWaBaUIArt.Text, TextAnchor.MiddleLeft);
        code = CleanCode(GUI.TextField(new Rect(panel.x + 40f, panel.y + 112f, panel.width - 80f, 56f), code, 6, fieldStyle));
        NaWaBaGUI.Label(new Rect(panel.x + 40f, panel.y + 178f, 200f, 30f), Loc.T("NICKNAME"), 18, NaWaBaUIArt.Text, TextAnchor.MiddleLeft);
        nickname = GUI.TextField(new Rect(panel.x + 40f, panel.y + 210f, panel.width - 80f, 50f), nickname ?? "", 20, fieldStyle);
        GUI.enabled = true;

        string status = busy ? StepText(session.Current) : message;
        NaWaBaGUI.Label(new Rect(panel.x + 30f, panel.y + 268f, panel.width - 60f, 56f), status, 17,
            busy ? NaWaBaUIArt.Text : new Color(1f, 0.75f, 0.6f));

        var cancel = new Rect(panel.x + 40f, panel.y + panel.height - 76f, 200f, 52f);
        var join = new Rect(panel.xMax - 240f, panel.y + panel.height - 76f, 200f, 52f);
        if (NaWaBaGUI.Button(cancel, Loc.T(busy ? "CANCEL" : "BACK"), UITone.Neutral, 19))
        {
            if (busy) session.Leave();
            SetOpen(false);
        }
        GUI.enabled = !busy;
        bool submit = Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Return;
        if ((NaWaBaGUI.Button(join, Loc.T("JOIN"), UITone.Success, 19) || submit) && !busy) TryJoin();
        GUI.enabled = true;
    }

    private void TryJoin()
    {
        string name = (nickname ?? "").Trim();
        if (code.Length != 6) { message = Loc.T("THE ROOM CODE HAS 6 CHARACTERS"); return; }
        if (name.Length < 1 || name.Length > 20) { message = Loc.T("ENTER A NICKNAME (1-20)"); return; }
        PlayerPrefs.SetString(NicknameKey, name);
        PlayerPrefs.Save();
        if (!GameClientSession.Begin(code, name, out string problem)) message = Loc.T(problem);
    }

    // Upper case, only the 32 code characters (I, O, 0 and 1 are never in a code, so they are dropped).
    private static string CleanCode(string text)
    {
        var clean = new System.Text.StringBuilder();
        foreach (char c in (text ?? "").ToUpperInvariant())
            if (CodeChars.IndexOf(c) >= 0 && clean.Length < 6) clean.Append(c);
        return clean.ToString();
    }

    private static string StepText(GameClientSession.Step step) =>
        step == GameClientSession.Step.Connecting ? Loc.T("CONNECTING...") :
        step == GameClientSession.Step.CheckingBuild ? Loc.T("WAITING FOR THE HOST...") : Loc.T("JOINED!");

    private static string ReasonText(string reason)
    {
        switch (reason)
        {
            case "no_room": return Loc.T("NO ROOM WITH THIS CODE");
            case "room_full": return Loc.T("THE ROOM IS FULL");
            case "build_mismatch": return Loc.T("THE HOST HAS ANOTHER GAME VERSION");
            case "protocol_mismatch": return Loc.T("UPDATE THE GAME");
            case "rate_limited": return Loc.T("TOO MANY TRIES. WAIT A MINUTE");
            case "room_closed": return Loc.T("THE HOST CLOSED THE ROOM");
            case "removed": return Loc.T("THE HOST REMOVED YOU");
            case "invalid": return Loc.T("CHECK THE CODE AND NICKNAME");
            case "left": return "";
            default: return Loc.T("CONNECTION LOST") + " (" + reason + ")";
        }
    }

    private void EnsureStyles()
    {
        if (fieldStyle != null) return;
        fieldStyle = new GUIStyle(GUI.skin.textField) { fontSize = 28, alignment = TextAnchor.MiddleCenter };
        fieldStyle.padding = new RectOffset(12, 12, 6, 6);
    }

    private void OnDestroy()
    {
        if (pausedEvents != null) pausedEvents.enabled = true;
        if (instance == this) instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => instance = null;
}
