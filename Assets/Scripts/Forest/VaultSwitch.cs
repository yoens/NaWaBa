using UnityEngine;

// A floor button in the vault (it goes down and comes back up: PressButton on the same object).
// Either it turns a VaultSelector one step (growth slab, shadow statue, tablet drum) or, in a
// sequence room, enters its picture (symbol) into the room's seal, or (symbol ClearSymbol) clears
// what was entered there. Landing on it from a jump presses it (walking onto it does nothing,
// user request 2026-12-02); each landing presses again.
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
    private readonly LandingPress landing = new LandingPress();
    private float flash;

    // The symbol of the clear (X) button of a sequence room.
    public const int ClearSymbol = -2;

    public VaultPuzzle Puzzle => puzzle;
    public bool Clears => selector == null && symbol == ClearSymbol;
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
        Transform mark = transform.Find("Mark");
        if (mark != null && button != null && button.Cap != null) mark.SetParent(button.Cap, true);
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
        if (landing.Stay(actor, button))
        {
            if (button != null) button.Press();
            if (stage != null) stage.OnSwitchPressed(this);
        }
        if (button != null) button.SetHeld(landing.Held);
    }

    private void OnTriggerExit(Collider other)
    {
        if (GameSession.IsGamePlayer) return;   // a game player's PC: the host confirms this
        if (other.GetComponentInParent<ClimbActorController>() == null) return;
        landing.Exit();
        if (button != null) button.SetHeld(false);
    }
}
