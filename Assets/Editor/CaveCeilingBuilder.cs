using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Menu "NaWaBa/동굴 천장 덮기 (Stage_Crypt · Stage_Mirror)": the cave kit has no ceiling pieces, so the
// view upward / into the drops showed the black background (looked unfinished, user requests
// 2026-11-30). Without rebuilding the map this adds, over the open scene's cave pieces
// (room / corridor / stairs of Assets/Prefabs/cave):
// - Stage_Mirror: the cave itself upside down on top (MirrorCaveCover: walls carry on up, the
//   turned-over floor in the wall colour is the ceiling, a rock box round it all);
// - Stage_Crypt: a low rocky ceiling over every piece, and at every drop of the course a rock
//   shaft (walls all round + a cap) from the lower corridor up to the upper one, so the fall
//   stays inside the tunnel; the piece under a drop gets no ceiling;
// - per floor level a lid above all of it (closes the gaps between pieces; holes at the drops).
// Everything uses the cave walls' own material and rock colour (their texture spot), faces down /
// inwards (seen from inside, invisible from outside, so a camera outside is never blocked).
// Mesh: Assets/Data/CaveCeiling_<scene>.asset. MirrorCaveBuilder / CryptDescentBuilder call Add at
// the end of a build; running the menu again replaces only "Cave Ceiling (built)".
public static class CaveCeilingBuilder
{
    public const string RootName = "Cave Ceiling (built)";
    private const string CaveFolder = "Assets/Prefabs/cave";
    private const string FallbackMaterialPath = "Assets/Materials/NaWaBa/CaveCeiling.mat";
    private const string DataFolder = "Assets/Data";
    private const float Grid = 0.8f;          // mesh cell (m)
    private const float EdgeBand = 0.8f;      // bumps fade out at the edges (meet the walls)

    private static readonly (string scene, string root, bool flipCover)[] Scenes =
    {
        ("Stage_Crypt", "Crypt (built)", false),        // scripted runner, own first-person camera
        ("Stage_Mirror", "MirrorCave (built)", true),    // physics player, follow camera
    };

    [MenuItem("NaWaBa/동굴 천장 덮기 (Stage_Crypt · Stage_Mirror)")]
    private static void Menu()
    {
        if (EditorApplication.isPlaying) return;
        var scene = EditorSceneManager.GetActiveScene();
        var entry = Scenes.FirstOrDefault(s => s.scene == scene.name);
        GameObject root = entry.root != null ? scene.GetRootGameObjects().FirstOrDefault(g => g.name == entry.root) : null;
        if (root == null)
        {
            EditorUtility.DisplayDialog("NaWaBa · 동굴 천장",
                "Stage_Crypt 또는 Stage_Mirror 씬을 연 뒤 실행하세요.\n(\"Crypt (built)\" / \"MirrorCave (built)\"가 있어야 합니다)", "OK");
            return;
        }
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Cave Ceiling");
        string report = Add(root.transform, entry.flipCover);
        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        EditorUtility.DisplayDialog("NaWaBa · 동굴 천장",
            report + $"\n씬을 저장했습니다. 다시 실행하면 \"{RootName}\"만 새로 만듭니다.", "OK");
    }

    private enum Kind { Room, Corridor, Stairs }

    private struct Piece
    {
        public Rect area;      // root-local XZ
        public float top, bottom;
        public Kind kind;
    }

    private sealed class Builder
    {
        public readonly List<Vector3> vertices = new List<Vector3>();
        public readonly List<int> triangles = new List<int>();
        public Vector2 uv;
    }

