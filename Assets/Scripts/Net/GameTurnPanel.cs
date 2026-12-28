using UnityEngine;
using UnityEngine.InputSystem;

// A game player's turn controls (spec step 3, R1-R9 as for web guests), on GameClientSession:
// - in a stage: REQUEST (or T) -> waiting in line / asked -> my turn -> GIVE BACK;
// - when someone asks me while I play: a corner notice with the time left, APPROVE or Y (R5, R6).
// The host passes everything to the server (proxy_*); the answers come back as turn_notice.
[DisallowMultipleComponent]
public sealed class GameTurnPanel : MonoBehaviour
{
    public static GameTurnPanel Instance { get; private set; }

    private enum Mine { Idle, Waiting, Asking, Granted, Playing }

    private Mine mine = Mine.Idle;
    private int position, total;
    private float askingUntil;
    private bool askingHost;
    private string message = "";
    private float messageUntil;

    // Someone asks me (I am the runner).
    private string offerRequestId = "", offerName = "";
    private float offerUntil, offerSeconds;

    private void OnEnable() => Instance = this;
    private void OnDisable() { if (Instance == this) Instance = null; }

    public void OnNotice(GameTurnNotice n)
    {
        if (n == null) return;
        float now = Time.unscaledTime;
        switch (n.kind)
        {
            case "request_received":
                mine = Mine.Waiting;
                break;
            case "queue_position":
                if (mine == Mine.Idle) mine = Mine.Waiting;
                position = n.position;
                total = n.total;
                break;
            case "request_offered":
                mine = Mine.Asking;
                askingHost = n.toHost;
                askingUntil = now + Mathf.Clamp(n.expiresInMs, 0, 60000) / 1000f;
                break;
            case "runner_offer":
                offerRequestId = n.targetRequestId ?? "";
                offerName = n.nickname ?? "";
                offerSeconds = Mathf.Clamp(n.expiresInMs, 0, 60000) / 1000f;
                offerUntil = now + offerSeconds;
                break;
            case "offer_cleared":
                offerRequestId = "";
                break;
            case "request_rejected":
                mine = Mine.Idle;
                Say(Reason(n.reason));
                break;
            case "control_granted":
                mine = Mine.Granted;
                Say(Loc.T("YOUR TURN · GET READY"));
                break;
            case "control_started":
                mine = Mine.Playing;
                break;
            case "control_revoked":
                mine = Mine.Idle;
                offerRequestId = "";
                Say(Reason(n.reason));
                break;
        }
    }

    private void Say(string text)
    {
        message = text ?? "";
        messageUntil = Time.unscaledTime + 4f;
    }

    private static string Reason(string reason)
    {
        switch (reason)
        {
            case "request_expired": return Loc.T("NOT APPROVED IN TIME");
            case "handed_over": return Loc.T("HANDED OVER · WATCHING");
            case "host_reclaimed": return Loc.T("THE HOST TOOK BACK CONTROL");
            case "controller_stopped": return Loc.T("GAVE BACK · WATCHING");
            case "round_cleared": case "run_complete": return Loc.T("CLEAR! · WATCHING");
            case "host_removed": return Loc.T("THE HOST REMOVED THE REQUEST");
            case "": case null: return "";
            default:
                Debug.Log("[NaWaBa Game] turn ended: " + reason);
                return Loc.T("TURN ENDED");
        }
    }

    private static bool InStage =>
        GameClientSession.Instance != null && GameClientSession.Instance.HostPhase == "stage" &&
        !StageSceneLoader.IsLoading;

