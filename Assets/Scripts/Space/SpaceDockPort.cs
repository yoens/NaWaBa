using UnityEngine;

// The spinning station's docking port (우주 1, 2026-12-08): a slot on the hub that turns with the
// station. Its clamp lights tell how well the craft's roll lines up with the slot while docking:
// green = lined up, amber = near, red = off (dark when not docking). Runs on every PC (reads
// SpaceCraftRide.DockRoll), so web video and game players see the same lights.
public class SpaceDockPort : MonoBehaviour
{
    [SerializeField] private Renderer[] lights = new Renderer[0];
    [SerializeField] private Material idle, off, near, lined;
    [SerializeField] private float linedUp = 12f, nearly = 30f;

    public void Configure(Renderer[] clampLights, Material idleMat, Material offMat, Material nearMat, Material linedMat)
    {
        lights = clampLights;
        idle = idleMat; off = offMat; near = nearMat; lined = linedMat;
    }

    // The slot's turn round the lane (degrees, + = anticlockwise seen from behind), from the
    // station's unturned parent.
    public float Angle
    {
        get
        {
            Transform frame = transform.parent != null ? transform.parent : transform;
            return Vector3.SignedAngle(frame.right, transform.right, frame.forward);
        }
    }

    // The slot looks the same turned half round: the difference folded into -90 .. 90.
    public static float Difference(float craftRoll, float slotAngle)
    {
        float d = Mathf.DeltaAngle(craftRoll, slotAngle);
        if (d > 90f) d -= 180f;
        else if (d < -90f) d += 180f;
        return d;
    }

    private void LateUpdate()
    {
        Material m = idle;
        if (SpaceCraftRide.Docking)
        {
            float d = Mathf.Abs(Difference(SpaceCraftRide.DockRoll, Angle));
            m = d < linedUp ? lined : d < nearly ? near : off;
        }
        foreach (Renderer r in lights)
            if (r != null && r.sharedMaterial != m) r.sharedMaterial = m;
    }
}
