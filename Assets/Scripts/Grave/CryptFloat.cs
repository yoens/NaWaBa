using UnityEngine;

// The ghosts that hovered in the crypt's drops, in front of the falling runner. Taken out (user
// request 2026-12-29): the builder no longer places them, and scenes that still have them hide them.
public class CryptFloat : MonoBehaviour
{
    private void Awake() => gameObject.SetActive(false);
}
