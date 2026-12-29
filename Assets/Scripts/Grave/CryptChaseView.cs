using System.Collections.Generic;
using UnityEngine;

// Crypt descent, third person (user request 2026-12-29). The camera comes along the way the runner has
// just run, a few metres behind and above it, so in a turn or a drop it is always inside the passage
// and never swings into a wall. The same on every PC (host, its web picture, game players).
[DefaultExecutionOrder(100)]   // after the follow camera, whose picture it replaces
public sealed class CryptChaseView : MonoBehaviour
{
    private const float Behind = 3.4f, Above = 1.7f;      // metres along the way / over it
    private const float AimHeight = 0.9f, AimAhead = 1.2f;
    private const float RunFov = 68f, Step = 0.05f;

    private ClimbCameraController follow;
    private Camera cam;
    private Transform runner;
    private readonly List<Vector3> way = new List<Vector3>();   // newest last
    private Vector3 position, last;
    private float usualFov, speed, pulledIn;

    public static void Set(ClimbCameraController camera, bool on)
    {
        if (camera == null) return;
        CryptChaseView view = camera.GetComponent<CryptChaseView>();
        if (view == null)
        {
            if (!on) return;
            view = camera.gameObject.AddComponent<CryptChaseView>();
            view.follow = camera;
            view.cam = camera.GetComponent<Camera>();
            view.usualFov = view.cam.fieldOfView;
        }
        view.enabled = on;
    }

    private void LateUpdate()
    {
        Transform now = ShownCharacter.Current;
        if (now == null || !follow.enabled || StageSceneLoader.ResultShowing) return;
        float dt = Mathf.Max(0.0001f, Time.deltaTime);
        Vector3 at = now.position, ahead = now.forward;
        ahead.y = 0f;
        ahead.Normalize();

        // Another character, or back to the top for a new try: as if it had come straight here.
        bool snap = now != runner || (at - last).sqrMagnitude > 9f || way.Count == 0;
        speed = Mathf.Lerp(speed, snap ? 0f : (at - last).magnitude / dt, 1f - Mathf.Exp(-7f * dt));
        runner = now;
        last = at;
        if (snap)
        {
            way.Clear();
            way.Add(at - ahead * (Behind + 1f));
            way.Add(at);
            pulledIn = 0f;
        }
        else if ((at - way[way.Count - 1]).sqrMagnitude > Step * Step) way.Add(at);

        Vector3 pivot = at + Vector3.up * AimHeight;
        Vector3 wanted = PointBehind(at) + Vector3.up * Above;
        position = snap ? wanted : Vector3.Lerp(position, wanted, 1f - Mathf.Exp(-20f * dt));
        // A rock that still comes between: closer at once, back out softly.
        float range = Vector3.Distance(pivot, position);
        float need = range - Vector3.Distance(pivot, follow.ClearOfWalls(pivot, position));
        pulledIn = Mathf.Max(need, Mathf.MoveTowards(pulledIn, 0f, 3f * dt));
        Vector3 eye = Vector3.MoveTowards(position, pivot, Mathf.Min(pulledIn, range - 0.3f));

        // In a drop it looks at the runner, not past them, and tilts down as fast as they fall.
        float drop = Mathf.Clamp01((position.y - Above - at.y) / 1.5f);
        Quaternion look = Quaternion.LookRotation(pivot + ahead * (AimAhead * (1f - 0.6f * drop)) - eye);
        transform.SetPositionAndRotation(eye, snap ? look
            : Quaternion.Slerp(shown, look, 1f - Mathf.Exp(-Mathf.Lerp(12f, 40f, drop) * dt)));
        shown = transform.rotation;
        follow.Yaw = now.eulerAngles.y;      // what the other PCs are told
        cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, speed > 3f ? RunFov : usualFov, 1f - Mathf.Exp(-4f * dt));
    }
    private Quaternion shown = Quaternion.identity;

    // The place on the way "Behind" metres before the runner; what lies further back is dropped.
    private Vector3 PointBehind(Vector3 at)
    {
        float left = Behind;
        Vector3 from = at;
        for (int i = way.Count - 1; i >= 0; i--)
        {
            float length = Vector3.Distance(from, way[i]);
            if (length >= left)
            {
                Vector3 point = Vector3.MoveTowards(from, way[i], left);
                if (i > 0) way.RemoveRange(0, i);
                return point;
            }
            left -= length;
            from = way[i];
        }
        return from;
    }

    private void OnDisable()
    {
        if (cam != null) cam.fieldOfView = usualFov;
        runner = null;
    }
}
