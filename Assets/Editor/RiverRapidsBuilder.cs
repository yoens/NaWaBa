using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Menu: NaWaBa > 숲 급류 타기 만들기 (Stage_River)
// Region 3 (숲, code region 2), game 1: jungle river rapids in a boat.
// First run: copies Stage_Gate.unity (or Stage_Grave) to Stage_River.unity, swaps the stage
// controller for RiverStageController, removes the copied course, adds the scene to the Build
// Profile and to NaWaBaStages (region 2) - see StageSceneSetup.
// Every run: (re)builds "River (built)" so that the boat starts where the player stands (+Z =
// downstream) and sets the jungle light / fog.
// Map v3 (2026-12-16 user request "make it new": the old lane forks locked the boat into one
// side, the canyon walls stopped it dead, and the separate water ribbons met with seams):
//   ONE river, one centre line made of straights and arcs, one water ribbon from the start pool
//   to the lake (continuous flowing texture, no seams). The two "forks" are islands in two big
//   bends (RiverCourse.Islands): the inside of the bend is short, narrow and full of rocks and
//   drifting logs, the outside long, wide and simple. The current is the same everywhere; the
//   inside is shorter for real (RiverCourse.Progress). Nothing in the river blocks the boat
//   except rocks / logs that can be steered round; the banks and the islands only keep it in
//   the water (sideways), they never slow it down. Canyon walls are scenery outside the banks.
//   start (S-bends) -> BEND 1 (right, island) -> CANYON (waterfall, slalom)
//   -> BEND 2 (left, island) -> FINAL FALLS -> finish gate -> lake and dock.
// The river is RiverCourse (one lane + islands made here); water / bank / island / ground meshes
// are saved in Assets/Data/RiverCourse_Meshes.asset. Obstacles (RiverObstacle) and scenery can be
// moved freely afterwards; moving the water means building again.
public static class RiverRapidsBuilder
{
    private const string ScenePath = "Assets/Scenes/Stage3/Stage_River.unity";
    private static readonly string[] SourceScenes = { "Assets/Scenes/Stage1/Stage_Gate.unity", "Assets/Scenes/Stage2/Stage_Grave.unity" };
    private const string StageTitle = "숲 1 · 급류 타기";
    private const int Region = 2;
    private const string RootName = "River (built)";
    private const string NatureFolder = "Assets/Prefabs/nature";
    private const string WatercraftFolder = "Assets/Prefabs/watercraft";
    private const string MeshAssetPath = "Assets/Data/RiverCourse_Meshes.asset";
    private const string UndoName = "Build River";
    private const int IgnoreRaycast = 2;
    private const int Lane = 0;

    // ---------- the river (local metres, x = across, z = downstream at the start) ----------

    private enum Part { Pool, Start, Bend1, Canyon, Bend2, Final, Lake, Link, Gorge, Bend3, Rapids, Bend4 }

    private struct Seg
    {
        public float length, turn, radius, halfWidth, drop, islandCenter, islandHalf;
        public Part part;
    }

    // A straight: half width eases to hw over it; drop = a waterfall over the whole straight.
    private static Seg S(Part part, float length, float hw, float drop = 0f) =>
        new Seg { part = part, length = length, halfWidth = hw, drop = drop };

    // An arc: degrees (+ = right), radius of the centre line; island = lateral centre / half width.
    private static Seg A(Part part, float degrees, float radius, float hw, float islandCenter = 0f, float islandHalf = 0f) =>
        new Seg { part = part, turn = degrees, radius = radius, length = Mathf.Abs(degrees) * Mathf.Deg2Rad * radius,
            halfWidth = hw, islandCenter = islandCenter, islandHalf = islandHalf };

    private const float PoolLength = 22f, PoolHalfWidth = 9f;

    // Map v4.1 (2026-12-16 "too short and plain, the two ways too alike, Hard: ~1:20 of river in
    // 1:30"; first play cleared in 58 s): four island bends, each with a different inside, plus a
    // canyon, a log gorge and rapids; forward (throttle) only x1.2 now (ApplyBoatTuning).
    // At 14 m/s (offline simulation, no hits): centre line ~1285 m; the inside of every bend
    // ~78 s (~65 s holding forward), the outside of every bend ~104 s (~87 s holding forward). Bends: radius 55, half width 27, island
    // 28 m wide set 4 m towards the inside -> inner channel ~9 m hugging the bend (radius ~33),
    // outer ~17 m swinging far round (radius ~73).
    private const float BendRadius = 55f, BendHalfWidth = 27f, IslandCenter = 4f, IslandHalf = 14f;

    private static readonly Seg[] Segs =
    {
        // Start: S-bends with rows of rocks.
        S(Part.Start, 30f, 7f),
        A(Part.Start, -25f, 70f, 7f),
        A(Part.Start, 25f, 70f, 7f),
        S(Part.Start, 15f, 7f),
        // Bend 1 (right): inside = rocks and drifting logs.
        S(Part.Link, 30f, BendHalfWidth),
        A(Part.Bend1, 170f, BendRadius, BendHalfWidth, IslandCenter, IslandHalf),
        S(Part.Link, 30f, 7f),
        // Canyon: rock walls, a 3.5 m waterfall, slalom.
        S(Part.Canyon, 25f, 6.5f),
        S(Part.Canyon, 9f, 6.5f, 3.5f),
        A(Part.Canyon, -25f, 60f, 6.5f),
        A(Part.Canyon, 25f, 60f, 6.5f),
        S(Part.Canyon, 20f, 7f),
        // Bend 2 (left): inside = a tight slalom.
        S(Part.Link, 30f, BendHalfWidth),
        A(Part.Bend2, -170f, BendRadius, BendHalfWidth, -IslandCenter, IslandHalf),
        S(Part.Link, 30f, 7f),
        // Gorge: logs drifting across, a 2.5 m drop.
        S(Part.Gorge, 20f, 8f),
        A(Part.Gorge, 20f, 80f, 8f),
        A(Part.Gorge, -20f, 80f, 8f),
        S(Part.Gorge, 9f, 8f, 2.5f),
        S(Part.Gorge, 20f, 8f),
        // Bend 3 (right): inside = logs one after another.
        S(Part.Link, 30f, BendHalfWidth),
        A(Part.Bend3, 140f, BendRadius, BendHalfWidth, IslandCenter, IslandHalf),
        S(Part.Link, 30f, 7f),
        // Rapids: S-bends with rows of rocks.
        S(Part.Rapids, 15f, 7.5f),
        A(Part.Rapids, -20f, 70f, 7.5f),
        A(Part.Rapids, 20f, 70f, 7.5f),
        S(Part.Rapids, 10f, 7.5f),
        // Bend 4 (left): inside = pairs of rocks and logs.
        S(Part.Link, 30f, BendHalfWidth),
        A(Part.Bend4, -130f, BendRadius, BendHalfWidth, -IslandCenter, IslandHalf),
        S(Part.Link, 30f, 7f),
        // Final: rows of rocks to the gate.
        S(Part.Final, 25f, 7f),
        A(Part.Final, -15f, 80f, 7f),
        S(Part.Final, 22f, 7f),
    };

    // After the finish (seen, not raced): the lake.
    private static readonly Seg[] LakeSegs =
    {
        S(Part.Lake, 15f, 15f),
        S(Part.Lake, 18f, 16f),
        S(Part.Lake, 14f, 10f),
    };

    // The whole water ribbon: points (y = water height), half widths, distance from the start line
    // (negative in the pool), part. finishIndex = the last point of the raced lane.
    private static readonly List<Vector3> pathPoints = new List<Vector3>();
    private static readonly List<float> pathWidths = new List<float>();
    private static readonly List<float> pathS = new List<float>();
    private static readonly List<Part> pathParts = new List<Part>();
    private static readonly List<(float from, float to)> falls = new List<(float, float)>();
    private static readonly List<RiverCourse.Island> islands = new List<RiverCourse.Island>();
    private static int startIndex, finishIndex;
    private static float finishS;

