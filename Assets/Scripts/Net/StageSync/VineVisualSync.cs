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
            Flag(() => rope.Held, held =>
            {
                // The host's runner caught / let go of this vine: the same sound here.
                if (held != rope.Held)
                {
                    if (held) VineStageController.PlayGrabSound();
                    else VineStageController.PlayReleaseSound();
                }
                rope.Held = held;
            });
            // Angle in 1/8 degree from -90 (0..1440), hands in 5 cm steps along the rope.
            // Shown with a short glide (the steps would shake the rope).
            Field(1440, () => Mathf.Clamp(Mathf.RoundToInt((rope.Angle * Mathf.Rad2Deg + 90f) * 8f), 0, 1440),
                n => rope.ShowRemote((n / 8f - 90f) * Mathf.Deg2Rad, rope.RemoteHold));
            Field(400, () => Mathf.Clamp(Mathf.RoundToInt(rope.HoldAlong * 20f), 0, 400),
                n => rope.ShowRemote(rope.RemoteAngle, n / 20f));
        }
    }
}
