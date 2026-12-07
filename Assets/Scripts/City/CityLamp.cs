using UnityEngine;

// A lamp a city stage switches on and off (a street lamp left lit where the player already went,
// a lit elevator button). The bulb is a renderer painted lit / dark; the light is optional.
public class CityLamp : MonoBehaviour
{
    [SerializeField] private Renderer bulb;
    [SerializeField] private Light glow;
    [SerializeField] private Color litColor = new Color(1f, 0.85f, 0.45f);
    [SerializeField] private Color darkColor = new Color(0.18f, 0.18f, 0.2f);
    [SerializeField] private bool startLit;

    private bool lit;
    private bool applied;

    public bool Lit => lit;

    public void Configure(Renderer bulbRenderer, Light light, Color on, Color off, bool lightAtStart)
    {
        bulb = bulbRenderer;
        glow = light;
        litColor = on;
        darkColor = off;
        startLit = lightAtStart;
    }

    private void Awake()
    {
        if (!applied) SetLit(startLit);
    }

    public void SetLit(bool on)
    {
        if (applied && on == lit) return;
        applied = true;
        lit = on;
        if (bulb != null) RuntimeMaterials.Paint(bulb, on ? litColor : darkColor);
        if (glow != null) glow.enabled = on;
    }
}
