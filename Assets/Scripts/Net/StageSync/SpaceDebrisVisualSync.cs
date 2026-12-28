using UnityEngine;
using UnityEngine.SceneManagement;

// 우주 1 잔해 지대 on game players' PCs: whether the craft is docking and its roll (the craft, the
// character, the camera and the port's clamp lights follow it). The field and the station's spin
// move on the shared trap clock. Also the frame of the map arrival shot.
internal sealed class SpaceDebrisVisualSync : StageVisualSnapshot
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Install() => Register(Create);

    private static IStageVisualSync Create(Scene scene) =>
        SceneIndex.Get<SpaceDebrisStageController>(0)?.gameObject.scene == scene ? new SpaceDebrisVisualSync() : null;

    private SpaceDebrisVisualSync() : base('D')
    {
        Flag(() => SpaceCraftRide.Docking, f => SpaceCraftRide.Docking = f);
        Field(3599, () => Mathf.RoundToInt(Mathf.Repeat(SpaceCraftRide.DockRoll, 360f) * 10f) % 3600,
            n => SpaceCraftRide.ShowRemoteRoll(n / 10f));   // turned to smoothly (no steps)
        // The map arrival (the sky ship brings the craft, GraveShipArrival): its frame, so the
        // camera here plays the same shot while the host flies the craft off the deck.
        var stage = SceneIndex.Get<SpaceDebrisStageController>(0);
        Field(GraveShipArrival.LastFrame, () => stage != null ? stage.ArrivalFrame : 0,
            n => GraveArrivalVisualSync.Show(ref arrival, n));
        Flag(() => stage.IsDocked, docked =>
        {
            if (HasPrevious && docked) NaWaBaAudio.PlaySpaceDoor(true);
        });
    }

    private GraveShipArrival arrival;
}
