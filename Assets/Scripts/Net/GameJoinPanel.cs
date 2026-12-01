using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

// Main menu panels (user decision 2026-12-01), opened by the menu's buttons (MainMenuController):
// - CREATE ROOM: the host's nickname, then the lobby as the host (MULTIPLAYER mode);
// - JOIN ROOM: room code (6 characters, upper case, I/O/0/1 are not used) + nickname ->
//   GameClientSession. Refusals (no room, full, other version …) are shown here.
// Drawn with NaWaBaGUI, created automatically (no scene change). While open the menu's own
// buttons ignore the mouse. The nickname is kept on this PC (GameSession.Nickname).
public sealed class GameJoinPanel : MonoBehaviour
{
    private const string CodeChars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private static GameJoinPanel instance;

    private enum Mode { Closed, Create, Join }

    private Mode mode = Mode.Closed;
    private string code = "";
    private string nickname = "";
    private string message = "";
    private Action onCreate;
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

    // CREATE ROOM: asks the nickname, then calls create (opens the lobby as the host).
    public static void OpenCreate(Action create)
    {
        if (instance == null) { create?.Invoke(); return; }
        instance.onCreate = create;
        instance.Open(Mode.Create, "");
    }

    public static void OpenJoin()
    {
        if (instance != null) instance.Open(Mode.Join, "");
    }

    private void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;
    private void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;

    private static bool InMainMenu => SceneManager.GetActiveScene().name == GameClientSession.MainMenuScene;

    private void Open(Mode which, string text)
    {
        nickname = GameSession.Nickname;
        message = text ?? "";
        SetMode(which);
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode loadMode)
    {
        if (loadMode != LoadSceneMode.Single) return;
        SetMode(Mode.Closed);
        // Back in the menu after a session ended (refused, room closed …): say why, once.
        if (InMainMenu && !string.IsNullOrEmpty(GameClientSession.LastEndReason) && GameClientSession.Instance == null &&
            GameClientSession.LastEndReason != "left")
            Open(Mode.Join, ReasonText(GameClientSession.LastEndReason));
    }

    private void Update()
    {
        if (mode == Mode.Closed) return;
        if (!InMainMenu) { SetMode(Mode.Closed); return; }
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame && GameClientSession.Instance == null) SetMode(Mode.Closed);
        if (Cursor.lockState != CursorLockMode.None) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
    }

    private void SetMode(Mode value)
    {
        bool wasOpen = mode != Mode.Closed, open = value != Mode.Closed;
        mode = value;
        if (open == wasOpen) return;
        if (open)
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
        if (mode == Mode.Closed || !InMainMenu || NaWaBaSettings.IsOpen) return;
        NaWaBaGUI.Begin();
        GUI.depth = -800;
        float w = NaWaBaGUI.W, h = NaWaBaGUI.H;
        GameClientSession session = GameClientSession.Instance;
        bool joining = mode == Mode.Join;

        NaWaBaGUI.Fill(new Rect(0f, 0f, w, h), new Color(0.02f, 0.03f, 0.08f, 0.6f));
        float height = joining ? 420f : 320f;
        var panel = new Rect((w - 560f) / 2f, (h - height) / 2f, 560f, height);
        NaWaBaGUI.Panel(panel);
        NaWaBaGUI.Label(new Rect(panel.x, panel.y + 20f, panel.width, 44f), Loc.T(joining ? "JOIN ROOM" : "CREATE ROOM"), 30, NaWaBaUIArt.Gold);

        EnsureStyles();
        bool busy = session != null;
        GUI.enabled = !busy;
        float y = panel.y + 80f;
        if (joining)
        {
            NaWaBaGUI.Label(new Rect(panel.x + 40f, y, 200f, 30f), Loc.T("ROOM CODE"), 18, NaWaBaUIArt.Text, TextAnchor.MiddleLeft);
            code = CleanCode(GUI.TextField(new Rect(panel.x + 40f, y + 32f, panel.width - 80f, 56f), code, 6, fieldStyle));
            y += 98f;
        }
        NaWaBaGUI.Label(new Rect(panel.x + 40f, y, 200f, 30f), Loc.T("NICKNAME"), 18, NaWaBaUIArt.Text, TextAnchor.MiddleLeft);
        nickname = GUI.TextField(new Rect(panel.x + 40f, y + 32f, panel.width - 80f, 50f), nickname ?? "", 20, fieldStyle);
        GUI.enabled = true;

        string status = busy ? StepText(session.Current) : message;
        NaWaBaGUI.Label(new Rect(panel.x + 30f, panel.yMax - 140f, panel.width - 60f, 56f), status, 17,
            busy ? NaWaBaUIArt.Text : new Color(1f, 0.75f, 0.6f));

        var cancel = new Rect(panel.x + 40f, panel.yMax - 76f, 200f, 52f);
        var confirm = new Rect(panel.xMax - 240f, panel.yMax - 76f, 200f, 52f);
        if (NaWaBaGUI.Button(cancel, Loc.T(busy ? "CANCEL" : "BACK"), UITone.Neutral, 19))
        {
            if (busy) session.Leave();
            SetMode(Mode.Closed);
        }
        GUI.enabled = !busy;
        bool submit = Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Return;
        if ((NaWaBaGUI.Button(confirm, Loc.T(joining ? "JOIN" : "CREATE"), UITone.Success, 19) || submit) && !busy)
        {
            if (joining) TryJoin();
            else TryCreate();
        }
        GUI.enabled = true;
    }

    private bool TakeNickname()
    {
        string name = (nickname ?? "").Trim();
        if (name.Length < 1 || name.Length > 20) { message = Loc.T("ENTER A NICKNAME (1-20)"); return false; }
        GameSession.Nickname = name;
        return true;
    }

    private void TryCreate()
    {
        if (!TakeNickname()) return;
        Action create = onCreate;
        onCreate = null;
        SetMode(Mode.Closed);
        create?.Invoke();
    }

    private void TryJoin()
    {
        if (code.Length != 6) { message = Loc.T("THE ROOM CODE HAS 6 CHARACTERS"); return; }
        if (!TakeNickname()) return;
        if (!GameClientSession.Begin(code, GameSession.Nickname, out string problem)) message = Loc.T(problem);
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
