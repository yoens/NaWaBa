using System.Collections.Generic;
using UnityEngine;

// Region 4 (도시, code region 3), game 3: the false mirror room. A square room with a floor-length
// mirror in the middle of each wall. The mirrors are not rendered reflections: behind each glass
// stands a mirrored copy of the room (the "Interior" made again under a parent with a negative
// scale) and a mirrored copy of the character, posed every frame from the character that this PC
// shows (the host's player, or the runner on a game player's PC). So every mirror reflects the
// player, and each one can be made subtly wrong (Anomaly) by changing only its copy: in a room
// three mirrors are false (each wrong in its own way) and one is true (사용자 변경 2026-12-03).
//
// This component runs on every PC (no rules here, only the look): the host's stage controller
// sets TrueWall / the wall kinds / trapdoor / glow, game players' PCs get the same values from
// FalseMirrorVisualSync. Walls: 0 = +Z, 1 = +X, 2 = -Z, 3 = -X (local to this object).
[DefaultExecutionOrder(200)]
public class FalseMirrorRoom : MonoBehaviour
{
    public enum Anomaly
    {
        None = 0,
        NoJump = 1,     // the reflection stays on the floor when the player jumps
        Mark = 2,       // a gold mark floats over the reflection's head only
        Facing = 3,     // the reflection keeps looking out of the mirror when the player turns
        Delay = 4,      // the reflection follows late (delaySeconds, kept large: video lag is ~0.2 s)
    }
    public const int AnomalyCount = 5;

    [Header("Room (set by the builder)")]
    [SerializeField] private Transform interior;
    [SerializeField, Min(2f)] private float halfSize = 6f;
    [SerializeField, Min(1f)] private float mirrorWidth = 4.4f;
    [SerializeField, Min(1f)] private float mirrorHeight = 3.2f;
    [Tooltip("Hinges of the floor panels in front of the mirrors (inside Interior), wall order +Z, +X, -Z, -X.")]
    [SerializeField] private Transform[] trapdoors = new Transform[4];
    [SerializeField] private Renderer[] glass = new Renderer[4];
    [SerializeField] private Collider[] glassColliders = new Collider[4];

    [Header("Look")]
    [SerializeField] private Color glassTint = new Color(0.75f, 0.85f, 0.95f, 0.1f);
    [SerializeField] private Color passGlow = new Color(1f, 1f, 1f, 0.85f);
    [SerializeField] private Color wrongGlow = new Color(1f, 0.15f, 0.1f, 0.6f);
    [SerializeField] private Color darkMirror = new Color(0.07f, 0.08f, 0.11f);
    [SerializeField] private Color markColor = new Color(1f, 0.8f, 0.2f);
    [SerializeField, Range(30f, 90f)] private float trapdoorAngle = 85f;

    // ---------- state (host's controller, or FalseMirrorVisualSync) ----------
    public int TrueWall { get; private set; }
    private readonly Anomaly[] kinds = new Anomaly[4];
    public Anomaly KindOf(int wall) => wall >= 0 && wall < 4 ? kinds[wall] : Anomaly.None;
    public float DelaySeconds { get; set; } = 0.9f;
    public int TrapWall { get; set; } = -1;           // the open floor panel, -1 none
    public float TrapOpen { get; set; }               // 0 closed .. 1 open
    public int GlowWall { get; set; } = -1;           // a mirror lit up (passing / wrong), -1 none
    public float Glow { get; set; }                   // 0..1

    public float HalfSize => halfSize;
    public float MirrorWidth => mirrorWidth;

    // The true mirror shows no anomaly whatever "wallKinds" says for it.
    public void Configure(int trueWall, Anomaly[] wallKinds)
    {
        TrueWall = Mathf.Clamp(trueWall, 0, 3);
        for (int i = 0; i < 4; i++)
            kinds[i] = i == TrueWall || wallKinds == null || i >= wallKinds.Length ? Anomaly.None : wallKinds[i];
    }

