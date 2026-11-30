using UnityEngine;
using UnityEngine.InputSystem;

// The host's approval notice (NAWABA_SPEC_v9 R6): when the server offers a request to the host as
// the runner, a small card in the bottom-right corner shows "<name> wants to play · 9s · [Y]
// Approve". It never takes input or the camera: Y (not used by play or the intro skip) approves,
// the game goes on otherwise, and the card disappears when the offer expires or is cleared.
// On the session object (MultiplayerHostSession), so it works in every scene.
[DisallowMultipleComponent]
public sealed class ApprovalToast : MonoBehaviour
{
    private RemoteInputGateway gateway;

    private void Awake() => gateway = GetComponent<RemoteInputGateway>();

    private bool Showing => gateway != null && gateway.isActiveAndEnabled && gateway.HasHostOffer &&
                            gateway.HostOfferSecondsLeft > 0f;

    private void Update()
    {
        if (!Showing || NaWaBaSettings.IsOpen) return;
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.yKey.wasPressedThisFrame && gateway.CanHostApprove)
            gateway.ApprovePendingRequest();
    }

    private void OnGUI()
    {
        if (!Showing) return;
        NaWaBaGUI.Begin();
        const float width = 460f, height = 74f, margin = 18f;
        var rect = new Rect(NaWaBaGUI.W - width - margin, NaWaBaGUI.H - height - margin, width, height);
        bool ready = gateway.CanHostApprove;
        NaWaBaGUI.Panel(rect, ready ? UITone.Accent : UITone.Panel);
        int seconds = Mathf.CeilToInt(gateway.HostOfferSecondsLeft);
        string text = Loc.F("{0} wants to play · {1}s · [Y] Approve", gateway.OfferedNickname, seconds);
        NaWaBaGUI.Label(new Rect(rect.x + 16f, rect.y + 6f, rect.width - 32f, rect.height - 20f), text, 22,
            ready ? new Color(0.12f, 0.1f, 0.05f) : Color.white);
        // Time left as a thin bar along the bottom.
        float share = Mathf.Clamp01(gateway.HostOfferSecondsLeft / 10f);
        NaWaBaGUI.Fill(new Rect(rect.x + 14f, rect.yMax - 14f, (rect.width - 28f) * share, 5f),
            new Color(1f, 1f, 1f, 0.75f));
    }
}
