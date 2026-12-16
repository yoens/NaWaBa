using UnityEngine;

// A raised floor button that goes down when stepped on and comes back up afterwards.
// The cap is a child that sticks out of the floor (its placed position = up). The owner calls
// SetHeld(true) while someone stands on it (it stays down) and Press() for a short push.
// Used by stage 3's memory plates (MemoryPlate) and the forest vault's buttons.
public class PressButton : MonoBehaviour
{
    [SerializeField] private Transform cap;
    [SerializeField, Min(0.01f)] private float depth = 0.12f;
    [SerializeField, Min(0.01f)] private float downTime = 0.06f;
    [SerializeField, Min(0.01f)] private float upTime = 0.2f;
    [Tooltip("A press keeps it down at least this long (so a quick step is seen).")]
    [SerializeField, Min(0f)] private float minDown = 0.18f;

    private Vector3 home;
    private bool homeKnown, held;
    private float t, downUntil;
    private MeshFilter face;
    private Mesh support;
    private bool round;

    public Transform Cap => cap;
    public bool IsDown => t > 0.5f;

    public void Configure(Transform capPart, float pressDepth, MeshFilter surface = null)
    {
        cap = capPart;
        depth = pressDepth;
        face = surface;
        homeKnown = false;
        EnsureHome();
    }

    private void Awake() => EnsureHome();

    private void EnsureHome()
    {
        if (homeKnown || cap == null) return;
        home = cap.localPosition;
        homeKnown = true;
        if (Application.isPlaying && support == null)
            BuildSurface();
    }

    private void BuildSurface()
    {
        if (face == null) face = cap.GetComponent<MeshFilter>();
        if (face == null || face.sharedMesh == null) return;
        Bounds bounds = face.sharedMesh.bounds;
        round = face.sharedMesh.name == "Cylinder";
        int sides = round ? 24 : 4;
        var vertices = new Vector3[sides * 2];
        var triangles = new int[(sides - 2) * 6 + sides * 6];
        Transform frame = face.transform;
        float height = Mathf.Max(depth + 0.12f, bounds.size.y * frame.TransformVector(Vector3.up).magnitude);
        float approach = height * 1.45f;
        Vector3 bevel = new Vector3(approach / frame.TransformVector(Vector3.right).magnitude,
            height / frame.TransformVector(Vector3.up).magnitude, approach / frame.TransformVector(Vector3.forward).magnitude);
        int index = 0;
        for (int i = 0; i < sides; i++)
        {
            float angle = (i + (round ? 0f : 0.5f)) * Mathf.PI * 2f / sides;
            float x = Mathf.Sin(angle), z = Mathf.Cos(angle);
            if (!round) { x = Mathf.Sign(x); z = Mathf.Sign(z); }
            vertices[i] = new Vector3(bounds.center.x + x * bounds.extents.x, bounds.max.y,
                bounds.center.z + z * bounds.extents.z);
            vertices[sides + i] = vertices[i] + new Vector3(x * bevel.x, -bevel.y, z * bevel.z);
            int next = (i + 1) % sides;
            Triangle(i, sides + next, next);
            Triangle(i, sides + i, sides + next);
            if (i > 0 && i < sides - 1)
            {
                Triangle(0, i, next);
                Triangle(sides, sides + next, sides + i);
            }
        }
        support = new Mesh { name = "Button walkable surface", vertices = vertices, triangles = triangles };
        var surface = new GameObject("Button ground");
        surface.transform.SetParent(frame, false);
        surface.layer = LayerMask.NameToLayer("Ground");
        var collider = surface.AddComponent<MeshCollider>();
        collider.sharedMesh = support;
        collider.convex = true;
        void Triangle(int a, int b, int c)
        {
            triangles[index++] = a;
            triangles[index++] = b;
            triangles[index++] = c;
        }
    }

    internal bool AboveFace(Vector3 position)
    {
        if (face == null) return true;
        Bounds bounds = face.sharedMesh.bounds;
        Vector3 point = face.transform.InverseTransformPoint(position) - bounds.center;
        float x = point.x / bounds.extents.x, z = point.z / bounds.extents.z;
        return round ? x * x + z * z <= 1f : Mathf.Abs(x) <= 1f && Mathf.Abs(z) <= 1f;
    }

    private void OnDestroy() { if (support != null) Destroy(support); }

    public void Press()
    {
        if (!IsDown && !held) NaWaBaAudio.PlayAt(NaWaBaSfx.Button, transform.position);
        Pulse();
    }

    internal void Pulse() => downUntil = Time.time + Mathf.Max(minDown, DownDuration + Time.fixedDeltaTime);
    private float DownDuration => Mathf.Max(downTime, Mathf.Sqrt(6f * depth / 9.81f));

    public void SetHeld(bool value) => held = value;

    private void FixedUpdate()
    {
        if (cap == null) return;
        EnsureHome();
        bool down = held || Time.time < downUntil;
        // Ease in slowly enough for a standing body to follow the descending surface under gravity.
        float travelTime = down ? DownDuration : upTime;
        t = Mathf.MoveTowards(t, down ? 1f : 0f, Time.fixedDeltaTime / travelTime);
        float e = t * t * (3f - 2f * t);
        cap.localPosition = home + Vector3.down * (depth * e);
    }
}

// When a floor button / plate is pressed (user request 2026-12-02: walking over buttons pressed
// them too easily): only by landing on it - after a jump or a drop (ClimbActorController.LandedAt),
// once per landing. Walking onto it does nothing and does not push the cap down either; after a
// press the cap stays down while the player stands on it. Call Stay from OnTriggerStay and Exit
// from OnTriggerExit.
public sealed class LandingPress
{
    private const float Window = 0.2f;   // the landing counts this long (the trigger sees it a step later)
    private float handledLanding = -10f;
    private bool down;

    public bool Held => down;

    // True once for each landing on it.
    public bool Stay(ClimbActorController actor, PressButton button = null)
    {
        if (actor == null) return false;
        bool grounded = actor.IsGrounded && !actor.Frozen;
        bool onFace = button == null || button.AboveFace(actor.transform.position);
        bool landed = grounded && onFace && actor.LandedAt > handledLanding && Time.time - actor.LandedAt <= Window
            && (button == null || button.AboveFace(actor.LandingPosition));
        if (landed)
        {
            handledLanding = actor.LandedAt;
            down = true;
        }
        else if (!grounded || !onFace) down = false;
        return landed;
    }

    public void Exit() => down = false;
}
