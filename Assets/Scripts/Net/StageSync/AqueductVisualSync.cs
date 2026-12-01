using UnityEngine;
using UnityEngine.SceneManagement;

internal sealed class AqueductVisualSync : StageVisualSnapshot
{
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
            Flag(() => pipe.WaterVisible, pipe.ShowWater);
        foreach (AqueductWheel wheel in SceneIndex.All<AqueductWheel>())
            Field(3, () => (wheel.Powered ? 1 : 0) + (wheel.Frozen ? 2 : 0), n =>
            {
                wheel.Powered = (n & 1) != 0;
                wheel.Frozen = (n & 2) != 0;
            });
        AddStoneDoors();
    }
}