    public void SetKind(int wall, Anomaly kind)
    {
        if (wall >= 0 && wall < 4) kinds[wall] = wall == TrueWall ? Anomaly.None : kind;
    }

    public void SetTrueWall(int wall)
    {
        TrueWall = Mathf.Clamp(wall, 0, 3);
        kinds[TrueWall] = Anomaly.None;
    }

    // Names the builder gives (FalseMirrorBuilder): the frame of each wall inside Interior, and the
    // wall pieces in it (left / right / over the mirror).
    public static string WallFrameName(int wall) => "Wall " + wall;
    public const string WallPiecePrefix = "Wall (";

    public static Vector3 WallNormal(int wall) =>
        wall == 0 ? Vector3.forward : wall == 1 ? Vector3.right : wall == 2 ? Vector3.back : Vector3.left;

    public Vector3 WorldNormal(int wall) => transform.TransformDirection(WallNormal(wall));
    public Vector3 Center => transform.position;

    // Distance (m) from a world point to a wall's mirror plane (inside > 0), and how far along it.
    public void Measure(Vector3 world, int wall, out float toPlane, out float along)
    {
        Vector3 p = transform.InverseTransformPoint(world);
        Vector3 n = WallNormal(wall);
        Vector3 t = new Vector3(n.z, 0f, -n.x);
        toPlane = halfSize - Vector3.Dot(p, n);
        along = Vector3.Dot(p, t);
    }

    public void SetGlassSolid(int wall, bool solid)
    {
        if (wall >= 0 && wall < glassColliders.Length && glassColliders[wall] != null)
            glassColliders[wall].enabled = solid;
    }

    // ---------- the mirrored copies ----------

    private sealed class Reflection
    {
        public Transform parent;
        public Transform[] trapdoors = new Transform[4];
        public Transform puppet;
        public Animator animator;
        public Transform mark;
    }

    private readonly Reflection[] reflections = new Reflection[4];
    private Quaternion[] trapdoorRest;
    private MaterialPropertyBlock block;
    private bool built;

    private void Awake()
    {
        trapdoorRest = new Quaternion[trapdoors.Length];
        for (int i = 0; i < trapdoors.Length; i++)
            if (trapdoors[i] != null) trapdoorRest[i] = trapdoors[i].localRotation;
        BuildCopies();
    }

    private void BuildCopies()
    {
        if (built) return;
        built = true;
        if (interior == null)
        {
            Debug.LogError("FalseMirrorRoom: Interior is not set. Run 'NaWaBa > 도시 거짓 거울 만들기 (Stage_FalseMirror)'.", this);
            return;
        }
        for (int i = 0; i < 4; i++)
        {
            var r = new Reflection();
            var parent = new GameObject("Reflection " + i + " (runtime)").transform;
            parent.SetParent(transform, false);
            Vector3 n = WallNormal(i);
            parent.localPosition = n * (2f * halfSize);
            parent.localRotation = Quaternion.identity;
            parent.localScale = i % 2 == 0 ? new Vector3(1f, 1f, -1f) : new Vector3(-1f, 1f, 1f);
            r.parent = parent;

            GameObject copy = Instantiate(interior.gameObject, parent, false);
            copy.name = "Interior (mirrored)";
            copy.transform.localPosition = interior.localPosition;
            copy.transform.localRotation = interior.localRotation;
            copy.transform.localScale = interior.localScale;
            foreach (Collider c in copy.GetComponentsInChildren<Collider>(true)) Destroy(c);
            foreach (Light l in copy.GetComponentsInChildren<Light>(true)) Destroy(l);
            for (int k = 0; k < trapdoors.Length; k++)
            {
                if (trapdoors[k] == null) continue;
                string path = RelativePath(interior, trapdoors[k]);
                r.trapdoors[k] = path != null ? copy.transform.Find(path) : null;
            }
            // The mirror's own wall, mirrored, would stand in front of the real one (inside the
            // room): only its frame and wainscot belong to the reflection.
            Transform ownWall = copy.transform.Find(WallFrameName(i));
            if (ownWall != null)
                foreach (Transform piece in ownWall)
                    if (piece.name.StartsWith(WallPiecePrefix)) Destroy(piece.gameObject);
            // The other mirrors of the mirrored room: dark glass (no mirror inside a mirror).
            for (int k = 0; k < 4; k++)
                if (k != i) DarkPanel(copy.transform, k);
            reflections[i] = r;
        }
    }

