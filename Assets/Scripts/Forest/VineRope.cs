using System.Collections.Generic;
using UnityEngine;

// One hanging vine in the vine canyon (숲 2). The object sits at the anchor (where the vine is
// tied to the branch); the vine hangs down and swings in the plane of the object's forward
// (+Z = the way through the canyon). "Swing" is the child that is turned (the rope model and
// leaves are under it, the rope runs down its -Y).
// The stage controller does the swinging while someone holds on; alone it sways a little.
// Look (2026-11-30, the straight stiff rope did not feel like a vine): the builder's straight
// "Rope" cylinder is hidden and a bendy rope is drawn instead — a chain of points that hangs
// under gravity, follows the swing with a little lag, bows a little above the hands and lets
// the free end below the hands trail and flop. Leaves and the end knot ride on it.
// Catching and swinging still use the straight line (Angle, PointAt), the look only.
// 2026-12-01 (playtest: the held vine wobbled too much and its free end swung through the
// character): the rope above the hands is taut, the part below is damped and kept out of the
// hanging body (a capsule under the hands, pushed to the front where the body hides it).
public class VineRope : MonoBehaviour
{
    [SerializeField, Min(1f)] private float length = 5f;
    [SerializeField] private Transform swing;
    [Tooltip("Sway when nobody holds it (degrees).")]
    [SerializeField, Range(0f, 15f)] private float idleSway = 4f;
    [Tooltip("Lowest part of the vine that can be caught (0 = from the anchor, 1 = only the tip).")]
    [SerializeField, Range(0f, 0.9f)] private float catchFrom = 0.35f;
    [Tooltip("Thickness of the drawn rope (m).")]
    [SerializeField, Min(0.02f)] private float radius = 0.055f;

    private const int Segments = 20, Sides = 6;
    private const int Iterations = 12;
    private const float HeldDamping = 0.9f;    // velocity kept per step below the hands while held
    private float phase;

    // The hanging body under the hands (set by the stage from the player's collider).
    public static float BodyHeight = 1.6f, BodyRadius = 0.3f;

    // Game players' PCs: the host's angle / hands arrive ~20 times a second in steps; glide to them.
    private bool remote;
    private float remoteAngle, remoteHold;
    public float RemoteAngle => remote ? remoteAngle : Angle;
    public float RemoteHold => remote ? remoteHold : HoldAlong;
    // A game player's PC that swings on the vines itself during its turn (VineRunnerDriver): the
    // host's rope state is not shown meanwhile (it would pull the local swing back by the delay).
    public static bool LocalDriven { get; set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => LocalDriven = false;

    // The host stops showing the runner PC's swing and swings this vine itself again.
    public void StopRemote() => remote = false;

    public void ShowRemote(float angle, float holdAlong)
    {
        if (!remote) { Angle = angle; HoldAlong = holdAlong; }
        remote = true;
        remoteAngle = angle;
        remoteHold = holdAlong;
    }

    // The bendy rope.
    private Vector3[] points, previous;
    private float[] restLength;
    private Mesh tube;
    private Vector3[] tubeVertices, tubeNormals;
    private readonly List<(Transform part, float along, Vector3 offset, Quaternion rotation)> riders =
        new List<(Transform, float, Vector3, Quaternion)>();
    private bool bendy;

    public float Length => length;
    public float Angle { get; set; }          // radians, + towards Forward
    public bool Held { get; set; }
    public float HoldAlong { get; set; }      // where the hands are (m from the anchor), while held
    public bool Frozen { get; set; }
    public float CooldownUntil { get; set; }

    public Vector3 Anchor => transform.position;

    public Vector3 Forward
    {
        get
        {
            Vector3 f = transform.forward;
            f.y = 0f;
            return f.sqrMagnitude > 0.0001f ? f.normalized : Vector3.forward;
        }
    }

    public void Configure(float ropeLength, Transform swingPivot)
    {
        length = ropeLength;
        swing = swingPivot;
    }

    private void Awake()
    {
        phase = (transform.position.x * 0.37f + transform.position.z * 0.21f) % 6.28f;
    }

    private void Start() => MakeBendy();

    private void Update()
    {
        if (!Held && !Frozen)
            Angle = Mathf.Sin(Time.time * 1.3f + phase) * idleSway * Mathf.Deg2Rad;
        else if (Held && remote && !LocalDriven)
        {
            float k = 1f - Mathf.Exp(-18f * Time.deltaTime);
            Angle = Mathf.Lerp(Angle, remoteAngle, k);
            HoldAlong = Mathf.Lerp(HoldAlong, remoteHold, k);
        }
        if (swing != null) swing.localRotation = Quaternion.Euler(-Angle * Mathf.Rad2Deg, 0f, 0f);
    }

    // After the stage controller has moved the swing and the player (Update).
    private void LateUpdate()
    {
        if (!bendy) return;
        if (!Frozen) Simulate(Mathf.Min(Time.deltaTime, 1f / 30f));
        DrawTube();
        PlaceRiders();
    }

    // Point on the vine "along" metres from the anchor at the given angle.
    public Vector3 PointAt(float along, float angle) =>
        Anchor + (Forward * Mathf.Sin(angle) - Vector3.up * Mathf.Cos(angle)) * along;

    // Distance from p to the catchable part of the vine as it hangs now; "along" = where on it.
    public float DistanceTo(Vector3 p, out float along)
    {
        Vector3 a = PointAt(length * catchFrom, Angle), b = PointAt(length, Angle);
        Vector3 ab = b - a;
        float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(0.0001f, ab.sqrMagnitude));
        along = Mathf.Lerp(length * catchFrom, length, t);
        return Vector3.Distance(p, a + ab * t);
    }