    // Builds (or rebuilds) the ceiling under "root" (flipCover = Stage_Mirror: the cave upside down).
    public static string Add(Transform root, bool flipCover)
    {
        Transform old = root.Find(RootName);
        if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
        if (flipCover)
        {
            var cover = new GameObject(RootName);
            Undo.RegisterCreatedObjectUndo(cover, "Cave Ceiling");
            cover.transform.SetParent(root, false);
            string oldMesh = $"{DataFolder}/CaveCeiling_{root.gameObject.scene.name}.asset";   // the earlier dome
            if (AssetDatabase.LoadMainAssetAtPath(oldMesh) != null) AssetDatabase.DeleteAsset(oldMesh);
            string done = MirrorCaveCover.Build(root, cover.transform);
            Debug.Log($"[Cave Ceiling] {root.gameObject.scene.name}: {done}", cover);
            return done;
        }

        Material material = null;
        Vector2 rockUv = Vector2.zero;
        bool haveUv = false;
        var pieces = new List<Piece>();
        foreach (GameObject go in CavePieces(root))
        {
            MeshFilter[] filters = go.GetComponentsInChildren<MeshFilter>();
            if (filters.Length == 0) continue;
            bool any = false;
            Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
            foreach (MeshFilter f in filters)
            {
                if (f.sharedMesh == null) continue;
                Bounds b = f.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3(i % 2 == 0 ? b.min.x : b.max.x, (i / 2) % 2 == 0 ? b.min.y : b.max.y, i / 4 == 0 ? b.min.z : b.max.z);
                    Vector3 p = root.InverseTransformPoint(f.transform.TransformPoint(corner));
                    min = Vector3.Min(min, p);
                    max = Vector3.Max(max, p);
                }
                any = true;
                if (!haveUv && WallUv(f, out rockUv))
                {
                    haveUv = true;
                    material = f.GetComponent<Renderer>() != null ? f.GetComponent<Renderer>().sharedMaterial : null;
                }
            }
            if (!any) continue;
            string name = PrefabUtility.GetCorrespondingObjectFromSource(go).name;
            pieces.Add(new Piece
            {
                area = Rect.MinMaxRect(min.x, min.z, max.x, max.z),
                top = max.y,
                bottom = min.y,
                kind = name.StartsWith("room") ? Kind.Room : name.StartsWith("stairs") ? Kind.Stairs : Kind.Corridor,
            });
        }
        if (pieces.Count == 0)
        {
            Debug.LogWarning("[Cave Ceiling] no cave pieces (" + CaveFolder + ") under " + root.name, root);
            return "동굴 조각을 찾지 못했습니다.";
        }
        if (material == null) { material = FallbackMaterial(); haveUv = false; }

        var holder = new GameObject(RootName);
        Undo.RegisterCreatedObjectUndo(holder, "Cave Ceiling");
        holder.transform.SetParent(root, false);   // the mesh is in the root's local space
        var mesh = new Builder { uv = haveUv ? rockUv : Vector2.zero };

        // The drops of the crypt course: open columns with a rock shaft round them.
        var shafts = new List<(Rect area, float bottom, float top, float upperFloor, int side)>();
        CryptCourse course = root.GetComponent<CryptCourse>();
        if (course != null)
        {
            float t = course.Tile;
            for (int k = 0; k < course.ForkCount; k++)
            {
                Vector3 fork = course.Fork(k);
                foreach (int s in new[] { -1, 1 })
                {
                    Rect area = Rect.MinMaxRect(Mathf.Min(s * 1.5f * t, s * 2.5f * t), fork.z - 0.5f * t,
                                                Mathf.Max(s * 1.5f * t, s * 2.5f * t), fork.z + 0.5f * t);
                    float lowerFloor = fork.y - course.Drop;
                    float lowTop = TopAt(pieces, new Vector2(s * 2f * t, fork.z), lowerFloor, lowerFloor + course.Drop * 0.7f);
                    float upTop = TopAt(pieces, new Vector2(s * 1f * t, fork.z), fork.y, fork.y + course.Drop * 0.7f);
                    shafts.Add((area, lowTop, upTop, fork.y, s));
                }
            }
        }

        int covered = 0;
        foreach (Piece p in pieces)
        {
            Vector2 c = p.area.center;
            if (shafts.Any(sh => sh.area.Contains(c) && p.bottom < sh.bottom)) continue;   // the drop lands here
            Rough(p, mesh);
            covered++;
        }

        foreach (var sh in shafts) Shaft(sh.area, sh.bottom, sh.top, sh.upperFloor, sh.side, mesh);

        // One lid per floor level above all of it; holes where a drop passes through.
        foreach (var level in pieces.Where(p => p.kind != Kind.Stairs).GroupBy(p => Mathf.Round(p.bottom * 2f) / 2f))
        {
            Rect span = level.First().area;
            float top = float.MinValue;
            foreach (Piece p in level)
            {
                span = Rect.MinMaxRect(Mathf.Min(span.xMin, p.area.xMin), Mathf.Min(span.yMin, p.area.yMin),
                                       Mathf.Max(span.xMax, p.area.xMax), Mathf.Max(span.yMax, p.area.yMax));
                top = Mathf.Max(top, p.top);
            }
            span = Rect.MinMaxRect(span.xMin - 1f, span.yMin - 1f, span.xMax + 1f, span.yMax + 1f);
            float y = top + 0.3f;
            var holes = shafts.Where(sh => y > sh.bottom && y < sh.top).Select(sh => sh.area).ToList();
            Lid(span, y, holes, mesh);
        }

