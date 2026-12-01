using TMPro;
using UnityEngine;

// Hide the mirror name label in previously built lobby scenes.
[RequireComponent(typeof(TMP_Text))]
public class LobbyCharacterLabel : MonoBehaviour
{
    private void Awake() => GetComponent<TMP_Text>().enabled = false;
}
