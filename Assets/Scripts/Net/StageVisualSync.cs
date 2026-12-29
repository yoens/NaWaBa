using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// What a stage shows besides positions (lamps lit, light beams, water, pictures …): the host's
// stage writes it as one short text; game players' PCs (where the stage rules are off) show it.
// One IStageVisualSync per kind of stage, made from a factory when the scene is first asked for:
//   StageVisualSync.Factories.Add(scene => FindFirst<GateStageController>() != null ? new GateVisualSync() : null);
// The text goes in the world message (GameWorldState.visual) when it changes and about once a
// second; Apply must accept the same text again and texts from older / partial states.
public interface IStageVisualSync
{
    string Capture();            // host: the stage's current look, short (well under 4 KB)
    void Apply(string state);    // game player's PC: show it
}

// A stage whose HUD (drawn by its controller's OnGUI) must also show on game players' PCs, where
// the controller is off: Apply puts the host's values in, DrawClientHud draws the same HUD.
public interface IClientHud
{
    void DrawClientHud();
    // true: DrawClientHud draws the stage's whole HUD (the host's relayed hint / banner lines
    // would show twice); false: it only adds to them (e.g. a marker over the goal).
    bool ReplacesRelayedHud { get; }
}

// A stage where the runner's own press is heard at once on their PC (StageSound.Predict).
public interface ILocalPress
{
    void OnLocalJump();
    void OnLocalInteract();
}

public static class StageVisualSync
{
    // Game player's PC during its turn: a jump (or E) was just pressed here.
    public static void LocalPress(bool jump)
    {
        if (!(Current is ILocalPress stage)) return;
        try { if (jump) stage.OnLocalJump(); else stage.OnLocalInteract(); }
        catch (Exception error) { Debug.LogException(error); }
    }

    // The current stage draws its whole HUD itself on game players' PCs.
    public static bool ClientHudReplacesRelayed => Current is IClientHud hud && hud.ReplacesRelayedHud;

    // Game player's PC, from OnGUI.
    public static void DrawClientHud()
    {
        if (Current is IClientHud hud)
        {
            try { hud.DrawClientHud(); }
            catch (Exception error) { Debug.LogException(error); }
        }
    }

    // Add a factory per stage kind (returns null when the scene is not that stage).
    public static readonly List<Func<Scene, IStageVisualSync>> Factories = new List<Func<Scene, IStageVisualSync>>();

    private static IStageVisualSync current;
    private static int builtFor = -1;
    private static string lastSent = "";
    private static float lastSentAt = -10f;
    private const int MaxLength = 4000;

    private static IStageVisualSync Current
    {
        get
        {
            Scene scene = SceneManager.GetActiveScene();
            if (builtFor == scene.handle) return current;
            builtFor = scene.handle;
            current = null;
            lastSent = "";
            lastSentAt = -10f;
            foreach (Func<Scene, IStageVisualSync> factory in Factories)
            {
                try { current = factory(scene); }
                catch (Exception error) { Debug.LogException(error); current = null; }
                if (current != null) break;
            }
            return current;
        }
    }

    // Host: the text to send now, or null (unchanged and sent less than a second ago).
    public static string CaptureIfChanged()
    {
        IStageVisualSync sync = Current;
        if (sync == null) return null;
        string state;
        try { state = sync.Capture() ?? ""; }
        catch (Exception error) { Debug.LogException(error); return null; }
        if (state.Length > MaxLength)
        {
            Debug.LogWarning($"[NaWaBa Game] stage look too long ({state.Length}); not sent");
            return null;
        }
        if (state == lastSent && Time.unscaledTime - lastSentAt < 1f) return null;
        lastSent = state;
        lastSentAt = Time.unscaledTime;
        return state;
    }

    // Game player's PC.
    public static void Apply(string state)
    {
        if (state == null) return;
        IStageVisualSync sync = Current;
        if (sync == null) return;
        try { sync.Apply(state); }
        catch (Exception error) { Debug.LogException(error); }
    }

    // The status line of the stage HUD ("StageStatusText"), so players read what the host reads.
    private static TMPro.TMP_Text statusText;
    private static int statusFor = -1;

    public static TMPro.TMP_Text StatusText
    {
        get
        {
            Scene scene = SceneManager.GetActiveScene();
            if (statusFor == scene.handle) return statusText;
            statusFor = scene.handle;
            statusText = null;
            foreach (TMPro.TMP_Text text in UnityEngine.Object.FindObjectsByType<TMPro.TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (text.gameObject.scene == scene && text.name == "StageStatusText") { statusText = text; break; }
            return statusText;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        current = null;
        builtFor = -1;
        lastSent = "";
        lastSentAt = -10f;
        statusText = null;
        statusFor = -1;
    }
}
