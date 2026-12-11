using UnityEngine;
using UnityEngine.SceneManagement;

// 우주 3 우주 유영 on game players' PCs: the handhold left from, the one aimed at, the push power and
// whether the walker flies (dots, ring and safety line, SpacewalkLook). Spinning panels move on the
// shared trap clock.
internal sealed class SpacewalkVisualSync : StageVisualSnapshot, IClientHud
{
    private readonly SpacewalkLook look;
    public bool ReplacesRelayedHud => false;
    public void DrawClientHud() => look?.DrawPushGauge();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Install() => Register(Create);

    private static IStageVisualSync Create(Scene scene) =>
        SceneIndex.Get<SpacewalkStageController>(0)?.gameObject.scene == scene ? new SpacewalkVisualSync() : null;

    private SpacewalkVisualSync() : base('W')
    {
        var stage = SceneIndex.Get<SpacewalkStageController>(0);
        Field(100, () => Mathf.RoundToInt(stage.HatchOpen * 100f), n => stage.ShowLaunchHatch(n / 100f, HasPrevious));
        look = stage.Look;
        if (look == null) return;
        Field(255, () => Mathf.Clamp(look.Origin, 0, 255), n => look.Origin = n);
        Field(255, () => look.Target < 0 ? 255 : Mathf.Clamp(look.Target, 0, 254), n => look.Target = n == 255 ? -1 : n);
        Field(101, () => look.Charge < 0f ? 101 : Mathf.Clamp(Mathf.RoundToInt(look.Charge * 100f), 0, 100),
            n => look.Charge = n == 101 ? -1f : n / 100f);
        Flag(() => look.Flying, f => look.Flying = f);
        Field(100, () => Mathf.RoundToInt(look.SafeLimit * 100f), n => look.SafeLimit = n / 100f);
        Flag(() => look.TooFast, f => look.TooFast = f);
        Flag(() => stage.Cargo != null && stage.Cargo.IsOpen, open =>
        {
            if (open && stage.Cargo != null) stage.Cargo.Open();
        });
        Field(255, () => look.PodAnchor + 1, n => look.ShowPod(n - 1));
        Field(4, () => (int)look.Approach, n => look.Approach = (SpacewalkLook.ApproachMode)n);
        Field(255, () => Mathf.Clamp(Mathf.RoundToInt(look.MetresLeft * 10f), 0, 255), n => look.MetresLeft = n / 10f);
        Field(255, () => Mathf.Clamp(Mathf.RoundToInt(look.FlightSpeed * 10f), 0, 255), n => look.FlightSpeed = n / 10f);
        Field(100, () => Mathf.RoundToInt(look.WindowStart * 100f), n => look.WindowStart = n / 100f);
        Field(100, () => Mathf.RoundToInt(look.WindowEnd * 100f), n => look.WindowEnd = n / 100f);
    }
}
