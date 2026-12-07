using UnityEngine;

// Floor plate in a MirrorRoom: landing on it (from a jump) puts the room's mirrors back where they started
// (a way out when a mirror is pushed into a corner).
[RequireComponent(typeof(Collider))]
public class MirrorResetPlate : MonoBehaviour
{
    private MirrorRoom room;
    private MirrorStageController stage;

    private void Awake()
    {
        GetComponent<Collider>().isTrigger = true;
        room = GetComponentInParent<MirrorRoom>();
        stage = FindFirstObjectByType<MirrorStageController>();
    }

    // Landing on it from a jump resets (walking over it does nothing, user request 2026-12-02).
    private readonly LandingPress landing = new LandingPress();

    private void OnTriggerStay(Collider other)
    {
        if (GameSession.IsGamePlayer) return;   // a game player's PC: the host confirms this
        ClimbActorController actor = other.GetComponentInParent<ClimbActorController>();
        if (actor == null || actor.Frozen || room == null) return;
        if (!landing.Stay(actor)) return;
        if (room.ResetPieces() && stage != null) stage.OnRoomReset(room);
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.GetComponentInParent<ClimbActorController>() != null) landing.Exit();
    }
}
