using UnityEngine;
using UnityEngine.Rendering;

public class PlayerCharacterVisual : MonoBehaviour
{
    [SerializeField] private CharacterDefinition defaultCharacter;
    [SerializeField] private MeshRenderer originalRenderer;

    private GameObject visual;
    private CharacterDefinition shown;
    private CharacterDefinition overrideCharacter;

    // The model on this character now (a game player's own pick while they play on the host).
    public CharacterDefinition Shown => shown;

    // Host: while a game player has the turn their chosen character plays here (and in the web
    // video); null = back to this PC's own pick.
    public void ShowOverride(CharacterDefinition character)
    {
        if (character != null && character.VisualPrefab == null) character = null;
        overrideCharacter = character;
        CharacterDefinition wanted = character != null ? character : GameSession.SelectedCharacter;
        if (wanted != null && wanted != shown && wanted.VisualPrefab != null) Show(wanted);
    }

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
        if (overrideCharacter != null) return;
        CharacterDefinition character = GameSession.SelectedCharacter;
        if (character != null && character != shown && character.VisualPrefab != null) Show(character);
    }

    private void Show(CharacterDefinition character)
    {
        // A first-person stage keeps the body as a shadow only (crypt): the new model does too.
        bool shadowOnly = false;
        if (visual != null)
            foreach (Renderer r in visual.GetComponentsInChildren<Renderer>(true))
                if (r.shadowCastingMode == ShadowCastingMode.ShadowsOnly) { shadowOnly = true; break; }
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
            renderer.shadowCastingMode = shadowOnly ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
    }
}
