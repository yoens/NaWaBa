using UnityEngine;
using UnityEngine.SceneManagement;

internal sealed class VaultVisualSync : StageVisualSnapshot
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Install() => Register(Create);

    private static IStageVisualSync Create(Scene scene) =>
        SceneIndex.Get<VaultStageController>(0)?.gameObject.scene == scene ? new VaultVisualSync() : null;

    private VaultVisualSync() : base('V')
    {
        foreach (VaultSwitch button in SceneIndex.All<VaultSwitch>())
            Flag(() => button.IsFlashing, button.ShowFlash);
        foreach (VaultSlot slot in SceneIndex.All<VaultSlot>())
            Field((int)VaultPuzzle.Icon.Bloom + 1, () => slot.ShownSymbol + 1, n => slot.Show(n - 1));
        foreach (VaultSelector selector in SceneIndex.All<VaultSelector>())
            Field(15, () => selector.Value * 2 + (selector.Discovered ? 1 : 0),
                n => selector.ShowSelection(n / 2, (n & 1) != 0));
        foreach (VaultLightFall light in SceneIndex.All<VaultLightFall>())
            Field(255, () => Mathf.RoundToInt(light.ShownFraction * 255f), n => light.ShowFraction(n / 255f));

        // WorldSync animates reveals and seal doors, including resets after a wrong answer.
        AddStoneDoors();
        var stage = SceneIndex.Get<VaultStageController>(0);
        var chest = SceneIndex.Get<VaultTreasure>(0)?.GetComponent<TreasureChestFx>();
        TreasureReturnShot shot = null;
        Flag(() => chest != null && chest.IsOpen, open => { if (open && chest != null) chest.Open(); });
        Field(TreasureReturnShot.LastFrame, () => stage.ReturnFrame, frame =>
        {
            if (frame == 0) return;
            if (shot == null)
                shot = TreasureReturnShot.Begin(SceneIndex.Get<ClimbCameraController>(0),
                    SceneIndex.Get<ClimbActorController>(0), chest, false);
            if (shot != null) shot.ShowFrame(frame);
        });
    }
}
