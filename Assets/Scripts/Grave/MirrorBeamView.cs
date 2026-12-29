using System.Collections.Generic;
using UnityEngine;

// The light of a mirror room is a ribbon turned to the camera: where it passed right by the lens it
// covered a third of the picture. Near the camera it gets thinner, so it never looks wider than a
// beam a couple of metres away. After the cameras. Added by MirrorRoom, on every PC.
[DefaultExecutionOrder(350)]
public sealed class MirrorBeamView : MonoBehaviour
{
    private const float WidthPerMetre = 0.035f, Thinnest = 0.004f;
    private const float Reach = 4f, Step = 0.25f;       // finer pieces this near to the camera

    private LineRenderer line;
    private float usual;
    private Camera cam;
    private List<Vector3> corners;
    private readonly List<Vector3> points = new List<Vector3>();

    public static MirrorBeamView For(LineRenderer beam)
    {
        MirrorBeamView view = beam.gameObject.AddComponent<MirrorBeamView>();
        view.line = beam;
        view.usual = beam.widthMultiplier;
        return view;
    }

    public void Show(List<Vector3> path) => corners = path;

    private void LateUpdate()
    {
        if (line == null || corners == null) return;
        if (cam == null || !cam.isActiveAndEnabled) cam = Camera.main;
        if (cam == null || corners.Count < 2)
        {
            Set(corners);
            line.widthCurve = AnimationCurve.Constant(0f, 1f, 1f);
            return;
        }
        Vector3 eye = cam.transform.position;
        points.Clear();
        for (int i = 0; i + 1 < corners.Count; i++)
        {
            Vector3 a = corners[i], way = corners[i + 1] - a;
            float length = way.magnitude;
            points.Add(a);
            if (length < 0.01f) continue;
            Vector3 dir = way / length;
            float middle = Vector3.Dot(eye - a, dir);
            if ((a + dir * Mathf.Clamp(middle, 0f, length) - eye).sqrMagnitude > Reach * Reach) continue;
            float to = Mathf.Min(length - 0.05f, middle + Reach);
            for (float at = Mathf.Max(0.05f, middle - Reach); at < to; at += Step) points.Add(a + dir * at);
        }
        points.Add(corners[corners.Count - 1]);
        Set(points);

        float total = 0f;
        for (int i = 1; i < points.Count; i++) total += Vector3.Distance(points[i - 1], points[i]);
        var keys = new Keyframe[points.Count];
        float gone = 0f;
        for (int i = 0; i < points.Count; i++)
        {
            if (i > 0) gone += Vector3.Distance(points[i - 1], points[i]);
            float wide = Mathf.Clamp(Vector3.Distance(eye, points[i]) * WidthPerMetre, Thinnest, usual);
            keys[i] = new Keyframe(total > 0f ? gone / total : 0f, wide / usual);
        }
        var curve = new AnimationCurve(keys);
        for (int i = 0; i < curve.length; i++)
        {   // straight between the points
            Keyframe k = curve[i];
            k.inTangent = i > 0 ? Slope(curve[i - 1], k) : 0f;
            k.outTangent = i + 1 < curve.length ? Slope(k, curve[i + 1]) : 0f;
            curve.MoveKey(i, k);
        }
        line.widthCurve = curve;
    }

    private static float Slope(Keyframe a, Keyframe b) => (b.value - a.value) / Mathf.Max(0.00001f, b.time - a.time);

    private void Set(List<Vector3> path)
    {
        line.positionCount = path.Count;
        for (int i = 0; i < path.Count; i++) line.SetPosition(i, path[i]);
    }
}
