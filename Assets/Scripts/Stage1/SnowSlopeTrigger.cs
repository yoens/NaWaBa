using UnityEngine;

// Relays trigger hits from snowballs and the summit area to the SnowSlope.
public class SnowSlopeTrigger : MonoBehaviour
{
    public enum Kind { Snowball, Summit }

    [SerializeField] private SnowSlope slope;
    [SerializeField] private Kind kind;

    public Kind TriggerKind => kind;

    public void Init(SnowSlope owner, Kind triggerKind)
    {
        slope = owner;
        kind = triggerKind;
    }

    private void OnTriggerEnter(Collider other) => Relay(other);
    private void OnTriggerStay(Collider other) { if (kind == Kind.Summit) Relay(other); }

    private void Relay(Collider other)
    {
        if (slope == null) return;
        ClimbActorController actor = other.GetComponentInParent<ClimbActorController>();
        if (actor == null || actor.Frozen) return;
        if (kind == Kind.Snowball)
        {
            // A snowball hit is seen on the runner's PC and confirmed by the host.
            if (RunnerContact.HostIgnores(actor)) return;
            if (RunnerContact.Report("snowball", slope)) return;
        }
        else if (GameSession.IsGamePlayer) return;   // the summit: the host confirms it
        slope.OnTrigger(kind, actor);
    }
}
