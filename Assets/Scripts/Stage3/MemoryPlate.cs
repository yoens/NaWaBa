using UnityEngine;

// A coloured floor button for the stage 3 memory puzzle. Landing on it from a jump counts as one
// press (walking onto it does nothing, 2026-12-02), so the same colour twice = jump on it again.
// The button sticks out of the floor, goes down while stood on and comes back up (PressButton).
// Plates made by an older GatePuzzleBuilder (a flat disc) are raised into a button at start,
// so Stage_Gate does not have to be rebuilt.
// The builder menu makes these; you can move them freely. Index = its colour slot (0..).
[RequireComponent(typeof(Collider))]
public class MemoryPlate : MonoBehaviour
{
    [SerializeField, Min(0)] private int index;
    [SerializeField] private Color color = Color.red;
    [SerializeField] private Renderer top;            // the part that lights up (auto-found)

    private const float RaisedHeight = 0.16f;         // how far the cap sticks out
    private const float PressDepth = 0.12f;

    private GateStageController stage;
    private PressButton button;
    private readonly LandingPress landing = new LandingPress();
    private float lit;

    public bool IsLit => lit > 0f;

    public void ShowLight(bool on)
    {
        lit = on ? float.PositiveInfinity : 0f;
        Paint(on);
    }

    // The cap is down (the host's press), so a game player's PC presses its copy with the click.
    public bool ButtonDown => button != null && button.IsDown;

    // A game player's PC (GateVisualSync): the host's button went down / came up.
    public void ShowPressed(bool down)
    {
        if (button == null) return;
        if (down) button.Press();
        button.SetHeld(down);
    }

    public int Index => index;
    public Color Color => color;

    public void Configure(int plateIndex, Color plateColor, Renderer litPart)
    {
        index = plateIndex;
        color = plateColor;
        top = litPart;
    }

    private void Awake()
    {
        GetComponent<Collider>().isTrigger = true;
        if (top == null) top = GetComponentInChildren<Renderer>();
        stage = FindFirstObjectByType<GateStageController>();
        button = GetComponent<PressButton>();
        if (button == null && top != null) MakeButton();
        Paint(false);
    }

    // Old flat disc -> a raised cap on a dark rim.
    private void MakeButton()
    {
        Transform cap = top.transform;
        Vector3 s = cap.localScale;
        if (s.y < RaisedHeight * 0.5f * 0.75f)
        {
            // Cylinder: height = 2 x scale.y, centred.
            cap.localScale = new Vector3(s.x * 0.9f, RaisedHeight * 0.5f, s.z * 0.9f);
            cap.localPosition = new Vector3(cap.localPosition.x, RaisedHeight * 0.5f + 0.02f, cap.localPosition.z);
            GameObject rim = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(rim.GetComponent<Collider>());
            rim.name = "Rim";
            rim.transform.SetParent(transform, false);
            rim.transform.localPosition = new Vector3(cap.localPosition.x, 0.02f, cap.localPosition.z);
            rim.transform.localScale = new Vector3(s.x * 1.05f, 0.02f, s.z * 1.05f);
            RuntimeMaterials.Paint(rim.GetComponent<Renderer>(), new Color(0.25f, 0.25f, 0.28f));
        }
        button = gameObject.AddComponent<PressButton>();
        button.Configure(cap, PressDepth);
    }

    // Light for a moment (sequence playback or a press).
    public void Flash(float seconds)
    {
        lit = Mathf.Max(lit, seconds);
        Paint(true);
    }

    private void Update()
    {
        if (lit <= 0f) return;
        lit -= Time.deltaTime;
        if (lit <= 0f) Paint(false);
    }

    private void Paint(bool on)
    {
        // Dim when idle, bright when lit (works in builds: URP material from RuntimeMaterials).
        Color c = on ? Color.Lerp(color, Color.white, 0.35f) : color * 0.45f;
        c.a = 1f;
        RuntimeMaterials.Paint(top, c);
    }

    private void OnTriggerStay(Collider other)
    {
        if (GameSession.IsGamePlayer) return;   // a game player's PC: the host confirms this
        ClimbActorController actor = other.GetComponentInParent<ClimbActorController>();
        if (actor == null || stage == null) return;
        if (landing.Stay(actor))
        {
            if (button != null) button.Press();
            stage.OnPlatePressed(this);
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
