using System;
using UnityEngine;

// Region 3 (숲), game 1: the river the boat runs down. Local space of this object, +Z = downstream.
// The river is a small graph of lanes (dense centre-line points with a half width and a water
// height per point, made by the builder). Every lane goes on to 0, 1 or 2 next lanes:
//   1 next  -> the boat carries on into it
//   2 nexts -> a fork: overlapping branches share navigable water
//   none    -> the finish
// The lanes after a lane all start at its last point (and lanes that merge all end at the
// first point of the next one), so the boat keeps its sideways offset when it changes lane.
// Map v3 (2026-12-16): one lane only. A "fork" is an island in a wide bend (Islands): the boat
// goes round whichever side it is on, nothing decides for it. Progress() makes the inside of a
// bend really shorter (the same current everywhere, the inner channel saves distance).
public class RiverCourse : MonoBehaviour
{
    public const float CurrentSpeed = 14f;   // 2026-12-16: 12 -> 14 ("a little faster")

    [Serializable]
    public class Lane
    {
        public string name = "lane";
        [Tooltip("Shown on screen (ASCII), e.g. SAFE / FAST.")]
        public string label = "";
        [Tooltip("Lanes this one runs into: none = finish, one = carry on, two = fork (left, right).")]
        public int[] next = new int[0];
        public Vector3[] points = new Vector3[0];   // y = water height
        public float[] halfWidths = new float[0];

        [NonSerialized] public float[] distances;
        [NonSerialized] public Vector3[] tangents;   // smooth direction at each point
        public float Length => distances != null && distances.Length > 0 ? distances[distances.Length - 1] : 0f;
        public bool IsFork => next != null && next.Length >= 2;
        public bool IsFinish => next == null || next.Length == 0;
    }

    // Land in the river between s = from and to: lateral centre ± halfWidth, tapering to a point
    // over the first and last quarter (the noses), so a boat on it slides off sideways.
    [Serializable]
    public class Island
    {
        public int lane;
        public float from, to, center, halfWidth;
    }

    [SerializeField] private Lane[] lanes = new Lane[0];
    [SerializeField] private int startLane;
    [SerializeField] private Island[] islands = new Island[0];

    public Island[] Islands => islands ?? new Island[0];

    public int LaneCount => lanes.Length;
    public int StartLane => startLane;

    public Lane Get(int lane)
    {
        Prepare();
        return lanes[Mathf.Clamp(lane, 0, lanes.Length - 1)];
    }

    public bool IsValid => lanes != null && lanes.Length > 0 &&
        Array.TrueForAll(lanes, l => l != null && l.points.Length >= 2 && Array.TrueForAll(l.next ?? new int[0], n => n >= 0 && n < lanes.Length));

    public void Configure(Lane[] built, int start, Island[] land = null)
    {
        lanes = built;
        startLane = start;
        islands = land ?? new Island[0];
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
            if (lane == null || (lane.distances != null && lane.distances.Length == lane.points.Length &&
                                 lane.tangents != null && lane.tangents.Length == lane.points.Length)) continue;
            int count = lane.points.Length;
            lane.distances = new float[count];
            for (int i = 1; i < count; i++)
                lane.distances[i] = lane.distances[i - 1] + Vector3.Distance(Flat(lane.points[i - 1]), Flat(lane.points[i]));
            // Direction at each point from its neighbours: Sample blends these, so in a bend the
            // direction turns smoothly instead of in 1.5 m steps (the boat and camera shook).
            lane.tangents = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                Vector3 d = Flat(lane.points[Mathf.Min(count - 1, i + 1)] - lane.points[Mathf.Max(0, i - 1)]);
                lane.tangents[i] = d.sqrMagnitude > 0.000001f ? d.normalized : Vector3.forward;
            }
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
        tangent = Vector3.Lerp(lane.tangents[i - 1], lane.tangents[i], u);
        tangent = tangent.sqrMagnitude > 0.000001f ? tangent.normalized : Vector3.forward;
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

    // Metres of centre line per metre travelled at this sideways offset: > 1 on the inside of a
    // bend (that way is shorter), < 1 on the outside.
    public float Progress(int laneIndex, float s, float lateral) =>
        1f / Mathf.Clamp(1f - Curvature(laneIndex, s) * lateral, 0.4f, 2.5f);

