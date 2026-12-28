using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// 우주 2 중력 전환실: the rooms are small, so the camera keeps its distance (ClimbCameraController.OpenView)
// and what stands in its way turns see-through (user request 2026-12-28), on every PC, also mid-turn:
//   - a room face the camera is beyond or right at, with everything mounted on it,
//   - a block or core between the camera and the runner or a core, or right in front of the lens.
// The station outside such a face (tunnels, corridor, next room) is not drawn, only its shadow.
// Looks only: colliders and rules are untouched. Put on the follow camera by GravityRoom.
[DefaultExecutionOrder(200)]   // after the room, its lamps and the camera have moved this frame
public sealed class GravitySeeThrough : MonoBehaviour
{
    private const float FaceAlpha = 0.07f, PieceAlpha = 0.16f;
    private const float FadeSpeed = 22f, ReturnSpeed = 6f;   // per second: out of the way at once, back softly
    private const float FaceMargin = 0.5f;     // a face fades when the camera is this close inside it
    private const float LensRange = 1.1f;      // pieces this close to the camera fade
    private const string TemplatePath = "NaWaBaSeeThrough";

    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");

    private sealed class Part
    {
        public Renderer renderer;
        public Material[] own;                 // the opaque materials while faded
        public ShadowCastingMode shadows;
        public bool isLabel;
        public float alpha = 1f;               // as last drawn
    }

    private sealed class Piece
    {
        public readonly List<Part> parts = new List<Part>();
        public int sides;                      // bit per room side it is on (0 = stands inside the room)
        public Transform box;                  // inside pieces: centre and turn, "half" cells wide
        public bool isCore;
        public float shown = 1f;               // 1 solid .. 0 fully see-through
    }

    private sealed class Room
    {
        public GravityRoom room;
        public readonly List<Piece> pieces = new List<Piece>();
    }

    private readonly List<Room> rooms = new List<Room>();
    private readonly List<Part> corridor = new List<Part>();
    private readonly HashSet<Part> hidden = new HashSet<Part>();
    private readonly Dictionary<Material, Material> ghosts = new Dictionary<Material, Material>();
    private readonly HashSet<Material> isGhost = new HashSet<Material>();
    private ClimbCameraController follow;
    private Room current;
    private Material template;
    private MaterialPropertyBlock block;
    private bool collected;

    internal static void Ensure(ClimbCameraController camera, GravityRoom room)
    {
        if (!camera.TryGetComponent(out GravitySeeThrough view))
        {
            view = camera.gameObject.AddComponent<GravitySeeThrough>();
            view.follow = camera;
        }
        view.rooms.Add(new Room { room = room });
    }

    private void Collect()
    {
        collected = true;
        template = Resources.Load<Material>(TemplatePath);
        block = new MaterialPropertyBlock();
        if (template == null) Debug.LogWarning("GravitySeeThrough: Resources/NaWaBaSeeThrough.mat is missing.", this);
        foreach (Room r in rooms) CollectRoom(r);
        if (rooms.Count == 0 || rooms[0].room.transform.parent == null) return;
        foreach (Renderer x in rooms[0].room.transform.parent.GetComponentsInChildren<Renderer>(true))
            if (x.GetComponentInParent<GravityRoom>(true) == null) corridor.Add(MakePart(x));
    }

    private static Part MakePart(Renderer x) => new Part
    {
        renderer = x, shadows = x.shadowCastingMode, isLabel = x.TryGetComponent(out TMPro.TMP_Text _)
    };

    private static void CollectRoom(Room r)
    {
        GravityRoom room = r.room;
        Transform frame = room.transform;
        var standing = new List<Piece>();
        foreach (Transform child in frame)
            if (child.name == "Block" || System.Array.IndexOf(room.Crates, child) >= 0)
            {
                var piece = new Piece { box = child, isCore = child.name != "Block" };
                foreach (Renderer x in child.GetComponentsInChildren<Renderer>(true)) piece.parts.Add(MakePart(x));
                standing.Add(piece);
                r.pieces.Add(piece);
            }
        var bySides = new Dictionary<int, Piece>();
        foreach (Renderer x in frame.GetComponentsInChildren<Renderer>(true))
        {
            if (x.TryGetComponent(out TMPro.TMP_SubMesh _)) continue;   // goes with its label
            if (standing.Exists(p => x.transform.IsChildOf(p.box))) continue;
            Vector3 at = frame.InverseTransformPoint(x.bounds.center);
            int sides = 0;
            for (int axis = 0; axis < 3; axis++)
                if (Mathf.Abs(at[axis]) > room.Half - 0.2f) sides |= 1 << (axis * 2 + (at[axis] > 0f ? 1 : 0));
            if (sides == 0)
            {
                // A pad on a block goes with the block.
                Piece near = standing.Find(p => !p.isCore &&
                    (frame.InverseTransformPoint(p.box.position) - at).magnitude < room.Cell * 0.75f);
                if (near != null) near.parts.Add(MakePart(x));
                continue;
            }
            if (!bySides.TryGetValue(sides, out Piece side))
            {
                bySides[sides] = side = new Piece { sides = sides };
                r.pieces.Add(side);
            }
            side.parts.Add(MakePart(x));
        }
    }

