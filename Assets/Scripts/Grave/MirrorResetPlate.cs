using UnityEngine;
using TMPro;

// Floor plate in a MirrorRoom: landing on it (from a jump) puts the room's mirrors back where they started
// (a way out when a mirror is pushed into a corner).
[RequireComponent(typeof(Collider))]
public class MirrorResetPlate : MonoBehaviour
{
    private MirrorRoom room;
    private MirrorStageController stage;

    private PressButton button;
    internal bool Pressed => landing.Held;
    internal void ShowPressed(bool down) { if (button != null) button.SetHeld(down); }

    private void Awake()
    {
        GetComponent<Collider>().isTrigger = true;
        room = GetComponentInParent<MirrorRoom>();
        stage = FindFirstObjectByType<MirrorStageController>();
        // Older saved rooms include a beacon behind the switch.
        transform.Find("Post")?.gameObject.SetActive(false);
        transform.Find("Knob")?.gameObject.SetActive(false);
        Transform disc = transform.Find("Plate");
        Transform rim = transform.Find("Rim");
        if (disc == null || rim == null) return;
        const float footprint = 0.8f;
        Vector3 buttonScale = new Vector3(footprint, 1f, footprint);
        if (TryGetComponent(out BoxCollider trigger))
            trigger.size = Vector3.Scale(trigger.size, buttonScale);
        Material tracer = rim.GetComponent<Renderer>().sharedMaterial;
        RuntimeMaterials.Paint(rim.GetComponent<Renderer>(), new Color(0.38f, 0.31f, 0.22f));
        rim.localScale = Vector3.Scale(rim.localScale, new Vector3(footprint, 1.5f, footprint));
        rim.localPosition += Vector3.up * 0.015f;
        Transform cap = new GameObject("Reset key").transform;
        cap.SetParent(transform, false);
        cap.localPosition = Vector3.up * 0.08f;
        disc.SetParent(cap, true);
        cap.localScale = buttonScale;
        disc.localPosition += Vector3.up * 0.08f;
        disc.localScale = Vector3.Scale(disc.localScale, new Vector3(1f, 2f, 1f));
        Transform dial = new GameObject("Reset engraving").transform;
        dial.SetParent(cap, false);
        dial.localPosition = disc.localPosition + Vector3.up * (disc.localScale.y + 0.006f);
        dial.localRotation = Quaternion.Euler(90f, 0, 0);
        for (int i = 0; i < 4; i++)
            MirrorEngraving.Arc(dial, "Edge inlay", tracer, 0.035f, 0.7f, 90f * i + 5f, 90f * i + 80f);
        var label = new GameObject("RESET").AddComponent<TextMeshPro>();
        label.transform.SetParent(dial, false);
        label.rectTransform.sizeDelta = new Vector2(8f, 2f);
        label.text = "RESET";
        label.alignment = TextAlignmentOptions.Center;
        label.fontStyle = FontStyles.Bold;
        label.fontSize = 4f;
        label.color = Color.white;
        label.ForceMeshUpdate();
        float width = label.textBounds.size.x;
        if (width > 0f) label.transform.localScale = Vector3.one * (1.1f / width);
        button = gameObject.AddComponent<PressButton>();
        button.Configure(cap, 0.12f, disc.GetComponent<MeshFilter>());
    }

    // Landing on it from a jump resets (walking over it does nothing, user request 2026-12-02).
    private readonly LandingPress landing = new LandingPress();

    private void OnTriggerStay(Collider other)
    {
        if (GameSession.IsGamePlayer) return;   // a game player's PC: the host confirms this
        ClimbActorController actor = other.GetComponentInParent<ClimbActorController>();
        if (actor == null || actor.Frozen || room == null) return;
        bool pressed = landing.Stay(actor, button);
        ShowPressed(landing.Held);
        if (!pressed) return;
        if (room.ResetPieces() && stage != null) stage.OnRoomReset(room);
    }

    private void OnTriggerExit(Collider other)
    {
        if (GameSession.IsGamePlayer) return;
        if (other.GetComponentInParent<ClimbActorController>() == null) return;
        landing.Exit();
        ShowPressed(false);
    }
}
