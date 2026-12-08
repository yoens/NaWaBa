using UnityEngine;

// The observatory telescope (우주 4): a carriage on a rail along the window with an eyepiece that
// goes up and down. Walking onto it looks through it (the host's stage decides; game players' PCs
// get it from SpaceObservatoryVisualSync): the camera sits at the eyepiece and looks at the
// constellation being solved, narrower. A / D slide it (Along 0..1), W / S raise it (Height 0..1).
[DefaultExecutionOrder(300)]
public class SpaceTelescope : MonoBehaviour
{
    [SerializeField] private Transform railStart, railEnd;
    [SerializeField] private Transform carriage, mast, tube;
    [SerializeField] private float eyeLow = 1.3f, eyeHigh = 3.3f;
    [SerializeField] private float fieldOfView = 34f;
    [SerializeField] private StarPattern[] patterns = new StarPattern[0];

    private Camera cam;
    private float normalFov = -1f;

    public float Along { get; set; } = 0.5f;
    public float Height { get; set; } = 0.3f;
    public bool InUse { get; set; }
    public int Pattern { get; set; }

    public float RailLength => railStart != null && railEnd != null ? Vector3.Distance(railStart.position, railEnd.position) : 1f;
    public float Rise => eyeHigh - eyeLow;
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

    public Vector3 Base => Vector3.Lerp(railStart.position, railEnd.position, Mathf.Clamp01(Along));
    public Vector3 Eye => Base + Vector3.up * Mathf.Lerp(eyeLow, eyeHigh, Mathf.Clamp01(Height));

    // Where the character stands at it (behind the eyepiece, on the room side).
    public Vector3 Seat => Base - railStart.forward * 0.9f;

    // The eye for a rail position (the builder puts each constellation's view point on the rail).
    public Vector3 EyeAt(float along, float height) =>
        Vector3.Lerp(railStart.position, railEnd.position, along) + Vector3.up * Mathf.Lerp(eyeLow, eyeHigh, height);

    private StarPattern Current => patterns.Length == 0 ? null : patterns[Mathf.Clamp(Pattern, 0, patterns.Length - 1)];

    private void LateUpdate()
    {
        if (railStart == null || railEnd == null) return;
        if (carriage != null) carriage.position = Base;
        if (mast != null)
        {
            float h = Mathf.Lerp(eyeLow, eyeHigh, Mathf.Clamp01(Height));
            mast.position = Base + Vector3.up * (h * 0.5f);
            mast.localScale = new Vector3(mast.localScale.x, h, mast.localScale.z);
        }
        StarPattern p = Current;
        if (tube != null)
        {
            tube.position = Eye;
            if (p != null) tube.rotation = Quaternion.LookRotation(p.Centre - Eye, Vector3.up);
        }

        if (cam == null) cam = Camera.main;
        if (cam == null) return;
        if (normalFov < 0f) normalFov = cam.fieldOfView;
        if (!InUse || p == null || StageSceneLoader.ResultShowing)
        {
            if (cam.fieldOfView != normalFov) cam.fieldOfView = normalFov;
            return;
        }
        cam.fieldOfView = fieldOfView;
        cam.transform.SetPositionAndRotation(Eye, Quaternion.LookRotation(p.Centre - Eye, Vector3.up));
    }
}
