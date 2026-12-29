using UnityEngine;
using UnityEngine.SceneManagement;

internal sealed class AqueductVisualSync : StageVisualSnapshot, ILocalPress
{
    private readonly AqueductStageController stage = SceneIndex.Get<AqueductStageController>(0);

    // The runner hears the piece they turn at once.
    public void OnLocalJump() => stage?.PredictTurnSound();
    public void OnLocalInteract() { }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Install()
    {
        Register(Create);
        UseHostRules<AqueductGrid>();
    }

    private static IStageVisualSync Create(Scene scene) =>
        SceneIndex.Get<AqueductStageController>(0)?.gameObject.scene == scene ? new AqueductVisualSync() : null;

    private AqueductVisualSync() : base('A')
    {
        // Section progress is shown by the gates and the host's status line.
        foreach (AqueductPipe pipe in SceneIndex.All<AqueductPipe>())
            Field(15, () => pipe.Inlet * 4 + (pipe.Frozen ? 2 : 0) + (pipe.WaterVisible ? 1 : 0), n =>
            {
                pipe.Inlet = n / 4;
                pipe.Frozen = (n & 2) != 0;
                pipe.ShowWater((n & 1) != 0);
            });
        // Where the water falls away (waterfalls, spills, the drop hole), drawn by the piece.
        foreach (AqueductPipe pipe in SceneIndex.All<AqueductPipe>())
            Field(31, () => pipe.Pours, n => pipe.Pours = n);
        foreach (AqueductWheel wheel in SceneIndex.All<AqueductWheel>())
            Field(3, () => (wheel.Powered ? 1 : 0) + (wheel.Frozen ? 2 : 0), n =>
            {
                wheel.Powered = (n & 1) != 0;
                wheel.Frozen = (n & 2) != 0;
            });
        AddStoneDoors();
    }
}
