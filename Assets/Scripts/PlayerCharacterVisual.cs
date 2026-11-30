using UnityEngine;
using UnityEngine.Rendering;

public class PlayerCharacterVisual : MonoBehaviour
{
    [SerializeField] private CharacterDefinition defaultCharacter;
    [SerializeField] private MeshRenderer originalRenderer;

    private GameObject visual;
    private CharacterDefinition shown;

    private void Awake()
    {
        CharacterDefinition character = GameSession.SelectedCharacter;
        if (character == null) character = defaultCharacter;

        if (character == null || character.VisualPrefab == null)
        {
            Debug.LogError("PlayerCharacterVisual: assign a default character and visual prefab.", this);
            enabled = false;
            return;
        }

        if (originalRenderer == null)
            originalRenderer = GetComponent<MeshRenderer>();

        Show(character);

        // Hide the old cube's appearance only; preserve its collider and movement.
        if (originalRenderer != null) originalRenderer.enabled = false;
        GameSession.SelectCharacter(character);
    }

    // The lobby swaps the walking character when another one is picked.
    private void OnEnable() => GameSession.Changed += OnSessionChanged;
    private void OnDisable() => GameSession.Changed -= OnSessionChanged;

    private void OnSessionChanged()
    {
        CharacterDefinition character = GameSession.SelectedCharacter;
        if (character != null && character != shown && character.VisualPrefab != null) Show(character);
    }

    private void Show(CharacterDefinition character)
    {
        if (visual != null)
        {
            visual.SetActive(false);
            Destroy(visual);
        }
        shown = character;
        visual = Instantiate(character.VisualPrefab, transform, false);
        visual.transform.localPosition = Vector3.zero;
        visual.transform.localRotation = Quaternion.identity;

        foreach (Renderer renderer in visual.GetComponentsInChildren<Renderer>(true))
        {
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
    }
}
