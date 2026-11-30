using UnityEngine;

// Legacy (protocol 8): the per-stage video sender. Since protocol 9 the session's
// NaWaBaRoomVideoHub (on the MultiplayerHostSession object) sends the video to every guest and
// keeps it through stage changes, so this component does nothing. The stage scenes still contain
// it; it can be removed from each scene (or left - it is harmless). The field keeps the scenes'
// serialized reference valid.
public sealed class NaWaBaRoomVideoSender : MonoBehaviour
{
#pragma warning disable 0414
    [SerializeField] private RemoteInputGateway gateway = null;
#pragma warning restore 0414
}