    private void Act(string action, string target = null)
    {
        GameClientSession session = GameClientSession.Instance;
        if (session == null || session.Transport == null) return;
        var turn = new GameTurnAction { action = action, targetRequestId = target };
        session.Transport.Send("host", turn.ToJson(), MessageClass.Reliable);
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null || !Application.isFocused || NaWaBaSettings.IsOpen) return;
        // Y: approve the one asking me (R6: never blocks playing).
        if (OfferShowing && keyboard.yKey.wasPressedThisFrame) Approve();
        // T: ask for a turn.
        if (InStage && mine == Mine.Idle && keyboard.tKey.wasPressedThisFrame) Request();
        if (offerRequestId.Length > 0 && Time.unscaledTime > offerUntil + 1f) offerRequestId = "";
    }

    private bool OfferShowing => offerRequestId.Length > 0 && mine == Mine.Playing && Time.unscaledTime <= offerUntil;

    private void Request()
    {
        mine = Mine.Waiting;
        position = total = 0;
        Act("request");
    }

    private void Approve()
    {
        string target = offerRequestId;
        offerRequestId = "";
        Act("approve", target);
    }

    private void OnGUI()
    {
        if (GameClientSession.Instance == null || GameClientSession.Instance.Current != GameClientSession.Step.InRoom ||
            NaWaBaSettings.IsOpen || StageSceneLoader.ResultShowing ||
            (GameStageClient.Instance != null && GameStageClient.Instance.ResultShowing)) return;
        NaWaBaGUI.Begin();
        float w = NaWaBaGUI.W, h = NaWaBaGUI.H, now = Time.unscaledTime;

        // Someone asks me: a small corner card with the time left (R6).
        if (OfferShowing)
        {
            var card = new Rect(w - 380f, 130f, 360f, 132f);
            NaWaBaGUI.Panel(card);
            NaWaBaGUI.Label(new Rect(card.x + 14f, card.y + 10f, card.width - 28f, 50f),
                Loc.F("{0} WANTS TO PLAY", offerName), 19, NaWaBaUIArt.Gold);
            float left = Mathf.Max(0f, offerUntil - now);
            NaWaBaGUI.Fill(new Rect(card.x + 14f, card.y + 62f, (card.width - 28f) * (offerSeconds > 0f ? left / offerSeconds : 0f), 6f),
                NaWaBaUIArt.Gold);
            if (NaWaBaGUI.Button(new Rect(card.x + 14f, card.y + 76f, card.width - 28f, 46f),
                    Loc.F("APPROVE (Y) · {0}", Mathf.CeilToInt(left)), UITone.Success, 18))
                Approve();
        }

        if (!InStage) return;
        // Reserve the bottom strip for the action, leaving the stage hint unobstructed.
        var action = new Rect(w - 144f, h - 46f, 132f, 38f);
        string state;
        string button = null;
        UITone tone = UITone.Primary;
        switch (mine)
        {
            case Mine.Waiting:
                state = position > 0 ? Loc.F("WAITING {0}/{1}", position, total) : Loc.T("WAITING...");
                button = Loc.T("CANCEL"); tone = UITone.Neutral;
                break;
            case Mine.Asking:
                state = Loc.F(askingHost ? "THE HOST DECIDES · {0}" : "THE PLAYER DECIDES · {0}",
                    Mathf.CeilToInt(Mathf.Max(0f, askingUntil - now)));
                button = Loc.T("CANCEL"); tone = UITone.Neutral;
                break;
            case Mine.Granted:
                state = Loc.T("YOUR TURN · GET READY");
                button = Loc.T("GIVE BACK"); tone = UITone.Danger;
                break;
            case Mine.Playing:
                state = Loc.T("PLAYING");
                button = Loc.T("GIVE BACK"); tone = UITone.Danger;
                break;
            default:
                state = now < messageUntil && message.Length > 0 ? message : Loc.T("WATCHING");
                button = Loc.T("REQUEST (T)"); tone = UITone.Primary;
                break;
        }
        if (mine != Mine.Idle && now < messageUntil && message.Length > 0 && mine != Mine.Granted) state = message;
        if (mine == Mine.Waiting || mine == Mine.Asking || mine == Mine.Granted ||
            (now < messageUntil && message.Length > 0))
        {
            var notice = new Rect(w - 292f, 48f, 280f, 48f);
            NaWaBaGUI.Panel(notice);
            NaWaBaGUI.Label(notice, state, 16, NaWaBaUIArt.Text);
        }
        if (mine == Mine.Playing && GameStageClient.Instance != null && GameStageClient.Instance.NeedsPointer)
        {
            var hint = new Rect(12f, h - 46f, Mathf.Min(240f, w * .36f), 38f);
            NaWaBaGUI.Panel(hint);
            NaWaBaGUI.Label(hint, Loc.Korean ? "화면 클릭: 조작 시작" : "Click: take control", 15, NaWaBaUIArt.Hint);
        }
        if (button != null && NaWaBaGUI.Button(action, button, tone, 16))
        {
            if (mine == Mine.Idle) Request();
            else if (mine == Mine.Waiting || mine == Mine.Asking) { mine = Mine.Idle; Act("cancel"); }
            else Act("release");
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => Instance = null;
}
