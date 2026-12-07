using UnityEngine;

// 도시 2 끝없는 엘리베이터 (2026-12-07): the floor the shown character is on (ShownCharacter: the
// same on every PC) sets the scene's light. Without power the ambient and the sun drop to that
// floor's Darkness and a small lantern lights the character; as the lamps come back on (PowerLevel)
// the light returns. Look only - on the host and on game players' PCs alike.
public class CityElevatorAmbience : MonoBehaviour
{
    [SerializeField, Min(1f)] private float lanternRange = 6f;
    [SerializeField, Min(0f)] private float lanternIntensity = 1.4f;
    [SerializeField] private Color lanternColor = new Color(1f, 0.9f, 0.75f);
    [Tooltip("Farther than this from every floor's car = not on a floor (the hall of mirrors): full light.")]
    [SerializeField, Min(5f)] private float floorReach = 28f;

    private CityElevatorFloor[] floors;
    private Color ambient;
    private Light sun;
    private float sunIntensity;
    private Light lantern;
    private float level = 1f;
    private bool started;

    // Added at run time when a scene built before 2026-12-07 has none.
    public static void Ensure(Transform root)
    {
        if (root == null || root.GetComponentInChildren<CityElevatorAmbience>(true) != null) return;
        root.gameObject.AddComponent<CityElevatorAmbience>();
    }

    private void Start()
    {
        floors = FindObjectsByType<CityElevatorFloor>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        ambient = RenderSettings.ambientLight;
        sun = RenderSettings.sun;
        if (sun == null)
            foreach (Light l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Directional) { sun = l; break; }
        if (sun != null) sunIntensity = sun.intensity;
        var go = new GameObject("Elevator Lantern (runtime)");
        go.transform.SetParent(transform, false);
        lantern = go.AddComponent<Light>();
        lantern.type = LightType.Point;
        lantern.color = lanternColor;
        lantern.range = lanternRange;
        lantern.intensity = 0f;
        lantern.shadows = LightShadows.None;
        started = true;
    }

    private void LateUpdate()
    {
        if (!started) return;
        Transform who = ShownCharacter.Current;
        float target = 1f;
        float dark = 1f;
        if (who != null && floors != null)
        {
            CityElevatorFloor on = null;
            float best = floorReach;
            foreach (CityElevatorFloor f in floors)
            {
                if (f == null || f.Car == null) continue;
                Vector3 d = who.position - f.Car.Inside.position;
                // Floors stand side by side along the car's local X: the room runs ahead of the car.
                float across = Mathf.Abs(Vector3.Dot(d, f.Car.Inside.right));
                if (across < best) { best = across; on = f; }
            }
            if (on != null)
            {
                dark = on.Darkness;
                target = on.PowerLevel;
            }
        }
        // Follows the lamp sequence, a little smoothed (instant when moved to another floor).
        level = Mathf.Abs(target - level) > 0.6f && target < level ? target : Mathf.MoveTowards(level, target, Time.deltaTime * 1.5f);
        float k = Mathf.Lerp(dark, 1f, level);
        RenderSettings.ambientLight = ambient * k;
        if (sun != null) sun.intensity = sunIntensity * k;
        if (lantern != null)
        {
            lantern.intensity = lanternIntensity * (1f - level) * (1f - dark);
            if (who != null) lantern.transform.position = who.position + Vector3.up * 1.7f;
        }
    }

    private void OnDisable()
    {
        if (!started) return;
        RenderSettings.ambientLight = ambient;
        if (sun != null) sun.intensity = sunIntensity;
    }
}
