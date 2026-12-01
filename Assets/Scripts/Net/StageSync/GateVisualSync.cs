using UnityEngine;
using UnityEngine.SceneManagement;

internal sealed class GateVisualSync : StageVisualSnapshot
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Install() => Register(Create);

    private static IStageVisualSync Create(Scene scene) =>
        SceneIndex.Get<GateStageController>(0)?.gameObject.scene == scene ? new GateVisualSync() : null;

    private GateVisualSync() : base('G')
    {
        foreach (MemoryLamp lamp in SceneIndex.All<MemoryLamp>())
            Flag(() => lamp.IsLit, lamp.SetOn);
        foreach (MemoryPlate plate in SceneIndex.All<MemoryPlate>())
            Flag(() => plate.IsLit, plate.ShowLight);
    }
}
