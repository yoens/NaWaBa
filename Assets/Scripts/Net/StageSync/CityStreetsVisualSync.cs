using UnityEngine;
using UnityEngine.SceneManagement;

// 도시 1 반복되는 거리: the crossroads number, the street signs and the lamps left on, so a game
// player's PC shows the same crossroads (its CityFog hides the loop with its own character).
internal sealed class CityStreetsVisualSync : StageVisualSnapshot
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Install() => Register(Create);

    private static IStageVisualSync Create(Scene scene) =>
        SceneIndex.Get<CityStreetsLook>(0)?.gameObject.scene == scene ? new CityStreetsVisualSync() : null;

    private readonly CitySymbol.Look[] looks = new CitySymbol.Look[4];
    private int crossing, crossings = 1, tried;
    private GraveShipArrival arrival;

    private CityStreetsVisualSync() : base('S')
    {
        CityStreetsLook look = SceneIndex.Get<CityStreetsLook>(0);
        if (look == null) return;
        Field(15, () => Mathf.Clamp(look.Crossing, 0, 15), n => { crossing = n; look.Show(crossing, crossings, looks, tried); }, refresh: true);
        Field(15, () => Mathf.Clamp(look.Crossings, 1, 15), n => crossings = Mathf.Max(1, n), refresh: true);
        Field(15, () => look.Tried & 15, n => tried = n, refresh: true);
        for (int i = 0; i < 4; i++)
        {
            int street = i;
            Field(2, () => (int)look.SignLook(street), n => looks[street] = (CitySymbol.Look)n, refresh: true);
        }
        // Applied last: everything above is read by now.
        Field(1, () => 0, _ => look.Show(crossing, crossings, looks, tried), refresh: true);
        var stage = SceneIndex.Get<CityStreetsStageController>(0);
        Field(GraveShipArrival.LastFrame, () => stage != null ? stage.ArrivalFrame : 0,
            n => GraveArrivalVisualSync.Show(ref arrival, n));
    }
}
