using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// The space walk's suit (2026-12-10 user request): every character model in the space-walk scene
// wears the same white suit with a clear glass helmet, its own face showing inside - the host's
// player (any character a game player hands it), the runner drawn on a game player's PC, a game
// player's own turn. Cosmetic only, decided per PC from the scene: nothing is sent.
//
// All twelve Kenney characters share one rig (root, torso, head, arm-left / -right, leg-left /
// -right) and two meshes (body-mesh = clothes, head-mesh = face and hair). The suit hides body-mesh
// and hangs the Kenney space kit astronaut's body, arms and legs (Resources/NaWaBaSpaceSuit, a copy
// of astronautA) on the matching bones, placed from the rig's bind pose, so the usual animations
// move the suit. The astronaut's own head is not used: a glass dome and a collar go round the
// character's head instead.
//
// Every model carries ClimbCharacterAnimator, which reports here when it is enabled; a scene change
// dresses / undresses whatever is still around.
public class SpaceSuit : MonoBehaviour
{
    public const string SceneName = "Stage_Spacewalk";
    private const string SuitPath = "NaWaBaSpaceSuit";
    private const string GlassPath = "NaWaBaHelmetGlass";

    // Turn of the suit round the character's up axis, if the two kits face different ways.
    private const float SuitYaw = 0f;
    // The dome round the head-mesh's box: its largest half size times this.
    private const float DomeSize = 1.32f;

    private static readonly Color White = new Color(0.94f, 0.95f, 0.97f);
    private static readonly Color Trim = new Color(0.28f, 0.3f, 0.34f);

    private static readonly HashSet<ClimbCharacterAnimator> models = new HashSet<ClimbCharacterAnimator>();
    private static GameObject suitSource;
    private static Material glass;

    private readonly List<GameObject> parts = new List<GameObject>();
    private Renderer clothes;

    // ---------- who wears it ----------

    public static void Track(ClimbCharacterAnimator model)
    {
        if (model == null) return;
        models.Add(model);
        Apply(model);
    }

    public static void Untrack(ClimbCharacterAnimator model) => models.Remove(model);

    private static bool Wanted(GameObject model)
    {
        Scene own = model.scene;
        // A model kept across scenes (DontDestroyOnLoad) follows the scene being played.
        string scene = own.IsValid() && own.buildIndex >= 0 ? own.name : SceneManager.GetActiveScene().name;
        return scene == SceneName;
    }

    private static void Apply(ClimbCharacterAnimator model)
    {
        if (model == null) return;
        bool want = Wanted(model.gameObject);
        model.TryGetComponent(out SpaceSuit suit);
        if (want && suit == null) model.gameObject.AddComponent<SpaceSuit>().Dress();
        else if (!want && suit != null) Destroy(suit);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        models.Clear();
        suitSource = null;
        glass = null;
        SceneManager.activeSceneChanged -= OnSceneChanged;
        SceneManager.activeSceneChanged += OnSceneChanged;
    }

    private static void OnSceneChanged(Scene from, Scene to)
    {
        models.RemoveWhere(m => m == null);
        foreach (ClimbCharacterAnimator model in new List<ClimbCharacterAnimator>(models)) Apply(model);
    }

    // ---------- dressing ----------

