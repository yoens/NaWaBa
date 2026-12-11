using System.Collections.Generic;
using UnityEngine;

// The camera of a space stage, on every PC (not a stage controller: it stays on on a game player's
// PC, so the runner sees the same view):
//   Follow - the usual follow camera, its turn locked to "facing" (the craft looks down its lane),
//            at a set tilt and distance;
//   Side   - a fixed side view into the rooms (the gravity rooms are a 2D puzzle): the camera looks
//            along -facing.right ... from "side" metres at the nearest room centre (or the player
//            between rooms). Steering stays camera-relative: D = screen right. The shown
//            character's model is drawn smaller (sideScale, play feedback 2026-12-08: at full size
//            its head stuck out of the 1.2 m cells; the collider already fits a cell).
// The host's stage switches it off for its intro / outro shots (Hold).
// Follow near a wreck wall (2026-12-10, "the view through the holes feels off"): the camera eases in
// low behind the craft as it nears a wall, follows it through the hole and eases back out once the
// wall is behind, so the next hole shows from afar. A wall still between the camera and the craft
// for a moment is hidden (only then).
// Follow while the debris craft docks (SpaceCraftRide.Docking): closer, flatter, and rolled with the
// craft round the lane - lined up with the spinning station, the station stands still on screen
// and the stars turn.
[DefaultExecutionOrder(200)]
public class SpaceViewLock : MonoBehaviour
{
    public enum Mode { Follow, Side }

    [SerializeField] private Mode mode = Mode.Follow;
    [Tooltip("Follow: the camera looks along its +Z. Side: the rooms' frame (+Z = screen right, camera on +X).")]
    [SerializeField] private Transform facing;
    [SerializeField] private float pitch = 16f;
    [SerializeField] private float distance = 9f;
    [Tooltip("Side: room centres the view settles on.")]
    [SerializeField] private Transform[] rooms = new Transform[0];
    [SerializeField] private float roomReach = 6f;
    [SerializeField] private float height = 0.6f;
    [Tooltip("Side: the size the shown character's model is drawn at (its collider is unchanged).")]
    [SerializeField, Range(0.3f, 1f)] private float sideScale = 0.7f;
    [Header("Follow, docking")]
    [SerializeField] private float dockPitch = 6f;
    [SerializeField] private float dockDistance = 7f;
    [Header("Follow, through a wreck wall's hole")]
    [SerializeField] private float wallDistance = 4.5f;
    [SerializeField] private float wallPitch = 4f;
    [Tooltip("The craft this far before a wall (m): the camera starts closing in / is in close.")]
    [SerializeField] private float wallApproach = 14f;
    [SerializeField] private float wallClose = 5f;
    [Tooltip("The craft this far past a wall (m): the camera starts easing back / is back out.")]
    [SerializeField] private float wallLeave = 6f;
    [SerializeField] private float wallClear = 16f;
    [SerializeField] private float ease = 3f;

    private ClimbCameraController follow;
    private Vector3 focus;
    private bool focusSet;
    private Transform scaled;
    private Vector3 scaledRest;
    private readonly List<WreckWall> wreckWalls = new List<WreckWall>();

    private sealed class WreckWall
    {
        internal readonly Transform frame;
        private readonly Renderer[] panels;
        private bool hidden;

        internal WreckWall(Transform wall)
        {
            frame = wall;
            panels = System.Array.FindAll(wall.GetComponentsInChildren<Renderer>(true), r => !r.forceRenderingOff);
        }

        internal void Hide(bool value)
        {
            if (hidden == value) return;
            hidden = value;
            foreach (Renderer panel in panels)
                if (panel != null) panel.forceRenderingOff = value;
        }
    }

    private void Start()
    {
        if (mode != Mode.Follow || facing == null) return;
        // Both the saved course and the builder put the moving aperture frame under its wall.
        foreach (Transform wall in facing)
            if (wall.GetComponent<SpaceHazard>() != null && wall.Find("Hole Frame") != null)
                wreckWalls.Add(new WreckWall(wall));
    }

    public bool Hold { get; set; }

    public void Configure(Mode viewMode, Transform frame, float tilt, float dist, Transform[] roomCentres)
    {
        mode = viewMode;
        facing = frame;
        pitch = tilt;
        distance = dist;
        rooms = roomCentres ?? new Transform[0];
    }

