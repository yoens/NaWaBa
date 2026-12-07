using UnityEngine;

// A floor button on the lobby ship's deck (made by "NaWaBa/로비 하늘 배 만들기"). Jumping onto it:
//   PreviousCharacter / NextCharacter - the character selector picks the next look (the player
//                                       walking on the deck changes at once),
//   Difficulty                        - picks the difficulty named in "value" (Easy, Normal, Hard),
//   Start                             - sets sail: same as the lobby's START button (it checks the
//                                       same conditions, e.g. a connected room in multiplayer),
//   MainMenu                          - back to the main menu (the lobby's BACK button),
//   Chime                             - a preview of stage 3's lamp buttons: lights up and plays its
//                                       note (value = colour slot).
// Pressed by landing on it from a jump (walking onto it does nothing, user request 2026-12-02);
// after a press it stays down while stood on (PressButton on the same object).
[RequireComponent(typeof(Collider))]
public class LobbyStation : MonoBehaviour
{
    public enum Kind { PreviousCharacter, NextCharacter, Difficulty, Start, Chime, MainMenu }

    [SerializeField] private Kind kind;
    [SerializeField] private string value = "";
    [SerializeField] private Renderer glow;
    [SerializeField] private Color color = Color.white;

    private PressButton button;
    private readonly LandingPress landing = new LandingPress();
    private float flash;

    public void Configure(Kind stationKind, string stationValue, Renderer glowRenderer, Color glowColor)
    {
        kind = stationKind;
        value = stationValue ?? "";
        glow = glowRenderer;
        color = glowColor;
    }

    private void Awake()
    {
        GetComponent<Collider>().isTrigger = true;
        button = GetComponent<PressButton>();
        Paint();
    }

    private bool Selected =>
        kind == Kind.Difficulty && GameSession.Difficulty != null &&
        string.Equals(GameSession.Difficulty.name, value, System.StringComparison.OrdinalIgnoreCase);

    private void Update()
    {
        if (flash > 0f) flash -= Time.deltaTime;
        Paint();
    }

    private void Paint()
    {
        if (glow == null) return;
        bool lit = flash > 0f || Selected;
        Color c = lit ? Color.Lerp(color, Color.white, 0.35f) : color * 0.5f;
        c.a = 1f;
        RuntimeMaterials.Paint(glow, c);
    }

    private void OnTriggerStay(Collider other)
    {
        ClimbActorController actor = other.GetComponentInParent<ClimbActorController>();
        if (actor == null) return;
        if (landing.Stay(actor))
        {
            if (button != null) button.Press();
            Activate();
        }
        if (button != null) button.SetHeld(landing.Held);
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.GetComponentInParent<ClimbActorController>() == null) return;
        landing.Exit();
        if (button != null) button.SetHeld(false);
    }

    private void Activate()
    {
        // A game player's PC: the host picks difficulty and starts; leaving and the character are theirs.
        if (GameSession.IsGamePlayer && (kind == Kind.Difficulty || kind == Kind.Start)) return;
        flash = 0.4f;
        if (kind == Kind.PreviousCharacter || kind == Kind.NextCharacter || kind == Kind.Difficulty)
            NaWaBaAudio.Play(NaWaBaSfx.Select);
        else if (kind == Kind.Start || kind == Kind.MainMenu)
            NaWaBaAudio.Play(NaWaBaSfx.UiClick);
        switch (kind)
        {
            case Kind.PreviousCharacter:
            case Kind.NextCharacter:
                LobbyCharacterSelector selector = FindFirstObjectByType<LobbyCharacterSelector>();
                if (selector == null) break;
                if (kind == Kind.NextCharacter) selector.SelectNext();
                else selector.SelectPrevious();
                break;
            case Kind.Difficulty:
                NaWaBaDifficulty d = Resources.Load<NaWaBaDifficulty>(NaWaBaDifficulty.ResourceFolder + "/" + value);
                if (d != null) GameSession.SelectDifficulty(d);
                break;
            case Kind.Start:
                LobbyController lobby = FindFirstObjectByType<LobbyController>();
                if (lobby != null) lobby.StartStage();
                break;
            case Kind.MainMenu:
                LobbyController back = FindFirstObjectByType<LobbyController>();
                if (back != null) back.BackToMainMenu();
                break;
            case Kind.Chime:
                int.TryParse(value, out int slot);
                NaWaBaAudio.PlayTone(slot);
                flash = 0.6f;
                break;
        }
    }
}
