using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Menu: NaWaBa > 지도 탁자 적용 (WorldMap)  (also run at the end of "지도 만들기 (WorldMap)")
// The world map (2026-12-16, replaced the painted voyage chart after the prototype): the chart's
// parchment look with the game's own low-poly islands. Applied to Assets/Scenes/WorldMap.unity in place:
//   - a generated parchment (Assets/Data/MapTable/Parchment.png: folds, burnt edge, scale border,
//     rhumb lines, compass rose, cloud marks, a port ring under each island) on a wooden table,
//   - the region islands (WorldMapBuilder's, unchanged and still movable) floating over it,
//   - the route between regions as red ink dashes on the paper (revealed dash by dash on unlock),
//   - a miniature of the lobby sky ship that flies to the chosen island,
//   - WorldMapController in table view (camera follows the chosen island, islands are clickable).
// Running it again replaces "MapTable (built)" only (islands are kept, so moved islands are followed).
public static class WorldMapTableBuilder
{
    private const string ScenePath = "Assets/Scenes/WorldMap.unity";
    private const string TextureFolder = "Assets/Data/MapTable";
    private const string TexturePath = TextureFolder + "/Parchment.png";
    private const string ShipPrefab = "Assets/Resources/GraveArrivalShip.prefab";
    private const string RootName = "MapTable (built)";
    private const string UndoName = "Map Table";
    private const float IslandRadius = 5f;

    private static readonly Color Ink = new Color(0.3f, 0.17f, 0.09f);
    private static readonly Color InkRed = new Color(0.55f, 0.2f, 0.12f);

    [MenuItem("NaWaBa/지도 탁자 적용 (WorldMap)")]
    private static void Menu()
    {
        if (EditorApplication.isPlaying) return;
        if (!File.Exists(ScenePath))
        {
            EditorUtility.DisplayDialog("NaWaBa · 지도", ScenePath + " 이 없습니다. '지도 만들기 (WorldMap)'를 실행하세요.", "OK");
            return;
        }
        if (EditorSceneManager.GetActiveScene().path != ScenePath)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName(UndoName);
        var scene = EditorSceneManager.GetActiveScene();
        if (!Apply(scene)) return;
        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        EditorUtility.DisplayDialog("NaWaBa · 지도",
            "지도 탁자를 적용하고 저장했습니다.\n" + ScenePath + "\n\n" +
            "카메라·배 위치는 'WorldMap (controller)'의 Table view 값으로 조정합니다.\n" +
            "섬을 옮겼으면 이 메뉴를 다시 실행하면 종이·길이 따라옵니다.", "OK");
    }

    // Builds the table under the islands of an open map scene. False when the scene has no map.
    internal static bool Apply(UnityEngine.SceneManagement.Scene scene)
    {
        WorldMapController controller = null;
        var regions = new List<WorldMapRegion>();
        GameObject built = null, old = null;
        foreach (GameObject go in scene.GetRootGameObjects())
        {
            if (go.name == "WorldMap (built)") built = go;
            if (go.name == RootName) old = go;
            if (controller == null) controller = go.GetComponentInChildren<WorldMapController>(true);
            regions.AddRange(go.GetComponentsInChildren<WorldMapRegion>(true));
        }
        if (controller == null || regions.Count == 0)
        {
            EditorUtility.DisplayDialog("NaWaBa · 지도", "씬에 지도(섬·컨트롤러)가 없습니다. '지도 만들기 (WorldMap)'를 실행하세요.", "OK");
            return false;
        }
        regions.Sort((a, b) => a.RegionIndex.CompareTo(b.RegionIndex));
        if (old != null) Undo.DestroyObjectImmediate(old);

        // The clouds under the islands give way to the table.
        if (built != null)
            foreach (string name in new[] { "CloudSea (visual)", "CloudPuffs (visual)" })
            {
                Transform t = built.transform.Find(name);
                if (t == null) continue;
                Undo.RecordObject(t.gameObject, UndoName);
                t.gameObject.SetActive(false);
            }

        // Paper: a little below the lowest island tip, wide enough for every island and a margin.
        float lowest = float.MaxValue, minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
        foreach (WorldMapRegion region in regions)
        {
            Vector3 p = region.transform.position;
            Transform tip = region.transform.Find("IslandTip");
            Renderer tipRenderer = tip != null ? tip.GetComponent<Renderer>() : null;
            lowest = Mathf.Min(lowest, tipRenderer != null ? tipRenderer.bounds.min.y : p.y - 3.2f);
            minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x);
            minZ = Mathf.Min(minZ, p.z); maxZ = Mathf.Max(maxZ, p.z);
        }
        float paperY = lowest - 1.4f;
        var paper = Rect.MinMaxRect(minX - 15f, minZ - 13f, maxX + 15f, maxZ + 12f);