    private void LateUpdate()
    {
        if (!collected) Collect();
        if (template == null || follow == null) return;
        Transform runner = ShownCharacter.Current;
        Vector3 body = runner != null ? runner.position + Vector3.up * 0.7f : Vector3.zero;
        Room before = current;
        // Entered well inside, left only when clearly out (a turning wall carries the runner along).
        if (current != null && (runner == null || !current.room.InsideCube(body, -1.2f))) current = null;
        if (current == null && runner != null && follow.isActiveAndEnabled)
            current = rooms.Find(r => r.room.InsideCube(body, 0.4f));
        float dt = Time.deltaTime;
        follow.OpenView = Mathf.MoveTowards(follow.OpenView, current != null ? 1f : 0f, dt * 2.5f);
        if (before != current) ShowOutside(before, 0);

        foreach (Room r in rooms)
        {
            Vector3 eye = r.room.transform.InverseTransformPoint(transform.position);
            int beyond = r == current ? Beyond(eye, r.room.Half) : 0;
            foreach (Piece p in r.pieces)
            {
                bool fade = r == current && (p.sides != 0 ? (p.sides & beyond) != 0 : InTheWay(r, p, body));
                float to = fade ? 0f : 1f;
                if (p.shown == 1f && to == 1f) continue;
                p.shown = Mathf.MoveTowards(p.shown, to, dt * (fade ? FadeSpeed : ReturnSpeed));
                Show(p);
            }
            if (r == current) ShowOutside(r, beyond);
        }
    }

    private static int Beyond(Vector3 eye, float half)
    {
        int sides = 0;
        for (int axis = 0; axis < 3; axis++)
            if (Mathf.Abs(eye[axis]) > half - FaceMargin) sides |= 1 << (axis * 2 + (eye[axis] > 0f ? 1 : 0));
        return sides;
    }

    private bool InTheWay(Room r, Piece p, Vector3 body)
    {
        float half = r.room.Cell * 0.5f;
        Vector3 eye = p.box.InverseTransformPoint(transform.position) * p.box.lossyScale.x;
        Vector3 outside = Vector3.Max(new Vector3(Mathf.Abs(eye.x), Mathf.Abs(eye.y), Mathf.Abs(eye.z)) - Vector3.one * half, Vector3.zero);
        if (outside.magnitude < LensRange) return true;
        for (int i = -1; i <= 1; i++)
            if (Crosses(p, eye, body + Vector3.up * (i * 0.45f), half + 0.15f)) return true;
        foreach (Transform core in r.room.Crates)
            if (core != null && core != p.box && Crosses(p, eye, core.position, half + 0.08f)) return true;
        return false;
    }

    // The line from the eye (in the piece's frame, metres) to a world point goes through its box.
    private static bool Crosses(Piece p, Vector3 eye, Vector3 world, float half)
    {
        Vector3 way = p.box.InverseTransformPoint(world) * p.box.lossyScale.x - eye;
        float from = 0f, to = 1f;
        for (int axis = 0; axis < 3; axis++)
        {
            if (Mathf.Abs(way[axis]) < 0.0001f)
            {
                if (Mathf.Abs(eye[axis]) > half) return false;
                continue;
            }
            float a = (-half - eye[axis]) / way[axis], b = (half - eye[axis]) / way[axis];
            from = Mathf.Max(from, Mathf.Min(a, b));
            to = Mathf.Min(to, Mathf.Max(a, b));
        }
        return from < to;
    }

    // ---------- drawing ----------

