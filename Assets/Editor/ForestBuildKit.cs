using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Shared pieces for the builders of the forest games after the rapids
// (VineCanyonBuilder, RuinAqueductBuilder, RuinVaultBuilder):
//   · kit / box / text helpers (all with Undo under UndoName),
//   · the jungle ruin "shell" - courtyard, four walled terraces with sinking gates, the great
//     stone door and the water wheels - built the same in the vine canyon (seen from the last
//     landing, everything still) and in the water channel game (where it is played), so the end
//     of one game is the start of the next,
//   · the four water puzzles (Sections), checked by a solver when they were made: the start
//     state is not solved, the stored solution powers every wheel.
public static class ForestBuildKit
{
    public const string NatureFolder = "Assets/Prefabs/nature";
    public const string WatercraftFolder = "Assets/Prefabs/watercraft";
    public const string PlatformerFolder = "Assets/Prefabs/3D_Back/New Folder";
    public const string GraveyardFolder = "Assets/Prefabs/graveyard";
    // Dynamic Korean TMP font (menu NaWaBa/한글 폰트 설정). World text uses it when it exists.
    public const string KoreanFontPath = "Assets/Fonts/NotoSansKR-Bold SDF (KR).asset";
    public const int GroundLayer = 6;
    public const int IgnoreRaycast = 2;

    public static string UndoName = "Build Forest";
    public static System.Random Random = new System.Random(11);

    // ---------- materials ----------

    public sealed class Mats
    {
        public Material stone, stoneDark, moss, sand, wood, gold, plate, vine, water, lamp, rock, leaf;

        public static Mats Load()
        {
            var m = new Mats
            {
                stone = ClimbCourseBuilder.MaterialAsset("RuinStone", new Color(0.62f, 0.6f, 0.52f)),
                stoneDark = ClimbCourseBuilder.MaterialAsset("RuinStoneDark", new Color(0.36f, 0.35f, 0.31f)),
                moss = ClimbCourseBuilder.MaterialAsset("RuinMoss", new Color(0.3f, 0.44f, 0.2f)),
                sand = ClimbCourseBuilder.MaterialAsset("RuinSand", new Color(0.82f, 0.71f, 0.5f)),
                wood = ClimbCourseBuilder.MaterialAsset("RuinWood", new Color(0.45f, 0.3f, 0.16f)),
                gold = ClimbCourseBuilder.MaterialAsset("RuinGold", new Color(1f, 0.8f, 0.25f)),
                plate = ClimbCourseBuilder.MaterialAsset("RuinPlateBlue", new Color(0.3f, 0.55f, 1f)),
                vine = ClimbCourseBuilder.MaterialAsset("JungleVine", new Color(0.32f, 0.42f, 0.16f)),
                water = ClimbCourseBuilder.MaterialAsset("JungleWater", new Color(0.2f, 0.5f, 0.47f)),
                lamp = ClimbCourseBuilder.MaterialAsset("RuinLampOff", new Color(0.2f, 0.2f, 0.22f)),
                rock = ClimbCourseBuilder.MaterialAsset("CanyonRock", new Color(0.45f, 0.4f, 0.33f)),
                leaf = ClimbCourseBuilder.MaterialAsset("JungleLeaf", new Color(0.25f, 0.5f, 0.15f)),
            };
            return m;
        }
    }

    // ---------- scene / object helpers ----------

    public static GameObject New(string name, Transform parent)
    {
        var go = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(go, UndoName);
        if (parent != null) go.transform.SetParent(parent, false);
        return go;
    }

    public static GameObject FindRoot(Scene scene, string name)
    {
        foreach (GameObject go in scene.GetRootGameObjects())
            if (go.name == name) return go;
        return null;
    }

    // Box from centre / size (local). collider: solid Ground box; otherwise none.
    public static GameObject Box(string name, Transform parent, Vector3 center, Vector3 size, Material material, bool collider = true)
    {
        GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Undo.RegisterCreatedObjectUndo(box, UndoName);
        box.name = name;
        box.transform.SetParent(parent, false);
        box.transform.localPosition = center;
        box.transform.localScale = size;
        box.GetComponent<Renderer>().sharedMaterial = material;
        if (collider) box.layer = GroundLayer;
        else Object.DestroyImmediate(box.GetComponent<Collider>());
        return box;
    }

