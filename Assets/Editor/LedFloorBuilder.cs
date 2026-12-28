using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Menu: NaWaBa > 도시 빛나는 바닥 만들기 (Stage_LedFloor)
// Region 4 (도시, code region 3), game 2 (사용자 기획 2026-12-28, instead of the endless elevator).
// First run copies a forest stage to Assets/Scenes/Stage4/Stage_LedFloor, swaps the controller for
// LedFloorStageController and registers it second among the city games; CityBuildKit.OrderRegion then
// takes Stage_Elevator off the stage list and the Build Profile (its scene and scripts stay).
// Every run (re)builds "LedFloor (built)": five storeys side by side, each a long hall whose whole
// floor is LED tiles, with an elevator at both ends. The player starts in the first elevator; going
// up = moved behind shut doors to the next storey's elevator, which looks the same inside and opens
// on the other side, so the way is always straight on (+Z).
public static class LedFloorBuilder
{
    private const string StageTitle = "도시 2 · 빛나는 바닥";
    private const string RootName = "LedFloor (built)";
    private const string DialogTitle = "NaWaBa · 도시 빛나는 바닥";
    private const float TileSize = 1.6f;
    private const float Height = 6f;
    private const float Wall = 0.3f;
    private const float Car = 1.9f;         // half depth of an elevator car
    private const float CarSide = 2f;       // half width
    private const float Door = 1f;          // half width of a doorway
    private const float DoorTop = 2.4f;
    private const float Apart = 30f;        // between storeys (side by side)

    // Tiles across and along, storey by storey: every hall is longer than the one before.
    private static readonly Vector2Int[] Sizes =
    {
        new Vector2Int(7, 14), new Vector2Int(7, 17), new Vector2Int(6, 20), new Vector2Int(8, 22), new Vector2Int(6, 26),
    };
    private static readonly Color[] Neons =
    {
        new Color(0.35f, 0.75f, 1f), new Color(0.3f, 1f, 0.85f), new Color(0.75f, 0.5f, 1f), new Color(1f, 0.45f, 0.8f), new Color(1f, 0.95f, 0.75f),
    };

    private sealed class Mats
    {
        public Material frame, wall, column, steel, door, gold, panel, mark;
        public Material[] looks;
    }

    [MenuItem("NaWaBa/도시 빛나는 바닥 만들기 (Stage_LedFloor)")]
    private static void Build()
    {
        ClimbActorController actor = CityBuildKit.Begin<LedFloorStageController>("Stage_LedFloor", StageTitle, RootName, DialogTitle);
        if (actor == null) return;
        LedFloorStageController stage = Object.FindFirstObjectByType<LedFloorStageController>();
        var m = new Mats
        {
            frame = CityBuildKit.Mat("LedFrame", new Color(0.06f, 0.06f, 0.08f)),
            wall = CityBuildKit.Mat("LedLobbyWall", new Color(0.2f, 0.21f, 0.27f)),
            column = CityBuildKit.Mat("LedLobbyColumn", new Color(0.34f, 0.35f, 0.42f)),
            steel = CityBuildKit.Mat("LedCarSteel", new Color(0.52f, 0.54f, 0.58f)),
            door = CityBuildKit.Mat("ElevatorDoor", new Color(0.72f, 0.74f, 0.76f)),
            gold = CityBuildKit.Mat("RuinGold", new Color(1f, 0.8f, 0.25f)),
            panel = CityBuildKit.Mat("LedSignPanel", new Color(0.1f, 0.1f, 0.13f)),
            mark = Unlit("LedMark", Color.white),
            looks = new[]
            {
                Unlit("LedDark", new Color(0.09f, 0.1f, 0.15f)), Unlit("LedCalm", new Color(0.12f, 0.24f, 0.5f)),
                Unlit("LedSafe", new Color(0.1f, 0.85f, 0.35f)), Unlit("LedWarn", new Color(1f, 0.55f, 0.08f)),
                Unlit("LedHot", new Color(1f, 0.08f, 0.1f)),
            },
        };

        // The root = the middle of the first elevator's floor.
        GameObject root = ForestBuildKit.New(RootName, null);
        root.transform.SetPositionAndRotation(actor.transform.position, Quaternion.Euler(0f, actor.transform.eulerAngles.y, 0f));
        var halls = new LedFloor.Hall[Sizes.Length];
        for (int k = 0; k < halls.Length; k++) halls[k] = Storey(root.transform, k, m);

        float walk = new SerializedObject(actor).FindProperty("moveSpeed").floatValue;
        LedFloor floor = Undo.AddComponent<LedFloor>(root);
        floor.Configure(halls, TileSize, walk, m.looks);
        EditorUtility.SetDirty(floor);
        ForestBuildKit.SetRef(stage, "floor", floor);

        // Seen from higher and farther than usual: the green tiles along the hall must be readable.
        foreach (ClimbCameraController follow in Object.FindObjectsByType<ClimbCameraController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var so = new SerializedObject(follow);
            so.FindProperty("distance").floatValue = 7.5f;
            so.FindProperty("pitch").floatValue = 36f;
            so.ApplyModifiedProperties();
        }
        CityBuildKit.Look(new Color(0.36f, 0.38f, 0.48f), new Color(0.8f, 0.88f, 1f), 0.45f, new Vector3(70f, 20f, 0f),
            new Color(0.03f, 0.03f, 0.05f), 0f);

        ForestBuildKit.Finish(root,
            "빛나는 바닥을 만들고 씬을 저장했습니다.\n" + CityBuildKit.SceneFolder + "/Stage_LedFloor.unity\n\n" +
            "· 5개 층, 층마다 점점 길어지는 복도(약 22 → 42 m)와 양쪽 끝 엘리베이터\n" +
            "· 엘리베이터에서 내려 초록 칸을 밟으며 건너가 반대편 엘리베이터에 타면 다음 층\n" +
            "· 빨간 바닥에 닿으면 그 층 엘리베이터에서 다시(지나온 층은 유지)\n" +
            "· 난이도: City Led Speed (쉬움 0.85 · 보통 1 · 어려움 1.2)", DialogTitle);
    }