    // Half width of an island at u (0..1 along it): pointed noses over the first / last quarter.
    public static float IslandShape(float u)
    {
        if (u <= 0f || u >= 1f) return 0f;
        float a = Mathf.Clamp01(u / 0.25f), b = Mathf.Clamp01((1f - u) / 0.25f);
        return Mathf.Sin(a * Mathf.PI * 0.5f) * Mathf.Sin(b * Mathf.PI * 0.5f);
    }

    // The island (if any) across the river at s: its left and right edge (lateral) and centre.
    public bool IslandAt(int laneIndex, float s, out float left, out float right, out float center)
    {
        left = right = center = 0f;
        foreach (Island island in Islands)
        {
            if (island == null || island.lane != laneIndex || s <= island.from || s >= island.to) continue;
            float half = island.halfWidth * IslandShape((s - island.from) / Mathf.Max(0.01f, island.to - island.from));
            if (half <= 0.01f) continue;
            center = island.center;
            left = center - half;
            right = center + half;
            return true;
        }
        return false;
    }

    // Keeps a point (boat middle, leaf) off the island: moved to the side it came from.
    public bool KeepOffIsland(int laneIndex, float s, ref float lateral, float cameFrom, float margin)
    {
        if (!IslandAt(laneIndex, s, out float left, out float right, out float center)) return false;
        if (lateral <= left - margin || lateral >= right + margin) return false;
        lateral = cameFrom <= center ? left - margin : right + margin;
        return true;
    }

    private int BranchAcross(int lane, float side)
    {
        foreach (Lane parent in lanes)
        {
            if (!parent.IsFork) continue;
            if (lane == parent.next[0] && side > 0f) return parent.next[1];
            if (lane == parent.next[1] && side < 0f) return parent.next[0];
        }
        return -1;
    }

    // At an open fork mouth the current runs into both branches. While steering across
    // it, use the shared downstream heading so the selected centreline cannot tow the boat away.
    public float ForkCrossCurrent(int lane, float s, float steer, float speed, float margin)
    {
        int other = BranchAcross(lane, steer);
        if (other < 0) return 0f;
        Vector3 center = Sample(lane, s, out Vector3 direction, out float width);
        Vector3 sibling = Sample(other, s, out Vector3 otherDirection, out float otherWidth);
        float overlap = width + otherWidth - 2f * margin - Flat(sibling - center).magnitude;
        Vector3 downstream = (direction + otherDirection).normalized;
        float across = Vector3.Dot(downstream, Right(direction));
        return across * steer > 0f ? speed * across * Mathf.Clamp01(overlap) * Mathf.Abs(steer) : 0f;
    }

    // Switch coordinate frames where the two boat-width corridors actually touch.
    // The runner's existing lane, distance and offset fully describe the result at handoff.
    public void FollowFork(ref int lane, ref float s, ref float lateral, float margin)
    {
        int other = BranchAcross(lane, lateral);
        if (other < 0) return;
        Vector3 center = Sample(lane, s, out Vector3 forward, out float width);
        Vector3 right = Right(forward);
        float limit = Mathf.Max(0f, width - margin);
        Vector3 position = center + right * lateral;
        Vector3 bank = center + right * Mathf.Clamp(lateral, -limit, limit);
        Lane sibling = lanes[other];
        for (int i = 1; i < sibling.points.Length; i++)
        {
            Vector3 start = sibling.points[i - 1];
            Vector3 segment = Flat(sibling.points[i] - start);
            float length = sibling.distances[i] - sibling.distances[i - 1];
            if (length < 0.001f) continue;
            Vector3 tangent = segment / length;
            float along = Vector3.Dot(position - start, tangent);
            if (along < 0f || along > length) continue;
            float offset = Vector3.Dot(position - start, Right(tangent));
            float room = Mathf.Lerp(Width(sibling, i - 1), Width(sibling, i), along / length) - margin;
            if (Mathf.Abs(offset) > room || Mathf.Abs(offset) + 0.15f >= Mathf.Abs(lateral)) continue;
            // A large steering step must not jump a dry strip between branches.
            if (Mathf.Abs(lateral) > limit && Mathf.Abs(Vector3.Dot(bank - start, Right(tangent))) > room) continue;
            lane = other;
            s = sibling.distances[i - 1] + along;
            lateral = offset;
            return;
        }
    }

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