    private static void MakePath()
    {
        pathPoints.Clear(); pathWidths.Clear(); pathS.Clear(); pathParts.Clear(); falls.Clear(); islands.Clear();
        Vector3 at = new Vector3(0f, 0f, -PoolLength);
        float heading = 0f, s = -PoolLength, width = PoolHalfWidth;
        Add(at, width, s, Part.Pool);
        void Run(Seg seg)
        {
            int n = Mathf.Max(2, Mathf.CeilToInt(seg.length / 1.5f));
            float step = seg.length / n, startWidth = width, startY = at.y, segFrom = s;
            for (int k = 1; k <= n; k++)
            {
                float u = k / (float)n;
                if (seg.turn != 0f)
                {
                    // Mid-point heading: an exact arc in small chords.
                    float turnStep = seg.turn / n;
                    float mid = heading + turnStep * 0.5f;
                    heading += turnStep;
                    at += new Vector3(Mathf.Sin(mid * Mathf.Deg2Rad), 0f, Mathf.Cos(mid * Mathf.Deg2Rad)) * step;
                }
                else at += new Vector3(Mathf.Sin(heading * Mathf.Deg2Rad), 0f, Mathf.Cos(heading * Mathf.Deg2Rad)) * step;
                at.y = startY - seg.drop * Mathf.SmoothStep(0f, 1f, u);
                s += step;
                width = Mathf.Lerp(startWidth, seg.halfWidth, Mathf.SmoothStep(0f, 1f, u));
                Add(at, width, s, seg.part);
            }
            if (seg.drop > 0f) falls.Add((segFrom, s));
            if (seg.islandHalf > 0f)
                islands.Add(new RiverCourse.Island { lane = Lane, from = segFrom, to = s, center = seg.islandCenter, halfWidth = seg.islandHalf });
        }
        Run(S(Part.Pool, PoolLength, 7f));
        startIndex = pathPoints.Count - 1;
        foreach (Seg seg in Segs) Run(seg);
        finishIndex = pathPoints.Count - 1;
        finishS = s;
        foreach (Seg seg in LakeSegs) Run(seg);
    }

    private static void Add(Vector3 p, float w, float s, Part part)
    {
        pathPoints.Add(p); pathWidths.Add(w); pathS.Add(s); pathParts.Add(part);
    }

    private static bool NearFall(float s, float margin)
    {
        foreach (var (from, to) in falls)
            if (s > from - margin && s < to + margin) return true;
        return false;
    }

    private static Part PartAt(float s)
    {
        for (int i = 0; i < pathS.Count; i++) if (pathS[i] >= s) return pathParts[i];
        return Part.Lake;
    }

    private const float BankWidth = 1.8f;
    private const float FlowTile = 16f;   // = RiverWaterFlow.tileLength

    private static Mats m;
    private static System.Random random;

    [MenuItem("NaWaBa/숲 급류 타기 만들기 (Stage_River)")]
    private static void Build()
    {
        if (EditorApplication.isPlaying) return;
        if (!StageSceneSetup.OpenOrCopy(ScenePath, SourceScenes, "NaWaBa · 숲 급류", Convert)) return;
        StageSceneSetup.Register(ScenePath, StageTitle, Region);
        Scene scene = EditorSceneManager.GetActiveScene();

        RiverStageController stage = Object.FindFirstObjectByType<RiverStageController>();
        ClimbActorController actor = Object.FindFirstObjectByType<ClimbActorController>();
        if (stage == null || actor == null)
        {
            EditorUtility.DisplayDialog("NaWaBa", "Stage_River 씬에 RiverStageController와 플레이어가 필요합니다.", "OK");
            return;
        }
        string[] needed = { "canoe", "rock_largeA", "log_large", "tree_palmTall" };
        string missing = string.Join(", ", needed.Where(n => Kit(NatureFolder, n) == null));
        if (missing.Length > 0)
        {
            EditorUtility.DisplayDialog("NaWaBa", NatureFolder + " 에서 nature 프리팹을 찾지 못했습니다: " + missing, "OK");
            return;
        }

        GameObject old = Find(scene, RootName);
        if (old != null && !EditorUtility.DisplayDialog("NaWaBa · 숲 급류",
                "이미 만들어진 급류 코스가 있습니다. 다시 만들면 \"" + RootName + "\" 안에서 직접 수정한 내용" +
                "(바위·통나무 위치 포함)이 사라집니다.\n(Ctrl+Z로 되돌릴 수 있음, 물 메시는 새 모양으로 남음)", "다시 만들기", "취소"))
            return;

        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName(UndoName);
        if (old != null) Undo.DestroyObjectImmediate(old);
        cache.Clear();
        boundsCache.Clear();
        m = Mats.Load();
        random = new System.Random(7);
        MakePath();

        var root = New(RootName, null);
        Quaternion yaw = Quaternion.Euler(0f, actor.transform.eulerAngles.y, 0f);
        root.transform.SetPositionAndRotation(actor.transform.position, yaw);
        Transform t = root.transform;
        Transform waterRoot = New("Water", t).transform;
        Transform obstacles = New("Obstacles", t).transform;
        Transform scenery = New("Scenery", t).transform;

        // One lane from the start line to the finish gate.
        var lane = new RiverCourse.Lane
        {
            name = "River", label = "JUNGLE RIVER", next = new int[0],
            points = pathPoints.GetRange(startIndex, finishIndex - startIndex + 1).ToArray(),
            halfWidths = pathWidths.GetRange(startIndex, finishIndex - startIndex + 1).ToArray(),
        };
        var course = Undo.AddComponent<RiverCourse>(root);
        course.Configure(new[] { lane }, 0, islands.ToArray());
        EditorUtility.SetDirty(course);

        BuildWater(waterRoot);
        BuildIslands(waterRoot, course);
        BuildObstacles(obstacles, course);
        BuildScenery(scenery, course);
        Transform boat = BuildBoat(t);
        BuildFinish(scenery, course);
        BuildDock(scenery, course);
        BuildFloaters(New("Drifting Leaves", t).transform, course);
        ApplyJungleLook();

        var so = new SerializedObject(stage);
        so.FindProperty("course").objectReferenceValue = course;
        so.FindProperty("boat").objectReferenceValue = boat;
        so.ApplyModifiedProperties();
        ApplyBoatTuning(stage);

        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Selection.activeGameObject = root;
        Debug.Log($"[River] built v3: centre line {course.Get(0).Length:0} m, {islands.Count} islands, {obstacles.childCount} obstacles. Scene saved.");
        EditorUtility.DisplayDialog("NaWaBa · 숲 급류",
            "정글 급류 코스(새 맵)를 만들고 씬을 저장했습니다.\n" + ScenePath + "\n\n" +
            "· 한 줄기 강 + 큰 굽이 4곳의 섬: 안쪽 = 짧고 좁고 장애물 많음, 바깥 = 길고 넓고 단순(약 26초 더 걸림)\n" +
            "· 물살 속도는 어디나 같음, 강가·섬은 옆으로만 막고 속도를 줄이지 않음\n" +
            "· 시간·내구도: 난이도 에셋의 River Time Limit / River Hull\n" +
            "· 바위·통나무(Obstacles)는 옮겨도 됩니다(판정은 위치를 그대로 읽음).\n" +
            "· 물길 모양은 빌더 숫자(RiverRapidsBuilder.Segs)로 정해집니다.", "OK");
    }

    // ---------- path queries (local, flat) ----------

    private static Vector3 RightAt(List<Vector3> p, int i)
    {
        Vector3 a = p[Mathf.Max(0, i - 1)], b = p[Mathf.Min(p.Count - 1, i + 1)];
        Vector3 d = b - a;
        d.y = 0f;
        d = d.sqrMagnitude > 0.0001f ? d.normalized : Vector3.forward;
        return RiverCourse.Right(d);
    }

