using UnityEngine;
using UnityEngine.SceneManagement;

internal sealed class GraveArrivalVisualSync : StageVisualSnapshot
{
    private GraveShipArrival shot;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Install() => Register(Create);

    private static IStageVisualSync Create(Scene scene)
    {
        var stage = SceneIndex.Get<GraveStageController>(0);
        return stage != null && stage.gameObject.scene == scene ? new GraveArrivalVisualSync(() => stage.ArrivalFrame) : null;
    }

    private GraveArrivalVisualSync(System.Func<int> frame) : base('G')
    {
        Field(GraveShipArrival.LastFrame, frame, n => Show(ref shot, n));
    }

    internal static void Show(ref GraveShipArrival shot, int frame, RiverStageController river = null)
    {
        if (frame == 0)
        {
            if (shot != null) shot.EndShot();
            shot = null;
            return;
        }
        if (shot == null) shot = GraveShipArrival.Begin(SceneIndex.Get<ClimbCameraController>(0),
            SceneIndex.Get<ClimbActorController>(0), false, river);
        if (shot != null) shot.ShowFrame(frame);
    }
}
