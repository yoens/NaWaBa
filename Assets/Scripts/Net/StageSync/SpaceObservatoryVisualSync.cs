using UnityEngine;
using UnityEngine.SceneManagement;

// 우주 4 별자리 금고 on game players' PCs: the telescope (in use, where on the rail, how high: the
// runner sees through it there too), the marks found (stars, strokes, vault lamps) and the vault
// door. The last mark swings on the shared trap clock.
internal sealed class SpaceObservatoryVisualSync : StageVisualSnapshot, IClientHud
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Install() => Register(Create);

    private static IStageVisualSync Create(Scene scene) =>
        SceneIndex.Get<SpaceObservatoryStageController>(0)?.gameObject.scene == scene ? new SpaceObservatoryVisualSync() : null;

    private readonly SpaceObservatoryStageController stage;
    public void DrawClientHud() => stage.DrawSight();
    public bool ReplacesRelayedHud => false;

    private SpaceObservatoryVisualSync() : base('O')
    {
        stage = SceneIndex.Get<SpaceObservatoryStageController>(0);
        SpaceTelescope scope = stage.Telescope;
        if (scope == null) return;
        Flag(() => scope.InUse, on => scope.InUse = on);
        Field(1000, () => Mathf.Clamp(Mathf.RoundToInt(scope.Along * 1000f), 0, 1000), n => scope.Along = n / 1000f);
        Field(1000, () => Mathf.Clamp(Mathf.RoundToInt(scope.Height * 1000f), 0, 1000), n => scope.Height = n / 1000f);
        foreach (StarPattern pattern in scope.Patterns)
        {
            Field((1 << pattern.StarCount) - 1, () => pattern.FoundMask, mask =>
            {
                int before = stage.SolvedCount;
                pattern.Prepare(scope.Eye);
                pattern.SetMask(mask, HasPrevious);
                stage.UpdateSurvey();
                if (HasPrevious && before < scope.Patterns.Length && stage.SolvedCount == scope.Patterns.Length && stage.VaultDoor != null)
                    NaWaBaAudio.PlaySpaceDoor(true, stage.VaultDoor.transform.position);
            });
        }
        Field(63, () => Mathf.RoundToInt(stage.Exposure * 63f), n => stage.Exposure = n / 63f);
        AddStoneDoors();
        Field(100, () => Mathf.RoundToInt(stage.EntryOpen * 100f), n => stage.ShowEntry(n / 100f, HasPrevious));
    }
}
