using TMPro;
using UnityEngine;

// World text on the lobby ship showing the character being played (above the mirror).
[RequireComponent(typeof(TMP_Text))]
public class LobbyCharacterLabel : MonoBehaviour
{
    private TMP_Text label;

    private void Awake() => label = GetComponent<TMP_Text>();

    private void OnEnable()
    {
        GameSession.Changed += Refresh;
        Refresh();
    }

    private void OnDisable() => GameSession.Changed -= Refresh;

    private void Start() => Refresh();

    private void Refresh()
    {
        if (label == null) return;
        CharacterDefinition c = GameSession.SelectedCharacter;
        label.text = c != null ? c.DisplayName : "";
    }
}
