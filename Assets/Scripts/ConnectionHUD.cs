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

    private void Update()
    {
        if (remoteLabel != null) remoteLabel.text = Loc.T("APPROVE");
        if (reclaimLabel != null) reclaimLabel.text = Loc.T("TAKE BACK");
        if (settingsLabel != null) settingsLabel.text = Loc.T("SETTINGS");
        if (IsSinglePlayer)
        {
            CharacterDefinition character = GameSession.SelectedCharacter;
            string name = character != null ? character.DisplayName : "-";
            statusText.text = Loc.F("Mode: SINGLE PLAYER\nConnection: OFFLINE\nCharacter: {0}", name);
            return;
        }

        // The player currently holding (or about to hold) the controls; otherwise the host.
        string player = gateway.HasAuthority && !string.IsNullOrEmpty(gateway.PlayerName) ? gateway.PlayerName : Loc.T("HOST");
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
