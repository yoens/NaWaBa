using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Menu "NaWaBa/겹친 바닥 검사 (모든 씬)": finds surfaces that flicker because two objects have a
// visible face in the same plane where they overlap (z-fighting: a tile laid exactly on a box,
// a pedestal flush with the floor, two tiles overlapping at their edges, a slope tile on the
// slope box ...). It reads the real mesh faces of every visible renderer in every Build Profile
// scene; floors, slopes and walls are all checked.
//   · 검사만: writes the list to the Console and to Logs/NaWaBa_SurfaceOverlap.txt.
//   · 검사 후 고치기: moves the smaller piece of each overlap 1 to 3 cm off the surface (towards
//     the side that is seen; neighbours get different distances), saves the scene and checks
//     again. The biggest surface never moves. Positions only: nothing is rebuilt or deleted.
public static class SurfaceOverlapChecker
{
    private const float SamePlane = 0.003f;        // faces closer than this flicker
    private const float PlaneTolerance = 0.002f;   // faces of one object closer than this = one surface
    private const float MinOverlap = 0.02f;        // m² of shared area worth reporting
    private const float Step = 0.01f;
    private const string ReportPath = "Logs/NaWaBa_SurfaceOverlap.txt";

    private sealed class Surface
    {
        public Renderer renderer;
        public Vector3 normal;        // unit, front side
        public float distance;        // plane: dot(normal, p) = distance
        public Vector3Int normalKey;
        public Rect box;              // in the plane's own (u, v)
        public float area;
        public readonly List<Vector2[]> triangles = new List<Vector2[]>();
    }

    private sealed class Overlap
    {
        public Surface a, b;     // a = the bigger surface
        public float shared;
    }

    [MenuItem("NaWaBa/겹친 바닥 검사 (모든 씬)")]
    private static void Run()
    {
        var scenes = EditorBuildSettings.scenes.Where(s => s.enabled && File.Exists(s.path)).Select(s => s.path).ToList();
        int choice = EditorUtility.DisplayDialogComplex("NaWaBa 겹친 바닥 검사",
            $"Build Profile의 씬 {scenes.Count}개에서 같은 면에 겹쳐 깜빡이는 곳(바닥·경사·벽)을 찾습니다.\n\n" +
            "· 검사만: 목록을 Console과 Logs/NaWaBa_SurfaceOverlap.txt에 씁니다.\n" +
            "· 검사 후 고치기: 겹친 것 중 작은 쪽을 면에서 1~3 cm 띄우고 씬을 저장합니다(큰 쪽은 그대로, 삭제·재생성 없음).",
            "검사만", "취소", "검사 후 고치기");
        if (choice == 1) return;
        bool fix = choice == 2;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        string startScene = SceneManager.GetActiveScene().path;
        var report = new StringBuilder();
        report.AppendLine($"NaWaBa 겹친 바닥 검사 · {System.DateTime.Now:yyyy-MM-dd HH:mm}" + (fix ? " · 고치기" : ""));
        int total = 0, moved = 0, left = 0;
        try
        {
            for (int i = 0; i < scenes.Count; i++)
            {
                EditorUtility.DisplayProgressBar("겹친 바닥 검사", scenes[i], (i + 0.5f) / scenes.Count);
                Scene scene = EditorSceneManager.OpenScene(scenes[i], OpenSceneMode.Single);
                List<Overlap> found = Find(scene);
                total += found.Count;
                report.AppendLine();
                report.AppendLine($"== {scene.name}: {found.Count}곳");
                foreach (Overlap o in found.OrderByDescending(o => o.shared).Take(300))
                    report.AppendLine($"  {Facing(o.a.normal)}  겹침 {o.shared:0.00} m²  " +
                                      $"{Path(o.b.renderer.transform)}  ↔  {Path(o.a.renderer.transform)}");
                if (found.Count > 300) report.AppendLine($"  … 외 {found.Count - 300}곳");
                if (found.Count > 0)
                    Debug.LogWarning($"[겹친 바닥] {scene.name}: {found.Count}곳 (예: {Path(found[0].b.renderer.transform)})");

                if (fix && found.Count > 0)
                {
                    int n = Separate(found);
                    moved += n;
                    EditorSceneManager.MarkSceneDirty(scene);
                    EditorSceneManager.SaveScene(scene);
                    List<Overlap> remaining = Find(scene);
                    left += remaining.Count;
                    report.AppendLine($"  -> 옮긴 오브젝트 {n}개, 남은 겹침 {remaining.Count}곳");
                    foreach (Overlap o in remaining.Take(50))
                        report.AppendLine($"     남음: {Path(o.b.renderer.transform)}  ↔  {Path(o.a.renderer.transform)}");
                }
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
            if (!string.IsNullOrEmpty(startScene) && File.Exists(startScene))
                EditorSceneManager.OpenScene(startScene, OpenSceneMode.Single);
        }

        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(ReportPath));
        File.WriteAllText(ReportPath, report.ToString(), Encoding.UTF8);
        string summary = fix
            ? $"겹친 곳 {total}개 → 오브젝트 {moved}개를 옮김, 남은 곳 {left}개."
            : $"겹친 곳 {total}개.";
        Debug.Log($"[겹친 바닥] {summary} 자세한 목록: {ReportPath}\n{report}");
        EditorUtility.DisplayDialog("NaWaBa 겹친 바닥 검사", summary + $"\n\n목록: {ReportPath}", "확인");
    }

