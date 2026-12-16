using UnityEngine;
using UnityEngine.SceneManagement;

// 구름성 4 성 안 함정 복도 on game players' PCs: the exit chest opening and the trip with the
// treasure back to the lobby sky ship (TreasureReturnShot, replayed from the host's frame).
internal sealed class KeepVisualSync : StageVisualSnapshot
{
    private TreasureReturnShot shot;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Install() => Register(Create);

    private static IStageVisualSync Create(Scene scene)
    {
        KeepStageController stage = SceneIndex.Get<KeepStageController>(0);
        return stage != null && stage.gameObject.scene == scene ? new KeepVisualSync(stage) : null;
    }

    private KeepVisualSync(KeepStageController stage) : base('K')
    {
        TreasureChestFx treasure = SceneIndex.Get<TreasureChestFx>(0);
        Flag(() => treasure != null && treasure.IsOpen, open => { if (open && treasure != null) treasure.Open(); });
        Field(TreasureReturnShot.LastFrame, () => stage.ReturnFrame, frame => Show(treasure, frame));
    }

    private void Show(TreasureChestFx treasure, int frame)
    {
        if (frame == 0) return;
        if (shot == null)
            shot = TreasureReturnShot.Begin(SceneIndex.Get<ClimbCameraController>(0),
                SceneIndex.Get<ClimbActorController>(0), treasure, false);
        if (shot != null) shot.ShowFrame(frame);
    }
}