    private void DarkPanel(Transform parent, int wall)
    {
        GameObject panel = GameObject.CreatePrimitive(PrimitiveType.Cube);
        panel.name = "Dark Mirror " + wall;
        Destroy(panel.GetComponent<Collider>());
        panel.transform.SetParent(parent, false);
        // Interior is at the room's origin (local identity); same coordinates.
        Vector3 n = WallNormal(wall);
        panel.transform.localPosition = n * (halfSize - 0.01f) + Vector3.up * (mirrorHeight * 0.5f);
        panel.transform.localRotation = Quaternion.LookRotation(n, Vector3.up);
        panel.transform.localScale = new Vector3(mirrorWidth, mirrorHeight, 0.02f);
        RuntimeMaterials.Paint(panel.GetComponent<Renderer>(), darkMirror);
    }

    private static string RelativePath(Transform root, Transform t)
    {
        var parts = new List<string>();
        for (Transform p = t; p != null; p = p.parent)
        {
            if (p == root) { parts.Reverse(); return string.Join("/", parts); }
            parts.Add(p.name);
        }
        return null;
    }

    // ---------- following the character ----------

    private struct Pose
    {
        public float time;
        public Vector3 position;     // local to the room
        public float yaw;            // local to the room
        public int state;
        public float normalized, length;
        public bool loop;
        public float speed, vy;
        public bool grounded;
        // The last pose on the ground up to this one (NoJump).
        public float groundY;
        public int groundState;
        public float groundNormalized, groundLength, groundTime;
        public bool groundLoop;
    }

    private static readonly int SpeedId = Animator.StringToHash("Speed");
    private static readonly int GroundedId = Animator.StringToHash("Grounded");
    private static readonly int VerticalSpeedId = Animator.StringToHash("VerticalSpeed");
    private const float HistorySeconds = 3f;

    private readonly List<Pose> history = new List<Pose>();
    private Animator source;

    private static Animator FindSource() => ShownCharacter.CurrentAnimator;

    private static bool Visible(Animator a)
    {
        if (a == null || !a.isActiveAndEnabled) return false;
        foreach (Renderer r in a.GetComponentsInChildren<Renderer>())
            if (r.enabled) return true;
        return false;
    }

    private void LateUpdate()
    {
        if (!built || interior == null) return;
        Animator found = FindSource();
        if (found != source)
        {
            source = found;
            history.Clear();
            RebuildPuppets();
        }
        bool visible = Visible(source);
        if (visible) Record();
        for (int i = 0; i < 4; i++)
        {
            Reflection r = reflections[i];
            if (r == null) continue;
            // Through the glass (passing): the reflection would step out into the room.
            bool shown = visible && history.Count > 0 &&
                         Vector3.Dot(history[history.Count - 1].position, WallNormal(i)) < halfSize;
            if (r.puppet != null && r.puppet.gameObject.activeSelf != shown) r.puppet.gameObject.SetActive(shown);
            if (visible && history.Count > 0) Drive(r, i);
            for (int k = 0; k < trapdoors.Length; k++)
            {
                Quaternion q = TrapdoorRotation(k);
                if (trapdoors[k] != null) trapdoors[k].localRotation = q;
                if (r.trapdoors[k] != null) r.trapdoors[k].localRotation = q;
            }
        }
        PaintGlass();
    }

