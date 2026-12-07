using UnityEngine;
using UnityEngine.SceneManagement;

// River rapids on game players' PCs (2026-12-02): the host's numbers (try, state, hull, time,
// countdown, the obstacles' sway clock, where the boat is) go to RiverStageController.ShowHostState;
// RiverRunnerDriver lets this PC steer the boat itself during its turn and drives the river camera.
// The gauges and the countdown card are drawn here too (banners and the status line come relayed).
internal sealed class RiverVisualSync : IStageVisualSync, IClientHud
{
    private readonly RiverStageController stage;
    private RiverRunnerDriver driver;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Install()
    {
        StageVisualSync.Factories.Remove(Create);
        StageVisualSync.Factories.Add(Create);
    }

    private static IStageVisualSync Create(Scene scene)
    {
        RiverStageController stage = SceneIndex.Get<RiverStageController>(0);
        return stage != null && stage.gameObject.scene == scene ? new RiverVisualSync(stage) : null;
    }

    private RiverVisualSync(RiverStageController stage) => this.stage = stage;

    public string Capture() => stage.NetState;

    public void Apply(string state)
    {
        if (stage == null) return;
        if (driver == null)
        {
            var go = new GameObject("River Runner (runtime)");
            SceneManager.MoveGameObjectToScene(go, stage.gameObject.scene);
            driver = go.AddComponent<RiverRunnerDriver>();
            driver.Stage = stage;
        }
        stage.ShowHostState(state);
    }

    public void DrawClientHud()
    {
        if (stage != null) stage.DrawClientHud();
    }

    public bool ReplacesRelayedHud => false;
}
