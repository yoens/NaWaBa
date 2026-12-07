using UnityEngine;

// Anything that hurts in stage 4 (axe blade, saw, raised spikes, arrow): touching its
// trigger sends the player back to the last checkpoint.
[RequireComponent(typeof(Collider))]
public class TrapHazard : MonoBehaviour
{
    // Turned off by traps while they are harmless (spikes down).
    public bool Armed { get; set; } = true;

    private ITrapStage stage;

    private void Awake()
    {
        GetComponent<Collider>().isTrigger = true;
        // The stage of this scene that takes trap hits (the keep, the city games).
        foreach (MonoBehaviour candidate in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (candidate is ITrapStage trapStage && candidate.gameObject.scene == gameObject.scene) { stage = trapStage; break; }
    }

    private void OnTriggerEnter(Collider other) => Touch(other);
    private void OnTriggerStay(Collider other) => Touch(other);

    private void Touch(Collider other)
    {
        if (!Armed || stage == null || (MonoBehaviour)stage == null) return;
        ClimbActorController actor = other.GetComponentInParent<ClimbActorController>();
        if (actor == null || actor.Frozen || RunnerContact.HostIgnores(actor)) return;
        if (RunnerContact.Report("trap", this)) return;   // a game player's PC: the host decides
        stage.OnTrapHit(this);
    }

    // The runner's PC reported touching this trap: a hit if it is dangerous here too.
    public void HitFromRunner()
    {
        if (Armed && stage != null && ((MonoBehaviour)stage).isActiveAndEnabled) stage.OnTrapHit(this);
    }
}

// A stage whose scene has TrapHazards (KeepStageController, the city games): it decides what a
// hit does. A runner's reported contact ("trap") arrives through HitFromRunner too.
public interface ITrapStage
{
    void OnTrapHit(TrapHazard hazard);
}