    private void Dress()
    {
        if (suitSource == null) suitSource = Resources.Load<GameObject>(SuitPath);
        if (glass == null) glass = Resources.Load<Material>(GlassPath);
        SkinnedMeshRenderer body = FindSkin("body-mesh");
        SkinnedMeshRenderer head = FindSkin("head-mesh");
        if (suitSource == null || body == null || body.sharedMesh == null)
        {
            Debug.LogWarning("[SpaceSuit] suit or character body not found on " + name, this);
            return;
        }

        // The rig's bind pose in the body renderer's space.
        var bind = new Dictionary<string, (Transform bone, Matrix4x4 pose)>();
        Matrix4x4[] poses = body.sharedMesh.bindposes;
        Transform[] bones = body.bones;
        for (int i = 0; i < bones.Length && i < poses.Length; i++)
            if (bones[i] != null) bind[bones[i].name] = (bones[i], poses[i].inverse);
        if (!bind.TryGetValue("torso", out var torso) || !bind.TryGetValue("arm-left", out var armL) ||
            !bind.TryGetValue("arm-right", out var armR) || !bind.TryGetValue("leg-left", out var legL) ||
            !bind.TryGetValue("leg-right", out var legR))
        {
            Debug.LogWarning("[SpaceSuit] unexpected rig on " + name, this);
            return;
        }

        // The astronaut's parts in its own space (root at the origin).
        Transform suitRoot = suitSource.transform;
        Matrix4x4 rootOff = Matrix4x4.Translate(-suitRoot.position);
        Transform sBody = Find(suitRoot, "body"), sArmL = Find(suitRoot, "armLeft"), sArmR = Find(suitRoot, "armRight");
        Transform sLegL = Find(suitRoot, "legLeft"), sLegR = Find(suitRoot, "legRight");
        if (sBody == null || sArmL == null || sArmR == null || sLegL == null || sLegR == null)
        {
            Debug.LogWarning("[SpaceSuit] astronaut parts not found in Resources/" + SuitPath, this);
            return;
        }
        float suitFeet = float.MaxValue;
        foreach (Transform p in new[] { sBody, sArmL, sArmR, sLegL, sLegR })
            suitFeet = Mathf.Min(suitFeet, LowestY(p, rootOff));
        Vector3 suitArmMid = (Pivot(sArmL, rootOff) + Pivot(sArmR, rootOff)) * 0.5f;

        // Fit by shoulder height above the feet; centre between the shoulders.
        Vector3 charArmMid = (Pivot(armL.pose) + Pivot(armR.pose)) * 0.5f;
        float charFeet = body.sharedMesh.bounds.min.y;
        float scale = (charArmMid.y - charFeet) / Mathf.Max(0.01f, suitArmMid.y - suitFeet);
        Matrix4x4 fit = Matrix4x4.Translate(new Vector3(charArmMid.x, charFeet, charArmMid.z)) *
                        Matrix4x4.Rotate(Quaternion.Euler(0f, SuitYaw, 0f)) * Matrix4x4.Scale(Vector3.one * scale) *
                        Matrix4x4.Translate(-new Vector3(suitArmMid.x, suitFeet, suitArmMid.z));

        // Arms and legs turn round their joints: pin each pivot on its bone (left / right by side,
        // the two kits need not name sides alike).
        bool leftIsNegative = Pivot(armL.pose).x < Pivot(armR.pose).x;
        bool suitLeftNegative = Pivot(sArmL, rootOff).x < Pivot(sArmR, rootOff).x;
        bool same = leftIsNegative == suitLeftNegative;
        Hang(sBody, rootOff, fit, torso, false);
        Hang(sArmL, rootOff, fit, same ? armL : armR, true);
        Hang(sArmR, rootOff, fit, same ? armR : armL, true);
        Hang(sLegL, rootOff, fit, same ? legL : legR, true);
        Hang(sLegR, rootOff, fit, same ? legR : legL, true);

        if (head != null && head.sharedMesh != null && bind.TryGetValue("head", out var headBone))
            Helmet(body, head, headBone, scale);

        // The clothes go (forceRenderingOff: other scripts may switch renderers on and off).
        clothes = body;
        clothes.forceRenderingOff = true;
        foreach (GameObject part in parts)
            if (part.TryGetComponent(out Renderer r))
            {
                r.shadowCastingMode = body.shadowCastingMode;
                r.receiveShadows = body.receiveShadows;
                part.layer = body.gameObject.layer;
            }
    }

    // One astronaut part on a bone, at its place in the body renderer's space.
    private void Hang(Transform source, Matrix4x4 rootOff, Matrix4x4 fit, (Transform bone, Matrix4x4 pose) bone, bool pinPivot)
    {
        Matrix4x4 inRenderer = fit * rootOff * source.localToWorldMatrix;
        if (pinPivot)
            inRenderer = Matrix4x4.Translate(Pivot(bone.pose) - (Vector3)inRenderer.GetColumn(3)) * inRenderer;
        Matrix4x4 local = bone.pose.inverse * inRenderer;

        var part = new GameObject("Suit " + source.name);
        part.transform.SetParent(bone.bone, false);
        SetLocal(part.transform, local);
        if (source.TryGetComponent(out MeshFilter filter))
        {
            part.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
            var renderer = part.AddComponent<MeshRenderer>();
            Material[] original = source.TryGetComponent(out MeshRenderer r) ? r.sharedMaterials : new Material[0];
            var slots = new Material[Mathf.Max(1, original.Length)];
            for (int i = 0; i < slots.Length; i++)
            {
                Color c = i < original.Length && original[i] != null ? original[i].color : Color.white;
                // Everyone in the same white; dark details (joints, visor bits) stay dark.
                slots[i] = RuntimeMaterials.Lit(c.grayscale < 0.35f ? Trim : White);
            }
            renderer.sharedMaterials = slots;
        }
        parts.Add(part);
    }

