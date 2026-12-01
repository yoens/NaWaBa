using UnityEngine;

// The treasure chest at the top of the vault's little stairway. Reaching it opens it
// (TreasureChestFx on the same object) and clears the game - the forest region.
[RequireComponent(typeof(Collider))]
public class VaultTreasure : MonoBehaviour
{
    private VaultStageController stage;
    private TreasureChestFx fx;
    private bool opened;

    private void Awake()
    {
        GetComponent<Collider>().isTrigger = true;
        stage = FindFirstObjectByType<VaultStageController>();
        fx = GetComponent<TreasureChestFx>();
    }

    private void OnTriggerStay(Collider other)
    {
        if (GameSession.IsGamePlayer) return;   // a game player's PC: the host confirms this
        if (opened || stage == null) return;
        ClimbActorController actor = other.GetComponentInParent<ClimbActorController>();
        if (actor != null && !actor.Frozen) stage.OnTreasureReached(this);
    }

    public void Open()
    {
        if (opened) return;
        opened = true;
        if (fx != null) fx.Open();
    }
}
