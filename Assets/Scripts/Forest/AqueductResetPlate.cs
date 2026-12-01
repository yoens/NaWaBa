using UnityEngine;

// Blue floor plate next to a water puzzle: stepping on it turns the section's pieces back to how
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

    private void OnTriggerEnter(Collider other)
    {
        if (GameSession.IsGamePlayer) return;   // a game player's PC: the host confirms this
        ClimbActorController actor = other.GetComponentInParent<ClimbActorController>();
        if (actor == null || actor.Frozen || grid == null || grid.Frozen) return;
        if (grid.ResetPieces() && stage != null) stage.OnGridReset(grid);
    }
}