    // ---------- the bendy rope ----------

    private void MakeBendy()
    {
        if (swing == null) return;
        Transform rope = swing.Find("Rope");
        Renderer ropeRenderer = rope != null ? rope.GetComponent<Renderer>() : null;
        if (ropeRenderer == null || ropeRenderer.sharedMaterial == null) return;   // keep the plain rope
        ropeRenderer.enabled = false;

        // Leaves and the knot follow the rope at their height along it.
        foreach (Transform child in swing)
        {
            if (child == rope) continue;
            Vector3 local = child.localPosition;
            float along = Mathf.Clamp(-local.y, 0f, length);
            riders.Add((child, along, new Vector3(local.x, 0f, local.z), child.localRotation));
        }

        points = new Vector3[Segments + 1];
        previous = new Vector3[Segments + 1];
        restLength = new float[Segments];
        for (int i = 0; i <= Segments; i++)
        {
            points[i] = PointAt(length * i / Segments, Angle);
            previous[i] = points[i];
        }

        var holder = new GameObject("Rope (bendy)");
        holder.transform.SetParent(transform, false);
        holder.AddComponent<MeshFilter>().sharedMesh = tube = new Mesh { name = "Vine (runtime)" };
        var meshRenderer = holder.AddComponent<MeshRenderer>();
        meshRenderer.sharedMaterial = ropeRenderer.sharedMaterial;
        meshRenderer.shadowCastingMode = ropeRenderer.shadowCastingMode;
        tube.MarkDynamic();
        tubeVertices = new Vector3[(Segments + 1) * Sides];
        tubeNormals = new Vector3[tubeVertices.Length];
        var uv = new Vector2[tubeVertices.Length];
        var triangles = new int[Segments * Sides * 6];
        int t = 0;
        for (int i = 0; i <= Segments; i++)
        for (int s = 0; s < Sides; s++)
        {
            uv[i * Sides + s] = new Vector2((float)s / Sides, length * i / Segments);
            if (i == Segments) continue;
            int a = i * Sides + s, b = i * Sides + (s + 1) % Sides, c = a + Sides, d = b + Sides;
            triangles[t++] = a; triangles[t++] = c; triangles[t++] = b;     // facing out
            triangles[t++] = b; triangles[t++] = c; triangles[t++] = d;
        }
        tube.vertices = tubeVertices;
        tube.uv = uv;
        tube.triangles = triangles;
        bendy = true;
        DrawTube();
    }

