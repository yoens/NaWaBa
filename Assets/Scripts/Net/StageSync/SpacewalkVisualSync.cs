using UnityEngine;
using UnityEngine.SceneManagement;

// 우주 3 우주 유영 on game players' PCs: the handhold left from, the one aimed at, the push power and
// whether the walker flies (dots, ring and safety line, SpacewalkLook). Spinning panels move on the
// shared trap clock.
internal sealed class SpacewalkVisualSync : StageVisualSnapshot
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Install() => Register(Create);

    private static IStageVisualSync Create(Scene scene) =>
        SceneIndex.Get<SpacewalkStageController>(0)?.gameObject.scene == scene ? new SpacewalkVisualSync() : null;

    private SpacewalkVisualSync() : base('W')
    {
        var stage = SceneIndex.Get<SpacewalkStageController>(0);
        Field(100, () => Mathf.RoundToInt(stage.HatchOpen * 100f), n => stage.ShowLaunchHatch(n / 100f));
        SpacewalkLook look = SceneIndex.Get<SpacewalkLook>(0);
        if (look == null) return;
        Field(255, () => Mathf.Clamp(look.Origin, 0, 255), n => look.Origin = n);
        Field(255, () => look.Target < 0 ? 255 : Mathf.Clamp(look.Target, 0, 254), n => look.Target = n == 255 ? -1 : n);
        Field(101, () => look.Charge < 0f ? 101 : Mathf.Clamp(Mathf.RoundToInt(look.Charge * 100f), 0, 100),
            n => look.Charge = n == 101 ? -1f : n / 100f);
        Flag(() => look.Flying, f => look.Flying = f);
    }
}
