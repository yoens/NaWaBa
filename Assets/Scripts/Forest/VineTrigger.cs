using UnityEngine;

// Trigger area in the vine canyon: Reveal = the last landing (the camera shows the closed stone
// door and the still water wheels once), Goal = the safe courtyard at the ruin entrance (clear).
[RequireComponent(typeof(Collider))]
public class VineTrigger : MonoBehaviour
{
    public enum Kind { Reveal, Goal }

    [SerializeField] private Kind kind = Kind.Goal;
    [Tooltip("Reveal only: where the camera looks (the stone door).")]
    [SerializeField] private Transform lookAt;
    [Tooltip("Reveal only: where the camera goes.")]
    [SerializeField] private Transform viewFrom;

    private VineStageController stage;

    public Kind Type => kind;
    public Transform LookAt => lookAt;
    public Transform ViewFrom => viewFrom;

    public void Configure(Kind value, Transform look, Transform from)
    {
        kind = value;
        lookAt = look;
        viewFrom = from;
    }

    private void Awake()
    {
        GetComponent<Collider>().isTrigger = true;
        stage = FindFirstObjectByType<VineStageController>();
    }

    private void OnTriggerStay(Collider other)
    {
        if (GameSession.IsGamePlayer) return;   // a game player's PC: the host confirms this
        if (stage == null) return;
        ClimbActorController actor = other.GetComponentInParent<ClimbActorController>();
        if (actor != null && !actor.Frozen && actor.IsGrounded) stage.OnTrigger(this);
    }
}