    // Box between a bottom y and a top y.
    public static GameObject Slab(string name, Transform parent, float x0, float x1, float z0, float z1, float bottom, float top,
        Material material, bool collider = true) =>
        Box(name, parent, new Vector3((x0 + x1) * 0.5f, (bottom + top) * 0.5f, (z0 + z1) * 0.5f),
            new Vector3(Mathf.Abs(x1 - x0), Mathf.Abs(top - bottom), Mathf.Abs(z1 - z0)), material, collider);

    public static GameObject Primitive(PrimitiveType type, string name, Transform parent, Vector3 position, Vector3 scale,
        Quaternion rotation, Material material)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        Undo.RegisterCreatedObjectUndo(go, UndoName);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        go.transform.localRotation = rotation;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = material;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        return go;
    }

    public static BoxCollider Trigger(string name, Transform parent, Vector3 center, Vector3 size, out GameObject go)
    {
        go = New(name, parent);
        go.layer = IgnoreRaycast;
        go.transform.localPosition = center;
        var box = go.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = size;
        return box;
    }

    private static TMP_FontAsset korean;
    private static bool koreanLooked;

    public static TMP_FontAsset KoreanFont
    {
        get
        {
            if (!koreanLooked || korean == null)
            {
                koreanLooked = true;
                korean = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(KoreanFontPath);
                if (korean == null) Debug.LogWarning("[Forest] " + KoreanFontPath + " not found: world text uses the TMP default font.");
            }
            return korean;
        }
    }

    // World-space text (TextMeshPro, the Korean font when there is one). Readable from the local -Z side.
    public static TextMeshPro Text(string name, Transform parent, string text, Vector3 position, float yaw, float size,
        Color color, float width = 4f, float height = 1.2f)
    {
        var go = New(name, parent);
        go.transform.localPosition = position;
        go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        var tmp = go.AddComponent<TextMeshPro>();
        if (KoreanFont != null) tmp.font = KoreanFont;
        tmp.text = text;
        tmp.fontSize = size;
        tmp.color = color;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.rectTransform.sizeDelta = new Vector2(width, height);
        return tmp;
    }

    public static void Lamp(Transform parent, Vector3 at, Color color, float range, float intensity)
    {
        var go = New("Lamp", parent);
        go.transform.localPosition = at;
        Light light = go.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = color;
        light.range = range;
        light.intensity = intensity;
        light.shadows = LightShadows.None;
    }

    // ---------- kit prefabs ----------

    private static readonly Dictionary<string, GameObject> cache = new Dictionary<string, GameObject>();
    private static readonly Dictionary<GameObject, Bounds> boundsCache = new Dictionary<GameObject, Bounds>();

    public static void ClearCaches()
    {
        koreanLooked = false;
        cache.Clear();
        boundsCache.Clear();
    }

    public static GameObject Kit(string folder, string exactName)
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
        if (found == null) Debug.LogWarning("[Forest] prefab not found: " + key);
        cache[key] = found;
        return found;
    }

    public static Bounds Measure(GameObject prefab)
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

    // Kit model with its meshes' bottom-centre at "bottom" (local to parent).
    public static GameObject Place(Transform parent, GameObject prefab, Vector3 bottom, float yaw, float scale)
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

    // Kit model scaled to a height (random yaw when yaw is NaN). Decoration: no collider.
    public static GameObject Scaled(Transform parent, string folder, string name, Vector3 bottom, float height, float yaw = float.NaN)
    {
        GameObject prefab = Kit(folder, name);
        if (prefab == null) return null;
        Bounds b = Measure(prefab);
        if (float.IsNaN(yaw)) yaw = (float)Random.NextDouble() * 360f;
        return Place(parent, prefab, bottom, yaw, height / Mathf.Max(0.01f, b.size.y));
    }

    public static GameObject Nature(Transform parent, string name, Vector3 bottom, float height, float yaw = float.NaN) =>
        Scaled(parent, NatureFolder, name, bottom, height, yaw);

    public static float R(float a, float b) => a + (float)Random.NextDouble() * (b - a);

    // ---------- the ruin shell ----------

    // Local space of the shell: origin = the courtyard entrance (where the vine canyon ends and
    // the water game starts), +Z = into the ruin. Terraces 1..4 (one water puzzle each) are
    // separated by low cross walls with sinking gates; the great stone door closes the last one.
    public const float ShellHalfWidth = 12f;
    public static readonly float[] TerraceEnd = { 22f, 42f, 62f, 86f };  // z of gate 1, 2, 3, great door
    public static readonly float[] SectionZ = { 11f, 32f, 52f, 73.5f };
    public const float GreatDoorZ = 86f;
    public const float GreatDoorWidth = 6f, GreatDoorHeight = 7f;
    public const float Cell = 2.4f;

    public sealed class Shell
    {
        public Transform root;
        public RuinDoor[] gates = new RuinDoor[3];
        public RuinDoor greatDoor;
        public Transform greatDoorCenter;
        public AqueductWheel[][] wheels = new AqueductWheel[4][];
        public GameObject[] springs = new GameObject[4];   // water pouring into each puzzle
    }

    public static Shell BuildShell(Transform parent, Vector3 origin, Mats m, bool waterRuns)
    {
        var shell = new Shell();
        GameObject root = New("Ruin", parent);
        root.transform.localPosition = origin;
        shell.root = root.transform;
        Transform t = root.transform;
        Transform deco = New("Decoration", t).transform;
        float w = ShellHalfWidth;

        // Floor, outer walls (open at the courtyard entrance), steps up to it.
        Slab("Ruin Floor", t, -w, w, -1f, GreatDoorZ + 8f, -1f, 0f, m.stone);
        Slab("Wall Left", t, -w - 1f, -w, -1f, GreatDoorZ + 8f, 0f, 3.6f, m.stoneDark);
        Slab("Wall Right", t, w, w + 1f, -1f, GreatDoorZ + 8f, 0f, 3.6f, m.stoneDark);
        Slab("Entrance Wall L", t, -w, -3.5f, -1f, 0f, 0f, 2.4f, m.stoneDark);
        Slab("Entrance Wall R", t, 3.5f, w, -1f, 0f, 0f, 2.4f, m.stoneDark);
        foreach (float x in new[] { -3.5f, 3.5f })
        {
            Box("Entrance Pillar", t, new Vector3(x, 1.9f, -0.5f), new Vector3(1.2f, 3.8f, 1.2f), m.stone);
            Nature(deco, "statue_head", new Vector3(x, 3.8f, -0.5f), 1.4f, 180f);
        }

        // Cross walls with gates.
        for (int i = 0; i < 3; i++)
        {
            float z = TerraceEnd[i];
            Slab($"Cross Wall {i + 1} L", t, -w, -2.2f, z - 0.5f, z + 0.5f, 0f, 3f, m.stoneDark);
            Slab($"Cross Wall {i + 1} R", t, 2.2f, w, z - 0.5f, z + 0.5f, 0f, 3f, m.stoneDark);
            Box($"Gate {i + 1} Lintel", t, new Vector3(0f, 3.3f, z), new Vector3(5.6f, 0.6f, 1.2f), m.stone);
            GameObject gate = Box($"Gate {i + 1}", t, new Vector3(0f, 1.5f, z), new Vector3(4.4f, 3f, 0.6f), m.sand);
            Box("Mark", gate.transform, new Vector3(0f, 0.15f, -0.55f), new Vector3(0.3f, 0.3f, 0.1f), m.plate, false);
            RuinDoor door = gate.AddComponent<RuinDoor>();
            door.Configure(3.2f, 1.6f, false);
            shell.gates[i] = door;
        }

        // The great stone door between two tall pillars.
        float dz = GreatDoorZ, hw = GreatDoorWidth * 0.5f;
        Slab("Back Wall L", t, -w, -hw - 1.2f, dz - 0.6f, dz + 0.6f, 0f, 5f, m.stoneDark);
        Slab("Back Wall R", t, hw + 1.2f, w, dz - 0.6f, dz + 0.6f, 0f, 5f, m.stoneDark);
        foreach (float x in new[] { -hw - 0.6f, hw + 0.6f })
        {
            // 2 cm under the lintel's top (the same top plane flickers).
            Box("Great Pillar", t, new Vector3(x, (GreatDoorHeight + 1.48f) * 0.5f, dz), new Vector3(1.3f, GreatDoorHeight + 1.48f, 1.6f), m.stone);
            Nature(deco, "statue_obelisk", new Vector3(x, GreatDoorHeight + 1.5f, dz), 2.2f, 0f);
        }
        Box("Great Lintel", t, new Vector3(0f, GreatDoorHeight + 0.75f, dz), new Vector3(GreatDoorWidth + 2.6f, 1.5f, 1.8f), m.stone);
        Nature(deco, "statue_head", new Vector3(0f, GreatDoorHeight + 1.5f, dz - 0.2f), 2.2f, 180f);
        GameObject slab = Box("Great Door", t, new Vector3(0f, GreatDoorHeight * 0.5f, dz), new Vector3(GreatDoorWidth, GreatDoorHeight, 0.9f), m.sand);
        Box("Seal Ring", slab.transform, new Vector3(0f, 0.08f, -0.56f), new Vector3(0.35f, 0.25f, 0.1f), m.gold, false);
        shell.greatDoor = slab.AddComponent<RuinDoor>();
        shell.greatDoor.Configure(GreatDoorHeight + 0.2f, 3f, false);
        var center = New("Great Door Center", t);
        center.transform.localPosition = new Vector3(0f, GreatDoorHeight * 0.5f, dz);
        shell.greatDoorCenter = center.transform;
        // The temple behind it (the vault starts there).
        BuildTemplePassage(t, m);

        // Wheels and springs at the positions of the water puzzles.
        for (int s = 0; s < Sections.Length; s++)
        {
            SectionSpec spec = Sections[s];
            Vector3 gridCenter = new Vector3(0f, 0f, SectionZ[s]);
            shell.wheels[s] = new AqueductWheel[spec.wheels.Length];
            for (int k = 0; k < spec.wheels.Length; k++)
            {
                var (cell, side) = spec.wheels[k];
                Vector3 edge = gridCenter + CellCenter(spec, cell) + SideDir(side) * (Cell * 0.5f + 1.1f);
                shell.wheels[s][k] = BuildWheel(t, $"Water Wheel {s + 1}{(spec.wheels.Length > 1 ? "-" + (k + 1) : "")}", edge, side, cell, m, waterRuns);
            }
            Vector3 springAt = gridCenter + CellCenter(spec, spec.source) + SideDir(spec.sourceSide) * (Cell * 0.5f + 0.5f);
            shell.springs[s] = BuildSpring(t, $"Spring {s + 1}", springAt, spec.sourceSide, m, waterRuns);
        }

        // Moss, columns, plants.
        for (int i = 0; i < 4; i++)
        {
            float z0 = i == 0 ? 2f : TerraceEnd[i - 1] + 2f, z1 = TerraceEnd[i] - 2f;
            foreach (float side in new[] { -1f, 1f })
            {
                Nature(deco, Random.NextDouble() < 0.5 ? "statue_column" : "statue_columnDamaged", new Vector3(side * (w - 1.2f), 0f, z0 + 1f), 3.2f, 0f);
                Nature(deco, "plant_bushLarge", new Vector3(side * (w - 1.4f), 0f, (z0 + z1) * 0.5f), 1.2f);
                Nature(deco, "hanging_moss", new Vector3(side * (w + 0.2f), 1.2f, R(z0, z1)), 2.2f, side < 0 ? 90f : -90f);
                Nature(deco, "grass_large", new Vector3(side * (w - 2.5f), 0f, z1 - 1f), 0.6f);
            }
        }
        foreach (float side in new[] { -1f, 1f })
            for (float z = 4f; z < GreatDoorZ; z += R(9f, 14f))
                Nature(deco, Random.NextDouble() < 0.5 ? "tree_palmTall" : "tree_palmDetailedTall", new Vector3(side * (w + R(3f, 7f)), 0f, z), R(9f, 13f));
        Slab("Outer Ground", t, -w - 12f, w + 12f, -1f, GreatDoorZ + 10f, -1.2f, -0.05f, m.moss, false);
        return shell;
    }

    // ---------- the temple passage behind the great door ----------

    public const string TemplePassageName = "Temple Passage";
    public const float TemplePassageLength = 24f;

    // A roofed hall into the temple (user request 2026-11-30: the open door showed a wall 8 m in,
    // it has to feel like going into the temple): the door's width and height, 24 m deep, half
    // pillars and ceiling beams every 5 m, torches that grow dimmer further in, and at the end an
    // inner doorway into darkness (the vault). Under "Temple Passage" in the shell's root.
    public static Transform BuildTemplePassage(Transform shellRoot, Mats m)
    {
        Transform t = New(TemplePassageName, shellRoot).transform;
        Transform deco = New("Decoration", t).transform;
        float dz = GreatDoorZ, hw = GreatDoorWidth * 0.5f, h = GreatDoorHeight, end = dz + TemplePassageLength;
        Material shadow = ClimbCourseBuilder.MaterialAsset("RuinShadow", new Color(0.03f, 0.03f, 0.035f));

        Slab("Passage Floor", t, -hw, hw, dz, end, -1f, 0.012f, m.stoneDark);   // 1.2 cm above the ruin floor (no flicker)
        Slab("Passage Wall L", t, -hw - 1f, -hw, dz + 0.6f, end, 0f, h, m.stoneDark);
        Slab("Passage Wall R", t, hw, hw + 1f, dz + 0.6f, end, 0f, h, m.stoneDark);
        // The roof meets the great lintel's underside (y = door height) right behind it.
        Slab("Passage Ceiling", t, -hw - 1f, hw + 1f, dz + 0.9f, end + 1f, h, h + 0.8f, m.stoneDark, false);

        for (int i = 1; i <= 4; i++)
        {
            float z = dz + i * 5f;
            foreach (float side in new[] { -1f, 1f })
            {
                Box("Half Pillar", t, new Vector3(side * (hw - 0.2f), h * 0.5f, z), new Vector3(0.42f, h - 0.02f, 0.9f), m.stone, false);
                if (i <= 3)
                {
                    // Torch: a bracket and a warm light, dimmer further in.
                    Box("Torch", deco, new Vector3(side * (hw - 0.55f), 2.5f, z - 2.5f), new Vector3(0.22f, 0.5f, 0.22f), m.wood, false);
                    Box("Flame", deco, new Vector3(side * (hw - 0.55f), 2.85f, z - 2.5f), new Vector3(0.18f, 0.22f, 0.18f), m.gold, false);
                    Lamp(deco, new Vector3(side * (hw - 0.9f), 3f, z - 2.5f), new Color(1f, 0.62f, 0.3f), 7f, 1.7f - i * 0.35f);
                }
            }
            Box("Ceiling Beam", t, new Vector3(0f, h - 0.25f, z), new Vector3(GreatDoorWidth - 0.04f, 0.5f, 0.7f), m.stone, false);
        }
        Nature(deco, "hanging_moss", new Vector3(-hw + 0.1f, 3.2f, dz + 2.2f), 2.4f, 90f);
        Nature(deco, "hanging_moss", new Vector3(hw - 0.1f, 3f, dz + 6.5f), 2f, -90f);

        // The inner doorway at the end: frame, lintel with a head, and darkness behind.
        const float doorHalf = 1.4f, doorHeight = 4.2f;
        Slab("Passage End L", t, -hw, -doorHalf, end, end + 1f, 0f, h, m.stoneDark);
        Slab("Passage End R", t, doorHalf, hw, end, end + 1f, 0f, h, m.stoneDark);
        Slab("Passage End Top", t, -doorHalf, doorHalf, end, end + 1f, doorHeight, h, m.stoneDark);
        foreach (float side in new[] { -1f, 1f })
            Box("Inner Door Pillar", t, new Vector3(side * (doorHalf + 0.3f), doorHeight * 0.5f, end - 0.25f), new Vector3(0.6f, doorHeight, 0.5f), m.stone, false);
        Box("Inner Door Lintel", t, new Vector3(0f, doorHeight + 0.3f, end - 0.25f), new Vector3(doorHalf * 2f + 1.2f, 0.6f, 0.5f), m.stone, false);
        Nature(deco, "statue_head", new Vector3(0f, doorHeight + 0.6f, end - 0.3f), 1.1f, 180f);
        // Darkness: a short dark recess behind the doorway (nothing lights it).
        Slab("Inner Dark Floor", t, -doorHalf, doorHalf, end, end + 4f, -1f, 0.012f, shadow);
        Slab("Inner Dark Wall L", t, -doorHalf - 0.5f, -doorHalf, end + 1f, end + 4f, 0f, doorHeight, shadow);
        Slab("Inner Dark Wall R", t, doorHalf, doorHalf + 0.5f, end + 1f, end + 4f, 0f, doorHeight, shadow);
        Slab("Inner Dark Top", t, -doorHalf - 0.5f, doorHalf + 0.5f, end + 1f, end + 4f, doorHeight, doorHeight + 0.5f, shadow, false);
        Slab("Inner Dark Back", t, -doorHalf, doorHalf, end + 4f, end + 4.5f, 0f, doorHeight, shadow);
        return t;
    }

    public static AqueductWheel BuildWheel(Transform parent, string name, Vector3 at, int side, Vector2Int cell, Mats m, bool water)
    {
        var holder = New(name, parent);
        holder.transform.localPosition = at;
        holder.transform.localRotation = Quaternion.Euler(0f, side * 90f, 0f);   // flow along local +Z, axle along local X
        Box("Trench", holder.transform, new Vector3(0f, 0.02f, 0f), new Vector3(1.4f, 0.04f, 2.2f), m.stoneDark, false);
        foreach (float x in new[] { -0.75f, 0.75f })
            Box("Post", holder.transform, new Vector3(x, 0.8f, 0f), new Vector3(0.25f, 1.6f, 0.4f), m.wood);
        var wheel = New("Wheel", holder.transform);
        wheel.transform.localPosition = new Vector3(0f, 1.35f, 0f);
        Primitive(PrimitiveType.Cylinder, "Hub", wheel.transform, Vector3.zero, new Vector3(0.5f, 0.65f, 0.5f), Quaternion.Euler(0f, 0f, 90f), m.wood);
        for (int i = 0; i < 8; i++)
        {
            Quaternion r = Quaternion.Euler(i * 45f, 0f, 0f);
            Primitive(PrimitiveType.Cube, "Paddle", wheel.transform, r * new Vector3(0f, 0.75f, 0f), new Vector3(1.1f, 1.0f, 0.12f), r, m.wood);
        }
        GameObject stream = Box("Stream", holder.transform, new Vector3(0f, 1.6f, -0.9f), new Vector3(0.5f, 0.8f, 0.3f), m.water, false);
        stream.SetActive(false);
        var c = holder.AddComponent<AqueductWheel>();
        c.Configure(cell, side, wheel.transform, stream);
        // A solid block so nobody walks through the wheel.
        var solid = New("Wheel Collider", holder.transform);
        solid.layer = GroundLayer;
        var box = solid.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, 1.3f, 0f);
        box.size = new Vector3(1.8f, 2.6f, 2.2f);
        return c;
    }

    private static GameObject BuildSpring(Transform parent, string name, Vector3 at, int side, Mats m, bool water)
    {
        // A stone spout facing into the grid; water pours from it when the ruin's water runs.
        var holder = New(name, parent);
        holder.transform.localPosition = at;
        holder.transform.localRotation = Quaternion.Euler(0f, (side + 2) * 90f, 0f);  // faces into the cell
        Box("Spout", holder.transform, new Vector3(0f, 0.6f, -0.2f), new Vector3(1f, 1.2f, 0.6f), m.stone);
        Nature(holder.transform, "statue_head", new Vector3(0f, 1.2f, -0.2f), 0.8f, 0f);
        GameObject pour = Box("Pour", holder.transform, new Vector3(0f, 0.45f, 0.25f), new Vector3(0.35f, 0.5f, 0.35f), m.water, false);
        pour.SetActive(water);
        return holder;
    }

    // ---------- water puzzles ----------

    public const int I = 5, L = 3, T = 14, X = 15;   // openings: 1 N, 2 E, 4 S, 8 W

    public struct PieceSpec
    {
        public int x, z, mask, start, solved;
        public bool rotatable;
        public PieceSpec(int x, int z, int mask, int start, int solved, bool rotatable)
        { this.x = x; this.z = z; this.mask = mask; this.start = start; this.solved = solved; this.rotatable = rotatable; }
    }

    public struct SectionSpec
    {
        public string label;
        public int rank, columns, rows, sourceSide;
        public Vector2Int source;
        public (Vector2Int cell, int side)[] wheels;
        public PieceSpec[] pieces;
    }

    private static PieceSpec P(int x, int z, int mask, int start, int solved, bool rot = true) => new PieceSpec(x, z, mask, start, solved, rot);

    // rank: order of the sections (all are played since 2026-11-30; difficulty = AqueductGrid.StartPartWay).
    public static readonly SectionSpec[] Sections =
    {
        new SectionSpec { label = "첫 물레", rank = 0, columns = 3, rows = 3, source = new Vector2Int(0, 0), sourceSide = 3,
            wheels = new[] { (new Vector2Int(1, 2), 0) },
            pieces = new[] { P(0, 0, I, 1, 1, false), P(1, 0, L, 1, 3), P(1, 1, I, 1, 0), P(1, 2, I, 1, 0), P(2, 1, L, 2, 2),
                P(0, 2, L, 1, 1, false), P(2, 0, I, 0, 0) } },
        new SectionSpec { label = "굽은 물길", rank = 1, columns = 4, rows = 4, source = new Vector2Int(0, 0), sourceSide = 3,
            wheels = new[] { (new Vector2Int(3, 3), 0) },
            pieces = new[] { P(0, 0, I, 1, 1, false), P(1, 0, L, 1, 3), P(1, 1, L, 0, 1), P(2, 1, I, 0, 1), P(3, 1, L, 2, 3),
                P(3, 2, I, 1, 0), P(3, 3, I, 1, 0), P(0, 1, L, 2, 2), P(2, 0, I, 1, 1), P(2, 2, T, 1, 1), P(1, 2, L, 2, 2, false),
                P(0, 3, I, 0, 0, false), P(2, 3, L, 3, 3) } },
        new SectionSpec { label = "십자 수로", rank = 2, columns = 4, rows = 4, source = new Vector2Int(0, 0), sourceSide = 2,
            wheels = new[] { (new Vector2Int(3, 3), 1) },
            pieces = new[] { P(0, 0, I, 1, 0), P(0, 1, L, 3, 1), P(1, 1, X, 0, 0, false), P(2, 1, L, 0, 3), P(2, 2, I, 1, 0),
                P(2, 3, L, 2, 1), P(3, 3, I, 0, 1), P(1, 0, T, 0, 0), P(1, 2, L, 1, 1, false), P(3, 1, L, 1, 1),
                P(3, 0, I, 0, 0, false), P(0, 3, L, 0, 0), P(1, 3, I, 0, 0) } },
        new SectionSpec { label = "두 물레", rank = 0, columns = 5, rows = 5, source = new Vector2Int(2, 0), sourceSide = 2,
            wheels = new[] { (new Vector2Int(0, 4), 3), (new Vector2Int(4, 4), 1) },
            pieces = new[] { P(2, 0, I, 0, 0, false), P(2, 1, I, 1, 0), P(2, 2, T, 2, 0), P(1, 2, L, 2, 0), P(1, 3, I, 1, 0),
                P(1, 4, L, 0, 2), P(0, 4, I, 0, 1), P(3, 2, L, 1, 3), P(3, 3, I, 0, 0, false), P(3, 4, L, 3, 1), P(4, 4, I, 0, 1),
                P(0, 0, L, 0, 0), P(4, 0, L, 1, 1), P(0, 2, I, 0, 0), P(4, 2, T, 1, 1), P(2, 3, X, 0, 0, false), P(2, 4, I, 1, 1),
                P(0, 1, L, 0, 0, false), P(4, 1, I, 0, 0) } },
    };

    public static Vector3 CellCenter(SectionSpec spec, Vector2Int c) =>
        new Vector3((c.x - (spec.columns - 1) * 0.5f) * Cell, 0f, (c.y - (spec.rows - 1) * 0.5f) * Cell);

    public static Vector3 SideDir(int side) =>
        side == 0 ? Vector3.forward : side == 1 ? Vector3.right : side == 2 ? Vector3.back : Vector3.left;

    // ---------- lighting ----------

    // Warm light through a humid green haze (as the rapids); the sky clears to the haze colour.
    public static void ApplyJungleLook(float fogDensity)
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
        RenderSettings.fogDensity = fogDensity;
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

    // ---------- common builder frame ----------

    // Scene open/copy + register + confirm + undo group. Returns the actor, or null to stop.
    public static ClimbActorController Begin<T>(string scenePath, string[] sources, string title, int region, string dialogTitle,
        string rootName, string[] removeOnCopy, out GameObject oldRoot) where T : MonoBehaviour, IStageFlow
    {
        oldRoot = null;
        if (EditorApplication.isPlaying) return null;
        if (!StageSceneSetup.OpenOrCopy(scenePath, sources, dialogTitle, scene =>
            {
                StageSceneSetup.ReplaceController<T>(scene);
                StageSceneSetup.RemoveRoots(scene, removeOnCopy);
            })) return null;
        StageSceneSetup.Register(scenePath, title, region);
        Scene active = EditorSceneManager.GetActiveScene();
        ClimbActorController actor = Object.FindFirstObjectByType<ClimbActorController>();
        if (Object.FindFirstObjectByType<T>() == null || actor == null)
        {
            EditorUtility.DisplayDialog("NaWaBa", $"{scenePath} 씬에 {typeof(T).Name}와 플레이어가 필요합니다.", "OK");
            return null;
        }
        if (Kit(NatureFolder, "statue_head") == null)
        {
            EditorUtility.DisplayDialog("NaWaBa", NatureFolder + " 에서 nature 프리팹을 찾지 못했습니다.", "OK");
            return null;
        }
        oldRoot = FindRoot(active, rootName);
        if (oldRoot != null && !EditorUtility.DisplayDialog(dialogTitle,
                "이미 만들어진 맵이 있습니다. 다시 만들면 \"" + rootName + "\" 안에서 직접 수정한 내용이 사라집니다.\n" +
                "(Ctrl+Z로 되돌릴 수 있음)", "다시 만들기", "취소"))
            return null;
        UndoName = "Build " + rootName;
        Undo.IncrementCurrentGroup();
        undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName(UndoName);
        if (oldRoot != null) Undo.DestroyObjectImmediate(oldRoot);
        ClearCaches();
        Random = new System.Random(11);
        return actor;
    }

    public static readonly string[] CopiedCourses =
    {
        "GatePuzzle (built)", "Graveyard (built)", "Night Lights (built)", "Crypt (built)", "MirrorCave (built)",
        "River (built)", "VineCanyon (built)", "RuinAqueduct (built)", "RuinVault (built)", ClimbCourseBuilder.SharedCastleName,
    };

    public static void SetRef(Object target, string field, Object value)
    {
        var so = new SerializedObject(target);
        SerializedProperty p = so.FindProperty(field);
        if (p == null) { Debug.LogWarning($"[Forest] {target.GetType().Name}.{field} not found"); return; }
        p.objectReferenceValue = value;
        so.ApplyModifiedProperties();
    }

    private static int undoGroup;

    public static void Finish(GameObject root, string message, string dialogTitle)
    {
        Undo.CollapseUndoOperations(undoGroup);
        Scene scene = EditorSceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Selection.activeGameObject = root;
        Debug.Log($"[Forest] {root.name} built. Scene saved.");
        EditorUtility.DisplayDialog(dialogTitle, message, "OK");
    }
}
