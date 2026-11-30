using UnityEngine;

// Behind the great stone door of the ruin: walking in clears the water channel game.
[RequireComponent(typeof(Collider))]
public class AqueductExit : MonoBehaviour
{
    private AqueductStageController stage;

    private void Awake()
    {
        GetComponent<Collider>().isTrigger = true;
        stage = FindFirstObjectByType<AqueductStageController>();
    }

    private void OnTriggerStay(Collider other)
    {
        ClimbActorController actor = other.GetComponentInParent<ClimbActorController>();
        if (actor != null && !actor.Frozen && stage != null) stage.OnExitReached();
    }
}
