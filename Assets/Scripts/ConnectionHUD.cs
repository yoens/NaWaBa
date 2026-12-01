using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class ConnectionHUD : MonoBehaviour
{
    [SerializeField] private RemoteInputGateway gateway;
    [SerializeField] private InputRouter inputRouter;
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private Button remoteButton;
    [SerializeField] private Button reclaimButton;
    // Optional: wire a "Remove" button to RemoveFrontRequest() to drop the front request.
    [SerializeField] private Button removeRequestButton;

    private bool IsSinglePlayer => gateway.UsesGameSessionMode &&
        GameSession.Mode != GameMode.Multiplayer;   // a game player's PC has no host HUD

    private void Awake()
    {
        gateway = RemoteInputGateway.ResolveForScene(gateway);
        if (gateway == null || inputRouter == null || statusText == null ||
            remoteButton == null || reclaimButton == null)
        {
            Debug.LogError("ConnectionHUD: check the five Inspector references.", this);
            enabled = false;
            return;
        }
        statusText.richText = false;
        remoteButton.gameObject.SetActive(!IsSinglePlayer);
        reclaimButton.gameObject.SetActive(!IsSinglePlayer);
        if (removeRequestButton != null) removeRequestButton.gameObject.SetActive(!IsSinglePlayer);
        remoteLabel = remoteButton.GetComponentInChildren<TMP_Text>();
        reclaimLabel = reclaimButton.GetComponentInChildren<TMP_Text>();
        CreateSettingsButton();
        RememberTexts();
    }

    // ---------- keeping the bar's pieces apart ----------
    // The bar holds the connection text (left), the stage text (middle) and the buttons (right).
    // On a narrower screen (4:3, 16:10, a small Game view) they ran into each other: the texts are
    // narrowed at run time (left edge kept) so each ends before the next piece. The scene is not
    // changed; the TMP text shrinks to fit (UITextFit).
    private sealed class BarText { public RectTransform rect; public float width; public Vector2 position; }
    private readonly System.Collections.Generic.List<BarText> texts = new System.Collections.Generic.List<BarText>();
    private float fittedFor = -1f;
    private int fittedButtons = -1;
    private const float Gap = 14f;

    private void RememberTexts()
    {
        if (!(remoteButton.transform.parent is RectTransform bar)) return;
        foreach (Transform child in bar)
        {
            if (!(child is RectTransform rect) || child.GetComponent<Selectable>() != null ||
                child.GetComponent<TMP_Text>() == null) continue;
            texts.Add(new BarText { rect = rect, width = rect.rect.width, position = rect.anchoredPosition });
        }
    }

    private void FitBar()
    {
        if (!(remoteButton.transform.parent is RectTransform bar)) return;
        int visibleButtons = 0;
        float buttonsLeft = float.PositiveInfinity;
        foreach (Transform child in bar)
            if (child.gameObject.activeSelf && child.GetComponent<Selectable>() != null && child is RectTransform b)
            {
                visibleButtons++;
                buttonsLeft = Mathf.Min(buttonsLeft, LeftInBar(bar, b, b.rect.width, b.anchoredPosition.x));
            }
        if (Mathf.Approximately(bar.rect.width, fittedFor) && visibleButtons == fittedButtons) return;
        fittedFor = bar.rect.width;
        fittedButtons = visibleButtons;
        texts.RemoveAll(t => t.rect == null);
        // As placed in the scene, left to right.
        texts.Sort((a, c) => LeftInBar(bar, a.rect, a.width, a.position.x)
            .CompareTo(LeftInBar(bar, c.rect, c.width, c.position.x)));
        for (int i = 0; i < texts.Count; i++)
        {
            BarText text = texts[i];
            text.rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, text.width);
            text.rect.anchoredPosition = text.position;
            float left = LeftInBar(bar, text.rect, text.width, text.position.x);
            float limit = float.IsPositiveInfinity(buttonsLeft) ? float.PositiveInfinity : buttonsLeft - Gap;
            if (i + 1 < texts.Count)
            {
                BarText next = texts[i + 1];
                limit = Mathf.Min(limit, LeftInBar(bar, next.rect, next.width, next.position.x) - Gap);
            }
            if (left + text.width <= limit) continue;
            float width = Mathf.Max(80f, limit - left);
            text.rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
            // Same left edge whatever the pivot.
            text.rect.anchoredPosition = text.position - new Vector2((text.width - width) * text.rect.pivot.x, 0f);
        }
    }

    // A child's left edge in the bar's local space for the given width and anchored x.
    private static float LeftInBar(RectTransform bar, RectTransform child, float width, float anchoredX)
    {
        float anchorX = Mathf.Lerp(bar.rect.xMin, bar.rect.xMax, child.anchorMin.x);
        return anchorX + anchoredX - width * child.pivot.x;
    }

    private TMP_Text remoteLabel, reclaimLabel, settingsLabel;
    private Button settingsButton;
    private static Sprite[] neutralSprites;

    // SETTINGS in the HUD bar, left of APPROVE (the corner IMGUI button used to cover APPROVE /
    // TAKE BACK). Made at run time from the APPROVE button, so no scene change; gray (Neutral) like
    // the other secondary buttons. Single player: in TAKE BACK's place at the right end.
    private void CreateSettingsButton()
    {
        GameObject copy = Instantiate(remoteButton.gameObject, remoteButton.transform.parent);
        copy.name = "SettingsButton";
        copy.SetActive(true);
        foreach (LocalizedText localized in copy.GetComponentsInChildren<LocalizedText>(true)) Destroy(localized);
        settingsButton = copy.GetComponent<Button>();
        settingsButton.onClick = new Button.ButtonClickedEvent();
        settingsButton.onClick.AddListener(NaWaBaSettings.Open);
        settingsButton.interactable = true;
        settingsLabel = copy.GetComponentInChildren<TMP_Text>(true);

        if (copy.transform is RectTransform rect && remoteButton.transform is RectTransform approve &&
            reclaimButton.transform is RectTransform reclaim)
        {
            float step = approve.anchoredPosition.x - reclaim.anchoredPosition.x;   // -220 in the scenes
            rect.anchoredPosition = IsSinglePlayer ? reclaim.anchoredPosition
                : approve.anchoredPosition + new Vector2(step, 0f);
        }

        if (settingsButton.targetGraphic is Image image && image.type == Image.Type.Sliced)
        {
            neutralSprites ??= new[]
            {
                MakeSprite(UIState.Normal), MakeSprite(UIState.Hover),
                MakeSprite(UIState.Pressed), MakeSprite(UIState.Disabled),
            };
            image.sprite = neutralSprites[0];
            settingsButton.spriteState = new SpriteState
            {
                highlightedSprite = neutralSprites[1], pressedSprite = neutralSprites[2],
                selectedSprite = neutralSprites[0], disabledSprite = neutralSprites[3],
            };
        }
    }

    // Same 9-slice as the UI theme sprites (UIThemeBuilder: left, bottom, right, top).
    private static Sprite MakeSprite(UIState state)
    {
        Texture2D texture = NaWaBaUIArt.Get(UITone.Neutral, state);
        Vector4 b = NaWaBaUIArt.Border;
        Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f),
            100f, 0, SpriteMeshType.FullRect, new Vector4(b.x, b.w, b.y, b.z));
        sprite.hideFlags = HideFlags.HideAndDontSave;   // kept for every stage (static cache)
        return sprite;
    }

    private void OnEnable()
    {
        if (settingsButton != null) NaWaBaSettings.RegisterHudButton(true);
    }

    private void OnDisable()
    {
        if (settingsButton != null) NaWaBaSettings.RegisterHudButton(false);
    }

    private void LateUpdate() => FitBar();

    private void Update()
    {
        if (remoteLabel != null) remoteLabel.text = Loc.T("APPROVE");
        if (reclaimLabel != null) reclaimLabel.text = Loc.T("TAKE BACK");
        if (settingsLabel != null) settingsLabel.text = Loc.T("SETTINGS");
        if (GameSession.IsGamePlayer)
        {
            // A game player's PC: whose room, nothing to approve here (requests: GameTurnPanel).
            GameClientSession session = GameClientSession.Instance;
            statusText.text = Loc.F("Mode: GAME PLAYER\nRoom: {0}", session != null ? session.RoomCode : "-");
            return;
        }
        if (IsSinglePlayer)
        {
            CharacterDefinition character = GameSession.SelectedCharacter;
            string name = character != null ? character.DisplayName : "-";
            statusText.text = Loc.F("Mode: SINGLE PLAYER\nConnection: OFFLINE\nCharacter: {0}", name);
            return;
        }

        // The player currently holding (or about to hold) the controls; otherwise the host.
        string player = gateway.HasAuthority && !string.IsNullOrEmpty(gateway.PlayerName) ? gateway.PlayerName : GameSession.HostDisplayName;
        statusText.text = Loc.F("Server: {0} / Room: {1} / Guests: {2}\nMode: {3}\nPlayer: {4} / Waiting: {5} / Next: {6}",
            Loc.T(gateway.IsConnected ? "CONNECTED" : "DISCONNECTED"), gateway.RoomLabel, gateway.ParticipantCount,
            Loc.ControlState(gateway.ControlState), player, gateway.QueueCount, gateway.QueueSummary);
        // Only the request offered to the host as the runner; while a guest plays they approve (R9).
        remoteButton.interactable = gateway.CanHostApprove;
        reclaimButton.interactable = gateway.HasAuthority;
        if (removeRequestButton != null)
            removeRequestButton.interactable = gateway.IsConnected && gateway.QueueCount > 0;
    }

    // Preserve the existing button OnClick names and Inspector connections.
    public void EnableRemoteMode() => gateway.ApprovePendingRequest();
    public void ReclaimControl() => gateway.ReclaimControl();
    // Optional "Remove" button: takes the front request off the list.
    public void RemoveFrontRequest() => gateway.RemoveFrontRequest();
}
