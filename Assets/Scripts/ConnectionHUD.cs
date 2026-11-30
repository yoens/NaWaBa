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
        GameSession.Mode == GameMode.SinglePlayer;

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
    }

    private TMP_Text remoteLabel, reclaimLabel;

    private void Update()
    {
        if (remoteLabel != null) remoteLabel.text = Loc.T("APPROVE");
        if (reclaimLabel != null) reclaimLabel.text = Loc.T("TAKE BACK");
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
