using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public class MultiplayerLobbyController : MonoBehaviour
{
    [SerializeField] private TMP_Text connectionStatusText;
    [SerializeField] private TMP_InputField inviteUrlInput;
    [SerializeField] private Button copyInviteButton;
    [SerializeField] private Button reconnectButton;

    private MultiplayerHostSession hostSession;
    private TMP_Text copyLabel;
    // Video quality for the guests (NaWaBaVideoQuality, V8): one cycling button, made at run time
    // from the Reconnect button (no scene change), multiplayer only. ASCII label.
    private Button qualityButton;
    private TMP_Text qualityLabel;
    private bool listenersAdded;
    private float copiedUntil;

    private void Start()
    {
        if (connectionStatusText == null || inviteUrlInput == null ||
            copyInviteButton == null || reconnectButton == null)
        {
            Debug.LogError("MultiplayerLobbyController: assign all four UI references.", this);
            enabled = false;
            return;
        }

        connectionStatusText.richText = false;
        inviteUrlInput.readOnly = true;
        inviteUrlInput.richText = false;
        if (inviteUrlInput.textComponent != null)
            inviteUrlInput.textComponent.richText = false;
        inviteUrlInput.SetTextWithoutNotify("");
        copyInviteButton.interactable = false;
        reconnectButton.interactable = false;
        copyLabel = copyInviteButton.GetComponentInChildren<TMP_Text>(true);

        if (GameSession.Mode != GameMode.Multiplayer)
        {
            enabled = false;
            return;
        }

        CreateQualityButton();
        copyInviteButton.onClick.AddListener(CopyInviteLink);
        reconnectButton.onClick.AddListener(Reconnect);
        listenersAdded = true;
        hostSession = MultiplayerHostSession.EnsureSession();
        // Tell the web page the host is back in the lobby (sent once connected).
        if (hostSession != null && hostSession.Gateway != null)
            hostSession.Gateway.ReportStage("lobby", "대기실", "");
        RefreshView();
    }

    private void Update()
    {
        RefreshView();
    }

    private void RefreshView()
    {
        RemoteInputGateway gateway = hostSession != null ? hostSession.Gateway : null;
        bool connected = gateway != null && gateway.IsConnected;
        bool connecting = gateway != null && gateway.IsConnecting;
        string link = connected ? gateway.InviteUrl : "";
        bool canCopy = !string.IsNullOrEmpty(link);

        if (inviteUrlInput.text != link)
            inviteUrlInput.SetTextWithoutNotify(link);

        copyInviteButton.interactable = canCopy;
        reconnectButton.interactable = gateway != null && !connected && !connecting;
        if (!canCopy) copiedUntil = 0f;
        if (copyLabel != null)
            copyLabel.text = Loc.T(canCopy && Time.unscaledTime < copiedUntil ? "COPIED!" : "COPY LINK");

        if (qualityLabel != null)
        {
            NaWaBaVideoQuality.Preset selected = NaWaBaVideoQuality.Selected;
            string text = "Video: " + selected.label;
            if (qualityLabel.text != text) qualityLabel.text = text;
        }

        if (connected)
        {
            // Two lines fit the existing status label; no extra Inspector reference is required.
            string state = !gateway.SupportsGuestStatus ? Loc.T("UPDATE SERVER") :
                gateway.IsGuestConnected ? Loc.F("GUESTS: {0}", gateway.ParticipantCount) : Loc.T("WAITING FOR GUEST");
            connectionStatusText.text = state + "\n" + Loc.F("ROOM: {0}", gateway.RoomLabel) + VideoNote();
        }
        else if (connecting)
            connectionStatusText.text = Loc.T("CONNECTING...");
        else
            connectionStatusText.text = gateway != null && !string.IsNullOrEmpty(gateway.ConnectionIssue)
                ? Loc.T(gateway.ConnectionIssue) : Loc.T("DISCONNECTED");
    }

    // A third line only when something about the video needs saying.
    private static string VideoNote()
    {
        NaWaBaVideoQuality.Preset selected = NaWaBaVideoQuality.Selected;
        if (NaWaBaVideoQuality.Locked && NaWaBaVideoQuality.Active.id != selected.id)
            return "\nVideo: " + NaWaBaVideoQuality.Active.label + " (new setting: next room)";
        if (NaWaBaVideoQuality.WindowSmallerThan(selected))
            return "\nWindow is smaller than " + selected.height + "p";
        return "";
    }

    private void CreateQualityButton()
    {
        GameObject copy = Instantiate(reconnectButton.gameObject, reconnectButton.transform.parent);
        copy.name = "VideoQualityButton";
        // The copy must not translate its label back to "RECONNECT".
        foreach (LocalizedText localized in copy.GetComponentsInChildren<LocalizedText>(true)) Destroy(localized);
        if (copy.transform is RectTransform rect && reconnectButton.transform is RectTransform source)
            rect.anchoredPosition = source.anchoredPosition + new Vector2(0f, -(source.rect.height + 12f));
        qualityButton = copy.GetComponent<Button>();
        qualityButton.onClick = new Button.ButtonClickedEvent();
        qualityButton.onClick.AddListener(CycleQuality);
        qualityButton.interactable = true;
        qualityLabel = copy.GetComponentInChildren<TMP_Text>(true);
    }

    private void CycleQuality()
    {
        NaWaBaVideoQuality.SelectNext();
        RefreshView();
    }

    private void CopyInviteLink()
    {
        RemoteInputGateway gateway = hostSession != null ? hostSession.Gateway : null;
        if (gateway == null || !gateway.IsConnected || string.IsNullOrEmpty(gateway.InviteUrl)) return;
        GUIUtility.systemCopyBuffer = gateway.InviteUrl;
        copiedUntil = Time.unscaledTime + 2f;
        RefreshView();
    }

    private void Reconnect()
    {
        if (hostSession == null || hostSession.Gateway == null) return;
        hostSession.Gateway.Reconnect();
        RefreshView();
    }

    private void OnDestroy()
    {
        if (!listenersAdded) return;
        if (copyInviteButton != null) copyInviteButton.onClick.RemoveListener(CopyInviteLink);
        if (reconnectButton != null) reconnectButton.onClick.RemoveListener(Reconnect);
        if (qualityButton != null) qualityButton.onClick.RemoveListener(CycleQuality);
    }
}
