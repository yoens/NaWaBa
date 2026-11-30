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
// downstream) and sets the jungle light / fog:
//   start (S-bends) -> fork 1: SAFE BEND (wide, slow) / FAST RAPIDS (narrow, fast, logs)
//   -> CANYON (rock walls, waterfall, slalom) -> fork 2: LOG RUN (narrow, drifting logs) /
//   ROCK GARDEN (wide, rock clusters) -> FINAL FALLS (second waterfall) -> finish gate -> lake.
// The river is RiverCourse (lane graph made here); water / bank / ground meshes are saved in
// Assets/Data/RiverCourse_Meshes.asset. Obstacles (RiverObstacle) and scenery can be moved
// freely afterwards; moving the water means building again.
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

    // ---------- the river (local metres, x = across, z = downstream) ----------

    private struct LaneSpec
    {
        public string name, label;
        public float current;
        public int[] next;
        public bool fast, canyon;
        public Vector2[] ctrl;
        public float[] halfWidth;

        public LaneSpec(string name, string label, float current, int[] next, Vector2[] ctrl, float[] halfWidth,
            bool fast = false, bool canyon = false)
        {
            this.name = name; this.label = label; this.current = current; this.next = next;
            this.ctrl = ctrl; this.halfWidth = halfWidth; this.fast = fast; this.canyon = canyon;
        }
    }

    private static Vector2 P(float x, float z) => new Vector2(x, z);

    // Lane index = position in this list. Fork: next = { left, right }.
    // No throttle: safe ways ~66 s, fast ways ~52 s.
    private static readonly LaneSpec[] Lanes =
    {
        new LaneSpec("0 Start", "JUNGLE RUN", 12f, new[] { 1, 2 },
            new[] { P(0, 0), P(0, 30), P(8, 60), P(-6, 95), P(0, 125) },
            new[] { 7f, 7f, 7f, 7f, 7f }),
        new LaneSpec("1 Safe Bend (left)", "SAFE BEND", 10f, new[] { 3 },
            new[] { P(0, 125), P(-10, 145), P(-28, 175), P(-34, 215), P(-26, 255), P(-10, 285), P(0, 300) },
            new[] { 7f, 8f, 10f, 10f, 10f, 8f, 7f }),
        new LaneSpec("2 Fast Rapids (right)", "FAST RAPIDS", 15f, new[] { 3 },
            new[] { P(0, 125), P(7, 142), P(12, 170), P(8, 200), P(14, 230), P(9, 265), P(4, 288), P(0, 300) },
            new[] { 7f, 5f, 3.8f, 3.6f, 3.6f, 4f, 5f, 7f }, fast: true),
        new LaneSpec("3 Canyon", "CANYON", 12.5f, new[] { 4, 5 },
            new[] { P(0, 300), P(0, 322), P(0, 345), P(-10, 365), P(8, 390), P(-4, 412), P(0, 430) },
            new[] { 7f, 6f, 6f, 6f, 6f, 6.5f, 7f }, canyon: true),
        new LaneSpec("4 Log Run (left)", "LOG RUN", 14f, new[] { 6 },
            new[] { P(0, 430), P(-6, 446), P(-10, 470), P(-9, 500), P(-4, 525), P(0, 540) },
            new[] { 7f, 4.5f, 3.8f, 3.8f, 4.5f, 7f }, fast: true),
        new LaneSpec("5 Rock Garden (right)", "ROCK GARDEN", 10.5f, new[] { 6 },
            new[] { P(0, 430), P(9, 448), P(22, 472), P(25, 500), P(16, 525), P(0, 540) },
            new[] { 7f, 9f, 11f, 11f, 9f, 7f }),
        new LaneSpec("6 Final Falls", "FINAL FALLS", 13f, new int[0],
            new[] { P(0, 540), P(0, 560), P(0, 582), P(6, 605), P(-3, 625), P(0, 645) },
            new[] { 7f, 7f, 7f, 7f, 7f, 7f }),
    };

    // Water that is only seen (no lane): the pool behind the start and the lake after the finish.
    private static readonly LaneSpec[] Extras =
    {
        new LaneSpec("Start Pool", "", 0f, new int[0], new[] { P(0, -22), P(0, -10), P(0, 0) }, new[] { 9f, 8f, 7f }),
        new LaneSpec("Finish Lake", "", 0f, new int[0], new[] { P(0, 645), P(0, 660), P(0, 678), P(0, 692) }, new[] { 7f, 15f, 16f, 10f }),
    };

    // Waterfalls: the river drops over these z ranges (the same for every lane at that z).
    private static readonly (float from, float to, float drop)[] Falls = { (334f, 342f, 3f), (574f, 580f, 2.5f) };

    private static float Height(float z)
    {
        float h = 0f;
        foreach (var (from, to, drop) in Falls)
        {
            float u = Mathf.Clamp01((z - from) / (to - from));
            h -= drop * u;
        }
        return h;
    }

    private static bool NearFall(float z, float margin)
    {
        foreach (var (from, to, _) in Falls)
            if (z > from - margin && z < to + margin) return true;
        return false;
    }

    private const float BankWidth = 1.8f;
    private const float FlowTile = 16f;   // = RiverWaterFlow.tileLength

    private static Mats m;
    private static System.Random random;
    private static readonly List<(List<Vector3> points, List<float> widths, bool fast)> water = new List<(List<Vector3>, List<float>, bool)>();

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
        water.Clear();
        m = Mats.Load();
        random = new System.Random(7);

        var root = New(RootName, null);
        Quaternion yaw = Quaternion.Euler(0f, actor.transform.eulerAngles.y, 0f);
        root.transform.SetPositionAndRotation(actor.transform.position, yaw);
        Transform t = root.transform;
        Transform waterRoot = New("Water", t).transform;
        Transform obstacles = New("Obstacles", t).transform;
        Transform scenery = New("Scenery", t).transform;

        // Lanes -> RiverCourse.
        var lanes = new RiverCourse.Lane[Lanes.Length];
        for (int i = 0; i < Lanes.Length; i++)
        {
            Dense(Lanes[i], out List<Vector3> pts, out List<float> ws);
            water.Add((pts, ws, Lanes[i].fast));
            lanes[i] = new RiverCourse.Lane
            {
                name = Lanes[i].name, label = Lanes[i].label, current = Lanes[i].current, next = Lanes[i].next,
                points = pts.ToArray(), halfWidths = ws.ToArray(),
            };
        }
        foreach (LaneSpec extra in Extras)
        {
            Dense(extra, out List<Vector3> pts, out List<float> ws);
            water.Add((pts, ws, false));
        }
        var course = Undo.AddComponent<RiverCourse>(root);
        course.Configure(lanes, 0);
        EditorUtility.SetDirty(course);

        BuildWater(waterRoot);
        BuildObstacles(obstacles, course);
        BuildScenery(scenery, course);
        Transform boat = BuildBoat(t);
        BuildFinish(scenery, course);
        BuildDock(scenery);
        BuildFloaters(New("Drifting Leaves", t).transform, course);
        ApplyJungleLook();

        var so = new SerializedObject(stage);
        so.FindProperty("course").objectReferenceValue = course;
        so.FindProperty("boat").objectReferenceValue = boat;
        so.ApplyModifiedProperties();

        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Selection.activeGameObject = root;
        string lengths = string.Join(", ", lanes.Select((l, i) => $"{Lanes[i].label} {course.Get(i).Length:0} m"));
        Debug.Log($"[River] built: {lengths}; {obstacles.childCount} obstacles, {scenery.GetComponentsInChildren<Transform>().Length} scenery objects. Scene saved.");
        EditorUtility.DisplayDialog("NaWaBa · 숲 급류",
            "정글 급류 코스를 만들고 씬을 저장했습니다.\n" + ScenePath + "\n\n" +
            "· 갈림길 2번: SAFE BEND / FAST RAPIDS, LOG RUN / ROCK GARDEN\n" +
            "· 시간·내구도: 난이도 에셋의 River Time Limit / River Hull\n" +
            "· 바위·통나무(Obstacles)는 옮겨도 됩니다(판정은 위치를 그대로 읽음).\n" +
            "· 물길 모양은 빌더 숫자(RiverRapidsBuilder.Lanes / Falls)로 정해집니다.", "OK");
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

    // ---------- lanes ----------

    private static void Dense(LaneSpec spec, out List<Vector3> points, out List<float> widths)
    {
        points = new List<Vector3>();
        widths = new List<float>();
        Vector2[] c = spec.ctrl;
        for (int i = 0; i < c.Length - 1; i++)
        {
            Vector2 p0 = c[Mathf.Max(0, i - 1)], p1 = c[i], p2 = c[i + 1], p3 = c[Mathf.Min(c.Length - 1, i + 2)];
            int n = Mathf.Max(2, Mathf.CeilToInt(Vector2.Distance(p1, p2) / 1.5f));
            for (int k = 0; k < n; k++)
            {
                float u = k / (float)n;
                Vector2 q = CatmullRom(p0, p1, p2, p3, u);
                points.Add(new Vector3(q.x, Height(q.y), q.y));
                widths.Add(Mathf.Lerp(spec.halfWidth[i], spec.halfWidth[i + 1], u));
            }
        }
        Vector2 last = c[c.Length - 1];
        points.Add(new Vector3(last.x, Height(last.y), last.y));
        widths.Add(spec.halfWidth[spec.halfWidth.Length - 1]);
    }

    private static Vector2 CatmullRom(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float u)
    {
        float u2 = u * u, u3 = u2 * u;
        return 0.5f * (2f * p1 + (p2 - p0) * u + (2f * p0 - 5f * p1 + 4f * p2 - p3) * u2 + (3f * p1 - p0 - 3f * p2 + p3) * u3);
    }

    private static Vector3 RightAt(List<Vector3> p, int i)
    {
        Vector3 a = p[Mathf.Max(0, i - 1)], b = p[Mathf.Min(p.Count - 1, i + 1)];
        Vector3 d = b - a;
        d.y = 0f;
        d = d.sqrMagnitude > 0.0001f ? d.normalized : Vector3.forward;
        return RiverCourse.Right(d);
    }

    // Inside any water ribbon (local, flat), with a margin added to the half widths.
    private static bool InWater(Vector3 local, float margin)
    {
        foreach (var (pts, ws, _) in water)
            for (int i = 0; i < pts.Count; i++)
            {
                float dx = local.x - pts[i].x, dz = local.z - pts[i].z;
                float r = ws[i] + margin;
                if (dx * dx + dz * dz < r * r) return true;
            }
        return false;
    }

    // Ground point (local) at x, z.
    private static Vector3 OnGround(Vector3 local) => new Vector3(local.x, Height(local.z) - 0.05f, local.z);

    // ---------- water, banks and ground ----------

    private static void BuildWater(Transform parent)
    {
        Mesh waterMesh = MeshAsset("River Water");
        Mesh bankMesh = MeshAsset("River Banks");
        Mesh groundMesh = MeshAsset("River Ground");
        var wv = new List<Vector3>();
        var wu = new List<Vector2>();
        var calm = new List<int>();
        var fast = new List<int>();
        var foam = new List<int>();
        var bv = new List<Vector3>();
        var bt = new List<int>();
        for (int k = 0; k < water.Count; k++)
        {
            var (pts, ws, isFast) = water[k];
            float y = 0.004f * k;
            int baseIndex = wv.Count;
            float along = 0f;
            for (int i = 0; i < pts.Count; i++)
            {
                if (i > 0) along += Vector3.Distance(pts[i - 1], pts[i]);
                Vector3 r = RightAt(pts, i);
                wv.Add(pts[i] - r * ws[i] + Vector3.up * y);
                wv.Add(pts[i] + r * ws[i] + Vector3.up * y);
                // The streak texture: 8 m across per repeat, FlowTile metres along (RiverWaterFlow.tileLength).
                wu.Add(new Vector2(-ws[i] / 8f, along / FlowTile));
                wu.Add(new Vector2(ws[i] / 8f, along / FlowTile));
            }
            for (int i = 0; i < pts.Count - 1; i++)
            {
                float run = Vector2.Distance(new Vector2(pts[i].x, pts[i].z), new Vector2(pts[i + 1].x, pts[i + 1].z));
                bool steep = run > 0.01f && Mathf.Abs(pts[i + 1].y - pts[i].y) / run > 0.12f;
                Quad(steep ? foam : isFast ? fast : calm, baseIndex + i * 2);
            }

            foreach (float side in new[] { -1f, 1f })
            {
                int b = bv.Count;
                for (int i = 0; i < pts.Count; i++)
                {
                    Vector3 r = RightAt(pts, i) * side;
                    Vector3 inner = pts[i] + r * (ws[i] - 0.3f) + Vector3.up * -0.03f;
                    Vector3 outer = pts[i] + r * (ws[i] + BankWidth) + Vector3.up * -0.03f;
                    if (side > 0f) { bv.Add(inner); bv.Add(outer); }
                    else { bv.Add(outer); bv.Add(inner); }
                }
                for (int i = 0; i < pts.Count - 1; i++) Quad(bt, b + i * 2);
            }
        }
        waterMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        waterMesh.SetVertices(wv);
        waterMesh.SetUVs(0, wu);
        waterMesh.subMeshCount = 3;
        waterMesh.SetTriangles(calm, 0);
        waterMesh.SetTriangles(fast, 1);
        waterMesh.SetTriangles(foam, 2);
        Finish(waterMesh);
        bankMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        bankMesh.SetVertices(bv);
        bankMesh.SetTriangles(bt, 0);
        Finish(bankMesh);

        // Grass under everything, following the river's height (steps down at the waterfalls).
        Bounds area = new Bounds(Vector3.zero, Vector3.zero);
        foreach (var (pts, _, _) in water) foreach (Vector3 p in pts) area.Encapsulate(new Vector3(p.x, 0f, p.z));
        area.Expand(new Vector3(140f, 0f, 120f));
        var gv = new List<Vector3>();
        var gt = new List<int>();
        int rows = 0;
        for (float z = area.min.z; ; z += 2f)
        {
            float zz = Mathf.Min(z, area.max.z);
            gv.Add(OnGround(new Vector3(area.min.x, 0f, zz)));
            gv.Add(OnGround(new Vector3(area.max.x, 0f, zz)));
            rows++;
            if (zz >= area.max.z) break;
        }
        for (int i = 0; i < rows - 1; i++) Quad(gt, i * 2);
        groundMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        groundMesh.SetVertices(gv);
        groundMesh.SetTriangles(gt, 0);
        Finish(groundMesh);
        AssetDatabase.SaveAssets();

        MeshObject(parent, "Water Surface", waterMesh, new[] { m.water, m.fastWater, m.foam }).AddComponent<RiverWaterFlow>();
        MeshObject(parent, "Banks", bankMesh, new[] { m.mud });
        MeshObject(parent, "Ground (jungle floor)", groundMesh, new[] { m.grass });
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

    private static void BuildObstacles(Transform parent, RiverCourse course)
    {
        float Len(int lane) => course.Get(lane).Length;
        bool AtFall(int lane, float s) => NearFall(course.Sample(lane, s, out _, out _).z, 9f);
        int n;

        // 0 Start: nothing for the first 38 m, then rocks left / right / middle.
        float[] start = { -3.4f, 3.4f, 0f };
        n = 0;
        for (float s = 38f; s < Len(0) - 12f; s += 15f, n++) Rock(parent, course, 0, s, start[n % 3], 2.2f);

        // 1 Safe bend: a few rocks and one slow log.
        float[] safe = { -5f, 4.5f, 0f, -3f };
        n = 0;
        for (float s = 30f; s < Len(1) - 18f; s += 24f, n++) Rock(parent, course, 1, s, safe[n % 4], 2.4f);
        Log(parent, course, 1, Len(1) * 0.55f, 0f, 2.4f, 3f, 5.5f, 0f);

        // 2 Fast rapids: rocks on alternate sides every 11 m, a drifting log every 4th.
        n = 0;
        for (float s = 18f; s < Len(2) - 16f; s += 11f, n++)
        {
            if (n % 4 == 3) Log(parent, course, 2, s, 0f, 1.1f, 1.9f, 3f, (n * 0.37f) % 1f);
            else Rock(parent, course, 2, s, n % 2 == 0 ? 1.5f : -1.5f, 1.9f);
        }

        // 3 Canyon: slalom between the walls (none on the waterfall).
        n = 0;
        for (float s = 15f; s < Len(3) - 12f; s += 12f, n++)
        {
            if (AtFall(3, s)) continue;
            Rock(parent, course, 3, s, n % 2 == 0 ? 2.4f : -2.4f, 2f);
        }

        // 4 Log run: drifting logs one after another (time the gaps).
        n = 0;
        for (float s = 18f; s < Len(4) - 14f; s += 13f, n++)
            Log(parent, course, 4, s, 0f, 1.1f, 1.8f, 2.6f + (n % 3) * 0.5f, (n * 0.29f) % 1f);

        // 5 Rock garden: staggered rows of three rocks, many ways through.
        float[][] rows = { new[] { -7f, -1.5f, 4.5f }, new[] { -4.5f, 1.5f, 7f } };
        n = 0;
        for (float s = 20f; s < Len(5) - 15f; s += 13f, n++)
        {
            course.Sample(5, s, out _, out float hw);
            foreach (float x in rows[n % 2]) Rock(parent, course, 5, s, x * hw / 11f, 2.2f);
        }

        // 6 Final falls: rocks either side, a log just before the gate.
        n = 0;
        for (float s = 14f; s < Len(6) - 30f; s += 16f, n++)
        {
            if (AtFall(6, s)) continue;
            Rock(parent, course, 6, s, n % 2 == 0 ? 3f : -3f, 2.1f);
        }
        Log(parent, course, 6, Len(6) - 24f, 0f, 2.2f, 3.2f, 4.5f, 0.25f);
    }

    private static Transform Holder(Transform parent, RiverCourse course, int lane, float s, float lateral, string name)
    {
        Vector3 c = course.Sample(lane, s, out Vector3 tangent, out _);
        var go = New(name, parent);
        go.layer = IgnoreRaycast;
        go.transform.localPosition = c + RiverCourse.Right(tangent) * lateral;
        go.transform.localRotation = Quaternion.LookRotation(tangent, Vector3.up);
        return go.transform;
    }

    // size = how wide the rock looks; it hits a little inside that (rocks are not round).
    private static void Rock(Transform parent, RiverCourse course, int lane, float s, float lateral, float size)
    {
        Transform holder = Holder(parent, course, lane, s, lateral, $"Rock {lane}-{s:0}");
        GameObject prefab = Kit(NatureFolder, RockNames[random.Next(RockNames.Length)]) ?? Kit(NatureFolder, "rock_largeA");
        Bounds b = Measure(prefab);
        float scale = size / Mathf.Max(0.01f, Mathf.Max(b.size.x, b.size.z));
        Place(holder, prefab, Vector3.down * 0.35f, (float)random.NextDouble() * 360f, scale);
        float narrow = Mathf.Min(b.size.x, b.size.z) * scale * 0.5f;
        float wide = Mathf.Max(b.size.x, b.size.z) * scale * 0.5f;
        var obstacle = holder.gameObject.AddComponent<RiverObstacle>();
        // Touch (push + damage) a little inside what is seen: rocks are not round.
        obstacle.Configure(Mathf.Max(0.4f, narrow * 0.85f), 0f, 0f, 4f, 0f);
        obstacle.ConfigureBlock((narrow + wide) * 0.5f * 0.9f, false);
    }

    // A log across the stream (local X of the holder = across), optionally drifting sideways.
    private static void Log(Transform parent, RiverCourse course, int lane, float s, float lateral, float halfLength,
        float sway, float period, float phase)
    {
        Transform holder = Holder(parent, course, lane, s, lateral, $"Log {lane}-{s:0}");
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

    private static void BuildScenery(Transform parent, RiverCourse course)
    {
        Transform trees = New("Jungle Trees", parent).transform;
        Transform plants = New("Undergrowth", parent).transform;
        Transform walls = New("Canyon and Fall Rocks", parent).transform;
        for (int lane = 0; lane < course.LaneCount; lane++)
        {
            LaneSpec spec = Lanes[lane];
            float length = course.Get(lane).Length;
            foreach (float side in new[] { -1f, 1f })
            {
                for (float s = 2f; s < length; s += 4.5f)
                {
                    Vector3 c = course.Sample(lane, s, out Vector3 tan, out float hw);
                    Vector3 r = RiverCourse.Right(tan) * side;
                    bool wall = spec.canyon || NearFall(c.z, 10f);
                    if (wall)
                    {
                        // Rock walls right at the water, trees on top further back.
                        Vector3 w = c + r * (hw + BankWidth * 0.6f + R(0f, 1f));
                        if (!InWater(w, 0.8f)) Solid(Scaled(walls, TallRocks[random.Next(TallRocks.Length)], OnGround(w), R(7f, 11f)));
                        Vector3 back = c + r * (hw + R(8f, 14f));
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
                    if (random.NextDouble() < 0.75)
                    {
                        Vector3 far = c + r * (hw + R(7f, 18f)) + tan * R(-2f, 2f);
                        if (!InWater(far, 3f)) Scaled(trees, JungleTrees[random.Next(JungleTrees.Length)], OnGround(far), R(8f, 13f));
                    }

                    // Undergrowth and stones on the bank.
                    Vector3 bush = c + r * (hw + R(0.3f, 2.4f)) + tan * R(0f, 4f);
                    if (!InWater(bush, 0.2f))
                    {
                        bool stone = random.NextDouble() < 0.25;
                        GameObject piece = Scaled(plants, stone ? BankStones[random.Next(BankStones.Length)] : Undergrowth[random.Next(Undergrowth.Length)],
                            OnGround(bush), stone ? R(0.5f, 1.1f) : R(0.9f, 2.2f));
                        if (stone) Solid(piece);
                    }
                    if (random.NextDouble() < 0.5)
                    {
                        Vector3 deep = c + r * (hw + R(3f, 9f)) + tan * R(-2f, 2f);
                        if (!InWater(deep, 1f)) Scaled(plants, Undergrowth[random.Next(Undergrowth.Length)], OnGround(deep), R(1.2f, 2.8f));
                    }
                }
            }
        }

        // Island tips at the forks: a sign, a tall rock and a flag buoy where the ways part.
        for (int lane = 0; lane < course.LaneCount; lane++)
        {
            RiverCourse.Lane l = course.Get(lane);
            if (!l.IsFork) continue;
            int a = l.next[0], b = l.next[1];
            float common = Mathf.Min(course.Get(a).Length, course.Get(b).Length);
            for (float s = 6f; s < common; s += 1f)
            {
                Vector3 pa = course.Sample(a, s, out _, out float wa);
                Vector3 pb = course.Sample(b, s, out _, out float wb);
                Vector3 flatA = new Vector3(pa.x, 0f, pa.z), flatB = new Vector3(pb.x, 0f, pb.z);
                if (Vector3.Distance(flatA, flatB) < wa + wb + 4f) continue;
                Vector3 dir = (flatB - flatA).normalized;
                Vector3 tip = Vector3.Lerp(flatA + dir * wa, flatB - dir * wb, 0.5f);
                Solid(Scaled(parent, "sign", OnGround(tip), 1.6f, 180f));
                Solid(Scaled(walls, "rock_tallB", OnGround(tip + Vector3.forward * 3f), 4f));
                GameObject flag = Kit(WatercraftFolder, "buoy-flag");
                if (flag != null) Solid(Scaled(parent, flag, OnGround(tip + Vector3.back * 2.5f), 2f, 0f));
                break;
            }
        }

        // Start: a little camp on the bank where the trip begins.
        Vector3 start = course.Sample(0, 0f, out _, out float startWidth);
        Scaled(parent, "tent_smallOpen", OnGround(start + new Vector3(-(startWidth + 5f), 0f, -6f)), 2.2f, 60f);
        Scaled(parent, "campfire_logs", OnGround(start + new Vector3(-(startWidth + 3f), 0f, -2f)), 0.6f);
        Scaled(parent, "log_stack", OnGround(start + new Vector3(startWidth + 4f, 0f, -4f)), 1.2f, 20f);
    }

    private static void BuildFinish(Transform parent, RiverCourse course)
    {
        int last = Lanes.Length - 1;
        Vector3 end = course.Sample(last, course.Get(last).Length, out Vector3 tan, out float hw);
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
        if (buoy != null)
            for (int i = 1; i <= 3; i++)
                foreach (float side in new[] { -1f, 1f })
                {
                    Vector3 c = course.Sample(last, course.Get(last).Length - i * 7f, out Vector3 bt, out float bw);
                    Solid(Scaled(parent, buoy, c + RiverCourse.Right(bt) * side * (bw - 0.4f), 1.2f, 0f));
                }

        // The camp on the lake shore.
        Vector3 lake = end + tan * 18f;
        Scaled(parent, "tent_detailedOpen", OnGround(lake + new Vector3(-19f, 0f, 2f)), 3f, 70f);
        Scaled(parent, "tent_smallClosed", OnGround(lake + new Vector3(19f, 0f, -1f)), 2.2f, -60f);
        Scaled(parent, "campfire_logs", OnGround(lake + new Vector3(-15f, 0f, -3f)), 0.7f);
        Scaled(parent, "canoe", OnGround(lake + new Vector3(-13f, 0f, 6f)), 0.7f, 30f);
        Scaled(parent, "log_stackLarge", OnGround(lake + new Vector3(16f, 0f, 6f)), 1.6f, 0f);
    }

    // ---------- the dock ----------

    // A wooden dock running out from the far shore of the lake (the same dock the vine canyon
    // starts from). After a clear the boat glides across the lake and rests beside it: the
    // RiverDock's transform is that resting place (boat root on the water, facing along the dock).
    private const float DockZ = 683f;
    private const string DockName = "Finish Dock";

    private static void BuildDock(Transform parent)
    {
        Material wood = ClimbCourseBuilder.MaterialAsset("RuinWood", new Color(0.45f, 0.3f, 0.16f));
        float water = Height(DockZ);
        var holder = New(DockName, parent);
        holder.transform.localPosition = new Vector3(0.1f, water, DockZ);
        holder.transform.localRotation = Quaternion.identity;
        Undo.AddComponent<RiverDock>(holder);
        Transform d = holder.transform;
        // Planks left of the boat (the boat's middle is 1.3 m from the edge), out past the shore.
        ForestBuildKit.Slab("Dock", d, -4.5f, -1.3f, -11f, 17f, 0.15f, 0.45f, wood, false);
        for (float z = -10.5f; z <= 16.6f; z += 3.5f)
            foreach (float x in new[] { -4.35f, -1.45f })
                ForestBuildKit.Box("Dock Post", d, new Vector3(x, -0.45f, z), new Vector3(0.25f, 1.9f, 0.25f), wood, false);
        foreach (float z in new[] { -1.5f, 2.5f })
            ForestBuildKit.Box("Mooring Post", d, new Vector3(-1.45f, 0.6f, z), new Vector3(0.3f, 0.5f, 0.3f), wood, false);
        Scaled(d, "sign", new Vector3(-3.6f, 0.45f, 15.5f), 1.4f, 180f);
        Scaled(d, "campfire_logs", new Vector3(-6.5f, -0.05f, 19f), 0.6f, 0f);
    }

    // Adds (or replaces) only the dock in an existing Stage_River, without rebuilding the river.
    [MenuItem("NaWaBa/숲 급류 선착장 만들기 (Stage_River)")]
    private static void AddDock()
    {
        if (EditorApplication.isPlaying) return;
        Scene scene = EditorSceneManager.GetActiveScene();
        GameObject root = Find(scene, RootName);
        Transform scenery = root != null ? root.transform.Find("Scenery") : null;
        if (scenery == null)
        {
            EditorUtility.DisplayDialog("NaWaBa", "Stage_River 씬을 열고 실행하세요 (\"" + RootName + "/Scenery\"가 필요합니다).", "OK");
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
        BuildDock(scenery);
        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        EditorUtility.DisplayDialog("NaWaBa · 숲 급류",
            "호수 끝에 선착장을 만들고 씬을 저장했습니다.\n시간 안에 도착하면 보트가 호수를 건너 선착장 옆에 멈춘 뒤 다음 게임으로 넘어갑니다.\n" +
            "보트가 멈출 자리는 \"" + DockName + "\"(RiverDock) 위치·방향입니다.", "OK");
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
            trail.widthCurve = new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(0.4f, 0.32f), new Keyframe(1f, 0f));
            trail.alignment = LineAlignment.View;   // faces the chase camera (seen from behind and above)
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.receiveShadows = false;
            trail.numCapVertices = 2;
        }
        return holder.transform;
    }

    // ---------- boat model ----------

    private const string BoatPrefab = "boat-speed-e";   // watercraft kit
    private const float BoatLength = 3.6f;              // ~ the hit shape (RiverStageController: 3 circles over 2.6 m)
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
        GameObject model = Place(holder, prefab, Vector3.down * 0.25f, (alongX ? 90f : 0f) + BoatExtraYaw, scale);
        model.name = "Boat Model (" + prefab.name + ")";
        return new Vector2(width * scale, BoatLength);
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
        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"[River] boat model: {BoatPrefab} ({size.x:0.0} x {size.y:0.0} m). Scene saved.");
    }

    // Leaves and twigs drifting with the current (no hit), so the water reads as moving.
    private static void BuildFloaters(Transform parent, RiverCourse course)
    {
        GameObject twig = Kit(NatureFolder, "log");
        for (int lane = 0; lane < course.LaneCount; lane++)
        {
            float length = course.Get(lane).Length;
            for (float s = R(2f, 8f); s < length; s += R(7f, 13f))
            {
                course.Sample(lane, s, out _, out float hw);
                var holder = New($"Drift {lane}-{s:0}", parent);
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
                holder.AddComponent<RiverFloater>().Configure(lane, s, R(-0.75f, 0.75f) * hw, R(0.85f, 1f), R(-40f, 40f));
                Vector3 c = course.Sample(lane, s, out _, out _);
                holder.transform.localPosition = c + Vector3.up * 0.04f;
                holder.transform.localRotation = Quaternion.Euler(0f, R(0f, 360f), 0f);
            }
        }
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

    // Scenery that reaches the water (canyon walls, island tips, big bank stones) blocks the boat
    // without damaging it. The circle is the average of the model width and depth.
    private static void Solid(GameObject piece)
    {
        if (piece == null) return;
        Renderer[] rs = piece.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return;
        Bounds b = rs[0].bounds;
        foreach (Renderer r in rs) b.Encapsulate(r.bounds);
        Transform parent = piece.transform.parent;
        Vector3 local = parent.InverseTransformPoint(b.center);
        float radius = (b.extents.x + b.extents.z) * 0.5f * 0.9f;
        if (!InWater(local, radius + 0.6f)) return;   // nowhere near the water: nothing to block
        var holder = New(piece.name + " (blocks)", parent);
        holder.layer = IgnoreRaycast;
        holder.transform.localPosition = new Vector3(local.x, piece.transform.localPosition.y, local.z);
        piece.transform.SetParent(holder.transform, true);
        var block = holder.AddComponent<RiverObstacle>();
        block.Configure(0.1f, 0f, 0f, 4f, 0f);
        block.ConfigureBlock(radius, true);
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
            fastWater = Tint("JungleWaterFast", new Color(0.5f, 0.78f, 0.72f), 0.55f),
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
