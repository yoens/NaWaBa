using UnityEngine;
using UnityEngine.SceneManagement;

// Vine canyon on game players' PCs: which vine is held, how far it swings and where the hands are,
// so the rope moves with the runner the host computes (free vines sway by themselves there).
// The runner's PC swings on the vines itself (VineRunnerDriver, made here): meanwhile the host's
// rope state is not shown there (VineRope.LocalDriven).
internal sealed class VineVisualSync : StageVisualSnapshot
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Install() => Register(Create);

    private static IStageVisualSync Create(Scene scene) =>
        SceneIndex.Get<VineStageController>(0)?.gameObject.scene == scene ? new VineVisualSync() : null;

    private VineVisualSync() : base('V')
    {
        VineStageController stage = SceneIndex.Get<VineStageController>(0);
        if (GameSession.IsGamePlayer && stage != null)
        {
            var go = new GameObject("Vine Runner (runtime)");
            SceneManager.MoveGameObjectToScene(go, stage.gameObject.scene);
            go.AddComponent<VineRunnerDriver>().Stage = stage;
        }
        foreach (VineRope rope in SceneIndex.All<VineRope>())
        {
            Flag(() => rope.Held, held =>
            {
                if (VineRope.LocalDriven) return;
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
                n => { if (!VineRope.LocalDriven) rope.ShowRemote((n / 8f - 90f) * Mathf.Deg2Rad, rope.RemoteHold); });
            Field(400, () => Mathf.Clamp(Mathf.RoundToInt(rope.HoldAlong * 20f), 0, 400),
                n => { if (!VineRope.LocalDriven) rope.ShowRemote(rope.RemoteAngle, n / 20f); });
        }
    }

    // The runner's PC stopped swinging by itself: the host's ropes again, all of them.
    private bool wasLocal;
    protected override bool ShowEverything
    {
        get
        {
            bool now = VineRope.LocalDriven, show = wasLocal && !now;
            wasLocal = now;
            return show;
        }
    }
}
