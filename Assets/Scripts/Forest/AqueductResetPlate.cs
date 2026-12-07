using UnityEngine;

// Blue floor plate next to a water puzzle: landing on it (from a jump) turns the section's pieces back to how
// they started (never needed, but a way back from a muddle).
[RequireComponent(typeof(Collider))]
public class AqueductResetPlate : MonoBehaviour
{
    [SerializeField] private AqueductGrid grid;

    private AqueductStageController stage;

    public void Configure(AqueductGrid target) => grid = target;

    private void Awake()
    {
        GetComponent<Collider>().isTrigger = true;
        stage = FindFirstObjectByType<AqueductStageController>();
    }

    // Landing on it from a jump resets (walking over it does nothing, user request 2026-12-02).
    private readonly LandingPress landing = new LandingPress();

    private void OnTriggerStay(Collider other)
    {
        if (GameSession.IsGamePlayer) return;   // a game player's PC: the host confirms this
        ClimbActorController actor = other.GetComponentInParent<ClimbActorController>();
        if (actor == null || actor.Frozen || grid == null || grid.Frozen) return;
        if (!landing.Stay(actor)) return;
        if (grid.ResetPieces() && stage != null) stage.OnGridReset(grid);
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.GetComponentInParent<ClimbActorController>() != null) landing.Exit();
    }
}
