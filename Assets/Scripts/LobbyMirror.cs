using UnityEngine;
using UnityEngine.SceneManagement;

// The character mirror on the lobby ship (user request 2026-12-02): a real reflection, so the
// player sees their own (and the other players') character in it while picking one.
// Added at run time to every "Character Mirror" (LobbyShipBuilder) that has a "Glass" child - the
// scene does not need to be rebuilt. How: a second camera stands at the viewer's eye mirrored
// through the glass and sees the world through the glass rectangle (an off-axis frustum fitted to
// its corners), into a texture shown on a quad just in front of the glass. Off while the viewer is
// behind it or far away.
[DefaultExecutionOrder(1000)]   // after the follow camera moved
public sealed class LobbyMirror : MonoBehaviour
{
    private const string MirrorName = "Character Mirror";
    private const float MaxDistance = 30f;
    private const int TextureHeight = 768;

    private Transform glass;
    private Camera reflection;
    private RenderTexture texture;
    private Mesh mesh;
    private Material material;
    private readonly Vector3[] corners = new Vector3[4];   // world, refreshed every frame
    private readonly Vector3[] localCorners = new Vector3[4];
    private readonly Vector2[] uv = new Vector2[8];
    private Transform surface;
    private Vector3 localFront;   // the glass's front direction (towards the deck), mirror space
    private Camera viewerCache;
    private UnityEngine.Rendering.RenderPipeline.StandardRequest request;
    private bool warned;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == MirrorName && t.Find("Glass") != null && t.GetComponent<LobbyMirror>() == null)
                    t.gameObject.AddComponent<LobbyMirror>();
    }

    private void Start()
    {
        // A null graphics device cannot render the reflection target.
        if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
        {
            enabled = false;
            return;
        }
        glass = transform.Find("Glass");
        if (glass == null) { enabled = false; return; }

        // The glass is a scaled cube: its front face is the side away from the frame (the root).
        Vector3 normal = glass.forward;
        float side = Vector3.Dot(glass.position - transform.position, normal) >= 0f ? 1f : -1f;
        float z = 0.5f * side;
        Vector3 lift = normal * side * 0.01f;
        localFront = transform.InverseTransformDirection(normal * side);   // 1 cm in front of the glass (no flicker)
        Vector3[] local = { new Vector3(-0.5f, -0.5f, z), new Vector3(0.5f, -0.5f, z), new Vector3(-0.5f, 0.5f, z), new Vector3(0.5f, 0.5f, z) };

        var go = new GameObject("Mirror Surface (runtime)");
        surface = go.transform;
        surface.SetParent(transform, false);
        for (int i = 0; i < 4; i++)
            localCorners[i] = transform.InverseTransformPoint(glass.TransformPoint(local[i]) + lift);
        mesh = new Mesh { name = "Mirror Surface" };
        // Both windings, so it shows whichever way the glass faces - each side with its own four
        // corners: sharing them made the two sides' normals cancel out (zero normal = NaN light, a
        // black mirror with a blinding glow around it, 2026-12-02).
        var vertices = new Vector3[8];
        for (int i = 0; i < 4; i++) vertices[i] = vertices[i + 4] = localCorners[i];
        mesh.vertices = vertices;
        mesh.triangles = new[] { 0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6 };
        mesh.uv = new Vector2[8];
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = go.AddComponent<MeshRenderer>();
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;

        Vector3 size = glass.lossyScale;
        float aspect = Mathf.Abs(size.x) / Mathf.Max(0.01f, Mathf.Abs(size.y));
        texture = new RenderTexture(Mathf.Max(64, Mathf.RoundToInt(TextureHeight * aspect)), TextureHeight, 24,
            RenderTextureFormat.ARGB32) { name = "Lobby Mirror" };
        material = new Material(RuntimeMaterials.Template) { name = "Lobby Mirror (runtime)" };
        material.mainTexture = texture;
        if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", texture);
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", new Color(0.95f, 0.97f, 1f));
        if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.6f);
        if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", 0f);
        renderer.sharedMaterial = material;

        var cameraGo = new GameObject("Mirror Camera (runtime)");
        cameraGo.transform.SetParent(transform, false);
        reflection = cameraGo.AddComponent<Camera>();
        // Never drawn by itself (an enabled camera here ended up on the game screen, 2026-12-02):
        // LateUpdate asks the pipeline for one picture into the texture.
        reflection.enabled = false;
        request = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = texture };
    }

    private void LateUpdate()
    {
        if (reflection == null) return;
        Camera viewer = Camera.main;
        if (viewer == null || !viewer.isActiveAndEnabled)
        {
            // The lobby rig's follow camera when it is not tagged MainCamera.
            if (viewerCache == null || !viewerCache.isActiveAndEnabled)
            {
                ClimbCameraController follow = FindFirstObjectByType<ClimbCameraController>();
                viewerCache = follow != null ? follow.GetComponent<Camera>() : null;
            }
            viewer = viewerCache;
        }
        if (viewer == null || viewer == reflection)
        {
            reflection.enabled = false;
            return;
        }
        for (int i = 0; i < 4; i++) corners[i] = transform.TransformPoint(localCorners[i]);
        Vector3 center = (corners[0] + corners[3]) * 0.5f;
        Vector3 up = (corners[2] - corners[0]).normalized;
        Vector3 normal = transform.TransformDirection(localFront).normalized;
        Vector3 eye = viewer.transform.position;
        float d = Vector3.Dot(eye - center, normal);   // behind the mirror: nothing to draw
        bool show = d > 0.05f && (eye - center).sqrMagnitude < MaxDistance * MaxDistance;
        if (!show) return;

        // The viewer's eye mirrored through the glass, looking back through it.
        Vector3 mirroredEye = eye - 2f * d * normal;
        Quaternion rotation = Quaternion.LookRotation(normal, up);
        reflection.transform.SetPositionAndRotation(mirroredEye, rotation);
        reflection.clearFlags = viewer.clearFlags;
        reflection.backgroundColor = viewer.backgroundColor;
        reflection.cullingMask = viewer.cullingMask;
        reflection.depth = viewer.depth - 1f;

        // The frustum that just fits the glass (anything between the camera and the glass - what is
        // behind the mirror - is cut by the near plane).
        Quaternion toCamera = Quaternion.Inverse(rotation);
        float l = float.MaxValue, r = float.MinValue, b = float.MaxValue, t = float.MinValue;
        var cameraSpace = new Vector3[4];
        for (int i = 0; i < 4; i++)
        {
            Vector3 c = toCamera * (corners[i] - mirroredEye);
            cameraSpace[i] = c;
            l = Mathf.Min(l, c.x); r = Mathf.Max(r, c.x);
            b = Mathf.Min(b, c.y); t = Mathf.Max(t, c.y);
        }
        float near = d + 0.02f, far = Mathf.Max(near + 1f, viewer.farClipPlane);
        float k = near / d;
        reflection.nearClipPlane = near;
        reflection.farClipPlane = far;
        reflection.projectionMatrix = Matrix4x4.Frustum(l * k, r * k, b * k, t * k, near, far);

        // Each corner of the quad shows the part of the picture behind it.
        for (int i = 0; i < 4; i++)
            uv[i] = uv[i + 4] = new Vector2(Mathf.InverseLerp(l, r, cameraSpace[i].x), Mathf.InverseLerp(b, t, cameraSpace[i].y));
        mesh.uv = uv;

        if (UnityEngine.Rendering.RenderPipeline.SupportsRenderRequest(reflection, request))
            UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(reflection, request);
        else if (!warned)
        {
            warned = true;
            Debug.LogWarning("[LobbyMirror] this render pipeline cannot draw the mirror picture", this);
        }
    }

    private void OnDestroy()
    {
        if (texture != null) { texture.Release(); Destroy(texture); }
        if (material != null) Destroy(material);
        if (mesh != null) Destroy(mesh);
    }
}
