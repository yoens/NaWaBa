using UnityEngine;
using UnityEngine.SceneManagement;

// Crypt descent on game players' PCs: the arrow row to remember, the progress row and the fail
// banner (the controller's HUD, drawn there from the host's values) and the gates that slammed.
internal sealed class CryptVisualSync : IStageVisualSync, IClientHud
{
    private readonly CryptRunStageController stage;
    private readonly CryptCourse course;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Install() => StageVisualSync.Factories.Add(Create);

    private static IStageVisualSync Create(Scene scene)
    {
        CryptRunStageController stage = SceneIndex.Get<CryptRunStageController>(0);
        return stage != null && stage.gameObject.scene == scene ? new CryptVisualSync(stage) : null;
    }

    private CryptVisualSync(CryptRunStageController stage)
    {
        this.stage = stage;
        course = SceneIndex.Get<CryptCourse>(0);
        if (GameSession.IsGamePlayer && stage.ThirdPerson)
            CryptChaseView.Set(Object.FindFirstObjectByType<ClimbCameraController>(FindObjectsInactive.Include), true);
    }

    public string Capture() => stage.HudState + "|" + (course != null ? course.GateState : "");

    public void Apply(string state)
    {
        int bar = state.IndexOf('|');
        if (bar < 0) return;
        stage.ShowHud(state.Substring(0, bar));
        if (course != null) course.ShowGates(state.Substring(bar + 1));
    }

    public void DrawClientHud() => stage.DrawHud();
    public bool ReplacesRelayedHud => true;
}