        var m = new Mesh { name = "Cave Ceiling", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        m.SetVertices(mesh.vertices);
        m.SetTriangles(mesh.triangles, 0);
        m.SetUVs(0, Enumerable.Repeat(mesh.uv, mesh.vertices.Count).ToList());
        m.RecalculateNormals();
        m.RecalculateBounds();
        m = SaveMesh(m, root.gameObject.scene.name);
        holder.AddComponent<MeshFilter>().sharedMesh = m;
        var renderer = holder.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        // No shadows: the scenes' dim light from above must still reach the floor.
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        string report = $"동굴 조각 {pieces.Count}개 중 {covered}개에 바위 천장" +
                        (shafts.Count > 0 ? $", 낙하 통로 {shafts.Count}개" : "") +
                        (haveUv ? " (벽과 같은 색)" : " (벽 색을 못 읽어 어두운 바위색)") + ".";
        Debug.Log($"[Cave Ceiling] {root.gameObject.scene.name}: {report}", holder);
        return report;
    }

    // Prefab instances of the cave kit's rooms / corridors / stairs (gates and props are not walls).
    private static IEnumerable<GameObject> CavePieces(Transform root)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            if (!PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject)) continue;
            GameObject source = PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject);
            if (source == null) continue;
            if (!AssetDatabase.GetAssetPath(source).StartsWith(CaveFolder + "/")) continue;
            string name = source.name;
            if (name.StartsWith("room") || name.StartsWith("corridor") || name.StartsWith("stairs"))
                yield return t.gameObject;
        }
    }

    // The texture spot of the rock walls: the most used UV among the upper vertices of the mesh.
    private static bool WallUv(MeshFilter filter, out Vector2 uv)
    {
        uv = Vector2.zero;
        Mesh mesh = filter.sharedMesh;
        Vector3[] v;
        Vector2[] uvs;
        try
        {
            v = mesh.vertices;   // editor scripts may read meshes that are not Read/Write enabled
            uvs = mesh.uv;
        }
        catch (System.Exception) { return false; }
        if (v.Length == 0 || uvs.Length != v.Length) return false;
        float low = v.Min(p => p.y), high = v.Max(p => p.y);
        float from = low + (high - low) * 0.55f;
        var counts = new Dictionary<Vector2Int, (int n, Vector2 uv)>();
        for (int i = 0; i < v.Length; i++)
        {
            if (v[i].y < from) continue;
            var key = new Vector2Int(Mathf.RoundToInt(uvs[i].x * 256f), Mathf.RoundToInt(uvs[i].y * 256f));
            counts.TryGetValue(key, out var c);
            counts[key] = (c.n + 1, uvs[i]);
        }
        if (counts.Count == 0) return false;
        uv = counts.Values.OrderByDescending(c => c.n).First().uv;
        return true;
    }

    private static float TopAt(List<Piece> pieces, Vector2 at, float floorFrom, float floorTo)
    {
        float best = float.NaN;
        foreach (Piece p in pieces)
            if (p.area.Contains(at) && p.bottom >= floorFrom - 0.5f && p.bottom <= floorTo)
                best = float.IsNaN(best) ? p.top : Mathf.Max(best, p.top);
        if (!float.IsNaN(best)) return best;
        // Not found: a usual wall height above that floor.
        float typical = pieces.Select(p => p.top - p.bottom).OrderBy(h => h).ElementAt(pieces.Count / 2);
        return floorFrom + typical;
    }

    // ---------- shapes ----------

    // Crypt: rock hanging a little below the wall tops (lumps and short spikes).
    private static float Rough(Piece p, Builder mesh)
    {
        Surface(p.area, mesh, true, (x, z, nx, nz, fade) =>
        {
            float spike = Mathf.PerlinNoise(x * 1.7f + 41f, z * 1.7f + 23f);
            spike = spike > 0.78f ? (spike - 0.78f) / 0.22f : 0f;
            return p.top - 0.02f - (Bumps(x, z) * 0.7f + spike * 0.5f) * fade;
        });
        return 0f;
    }

    private static float Bumps(float x, float z) =>
        Mathf.PerlinNoise(x * 0.23f + 11.3f, z * 0.23f + 5.7f) * 0.65f +
        Mathf.PerlinNoise(x * 0.61f + 3.1f, z * 0.61f + 17.9f) * 0.35f;

    // A height field over "area" (y from height(x, z, nx, nz, fade); nx/nz -1..1 across it,
    // fade 0 at the edge -> 1 inside), facing down.
    private static void Surface(Rect area, Builder mesh, bool down, System.Func<float, float, float, float, float, float> height)
    {
        int nx = Mathf.Max(2, Mathf.CeilToInt(area.width / Grid));
        int nz = Mathf.Max(2, Mathf.CeilToInt(area.height / Grid));
        int start = mesh.vertices.Count;
        for (int j = 0; j <= nz; j++)
        for (int i = 0; i <= nx; i++)
        {
            float x = Mathf.Lerp(area.xMin, area.xMax, (float)i / nx);
            float z = Mathf.Lerp(area.yMin, area.yMax, (float)j / nz);
            float edge = Mathf.Min(Mathf.Min(x - area.xMin, area.xMax - x), Mathf.Min(z - area.yMin, area.yMax - z));
            float fade = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(edge / EdgeBand));
            mesh.vertices.Add(new Vector3(x, height(x, z, (float)i / nx * 2f - 1f, (float)j / nz * 2f - 1f, fade), z));
        }
        for (int j = 0; j < nz; j++)
        for (int i = 0; i < nx; i++)
        {
            int a = start + j * (nx + 1) + i, b = a + 1, c = a + nx + 1, d = c + 1;   // b = +X, c = +Z
            if (down) { Tri(mesh, a, b, c); Tri(mesh, b, d, c); }                    // cross(+X, +Z) = down
            else { Tri(mesh, a, c, b); Tri(mesh, b, c, d); }
        }
    }

    // A rocky wall patch: corner + u (along) x v (up), bumps towards "inward", facing "inward".
    private static void Wall(Vector3 corner, Vector3 u, Vector3 v, Vector3 inward, Builder mesh)
    {
        float lu = u.magnitude, lv = v.magnitude;
        if (lu < 0.01f || lv < 0.01f) return;
        int nu = Mathf.Max(2, Mathf.CeilToInt(lu / Grid)), nv = Mathf.Max(2, Mathf.CeilToInt(lv / Grid));
        int start = mesh.vertices.Count;
        for (int j = 0; j <= nv; j++)
        for (int i = 0; i <= nu; i++)
        {
            Vector3 p = corner + u * ((float)i / nu) + v * ((float)j / nv);
            float edge = Mathf.Min(Mathf.Min(i, nu - i) * lu / nu, Mathf.Min(j, nv - j) * lv / nv);
            float fade = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(edge / EdgeBand));
            float bump = (Mathf.PerlinNoise(p.x * 0.5f + p.y * 0.31f + 7f, p.z * 0.5f - p.y * 0.27f + 3f) * 0.4f + 0.05f) * fade;
            mesh.vertices.Add(p + inward * bump);
        }
        bool flip = Vector3.Dot(Vector3.Cross(u, v), inward) < 0f;
        for (int j = 0; j < nv; j++)
        for (int i = 0; i < nu; i++)
        {
            int a = start + j * (nu + 1) + i, b = a + 1, c = a + nu + 1, d = c + 1;   // b = +u, c = +v
            if (!flip) { Tri(mesh, a, b, c); Tri(mesh, b, d, c); }                  // normal = cross(u, v)
            else { Tri(mesh, a, c, b); Tri(mesh, b, c, d); }
        }
    }

    // A drop of the crypt: rock walls round the column from the lower corridor's top to the upper
    // corridor's top; the side towards the upper corridor stays open above its floor (the way in).
    private static void Shaft(Rect area, float bottom, float top, float upperFloor, int side, Builder mesh)
    {
        float h = top - bottom;
        if (h <= 0.1f) return;
        float inner = side > 0 ? area.xMin : area.xMax, outer = side > 0 ? area.xMax : area.xMin;
        Vector3 up = Vector3.up * h;
        Vector3 along = new Vector3(0f, 0f, area.height);
        // Outer wall and the two side walls.
        Wall(new Vector3(outer, bottom, area.yMin), along, up, Vector3.right * -side, mesh);
        Wall(new Vector3(area.xMin, bottom, area.yMin), new Vector3(area.width, 0f, 0f), up, Vector3.forward, mesh);
        Wall(new Vector3(area.xMin, bottom, area.yMax), new Vector3(area.width, 0f, 0f), up, Vector3.back, mesh);
        // Inner wall below the upper corridor's floor.
        float below = Mathf.Min(top, upperFloor) - bottom;
        if (below > 0.05f) Wall(new Vector3(inner, bottom, area.yMin), along, Vector3.up * below, Vector3.right * side, mesh);
        // Cap.
        Surface(area, mesh, true, (x, z, nx, nz, fade) => top - 0.02f - Bumps(x, z) * 0.5f * fade);
    }

    // A flat lid over "span" with rectangular holes.
    private static void Lid(Rect span, float y, List<Rect> holes, Builder mesh)
    {
        var xs = new List<float> { span.xMin, span.xMax };
        var zs = new List<float> { span.yMin, span.yMax };
        foreach (Rect h in holes)
        {
            xs.Add(Mathf.Clamp(h.xMin, span.xMin, span.xMax)); xs.Add(Mathf.Clamp(h.xMax, span.xMin, span.xMax));
            zs.Add(Mathf.Clamp(h.yMin, span.yMin, span.yMax)); zs.Add(Mathf.Clamp(h.yMax, span.yMin, span.yMax));
        }
        xs = xs.Distinct().OrderBy(v => v).ToList();
        zs = zs.Distinct().OrderBy(v => v).ToList();
        for (int i = 0; i + 1 < xs.Count; i++)
        for (int j = 0; j + 1 < zs.Count; j++)
        {
            var cell = Rect.MinMaxRect(xs[i], zs[j], xs[i + 1], zs[j + 1]);
            if (cell.width < 0.01f || cell.height < 0.01f) continue;
            if (holes.Any(h => h.Contains(cell.center))) continue;
            int a = mesh.vertices.Count;
            mesh.vertices.Add(new Vector3(cell.xMin, y, cell.yMin));
            mesh.vertices.Add(new Vector3(cell.xMax, y, cell.yMin));
            mesh.vertices.Add(new Vector3(cell.xMin, y, cell.yMax));
            mesh.vertices.Add(new Vector3(cell.xMax, y, cell.yMax));
            Tri(mesh, a, a + 1, a + 2);
            Tri(mesh, a + 1, a + 3, a + 2);
        }
    }

    private static void Tri(Builder mesh, int a, int b, int c)
    {
        mesh.triangles.Add(a); mesh.triangles.Add(b); mesh.triangles.Add(c);
    }

    private static Mesh SaveMesh(Mesh mesh, string sceneName)
    {
        if (!AssetDatabase.IsValidFolder(DataFolder)) AssetDatabase.CreateFolder("Assets", "Data");
        string path = $"{DataFolder}/CaveCeiling_{sceneName}.asset";
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null)
        {
            EditorUtility.CopySerialized(mesh, existing);   // keep the asset (and its GUID)
            Object.DestroyImmediate(mesh);
            EditorUtility.SetDirty(existing);
            AssetDatabase.SaveAssets();
            return existing;
        }
        AssetDatabase.CreateAsset(mesh, path);
        AssetDatabase.SaveAssets();
        return mesh;
    }

    // Only when the cave walls' material could not be read: dark rock.
    private static Material FallbackMaterial()
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(FallbackMaterialPath);
        if (material != null) return material;
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        material = new Material(shader) { name = "CaveCeiling" };
        var color = new Color(0.20f, 0.18f, 0.17f);
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        material.color = color;
        if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.08f);
        if (!AssetDatabase.IsValidFolder("Assets/Materials")) AssetDatabase.CreateFolder("Assets", "Materials");
        if (!AssetDatabase.IsValidFolder("Assets/Materials/NaWaBa")) AssetDatabase.CreateFolder("Assets/Materials", "NaWaBa");
        AssetDatabase.CreateAsset(material, FallbackMaterialPath);
        return material;
    }
}
