using UnityEngine;
using UnityEngine.SceneManagement;

// 도시 2 끝없는 엘리베이터: doors, floor signs and buttons of every car; per floor the power,
// where the core is (home / over the runner's head / in a pedestal) and the power box's wire.
// The file cabinets move on the shared trap clock (sent with every world message).
// 2026-12-07: also a car's ride (judder / flicker), the charger the core waits on and its charge.
internal sealed class CityElevatorVisualSync : StageVisualSnapshot
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Install() => Register(Create);

    private static IStageVisualSync Create(Scene scene) =>
        SceneIndex.Get<CityElevatorFloor>(0)?.gameObject.scene == scene ? new CityElevatorVisualSync() : null;

    private CityElevatorVisualSync() : base('E')
    {
        // Scenes built before 2026-12-07 have no ambience component (the host adds its own the same way).
        foreach (CityElevatorFloor f in SceneIndex.All<CityElevatorFloor>())
        {
            CityElevatorAmbience.Ensure(f.transform.parent);
            break;
        }
        foreach (CityElevatorCar car in SceneIndex.All<CityElevatorCar>())
        {
            Field(15, () => Mathf.RoundToInt(Mathf.Clamp01(car.Open) * 15f), n => car.Open = n / 15f);
            Field(7, () => Mathf.Clamp(car.Sign + 1, 0, 7), n => car.ShowSign(n - 1));
            Flag(() => car.ButtonLit, car.SetButton);
            Flag(() => car.Riding, on => car.Riding = on);
        }
        foreach (CityElevatorFloor floor in SceneIndex.All<CityElevatorFloor>())
        {
            Flag(() => floor.Powered, floor.SetPowered);
            if (floor.HasWires)
                Field(15, () => Mathf.Clamp(floor.BoxAt, 0, 15), n => floor.PutBoxAt(n));
            if (floor.CoreSpotCount > 0)
                Field(15, () => Mathf.Clamp(floor.CoreSpot, 0, 15), n => floor.PutCoreAt(n));
            CityCore core = floor.Core;
            if (core == null) continue;
            Field(31, () => Mathf.Clamp(Mathf.RoundToInt(core.Charge * 31f), 0, 31), n => core.Charge = n / 31f);
            Field(3 * 8 - 1, () => (int)core.State * 8 + Mathf.Clamp(core.PlacedOn + 1, 0, 7), n =>
            {
                var where = (CityCore.Where)(n / 8);
                int on = n % 8 - 1;
                if (where == CityCore.Where.Carried) core.SetCarried();
                else if (where == CityCore.Where.Placed && on >= 0 && on < floor.PedestalCount) core.SetPlaced(on, floor.SocketTop(on));
                else core.SetHome();
            });
        }
    }
}
