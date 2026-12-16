using UnityEngine;

// A leaf or a twig drifting down the river (region 3 · game 1), only to show the current. It
// follows its lane at the lane's current and starts the lane again at the end. No hit.
// Stops while the stage is paused (handoff).
public class RiverFloater : MonoBehaviour
{
    [SerializeField] private int lane;
    [SerializeField] private float distance;
    [SerializeField] private float lateral;
    [SerializeField, Range(0.3f, 1.5f)] private float speedFactor = 0.9f;
    [SerializeField] private float spin = 30f;   // degrees per second

    private RiverCourse course;
    private float yaw;
    private bool twig, touchingBoat;

    internal void CheckBoatContact(Transform boat, float radius, float halfLength)
    {
        if (!twig) return;
        Vector3 delta = transform.position - boat.position;
        delta.y = 0f;
        Vector3 forward = Vector3.ProjectOnPlane(boat.forward, Vector3.up).normalized;
        Vector3 along = forward * Mathf.Clamp(Vector3.Dot(delta, forward), -halfLength, halfLength);
        bool touching = (delta - along).sqrMagnitude <= (radius + .3f) * (radius + .3f);
        if (touching && !touchingBoat) NaWaBaAudio.Cue("Boat_Hit_Log", null, 1f);
        touchingBoat = touching;
    }

    public bool Paused { get; set; }

    public void Configure(int onLane, float s, float sideways, float factor, float turn)
    {
        lane = onLane;
        distance = s;
        lateral = sideways;
        speedFactor = factor;
        spin = turn;
    }

    private void Awake()
    {
        twig = transform.childCount > 0 && transform.Find("Leaf") == null;
        course = GetComponentInParent<RiverCourse>();
        yaw = transform.localEulerAngles.y;
    }

    private void Update()
    {
        if (course == null || !course.IsValid) return;
        RiverCourse.Lane l = course.Get(lane);
        if (!Paused)
        {
            distance += RiverCourse.CurrentSpeed * speedFactor * Time.deltaTime;
            if (distance > l.Length) distance -= l.Length;
            yaw += spin * Time.deltaTime;
        }
        Vector3 c = course.Sample(lane, distance, out Vector3 tangent, out float halfWidth);
        float side = Mathf.Clamp(lateral, -(halfWidth - 0.5f), halfWidth - 0.5f);
        course.KeepOffIsland(lane, distance, ref side, lateral, 0.6f);
        Vector3 local = c + RiverCourse.Right(tangent) * side + Vector3.up * 0.04f;
        transform.SetPositionAndRotation(course.transform.TransformPoint(local),
            course.transform.rotation * Quaternion.Euler(0f, yaw, 0f));
    }
}
