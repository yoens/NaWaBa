using System.Collections.Generic;
using UnityEngine;

// The control line at the bottom goes faint once the player has done what it says (user request
// 2026-12-29). Every line is learned on its own; a new player (handoff) sees all of them again.
public sealed class ControlHintFade
{
    private const float Wait = 1f, Seconds = 0.8f;   // after the success, then the fade itself

    private readonly Dictionary<string, float> learned = new Dictionary<string, float>();

    public void Learn(string line)
    {
        if (!string.IsNullOrEmpty(line) && !learned.ContainsKey(line)) learned[line] = Time.time;
    }

    public void Forget() => learned.Clear();

    // 0 = as usual .. 1 = faint.
    public float Faint(string line) =>
        !string.IsNullOrEmpty(line) && learned.TryGetValue(line, out float at)
            ? Mathf.Clamp01((Time.time - at - Wait) / Seconds) : 0f;
}
