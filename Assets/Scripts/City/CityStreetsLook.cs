using UnityEngine;

// 도시 1 반복되는 거리: what the one crossroads shows for the crossroads the player is "at"
// (there is only one, the streets loop back into it): the sign over each street (the treasure
// mark whole on the right way, broken or upside down on the others), the lamp the player left on
// over each street already tried here, and the far tower, nearer for every right turn.
// Look only, on every PC (host's stage, or CityStreetsVisualSync). Streets: 0 +Z, 1 +X, 2 -Z, 3 -X.
public class CityStreetsLook : MonoBehaviour
{
    [SerializeField] private CitySymbol[] signs = new CitySymbol[4];
    [SerializeField] private CityLamp[] lamps = new CityLamp[4];
    [SerializeField] private Transform tower;
    [SerializeField] private float towerFar = 230f, towerNear = 70f;
    [SerializeField, Min(2f)] private float halfStreet = 4f;
    [SerializeField, Min(10f)] private float loopAt = 29f;

    public int Crossing { get; private set; }
    public int Crossings { get; private set; } = 1;
    public int Tried { get; private set; }
    public float HalfStreet => halfStreet;
    public float LoopAt => loopAt;

    public CitySymbol.Look SignLook(int street) =>
        street >= 0 && street < signs.Length && signs[street] != null ? signs[street].Shown : CitySymbol.Look.Whole;

    public static Vector3 StreetDirection(int street) =>
        street == 0 ? Vector3.forward : street == 1 ? Vector3.right : street == 2 ? Vector3.back : Vector3.left;

    public void Show(int crossing, int crossings, CitySymbol.Look[] looks, int tried)
    {
        Crossing = Mathf.Max(0, crossing);
        Crossings = Mathf.Max(1, crossings);
        Tried = tried;
        for (int i = 0; i < 4; i++)
        {
            if (i < signs.Length && signs[i] != null && looks != null && i < looks.Length) signs[i].Show(looks[i]);
            if (i < lamps.Length && lamps[i] != null) lamps[i].SetLit((tried & (1 << i)) != 0);
        }
        if (tower != null)
        {
            float k = Crossings <= 1 ? 1f : Crossing / (float)(Crossings - 1);
            Vector3 p = tower.localPosition;
            p.z = Mathf.Lerp(towerFar, towerNear, Mathf.Clamp01(k));
            tower.localPosition = p;
        }
    }
}