    private Quaternion TrapdoorRotation(int wall)
    {
        Quaternion rest = trapdoorRest != null && wall < trapdoorRest.Length ? trapdoorRest[wall] : Quaternion.identity;
        float open = wall == TrapWall ? Mathf.Clamp01(TrapOpen) : 0f;
        return rest * Quaternion.Euler(open * trapdoorAngle, 0f, 0f);
    }

    private void RebuildPuppets()
    {
        foreach (Reflection r in reflections)
        {
            if (r == null) continue;
            if (r.puppet != null) Destroy(r.puppet.gameObject);
            r.puppet = null;
            r.animator = null;
            r.mark = null;
        }
        if (source == null) return;
        for (int i = 0; i < 4; i++)
        {
            Reflection r = reflections[i];
            if (r == null) continue;
            // Copied in its rest pose: a clone keeps the pose it was made in for every bone the idle and
            // jump clips do not move, and one made mid-stride stood with its limbs bent.
            Transform[] bones = source.GetComponentsInChildren<Transform>(true);
            var posed = new (Vector3 at, Quaternion turn, Vector3 size)[bones.Length];
            for (int b = 0; b < bones.Length; b++) posed[b] = (bones[b].localPosition, bones[b].localRotation, bones[b].localScale);
            source.WriteDefaultValues();
            GameObject clone = Instantiate(source.gameObject, r.parent, false);
            for (int b = 0; b < bones.Length; b++)
            {
                bones[b].SetLocalPositionAndRotation(posed[b].at, posed[b].turn);
                bones[b].localScale = posed[b].size;
            }
            clone.name = "Reflected Character";
            foreach (Collider c in clone.GetComponentsInChildren<Collider>(true)) Destroy(c);
            foreach (Renderer part in clone.GetComponentsInChildren<Renderer>(true)) part.enabled = true;
            ClimbCharacterAnimator driver = clone.GetComponent<ClimbCharacterAnimator>();
            if (driver != null) driver.ExternallyDriven = true;
            r.puppet = clone.transform;
            r.animator = clone.GetComponent<Animator>();
            if (r.animator != null)
            {
                r.animator.applyRootMotion = false;
                r.animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;   // right at once when it comes into view
                r.animator.speed = 0f;   // posed by hand every frame (Drive)
            }
            r.mark = BuildMark(r.puppet);
        }
    }

    private Transform BuildMark(Transform puppet)
    {
        GameObject gem = GameObject.CreatePrimitive(PrimitiveType.Cube);
        gem.name = "Odd Mark";
        Destroy(gem.GetComponent<Collider>());
        gem.transform.SetParent(puppet, false);
        gem.transform.localPosition = Vector3.up * 2.25f;
        gem.transform.localScale = Vector3.one * 0.38f;
        RuntimeMaterials.Paint(gem.GetComponent<Renderer>(), markColor);
        gem.SetActive(false);
        return gem.transform;
    }

    private void Record()
    {
        Transform s = source.transform;
        var pose = new Pose
        {
            time = Time.time,
            position = transform.InverseTransformPoint(s.position),
            yaw = s.eulerAngles.y - transform.eulerAngles.y,
            speed = source.GetFloat(SpeedId),
            grounded = source.GetBool(GroundedId),
            vy = source.GetFloat(VerticalSpeedId),
        };
        AnimatorStateInfo info = source.IsInTransition(0) ? source.GetNextAnimatorStateInfo(0) : source.GetCurrentAnimatorStateInfo(0);
        pose.state = info.fullPathHash;
        pose.normalized = info.normalizedTime;
        pose.length = Mathf.Max(0.05f, info.length);
        pose.loop = info.loop;
        if (pose.grounded || history.Count == 0)
        {
            pose.groundY = pose.position.y;
            pose.groundState = pose.state;
            pose.groundNormalized = pose.normalized;
            pose.groundLength = pose.length;
            pose.groundLoop = pose.loop;
            pose.groundTime = pose.time;
        }
        else
        {
            Pose last = history[history.Count - 1];
            pose.groundY = last.groundY;
            pose.groundState = last.groundState;
            pose.groundNormalized = last.groundNormalized;
            pose.groundLength = last.groundLength;
            pose.groundLoop = last.groundLoop;
            pose.groundTime = last.groundTime;
        }
        history.Add(pose);
        float oldest = Time.time - HistorySeconds;
        int drop = 0;
        while (drop < history.Count - 2 && history[drop + 1].time < oldest) drop++;
        if (drop > 0) history.RemoveRange(0, drop);
    }

