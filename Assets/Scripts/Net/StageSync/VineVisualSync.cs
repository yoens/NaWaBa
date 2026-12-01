using UnityEngine;
using UnityEngine.SceneManagement;

// Vine canyon on game players' PCs: which vine is held, how far it swings and where the hands are,
// so the rope moves with the runner the host computes (free vines sway by themselves there).
internal sealed class VineVisualSync : StageVisualSnapshot
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Install() => Register(Create);

    private static IStageVisualSync Create(Scene scene) =>
        SceneIndex.Get<VineStageController>(0)?.gameObject.scene == scene ? new VineVisualSync() : null;

    private VineVisualSync() : base('V')
    {
        foreach (VineRope rope in SceneIndex.All<VineRope>())
        {
            Flag(() => rope.Held, held => rope.Held = held);
            // Angle in 1/8 degree from -90 (0..1440), hands in 5 cm steps along the rope.
            Field(1440, () => Mathf.Clamp(Mathf.RoundToInt((rope.Angle * Mathf.Rad2Deg + 90f) * 8f), 0, 1440),
                n => rope.Angle = (n / 8f - 90f) * Mathf.Deg2Rad);
            Field(400, () => Mathf.Clamp(Mathf.RoundToInt(rope.HoldAlong * 20f), 0, 400),
                n => rope.HoldAlong = n / 20f);
        }
    }
}
