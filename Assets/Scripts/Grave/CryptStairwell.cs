using System.Collections.Generic;
using UnityEngine;

// Region 2 (무덤), game 1 -> game 2 (user request 2026-12-08: the end of the ghost path should lead
// into the crypt descent). Built at run time inside the big crypt at the end of the path (the
// Kenney "crypt-large" has an open doorway and no roof): a dark stairwell going down in its floor,
// lit faintly from below. On clear (Open) the light flares up; GraveStageController walks the
// player in through the door and down the steps while the camera looks down into the crypt.
// The crypt is measured from its mesh (no numbers tied to the kit scale). Look only: no colliders.
public class CryptStairwell : MonoBehaviour
{
    // Kenney crypt-large in its own units: half size 92.5 x 100 x 120, inner floor at 20,
    // inner walls at x +-65 / z +-92.5.
    private const float FloorShare = 0.2f;
    private const float InnerWidthShare = 65f / 92.5f;
    private const float InnerDepthShare = 92.5f / 120f;
    private const int Steps = 6;

    private Light glow;
    private float glowFrom = 0.7f, glowTo = 2.4f, openedAt = -1f;
    private Vector3 door, inward, top, bottom;
    private float floorY, groundY, wallHeight, halfDepth;   // metres

    public Vector3 ViewFrom { get; private set; }
    public Vector3 ViewAt { get; private set; }

