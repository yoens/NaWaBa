using UnityEngine;

// Something in the vault that turns one step each time its floor button is stepped on:
//   · a growth slab (4 pictures on its sides; the one facing the player is its value),
//   · a guardian tablet drum (3 emblems around it),
//   · a shadow statue (turns 90°; its shadow on the wall is one of four shapes). A shadow
//     statue has a match value: turned to it, the shadow fits the outline carved in the wall,
//     its lamp lights and the hidden emblem shows; turned on again, both go out (2026-12-08).
// The rotor is turned around its local Y by value x (360 / count) degrees.
public class VaultSelector : MonoBehaviour
{
    [SerializeField] private Transform rotor;
    [SerializeField, Range(2, 8)] private int count = 4;
    [SerializeField] private int startValue;
    [Tooltip("Shadow statue: the value whose shadow fits the outline (-1 = none).")]
    [SerializeField] private int matchValue = -1;
    [Tooltip("Shadow statue: one shadow group per value (only the current one shows).")]
    [SerializeField] private GameObject[] shadows = new GameObject[0];
    [Tooltip("Shadow statue: shown when found (the hidden emblem).")]
    [SerializeField] private VaultReveal[] revealOnMatch = new VaultReveal[0];
    [SerializeField] private Light lamp;
    [SerializeField] private float lampOn = 3f, lampOff = 0.3f;
    [SerializeField, Min(0.05f)] private float turnTime = 0.3f;

    private int value;
    private float shown;     // in steps, counting up

    public int Value => value;
    public bool Discovered { get; private set; }
    public bool Frozen { get; set; }

    public void Configure(Transform rotorPart, int steps, int start, int match, GameObject[] shadowGroups,
        VaultReveal[] reveals, Light statueLamp)
    {
        rotor = rotorPart; count = steps; startValue = start; matchValue = match;
        shadows = shadowGroups; revealOnMatch = reveals; lamp = statueLamp;
    }

    private void Awake() => ResetValue();

    public void Turn()
    {
        value = (value + 1) % count;
        NaWaBaAudio.PlayAt(NaWaBaSfx.Rotate, transform.position);
        ShowShadow();
        if (matchValue < 0) return;
        if (value == matchValue && !Discovered)
        {
            Discovered = true;
            NaWaBaAudio.Play(NaWaBaSfx.Discover);
            foreach (VaultReveal r in revealOnMatch) if (r != null) r.Play();
            if (lamp != null) lamp.intensity = lampOn;
        }
        else if (value != matchValue && Discovered)
        {
            // Turned off the outline again: the lamp goes out and the emblem hides (user request
            // 2026-12-08, replaces "stays found for this try").
            Discovered = false;
            foreach (VaultReveal r in revealOnMatch) if (r != null) r.ResetState();
            if (lamp != null) lamp.intensity = lampOff;
        }
    }

    // Back to how it was at the start of a try.
    public void ResetValue()
    {
        value = ((startValue % count) + count) % count;
        shown = value;
        Discovered = false;
        foreach (VaultReveal r in revealOnMatch) if (r != null) r.ResetState();
        if (lamp != null) lamp.intensity = lampOff;
        ShowShadow();
        Apply();
    }

    public void ShowSelection(int selected, bool discovered)
    {
        value = selected;
        Discovered = discovered;
        ShowShadow();
        if (lamp != null) lamp.intensity = discovered ? lampOn : lampOff;
    }

    private void ShowShadow()
    {
        for (int i = 0; i < shadows.Length; i++)
            if (shadows[i] != null) shadows[i].SetActive(i == value);
    }

    private void Update()
    {
        if (Frozen) return;
        float target = value;
        while (target < shown - 0.001f) target += count;
        shown = Mathf.MoveTowards(shown, target, Time.deltaTime / turnTime);
        if (shown >= count) shown -= count;
        Apply();
    }

    private void Apply()
    {
        if (rotor != null) rotor.localRotation = Quaternion.Euler(0f, shown * 360f / count, 0f);
    }
}
