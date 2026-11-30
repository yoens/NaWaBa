using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// The mirror cave's ceiling (Stage_Mirror, user requests 2026-11-30): a cave vault that grows out
// of the walls, so a wall reads as one rock face from the floor up into the ceiling, with no seam
// between pieces (stacking upside-down pieces showed seams and looked cheap).
// - One height field over the whole cave (all rooms, corridors and stairs at once, 0.6 m grid).
//   The kit's own triangles are sampled into it: where a wall stands (a column that rises most of
//   the wall height) the ceiling sits on the wall top; one cell further in it starts to climb
//   steeply, like the wall carrying on, and flattens towards the middle (high in the rooms, an
//   arch in the corridors, following the stairs up). Outside the walls it stays at wall-top height.
// - Low-poly: flat-shaded facets with a little rock noise, in the walls' own material and colour
//   (their most used texture spot), facing down (invisible from above).
// - A rock-coloured box round it all (unlit, inward) so no gap ever shows the black background,
//   and thin Ground-layer colliders under the vault keep the follow camera inside.
// The walls themselves are not changed. Called by CaveCeilingBuilder (menu "NaWaBa/동굴 천장 덮기 …")
// for Stage_Mirror; meshes are saved to Assets/Data/CaveCover_<scene>.asset.
public static class MirrorCaveCover
{
    private const string CaveFolder = "Assets/Prefabs/cave";
    private const string DataFolder = "Assets/Data";
    private const string BackdropMaterialPath = "Assets/Materials/NaWaBa/CaveBackdrop.mat";
    private const int GroundLayer = 6;
    private const float Cell = 0.6f;
    private const float Rise = 4f;        // how high the vault climbs above the wall tops (m)
    private const float Spring = 2f;      // how quickly: 63 % of Rise this far in from the wall (m)

    private struct Tri
    {
        public Vector3 a, b, c;
        public bool floor;   // faces up (floor, stair treads, wall-top caps)
        public bool steep;   // a wall face (steep, not an underside)
    }