    private ClimbCameraController Follow
    {
        get
        {
            if (follow == null) follow = FindFirstObjectByType<ClimbCameraController>();
            return follow;
        }
    }

    private void LateUpdate()
    {
        ClimbCameraController cam = Follow;
        if (cam == null || facing == null || Hold || StageSceneLoader.ResultShowing) return;
        if (mode == Mode.Follow)
        {
            bool docking = SpaceCraftRide.Docking;
            Transform craft = ShownCharacter.Current;
            float near = docking ? 0f : WallNearness(craft);
            float wantPitch = docking ? dockPitch : Mathf.Lerp(pitch, wallPitch, near);
            float wantDistance = docking ? dockDistance : Mathf.Lerp(distance, wallDistance, near);
            float k = 1f - Mathf.Exp(-ease * Time.deltaTime);
            cam.Yaw = facing.eulerAngles.y;
            cam.Pitch = Mathf.Lerp(cam.Pitch, wantPitch, k);
            cam.Distance = Mathf.Lerp(cam.Distance, wantDistance, k);
            foreach (WreckWall wall in wreckWalls)
            {
                // Keep the next aperture visible. Only suppress the wall behind the ship
                // until the trailing camera clears its panels and warning lights.
                wall.Hide(craft != null && wall.frame.InverseTransformPoint(craft.position).z >= 0.25f &&
                    wall.frame.InverseTransformPoint(cam.transform.position).z <= 0.5f);
            }
            if (docking && craft != null)
                cam.transform.RotateAround(craft.position + Vector3.up * 1f, facing.forward, SpaceCraftRide.DockRoll);
            return;
        }

        // Side: steering looks into the rooms (W = into the room, D = screen right).
        ScaleModel(ShownCharacter.Current);
        Vector3 into = -facing.right;
        cam.Yaw = Quaternion.LookRotation(into, Vector3.up).eulerAngles.y;
        Transform who = ShownCharacter.Current;
        if (who == null) return;
        Vector3 target = who.position + Vector3.up * 1f;
        float best = roomReach;
        foreach (Transform room in rooms)
        {
            if (room == null) continue;
            float d = Mathf.Abs(Vector3.Dot(who.position - room.position, facing.forward));
            if (d < best) { best = d; target = room.position; }
        }
        // Only along the rooms' line (no depth shake), a little above.
        Vector3 along = facing.forward;
        Vector3 basePoint = rooms.Length > 0 && rooms[0] != null ? rooms[0].position : facing.position;
        Vector3 wanted = basePoint + along * Vector3.Dot(target - basePoint, along);
        wanted.y = (rooms.Length > 0 && rooms[0] != null ? rooms[0].position.y : target.y) + height;
        focus = focusSet ? Vector3.Lerp(focus, wanted, 1f - Mathf.Exp(-4f * Time.deltaTime)) : wanted;
        focusSet = true;
        cam.transform.SetPositionAndRotation(focus + facing.right * distance, Quaternion.LookRotation(into, Vector3.up));
    }

    // 0 far from every wreck wall, 1 close before it until just past it (eased both ways).
    private float WallNearness(Transform craft)
    {
        if (craft == null) return 0f;
        float best = 0f;
        foreach (WreckWall wall in wreckWalls)
        {
            float dz = wall.frame.InverseTransformPoint(craft.position).z;
            float t = dz < 0f
                ? Mathf.InverseLerp(-wallApproach, -wallClose, dz)
                : 1f - Mathf.InverseLerp(wallLeave, wallClear, dz);
            best = Mathf.Max(best, Mathf.SmoothStep(0f, 1f, t));
        }
        return best;
    }

    // The model (the Animator's object under the character) drawn at sideScale, round its feet.
    private void ScaleModel(Transform who)
    {
        Animator animator = who != null ? who.GetComponentInChildren<Animator>() : null;
        Transform model = animator != null && animator.transform != who ? animator.transform : null;
        if (model != scaled)
        {
            Unscale();
            scaled = model;
            if (scaled != null) scaledRest = scaled.localScale;
        }
        if (scaled != null) scaled.localScale = scaledRest * sideScale;
    }

    private void Unscale()
    {
        if (scaled != null) scaled.localScale = scaledRest;
        scaled = null;
    }

    private void OnDisable()
    {
        foreach (WreckWall wall in wreckWalls) wall.Hide(false);
        Unscale();
    }
}