    // A clear dome round the character's own head and a white collar under it.
    private void Helmet(SkinnedMeshRenderer body, SkinnedMeshRenderer head, (Transform bone, Matrix4x4 pose) bone, float scale)
    {
        // head-mesh bounds (its own space) -> the body renderer's space.
        Matrix4x4 headToBody = body.transform.worldToLocalMatrix * head.transform.localToWorldMatrix;
        Bounds b = head.sharedMesh.bounds;
        Vector3 centre = headToBody.MultiplyPoint3x4(b.center);
        float radius = Mathf.Max(b.extents.x, b.extents.y, b.extents.z) * DomeSize;
        Matrix4x4 toBone = bone.pose.inverse;

        GameObject dome = Primitive(PrimitiveType.Sphere, "Suit Helmet Glass", bone.bone);
        dome.transform.localPosition = toBone.MultiplyPoint3x4(centre);
        dome.transform.localRotation = Quaternion.identity;
        dome.transform.localScale = Vector3.one * radius * 2f;
        if (glass != null) dome.GetComponent<Renderer>().sharedMaterial = glass;
        else RuntimeMaterials.Paint(dome.GetComponent<Renderer>(), new Color(0.8f, 0.9f, 1f));
        dome.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        GameObject collar = Primitive(PrimitiveType.Cylinder, "Suit Helmet Collar", bone.bone);
        Vector3 neck = centre - Vector3.up * radius * 0.82f;
        collar.transform.localPosition = toBone.MultiplyPoint3x4(neck);
        collar.transform.localRotation = toBone.rotation;
        collar.transform.localScale = new Vector3(radius * 1.5f, radius * 0.09f, radius * 1.5f);
        RuntimeMaterials.Paint(collar.GetComponent<Renderer>(), White);
    }

    private GameObject Primitive(PrimitiveType type, string label, Transform parent)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = label;
        if (go.TryGetComponent(out Collider c)) DestroyImmediate(c);
        go.transform.SetParent(parent, false);
        parts.Add(go);
        return go;
    }

    private void OnDestroy()
    {
        foreach (GameObject part in parts)
            if (part != null) Destroy(part);
        parts.Clear();
        if (clothes != null) clothes.forceRenderingOff = false;
    }

    // ---------- helpers ----------

    private SkinnedMeshRenderer FindSkin(string meshName)
    {
        foreach (SkinnedMeshRenderer s in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            if (s.name == meshName) return s;
        return null;
    }

    private static Transform Find(Transform root, string childName)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            if (t != root && t.name == childName) return t;
        return null;
    }

    private static Vector3 Pivot(Matrix4x4 m) => m.GetColumn(3);
    private static Vector3 Pivot(Transform t, Matrix4x4 rootOff) => (rootOff * t.localToWorldMatrix).GetColumn(3);

    private static float LowestY(Transform part, Matrix4x4 rootOff)
    {
        if (!part.TryGetComponent(out MeshFilter f) || f.sharedMesh == null) return float.MaxValue;
        Matrix4x4 m = rootOff * part.localToWorldMatrix;
        Bounds b = f.sharedMesh.bounds;
        float low = float.MaxValue;
        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
            low = Mathf.Min(low, m.MultiplyPoint3x4(corner).y);
        }
        return low;
    }

    private static void SetLocal(Transform t, Matrix4x4 m)
    {
        Vector3 forward = m.GetColumn(2), up = m.GetColumn(1);
        t.localPosition = m.GetColumn(3);
        t.localRotation = Quaternion.LookRotation(forward, up);
        t.localScale = new Vector3(m.GetColumn(0).magnitude, up.magnitude, forward.magnitude);
    }
}