    private void Simulate(float dt)
    {
        if (dt <= 0f) return;
        int pinned = -1;
        float hold = Mathf.Clamp(HoldAlong, 0.5f, length);
        if (Held)
        {
            // The point nearest the hands is pinned there; the rope above carries the weight
            // (taut, no bow), the rest below hangs free.
            pinned = Mathf.Clamp(Mathf.RoundToInt(hold / length * Segments), 1, Segments);
            float above = hold / pinned;
            float below = pinned < Segments ? (length - hold) / (Segments - pinned) : 0f;
            for (int i = 0; i < Segments; i++) restLength[i] = i < pinned ? above : below;
        }
        else
            for (int i = 0; i < Segments; i++) restLength[i] = length / Segments;

        // Free (not held): pulled gently towards the straight swinging line, so it follows the
        // sway that catching uses, with some lag in the lower part.
        float follow = Held ? 0f : 1f - Mathf.Exp(-dt * 2.5f);
        Vector3 gravity = Vector3.down * (9.81f * dt * dt);
        for (int i = 1; i <= Segments; i++)
        {
            Vector3 p = points[i];
            Vector3 velocity = (p - previous[i]) * (Held && i > pinned ? HeldDamping : 0.985f);
            previous[i] = p;
            p += velocity + gravity;
            if (follow > 0f)
            {
                float lag = (float)i / Segments;
                p = Vector3.Lerp(p, PointAt(length * i / Segments, Angle), follow * (1.2f - lag));
            }
            points[i] = p;
        }

        Vector3 hands = PointAt(hold, Angle);
        for (int n = 0; n < Iterations; n++)
        {
            points[0] = Anchor;
            if (pinned > 0) points[pinned] = hands;
            for (int i = 0; i < Segments; i++)
            {
                Vector3 a = points[i], b = points[i + 1];
                Vector3 d = b - a;
                float distance = d.magnitude;
                if (distance < 0.0001f) continue;
                float error = (distance - restLength[i]) / distance;
                bool fixA = i == 0 || i == pinned, fixB = i + 1 == pinned;
                if (fixA && fixB) continue;
                if (fixA) points[i + 1] = b - d * error;
                else if (fixB) points[i] = a + d * error;
                else
                {
                    points[i] = a + d * (error * 0.5f);
                    points[i + 1] = b - d * (error * 0.5f);
                }
            }
            if (pinned > 0) KeepOutOfBody(hands, pinned);
        }
        points[0] = Anchor;
        if (pinned > 0) points[pinned] = hands;
    }

    // The rope below the hands never goes through the body hanging under them: points inside the
    // body's capsule move to its surface, on the front (the side facing Forward).
    private void KeepOutOfBody(Vector3 hands, int pinned)
    {
        float r = BodyRadius + radius + 0.08f;
        Vector3 top = hands - Vector3.up * 0.1f, bottom = hands - Vector3.up * Mathf.Max(0.3f, BodyHeight - r);
        Vector3 front = Forward;
        for (int i = pinned + 1; i <= Segments; i++)
        {
            Vector3 p = points[i];
            float y = Mathf.Clamp(p.y, bottom.y, top.y);
            Vector3 c = new Vector3(hands.x, y, hands.z);
            Vector3 d = p - c;
            if (d.sqrMagnitude >= r * r) continue;
            d.y = 0f;
            Vector3 dir = d.sqrMagnitude > 0.0001f ? d.normalized : front;
            dir = (dir + front * 0.75f).normalized;
            points[i] = new Vector3(c.x, p.y, c.z) + dir * r;
        }
    }

    private void DrawTube()
    {
        if (tube == null) return;
        Vector3 side = Vector3.Cross(Vector3.up, Forward);
        for (int i = 0; i <= Segments; i++)
        {
            Vector3 along = i < Segments ? points[i + 1] - points[i] : points[i] - points[i - 1];
            if (along.sqrMagnitude < 0.000001f) along = Vector3.down;
            along.Normalize();
            Vector3 right = Vector3.Cross(along, Forward);
            if (right.sqrMagnitude < 0.0001f) right = side;
            right.Normalize();
            Vector3 up = Vector3.Cross(right, along);
            Vector3 centre = transform.InverseTransformPoint(points[i]);
            float r = radius * (i == Segments ? 0.8f : 1f);
            for (int s = 0; s < Sides; s++)
            {
                float a = s * Mathf.PI * 2f / Sides;
                Vector3 normal = right * Mathf.Cos(a) + up * Mathf.Sin(a);
                Vector3 localNormal = transform.InverseTransformDirection(normal);
                tubeVertices[i * Sides + s] = centre + localNormal * r;
                tubeNormals[i * Sides + s] = localNormal;
            }
        }
        tube.vertices = tubeVertices;
        tube.normals = tubeNormals;
        tube.RecalculateBounds();
    }

    // A rider at "along" metres sits on the rope there, turned with the rope's direction.
    private void PlaceRiders()
    {
        foreach (var (part, along, offset, rotation) in riders)
        {
            if (part == null) continue;
            float f = along / length * Segments;
            int i = Mathf.Clamp(Mathf.FloorToInt(f), 0, Segments - 1);
            Vector3 a = points[i], b = points[i + 1];
            Vector3 at = Vector3.Lerp(a, b, f - i);
            Vector3 dir = b - a;
            Quaternion bend = dir.sqrMagnitude > 0.000001f
                ? Quaternion.FromToRotation(swing.rotation * Vector3.down, dir.normalized) * swing.rotation
                : swing.rotation;
            part.SetPositionAndRotation(at + bend * offset, bend * rotation);
        }
    }

    private void OnDestroy()
    {
        if (tube != null) Destroy(tube);
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = new Color(0.3f, 0.8f, 0.3f, 0.8f);
        Gizmos.DrawLine(Anchor, PointAt(length, Angle));
        Gizmos.DrawWireSphere(PointAt(length, Angle), 0.3f);
    }
}