    // ---------- a storey ----------

    private static LedFloor.Hall Storey(Transform root, int index, Mats m)
    {
        int columns = Sizes[index].x, rows = Sizes[index].y;
        float hx = columns * TileSize * 0.5f, hz = rows * TileSize * 0.5f;
        Transform storey = ForestBuildKit.New($"Storey {index + 1}", root).transform;
        storey.localPosition = new Vector3(index * Apart, 0f, 0f);
        Material neon = Unlit("LedNeon" + (index + 1), Neons[index]);

        var hall = new LedFloor.Hall { columns = columns, rows = rows };
        hall.entry = Elevator(storey, "Elevator (from below)", Vector3.zero, 0f, m);
        hall.exit = Elevator(storey, "Elevator (going up)", new Vector3(0f, 0f, 2f * (Car + Wall + hz)), 180f, m);

        // From here on: the hall, measured from the middle of its floor.
        Transform t = ForestBuildKit.New("Hall", storey).transform;
        t.localPosition = new Vector3(0f, 0f, Car + Wall + hz);
        hall.frame = t;

        // One solid slab; the tiles are pictures 2 cm above it.
        ForestBuildKit.Slab("Floor (walk)", t, -hx, hx, -hz - Wall, hz + Wall, -0.5f, 0f, m.frame);
        Transform led = ForestBuildKit.New("LED Tiles", t).transform;
        hall.lights = led.gameObject;
        hall.tiles = new Renderer[columns * rows];
        hall.marks = new GameObject[hall.tiles.Length];
        for (int i = 0; i < hall.tiles.Length; i++)
        {
            var at = new Vector3((i % columns + 0.5f) * TileSize - hx, 0f, (i / columns + 0.5f) * TileSize - hz);
            GameObject tile = ForestBuildKit.Box($"Tile {i / columns}-{i % columns}", led, at + Vector3.up * 0.01f,
                new Vector3(TileSize - 0.08f, 0.02f, TileSize - 0.08f), m.looks[1], false);
            CityBuildKit.NoShadow(tile);
            hall.tiles[i] = tile.GetComponent<Renderer>();
            hall.marks[i] = ForestBuildKit.Primitive(PrimitiveType.Cube, $"Safe Mark {i / columns}-{i % columns}", led, at + Vector3.up * 0.03f,
                new Vector3(0.5f, 0.02f, 0.5f), Quaternion.Euler(0f, 45f, 0f), m.mark);
            CityBuildKit.NoShadow(hall.marks[i]);
            hall.marks[i].SetActive(false);
        }
        led.gameObject.SetActive(index == 0);

        ForestBuildKit.Slab("Wall (left)", t, -hx - Wall, -hx, -hz - Wall, hz + Wall, 0f, Height, m.wall);
        ForestBuildKit.Slab("Wall (right)", t, hx, hx + Wall, -hz - Wall, hz + Wall, 0f, Height, m.wall);
        CityBuildKit.NoShadow(ForestBuildKit.Slab("Ceiling", t, -hx - Wall, hx + Wall, -hz - Wall, hz + Wall, Height, Height + 0.3f, m.wall));
        Transform dress = ForestBuildKit.New("Dressing", t).transform;
        for (int side = -1; side <= 1; side += 2)
        {
            // The end wall with the elevator's doorway, framed in gold.
            float near = side < 0 ? -hz - Wall : hz, far = near + Wall, face = side * (hz - 0.05f);
            ForestBuildKit.Slab("End Wall (left)", t, -hx, -Door, near, far, 0f, Height, m.wall);
            ForestBuildKit.Slab("End Wall (right)", t, Door, hx, near, far, 0f, Height, m.wall);
            ForestBuildKit.Slab("End Wall (top)", t, -Door, Door, near, far, DoorTop, Height, m.wall);
            foreach (int x in new[] { -1, 1 })
                CityBuildKit.NoShadow(ForestBuildKit.Box("Door Frame", dress, new Vector3(x * (Door + 0.1f), DoorTop * 0.5f, face),
                    new Vector3(0.2f, DoorTop, 0.1f), m.gold, false));
            CityBuildKit.NoShadow(ForestBuildKit.Box("Door Frame (top)", dress, new Vector3(0f, DoorTop + 0.1f, face),
                new Vector3(Door * 2f + 0.4f, 0.2f, 0.1f), m.gold, false));
            CityBuildKit.Point(t, new Vector3(0f, 3.4f, side * (hz - 1.6f)), new Color(1f, 0.88f, 0.65f), 7f, side > 0 ? 2.4f : 1.2f);

            // Flat columns and light strips on the walls: nothing stands on the LED floor.
            int columnsAlong = Mathf.Max(2, Mathf.RoundToInt(hz * 2f / 4.8f));
            for (int k = 0; k <= columnsAlong; k++)
            {
                float z = Mathf.Lerp(-hz + 0.5f, hz - 0.5f, k / (float)columnsAlong);
                ForestBuildKit.Box("Column", dress, new Vector3(side * (hx - 0.06f), Height * 0.5f, z), new Vector3(0.12f, Height, 0.6f), m.column, false);
            }
            foreach (float y in new[] { 0.35f, 4f })
                CityBuildKit.NoShadow(ForestBuildKit.Box("Neon", dress, new Vector3(side * (hx - 0.145f), y, 0f),
                    new Vector3(0.05f, 0.1f, hz * 2f - 0.4f), neon, false));
            CityBuildKit.NoShadow(ForestBuildKit.Box("Neon", dress, new Vector3(0f, 4f, side * (hz - 0.03f)),
                new Vector3(hx * 2f - 0.4f, 0.1f, 0.05f), neon, false));
        }
        int lamps = Mathf.Max(2, Mathf.RoundToInt(hz * 2f / 13f));
        for (int k = 0; k < lamps; k++)
            CityBuildKit.Point(t, new Vector3(0f, Height - 1f, Mathf.Lerp(-hz, hz, (k + 0.5f) / lamps)),
                Color.Lerp(Neons[index], Color.white, 0.55f), 14f, 1.7f);
        return hall;
    }