    // Inside the water ribbon (islands count as water here), with a margin added to the half width.
    private static bool InWater(Vector3 local, float margin)
    {
        for (int i = 0; i < pathPoints.Count; i++)
        {
            float dx = local.x - pathPoints[i].x, dz = local.z - pathPoints[i].z;
            float r = pathWidths[i] + margin;
            if (dx * dx + dz * dz < r * r) return true;
        }
        return false;
    }

    // The water height where a point is level with the river (projected onto the nearest piece of
    // centre line, so it follows a waterfall smoothly), its distance from the centre and the half width.
    private static float WaterY(Vector3 local, out float distance, out float halfWidth)
    {
        int near = 0;
        float best = float.MaxValue;
        for (int i = 0; i < pathPoints.Count; i++)
        {
            float dx = local.x - pathPoints[i].x, dz = local.z - pathPoints[i].z;
            float d = dx * dx + dz * dz;
            if (d < best) { best = d; near = i; }
        }
        float y = pathPoints[near].y;
        halfWidth = pathWidths[near];
        distance = Mathf.Sqrt(best);
        var p = new Vector2(local.x, local.z);
        foreach (int a in new[] { near - 1, near })
        {
            if (a < 0 || a + 1 >= pathPoints.Count) continue;
            var pa = new Vector2(pathPoints[a].x, pathPoints[a].z);
            var pb = new Vector2(pathPoints[a + 1].x, pathPoints[a + 1].z);
            Vector2 ab = pb - pa;
            float t = Mathf.Clamp01(Vector2.Dot(p - pa, ab) / Mathf.Max(0.0001f, ab.sqrMagnitude));
            float d = Vector2.Distance(p, pa + ab * t);
            if (d > distance + 0.001f) continue;
            distance = d;
            y = Mathf.Lerp(pathPoints[a].y, pathPoints[a + 1].y, t);
            halfWidth = Mathf.Lerp(pathWidths[a], pathWidths[a + 1], t);
        }
        return y;
    }

    // Ground beside the river: level with the water next to it.
    private static Vector3 OnGround(Vector3 local) => new Vector3(local.x, WaterY(local, out _, out _) - 0.05f, local.z);

    // The ground mesh: under the water it is a riverbed 1.6 m down - deep enough that the 4 m grid
    // never pokes through the water on a waterfall's curve (that showed as a break in the water).
    private static Vector3 GroundVertex(Vector3 local)
    {
        float y = WaterY(local, out float distance, out float hw);
        return new Vector3(local.x, y - (distance < hw + 0.8f ? 1.6f : 0.05f), local.z);
    }

    // ---------- water, banks and ground ----------

    private static void BuildWater(Transform parent)
    {
        Mesh waterMesh = MeshAsset("River Water");
        Mesh bankMesh = MeshAsset("River Banks");
        Mesh groundMesh = MeshAsset("River Ground");

        // One ribbon, one material, UVs running on without a break: the streaks flow as one river.
        var wv = new List<Vector3>();
        var wu = new List<Vector2>();
        var wt = new List<int>();
        var white = new List<int>();
        for (int i = 0; i < pathPoints.Count; i++)
        {
            Vector3 r = RightAt(pathPoints, i);
            wv.Add(pathPoints[i] - r * pathWidths[i]);
            wv.Add(pathPoints[i] + r * pathWidths[i]);
            float v = (pathS[i] + PoolLength) / FlowTile;
            wu.Add(new Vector2(-pathWidths[i] / 8f, v));
            wu.Add(new Vector2(pathWidths[i] / 8f, v));
        }
        // The waterfalls (and a few metres of white water below them) take the foamy streaks: same
        // material, same UVs, so the surface runs on without a seam and only turns white.
        for (int i = 0; i < pathPoints.Count - 1; i++)
        {
            float mid = (pathS[i] + pathS[i + 1]) * 0.5f;
            bool foamy = false;
            foreach (var (from, to) in falls) if (mid > from - 1f && mid < to + 7f) foamy = true;
            Quad(foamy ? white : wt, i * 2);
        }
        waterMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        waterMesh.SetVertices(wv);
        waterMesh.SetUVs(0, wu);
        waterMesh.subMeshCount = 2;
        waterMesh.SetTriangles(wt, 0);
        waterMesh.SetTriangles(white, 1);
        Finish(waterMesh);

        var bv = new List<Vector3>();
        var bt = new List<int>();
        foreach (float side in new[] { -1f, 1f })
        {
            int b = bv.Count;
            for (int i = 0; i < pathPoints.Count; i++)
            {
                Vector3 r = RightAt(pathPoints, i) * side;
                Vector3 inner = pathPoints[i] + r * (pathWidths[i] - 0.3f) + Vector3.up * -0.03f;
                Vector3 outer = pathPoints[i] + r * (pathWidths[i] + BankWidth) + Vector3.up * -0.03f;
                if (side > 0f) { bv.Add(inner); bv.Add(outer); }
                else { bv.Add(outer); bv.Add(inner); }
            }
            for (int i = 0; i < pathPoints.Count - 1; i++) Quad(bt, b + i * 2);
        }
        bankMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        bankMesh.SetVertices(bv);
        bankMesh.SetTriangles(bt, 0);
        Finish(bankMesh);

        // Grass under everything, at the height of the nearest water.
        Bounds area = new Bounds(new Vector3(pathPoints[0].x, 0f, pathPoints[0].z), Vector3.zero);
        foreach (Vector3 p in pathPoints) area.Encapsulate(new Vector3(p.x, 0f, p.z));
        area.Expand(new Vector3(240f, 0f, 240f));
        const float cell = 4f;
        int cols = Mathf.CeilToInt(area.size.x / cell) + 1, rows = Mathf.CeilToInt(area.size.z / cell) + 1;
        var gv = new List<Vector3>(cols * rows);
        var gt = new List<int>();
        for (int zi = 0; zi < rows; zi++)
            for (int xi = 0; xi < cols; xi++)
                gv.Add(GroundVertex(new Vector3(area.min.x + xi * cell, 0f, area.min.z + zi * cell)));
        for (int zi = 0; zi < rows - 1; zi++)
            for (int xi = 0; xi < cols - 1; xi++)
            {
                int a = zi * cols + xi, b = a + 1, c = a + cols, d = c + 1;
                gt.Add(a); gt.Add(c); gt.Add(b);
                gt.Add(b); gt.Add(c); gt.Add(d);
            }
        groundMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        groundMesh.SetVertices(gv);
        groundMesh.SetTriangles(gt, 0);
        Finish(groundMesh);
        AssetDatabase.SaveAssets();

        MeshObject(parent, "Water Surface", waterMesh, new[] { m.water, m.water }).AddComponent<RiverWaterFlow>().SetStyles(0, 2);
        MeshObject(parent, "Banks", bankMesh, new[] { m.mud });
        MeshObject(parent, "Ground (jungle floor)", groundMesh, new[] { m.grass });
    }

    // Each island: a low mound (muddy edge, grass top) the same outline the boat is kept off.
    private static void BuildIslands(Transform parent, RiverCourse course)
    {
        Mesh mesh = MeshAsset("River Islands");
        var v = new List<Vector3>();
        var mud = new List<int>();
        var top = new List<int>();
        foreach (RiverCourse.Island island in course.Islands)
        {
            int first = v.Count, rowCount = 0;
            for (float s = island.from; ; s = Mathf.Min(island.to, s + 1.5f))
            {
                Vector3 c = course.Sample(Lane, s, out Vector3 tan, out _);
                Vector3 r = RiverCourse.Right(tan);
                float half = island.halfWidth * RiverCourse.IslandShape((s - island.from) / (island.to - island.from));
                float l = island.center - half, rr = island.center + half;
                v.Add(c + r * (l - 0.4f) + Vector3.up * -0.4f);
                v.Add(c + r * l + Vector3.up * 0.15f);
                v.Add(c + r * island.center + Vector3.up * (0.15f + Mathf.Min(1f, half * 0.2f)));
                v.Add(c + r * rr + Vector3.up * 0.15f);
                v.Add(c + r * (rr + 0.4f) + Vector3.up * -0.4f);
                rowCount++;
                if (s >= island.to) break;
            }
            for (int i = 0; i < rowCount - 1; i++)
                for (int j = 0; j < 4; j++)
                {
                    int a = first + i * 5 + j, b = a + 1, c = a + 5, d = c + 1;
                    List<int> list = j == 0 || j == 3 ? mud : top;
                    list.Add(a); list.Add(c); list.Add(b);
                    list.Add(b); list.Add(c); list.Add(d);
                }
        }
        mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(v);
        mesh.subMeshCount = 2;
        mesh.SetTriangles(mud, 0);
        mesh.SetTriangles(top, 1);
        Finish(mesh);
        AssetDatabase.SaveAssets();
        MeshObject(parent, "Islands", mesh, new[] { m.mud, m.grass });
    }