    public static string Build(Transform root, Transform holder)
    {
        var pieces = CavePieces(root).ToList();
        if (pieces.Count == 0) return "동굴 조각을 찾지 못했습니다.";

        var restore = new List<ModelImporter>();
        var tris = new List<Tri>();
        var heights = new List<float>();          // wall height of each piece (top - floor)
        var pieceBoxes = new List<(Rect area, float top)>();
        Material wallMaterial = null;
        Vector2 wallUv = Vector2.zero;
        bool haveUv = false;
        int restored = RestoreStairs(pieces);
        int belowFlight = 0;
        try
        {
            var votes = new Dictionary<Vector2Int, (float area, Vector2 uv)>();
            foreach (GameObject piece in pieces)
            {
                float top = float.MinValue, bottom = float.MaxValue;
                var floors = new List<float>();
                Vector3 lo = Vector3.positiveInfinity, hi = Vector3.negativeInfinity;
                bool stairs = IsStairs(piece);
                foreach (MeshFilter f in piece.GetComponentsInChildren<MeshFilter>())
                {
                    if (f.sharedMesh == null || !Readable(f, restore, out Mesh mesh)) continue;
                    if (wallMaterial == null && f.TryGetComponent(out Renderer r)) wallMaterial = r.sharedMaterial;
                    Vote(mesh, RootRotation(root, f.transform), votes);
                    Matrix4x4 toRoot = root.worldToLocalMatrix * f.transform.localToWorldMatrix;
                    Vector3[] v = mesh.vertices;
                    int[] t = mesh.triangles;
                    Flight flight = stairs ? FindFlight(mesh) : null;
                    for (int i = 0; i < t.Length; i += 3)
                    {
                        if (flight != null && flight.Below(v[t[i]], v[t[i + 1]], v[t[i + 2]])) { belowFlight++; continue; }
                        Vector3 a = toRoot.MultiplyPoint3x4(v[t[i]]), b = toRoot.MultiplyPoint3x4(v[t[i + 1]]), c = toRoot.MultiplyPoint3x4(v[t[i + 2]]);
                        Vector3 n = Vector3.Cross(b - a, c - a);
                        if (n.sqrMagnitude < 1e-10f) continue;
                        float ny = n.normalized.y;
                        bool floor = ny > 0.7f;
                        tris.Add(new Tri { a = a, b = b, c = c, floor = floor, steep = ny <= 0.5f && ny >= -0.5f });
                        if (floor) floors.Add((a.y + b.y + c.y) / 3f);
                        foreach (Vector3 q in new[] { a, b, c })
                        {
                            top = Mathf.Max(top, q.y);
                            bottom = Mathf.Min(bottom, q.y);
                            lo = Vector3.Min(lo, q);
                            hi = Vector3.Max(hi, q);
                        }
                    }
                }
                if (top <= bottom) continue;
                float floorY = floors.Count > 0 ? floors.OrderBy(h => h).ElementAt(floors.Count / 2) : bottom;
                if (!stairs) heights.Add(top - floorY);
                pieceBoxes.Add((Rect.MinMaxRect(lo.x, lo.z, hi.x, hi.z), top));
            }
            if (votes.Count > 0)
            {
                wallUv = votes.Values.OrderByDescending(v => v.area).First().uv;
                haveUv = true;
            }
        }
        finally
        {
            foreach (ModelImporter importer in restore)
            {
                importer.isReadable = false;
                importer.SaveAndReimport();
            }
        }
        if (tris.Count == 0) return "동굴 모델을 읽지 못했습니다.";
        float wallHeight = heights.Count > 0 ? heights.OrderBy(h => h).ElementAt(heights.Count / 2) : 4f;

        // ---- sample the kit into the grid ----
        Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
        foreach (Tri t in tris)
        {
            min = Vector3.Min(min, Vector3.Min(t.a, Vector3.Min(t.b, t.c)));
            max = Vector3.Max(max, Vector3.Max(t.a, Vector3.Max(t.b, t.c)));
        }
        float x0 = min.x - 1f, z0 = min.z - 1f;
        int nx = Mathf.CeilToInt((max.x + 1f - x0) / Cell) + 1, nz = Mathf.CeilToInt((max.z + 1f - z0) / Cell) + 1;
        var steepLow = new float[nx, nz];
        var steepHigh = new float[nx, nz];
        var upLow = new float[nx, nz];       // lowest up-facing surface (floor / stair tread)
        var high = new float[nx, nz];
        for (int i = 0; i < nx; i++)
            for (int j = 0; j < nz; j++)
            {
                steepLow[i, j] = upLow[i, j] = float.MaxValue;
                steepHigh[i, j] = high[i, j] = float.MinValue;
            }
        foreach (Tri t in tris)
        {
            float edge = Mathf.Max((t.b - t.a).magnitude, Mathf.Max((t.c - t.b).magnitude, (t.a - t.c).magnitude));
            int steps = Mathf.Clamp(Mathf.CeilToInt(edge / (Cell * 0.4f)), 1, 200);
            for (int u = 0; u <= steps; u++)
            for (int w = 0; w <= steps - u; w++)
            {
                Vector3 p = t.a + (t.b - t.a) * ((float)u / steps) + (t.c - t.a) * ((float)w / steps);
                int i = Mathf.RoundToInt((p.x - x0) / Cell), j = Mathf.RoundToInt((p.z - z0) / Cell);
                if (i < 0 || j < 0 || i >= nx || j >= nz) continue;
                high[i, j] = Mathf.Max(high[i, j], p.y);
                if (t.floor) upLow[i, j] = Mathf.Min(upLow[i, j], p.y);
                if (t.steep)
                {
                    steepLow[i, j] = Mathf.Min(steepLow[i, j], p.y);
                    steepHigh[i, j] = Mathf.Max(steepHigh[i, j], p.y);
                }
            }
        }

        // Wall columns: wall faces running up at least half the room wall height inside one cell
        // (the stairs' side walls are lower than the rooms'; stair risers, the rock lump in a room
        // and the solid body under the stairs are not walls: only steep faces count).
        var wall = new bool[nx, nz];
        var dist = new float[nx, nz];
        var baseTop = new float[nx, nz];
        var queue = new Queue<Vector2Int>();
        for (int i = 0; i < nx; i++)
        for (int j = 0; j < nz; j++)
        {
            dist[i, j] = float.MaxValue;
            if (steepHigh[i, j] > float.MinValue && steepHigh[i, j] - steepLow[i, j] >= wallHeight * 0.5f)   // stair walls are lower
            {
                wall[i, j] = true;
                dist[i, j] = 0f;
                baseTop[i, j] = high[i, j];
                queue.Enqueue(new Vector2Int(i, j));
            }
        }
        if (queue.Count == 0) return "벽을 찾지 못했습니다.";
        // Distance to the nearest wall (and that wall's top), 8 neighbours.
        while (queue.Count > 0)
        {
            Vector2Int c = queue.Dequeue();
            for (int di = -1; di <= 1; di++)
            for (int dj = -1; dj <= 1; dj++)
            {
                if (di == 0 && dj == 0) continue;
                int i = c.x + di, j = c.y + dj;
                if (i < 0 || j < 0 || i >= nx || j >= nz) continue;
                float d = dist[c.x, c.y] + Cell * ((di != 0 && dj != 0) ? 1.4142f : 1f);
                if (d >= dist[i, j] - 0.001f) continue;
                dist[i, j] = d;
                baseTop[i, j] = baseTop[c.x, c.y];
                queue.Enqueue(new Vector2Int(i, j));
            }
        }

        // Inside the cave: floors well below the nearest wall top, then everything walkable from
        // them (neighbours within a step's height: the stair treads all the way up, even where the
        // nearest wall is the room's below). Wall-top caps and the rock behind the walls are not.
        var inside = new bool[nx, nz];
        var walk = new Queue<Vector2Int>();
        for (int i = 0; i < nx; i++)
        for (int j = 0; j < nz; j++)
            if (!wall[i, j] && upLow[i, j] < float.MaxValue && upLow[i, j] <= baseTop[i, j] - wallHeight * 0.35f)
            {
                inside[i, j] = true;
                walk.Enqueue(new Vector2Int(i, j));
            }
        while (walk.Count > 0)
        {
            Vector2Int c = walk.Dequeue();
            foreach (Vector2Int step in new[] { Vector2Int.right, Vector2Int.left, Vector2Int.up, Vector2Int.down })
            {
                int i = c.x + step.x, j = c.y + step.y;
                if (i < 0 || j < 0 || i >= nx || j >= nz || inside[i, j] || wall[i, j]) continue;
                if (upLow[i, j] == float.MaxValue || Mathf.Abs(upLow[i, j] - upLow[c.x, c.y]) > 0.6f) continue;
                inside[i, j] = true;
                walk.Enqueue(new Vector2Int(i, j));
            }
        }

        // ---- the vault ----
        // The floor under the vault, smoothed over ~2 m: the stairs become one slope (the vault
        // following every tread made steps and hanging cliffs in it).
        var floorSmooth = new float[nx, nz];
        const int Reach = 3;
        for (int i = 0; i < nx; i++)
        for (int j = 0; j < nz; j++)
        {
            if (!inside[i, j]) continue;
            float sum = 0f;
            int n = 0;
            for (int di = -Reach; di <= Reach; di++)
            for (int dj = -Reach; dj <= Reach; dj++)
            {
                int a2 = i + di, b2 = j + dj;
                if (a2 < 0 || b2 < 0 || a2 >= nx || b2 >= nz || !inside[a2, b2]) continue;
                sum += upLow[a2, b2];
                n++;
            }
            floorSmooth[i, j] = sum / n;
        }

        var y = new float[nx, nz];
        for (int i = 0; i < nx; i++)
        for (int j = 0; j < nz; j++)
        {
            float wx = x0 + i * Cell, wz = z0 + j * Cell;
            // Never below what stands in the cell (a wall top, the cap of a lower wall). A wall cell
            // takes the highest wall top round it: rock walls lean out, and a low bulge at a wall's
            // foot must not hang the vault in front of the face rising behind it.
            float WallTop(int ci, int cj)
            {
                float best = high[ci, cj];
                for (int a2 = Mathf.Max(0, ci - 1); a2 <= Mathf.Min(nx - 1, ci + 1); a2++)
                for (int b2 = Mathf.Max(0, cj - 1); b2 <= Mathf.Min(nz - 1, cj + 1); b2++)
                    if (wall[a2, b2]) best = Mathf.Max(best, high[a2, b2]);
                return best;
            }
            float top = wall[i, j] ? WallTop(i, j)
                      : high[i, j] == float.MinValue ? baseTop[i, j] : Mathf.Max(baseTop[i, j], high[i, j]);
            float h = top + 0.03f;
            if (inside[i, j])
            {
                // From the nearest wall top, or a room's wall height above the (smoothed) floor if
                // that is higher (on the stairs the nearest wall may be a lower one).
                h = Mathf.Max(baseTop[i, j], floorSmooth[i, j] + wallHeight) + 0.03f;
                float d = Mathf.Max(0f, dist[i, j] - Cell);          // flat over the wall's own top first
                float noise = (Mathf.PerlinNoise(wx * 0.45f + 13f, wz * 0.45f + 7f) - 0.5f) * 0.6f * Mathf.Clamp01(d / 1.5f);
                h += Rise * (1f - Mathf.Exp(-d / Spring)) + noise;
            }
            y[i, j] = h;
        }
        // Two smoothing passes over the inside (walls stay where they are): no cliffs between cells.
        for (int pass = 0; pass < 2; pass++)
        {
            var next = (float[,])y.Clone();
            for (int i = 1; i + 1 < nx; i++)
            for (int j = 1; j + 1 < nz; j++)
            {
                if (!inside[i, j]) continue;
                float sum = 0f;
                for (int di = -1; di <= 1; di++)
                for (int dj = -1; dj <= 1; dj++) sum += y[i + di, j + dj];
                next[i, j] = Mathf.Max(sum / 9f, y[i, j] - 0.4f);   // never pulled far down
            }
            y = next;
        }

        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        void Face(Vector3 a, Vector3 b, Vector3 c)   // flat shaded: own vertices
        {
            int k = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c);
            triangles.Add(k); triangles.Add(k + 1); triangles.Add(k + 2);
        }
        for (int i = 0; i + 1 < nx; i++)
        for (int j = 0; j + 1 < nz; j++)
        {
            Vector3 a = new Vector3(x0 + i * Cell, y[i, j], z0 + j * Cell);
            Vector3 b = new Vector3(x0 + (i + 1) * Cell, y[i + 1, j], z0 + j * Cell);
            Vector3 c = new Vector3(x0 + i * Cell, y[i, j + 1], z0 + (j + 1) * Cell);
            Vector3 d = new Vector3(x0 + (i + 1) * Cell, y[i + 1, j + 1], z0 + (j + 1) * Cell);
            // cross(+X, +Z) points down: seen from below.
            if (((i + j) & 1) == 0) { Face(a, b, c); Face(b, d, c); }
            else { Face(a, b, d); Face(a, d, c); }
        }
        var vault = new Mesh { name = "Cave Vault", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        vault.SetVertices(vertices);
        vault.SetTriangles(triangles, 0);
        vault.SetUVs(0, Enumerable.Repeat(wallUv, vertices.Count).ToList());
        vault.RecalculateNormals();
        vault.RecalculateBounds();

        var go = new GameObject("Vault");
        Undo.RegisterCreatedObjectUndo(go, "Cave Ceiling");
        go.transform.SetParent(holder, false);
        go.AddComponent<MeshFilter>().sharedMesh = vault;
        var renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = wallMaterial;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        // Camera stops a little above each piece's wall tops (under the vault).
        foreach (var (area, top) in pieceBoxes)
        {
            var box = new GameObject("Ceiling Collider");
            Undo.RegisterCreatedObjectUndo(box, "Cave Ceiling");
            box.transform.SetParent(holder, false);
            box.layer = GroundLayer;
            var collider = box.AddComponent<BoxCollider>();
            collider.center = new Vector3(area.center.x, top + 1.3f, area.center.y);
            collider.size = new Vector3(area.width, 0.3f, area.height);
        }

        float vaultTop = float.MinValue;
        for (int i = 0; i < nx; i++) for (int j = 0; j < nz; j++) vaultTop = Mathf.Max(vaultTop, y[i, j]);
        Mesh backdrop = Backdrop(holder, new Vector3(min.x - 3f, min.y - 1f, min.z - 3f), new Vector3(max.x + 3f, vaultTop + 1f, max.z + 3f),
            wallMaterial, haveUv, wallUv);
        SaveMeshes(new List<Mesh> { vault, backdrop }, root.gameObject.scene.name);

        return $"동굴 전체에 이어진 천장 하나(벽에서 솟아오르는 굴 천장, 최대 +{Rise:0.#} m)" +
               (haveUv ? ", 벽과 같은 색" : ", 벽 색을 못 읽음") + ", 바깥은 바위색 상자로 막음" +
               $", 계단 디딤 블록 안쪽 면 {belowFlight}개는 천장 계산에서 뺌" +
               (restored > 0 ? $", 예전에 깎은 계단 모델을 원래대로 되돌림({restored})." : ".");
    }

