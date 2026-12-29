using UnityEngine;
using UnityEngine.SceneManagement;

// 구름성 1 설산 오르기 on game players' PCs: the arrival shot, the avalanche and the rocks.
internal sealed class SnowVisualSync : StageVisualSnapshot
{
    private GraveShipArrival shot;
    private int mode, front;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Install() => Register(Create);

    private static IStageVisualSync Create(Scene scene)
    {
        SnowClimbStageController stage = SceneIndex.Get<SnowClimbStageController>(0);
        SnowSlope slope = SceneIndex.Get<SnowSlope>(0);
        return stage != null && slope != null && slope.Avalanche != null && stage.gameObject.scene == scene
            ? new SnowVisualSync(stage, slope) : null;
    }

    private SnowVisualSync(SnowClimbStageController stage, SnowSlope slope) : base('S')
    {
        SnowAvalanche snow = slope.Avalanche;
        Field(GraveShipArrival.LastFrame, () => stage.ArrivalFrame, n => GraveArrivalVisualSync.Show(ref shot, n));
        for (int i = 0; i < slope.Rocks.Count; i++)
        {
            int rock = i;
            Field(15, () => snow.RockSent(rock), n => snow.ReceiveRock(rock, n));
        }
        Field(7, () => snow.Mode, n => mode = n);
        Field(4095, () => snow.FrontSent, n => front = n);
        Field(60, () => snow.TimerSent, n => snow.Receive(mode, front, n), refresh: true);
    }
}
