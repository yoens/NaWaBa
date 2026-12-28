using UnityEngine;
using UnityEngine.SceneManagement;

// 도시 4 움직이는 보물고: how much of the floor has fallen away behind the runner, so the runner's
// PC loses the same floor. Shelves, doors and vanishing tiles move on the shared trap clock.
internal sealed class CityVaultVisualSync : StageVisualSnapshot
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Install() => Register(Create);

    private static IStageVisualSync Create(Scene scene) =>
        SceneIndex.Get<CityVaultStageController>(0)?.gameObject.scene == scene ? new CityVaultVisualSync() : null;

    private CityVaultVisualSync() : base('C')
    {
        CityVaultStageController stage = SceneIndex.Get<CityVaultStageController>(0);
        // Half metres; 0 = nothing has fallen.
        Field(4000, () => stage.CollapsedTo < 0f ? 0 : Mathf.Clamp(Mathf.FloorToInt(stage.CollapsedTo * 2f) + 1, 1, 4000),
            n => CityCollapse.ShowUpTo(n == 0 ? -1f : (n - 1) * 0.5f));
        Flag(() => stage.CheckpointReached, stage.ShowCheckpoint);
        AddTreasureReturn(stage);
    }
}
