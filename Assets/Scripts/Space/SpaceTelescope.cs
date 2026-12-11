using UnityEngine;

// A fixed eyepiece pans in azimuth and elevation. Both the chart and the camera use this frame.
[DefaultExecutionOrder(300)]
public class SpaceTelescope : MonoBehaviour
{
    [SerializeField] private Transform railStart, railEnd;
    [SerializeField] private Transform carriage, mast, tube;
    [SerializeField] private float eyeLow = 1.3f, eyeHigh = 3.3f;
    [SerializeField] private float fieldOfView = 34f;
    [SerializeField] private StarPattern[] patterns = new StarPattern[0];

    private Camera cam;
    private float normalFov, normalNear;
    private bool usingLens;

    private void OnDisable() => RestoreLens();

    private void RestoreLens()
    {
        if (usingLens && cam != null)
        {
            cam.fieldOfView = normalFov;
            cam.nearClipPlane = normalNear;
        }
        if (usingLens)
        {
            foreach (var body in foregroundBodies) if (body != null) body.forceRenderingOff = false;
            foreach (var pattern in patterns) if (pattern != null) pattern.SetLensView(false);
        }
        usingLens = false;
    }

    public float Along { get; set; } = 0.5f;
    public float Height { get; set; } = 0.3f;
    public bool InUse { get; set; }
    public const float MinAzimuth = -56f, MaxAzimuth = 56f, MinElevation = -6f, MaxElevation = 58f;
    public Vector2 Heading => new Vector2(Mathf.Lerp(MinAzimuth, MaxAzimuth, Along), Mathf.Lerp(MinElevation, MaxElevation, Height));
    public Quaternion Aim => transform.rotation * Quaternion.Euler(-Heading.y, Heading.x, 0f);
    public Vector2 Coordinates(Vector3 worldDirection)
    {
        Vector3 d = transform.InverseTransformDirection(worldDirection.normalized);
        return new Vector2(Mathf.Atan2(d.x, d.z), Mathf.Asin(Mathf.Clamp(d.y, -1f, 1f))) * Mathf.Rad2Deg;
    }

    private Renderer[] foregroundBodies;
    private void Awake()
    {
        var bodies = new System.Collections.Generic.List<Renderer>();
        foreach (var root in gameObject.scene.GetRootGameObjects())
        {
            var field = root.GetComponentInChildren<SpaceStarfield>(true);
            if (field == null) continue;
            foreach (Transform body in field.transform.parent)
                if (body != field.transform && body.TryGetComponent(out Renderer r) && !r.forceRenderingOff) bodies.Add(r);
        }
        foregroundBodies = bodies.ToArray();
        foreach (var pattern in patterns) pattern.Prepare(Eye);
    }

    public StarPattern[] Patterns => patterns;

    public void Configure(Transform start, Transform end, Transform carriageModel, Transform mastModel, Transform tubeModel,
        float low, float high, StarPattern[] constellations)
    {
        railStart = start;
        railEnd = end;
        carriage = carriageModel;
        mast = mastModel;
        tube = tubeModel;
        eyeLow = low;
        eyeHigh = high;
        patterns = constellations;
    }

    public Vector3 Base => Vector3.Lerp(railStart.position, railEnd.position, 0.5f);
    public Vector3 Eye => Base + Vector3.up * Mathf.Lerp(eyeLow, eyeHigh, 0.5f);

    // Where the character stands at it (behind the eyepiece, on the room side).
    public Vector3 Seat => Base - railStart.forward * 0.9f;

    private void LateUpdate()
    {
        if (railStart == null || railEnd == null) return;
        if (carriage != null) carriage.position = Base;
        if (mast != null)
        {
            float h = Mathf.Lerp(eyeLow, eyeHigh, 0.5f);
            mast.position = Base + Vector3.up * (h * 0.5f);
            mast.localScale = new Vector3(mast.localScale.x, h, mast.localScale.z);
        }
        if (tube != null)
        {
            tube.position = Eye;
            tube.rotation = Aim;
        }

        if (cam == null) cam = Camera.main;
        if (cam == null) return;
        if (!InUse || StageSceneLoader.ResultShowing)
        {
            RestoreLens();
            return;
        }
        if (!usingLens)
        {
            normalFov = cam.fieldOfView;
            normalNear = cam.nearClipPlane;
            foreach (var body in foregroundBodies) body.forceRenderingOff = true;
            foreach (var pattern in patterns) pattern.SetLensView(true);
            usingLens = true;
        }
        // Keep the calibrated eye position while looking past the tube and window frame.
        cam.nearClipPlane = Mathf.Max(normalNear, 4f);
        cam.fieldOfView = fieldOfView * 0.55f;
        cam.transform.SetPositionAndRotation(Eye, Aim);
    }
}
