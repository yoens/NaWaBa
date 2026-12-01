using UnityEngine;

// A floor button in the vault (it goes down and comes back up: PressButton on the same object).
// Either it turns a VaultSelector one step (growth slab, shadow statue, tablet drum) or, in a
// sequence room, enters its picture (symbol) into the room's seal. Stepping on it presses it;
// landing on it again after a jump presses again.
[RequireComponent(typeof(Collider))]
public class VaultSwitch : MonoBehaviour
{
    [SerializeField] private VaultPuzzle puzzle;
    [SerializeField] private VaultSelector selector;
    [SerializeField] private int symbol = -1;
    [Tooltip("Glows for a moment when pressed.")]
    [SerializeField] private Renderer glow;
    [SerializeField] private Color baseColor = new Color(0.55f, 0.5f, 0.42f);

    private VaultStageController stage;
    private PressButton button;
    private bool groundedInside;
    private float flash;

    public VaultPuzzle Puzzle => puzzle;
    public VaultSelector Selector => selector;
    public int Symbol => symbol;

    public void Configure(VaultPuzzle owner, VaultSelector turns, int picture, Renderer glowRenderer, Color color)
    {
        puzzle = owner;
        selector = turns;
        symbol = picture;
        glow = glowRenderer;
        baseColor = color;
    }

    private void Awake()
    {
        GetComponent<Collider>().isTrigger = true;
        stage = FindFirstObjectByType<VaultStageController>();
        button = GetComponent<PressButton>();
    }

    public bool IsFlashing => flash > 0f;

    public void ShowFlash(bool on) => flash = on ? float.PositiveInfinity : 0f;

    public void Flash() => flash = 0.35f;

    private void Update()
    {
        if (glow == null) return;
        if (flash > 0f) flash -= Time.deltaTime;
        RuntimeMaterials.Paint(glow, flash > 0f ? Color.Lerp(baseColor, Color.white, 0.5f) : baseColor);
    }

    private void OnTriggerStay(Collider other)
    {
        if (GameSession.IsGamePlayer) return;   // a game player's PC: the host confirms this
        ClimbActorController actor = other.GetComponentInParent<ClimbActorController>();
        if (actor == null) return;
        bool grounded = actor.IsGrounded && !actor.Frozen;
        if (grounded && !groundedInside)
        {
            if (button != null) button.Press();
            if (stage != null) stage.OnSwitchPressed(this);
        }
        groundedInside = grounded;
        if (button != null) button.SetHeld(grounded);
    }

    private void OnTriggerExit(Collider other)
    {
        if (GameSession.IsGamePlayer) return;   // a game player's PC: the host confirms this
        if (other.GetComponentInParent<ClimbActorController>() == null) return;
        groundedInside = false;
        if (button != null) button.SetHeld(false);
    }
}