    private void Show(Piece p)
    {
        float alpha = Mathf.Lerp(p.sides != 0 ? FaceAlpha : PieceAlpha, 1f, p.shown);
        foreach (Part part in p.parts)
        {
            Renderer x = part.renderer;
            if (x == null) continue;
            if (part.isLabel) { ShowLabel(x, p.shown > 0.5f); continue; }
            // Faded and unchanged since the last frame.
            if (part.alpha == alpha && isGhost.Contains(x.sharedMaterial)) continue;
            part.alpha = alpha;
            Material[] now = x.sharedMaterials;
            if (p.shown >= 1f)
            {
                if (part.own != null) x.sharedMaterials = Solid(part, now);
                part.own = null;
                for (int i = 0; i < now.Length; i++) x.SetPropertyBlock(null, i);
                continue;
            }
            // A lamp or pad may have been given another material since (lit / dark).
            if (part.own == null || part.own.Length != now.Length) part.own = (Material[])now.Clone();
            bool changed = false;
            for (int i = 0; i < now.Length; i++)
            {
                if (now[i] != null && !isGhost.Contains(now[i])) part.own[i] = now[i];
                Material ghost = Ghost(part.own[i]);
                if (now[i] == ghost) continue;
                now[i] = ghost;
                changed = true;
            }
            if (changed) x.sharedMaterials = now;
            for (int i = 0; i < now.Length; i++)
            {
                if (now[i] == null) continue;
                Color c = now[i].GetColor(BaseColor);
                // The sunlit outside of a wall would lie over the room like fog.
                if (p.sides != 0) c *= Mathf.Lerp(0.3f, 1f, p.shown);
                c.a = alpha;
                block.Clear();
                block.SetColor(BaseColor, c);
                x.SetPropertyBlock(block, i);
            }
        }
    }

    // Letters from a fallback font are drawn by child objects TextMeshPro adds later.
    private static void ShowLabel(Renderer label, bool on)
    {
        if (label.enabled == on) return;
        foreach (Renderer x in label.GetComponentsInChildren<Renderer>(true)) x.enabled = on;
    }

    private Material[] Solid(Part part, Material[] now)
    {
        for (int i = 0; i < now.Length && i < part.own.Length; i++)
            if (now[i] == null || isGhost.Contains(now[i])) now[i] = part.own[i];
        return now;
    }

    private Material Ghost(Material own)
    {
        if (own == null) return null;
        if (ghosts.TryGetValue(own, out Material ghost) && ghost != null) return ghost;
        ghost = new Material(template) { name = own.name + " (see-through)" };
        Color c = own.HasProperty(BaseColor) ? own.GetColor(BaseColor) : Color.white;
        ghost.SetColor(BaseColor, c);
        if (own.HasProperty(BaseMap))
        {
            ghost.SetTexture(BaseMap, own.GetTexture(BaseMap));
            ghost.SetTextureScale(BaseMap, own.GetTextureScale(BaseMap));
            ghost.SetTextureOffset(BaseMap, own.GetTextureOffset(BaseMap));
        }
        ghosts[own] = ghost;
        isGhost.Add(ghost);
        return ghost;
    }

    // The station outside the see-through sides of a room: only its shadow stays.
    private void ShowOutside(Room r, int beyond)
    {
        if (r == null) return;
        foreach (Part part in corridor) Outside(r, part, beyond);
        foreach (Room other in rooms)
            if (other != r)
                foreach (Piece p in other.pieces)
                    foreach (Part part in p.parts) Outside(r, part, beyond);
        foreach (Piece p in r.pieces)
            if (p.sides != 0)
                foreach (Part part in p.parts) Outside(r, part, beyond);
    }

    private void Outside(Room r, Part part, int beyond)
    {
        Renderer x = part.renderer;
        if (x == null) return;
        bool hide = false;
        if (beyond != 0)
        {
            Vector3 at = r.room.transform.InverseTransformPoint(x.bounds.center);
            for (int axis = 0; axis < 3 && !hide; axis++)
                hide = Mathf.Abs(at[axis]) > r.room.Half + 0.6f && (beyond & 1 << (axis * 2 + (at[axis] > 0f ? 1 : 0))) != 0;
        }
        if (hide == hidden.Contains(part)) return;
        if (hide) hidden.Add(part); else hidden.Remove(part);
        if (part.isLabel) ShowLabel(x, !hide);
        else if (part.shadows == ShadowCastingMode.Off) x.enabled = !hide;
        else x.shadowCastingMode = hide ? ShadowCastingMode.ShadowsOnly : part.shadows;
    }

    private void OnDisable()
    {
        foreach (Part part in hidden)
            if (part.renderer != null) { if (part.isLabel) ShowLabel(part.renderer, true); part.renderer.enabled = true; part.renderer.shadowCastingMode = part.shadows; }
        hidden.Clear();
        foreach (Room r in rooms)
            foreach (Piece p in r.pieces)
                if (p.shown < 1f) { p.shown = 1f; Show(p); }
        current = null;
        if (follow != null) follow.OpenView = 0f;
    }

    private void OnDestroy()
    {
        foreach (Material ghost in ghosts.Values) Destroy(ghost);
        ghosts.Clear();
    }
}