    // ---------- an elevator ----------

    // Doorways on both sides, the same seen from either: the one at local +Z opens on this storey,
    // the other stays shut (it is the side that opens on the next storey).
    private static CityElevatorCar Elevator(Transform parent, string name, Vector3 at, float yaw, Mats m)
    {
        Transform c = ForestBuildKit.New(name, parent).transform;
        c.localPosition = at;
        c.localRotation = Quaternion.Euler(0f, yaw, 0f);
        const float top = 2.9f, w = 0.1f, inner = Car - w;
        ForestBuildKit.Slab("Car Floor", c, -CarSide, CarSide, -Car, Car, -0.3f, 0f, m.column);
        CityBuildKit.NoShadow(ForestBuildKit.Slab("Car Ceiling", c, -CarSide - w, CarSide + w, -Car, Car, top, top + 0.15f, m.steel));
        GameObject left = null, right = null;
        for (int side = -1; side <= 1; side += 2)
        {
            ForestBuildKit.Slab("Car Wall", c, side * CarSide, side * (CarSide + w), -Car, Car, 0f, top, m.steel);
            ForestBuildKit.Slab("Handrail", c, side * (CarSide - 0.08f), side * CarSide, -1.3f, 1.3f, 0.95f, 1f, m.gold, false);
            float a = side * inner, b = side * Car;
            ForestBuildKit.Slab("Car Front (left)", c, -CarSide, -Door, Mathf.Min(a, b), Mathf.Max(a, b), 0f, top, m.steel);
            ForestBuildKit.Slab("Car Front (right)", c, Door, CarSide, Mathf.Min(a, b), Mathf.Max(a, b), 0f, top, m.steel);
            ForestBuildKit.Slab("Car Front (top)", c, -Door, Door, Mathf.Min(a, b), Mathf.Max(a, b), DoorTop, top, m.steel);
            // Doors just inside the front: they slide in front of its sides.
            float d0 = side * (inner - 0.11f), d1 = side * (inner - 0.03f);
            GameObject l = ForestBuildKit.Slab("Door (left)", c, -Door, -0.01f, Mathf.Min(d0, d1), Mathf.Max(d0, d1), 0.01f, DoorTop + 0.02f, m.door);
            GameObject r = ForestBuildKit.Slab("Door (right)", c, 0.01f, Door, Mathf.Min(d0, d1), Mathf.Max(d0, d1), 0.01f, DoorTop + 0.02f, m.door);
            if (side > 0) { left = l; right = r; }
        }

        // Storey signs inside over both doorways and outside over the open one: 1 to 5 dots, then the treasure's mark.
        var signs = new GameObject[LedFloor.HallCount + 1];
        for (int k = 0; k < signs.Length; k++)
        {
            signs[k] = ForestBuildKit.New("Storey Sign " + (k + 1), c);
            for (int side = 0; side < 3; side++)
            {
                Transform face = ForestBuildKit.New(side == 2 ? "Outside" : "Inside", signs[k].transform).transform;
                face.localPosition = side == 0 ? new Vector3(0f, 2.65f, inner - 0.02f) : side == 1 ? new Vector3(0f, 2.65f, -inner + 0.02f)
                    : new Vector3(0f, 2.95f, Car + Wall + 0.03f);
                face.localRotation = Quaternion.Euler(0f, side == 0 ? 180f : 0f, 0f);
                CityBuildKit.NoShadow(ForestBuildKit.Box("Sign Plate", face, Vector3.zero, new Vector3(1.3f, 0.32f, 0.02f), m.panel, false));
                if (k < LedFloor.HallCount)
                    for (int d = 0; d <= k; d++)
                        CityBuildKit.NoShadow(ForestBuildKit.Primitive(PrimitiveType.Sphere, "Dot", face,
                            new Vector3((d - k * 0.5f) * 0.22f, 0f, 0.02f), new Vector3(0.15f, 0.15f, 0.03f), Quaternion.identity, m.gold));
                else
                    CityBuildKit.Symbol(face, "Gem", new Vector3(0f, 0f, -0.04f), Quaternion.identity, 0.28f, m.panel, m.gold, false);
            }
            signs[k].SetActive(k == 0);
        }

        Transform inside = ForestBuildKit.New("Inside", c).transform;
        CityBuildKit.Point(c, new Vector3(0f, 2.5f, 0f), new Color(1f, 0.95f, 0.85f), 5f, 1.5f);
        CityElevatorCar car = Undo.AddComponent<CityElevatorCar>(c.gameObject);
        var so = new SerializedObject(car);
        so.FindProperty("doorLeft").objectReferenceValue = left.transform;
        so.FindProperty("doorRight").objectReferenceValue = right.transform;
        so.FindProperty("doorTravel").floatValue = Door - 0.02f;
        CityBuildKit.SetArray(so.FindProperty("floorSigns"), signs);
        so.FindProperty("inside").objectReferenceValue = inside;
        so.ApplyModifiedPropertiesWithoutUndo();
        return car;
    }

    // Full-bright colour, not dimmed by the room's light. An asset, so the build keeps the shader.
    private static Material Unlit(string name, Color color)
    {
        Material material = CityBuildKit.Mat(name, color);
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (material != null && shader != null && material.shader != shader)
        {
            material.shader = shader;
            material.SetColor("_BaseColor", color);
            EditorUtility.SetDirty(material);
        }
        return material;
    }
}