    // ---------- the stairs ----------

    // The kit's "stairs" is built from solid steps: each step is a block from the ground up to its
    // tread, so once the treads are above ~2 m their front faces look like walls to the height
    // field, which then pulled the vault down to the treads over the flight (error_1~5,
    // 2026-11-30). The steps' solid and the ground plate under them (everything below the walking
    // surface except the treads) are left out of the height field; the model itself is unchanged.

    // An earlier version drew the stairs with a cut copy of their mesh (the walkway above the flight
    // was never covered: that was the vault). Puts the prefab's own mesh back. Returns how many.
    private static int RestoreStairs(List<GameObject> pieces)
    {
        int restored = 0;
        foreach (GameObject piece in pieces)
        {
            if (!IsStairs(piece)) continue;
            foreach (MeshFilter f in piece.GetComponentsInChildren<MeshFilter>())
            {
                var so = new SerializedObject(f);
                SerializedProperty mesh = so.FindProperty("m_Mesh");
                if (mesh == null || !mesh.prefabOverride) continue;
                PrefabUtility.RevertPropertyOverride(mesh, InteractionMode.UserAction);
                restored++;
            }
        }
        return restored;
    }

    private static bool IsStairs(GameObject piece)
    {
        GameObject source = PrefabUtility.GetCorrespondingObjectFromSource(piece);
        return source != null && source.name.StartsWith("stairs");
    }

