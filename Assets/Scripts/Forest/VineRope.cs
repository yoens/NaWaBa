using UnityEngine;

// One hanging vine in the vine canyon (숲 2). The object sits at the anchor (where the vine is
// tied to the branch); the vine hangs down and swings in the plane of the object's forward
// (+Z = the way through the canyon). "Swing" is the child that is turned (the rope model and
// leaves are under it, the rope runs down its -Y).
// The stage controller does the swinging while someone holds on; alone it sways a little.
public class VineRope : MonoBehaviour
{
    [SerializeField, Min(1f)] private float length = 5f;
    [SerializeField] private Transform swing;
    [Tooltip("Sway when nobody holds it (degrees).")]
    [SerializeField, Range(0f, 15f)] private float idleSway = 4f;
    [Tooltip("Lowest part of the vine that can be caught (0 = from the anchor, 1 = only the tip).")]
    [SerializeField, Range(0f, 0.9f)] private float catchFrom = 0.35f;

    private float phase;

    public float Length => length;
    public float Angle { get; set; }          // radians, + towards Forward
    public bool Held { get; set; }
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

    private void Update()
    {
        if (!Held && !Frozen)
            Angle = Mathf.Sin(Time.time * 1.3f + phase) * idleSway * Mathf.Deg2Rad;
        if (swing != null) swing.localRotation = Quaternion.Euler(-Angle * Mathf.Rad2Deg, 0f, 0f);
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

    private void OnDrawGizmos()
    {
        Gizmos.color = new Color(0.3f, 0.8f, 0.3f, 0.8f);
        Gizmos.DrawLine(Anchor, PointAt(length, Angle));
        Gizmos.DrawWireSphere(PointAt(length, Angle), 0.3f);
    }
}