        var root = new GameObject(RootName);
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, scene);
        Materials m = Materials.Load();
        Texture2D parchment = PaintParchment(paper, regions);
        m.paper.SetTexture("_BaseMap", parchment);
        m.paper.mainTexture = parchment;
        EditorUtility.SetDirty(m.paper);

        BuildTable(root.transform, paper, paperY, m);
        BuildRoutes(root.transform, regions, paperY, m);
        Transform ship = BuildShip(root.transform, regions[0].transform.position);
        BuildProps(root.transform, paper, paperY, m);
        Undo.RegisterCreatedObjectUndo(root, UndoName);
        SetUpLight(scene);
        SetUpCamera(scene, controller, ship);
        Debug.Log("[WorldMap] chart table applied to " + scene.path);
        return true;
    }

    // ---------- table ----------

    private static void BuildTable(Transform root, Rect paper, float paperY, Materials m)
    {
        var table = New("Table", root);
        var centre = new Vector3(paper.center.x, 0f, paper.center.y);
        Prim(PrimitiveType.Cube, "Table Top", table.transform, centre + Vector3.up * (paperY - 0.45f),
            new Vector3(paper.width + 14f, 0.8f, paper.height + 14f), m.wood);
        // Raised dark rim boards around the table top.
        float w = paper.width + 14f, d = paper.height + 14f;
        Prim(PrimitiveType.Cube, "Rim N", table.transform, centre + new Vector3(0f, paperY + 0.1f, d / 2f), new Vector3(w + 1.2f, 0.6f, 1.2f), m.woodDark);
        Prim(PrimitiveType.Cube, "Rim S", table.transform, centre + new Vector3(0f, paperY + 0.1f, -d / 2f), new Vector3(w + 1.2f, 0.6f, 1.2f), m.woodDark);
        Prim(PrimitiveType.Cube, "Rim W", table.transform, centre + new Vector3(-w / 2f, paperY + 0.1f, 0f), new Vector3(1.2f, 0.6f, d), m.woodDark);
        Prim(PrimitiveType.Cube, "Rim E", table.transform, centre + new Vector3(w / 2f, paperY + 0.1f, 0f), new Vector3(1.2f, 0.6f, d), m.woodDark);
        // Planks: thin darker seams across the top.
        for (float x = paper.xMin - 6f; x < paper.xMax + 7f; x += 3.2f)
            Prim(PrimitiveType.Cube, "Seam", table.transform, new Vector3(x, paperY - 0.045f, centre.z), new Vector3(0.06f, 0.01f, d), m.woodDark);

        var sheet = Prim(PrimitiveType.Quad, "Parchment", root, centre + Vector3.up * paperY,
            new Vector3(paper.width, paper.height, 1f), m.paper);
        sheet.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        sheet.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    // Red ink dashes from the previous island to each island; they replace the stepping stones as
    // the region's "path" (WorldMapRegion reveals them one by one on unlock).
    private static void BuildRoutes(Transform root, List<WorldMapRegion> regions, float paperY, Materials m)
    {
        var routes = New("Routes", root).transform;
        for (int i = 1; i < regions.Count; i++)
        {
            Vector3 a = regions[i - 1].transform.position, b = regions[i].transform.position;
            a.y = b.y = paperY + 0.015f;
            var route = New($"Route {regions[i].RegionIndex}", routes);
            Vector3 dir = (b - a).normalized;
            Vector3 start = a + dir * (IslandRadius * 1.25f), end = b - dir * (IslandRadius * 1.25f);
            Vector3 side = Vector3.Cross(Vector3.up, dir) * ((i % 2 == 0 ? 1f : -1f) * Vector3.Distance(start, end) * 0.12f);
            float length = Vector3.Distance(start, end);
            int count = Mathf.Max(2, Mathf.RoundToInt(length / 0.9f));
            for (int k = 0; k < count; k++)
            {
                float t0 = (k + 0.15f) / count, t1 = (k + 0.7f) / count;
                Vector3 p0 = Curve(start, end, side, t0), p1 = Curve(start, end, side, t1);
                var dash = Prim(PrimitiveType.Cube, $"Dash {k}", route.transform, (p0 + p1) * 0.5f,
                    new Vector3(0.13f, 0.012f, Vector3.Distance(p0, p1)), m.ink);
                dash.transform.localRotation = Quaternion.LookRotation(p1 - p0);
                dash.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            // A small ink cross where the route arrives.
            Vector3 arrive = end + dir * 0.6f;
            foreach (float yaw in new[] { 45f, -45f })
            {
                var stroke = Prim(PrimitiveType.Cube, "Arrive mark", route.transform, arrive, new Vector3(0.16f, 0.012f, 0.9f), m.ink);
                stroke.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            }

            var so = new SerializedObject(regions[i]);
            SerializedProperty path = so.FindProperty("path");
            var old = path.objectReferenceValue as GameObject;
            path.objectReferenceValue = route;
            so.ApplyModifiedProperties();
            if (old != null && !old.transform.IsChildOf(root)) Undo.DestroyObjectImmediate(old);
        }
    }

    private static Vector3 Curve(Vector3 a, Vector3 b, Vector3 side, float t) =>
        Vector3.Lerp(a, b, t) + side * Mathf.Sin(t * Mathf.PI);

    private static Transform BuildShip(Transform root, Vector3 near)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ShipPrefab);
        if (prefab == null)
        {
            Debug.LogWarning("[WorldMap prototype] " + ShipPrefab + " not found (menu '무덤 도착 연출용 로비 하늘배 갱신'): no ship.");
            return null;
        }
        var ship = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.gameObject.scene);
        ship.name = "Map Ship (miniature)";
        ship.transform.SetParent(root, false);
        ship.transform.localScale = Vector3.one * 0.035f;
        ship.transform.SetPositionAndRotation(near + new Vector3(-6.4f, 1.2f, -2.6f), Quaternion.Euler(0f, 90f, 0f));
        foreach (Collider c in ship.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        var lantern = new GameObject("Ship lantern").AddComponent<Light>();
        lantern.transform.SetParent(ship.transform, false);
        lantern.transform.localPosition = new Vector3(0f, 20f, 30f);
        lantern.type = LightType.Point;
        lantern.color = new Color(1f, 0.78f, 0.45f);
        lantern.range = 4f;
        lantern.intensity = 2f;
        return ship.transform;
    }

    // Things lying on the table: paper weights at the corners, a brass compass, ink pot and quill,
    // and a candle lantern lighting the near-left corner.
    private static void BuildProps(Transform root, Rect paper, float paperY, Materials m)
    {
        var props = New("Props", root).transform;
        float top = paperY + 0.01f;
        foreach (var corner in new[] { new Vector2(paper.xMin + 1.2f, paper.yMin + 1.2f), new Vector2(paper.xMax - 1.2f, paper.yMin + 1.2f),
                     new Vector2(paper.xMin + 1.2f, paper.yMax - 1.2f), new Vector2(paper.xMax - 1.2f, paper.yMax - 1.2f) })
        {
            Prim(PrimitiveType.Cylinder, "Paper weight", props, new Vector3(corner.x, top + 0.3f, corner.y), new Vector3(1.6f, 0.3f, 1.6f), m.iron);
            Prim(PrimitiveType.Sphere, "Weight knob", props, new Vector3(corner.x, top + 0.75f, corner.y), new Vector3(0.6f, 0.5f, 0.6f), m.brass);
        }

        var compass = New("Compass", props).transform;
        compass.position = new Vector3(paper.xMin + 6.5f, top, paper.yMax - 4.5f);
        Prim(PrimitiveType.Cylinder, "Case", compass, new Vector3(0f, 0.18f, 0f), new Vector3(3.2f, 0.18f, 3.2f), m.brass);
        Prim(PrimitiveType.Cylinder, "Face", compass, new Vector3(0f, 0.37f, 0f), new Vector3(2.7f, 0.01f, 2.7f), m.paper);
        var needle = Prim(PrimitiveType.Cube, "Needle N", compass, new Vector3(0f, 0.4f, 0.55f), new Vector3(0.16f, 0.03f, 1.1f), m.ink);
        needle.transform.localRotation = Quaternion.Euler(0f, 20f, 0f);
        Prim(PrimitiveType.Cube, "Needle S", compass, new Vector3(0f, 0.4f, -0.45f), new Vector3(0.12f, 0.03f, 0.9f), m.iron)
            .transform.localRotation = Quaternion.Euler(0f, 20f, 0f);

        var pot = New("Ink pot", props).transform;
        pot.position = new Vector3(paper.xMax + 3f, paperY - 0.05f, paper.yMin + 3f);
        Prim(PrimitiveType.Cylinder, "Pot", pot, new Vector3(0f, 0.6f, 0f), new Vector3(1.4f, 0.6f, 1.4f), m.iron);
        Prim(PrimitiveType.Cylinder, "Ink", pot, new Vector3(0f, 1.21f, 0f), new Vector3(0.9f, 0.01f, 0.9f), m.ink);
        var quill = Prim(PrimitiveType.Cube, "Quill", pot, new Vector3(-0.3f, 2.1f, 0.2f), new Vector3(0.12f, 2.6f, 0.4f), m.feather);
        quill.transform.localRotation = Quaternion.Euler(18f, 30f, -22f);

        GameObject candle = FindPrefab("Assets/Prefabs/graveyard", "lantern-candle");
        Vector3 lampAt = new Vector3(paper.xMin - 3.5f, paperY - 0.05f, paper.yMin + 2.5f);
        if (candle != null)
        {
            var lamp = (GameObject)PrefabUtility.InstantiatePrefab(candle, root.gameObject.scene);
            lamp.name = "Candle lantern";
            lamp.transform.SetParent(props, false);
            Bounds b = Measure(lamp);
            float scale = 2.6f / Mathf.Max(0.01f, b.size.y);
            lamp.transform.localScale *= scale;
            b = Measure(lamp);
            lamp.transform.position += lampAt - new Vector3(b.center.x, b.min.y, b.center.z);
        }
        var glow = new GameObject("Candle light").AddComponent<Light>();
        glow.transform.SetParent(props, false);
        glow.transform.position = lampAt + Vector3.up * 2f;
        glow.type = LightType.Point;
        glow.color = new Color(1f, 0.72f, 0.4f);
        glow.range = 18f;
        glow.intensity = 3f;
    }

    private static void SetUpLight(UnityEngine.SceneManagement.Scene scene)
    {
        foreach (GameObject go in scene.GetRootGameObjects())
            foreach (Light light in go.GetComponentsInChildren<Light>(true))
            {
                if (light.type != LightType.Directional) continue;
                Undo.RecordObject(light, UndoName);
                Undo.RecordObject(light.transform, UndoName);
                light.transform.rotation = Quaternion.Euler(58f, -32f, 0f);
                light.color = new Color(1f, 0.92f, 0.78f);
                light.intensity = 1.15f;
                light.shadows = LightShadows.Soft;
                light.shadowStrength = 0.7f;
            }
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.5f, 0.44f, 0.38f);
        RenderSettings.fog = false;
    }

    private static void SetUpCamera(UnityEngine.SceneManagement.Scene scene, WorldMapController controller, Transform ship)
    {
        var so = new SerializedObject(controller);
        var camera = so.FindProperty("mapCamera").objectReferenceValue as Camera;
        if (camera == null)
            foreach (GameObject go in scene.GetRootGameObjects())
                if (camera == null) camera = go.GetComponentInChildren<Camera>();
        if (camera != null)
        {
            Undo.RecordObject(camera, UndoName);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.13f, 0.09f, 0.06f);
            camera.fieldOfView = 40f;
            camera.farClipPlane = 400f;
            camera.cullingMask = ~0;
            so.FindProperty("mapCamera").objectReferenceValue = camera;
        }
        so.FindProperty("tableView").boolValue = true;
        so.FindProperty("tableShip").objectReferenceValue = ship;
        Transform sheet = ship != null && ship.parent != null ? ship.parent.Find("Parchment") : null;
        if (sheet == null)
            foreach (GameObject go in scene.GetRootGameObjects())
                if (go.name == RootName) sheet = go.transform.Find("Parchment");
        so.FindProperty("tablePaper").objectReferenceValue = sheet != null ? sheet.GetComponent<Renderer>() : null;
        so.ApplyModifiedProperties();
    }

    // ---------- parchment ----------

    private static Texture2D PaintParchment(Rect paper, List<WorldMapRegion> regions)
    {
        const int width = 2048;
        int height = Mathf.RoundToInt(width * paper.height / paper.width);
        var canvas = new Canvas(width, height);
        var random = new System.Random(16);
        float sx = (float)random.NextDouble() * 100f, sy = (float)random.NextDouble() * 100f;
        Color dark = new Color(0.83f, 0.69f, 0.47f), light = new Color(0.97f, 0.89f, 0.7f);
        Color stain = new Color(0.76f, 0.58f, 0.36f), burnt = new Color(0.45f, 0.28f, 0.14f);
        float[] foldsX = { width * 0.25f, width * 0.5f, width * 0.75f };
        float foldY = height * 0.5f;

        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                float n = 0.55f * Mathf.PerlinNoise(x * 0.0035f + sx, y * 0.0035f + sy)
                        + 0.3f * Mathf.PerlinNoise(x * 0.018f + sy, y * 0.018f + sx)
                        + 0.15f * Mathf.PerlinNoise(x * 0.09f + 7f, y * 0.09f + 3f);
                Color c = Color.Lerp(dark, light, n);
                float blot = Mathf.PerlinNoise(x * 0.0017f + sx * 2f, y * 0.0017f + 11f);
                if (blot > 0.6f) c = Color.Lerp(c, stain, Mathf.Min(0.5f, (blot - 0.6f) * 1.6f));
                float edge = Mathf.Min(Mathf.Min(x, width - 1 - x), Mathf.Min(y, height - 1 - y))
                             + (Mathf.PerlinNoise(x * 0.03f, y * 0.03f + 5f) - 0.5f) * 34f;
                c = Color.Lerp(c, burnt, (1f - Mathf.SmoothStep(0f, 70f, edge)) * 0.85f);
                float shade = 1f;
                foreach (float fx in foldsX) shade *= Fold(x - fx);
                shade *= Fold(y - foldY);
                canvas.px[y * width + x] = c * shade;
            }
        for (int i = 0; i < 2600; i++)   // fibres and specks
        {
            int x = random.Next(width), y = random.Next(height);
            canvas.Blend(x, y, Ink, 0.08f + (float)random.NextDouble() * 0.12f);
        }

        // Positions: world x/z on the paper -> pixels.
        Vector2 Px(Vector3 world) => new Vector2((world.x - paper.xMin) / paper.width * width, (world.z - paper.yMin) / paper.height * height);
        float unit = width / paper.width;
        var ports = new List<Vector2>();
        foreach (WorldMapRegion region in regions) ports.Add(Px(region.transform.position));
        var rose = new Vector2(width - 190f, 190f);

        // Faint rhumb lines from the compass rose and a light grid.
        for (int i = 0; i < 16; i++)
        {
            float a = i * Mathf.PI / 8f;
            canvas.Line(rose, rose + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 3000f, 1.1f, Ink, 0.07f);
        }
        for (float x = 256f; x < width; x += 256f) canvas.Line(new Vector2(x, 0f), new Vector2(x, height), 1f, Ink, 0.06f);
        for (float y = 256f; y < height; y += 256f) canvas.Line(new Vector2(0f, y), new Vector2(width, y), 1f, Ink, 0.06f);

        // Cloud marks and wind waves over the open sky, away from the ports, rose and border.
        for (int i = 0, placed = 0; i < 400 && placed < 70; i++)
        {
            var p = new Vector2(90f + (float)random.NextDouble() * (width - 180f), 90f + (float)random.NextDouble() * (height - 180f));
            bool clear = Vector2.Distance(p, rose) > 200f;
            foreach (Vector2 port in ports) clear &= Vector2.Distance(p, port) > IslandRadius * 1.9f * unit;
            if (!clear) continue;
            placed++;
            float size = 0.7f + (float)random.NextDouble() * 0.7f;
            if (random.Next(3) == 0) canvas.Wave(p, 34f * size, Ink, 0.35f);
            else canvas.CloudMark(p, 10f * size, Ink, 0.42f);
        }

        // A port ring under each island.
        foreach (Vector2 port in ports)
        {
            float r = IslandRadius * 1.2f * unit;
            canvas.Ring(port, r, 2.6f, Ink, 0.6f);
            canvas.Ring(port, r - 9f, 1.1f, Ink, 0.4f);
            for (int k = 0; k < 8; k++)
            {
                float a = k * Mathf.PI / 4f;
                var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                canvas.Line(port + d * (r + 4f), port + d * (r + (k % 2 == 0 ? 22f : 12f)), 2f, Ink, 0.55f);
            }
        }

        // Compass rose (north = far side of the table).
        canvas.Ring(rose, 128f, 2.4f, Ink, 0.7f);
        canvas.Ring(rose, 116f, 1.1f, Ink, 0.5f);
        for (int k = 0; k < 32; k++)
        {
            float a = k * Mathf.PI / 16f;
            var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            canvas.Line(rose + d * 116f, rose + d * 128f, 1.2f, Ink, 0.5f);
        }
        for (int k = 0; k < 8; k++)
        {
            float a = Mathf.PI / 2f + k * Mathf.PI / 4f;
            bool main = k % 2 == 0;
            var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            var n = new Vector2(-d.y, d.x);
            Vector2 tip = rose + d * (main ? 112f : 70f);
            float half = main ? 20f : 12f;
            Color colour = k == 0 ? InkRed : Ink;
            canvas.Tri(rose, tip, rose + (d + n).normalized * half, colour, 0.85f);
            canvas.Tri(rose, tip, rose + (d - n).normalized * half, colour, 0.3f);
            canvas.Line(rose, tip, 1.2f, colour, 0.8f);
        }
        canvas.Disc(rose, 7f, InkRed, 0.9f);
        // A fleur-de-lis-like tick over north.
        canvas.Tri(rose + new Vector2(-10f, 140f), rose + new Vector2(10f, 140f), rose + new Vector2(0f, 168f), InkRed, 0.8f);

        // Border: double line with an alternating scale between.
        float o = 26f, inner = 40f;
        canvas.Frame(o, 3.2f, Ink, 0.75f);
        canvas.Frame(inner, 1.2f, Ink, 0.55f);
        float mid = (o + inner) * 0.5f;
        for (float x = inner; x < width - inner; x += 96f)
        {
            canvas.Line(new Vector2(x, mid), new Vector2(Mathf.Min(x + 48f, width - inner), mid), 11f, Ink, 0.45f);
            canvas.Line(new Vector2(x, height - mid), new Vector2(Mathf.Min(x + 48f, width - inner), height - mid), 11f, Ink, 0.45f);
        }
        for (float y = inner; y < height - inner; y += 96f)
        {
            canvas.Line(new Vector2(mid, y), new Vector2(mid, Mathf.Min(y + 48f, height - inner)), 11f, Ink, 0.45f);
            canvas.Line(new Vector2(width - mid, y), new Vector2(width - mid, Mathf.Min(y + 48f, height - inner)), 11f, Ink, 0.45f);
        }
        foreach (var corner in new[] { new Vector2(mid, mid), new Vector2(width - mid, mid), new Vector2(mid, height - mid), new Vector2(width - mid, height - mid) })
        {
            canvas.Disc(corner, 13f, InkRed, 0.8f);
            canvas.Ring(corner, 20f, 1.4f, Ink, 0.6f);
        }

        var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
        texture.SetPixels(canvas.px);
        texture.Apply();
        if (!AssetDatabase.IsValidFolder(TextureFolder)) AssetDatabase.CreateFolder("Assets/Data", "MapTable");
        File.WriteAllBytes(TexturePath, texture.EncodeToPNG());
        Object.DestroyImmediate(texture);
        AssetDatabase.ImportAsset(TexturePath, ImportAssetOptions.ForceUpdate);
        if (AssetImporter.GetAtPath(TexturePath) is TextureImporter importer)
        {
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.maxTextureSize = 2048;
            importer.mipmapEnabled = true;
            importer.anisoLevel = 4;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
    }

    // A crease: a thin dark valley with a light ridge beside it.
    private static float Fold(float d) =>
        1f - 0.07f * Mathf.Exp(-d * d / 18f) + 0.035f * Mathf.Exp(-(d - 5f) * (d - 5f) / 30f);

    private sealed class Canvas
    {
        public readonly int w, h;
        public readonly Color[] px;

        public Canvas(int w, int h)
        {
            this.w = w; this.h = h;
            px = new Color[w * h];
        }

        public void Blend(int x, int y, Color c, float a)
        {
            if (x < 0 || y < 0 || x >= w || y >= h || a <= 0f) return;
            int i = y * w + x;
            px[i] = Color.Lerp(px[i], c, Mathf.Clamp01(a));
        }

        private void Shape(Vector2 min, Vector2 max, System.Func<Vector2, float> coverage, Color c, float alpha)
        {
            int x0 = Mathf.Max(0, Mathf.FloorToInt(min.x)), x1 = Mathf.Min(w - 1, Mathf.CeilToInt(max.x));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(min.y)), y1 = Mathf.Min(h - 1, Mathf.CeilToInt(max.y));
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float k = coverage(new Vector2(x + 0.5f, y + 0.5f));
                    if (k > 0f) Blend(x, y, c, k * alpha);
                }
        }

        public void Line(Vector2 a, Vector2 b, float width, Color c, float alpha)
        {
            float pad = width + 2f;
            Shape(Vector2.Min(a, b) - Vector2.one * pad, Vector2.Max(a, b) + Vector2.one * pad,
                p => Mathf.Clamp01(width * 0.5f + 0.5f - SegmentDistance(p, a, b)), c, alpha);
        }

        public void Ring(Vector2 centre, float r, float width, Color c, float alpha)
        {
            float pad = r + width + 2f;
            Shape(centre - Vector2.one * pad, centre + Vector2.one * pad,
                p => Mathf.Clamp01(width * 0.5f + 0.5f - Mathf.Abs(Vector2.Distance(p, centre) - r)), c, alpha);
        }

        public void Disc(Vector2 centre, float r, Color c, float alpha)
        {
            Shape(centre - Vector2.one * (r + 2f), centre + Vector2.one * (r + 2f),
                p => Mathf.Clamp01(r + 0.5f - Vector2.Distance(p, centre)), c, alpha);
        }

        public void Tri(Vector2 a, Vector2 b, Vector2 c, Color colour, float alpha)
        {
            if (Cross(b - a, c - a) < 0f) (b, c) = (c, b);
            Shape(Vector2.Min(a, Vector2.Min(b, c)) - Vector2.one * 2f, Vector2.Max(a, Vector2.Max(b, c)) + Vector2.one * 2f,
                p => Mathf.Clamp01(Mathf.Min(Edge(a, b, p), Mathf.Min(Edge(b, c, p), Edge(c, a, p))) + 0.5f), colour, alpha);
        }

        public void Frame(float inset, float width, Color c, float alpha)
        {
            Vector2 a = new Vector2(inset, inset), b = new Vector2(w - inset, inset), d = new Vector2(inset, h - inset), e = new Vector2(w - inset, h - inset);
            Line(a, b, width, c, alpha); Line(d, e, width, c, alpha);
            Line(a, d, width, c, alpha); Line(b, e, width, c, alpha);
        }

        // Three bumps on a base line: the old maps' little cloud.
        public void CloudMark(Vector2 at, float r, Color c, float alpha)
        {
            for (int k = 0; k < 3; k++)
            {
                Vector2 centre = at + new Vector2((k - 1) * r * 1.5f, k == 1 ? r * 0.45f : 0f);
                Arc(centre, k == 1 ? r * 1.15f : r, 0f, Mathf.PI, 1.6f, c, alpha);
            }
            Line(at + new Vector2(-r * 2.6f, 0f), at + new Vector2(r * 2.6f, 0f), 1.4f, c, alpha * 0.8f);
        }

        public void Wave(Vector2 at, float length, Color c, float alpha)
        {
            Vector2 last = at;
            for (int k = 1; k <= 12; k++)
            {
                float t = k / 12f;
                var p = at + new Vector2(t * length, Mathf.Sin(t * Mathf.PI * 2f) * length * 0.12f);
                Line(last, p, 1.5f, c, alpha);
                last = p;
            }
        }

        private void Arc(Vector2 centre, float r, float from, float to, float width, Color c, float alpha)
        {
            const int steps = 10;
            Vector2 last = centre + new Vector2(Mathf.Cos(from), Mathf.Sin(from)) * r;
            for (int k = 1; k <= steps; k++)
            {
                float a = Mathf.Lerp(from, to, k / (float)steps);
                var p = centre + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                Line(last, p, width, c, alpha);
                last = p;
            }
        }

        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        private static float Edge(Vector2 a, Vector2 b, Vector2 p) => Cross(b - a, p - a) / Mathf.Max(0.0001f, (b - a).magnitude);

        private static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(0.0001f, ab.sqrMagnitude));
            return Vector2.Distance(p, a + ab * t);
        }
    }

    // ---------- helpers ----------

    private sealed class Materials
    {
        public Material paper, wood, woodDark, ink, iron, brass, feather;

        public static Materials Load()
        {
            var m = new Materials
            {
                paper = ClimbCourseBuilder.MaterialAsset("MapParchment", Color.white),
                wood = ClimbCourseBuilder.MaterialAsset("MapTableWood", new Color(0.42f, 0.26f, 0.15f)),
                woodDark = ClimbCourseBuilder.MaterialAsset("MapTableWoodDark", new Color(0.24f, 0.14f, 0.08f)),
                ink = ClimbCourseBuilder.MaterialAsset("MapInkRed", InkRed),
                iron = ClimbCourseBuilder.MaterialAsset("MapIron", new Color(0.18f, 0.17f, 0.17f)),
                brass = ClimbCourseBuilder.MaterialAsset("MapBrass", new Color(0.78f, 0.6f, 0.28f)),
                feather = ClimbCourseBuilder.MaterialAsset("MapQuill", new Color(0.93f, 0.9f, 0.84f)),
            };
            if (m.paper != null)
            {
                if (m.paper.HasProperty("_BaseColor")) m.paper.SetColor("_BaseColor", Color.white);
                if (m.paper.HasProperty("_Smoothness")) m.paper.SetFloat("_Smoothness", 0.05f);
            }
            return m;
        }
    }

    private static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 position, Vector3 scale, Material material)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.position = position;
        go.transform.localScale = scale;
        if (material != null) go.GetComponent<Renderer>().sharedMaterial = material;
        return go;
    }

    private static GameObject New(string name, Transform parent)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        return go;
    }

    private static GameObject FindPrefab(string folder, string exactName)
    {
        if (!AssetDatabase.IsValidFolder(folder)) return null;
        foreach (string guid in AssetDatabase.FindAssets(exactName + " t:Prefab", new[] { folder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (Path.GetFileNameWithoutExtension(path) == exactName) return AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }
        return null;
    }

    private static Bounds Measure(GameObject go)
    {
        Renderer[] renderers = go.GetComponentsInChildren<Renderer>();
        Bounds b = renderers.Length > 0 ? renderers[0].bounds : new Bounds(go.transform.position, Vector3.one);
        foreach (Renderer r in renderers) b.Encapsulate(r.bounds);
        return b;
    }
}
