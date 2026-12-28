using UnityEngine;
using UnityEngine.SceneManagement;

// 도시 2 빛나는 바닥: only the numbers the floor is worked out from (the tiles follow from them and
// the shared trap clock), and every elevator's doors, storey sign and ride.
internal sealed class LedFloorVisualSync : StageVisualSnapshot
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Install() => Register(Create);

    private static IStageVisualSync Create(Scene scene) =>
        SceneIndex.Get<LedFloor>(0)?.gameObject.scene == scene ? new LedFloorVisualSync() : null;

    private LedFloorVisualSync() : base('L')
    {
        LedFloor floor = SceneIndex.Get<LedFloor>(0);
        Field(1, () => (int)floor.Mode, n => floor.Mode = (LedFloor.FloorMode)n);
        Field(LedFloor.HallCount - 1, () => floor.Round, n => floor.Round = n);
        Field(1000000, () => floor.Seed, n => floor.Seed = n);
        Field(16000000, () => Mathf.Clamp(floor.StartMs, 0, 16000000), n => floor.StartMs = n);
        Field(400, () => floor.SpeedPercent, n => floor.SpeedPercent = n);
        foreach (CityElevatorCar car in SceneIndex.All<CityElevatorCar>())
        {
            Field(63, () => Mathf.RoundToInt(Mathf.Clamp01(car.Open) * 63f), n => car.Open = n / 63f);
            Field(7, () => Mathf.Clamp(car.Sign + 1, 0, 7), n => car.ShowSign(n - 1));
            Flag(() => car.Riding, on => car.Riding = on);
        }
    }
}
