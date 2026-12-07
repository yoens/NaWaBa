using System.Collections.Generic;
using UnityEngine;

// One sealed room of the vault (숲 4 · 보물방), judged when its lever is pulled. Two kinds:
//   Sequence  - picture buttons pressed in order; the slots show what was entered. Once every slot
//               is filled more presses do nothing; the clear (X) button empties the slots
//               (user request 2026-12-02, replaces "a press after the last slot starts again").
//   Selectors - the room's turning things (growth slabs, guardian tablet drums) must each show
//               the right value (answer[i] for selectors[i]).
// On success the door opens and the reveals play (water runs, a flower blooms, a statue slides
// aside, roots pull back). The answer never changes between tries.
// Pictures (symbol ids) are VaultPuzzle.Icon values.
public class VaultPuzzle : MonoBehaviour
{
    public enum Kind { Sequence, Selectors }

    // Pictures used in the vault (world pictures only, no text needed).
    public enum Icon { Wave, Leaf, Sun, Bird, Snake, Monkey, Seed, Sprout, Sapling, Bloom }

    [SerializeField] private Kind kind = Kind.Sequence;
    [SerializeField] private int[] answer = new int[0];
    [SerializeField] private RuinDoor door;
    [SerializeField] private VaultSlot[] slots = new VaultSlot[0];
    [SerializeField] private VaultSelector[] selectors = new VaultSelector[0];
    [SerializeField] private VaultReveal[] reveals = new VaultReveal[0];
    [SerializeField] private string label = "";

    private readonly List<int> entered = new List<int>();

    public Kind Type => kind;
    public bool Solved { get; private set; }
    public string Label => label;
    public RuinDoor Door => door;
    public IReadOnlyList<VaultSelector> Selectors => selectors;
    public IReadOnlyList<VaultReveal> Reveals => reveals;

    public void Configure(Kind type, int[] solution, RuinDoor sealDoor, VaultSlot[] entrySlots, VaultSelector[] turning,
        VaultReveal[] onSolve, string name)
    {
        kind = type; answer = solution; door = sealDoor; slots = entrySlots; selectors = turning; reveals = onSolve; label = name;
    }

    private void Awake() => ResetAll();

    // Sequence rooms: a picture button.
    public void Enter(int symbol)
    {
        if (Solved || kind != Kind.Sequence || entered.Count >= answer.Length) return;
        entered.Add(symbol);
        Refresh();
    }

    public bool IsFull => kind == Kind.Sequence && entered.Count >= answer.Length;

    // Sequence rooms: the clear (X) button. True when something was entered.
    public bool ClearEntry()
    {
        if (Solved || kind != Kind.Sequence || entered.Count == 0) return false;
        entered.Clear();
        Refresh();
        return true;
    }

    public bool IsComplete => kind == Kind.Selectors || entered.Count == answer.Length;

    // True = right: the door opens and the reveals play.
    public bool Confirm()
    {
        if (Solved) return true;
        bool right = true;
        if (kind == Kind.Sequence)
        {
            right = entered.Count == answer.Length;
            for (int i = 0; right && i < answer.Length; i++) right = entered[i] == answer[i];
        }
        else
            for (int i = 0; right && i < answer.Length; i++)
                right = i < selectors.Length && selectors[i] != null && selectors[i].Value == answer[i];
        if (!right) return false;
        Solved = true;
        if (door != null) door.Open();
        foreach (VaultReveal r in reveals) if (r != null) r.Play();
        return true;
    }

    // Back to the start of a try.
    public void ResetAll()
    {
        Solved = false;
        entered.Clear();
        foreach (VaultSelector s in selectors) if (s != null) s.ResetValue();
        foreach (VaultReveal r in reveals) if (r != null) r.ResetState();
        if (door != null) door.Close();
        Refresh();
    }

    public string InputText()
    {
        var parts = new List<string>();
        if (kind == Kind.Sequence) foreach (int e in entered) parts.Add(((Icon)e).ToString());
        else foreach (VaultSelector s in selectors) parts.Add(s != null ? s.Value.ToString() : "?");
        return string.Join(" > ", parts);
    }

    private void Refresh()
    {
        for (int i = 0; i < slots.Length; i++)
            if (slots[i] != null) slots[i].Show(i < entered.Count ? entered[i] : -1);
    }
}