    // The pose at a time in the past (the newest one at or before it, positions blended).
    private Pose At(float time, out Vector3 position)
    {
        int i = history.Count - 1;
        while (i > 0 && history[i].time > time) i--;
        Pose p = history[i];
        position = p.position;
        if (i < history.Count - 1 && history[i + 1].time > p.time)
        {
            float k = Mathf.Clamp01((time - p.time) / (history[i + 1].time - p.time));
            position = Vector3.Lerp(p.position, history[i + 1].position, k);
        }
        return p;
    }

    private void Drive(Reflection r, int wall)
    {
        if (r.puppet == null) return;
        Anomaly kind = KindOf(wall);
        float now = Time.time;
        float at = kind == Anomaly.Delay ? now - Mathf.Max(0.2f, DelaySeconds) : now;
        Pose p = At(at, out Vector3 position);
        float yaw = p.yaw;
        int state = p.state;
        float normalized = p.normalized + Mathf.Max(0f, at - p.time) / p.length;
        bool loop = p.loop;
        bool grounded = p.grounded;
        float vy = p.vy;

        if (kind == Anomaly.NoJump && !p.grounded)
        {
            position.y = p.groundY;
            state = p.groundState;
            normalized = p.groundNormalized + (at - p.groundTime) / Mathf.Max(0.05f, p.groundLength);
            loop = p.groundLoop;
            grounded = true;
            vy = 0f;
        }
        if (kind == Anomaly.Facing)
        {
            // Unmirrored, facing the wall = mirrored, looking out at the room (at the player).
            Vector3 n = WallNormal(wall);
            yaw = Mathf.Atan2(n.x, n.z) * Mathf.Rad2Deg;
        }

        r.puppet.localPosition = position;
        r.puppet.localRotation = Quaternion.Euler(0f, yaw, 0f);
        if (r.mark != null)
        {
            bool shown = kind == Anomaly.Mark;
            if (r.mark.gameObject.activeSelf != shown) r.mark.gameObject.SetActive(shown);
            if (shown) r.mark.localRotation = Quaternion.Euler(45f, now * 90f, 45f);
        }
        if (r.animator == null || !r.animator.isActiveAndEnabled || r.animator.runtimeAnimatorController == null) return;
        r.animator.SetFloat(SpeedId, p.speed);
        r.animator.SetBool(GroundedId, grounded);
        r.animator.SetFloat(VerticalSpeedId, vy);
        normalized = loop ? Mathf.Repeat(normalized, 1f) : Mathf.Min(normalized, 1f);
        r.animator.Play(state, 0, normalized);
        r.animator.Update(0f);
    }

    // ---------- glass ----------

    private void PaintGlass()
    {
        block ??= new MaterialPropertyBlock();
        for (int i = 0; i < glass.Length; i++)
        {
            Renderer g = glass[i];
            if (g == null) continue;
            Color c = glassTint;
            if (i == GlowWall && Glow > 0f)
                c = Color.Lerp(glassTint, i != TrueWall ? wrongGlow : passGlow, Mathf.Clamp01(Glow));
            g.GetPropertyBlock(block);
            block.SetColor("_BaseColor", c);
            block.SetColor("_Color", c);
            // The shared glass is polished metal: it showed the sky over the reflection, which
            // looked like a ghost and hid the differences. Here the pane is only a faint tint.
            block.SetFloat("_Metallic", 0f);
            block.SetFloat("_Smoothness", 0.2f);
            g.SetPropertyBlock(block);
        }
    }
}
