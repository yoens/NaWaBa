using UnityEngine;

// Checkpoint on a platform of the vine canyon. Standing on it (on the ground) makes it the
// respawn point for falls, when its order is higher than the last one. The orb turns green.
[RequireComponent(typeof(Collider))]
public class VineCheckpoint : MonoBehaviour
{
    [SerializeField, Min(1)] private int order = 1;
    [SerializeField] private Renderer orb;

    private VineStageController stage;
    private bool reached;

    public int Order => order;
    public Vector3 RespawnPosition => transform.position;

    public void Configure(int value, Renderer orbRenderer)
    {
        order = Mathf.Max(1, value);
        orb = orbRenderer;
    }

    private void Awake()
    {
        GetComponent<Collider>().isTrigger = true;
        stage = FindFirstObjectByType<VineStageController>();
        MarkReached(false);
    }

    public void MarkReached(bool value)
    {
        reached = value;
        if (orb != null) RuntimeMaterials.Paint(orb, value ? new Color(0.3f, 1f, 0.45f) : new Color(0.55f, 0.75f, 1f));
    }

    private void OnTriggerStay(Collider other)
    {
        if (GameSession.IsGamePlayer) return;   // a game player's PC: the host confirms this
        if (reached || stage == null) return;
        ClimbActorController actor = other.GetComponentInParent<ClimbActorController>();
        if (actor != null && actor.IsGrounded && !actor.Frozen && stage.ReachCheckpoint(this)) MarkReached(true);
    }
}