    // Height of an island's top at (s, lateral) above the water (matches BuildIslands).
    private static float IslandTop(RiverCourse.Island island, float s, float lateral)
    {
        float half = island.halfWidth * RiverCourse.IslandShape((s - island.from) / (island.to - island.from));
        if (half <= 0.01f) return 0.15f;
        float k = Mathf.Clamp01(1f - Mathf.Abs(lateral - island.center) / half);
        return 0.15f + Mathf.Min(1f, half * 0.2f) * k;
    }

    // First copy only: controller swap, old course removed.
    private static void Convert(Scene scene)
    {
        StageSceneSetup.ReplaceController<RiverStageController>(scene);
        StageSceneSetup.RemoveRoots(scene, "GatePuzzle (built)", "Graveyard (built)", "Night Lights (built)",
            "Crypt (built)", "MirrorCave (built)", ClimbCourseBuilder.SharedCastleName);
        Debug.Log("[River] Stage_River created. Root objects kept: " +
            string.Join(", ", scene.GetRootGameObjects().Select(g => g.name)));
    }

    // Warm light through a humid green haze; the sky clears to the haze colour.
    private static void ApplyJungleLook()
    {
        var haze = new Color(0.47f, 0.6f, 0.45f);
        foreach (Light light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            if (light.type == LightType.Directional)
            {
                Undo.RecordObject(light, UndoName);
                Undo.RecordObject(light.transform, UndoName);
                light.color = new Color(1f, 0.94f, 0.78f);
                light.intensity = 1.05f;
                light.transform.rotation = Quaternion.Euler(55f, -30f, 0f);
            }
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.58f, 0.7f, 0.56f);
        RenderSettings.ambientEquatorColor = new Color(0.36f, 0.46f, 0.3f);
        RenderSettings.ambientGroundColor = new Color(0.18f, 0.23f, 0.13f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Exponential;
        RenderSettings.fogDensity = 0.013f;
        RenderSettings.fogColor = haze;
        foreach (ClimbCameraController follow in Object.FindObjectsByType<ClimbCameraController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            Camera camera = follow.GetComponent<Camera>();
            if (camera == null) continue;
            Undo.RecordObject(camera, UndoName);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = haze;
        }
    }

    private static void Finish(Mesh mesh)
    {
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        EditorUtility.SetDirty(mesh);
    }

    // Rows of two vertices (left, right): one quad facing up from row a to the next.
    private static void Quad(List<int> tris, int a)
    {
        int b = a + 1, c = a + 2, d = a + 3;
        tris.Add(a); tris.Add(c); tris.Add(b);
        tris.Add(b); tris.Add(c); tris.Add(d);
    }

    private static Mesh MeshAsset(string name)
    {
        Mesh mesh = AssetDatabase.LoadAllAssetsAtPath(MeshAssetPath).OfType<Mesh>().FirstOrDefault(x => x.name == name);
        if (mesh != null)
        {
            mesh.Clear();
            return mesh;
        }
        mesh = new Mesh { name = name };
        if (!System.IO.File.Exists(MeshAssetPath))
        {
            if (!AssetDatabase.IsValidFolder("Assets/Data")) AssetDatabase.CreateFolder("Assets", "Data");
            AssetDatabase.CreateAsset(mesh, MeshAssetPath);
        }
        else AssetDatabase.AddObjectToAsset(mesh, MeshAssetPath);
        return mesh;
    }

    private static GameObject MeshObject(Transform parent, string name, Mesh mesh, Material[] materials)
    {
        var go = New(name, parent);
        go.layer = IgnoreRaycast;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterials = materials;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go;
    }

    // ---------- obstacles ----------

    private static readonly string[] RockNames = { "rock_largeA", "rock_largeB", "rock_largeC", "rock_largeD", "rock_largeE", "rock_largeF" };

    private static (float from, float to) Range(Part part)
    {
        float from = float.MaxValue, to = float.MinValue;
        for (int i = startIndex; i <= finishIndex; i++)
            if (pathParts[i] == part) { from = Mathf.Min(from, pathS[i]); to = Mathf.Max(to, pathS[i]); }
        return (from, to);
    }

    // Map v3.1 (2026-12-16 "too easy"): rows of rocks with one gap that jumps side to side, so the
    // boat has to keep moving; drifting logs to time; the outside of a bend is simpler than the
    // inside but no longer empty. Rows ~12.5 m apart (~0.9 s at the 14 m/s current).
    private static readonly float[][] Rows =
    {
        new[] { -4.6f, -0.6f },   // gap right
        new[] { 0.6f, 4.6f },     // gap left
        new[] { -5f, 5f },        // gap middle
        new[] { -2.6f, 2.6f },    // gaps at both banks and in the middle
    };
    private static readonly int[] RowOrder = { 0, 1, 2, 0, 3, 1, 2, 1, 0, 3 };

    private static void BuildObstacles(Transform parent, RiverCourse course)
    {
        int n;

        // Start: one rock to get the feel, then rows (the gap moves every row).
        var (_, startTo) = Range(Part.Start);
        Rock(parent, course, 22f, 0f, 2f);
        n = 0;
        for (float s = 36f; s < startTo + 14f; s += 12.5f, n++)
            foreach (float x in Rows[RowOrder[n % RowOrder.Length]]) Rock(parent, course, s, x, 2f);

        for (int k = 0; k < course.Islands.Length; k++)
        {
            RiverCourse.Island island = course.Islands[k];
            float inner = island.center >= 0f ? 1f : -1f;   // the inside of the bend
            float length = island.to - island.from;

            // A slow log across the widening mouth before the island.
            Log(parent, course, island.from - 9f, 0f, 3f, 3.5f, 3.8f, 0.2f);

            // Inside: short but busy, a different mix in each bend (every ~10 m).
            //   bend 1: rock, rock, drifting log, rock   bend 2: tight slalom, a pair every 4th
            //   bend 3: drifting logs, a rock between   bend 4: rock pairs with a moving gap, logs
            n = 0;
            float step = k == 1 ? 8.5f : 10f;
            for (float s = island.from + length * 0.08f; s < island.to - length * 0.08f; s += step, n++)
            {
                course.IslandAt(Lane, s, out float left, out float right, out _);
                course.Sample(Lane, s, out _, out float hw);
                float edge = inner > 0f ? right : -left;            // island edge, measured inwards
                float channel = hw - edge;
                if (channel < 3f) continue;
                float At(float f) => inner * (edge + channel * f);
                void Drift() => Log(parent, course, s, At(0.5f), channel * 0.25f, channel * 0.2f, 2.2f + (n % 3) * 0.4f, (n * 0.31f) % 1f);
                if (k == 0)
                {
                    if (n % 4 == 0) Rock(parent, course, s, At(0.28f), 1.9f);
                    else if (n % 4 == 1) Rock(parent, course, s, At(0.72f), 1.9f);
                    else if (n % 4 == 2) Drift();
                    else Rock(parent, course, s, At(0.5f), 2f);
                }
                else if (k == 1)
                {
                    if (n % 4 == 3) { Rock(parent, course, s, At(0.2f), 1.8f); Rock(parent, course, s, At(0.8f), 1.8f); }
                    else Rock(parent, course, s, At(n % 2 == 0 ? 0.32f : 0.68f), 1.9f);
                }
                else if (k == 2)
                {
                    if (n % 2 == 0) Drift();
                    else Rock(parent, course, s, At(n % 4 == 1 ? 0.3f : 0.7f), 1.9f);
                }
                else
                {
                    // bend 4: a pair with a gap that moves, then a drifting log
                    if (n % 3 == 2) Drift();
                    else { Rock(parent, course, s, At(n % 2 == 0 ? 0.18f : 0.5f), 1.8f); Rock(parent, course, s, At(n % 2 == 0 ? 0.5f : 0.82f), 1.8f); }
                }
            }

            // Outside: long and simpler - a rock near the bank, a rock mid-channel, a slow log.
            n = 0;
            for (float s = island.from + length * 0.12f; s < island.to - length * 0.1f; s += 17f, n++)
            {
                course.IslandAt(Lane, s, out float left, out float right, out _);
                course.Sample(Lane, s, out _, out float hw);
                float edge = inner > 0f ? -left : right;            // island edge, measured outwards
                float channel = hw - edge;
                if (channel < 4f) continue;
                switch (n % 3)
                {
                    case 0: Rock(parent, course, s, -inner * (hw - 2.4f), 2.2f); break;
                    case 1: Rock(parent, course, s, -inner * (edge + channel * 0.45f), 2.2f); break;
                    default: Log(parent, course, s, -inner * (edge + channel * 0.5f), channel * 0.2f, channel * 0.22f, 4.2f, (n * 0.23f) % 1f); break;
                }
            }
        }

        // Canyon: tight slalom every 9 m with a drifting log every 4th (none on the waterfall).
        var (canyonFrom, canyonTo) = Range(Part.Canyon);
        n = 0;
        for (float s = canyonFrom + 6f; s < canyonTo - 4f; s += 10f, n++)
        {
            if (NearFall(s, 7f)) continue;
            if (n % 4 == 3) Log(parent, course, s, 0f, 2f, 2f, 2.6f, (n * 0.37f) % 1f);
            else Rock(parent, course, s, n % 2 == 0 ? 2.4f : -2.4f, 2f);
        }

        // Gorge: logs drifting across one after another, a rock between (none on the drop).
        var (gorgeFrom, gorgeTo) = Range(Part.Gorge);
        n = 0;
        for (float s = gorgeFrom + 8f; s < gorgeTo - 4f; s += 11f, n++)
        {
            if (NearFall(s, 7f)) continue;
            if (n % 2 == 0) Log(parent, course, s, 0f, 2.4f, 3f, 2.4f + (n % 3) * 0.5f, (n * 0.41f) % 1f);
            else Rock(parent, course, s, n % 4 == 1 ? 3.2f : -3.2f, 2f);
        }

        // Rapids: rows of rocks.
        var (rapidsFrom, rapidsTo) = Range(Part.Rapids);
        n = 5;
        for (float s = rapidsFrom + 6f; s < rapidsTo + 10f; s += 12.5f, n++)
            foreach (float x in Rows[RowOrder[n % RowOrder.Length]]) Rock(parent, course, s, x, 2f);

        // Final: rows again (none on the waterfall), the last 22 m before the gate clear.
        var (finalFrom, finalTo) = Range(Part.Final);
        n = 3;
        for (float s = finalFrom + 8f; s < finalTo - 22f; s += 12.5f, n++)
        {
            if (NearFall(s, 8f)) continue;
            foreach (float x in Rows[RowOrder[n % RowOrder.Length]]) Rock(parent, course, s, x, 2f);
        }
    }

    private static Transform Holder(Transform parent, RiverCourse course, float s, float lateral, string name)
    {
        Vector3 c = course.Sample(Lane, s, out Vector3 tangent, out _);
        var go = New(name, parent);
        go.layer = IgnoreRaycast;
        go.transform.localPosition = c + RiverCourse.Right(tangent) * lateral;
        go.transform.localRotation = Quaternion.LookRotation(tangent, Vector3.up);
        return go.transform;
    }

    // size = how wide the rock looks; it hits a little inside that (rocks are not round).
    private static void Rock(Transform parent, RiverCourse course, float s, float lateral, float size)
    {
        Transform holder = Holder(parent, course, s, lateral, $"Rock {s:0}");
        GameObject prefab = Kit(NatureFolder, RockNames[random.Next(RockNames.Length)]) ?? Kit(NatureFolder, "rock_largeA");
        Bounds b = Measure(prefab);
        float scale = size / Mathf.Max(0.01f, Mathf.Max(b.size.x, b.size.z));
        Place(holder, prefab, Vector3.down * 0.35f, (float)random.NextDouble() * 360f, scale);
        float narrow = Mathf.Min(b.size.x, b.size.z) * scale * 0.5f;
        float wide = Mathf.Max(b.size.x, b.size.z) * scale * 0.5f;
        var obstacle = holder.gameObject.AddComponent<RiverObstacle>();
        obstacle.Configure(Mathf.Max(0.4f, narrow * 0.85f), 0f, 0f, 4f, 0f);
        obstacle.ConfigureBlock((narrow + wide) * 0.5f * 0.9f, false);
    }

    // A log across the stream (local X of the holder = across), optionally drifting sideways.
    private static void Log(Transform parent, RiverCourse course, float s, float lateral, float halfLength,
        float sway, float period, float phase)
    {
        Transform holder = Holder(parent, course, s, lateral, $"Log {s:0}");
        GameObject prefab = Kit(NatureFolder, "log_large") ?? Kit(NatureFolder, "log");
        Bounds b = Measure(prefab);
        bool alongX = b.size.x >= b.size.z;
        float length = alongX ? b.size.x : b.size.z;
        float scale = halfLength * 2f / Mathf.Max(0.01f, length);
        Place(holder, prefab, Vector3.down * 0.2f, alongX ? 0f : 90f, scale);
        float thick = Mathf.Max(0.3f, Mathf.Min(b.size.y, alongX ? b.size.z : b.size.x) * scale * 0.5f);
        var obstacle = holder.gameObject.AddComponent<RiverObstacle>();
        obstacle.Configure(thick * 0.9f, halfLength * 0.9f, sway, period, phase);
        obstacle.ConfigureBlock(thick, false);
    }

    // ---------- scenery (jungle) ----------

    private static readonly string[] JungleTrees =
    {
        "tree_palmTall", "tree_palmDetailedTall", "tree_palm", "tree_palmShort", "tree_palmDetailedShort",
        "tree_fat", "tree_oak", "tree_detailed", "tree_default", "tree_plateau", "tree_tall", "tree_blocks",
    };
    private static readonly string[] Undergrowth =
    {
        "plant_bushLarge", "plant_bushDetailed", "plant_bushLargeTriangle", "plant_flatTall", "plant_flatShort",
        "plant_bush", "plant_bushTriangle", "plant_bushSmall",
    };
    private static readonly string[] BankStones = { "rock_smallA", "rock_smallC", "rock_smallE", "rock_smallFlatB", "stump_oldTall", "stump_round" };
    private static readonly string[] TallRocks = { "rock_tallA", "rock_tallB", "rock_tallC", "rock_tallD", "rock_tallE", "rock_tallG", "rock_tallH" };

    private static float R(float a, float b) => a + (float)random.NextDouble() * (b - a);

    // Nothing here blocks the boat: the banks are the limit (RiverCourse half width), so walls,
    // stones and trees stand outside the water and are only seen.
    private static void BuildScenery(Transform parent, RiverCourse course)
    {
        Transform trees = New("Jungle Trees", parent).transform;
        Transform plants = New("Undergrowth", parent).transform;
        Transform walls = New("Canyon and Fall Rocks", parent).transform;
        float length = course.Get(Lane).Length;
        foreach (float side in new[] { -1f, 1f })
        {
            for (float s = 2f; s < length; s += 4.5f)
            {
                Vector3 c = course.Sample(Lane, s, out Vector3 tan, out float hw);
                Vector3 r = RiverCourse.Right(tan) * side;
                bool wall = PartAt(s) == Part.Canyon || NearFall(s, 10f);
                if (wall)
                {
                    // Rock walls just outside the bank (their inner face on the bank edge), trees behind.
                    string name = TallRocks[random.Next(TallRocks.Length)];
                    GameObject prefab = Kit(NatureFolder, name);
                    if (prefab != null)
                    {
                        Bounds b = Measure(prefab);
                        float height = R(7f, 11f);
                        float radius = Mathf.Max(b.size.x, b.size.z) * height / Mathf.Max(0.01f, b.size.y) * 0.5f;
                        Vector3 w = c + r * (hw + BankWidth * 0.5f + radius) + tan * R(-1f, 1f);
                        if (!InWater(w, radius * 0.8f)) Scaled(walls, prefab, OnGround(w), height, float.NaN);
                    }
                    Vector3 back = c + r * (hw + R(10f, 16f));
                    if (!InWater(back, 3f)) Scaled(trees, JungleTrees[random.Next(JungleTrees.Length)], OnGround(back), R(8f, 13f));
                    continue;
                }

                // Near row (palms leaning out over the water sometimes), far row (big canopy trees).
                Vector3 near = c + r * (hw + BankWidth + R(0.8f, 4f)) + tan * R(-1.5f, 1.5f);
                if (!InWater(near, 1.6f))
                {
                    if (random.NextDouble() < 0.25)
                    {
                        float faceWater = Quaternion.LookRotation(-r).eulerAngles.y;
                        Scaled(trees, "tree_palmBend", OnGround(near), R(5f, 8f), faceWater + R(-20f, 20f));
                    }
                    else Scaled(trees, JungleTrees[random.Next(JungleTrees.Length)], OnGround(near), R(6f, 10f));
                }
                if (random.NextDouble() < 0.8)
                {
                    Vector3 far = c + r * (hw + R(7f, 20f)) + tan * R(-2f, 2f);
                    if (!InWater(far, 3f)) Scaled(trees, JungleTrees[random.Next(JungleTrees.Length)], OnGround(far), R(8f, 14f));
                }

                // Undergrowth and stones on the bank (outside the water).
                Vector3 bush = c + r * (hw + R(0.6f, 2.6f)) + tan * R(0f, 4f);
                if (!InWater(bush, 0.3f))
                {
                    bool stone = random.NextDouble() < 0.25;
                    Scaled(plants, stone ? BankStones[random.Next(BankStones.Length)] : Undergrowth[random.Next(Undergrowth.Length)],
                        OnGround(bush), stone ? R(0.5f, 1.1f) : R(0.9f, 2.2f));
                }
                if (random.NextDouble() < 0.5)
                {
                    Vector3 deep = c + r * (hw + R(3f, 9f)) + tan * R(-2f, 2f);
                    if (!InWater(deep, 1f)) Scaled(plants, Undergrowth[random.Next(Undergrowth.Length)], OnGround(deep), R(1.2f, 2.8f));
                }
            }
        }

        // Thick jungle between the river's legs (it doubles back twice), so the other legs are hidden.
        Bounds area = new Bounds(new Vector3(pathPoints[0].x, 0f, pathPoints[0].z), Vector3.zero);
        foreach (Vector3 p in pathPoints) area.Encapsulate(new Vector3(p.x, 0f, p.z));
        area.Expand(new Vector3(40f, 0f, 40f));
        for (float x = area.min.x; x < area.max.x; x += 9f)
            for (float z = area.min.z; z < area.max.z; z += 9f)
            {
                var spot = new Vector3(x + R(-3f, 3f), 0f, z + R(-3f, 3f));
                if (InWater(spot, 22f) || !InWater(spot, 60f)) continue;
                if (random.NextDouble() < 0.12) Scaled(walls, TallRocks[random.Next(TallRocks.Length)], OnGround(spot), R(6f, 12f));
                else Scaled(trees, JungleTrees[random.Next(JungleTrees.Length)], OnGround(spot), R(9f, 15f));
            }

        // The islands: trees and bushes on the mound, a sign and a tall rock at the upstream nose.
        Transform isle = New("Island Jungle", parent).transform;
        foreach (RiverCourse.Island island in course.Islands)
        {
            for (float s = island.from + 6f; s < island.to - 4f; s += 5f)
            {
                course.IslandAt(Lane, s, out float left, out float right, out _);
                if (right - left < 3f) continue;
                Vector3 c = course.Sample(Lane, s, out Vector3 tan, out _);
                Vector3 r = RiverCourse.Right(tan);
                for (float lat = left + 1.6f; lat <= right - 1.6f; lat += R(3f, 4.5f))
                {
                    float y = IslandTop(island, s, lat) - 0.05f;
                    Vector3 spot = c + r * lat + tan * R(-1.5f, 1.5f) + Vector3.up * y;
                    bool edge = lat - left < 2.6f || right - lat < 2.6f;
                    if (edge) Scaled(isle, Undergrowth[random.Next(Undergrowth.Length)], spot, R(1f, 2.4f));
                    else if (random.NextDouble() < 0.7) Scaled(isle, JungleTrees[random.Next(JungleTrees.Length)], spot, R(7f, 12f));
                }
            }
            float noseS = island.from + (island.to - island.from) * 0.12f;
            Vector3 nc = course.Sample(Lane, noseS, out Vector3 nt, out _);
            Vector3 nose = nc + RiverCourse.Right(nt) * island.center + Vector3.up * IslandTop(island, noseS, island.center);
            Scaled(isle, "sign", nose, 1.6f, Quaternion.LookRotation(-nt).eulerAngles.y);
            Scaled(isle, "rock_tallB", nose + nt * 6f, 4f);
            GameObject flag = Kit(WatercraftFolder, "buoy-flag");
            if (flag != null) Scaled(isle, flag, nose - nt * 4f, 2f, 0f);
        }

        // Start: a little camp on the bank where the trip begins.
        Vector3 start = course.Sample(Lane, 0f, out _, out float startWidth);
        Scaled(parent, "tent_smallOpen", OnGround(start + new Vector3(-(startWidth + 6f), 0f, -6f)), 2.2f, 60f);
        Scaled(parent, "campfire_logs", OnGround(start + new Vector3(-(startWidth + 4f), 0f, -2f)), 0.6f);
        Scaled(parent, "log_stack", OnGround(start + new Vector3(startWidth + 5f, 0f, -4f)), 1.2f, 20f);
    }

    // The end of the raced river (local), its downstream direction and right.
    private static Vector3 FinishPose(RiverCourse course, out Vector3 tan, out Vector3 right, out float hw)
    {
        Vector3 end = course.Sample(Lane, course.Get(Lane).Length, out tan, out hw);
        right = RiverCourse.Right(tan);
        return end;
    }

    private static void BuildFinish(Transform parent, RiverCourse course)
    {
        Vector3 end = FinishPose(course, out Vector3 tan, out Vector3 right, out float hw);
        var gateHolder = New("Finish Gate", parent);
        gateHolder.transform.localPosition = end;
        gateHolder.transform.localRotation = Quaternion.LookRotation(tan, Vector3.up);
        GameObject gate = Kit(WatercraftFolder, "gate-finish") ?? Kit(WatercraftFolder, "gate");
        if (gate != null)
        {
            Bounds b = Measure(gate);
            bool alongX = b.size.x >= b.size.z;
            float scale = (hw + 1.5f) * 2f / Mathf.Max(0.01f, alongX ? b.size.x : b.size.z);
            Place(gateHolder.transform, gate, Vector3.down * 0.2f, alongX ? 0f : 90f, scale);
        }
        GameObject buoy = Kit(WatercraftFolder, "buoy");
        float length = course.Get(Lane).Length;
        if (buoy != null)
            for (int i = 1; i <= 3; i++)
                foreach (float side in new[] { -1f, 1f })
                {
                    Vector3 c = course.Sample(Lane, length - i * 7f, out Vector3 bt, out float bw);
                    Scaled(parent, buoy, c + RiverCourse.Right(bt) * side * (bw - 0.4f), 1.2f, 0f);
                }

        // The camp on the lake shore.
        float yaw = Quaternion.LookRotation(tan).eulerAngles.y;
        Vector3 Lake(float x, float z) => OnGround(end + tan * (18f + z) + right * x);
        Scaled(parent, "tent_detailedOpen", Lake(-19f, 2f), 3f, yaw + 70f);
        Scaled(parent, "tent_smallClosed", Lake(19f, -1f), 2.2f, yaw - 60f);
        Scaled(parent, "campfire_logs", Lake(-15f, -3f), 0.7f);
        Scaled(parent, "canoe", Lake(-13f, 6f), 0.7f, yaw + 30f);
        Scaled(parent, "log_stackLarge", Lake(16f, 6f), 1.6f, yaw);
    }

    // ---------- the dock ----------

    // A wooden dock running out from the far shore of the lake (the same dock the vine canyon
    // starts from). After a clear the boat glides across the lake and rests beside it: the
    // RiverDock's transform is that resting place (boat root on the water, facing along the dock).
    private const float DockDistance = 38f;   // past the finish gate
    private const string DockName = "Finish Dock";

    private static void BuildDock(Transform parent, RiverCourse course)
    {
        Material wood = ClimbCourseBuilder.MaterialAsset("RuinWood", new Color(0.45f, 0.3f, 0.16f));
        Vector3 end = FinishPose(course, out Vector3 tan, out Vector3 right, out _);
        var holder = New(DockName, parent);
        holder.transform.localPosition = end + tan * DockDistance + right * 0.1f;
        holder.transform.localRotation = Quaternion.LookRotation(tan, Vector3.up);
        Undo.AddComponent<RiverDock>(holder);
        Transform d = holder.transform;
        // Planks left of the boat (the half-size boat's middle is 0.8 m from the edge), out past the shore.
        ForestBuildKit.Slab("Dock", d, -4f, -0.8f, -11f, 17f, 0.15f, 0.45f, wood, false);
        for (float z = -10.5f; z <= 16.6f; z += 3.5f)
            foreach (float x in new[] { -3.85f, -0.95f })
                ForestBuildKit.Box("Dock Post", d, new Vector3(x, -0.45f, z), new Vector3(0.25f, 1.9f, 0.25f), wood, false);
        foreach (float z in new[] { -1f, 1.5f })
            ForestBuildKit.Box("Mooring Post", d, new Vector3(-0.95f, 0.6f, z), new Vector3(0.3f, 0.5f, 0.3f), wood, false);
        Scaled(d, "sign", new Vector3(-3.1f, 0.45f, 15.5f), 1.4f, 180f);
        Scaled(d, "campfire_logs", new Vector3(-6f, -0.05f, 19f), 0.6f, 0f);
    }

    // Adds (or replaces) only the dock in an existing Stage_River, without rebuilding the river.
    [MenuItem("NaWaBa/숲 급류 선착장 만들기 (Stage_River)")]
    private static void AddDock()
    {
        if (EditorApplication.isPlaying) return;
        Scene scene = EditorSceneManager.GetActiveScene();
        GameObject root = Find(scene, RootName);
        Transform scenery = root != null ? root.transform.Find("Scenery") : null;
        RiverCourse course = root != null ? root.GetComponent<RiverCourse>() : null;
        if (scenery == null || course == null || !course.IsValid)
        {
            EditorUtility.DisplayDialog("NaWaBa", "Stage_River 씬을 열고 실행하세요 (\"" + RootName + "/Scenery\"와 RiverCourse가 필요합니다).", "OK");
            return;
        }
        cache.Clear();
        boundsCache.Clear();
        random = new System.Random(7);
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("River Dock");
        Transform old = scenery.Find(DockName);
        if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
        BuildDock(scenery, course);
        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        EditorUtility.DisplayDialog("NaWaBa · 숲 급류",
            "호수 끝에 선착장을 만들고 씬을 저장했습니다.\n시간 안에 도착하면 보트가 호수를 건너 선착장 옆에 멈춘 뒤 다음 게임으로 넘어갑니다.\n" +
            "보트가 멈출 자리는 \"" + DockName + "\"(RiverDock) 위치·방향입니다.", "OK");
    }

    // Leaves and twigs drifting with the current (no hit), so the water reads as moving. They
    // go round the islands on the side they start (RiverFloater).
    private static void BuildFloaters(Transform parent, RiverCourse course)
    {
        GameObject twig = Kit(NatureFolder, "log");
        float length = course.Get(Lane).Length;
        for (float s = R(2f, 8f); s < length; s += R(6f, 11f))
        {
            course.Sample(Lane, s, out _, out float hw);
            var holder = New($"Drift {s:0}", parent);
            holder.layer = IgnoreRaycast;
            if (twig != null && random.NextDouble() < 0.3)
            {
                Bounds b = Measure(twig);
                Place(holder.transform, twig, Vector3.down * 0.08f, 0f, R(0.6f, 1f) / Mathf.Max(0.01f, Mathf.Max(b.size.x, b.size.z)));
            }
            else
            {
                GameObject leaf = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Undo.RegisterCreatedObjectUndo(leaf, UndoName);
                leaf.name = "Leaf";
                Object.DestroyImmediate(leaf.GetComponent<Collider>());
                leaf.transform.SetParent(holder.transform, false);
                float size = R(0.35f, 0.6f);
                leaf.transform.localScale = new Vector3(size, 0.03f, size * 0.7f);
                Renderer renderer = leaf.GetComponent<Renderer>();
                renderer.sharedMaterial = random.NextDouble() < 0.7 ? m.leaf : m.leafDry;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            holder.AddComponent<RiverFloater>().Configure(Lane, s, R(-0.8f, 0.8f) * Mathf.Min(hw, 7f), R(0.85f, 1f), R(-40f, 40f));
            Vector3 c = course.Sample(Lane, s, out _, out _);
            holder.transform.localPosition = c + Vector3.up * 0.04f;
            holder.transform.localRotation = Quaternion.Euler(0f, R(0f, 360f), 0f);
        }
    }

    private static Transform BuildBoat(Transform parent)
    {
        var holder = New("Boat", parent);
        holder.transform.localPosition = Vector3.zero;
        Vector2 size = BoatModel(holder.transform);

        // White wake from both sides of the stern (cleared by the stage on every restart).
        foreach (float side in new[] { -1f, 1f })
        {
            var wake = New(side < 0f ? "Wake L" : "Wake R", holder.transform);
            wake.transform.localPosition = WakePosition(size, side);
            TrailRenderer trail = wake.AddComponent<TrailRenderer>();
            trail.sharedMaterial = m.wake;
            trail.time = 0.9f;
            trail.minVertexDistance = 0.3f;
            trail.widthCurve = new AnimationCurve(new Keyframe(0f, 0.3f), new Keyframe(0.4f, 0.2f), new Keyframe(1f, 0f));
            trail.alignment = LineAlignment.View;   // faces the chase camera (seen from behind and above)
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.receiveShadows = false;
            trail.numCapVertices = 2;
        }
        return holder.transform;
    }

    // ---------- boat model ----------

    private const string BoatPrefab = "boat-speed-e";   // watercraft kit
    private const float BoatLength = 1.8f;              // half the old 3.6 m (2026-12-16: fits the character); hit shape in ApplyBoatTuning
    private const float BoatExtraYaw = 0f;              // 180 if the model's bow points backwards

    // The boat model under "Boat" (long side along +Z, sitting a little in the water). Returns its
    // width and length in metres.
    private static Vector2 BoatModel(Transform holder)
    {
        GameObject prefab = Kit(WatercraftFolder, BoatPrefab) ?? Kit(NatureFolder, "canoe");
        Bounds b = Measure(prefab);
        bool alongX = b.size.x > b.size.z;
        float length = alongX ? b.size.x : b.size.z, width = alongX ? b.size.z : b.size.x;
        float scale = BoatLength / Mathf.Max(0.01f, length);
        GameObject model = Place(holder, prefab, Vector3.down * 0.12f, (alongX ? 90f : 0f) + BoatExtraYaw, scale);
        model.name = "Boat Model (" + prefab.name + ")";
        return new Vector2(width * scale, BoatLength);
    }

    // The stage's boat numbers for the half-size boat: hit shape (3 circles), how close to the bank,
    // seat height; and a stronger push to the outside of bends (map v3.1, "too easy").
    private static void ApplyBoatTuning(RiverStageController stage)
    {
        if (stage == null) return;
        var so = new SerializedObject(stage);
        so.FindProperty("boatRadius").floatValue = 0.3f;
        so.FindProperty("boatHalfLength").floatValue = 0.62f;
        so.FindProperty("bankMargin").floatValue = 0.45f;
        so.FindProperty("seatHeight").floatValue = 0.12f;
        so.FindProperty("bendPush").floatValue = 0.65f;
        so.FindProperty("maxBendPush").floatValue = 5.5f;
        so.FindProperty("throttleGain").floatValue = 0.2f;
        // Chase camera close to the half-size boat (2026-12-16 "the view feels detached"): nearer,
        // lower, turning with the boat's nose more, less lag, a smaller speed zoom.
        so.FindProperty("cameraBack").floatValue = 5.2f;
        so.FindProperty("cameraUp").floatValue = 2.6f;
        so.FindProperty("cameraLookAhead").floatValue = 7f;
        so.FindProperty("cameraSmooth").floatValue = 0.08f;
        so.FindProperty("fovFast").floatValue = 66f;
        so.FindProperty("cameraFollowsNose").floatValue = 0.45f;   // forward = x1.2 (was x1.45: the course went by too fast)
        so.ApplyModifiedProperties();
    }

    private static Vector3 WakePosition(Vector2 size, float side) =>
        new Vector3((size.x * 0.5f - 0.1f) * side, 0.06f, -size.y * 0.5f + 0.15f);

    // Swaps only the boat model (the course, obstacles and scenery stay as they are).
    [MenuItem("NaWaBa/숲 급류 보트 모델 바꾸기 (Stage_River)")]
    private static void ReplaceBoatModel()
    {
        if (EditorApplication.isPlaying) return;
        Scene scene = EditorSceneManager.GetActiveScene();
        GameObject root = Find(scene, RootName);
        Transform boat = root != null ? root.transform.Find("Boat") : null;
        if (boat == null)
        {
            EditorUtility.DisplayDialog("NaWaBa", "Stage_River 씬을 열고 실행하세요 (\"" + RootName + "/Boat\"가 필요합니다).", "OK");
            return;
        }
        cache.Clear();
        boundsCache.Clear();
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Replace River Boat");
        foreach (Transform child in boat.Cast<Transform>().ToList())
            if (child.GetComponent<TrailRenderer>() == null) Undo.DestroyObjectImmediate(child.gameObject);
        Vector2 size = BoatModel(boat);
        foreach (TrailRenderer wake in boat.GetComponentsInChildren<TrailRenderer>(true))
        {
            Undo.RecordObject(wake.transform, "Replace River Boat");
            wake.transform.localPosition = WakePosition(size, wake.transform.localPosition.x < 0f ? -1f : 1f);
        }
        ApplyBoatTuning(Object.FindFirstObjectByType<RiverStageController>());
        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"[River] boat model: {BoatPrefab} ({size.x:0.0} x {size.y:0.0} m). Scene saved.");
    }

    // ---------- kit helpers ----------

    private static GameObject Scaled(Transform parent, string name, Vector3 bottom, float height, float yaw = float.NaN)
    {
        GameObject prefab = Kit(NatureFolder, name);
        return prefab != null ? Scaled(parent, prefab, bottom, height, yaw) : null;
    }

    private static GameObject Scaled(Transform parent, GameObject prefab, Vector3 bottom, float height, float yaw)
    {
        Bounds b = Measure(prefab);
        float scale = height / Mathf.Max(0.01f, b.size.y);
        if (float.IsNaN(yaw)) yaw = (float)random.NextDouble() * 360f;
        return Place(parent, prefab, bottom, yaw, scale);
    }

    private static readonly Dictionary<string, GameObject> cache = new Dictionary<string, GameObject>();

    private static GameObject Kit(string folder, string exactName)
    {
        string key = folder + "/" + exactName;
        if (cache.TryGetValue(key, out GameObject cached) && cached != null) return cached;
        GameObject found = null;
        if (AssetDatabase.IsValidFolder(folder))
            foreach (string guid in AssetDatabase.FindAssets(exactName + " t:Prefab", new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (System.IO.Path.GetFileNameWithoutExtension(path) != exactName) continue;
                found = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                break;
            }
        if (found == null) Debug.LogWarning("[River] prefab not found: " + key);
        cache[key] = found;
        return found;
    }

    // Kit model with its meshes' bottom-centre at "bottom".
    private static GameObject Place(Transform parent, GameObject prefab, Vector3 bottom, float yaw, float scale)
    {
        Bounds b = Measure(prefab);
        var piece = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent.gameObject.scene);
        Undo.RegisterCreatedObjectUndo(piece, UndoName);
        piece.transform.SetParent(parent, false);
        piece.transform.localScale = piece.transform.localScale * scale;
        Quaternion rotation = Quaternion.Euler(0f, yaw, 0f);
        piece.transform.localRotation = rotation;
        piece.transform.localPosition = bottom - rotation * (new Vector3(b.center.x, b.min.y, b.center.z) * scale);
        return piece;
    }

    private static readonly Dictionary<GameObject, Bounds> boundsCache = new Dictionary<GameObject, Bounds>();

    private static Bounds Measure(GameObject prefab)
    {
        if (boundsCache.TryGetValue(prefab, out Bounds cached)) return cached;
        var probe = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        probe.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        Renderer[] renderers = probe.GetComponentsInChildren<Renderer>();
        Bounds b = renderers.Length > 0 ? renderers[0].bounds : new Bounds(Vector3.up * 0.5f, Vector3.one);
        foreach (Renderer r in renderers) b.Encapsulate(r.bounds);
        Object.DestroyImmediate(probe);
        boundsCache[prefab] = b;
        return b;
    }

    private static GameObject New(string name, Transform parent)
    {
        var go = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(go, UndoName);
        if (parent != null) go.transform.SetParent(parent, false);
        return go;
    }

    private static GameObject Find(Scene scene, string name)
    {
        foreach (GameObject go in scene.GetRootGameObjects())
            if (go.name == name) return go;
        return null;
    }

    private sealed class Mats
    {
        public Material water, fastWater, foam, mud, grass, wake, leaf, leafDry;

        public static Mats Load() => new Mats
        {
            // The flowing streak texture (RiverWaterFlow) darkens the water ~16 %, so these are a bit lighter.
            water = Tint("JungleWater", new Color(0.2f, 0.5f, 0.47f), 0.55f),
            fastWater = Tint("JungleWaterFast", new Color(0.2f, 0.5f, 0.47f), 0.55f),
            foam = Tint("JungleWaterFoam", new Color(0.95f, 1f, 0.98f), 0.3f),
            mud = ClimbCourseBuilder.MaterialAsset("JungleBank", new Color(0.4f, 0.32f, 0.2f)),
            grass = ClimbCourseBuilder.MaterialAsset("JungleFloor", new Color(0.2f, 0.38f, 0.14f)),
            wake = Tint("JungleWake", new Color(0.93f, 0.98f, 0.96f), 0.2f),
            leaf = ClimbCourseBuilder.MaterialAsset("JungleLeaf", new Color(0.25f, 0.5f, 0.15f)),
            leafDry = ClimbCourseBuilder.MaterialAsset("JungleLeafDry", new Color(0.6f, 0.45f, 0.18f)),
        };

        // The builder owns these materials: set the colour every build (so a change here shows).
        private static Material Tint(string name, Color color, float smoothness)
        {
            Material material = ClimbCourseBuilder.MaterialAsset(name, color);
            if (material == null) return null;
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            material.color = color;
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(material);
            return material;
        }
    }
}
