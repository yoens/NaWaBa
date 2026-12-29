using System.Collections.Generic;
using UnityEngine;

// Water chamber: while an elephant is steered the camera stands above and behind it, over the
// chamber's south wall, with that wall and the roof out of the picture, so the trunk, the jet and all three jars
// are in view. Eases in from the follow camera and back. Added by TempleTowerView on every PC.
[DefaultExecutionOrder(300)]
public sealed class TempleElephantView : MonoBehaviour
{
    private const float Seconds = .7f, FieldOfView = 52f;
    private static readonly Vector3 Behind = new Vector3(0,9f,14.4f), LookAt = new Vector3(0,.6f,23.4f);

    public int Lane { get; set; } = -1;
    private int shown;
    private float blend, usualFov;
    private bool overhead;
    private Camera cam;
    private readonly List<Renderer> hidden = new List<Renderer>();

    private void LateUpdate()
    {
        bool on = Lane >= 0 && !StageSceneLoader.ResultShowing;
        if (on) shown = Lane;
        blend = Mathf.MoveTowards(blend,on ? 1 : 0,Time.deltaTime / Seconds);
        if (blend <= 0) { Restore(); return; }
        if (cam == null) cam = Camera.main;
        if (cam == null) return;
        if (!overhead) Hide();
        float k = Mathf.SmoothStep(0,1,blend);
        Vector3 side = Vector3.right * TempleTowerView.StoneX[shown];
        Vector3 position = transform.TransformPoint(Behind + side);
        Quaternion rotation = Quaternion.LookRotation(transform.TransformPoint(LookAt + side) - position,Vector3.up);
        cam.transform.SetPositionAndRotation(Vector3.Lerp(cam.transform.position,position,k),Quaternion.Slerp(cam.transform.rotation,rotation,k));
        cam.fieldOfView = Mathf.Lerp(usualFov,FieldOfView,k);
    }

    // Everything on and above the water chamber's roof, and its south wall (in front of the elephants).
    private void Hide()
    {
        overhead = true;
        usualFov = cam.fieldOfView;
        foreach (Renderer r in GetComponentsInChildren<Renderer>())
        {
            if (r.forceRenderingOff) continue;
            Vector3 p = transform.InverseTransformPoint(r.bounds.center);
            if (p.x < 12 || p.x > 32 || p.z < 13 || p.z > 32 || p.y > 12) continue;
            if (p.y < TempleTowerView.RoofBottom - .1f && (p.z > 16.2f || p.y < .5f)) continue;
            r.forceRenderingOff = true;
            hidden.Add(r);
        }
    }

    private void Restore()
    {
        if (!overhead) return;
        overhead = false;
        if (cam != null) cam.fieldOfView = usualFov;
        foreach (Renderer r in hidden) if (r != null) r.forceRenderingOff = false;
        hidden.Clear();
    }

    private void OnDisable() { blend = 0; Restore(); }
}
