using System.Collections.Generic;
using UnityEngine;

// A thing in space that hurts on contact (rocks, satellite arms, panels). Its shape is a few
// spheres in its own space, checked by the stage (no physics: the craft and the space walker are
// moved by the host's stage). Spheres follow the object when it moves (SpaceDrifter).
public class SpaceHazard : MonoBehaviour
{
    [Tooltip("xyz = centre (local), w = radius (local).")]
    [SerializeField] private Vector4[] spheres = { new Vector4(0f, 0f, 0f, 1f) };

    private static readonly List<SpaceHazard> active = new List<SpaceHazard>();

    public void Configure(Vector4[] localSpheres) => spheres = localSpheres;

    private void OnEnable() => active.Add(this);
    private void OnDisable() => active.Remove(this);

    // The hazard touching a sphere at "point" with "radius" (world), or null.
    public static SpaceHazard Touching(Vector3 point, float radius)
    {
        foreach (SpaceHazard hazard in active)
            if (hazard.Touches(point, radius)) return hazard;
        return null;
    }

    public bool Touches(Vector3 point, float radius)
    {
        Vector3 s = transform.lossyScale;
        float scale = Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
        foreach (Vector4 sphere in spheres)
        {
            Vector3 c = transform.TransformPoint(sphere);
            float r = sphere.w * scale + radius;
            if ((c - point).sqrMagnitude < r * r) return true;
        }
        return false;
    }

    // Nearest sphere centre (world) to a point: where a knock comes from.
    public Vector3 NearestCentre(Vector3 point)
    {
        Vector3 best = transform.position;
        float bestD = float.MaxValue;
        foreach (Vector4 sphere in spheres)
        {
            Vector3 c = transform.TransformPoint(sphere);
            float d = (c - point).sqrMagnitude;
            if (d < bestD) { bestD = d; best = c; }
        }
        return best;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.3f, 0.2f, 0.6f);
        Vector3 s = transform.lossyScale;
        float scale = Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
        foreach (Vector4 sphere in spheres) Gizmos.DrawWireSphere(transform.TransformPoint(sphere), sphere.w * scale);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => active.Clear();
}