    // ---------- finding ----------

    private static List<Overlap> Find(Scene scene)
    {
        var surfaces = new List<Surface>();
        exclusive = ExclusiveGroups(scene);
        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(false))
                if (r.enabled && r.gameObject.activeInHierarchy) Collect(r, surfaces);

        // Same facing direction and about the same plane distance only.
        var buckets = new Dictionary<(Vector3Int, int), List<Surface>>();
        foreach (Surface s in surfaces)
        {
            var key = (s.normalKey, Mathf.FloorToInt(s.distance / SamePlane));
            if (!buckets.TryGetValue(key, out List<Surface> list)) buckets[key] = list = new List<Surface>();
            list.Add(s);
        }

        var result = new List<Overlap>();
        var seen = new HashSet<(int, int)>();
        foreach (var pair in buckets)
        {
            var near = new List<Surface>(pair.Value);
            if (buckets.TryGetValue((pair.Key.Item1, pair.Key.Item2 + 1), out List<Surface> next)) near.AddRange(next);
            foreach (Surface a in pair.Value)
            foreach (Surface b in near)
            {
                if (a == b || a.renderer == b.renderer) continue;
                if (NeverTogether(a.renderer, b.renderer) || LooksSame(a.renderer, b.renderer)) continue;
                if (Mathf.Abs(a.distance - b.distance) >= SamePlane) continue;
                if (!a.box.Overlaps(b.box)) continue;
                int ia = a.renderer.GetInstanceID(), ib = b.renderer.GetInstanceID();
                var id = ia < ib ? (ia, ib) : (ib, ia);
                if (seen.Contains(id)) continue;
                // Measured on the smaller surface (sampling the big one over-counts).
                float shared = a.area <= b.area ? SharedArea(a, b) : SharedArea(b, a);
                if (shared < MinOverlap) continue;
                seen.Add(id);
                result.Add(a.area >= b.area ? new Overlap { a = a, b = b, shared = shared } : new Overlap { a = b, b = a, shared = shared });
            }
        }
        return result;
    }

    // The visible flat faces of one renderer, one Surface per plane.
    private static void Collect(MeshRenderer renderer, List<Surface> into)
    {
        MeshFilter filter = renderer.GetComponent<MeshFilter>();
        Mesh mesh = filter != null ? filter.sharedMesh : null;
        if (mesh == null) return;
        Vector3[] vertices;
        int[] triangles;
        try
        {
            vertices = mesh.vertices;
            triangles = mesh.triangles;
        }
        catch { return; }
        if (vertices == null || vertices.Length == 0) return;

        Matrix4x4 m = renderer.localToWorldMatrix;
        var world = new Vector3[vertices.Length];
        for (int i = 0; i < vertices.Length; i++) world[i] = m.MultiplyPoint3x4(vertices[i]);
        bool mirrored = m.determinant < 0f;

        var byPlane = new Dictionary<(Vector3Int, int), Surface>();
        for (int t = 0; t + 2 < triangles.Length; t += 3)
        {
            Vector3 p0 = world[triangles[t]], p1 = world[triangles[t + 1]], p2 = world[triangles[t + 2]];
            // Unity winds front faces clockwise, which makes the plain cross product point out of
            // the front (mirrored objects are drawn with the winding flipped).
            Vector3 n = Vector3.Cross(p1 - p0, p2 - p0);
            if (mirrored) n = -n;
            float twice = n.magnitude;
            if (twice < 0.0002f) continue;
            n /= twice;
            // Faces looking down are the undersides of things standing on the ground: the camera
            // never sees them (the game is seen from above), so they cannot flicker.
            if (n.y < -0.5f) continue;
            Vector3Int nk = new Vector3Int(Mathf.RoundToInt(n.x * 50f), Mathf.RoundToInt(n.y * 50f), Mathf.RoundToInt(n.z * 50f));
            // The triangle's own normal measures the plane; the rounded one only groups
            // (and gives the in-plane axes shared by all surfaces facing that way).
            Vector3 qn = ((Vector3)nk).normalized;
            float d = Vector3.Dot(n, (p0 + p1 + p2) / 3f);
            var key = (nk, Mathf.RoundToInt(d / PlaneTolerance));
            Basis(qn, out Vector3 u, out Vector3 v);
            if (!byPlane.TryGetValue(key, out Surface s))
            {
                s = new Surface { renderer = renderer, normal = n, normalKey = nk, distance = d };
                s.box = new Rect(new Vector2(Vector3.Dot(p0, u), Vector3.Dot(p0, v)), Vector2.zero);
                byPlane[key] = s;
            }
            var tri = new[]
            {
                new Vector2(Vector3.Dot(p0, u), Vector3.Dot(p0, v)),
                new Vector2(Vector3.Dot(p1, u), Vector3.Dot(p1, v)),
                new Vector2(Vector3.Dot(p2, u), Vector3.Dot(p2, v)),
            };
            s.triangles.Add(tri);
            s.area += twice * 0.5f;
            foreach (Vector2 p in tri) s.box = Encapsulate(s.box, p);
        }
        into.AddRange(byPlane.Values);
    }

    // Two axes in the plane, the same for every surface with this normal.
    private static void Basis(Vector3 n, out Vector3 u, out Vector3 v)
    {
        Vector3 helper = Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.forward;
        u = Vector3.Cross(helper, n).normalized;
        v = Vector3.Cross(n, u);
    }

    // Area of "from" (sampled) that lies on "onto".
    private static float SharedArea(Surface from, Surface onto)
    {
        float shared = 0f;
        foreach (Vector2[] t in from.triangles)
        {
            Rect tb = Encapsulate(Encapsulate(new Rect(t[0], Vector2.zero), t[1]), t[2]);
            if (!tb.Overlaps(onto.box)) continue;
            float area = Mathf.Abs((t[1].x - t[0].x) * (t[2].y - t[0].y) - (t[2].x - t[0].x) * (t[1].y - t[0].y)) * 0.5f;
            const int steps = 4;
            int inside = 0, count = 0;
            for (int i = 0; i < steps; i++)
            for (int j = 0; j < steps - i; j++)
            {
                float a = (i + 1f / 3f) / steps, b = (j + 1f / 3f) / steps;
                Vector2 p = t[0] + (t[1] - t[0]) * a + (t[2] - t[0]) * b;
                count++;
                if (Inside(p, onto)) inside++;
            }
            shared += area * inside / Mathf.Max(1, count);
        }
        return shared;
    }

    private static bool Inside(Vector2 p, Surface s)
    {
        if (!s.box.Contains(p)) return false;
        foreach (Vector2[] t in s.triangles)
        {
            float d1 = Side(p, t[0], t[1]), d2 = Side(p, t[1], t[2]), d3 = Side(p, t[2], t[0]);
            bool neg = d1 < 0f || d2 < 0f || d3 < 0f, pos = d1 > 0f || d2 > 0f || d3 > 0f;
            if (!(neg && pos)) return true;
        }
        return false;
    }

    private static float Side(Vector2 p, Vector2 a, Vector2 b) => (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);

    private static Rect Encapsulate(Rect r, Vector2 p) =>
        Rect.MinMaxRect(Mathf.Min(r.xMin, p.x), Mathf.Min(r.yMin, p.y), Mathf.Max(r.xMax, p.x), Mathf.Max(r.yMax, p.y));

    // ---------- filters ----------

    // Renderers of different shadow pictures of one vault statue (only one shows at a time).
    private static Dictionary<Renderer, (int, int)> exclusive = new Dictionary<Renderer, (int, int)>();

    private static Dictionary<Renderer, (int, int)> ExclusiveGroups(Scene scene)
    {
        var map = new Dictionary<Renderer, (int, int)>();
        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (VaultSelector selector in root.GetComponentsInChildren<VaultSelector>(true))
            {
                SerializedProperty list = new SerializedObject(selector).FindProperty("shadows");
                if (list == null) continue;
                for (int i = 0; i < list.arraySize; i++)
                {
                    var group = list.GetArrayElementAtIndex(i).objectReferenceValue as GameObject;
                    if (group == null) continue;
                    foreach (Renderer r in group.GetComponentsInChildren<Renderer>(true))
                        map[r] = (selector.GetInstanceID(), i);
                }
            }
        return map;
    }

    // Two shadow pictures of one vault statue, or anything carried by a patrolling ghost (they
    // only overlap at the moment the scene was saved).
    private static bool NeverTogether(Renderer a, Renderer b) =>
        (exclusive.TryGetValue(a, out var ga) && exclusive.TryGetValue(b, out var gb) && ga.Item1 == gb.Item1 && ga.Item2 != gb.Item2) ||
        a.GetComponentInParent<GraveGhost>() != null || b.GetComponentInParent<GraveGhost>() != null;

    // The same plain material on both: the overlap draws the same colour, nothing flickers.
    private static bool LooksSame(Renderer a, Renderer b)
    {
        Material ma = a.sharedMaterial, mb = b.sharedMaterial;
        if (ma == null || ma != mb || a.sharedMaterials.Length != 1 || b.sharedMaterials.Length != 1) return false;
        return !ma.HasProperty("_BaseMap") || ma.GetTexture("_BaseMap") == null;
    }

    private static string Facing(Vector3 n) =>
        n.y > 0.95f ? "바닥" : n.y > 0.2f ? "경사" : "벽  ";

    // ---------- fixing ----------

    // The biggest surface of each group stays; every other piece gets the smallest distance
    // (1, 2, 3 cm …) that no overlapping neighbour already has, out along the surface normal.
    private static int Separate(List<Overlap> overlaps)
    {
        var neighbours = new Dictionary<Transform, HashSet<Transform>>();
        var area = new Dictionary<Transform, float>();
        // Every direction a piece touches a neighbour in (a corridor can share one wall with a
        // corner and another with a junction): it moves out along all of them.
        var directions = new Dictionary<Transform, List<Vector3>>();
        foreach (Overlap o in overlaps)
        {
            Transform a = Mover(o.a.renderer), b = Mover(o.b.renderer);
            if (a == b) continue;
            Link(neighbours, a, b);
            Link(neighbours, b, a);
            area[a] = Mathf.Max(area.TryGetValue(a, out float x) ? x : 0f, o.a.area);
            area[b] = Mathf.Max(area.TryGetValue(b, out float y) ? y : 0f, o.b.area);
            AddDirection(directions, a, o.a.normal);
            AddDirection(directions, b, o.a.normal);
        }
        var level = new Dictionary<Transform, int>();
        int moved = 0;
        foreach (Transform t in area.OrderByDescending(p => p.Value).Select(p => p.Key))
        {
            var taken = new HashSet<int>();
            foreach (Transform n in neighbours[t])
                if (level.TryGetValue(n, out int l)) taken.Add(l);
            int mine = 0;
            while (taken.Contains(mine)) mine++;
            level[t] = mine;
            if (mine == 0) continue;
            Undo.RecordObject(t, "NaWaBa 겹친 바닥 고치기");
            Vector3 offset = Vector3.zero;
            foreach (Vector3 d in directions[t]) offset += d;
            t.position += offset * (Step * mine);
            PrefabUtility.RecordPrefabInstancePropertyModifications(t);
            moved++;
        }
        return moved;
    }

    // Directions along different axes add up; one already there (or its opposite) is not added again.
    private static void AddDirection(Dictionary<Transform, List<Vector3>> map, Transform t, Vector3 normal)
    {
        if (!map.TryGetValue(t, out List<Vector3> list)) map[t] = list = new List<Vector3>();
        foreach (Vector3 d in list)
            if (Mathf.Abs(Vector3.Dot(d, normal)) > 0.7f) return;
        list.Add(normal);
    }

    private static void Link(Dictionary<Transform, HashSet<Transform>> map, Transform a, Transform b)
    {
        if (!map.TryGetValue(a, out HashSet<Transform> set)) map[a] = set = new HashSet<Transform>();
        set.Add(b);
    }

    // The object to move: the placed model (outermost prefab instance) or the renderer itself.
    private static Transform Mover(Renderer r)
    {
        GameObject root = PrefabUtility.GetOutermostPrefabInstanceRoot(r.gameObject);
        return root != null ? root.transform : r.transform;
    }

    private static string Path(Transform t)
    {
        var parts = new List<string>();
        for (Transform p = t; p != null; p = p.parent) parts.Add(p.name);
        parts.Reverse();
        return string.Join("/", parts);
    }
}
