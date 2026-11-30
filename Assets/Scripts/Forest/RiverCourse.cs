using System;
using UnityEngine;

// Region 3 (숲), game 1: the river the boat runs down. Local space of this object, +Z = downstream.
// The river is a small graph of lanes (dense centre-line points with a half width and a water
// height per point, made by the builder). Every lane goes on to 0, 1 or 2 next lanes:
//   1 next  -> the boat carries on into it
//   2 nexts -> a fork: left of the centre line at the end = next[0], right = next[1]
//   none    -> the finish
// The lanes after a lane all start at its last point (and lanes that merge all end at the
// first point of the next one), so the boat keeps its sideways offset when it changes lane.
public class RiverCourse : MonoBehaviour
{
    [Serializable]
    public class Lane
    {
        public string name = "lane";
        [Tooltip("Shown on screen (ASCII), e.g. SAFE / FAST.")]
        public string label = "";
        [Tooltip("Current (m/s) the boat drifts at with no throttle.")]
        public float current = 12f;
        [Tooltip("Lanes this one runs into: none = finish, one = carry on, two = fork (left, right).")]
        public int[] next = new int[0];
        public Vector3[] points = new Vector3[0];   // y = water height
        public float[] halfWidths = new float[0];

        [NonSerialized] public float[] distances;
        public float Length => distances != null && distances.Length > 0 ? distances[distances.Length - 1] : 0f;
        public bool IsFork => next != null && next.Length >= 2;
        public bool IsFinish => next == null || next.Length == 0;
    }

    [SerializeField] private Lane[] lanes = new Lane[0];
    [SerializeField] private int startLane;

    public int LaneCount => lanes.Length;
    public int StartLane => startLane;

    public Lane Get(int lane)
    {
        Prepare();
        return lanes[Mathf.Clamp(lane, 0, lanes.Length - 1)];
    }

    public bool IsValid => lanes != null && lanes.Length > 0 &&
        Array.TrueForAll(lanes, l => l != null && l.points.Length >= 2 && Array.TrueForAll(l.next ?? new int[0], n => n >= 0 && n < lanes.Length));

    public void Configure(Lane[] built, int start)
    {
        lanes = built;
        startLane = start;
        foreach (Lane lane in lanes) lane.distances = null;
        Prepare();
    }

    private void Awake() => Prepare();

    private void OnValidate()
    {
        if (lanes == null) return;
        foreach (Lane lane in lanes) if (lane != null) lane.distances = null;
    }

    private void Prepare()
    {
        if (lanes == null) return;
        foreach (Lane lane in lanes)
        {
            if (lane == null || (lane.distances != null && lane.distances.Length == lane.points.Length)) continue;
            lane.distances = new float[lane.points.Length];
            for (int i = 1; i < lane.points.Length; i++)
                lane.distances[i] = lane.distances[i - 1] + Vector3.Distance(Flat(lane.points[i - 1]), Flat(lane.points[i]));
        }
    }

    private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

    // Centre point (local, at the water), downstream direction (local, flat) and half width at distance s.
    public Vector3 Sample(int laneIndex, float s, out Vector3 tangent, out float halfWidth)
    {
        Lane lane = Get(laneIndex);
        Vector3[] p = lane.points;
        float[] d = lane.distances;
        s = Mathf.Clamp(s, 0f, lane.Length);
        int i = Array.BinarySearch(d, s);
        if (i < 0) i = ~i;
        i = Mathf.Clamp(i, 1, p.Length - 1);
        float span = Mathf.Max(0.0001f, d[i] - d[i - 1]);
        float u = Mathf.Clamp01((s - d[i - 1]) / span);
        tangent = Flat(p[i] - p[i - 1]).normalized;
        if (tangent.sqrMagnitude < 0.5f) tangent = Vector3.forward;
        halfWidth = Mathf.Lerp(Width(lane, i - 1), Width(lane, i), u);
        return Vector3.Lerp(p[i - 1], p[i], u);
    }

    // How fast the river turns at s (radians per metre, + = turning right seen from above).
    public float Curvature(int laneIndex, float s)
    {
        Sample(laneIndex, s - 3f, out Vector3 a, out _);
        Sample(laneIndex, s + 3f, out Vector3 b, out _);
        return Vector3.SignedAngle(a, b, Vector3.up) * Mathf.Deg2Rad / 6f;
    }

    // Height change per metre at s (negative = going down, e.g. a waterfall).
    public float Slope(int laneIndex, float s)
    {
        Vector3 a = Sample(laneIndex, s - 1f, out _, out _);
        Vector3 b = Sample(laneIndex, s + 1f, out _, out _);
        float run = Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
        return run > 0.01f ? (b.y - a.y) / run : 0f;
    }

    private static float Width(Lane lane, int i) =>
        lane.halfWidths != null && lane.halfWidths.Length > i ? lane.halfWidths[i] : 6f;

    public static Vector3 Right(Vector3 tangent) => new Vector3(tangent.z, 0f, -tangent.x);

    private void OnDrawGizmosSelected()
    {
        if (lanes == null) return;
        Prepare();
        Gizmos.matrix = transform.localToWorldMatrix;
        Color[] colors = { Color.white, Color.green, Color.red, Color.cyan, Color.yellow, Color.magenta, Color.blue };
        for (int k = 0; k < lanes.Length; k++)
        {
            Lane lane = lanes[k];
            if (lane == null || lane.points.Length < 2) continue;
            Gizmos.color = colors[k % colors.Length];
            for (int i = 1; i < lane.points.Length; i++)
            {
                Vector3 a = lane.points[i - 1], b = lane.points[i];
                Gizmos.DrawLine(a, b);
                Vector3 r = Right(Flat(b - a).normalized);
                Gizmos.DrawLine(a + r * Width(lane, i - 1), b + r * Width(lane, i));
                Gizmos.DrawLine(a - r * Width(lane, i - 1), b - r * Width(lane, i));
            }
        }
    }
}
