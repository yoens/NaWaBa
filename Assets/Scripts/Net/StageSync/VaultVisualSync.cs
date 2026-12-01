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
    }
}
