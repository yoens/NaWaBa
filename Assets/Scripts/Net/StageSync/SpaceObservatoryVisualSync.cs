using UnityEngine;
using UnityEngine.SceneManagement;

// 우주 4 별자리 금고 on game players' PCs: the telescope (in use, where on the rail, how high: the
// runner sees through it there too), the marks found (stars, strokes, vault lamps) and the vault
// door. The last mark swings on the shared trap clock.
internal sealed class SpaceObservatoryVisualSync : StageVisualSnapshot
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Install() => Register(Create);

    private static IStageVisualSync Create(Scene scene) =>
        SceneIndex.Get<SpaceObservatoryStageController>(0)?.gameObject.scene == scene ? new SpaceObservatoryVisualSync() : null;

    private SpaceObservatoryVisualSync() : base('O')
    {
        SpaceObservatoryStageController stage = SceneIndex.Get<SpaceObservatoryStageController>(0);
        SpaceTelescope scope = stage.Telescope;
        if (scope == null) return;
        Flag(() => scope.InUse, on => scope.InUse = on);
        Field(1000, () => Mathf.Clamp(Mathf.RoundToInt(scope.Along * 1000f), 0, 1000), n => scope.Along = n / 1000f);
        Field(1000, () => Mathf.Clamp(Mathf.RoundToInt(scope.Height * 1000f), 0, 1000), n => scope.Height = n / 1000f);
        Field(scope.Patterns.Length, () => Mathf.Clamp(stage.SolvedCount, 0, scope.Patterns.Length),
            n => SpaceObservatoryStageController.ShowSolved(scope, n, stage.LockLamps, stage.LampOn));
        AddStoneDoors();
    }
}