    // Finds the crypt nearest the goal and builds the stairwell in it (null when there is none).
    public static CryptStairwell Build(GraveGoal goal)
    {
        if (goal == null) return null;
        Transform crypt = null;
        float best = 15f;
        foreach (MeshFilter mf in FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
        {
            if (mf.sharedMesh == null || mf.gameObject.scene != goal.gameObject.scene) continue;
            Transform root = mf.transform;
            while (root != null && !root.name.StartsWith("crypt-large")) root = root.parent;
            if (root == null) continue;
            while (root.parent != null && root.parent.name.StartsWith("crypt-large")) root = root.parent;   // the placed piece
            if (root.name.StartsWith("crypt-large-")) continue;   // not the door / roof pieces
            float d = Vector3.Distance(root.position, goal.transform.position);
            if (d < best) { best = d; crypt = root; }
        }
        if (crypt == null) return null;

        // Measured in a level frame on the crypt (world up, the crypt's turn): the FBX inside may be
        // rotated, so its own axes are not trusted.
        Quaternion level = Quaternion.Euler(0f, crypt.eulerAngles.y, 0f);
        Vector3 origin = crypt.position;
        bool any = false;
        var b = new Bounds();
        foreach (MeshFilter mf in crypt.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null) continue;
            Bounds m = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = m.center + Vector3.Scale(m.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 local = Quaternion.Inverse(level) * (mf.transform.TransformPoint(c) - origin);
                if (!any) { b = new Bounds(local, Vector3.zero); any = true; }
                else b.Encapsulate(local);
            }
        }
        if (!any || b.size.y < 0.5f) return null;

        var go = new GameObject("Crypt Stairwell (runtime)");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, goal.gameObject.scene);
        CryptStairwell well = go.AddComponent<CryptStairwell>();
        well.Make(origin, level, b, goal.transform.position);
        return well;
    }

    private void Make(Vector3 origin, Quaternion level, Bounds b, Vector3 goal)
    {
        // The door is at one end of the long side, the end facing the goal.
        bool alongZ = b.extents.z >= b.extents.x;
        Vector3 axis = level * (alongZ ? Vector3.forward : Vector3.right);
        float halfLong = alongZ ? b.extents.z : b.extents.x;
        float halfShort = alongZ ? b.extents.x : b.extents.z;
        Vector3 centre = origin + level * new Vector3(b.center.x, 0f, b.center.z);
        centre.y = origin.y + b.min.y;
        float side = Vector3.Dot(goal - centre, axis) >= 0f ? 1f : -1f;
        inward = -axis * side;                       // from the door to the back

        groundY = centre.y;
        floorY = groundY + b.size.y * FloorShare;
        wallHeight = b.size.y;
        halfDepth = halfLong;
        door = centre - inward * halfLong;
        float innerHalf = halfLong * InnerDepthShare;
        float length = innerHalf * 1.1f;
        float width = Mathf.Min(1.6f, halfShort * InnerWidthShare * 2f * 0.55f);
        Vector3 stairStart = centre - inward * (innerHalf * 0.3f);
        stairStart.y = floorY;

        transform.SetPositionAndRotation(stairStart, Quaternion.LookRotation(inward, Vector3.up));
        Transform t = transform;
        float stepLength = length / Steps;
        // The opening: strips getting darker downwards (1.2 cm and more above the floor - no flicker).
        for (int i = 0; i < Steps; i++)
        {
            float k = i / (float)(Steps - 1);
            Color c = Color.Lerp(new Color(0.24f, 0.22f, 0.21f), new Color(0.015f, 0.015f, 0.02f), Mathf.Pow(k, 0.7f));
            Part("Step " + (i + 1), t, new Vector3(0f, 0.012f + 0.001f * (i % 2), (i + 0.5f) * stepLength),
                new Vector3(width, 0.012f, stepLength), c);
            // The nose of each step: a thin lighter edge.
            Part("Step Edge", t, new Vector3(0f, 0.026f, i * stepLength + 0.03f), new Vector3(width, 0.004f, 0.05f),
                Color.Lerp(c, new Color(0.45f, 0.42f, 0.38f), 0.5f * (1f - k)));
        }
        // A stone lip round three sides.
        Color stone = new Color(0.36f, 0.35f, 0.37f);
        for (int s = -1; s <= 1; s += 2)
            Part("Lip", t, new Vector3(s * (width * 0.5f + 0.07f), 0.04f, length * 0.5f), new Vector3(0.14f, 0.06f, length + 0.14f), stone);
        Part("Lip (back)", t, new Vector3(0f, 0.045f, length + 0.07f), new Vector3(width, 0.07f, 0.14f), stone);

        // Warm light from below (candles down the stairs).
        var lightGo = new GameObject("Stair Glow");
        lightGo.transform.SetParent(t, false);
        lightGo.transform.localPosition = new Vector3(0f, 0.35f, length * 0.55f);
        glow = lightGo.AddComponent<Light>();
        glow.type = LightType.Point;
        glow.color = new Color(1f, 0.62f, 0.3f);
        glow.range = Mathf.Max(3f, length * 1.6f);
        glow.intensity = glowFrom;
        glow.shadows = LightShadows.None;

        top = stairStart;
        // Deep enough that the whole character is below the crypt floor before the fade.
        bottom = stairStart + inward * (length * 0.85f) + Vector3.down * Mathf.Max(2.2f, length * 0.85f * 0.7f);
        // The camera: just outside and well above the front wall, looking steeply down into the
        // roofless crypt (low enough a view would only see the front wall).
        ViewFrom = door - inward * (1.2f + 0.2f * halfDepth) + Vector3.up * (wallHeight + 3.4f);
        ViewAt = stairStart + inward * (length * 0.35f);
    }

    private static void Part(string name, Transform parent, Vector3 center, Vector3 size, Color color)
    {
        GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = name;
        Destroy(box.GetComponent<Collider>());
        box.transform.SetParent(parent, false);
        box.transform.localPosition = center;
        box.transform.localScale = size;
        Renderer r = box.GetComponent<Renderer>();
        RuntimeMaterials.Paint(r, color);
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    // The way in: to the door, up onto the crypt floor, to the top step, down the steps.
    public List<Vector3> PathFrom(Vector3 start)
    {
        var path = new List<Vector3> { start };
        // Line up with the door at the depth the player already is (never a step back).
        float outside = -Vector3.Dot(start - door, inward);
        Vector3 front = door - inward * Mathf.Clamp(outside, 0.3f, 1.2f);
        front.y = start.y;
        path.Add(front);
        Vector3 inside = door + inward * 0.5f;
        inside.y = floorY;
        path.Add(inside);
        path.Add(top);
        path.Add(bottom);
        return path;
    }

    public void Open()
    {
        openedAt = Time.time;
    }

    private void Update()
    {
        if (glow == null) return;
        float flicker = 0.88f + 0.12f * Mathf.PerlinNoise(Time.time * 3.1f, 0.37f);
        float k = openedAt < 0f ? 0f : Mathf.Clamp01((Time.time - openedAt) / 1.2f);
        glow.intensity = Mathf.Lerp(glowFrom, glowTo, k) * flicker;
    }
}