    // The flight's walking surface in the mesh's own space: a straight line through the treads.
    private sealed class Flight
    {
        public bool runZ;
        public float slope, offset, low, upper;

        public float Tread(Vector3 p) => Mathf.Clamp(slope * (runZ ? p.z : p.x) + offset, low, upper);

        // Below the walking surface (the steps' solid, the ground plate): not part of the cave's
        // shape as seen from inside. The treads themselves stay.
        public bool Below(Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 centre = (a + b + c) / 3f;
            float line = Tread(centre);
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude > 1e-12f && n.normalized.y > 0.7f && Mathf.Abs(centre.y - line) < 0.35f) return false;
            return Mathf.Max(a.y, Mathf.Max(b.y, c.y)) <= line + 0.4f;
        }
    }

    // Upper floor: the highest up-facing level below the top. Treads: wide up-facing faces in the
    // middle, in between; the line most of them agree with, steeper than ~22° (null: none found).
    private static Flight FindFlight(Mesh mesh)
    {
        Vector3[] v = mesh.vertices;
        int[] t = mesh.triangles;
        if (v.Length == 0) return null;
        Vector3 lo = v[0], hi = v[0];
        foreach (Vector3 p in v) { lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p); }
        bool runZ = hi.z - lo.z >= hi.x - lo.x;   // the flight runs along the longer side
        float Run(Vector3 p) => runZ ? p.z : p.x;
        float Across(Vector3 p) => runZ ? p.x : p.z;
        float middle = (runZ ? lo.x + hi.x : lo.z + hi.z) * 0.5f, width = runZ ? hi.x - lo.x : hi.z - lo.z;

        float upper = float.MinValue;
        var ups = new List<(Vector3 centre, float span)>();
        for (int i = 0; i < t.Length; i += 3)
        {
            Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-12f || n.normalized.y <= 0.7f) continue;
            Vector3 centre = (a + b + c) / 3f;
            float span = Mathf.Max(Across(a), Mathf.Max(Across(b), Across(c))) - Mathf.Min(Across(a), Mathf.Min(Across(b), Across(c)));
            ups.Add((centre, span));
            if (centre.y < hi.y - 1f) upper = Mathf.Max(upper, centre.y);
        }
        var treads = ups.Where(u => Mathf.Abs(Across(u.centre) - middle) < 0.35f * width && u.span >= 0.3f * width &&
                                    u.centre.y > 0.25f && u.centre.y < upper - 0.25f)
                        .Select(u => new Vector2(Run(u.centre), u.centre.y)).ToList();
        int best = -1;
        float slope = 0f, offset = 0f;
        for (int i = 0; i < treads.Count; i++)
        for (int j = i + 1; j < treads.Count; j++)
        {
            if (Mathf.Abs(treads[j].x - treads[i].x) < 0.5f) continue;
            float s = (treads[j].y - treads[i].y) / (treads[j].x - treads[i].x);
            if (Mathf.Abs(s) < 0.4f) continue;
            float o = treads[i].y - s * treads[i].x;
            int count = treads.Count(p => Mathf.Abs(s * p.x + o - p.y) < 0.12f);
            if (count > best) { best = count; slope = s; offset = o; }
        }
        if (best < 3) return null;
        return new Flight { runZ = runZ, slope = slope, offset = offset, low = lo.y, upper = upper };
    }

    // Prefab instances of the cave kit's rooms / corridors / stairs.
    private static IEnumerable<GameObject> CavePieces(Transform root)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            if (t.name == CaveCeilingBuilder.RootName) continue;
            if (!PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject)) continue;
            GameObject source = PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject);
            if (source == null || !AssetDatabase.GetAssetPath(source).StartsWith(CaveFolder + "/")) continue;
            string name = source.name;
            if (name.StartsWith("room") || name.StartsWith("corridor") || name.StartsWith("stairs"))
                yield return t.gameObject;
        }
    }

    private static Quaternion RootRotation(Transform root, Transform t) => Quaternion.Inverse(root.rotation) * t.rotation;

    private static Bounds PieceArea(Transform root, MeshFilter[] filters)
    {
        bool any = false;
        var bounds = new Bounds();
        foreach (MeshFilter f in filters)
        {
            Bounds b = f.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3(i % 2 == 0 ? b.min.x : b.max.x, (i / 2) % 2 == 0 ? b.min.y : b.max.y, i / 4 == 0 ? b.min.z : b.max.z);
                Vector3 p = root.InverseTransformPoint(f.transform.TransformPoint(corner));
                if (!any) { bounds = new Bounds(p, Vector3.zero); any = true; }
                else bounds.Encapsulate(p);
            }
        }
        return bounds;
    }

    // The mesh with its CPU data (Kenney models are imported without Read/Write: switched on for
    // this run and back off afterwards).
    private static bool Readable(MeshFilter f, List<ModelImporter> restore, out Mesh mesh)
    {
        mesh = f.sharedMesh;
        if (mesh == null) return false;
        if (mesh.isReadable) return true;
        var importer = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(mesh)) as ModelImporter;
        if (importer == null) return false;
        if (!restore.Contains(importer))
        {
            importer.isReadable = true;
            importer.SaveAndReimport();
            restore.Add(importer);
        }
        mesh = f.sharedMesh;
        return mesh != null && mesh.isReadable;
    }

    // Area of the vertical faces per texture spot.
    private static void Vote(Mesh mesh, Quaternion toRoot, Dictionary<Vector2Int, (float area, Vector2 uv)> votes)
    {
        Vector3[] v = mesh.vertices;
        Vector2[] uv = mesh.uv;
        if (uv.Length != v.Length) return;
        int[] tris = mesh.triangles;
        for (int i = 0; i < tris.Length; i += 3)
        {
            Vector3 n = toRoot * Vector3.Cross(v[tris[i + 1]] - v[tris[i]], v[tris[i + 2]] - v[tris[i]]);
            float area = n.magnitude * 0.5f;
            if (area < 1e-6f || Mathf.Abs(n.y / (2f * area)) > 0.35f) continue;   // not a wall
            Vector2 c = (uv[tris[i]] + uv[tris[i + 1]] + uv[tris[i + 2]]) / 3f;
            var key = new Vector2Int(Mathf.RoundToInt(c.x * 128f), Mathf.RoundToInt(c.y * 128f));
            votes.TryGetValue(key, out var old);
            votes[key] = (old.area + area, c);
        }
    }

    // One asset file: the first mesh is the main asset, the others are inside it.
    private static void SaveMeshes(List<Mesh> meshes, string sceneName)
    {
        if (!AssetDatabase.IsValidFolder(DataFolder)) AssetDatabase.CreateFolder("Assets", "Data");
        string path = $"{DataFolder}/CaveCover_{sceneName}.asset";
        if (File.Exists(path)) AssetDatabase.DeleteAsset(path);   // the old cover objects were removed with it
        AssetDatabase.CreateAsset(meshes[0], path);
        for (int i = 1; i < meshes.Count; i++) AssetDatabase.AddObjectToAsset(meshes[i], meshes[0]);
        AssetDatabase.SaveAssets();
    }

    // Inward-facing box in the rock colour, lit by nothing (so far walls never fall to black).
    private static Mesh Backdrop(Transform holder, Vector3 lo, Vector3 hi, Material wall, bool haveUv, Vector2 uv)
    {
        var v = new List<Vector3>();
        var t = new List<int>();
        void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d)   // a b c d round, seen from inside
        {
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c); v.Add(d);
            t.Add(i); t.Add(i + 2); t.Add(i + 1);   // normal = cross(c - a, b - a): into the box
            t.Add(i); t.Add(i + 3); t.Add(i + 2);
        }
        Vector3 P(float x, float y, float z) => new Vector3(x, y, z);
        // Points listed so the reversed winding below faces into the box.
        Face(P(lo.x, lo.y, lo.z), P(lo.x, hi.y, lo.z), P(hi.x, hi.y, lo.z), P(hi.x, lo.y, lo.z));   // south (+Z in)
        Face(P(hi.x, lo.y, hi.z), P(hi.x, hi.y, hi.z), P(lo.x, hi.y, hi.z), P(lo.x, lo.y, hi.z));   // north
        Face(P(lo.x, lo.y, hi.z), P(lo.x, hi.y, hi.z), P(lo.x, hi.y, lo.z), P(lo.x, lo.y, lo.z));   // west
        Face(P(hi.x, lo.y, lo.z), P(hi.x, hi.y, lo.z), P(hi.x, hi.y, hi.z), P(hi.x, lo.y, hi.z));   // east
        Face(P(lo.x, hi.y, lo.z), P(lo.x, hi.y, hi.z), P(hi.x, hi.y, hi.z), P(hi.x, hi.y, lo.z));   // top
        Face(P(lo.x, lo.y, lo.z), P(hi.x, lo.y, lo.z), P(hi.x, lo.y, hi.z), P(lo.x, lo.y, hi.z));   // bottom
        var mesh = new Mesh { name = "Cave Backdrop" };
        mesh.SetVertices(v);
        mesh.SetTriangles(t, 0);
        mesh.SetUVs(0, Enumerable.Repeat(uv, v.Count).ToList());
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();

        var go = new GameObject("Rock Backdrop");
        Undo.RegisterCreatedObjectUndo(go, "Cave Ceiling");
        go.transform.SetParent(holder, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = BackdropMaterial(wall, haveUv);
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return mesh;
    }

    // Unlit, the cave texture a little darker (far rock in the gloom).
    private static Material BackdropMaterial(Material wall, bool haveUv)
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(BackdropMaterialPath);
        if (material == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Texture");
            material = new Material(shader) { name = "CaveBackdrop" };
            if (!AssetDatabase.IsValidFolder("Assets/Materials")) AssetDatabase.CreateFolder("Assets", "Materials");
            if (!AssetDatabase.IsValidFolder("Assets/Materials/NaWaBa")) AssetDatabase.CreateFolder("Assets/Materials", "NaWaBa");
            AssetDatabase.CreateAsset(material, BackdropMaterialPath);
        }
        Texture map = wall != null ? (wall.HasProperty("_BaseMap") ? wall.GetTexture("_BaseMap") : wall.mainTexture) : null;
        var tint = new Color(0.45f, 0.43f, 0.42f);
        if (!haveUv || map == null) tint = new Color(0.12f, 0.11f, 0.10f);
        if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", haveUv ? map : null);
        material.mainTexture = haveUv ? map : null;
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", tint);
        material.color = tint;
        EditorUtility.SetDirty(material);
        return material;
    }
}
