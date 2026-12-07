using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Menu: NaWaBa > 숲 보물방 만들기 (Stage_Vault)
// Region 3 (숲, code region 2), game 4 - the region's last. First run copies Stage_Aqueduct
// (or an earlier forest / stage scene) to Stage_Vault, swaps the controller for
// VaultStageController and registers the scene after the water channels. Every run (re)builds
// "RuinVault (built)" from where the player stands (+Z = deeper in): behind the player the
// opened great door, then a buried temple of four rooms solved from pictures only:
//   1 growth mural   - 4 slabs (buttons turn them) to seed, sprout, small tree, blooming tree;
//                      lever. Water runs along the groove scene by scene, a flower blooms.
//   2 shadow devices - 3 statues (buttons turn them 90°) cast big shadows on the wall; fitting
//                      the carved outline lights the lamp and shows an emblem. Dots 1-3 on each
//                      device; the exit's emblem buttons in dot order (wave, leaf, sun); lever.
//   3 guardians      - reliefs over the bird / snake / monkey statues link them to sun / wave /
//                      leaf; set each statue's tablet drum; lever. The snake statue slides aside:
//                      the last mural (sun, wave, leaf top to bottom, a light falls down it).
//   4 last seal      - bird / monkey / snake buttons in the last mural's order through the links
//                      (bird, snake, monkey), pictures shown on the altar; lever. Roots pull back,
//                      the treasure door sinks: stairs, chest (TreasureChestFx).
// Rooms 2 and 4 (picture order) also get a red clear button with an X sign in front of the picture
// buttons: a full entry takes no more pictures, only X empties it (2026-12-02). Existing scenes:
// menu "NaWaBa/숲 보물방 지우기 버튼 추가 (Stage_Vault)" adds just those buttons.
// Every clue and device is on or in front of its room's back wall, facing the entrance; the
// temple decoration stays on the side walls, in the corners and up at the ceiling, so it never
// hides a puzzle or a clue. Shadow shapes were checked to be all different (3 statues x 4 turns).
public static class RuinVaultBuilder
{
    private const string ScenePath = "Assets/Scenes/Stage3/Stage_Vault.unity";
    private static readonly string[] SourceScenes =
    {
        "Assets/Scenes/Stage3/Stage_Aqueduct.unity", "Assets/Scenes/Stage3/Stage_Vine.unity",
        "Assets/Scenes/Stage3/Stage_River.unity", "Assets/Scenes/Stage1/Stage_Gate.unity",
    };
    private const string StageTitle = "숲 4 · 보물방";
    private const int Region = 2;
    private const string RootName = "RuinVault (built)";
    private const string DialogTitle = "NaWaBa · 숲 보물방";

    private const float W = 9f, WallHeight = 6f, CeilingY = 6f;
    private static readonly float[] RoomStart = { 0f, 20f, 42f, 62f };
    private static readonly float[] BackZ = { 20f, 42f, 62f, 80f };
    private const float DoorX = 6.25f, DoorHalf = 1.5f, DoorHeight = 3.8f;
    private const float Face = 0.4f;   // back wall half thickness: its inner face is at BackZ - Face

    private static ForestBuildKit.Mats m;
    private static Transform deco, lights;
    private static readonly Dictionary<string, Material> iconMats = new Dictionary<string, Material>();
    private static readonly Color Warm = new Color(1f, 0.68f, 0.35f);

    private static int Id(VaultPuzzle.Icon i) => (int)i;

    [MenuItem("NaWaBa/숲 보물방 만들기 (Stage_Vault)")]
    private static void Build()
    {
        ClimbActorController actor = ForestBuildKit.Begin<VaultStageController>(ScenePath, SourceScenes, StageTitle, Region,
            DialogTitle, RootName, ForestBuildKit.CopiedCourses, out _);
        if (actor == null) return;
        VaultStageController stage = Object.FindFirstObjectByType<VaultStageController>();
        if (ForestBuildKit.Kit(ForestBuildKit.PlatformerFolder, "chest") == null)
            Debug.LogWarning("[Vault] chest prefab not found: the treasure has no chest model.");
        m = ForestBuildKit.Mats.Load();
        iconMats.Clear();

        GameObject root = ForestBuildKit.New(RootName, null);
        root.transform.SetPositionAndRotation(actor.transform.position, Quaternion.Euler(0f, actor.transform.eulerAngles.y, 0f));
        Transform t = root.transform;
        deco = ForestBuildKit.New("Decoration", t).transform;
        lights = ForestBuildKit.New("Lights", t).transform;

        BuildOutside(t);
        BuildTemple(t);
        RuinDoor[] doors = new RuinDoor[3];
        for (int i = 0; i < 3; i++) doors[i] = BackWall(t, BackZ[i], DoorX, DoorHalf, DoorHeight, $"Seal Door {i + 1}");
        RuinDoor treasureDoor = BackWall(t, BackZ[3], 0f, 1.75f, 4.4f, "Treasure Door");

        BuildGrowthRoom(t, doors[0]);
        BuildShadowRoom(t, doors[1]);
        BuildGuardianRoom(t, doors[2]);
        BuildLastSeal(t, treasureDoor);
        VaultTreasure treasure = BuildTreasure(t);

        ForestBuildKit.SetRef(stage, "treasureWall", treasureDoor);
        ForestBuildKit.SetRef(stage, "treasure", treasure);
        ForestBuildKit.ApplyJungleLook(0.016f);

        ForestBuildKit.Finish(root,
            "보물방(그림 퍼즐 4개)을 만들고 씬을 저장했습니다.\n" + ScenePath + "\n\n" +
            "1 성장 벽화 → 2 그림자 장치 → 3 수호자 석판 → 4 마지막 봉인 → 보물상자\n" +
            "· 바닥 버튼 = 돌리기/고르기, 손잡이 옆에서 점프 = 확정\n" +
            "· 틀리면 보물방 입구로(문제·정답은 그대로)", DialogTitle);
    }

    // ---------- materials for the pictures ----------

    private static Material IconMat(string name, Color color)
    {
        if (iconMats.TryGetValue(name, out Material mat) && mat != null) return mat;
        mat = ClimbCourseBuilder.MaterialAsset("VaultIcon_" + name, color);
        iconMats[name] = mat;
        return mat;
    }

    private static Material Blue => IconMat("Wave", new Color(0.3f, 0.6f, 0.95f));
    private static Material Green => IconMat("Leaf", new Color(0.3f, 0.68f, 0.25f));
    private static Material Yellow => IconMat("Sun", new Color(1f, 0.8f, 0.2f));
    private static Material Red => IconMat("Bird", new Color(0.85f, 0.32f, 0.25f));
    private static Material Lime => IconMat("Snake", new Color(0.5f, 0.75f, 0.2f));
    private static Material Brown => IconMat("Monkey", new Color(0.6f, 0.4f, 0.2f));
    private static Material Tan => IconMat("Face", new Color(0.88f, 0.72f, 0.5f));
    private static Material Soil => IconMat("Soil", new Color(0.33f, 0.22f, 0.13f));
    private static Material Bark => IconMat("Bark", new Color(0.45f, 0.3f, 0.15f));
    private static Material Pink => IconMat("Flower", new Color(0.95f, 0.5f, 0.72f));
    private static Material Ink => IconMat("Ink", new Color(0.12f, 0.1f, 0.08f));
    private static Material ShadowMat => IconMat("Shadow", new Color(0.05f, 0.05f, 0.06f));
    private static Material OutlineMat => IconMat("Outline", new Color(0.55f, 0.42f, 0.25f));

    // ---------- pictures (relief made of primitives, facing local -Z) ----------

    // A picture centred on "center", "size" metres across, facing the parent's -Z (turned by yaw).
    private static GameObject Icon(Transform parent, VaultPuzzle.Icon kind, Vector3 center, float size, float yaw = 0f, float depth = 0.07f)
    {
        var holder = ForestBuildKit.New("Picture " + kind, parent);
        holder.transform.localPosition = center;
        holder.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        holder.transform.localScale = new Vector3(size, size, 1f);
        Transform h = holder.transform;
        void Part(PrimitiveType type, float x, float y, float sx, float sy, float rotZ, Material mat, float lift = 0f)
        {
            ForestBuildKit.Primitive(type, "Part", h, new Vector3(x, y, -depth * 0.5f - lift), new Vector3(sx, sy, depth),
                Quaternion.Euler(0f, 0f, rotZ), mat);
        }
        switch (kind)
        {
            case VaultPuzzle.Icon.Wave:
                foreach (float row in new[] { 0.17f, -0.17f })
                    for (int i = 0; i < 9; i++)
                        Part(PrimitiveType.Sphere, -0.44f + i * 0.11f, row + 0.09f * Mathf.Sin(i * 1.2f), 0.14f, 0.1f, 0f, Blue);
                break;
            case VaultPuzzle.Icon.Leaf:
                Part(PrimitiveType.Sphere, 0.03f, 0.05f, 0.42f, 0.8f, -35f, Green);
                Part(PrimitiveType.Cube, 0.03f, 0.05f, 0.035f, 0.7f, -35f, Soil, 0.01f);
                Part(PrimitiveType.Cube, -0.24f, -0.36f, 0.04f, 0.22f, -35f, Bark);
                break;
            case VaultPuzzle.Icon.Sun:
                ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Part", h, new Vector3(0f, 0f, -depth * 0.5f), new Vector3(0.5f, depth * 0.5f, 0.5f),
                    Quaternion.Euler(90f, 0f, 0f), Yellow);
                for (int i = 0; i < 8; i++)
                {
                    float a = i * Mathf.PI / 4f;
                    Part(PrimitiveType.Cube, Mathf.Cos(a) * 0.38f, Mathf.Sin(a) * 0.38f, 0.07f, 0.2f, a * Mathf.Rad2Deg - 90f, Yellow);
                }
                break;
            case VaultPuzzle.Icon.Bird:
                Part(PrimitiveType.Sphere, 0f, 0f, 0.46f, 0.24f, 0f, Red);
                Part(PrimitiveType.Sphere, -0.28f, 0.08f, 0.2f, 0.2f, 0f, Red);
                Part(PrimitiveType.Cube, -0.42f, 0.07f, 0.11f, 0.05f, 0f, Yellow);
                Part(PrimitiveType.Cube, 0.02f, 0.2f, 0.36f, 0.08f, 40f, Red);
                Part(PrimitiveType.Cube, 0.3f, 0.03f, 0.2f, 0.07f, 20f, Red);
                Part(PrimitiveType.Sphere, -0.3f, 0.11f, 0.04f, 0.04f, 0f, Ink, 0.01f);
                break;
            case VaultPuzzle.Icon.Snake:
                for (int i = 0; i < 11; i++)
                    Part(PrimitiveType.Sphere, -0.42f + i * 0.08f, 0.2f * Mathf.Sin(i * 0.75f), 0.11f, 0.11f, 0f, Lime);
                Part(PrimitiveType.Sphere, 0.47f, 0.2f * Mathf.Sin(11 * 0.75f), 0.17f, 0.13f, 0f, Lime);
                Part(PrimitiveType.Sphere, 0.5f, 0.2f * Mathf.Sin(11 * 0.75f) + 0.03f, 0.035f, 0.035f, 0f, Ink, 0.01f);
                break;
            case VaultPuzzle.Icon.Monkey:
                Part(PrimitiveType.Sphere, 0f, -0.18f, 0.36f, 0.42f, 0f, Brown);
                Part(PrimitiveType.Sphere, 0f, 0.22f, 0.34f, 0.34f, 0f, Brown);
                foreach (float s in new[] { -1f, 1f })
                    Part(PrimitiveType.Sphere, s * 0.19f, 0.28f, 0.13f, 0.13f, 0f, Brown);
                Part(PrimitiveType.Sphere, 0f, 0.16f, 0.2f, 0.15f, 0f, Tan, 0.01f);
                Part(PrimitiveType.Cube, 0.25f, -0.24f, 0.06f, 0.3f, -40f, Brown);
                Part(PrimitiveType.Cube, 0.34f, -0.04f, 0.06f, 0.2f, 20f, Brown);
                break;
            case VaultPuzzle.Icon.Seed:
                Part(PrimitiveType.Cube, 0f, -0.38f, 0.9f, 0.07f, 0f, Soil);
                Part(PrimitiveType.Sphere, 0f, -0.28f, 0.22f, 0.14f, 0f, Bark);
                break;
            case VaultPuzzle.Icon.Sprout:
                Part(PrimitiveType.Cube, 0f, -0.38f, 0.9f, 0.07f, 0f, Soil);
                Part(PrimitiveType.Cube, 0f, -0.22f, 0.045f, 0.26f, 0f, Green);
                Part(PrimitiveType.Sphere, -0.1f, -0.1f, 0.2f, 0.09f, 30f, Green);
                Part(PrimitiveType.Sphere, 0.1f, -0.08f, 0.2f, 0.09f, -30f, Green);
                break;
            case VaultPuzzle.Icon.Sapling:
                Part(PrimitiveType.Cube, 0f, -0.38f, 0.9f, 0.07f, 0f, Soil);
                Part(PrimitiveType.Cube, 0f, -0.14f, 0.07f, 0.42f, 0f, Bark);
                Part(PrimitiveType.Sphere, 0f, 0.14f, 0.36f, 0.34f, 0f, Green);
                break;
            case VaultPuzzle.Icon.Bloom:
                Part(PrimitiveType.Cube, 0f, -0.38f, 0.9f, 0.07f, 0f, Soil);
                Part(PrimitiveType.Cube, 0f, -0.12f, 0.09f, 0.45f, 0f, Bark);
                Part(PrimitiveType.Sphere, 0f, 0.18f, 0.66f, 0.52f, 0f, Green);
                foreach (Vector2 f in new[] { new Vector2(-0.2f, 0.28f), new Vector2(0.05f, 0.38f), new Vector2(0.22f, 0.22f), new Vector2(-0.08f, 0.1f), new Vector2(0.16f, 0.05f) })
                    Part(PrimitiveType.Sphere, f.x, f.y, 0.11f, 0.11f, 0f, Pink, 0.02f);
                break;
        }
        return holder;
    }

    // ---------- outside: the opened great door ----------

    private static void BuildOutside(Transform t)
    {
        float hw = ForestBuildKit.GreatDoorWidth * 0.5f, h = ForestBuildKit.GreatDoorHeight;
        foreach (float x in new[] { -hw - 0.6f, hw + 0.6f })
            ForestBuildKit.Box("Great Pillar", t, new Vector3(x, (h + 1.5f) * 0.5f, -3f), new Vector3(1.3f, h + 1.5f, 1.6f), m.stone);
        ForestBuildKit.Box("Great Lintel", t, new Vector3(0f, h + 0.75f, -3f), new Vector3(ForestBuildKit.GreatDoorWidth + 2.6f, 1.5f, 1.8f), m.stone);
        ForestBuildKit.Nature(deco, "statue_head", new Vector3(0f, h + 1.5f, -3.2f), 2.2f, 180f);
        ForestBuildKit.Box("Sunk Door", t, new Vector3(0f, 0.05f, -3f), new Vector3(ForestBuildKit.GreatDoorWidth, 0.1f, 0.9f), m.sand, false);
        ForestBuildKit.Slab("Terrace Floor", t, -12f, 12f, -16f, -3f, -1f, 0f, m.stone);
        ForestBuildKit.Slab("Terrace Wall L", t, -13f, -12f, -16f, -3f, 0f, 3.6f, m.stoneDark);
        ForestBuildKit.Slab("Terrace Wall R", t, 12f, 13f, -16f, -3f, 0f, 3.6f, m.stoneDark);
        ForestBuildKit.Slab("Terrace Wall Back", t, -12f, 12f, -17f, -16f, 0f, 3f, m.stoneDark);
        ForestBuildKit.Slab("Front Wall L", t, -12f, -hw - 1.2f, -3.6f, -2.4f, 0f, 8f, m.stoneDark);
        ForestBuildKit.Slab("Front Wall R", t, hw + 1.2f, 12f, -3.6f, -2.4f, 0f, 8f, m.stoneDark);
        foreach (float side in new[] { -1f, 1f })
        {
            AqueductWheel wheel = ForestBuildKit.BuildWheel(t, side < 0 ? "Water Wheel L" : "Water Wheel R",
                new Vector3(side * 7.1f, 0f, -10f), side < 0 ? 3 : 1, Vector2Int.zero, m, true);
            wheel.SetStartPowered(true);
            ForestBuildKit.Nature(deco, "tree_palmTall", new Vector3(side * 15f, 0f, -10f), 11f);
        }
    }

    // ---------- the temple: floor, side walls, ceiling, decoration (never on the back walls) ----------

    private static void BuildTemple(Transform t)
    {
        float end = BackZ[3] + 0.5f;
        ForestBuildKit.Slab("Temple Floor", t, -W, W, -2.4f, end, -1f, 0f, m.stoneDark);
        ForestBuildKit.Slab("Temple Wall L", t, -W - 1f, -W, -2.4f, end, 0f, WallHeight, m.stoneDark);
        ForestBuildKit.Slab("Temple Wall R", t, W, W + 1f, -2.4f, end, 0f, WallHeight, m.stoneDark);
        ForestBuildKit.Slab("Entrance Wall L", t, -W, -3f, -2.4f, -1.6f, 0f, WallHeight, m.stoneDark);
        ForestBuildKit.Slab("Entrance Wall R", t, 3f, W, -2.4f, -1.6f, 0f, WallHeight, m.stoneDark);
        ForestBuildKit.Slab("Entrance Lintel", t, -3f, 3f, -2.4f, -1.6f, 4.6f, WallHeight, m.stone);

        foreach (float side in new[] { -1f, 1f })
        {
            float x = side * (W - 0.08f);
            ForestBuildKit.Box("Plinth", t, new Vector3(x, 0.25f, end * 0.5f - 1f), new Vector3(0.16f, 0.5f, end + 2f), m.stone, false);
            ForestBuildKit.Box("Frieze", t, new Vector3(x, 4.9f, end * 0.5f - 1f), new Vector3(0.18f, 0.4f, end + 2f), m.sand, false);
            for (float z = 1f; z < end; z += 1.6f)
                ForestBuildKit.Box("Frieze Mark", t, new Vector3(side * (W - 0.18f), 4.9f, z), new Vector3(0.06f, 0.2f, 0.5f), m.gold, false);
        }

        for (int r = 0; r < 4; r++)
        {
            float z0 = RoomStart[r], z1 = BackZ[r];
            // Flat pillars on the side walls (they stick out only 0.5 m), not in the back 4.5 m
            // where the room's devices are.
            for (float z = z0 + 3f; z < z1 - 4.5f; z += 5f)
                foreach (float side in new[] { -1f, 1f })
                {
                    float x = side * (W - 0.25f);
                    ForestBuildKit.Box("Wall Pillar", t, new Vector3(x, WallHeight * 0.5f, z), new Vector3(0.5f, WallHeight, 0.9f), m.stone);
                    ForestBuildKit.Box("Pillar Cap", t, new Vector3(x, 4.4f, z), new Vector3(0.65f, 0.3f, 1.1f), m.sand, false);
                }
            // Braziers in the front corners, moss and roots on the side walls, rubble by them.
            foreach (float side in new[] { -1f, 1f })
            {
                Brazier(new Vector3(side * (W - 1.1f), 0f, z0 + 1.4f));
                ForestBuildKit.Nature(deco, "hanging_moss", new Vector3(side * (W - 0.1f), 3.6f, z0 + 5.5f), 2.4f, side < 0 ? 90f : -90f);
                Root(new Vector3(side * (W - 0.2f), 0f, z0 + 8f), side);
                ForestBuildKit.Nature(deco, "rock_smallB", new Vector3(side * (W - 0.7f), 0f, z0 + 3.2f), 0.45f);
                ForestBuildKit.Nature(deco, "stone_smallC", new Vector3(side * (W - 0.9f), 0f, z0 + 9.5f), 0.3f);
                ForestBuildKit.Nature(deco, "plant_bushSmall", new Vector3(side * (W - 0.6f), 0f, z0 + 11f), 0.6f);
            }
            // The clue wall is lit from the front.
            ForestBuildKit.Lamp(lights, new Vector3(-1.5f, 4.6f, z1 - 4f), new Color(1f, 0.9f, 0.75f), 13f, 1.4f);
        }

        // Ceiling: beams high up, slabs between them, a collapsed hole near the front of each room
        // (light, a palm and hanging roots at its side-wall edge only).
        for (float z = -2f; z < end; z += 4f)
        {
            float z1 = Mathf.Min(z + 4f, end);
            ForestBuildKit.Box("Beam", t, new Vector3(0f, CeilingY - 0.25f, z), new Vector3(W * 2f, 0.4f, 0.6f), m.wood, false);
            bool hole = false;
            foreach (float r0 in RoomStart) if (r0 + 4f >= z && r0 + 4f < z1) hole = true;
            if (!hole)
            {
                ForestBuildKit.Slab("Ceiling", t, -W - 1f, W + 1f, z, z1, CeilingY, CeilingY + 0.6f, m.stone, false);
                continue;
            }
            float side = ((int)(z / 4f)) % 2 == 0 ? 1f : -1f;
            ForestBuildKit.Slab("Ceiling (broken)", t, side < 0 ? -W * 0.2f : -W - 1f, side < 0 ? W + 1f : W * 0.2f, z, z1, CeilingY, CeilingY + 0.6f, m.stone, false);
            float gapX = side * W * 0.6f;
            ForestBuildKit.Nature(deco, "hanging_moss", new Vector3(side * (W - 0.6f), CeilingY - 2.2f, (z + z1) * 0.5f), 2.4f, side < 0 ? 90f : -90f);
            ForestBuildKit.Nature(deco, "tree_palmShort", new Vector3(gapX, CeilingY + 0.6f, (z + z1) * 0.5f), 3f);
            ForestBuildKit.Nature(deco, "rock_smallA", new Vector3(side * (W - 1.2f), 0f, (z + z1) * 0.5f), 0.6f);
            ForestBuildKit.Lamp(lights, new Vector3(gapX, CeilingY - 1f, (z + z1) * 0.5f), new Color(1f, 0.95f, 0.8f), 9f, 1f);
        }
    }

    private static void Brazier(Vector3 at)
    {
        GameObject basket = ForestBuildKit.Scaled(deco, ForestBuildKit.GraveyardFolder, "fire-basket", at, 1.2f, 0f);
        if (basket == null) ForestBuildKit.Box("Brazier", deco, at + Vector3.up * 0.5f, new Vector3(0.6f, 1f, 0.6f), m.stoneDark, false);
        ForestBuildKit.Primitive(PrimitiveType.Sphere, "Flame", deco, at + Vector3.up * 1.3f, new Vector3(0.45f, 0.6f, 0.45f), Quaternion.identity, m.gold);
        ForestBuildKit.Lamp(lights, at + Vector3.up * 1.8f, Warm, 9f, 2f);
    }

    private static void Root(Vector3 at, float side)
    {
        ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Root", deco, at + new Vector3(-side * 0.35f, 2.2f, 0f), new Vector3(0.35f, 2.4f, 0.35f),
            Quaternion.Euler(0f, 0f, side * 12f), m.wood);
        ForestBuildKit.Box("Moss", deco, at + new Vector3(-side * 0.12f, 1.5f, -0.6f), new Vector3(0.05f, 1.6f, 1.2f), m.moss, false);
    }

    // Back wall of a room at z with a door at doorX (sinking slab), a carved frame.
    private static RuinDoor BackWall(Transform t, float z, float doorX, float half, float height, string name)
    {
        ForestBuildKit.Slab(name + " Wall L", t, -W, doorX - half - 0.3f, z - Face, z + Face, 0f, WallHeight, m.stoneDark);
        ForestBuildKit.Slab(name + " Wall R", t, doorX + half + 0.3f, W, z - Face, z + Face, 0f, WallHeight, m.stoneDark);
        foreach (float x in new[] { doorX - half - 0.15f, doorX + half + 0.15f })
            ForestBuildKit.Box("Door Post", t, new Vector3(x, height * 0.5f, z - 0.1f), new Vector3(0.4f, height, 1f), m.sand);
        ForestBuildKit.Slab(name + " Lintel", t, doorX - half - 0.4f, doorX + half + 0.4f, z - 0.6f, z + Face, height, height + 0.6f, m.sand);
        ForestBuildKit.Slab(name + " Above", t, doorX - half - 0.4f, doorX + half + 0.4f, z - Face, z + Face, height + 0.6f, WallHeight, m.stoneDark);
        GameObject slab = ForestBuildKit.Box(name, t, new Vector3(doorX, height * 0.5f, z), new Vector3(half * 2f, height, 0.5f), m.stone);
        ForestBuildKit.Box("Seal", slab.transform, new Vector3(0f, 0.1f, -0.6f), new Vector3(0.35f, 0.3f, 0.2f), m.gold, false);
        RuinDoor door = slab.AddComponent<RuinDoor>();
        door.Configure(height + 0.2f, 1.5f, false);
        return door;
    }

    // ---------- shared devices ----------

    private static GameObject Seal(Transform t, string name, float z)
    {
        var go = ForestBuildKit.New(name, t);
        go.transform.localPosition = new Vector3(0f, 0f, z);
        return go;
    }

    // A raised floor button: rim + cap (the cap goes down when stepped on). Trigger on the object.
    private static GameObject FloorButton(Transform parent, string name, Vector3 local, Material capMaterial, float size, out Renderer cap)
    {
        var go = ForestBuildKit.New(name, parent);
        go.layer = ForestBuildKit.IgnoreRaycast;
        go.transform.localPosition = local;
        ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Rim", go.transform, new Vector3(0f, 0.02f, 0f),
            new Vector3(size * 1.2f, 0.02f, size * 1.2f), Quaternion.identity, m.stoneDark);
        GameObject capGo = ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Cap", go.transform, new Vector3(0f, 0.1f, 0f),
            new Vector3(size, 0.08f, size), Quaternion.identity, capMaterial);
        cap = capGo.GetComponent<Renderer>();
        var box = go.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.center = Vector3.up * 0.8f;
        box.size = new Vector3(size * 0.95f, 1.6f, size * 0.95f);
        go.AddComponent<PressButton>().Configure(capGo.transform, 0.12f);
        return go;
    }

    private static VaultSwitch TurnButton(Transform parent, Vector3 local, VaultPuzzle owner, VaultSelector selector)
    {
        GameObject b = FloorButton(parent, "Turn Button", local, m.sand, 1.1f, out Renderer cap);
        // A turning mark on the cap (no text).
        Transform mark = ForestBuildKit.Box("Mark", b.transform, new Vector3(0f, 0.19f, 0f), new Vector3(0.6f, 0.02f, 0.12f), m.stoneDark, false).transform;
        mark.localRotation = Quaternion.Euler(0f, 30f, 0f);
        var s = b.AddComponent<VaultSwitch>();
        s.Configure(owner, selector, -1, cap, new Color(0.82f, 0.71f, 0.5f));
        return s;
    }

    // A picture button: the picture stands on a post behind it.
    private static void PictureButton(Transform parent, Vector3 local, VaultPuzzle owner, VaultPuzzle.Icon icon)
    {
        GameObject b = FloorButton(parent, "Button " + icon, local, m.sand, 1.2f, out Renderer cap);
        var post = ForestBuildKit.New("Post " + icon, parent);
        post.transform.localPosition = local + new Vector3(0f, 0f, 1.25f);
        ForestBuildKit.Box("Post", post.transform, new Vector3(0f, 0.65f, 0f), new Vector3(0.3f, 1.3f, 0.3f), m.stone);
        ForestBuildKit.Box("Board", post.transform, new Vector3(0f, 1.55f, 0f), new Vector3(1f, 1f, 0.12f), m.sand);
        Icon(post.transform, icon, new Vector3(0f, 1.55f, -0.07f), 0.85f);
        b.AddComponent<VaultSwitch>().Configure(owner, null, Id(icon), cap, new Color(0.82f, 0.71f, 0.5f));
    }

    // The clear (X) button of a sequence room: red cap, an X sign beside it, in front of (towards the
    // entrance from) the room's picture buttons, centred on them. Placed from where those buttons are,
    // so it also fits a room whose buttons were moved by hand.
    private static VaultSwitch ClearButton(VaultPuzzle puzzle)
    {
        Transform parent = puzzle.transform;
        float sumX = 0f, minZ = float.MaxValue;
        int count = 0;
        foreach (VaultSwitch s in parent.GetComponentsInChildren<VaultSwitch>(true))
        {
            if (s.Puzzle != puzzle || s.Selector != null || s.Symbol < 0) continue;
            Vector3 p = parent.InverseTransformPoint(s.transform.position);
            sumX += p.x;
            minZ = Mathf.Min(minZ, p.z);
            count++;
        }
        if (count == 0) return null;
        var local = new Vector3(sumX / count, 0f, minZ - 2.1f);
        Material red = IconMat("Clear", new Color(0.8f, 0.2f, 0.17f));
        GameObject b = FloorButton(parent, "Clear Button (X)", local, red, 1.1f, out Renderer cap);
        var sign = ForestBuildKit.New("Clear Sign (X)", b.transform);
        sign.transform.localPosition = new Vector3(1.05f, 0f, 0f);
        ForestBuildKit.Box("Post", sign.transform, new Vector3(0f, 0.5f, 0f), new Vector3(0.2f, 1f, 0.2f), m.stone);
        ForestBuildKit.Box("Board", sign.transform, new Vector3(0f, 1.25f, 0f), new Vector3(0.7f, 0.7f, 0.1f), m.sand);
        foreach (float angle in new[] { 45f, -45f })
            ForestBuildKit.Box("X", sign.transform, new Vector3(0f, 1.25f, -0.07f), new Vector3(0.6f, 0.11f, 0.04f), red, false)
                .transform.localRotation = Quaternion.Euler(0f, 0f, angle);
        var clear = b.AddComponent<VaultSwitch>();
        clear.Configure(puzzle, null, VaultSwitch.ClearSymbol, cap, new Color(0.8f, 0.2f, 0.17f));
        return clear;
    }

    // Adds the clear (X) buttons to an existing Stage_Vault (rooms with picture order that have none
    // yet) without rebuilding the vault.
    [MenuItem("NaWaBa/숲 보물방 지우기 버튼 추가 (Stage_Vault)")]
    private static void AddClearButtons()
    {
        if (EditorApplication.isPlaying) return;
        UnityEngine.SceneManagement.Scene scene = UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene();
        if (ForestBuildKit.FindRoot(scene, RootName) == null)
        {
            EditorUtility.DisplayDialog(DialogTitle, "Stage_Vault 씬을 열고 실행하세요 (\"" + RootName + "\"가 필요합니다).", "OK");
            return;
        }
        m = ForestBuildKit.Mats.Load();
        iconMats.Clear();
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Vault Clear Buttons");
        int added = 0;
        foreach (VaultPuzzle puzzle in Object.FindObjectsByType<VaultPuzzle>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (puzzle.gameObject.scene != scene || puzzle.Type != VaultPuzzle.Kind.Sequence) continue;
            bool has = false;
            foreach (VaultSwitch s in puzzle.GetComponentsInChildren<VaultSwitch>(true))
                if (s.Puzzle == puzzle && s.Clears) has = true;
            if (!has && ClearButton(puzzle) != null) added++;
        }
        Undo.CollapseUndoOperations(group);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
        UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
        EditorUtility.DisplayDialog(DialogTitle, added > 0
            ? $"지우기(X) 버튼 {added}개를 추가하고 씬을 저장했습니다.\n그림 버튼 줄 앞(입구 쪽)의 빨간 버튼입니다. 위치는 옮겨도 됩니다."
            : "추가할 곳이 없습니다(이미 지우기 버튼이 있음).", "OK");
    }

    private static VaultLever Lever(Transform parent, Vector3 local, VaultPuzzle puzzle)
    {
        var go = ForestBuildKit.New("Lever", parent);
        go.layer = ForestBuildKit.IgnoreRaycast;
        go.transform.localPosition = local;
        ForestBuildKit.Box("Base", go.transform, new Vector3(0f, 0.3f, 0f), new Vector3(0.9f, 0.6f, 0.9f), m.stone);
        ForestBuildKit.Box("Slot", go.transform, new Vector3(0f, 0.61f, 0f), new Vector3(0.18f, 0.02f, 0.6f), m.stoneDark, false);
        var pivot = ForestBuildKit.New("Handle", go.transform);
        pivot.transform.localPosition = new Vector3(0f, 0.6f, 0f);
        ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Arm", pivot.transform, new Vector3(0f, 0.5f, 0f), new Vector3(0.1f, 0.5f, 0.1f), Quaternion.identity, m.wood);
        ForestBuildKit.Primitive(PrimitiveType.Sphere, "Grip", pivot.transform, new Vector3(0f, 1.05f, 0f), Vector3.one * 0.25f, Quaternion.identity, m.gold);
        var box = go.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.center = Vector3.up * 1f;
        box.size = new Vector3(2.4f, 2f, 2.4f);
        var lever = go.AddComponent<VaultLever>();
        lever.Configure(puzzle, pivot.transform);
        ForestBuildKit.Lamp(lights, lights.InverseTransformPoint(parent.TransformPoint(local + new Vector3(0f, 2.4f, 0f))), new Color(1f, 0.85f, 0.4f), 4f, 1f);
        return lever;
    }

    // Shows the entered pictures (one hidden picture per possible symbol).
    private static VaultSlot Slot(Transform parent, Vector3 local, VaultPuzzle.Icon[] options, float size)
    {
        var go = ForestBuildKit.New("Slot", parent);
        go.transform.localPosition = local;
        ForestBuildKit.Box("Frame", go.transform, new Vector3(0f, 0f, 0.03f), new Vector3(size * 1.15f, size * 1.15f, 0.06f), m.stoneDark, false);
        var pics = new GameObject[options.Length];
        var ids = new int[options.Length];
        for (int i = 0; i < options.Length; i++)
        {
            pics[i] = Icon(go.transform, options[i], new Vector3(0f, 0f, -0.01f), size);
            ids[i] = Id(options[i]);
        }
        var slot = go.AddComponent<VaultSlot>();
        slot.Configure(ids, pics);
        return slot;
    }

    // Something that plays when its seal (or a shadow emblem) is solved.
    private static VaultReveal Reveal(GameObject go, VaultReveal.Kind kind, float delay, float seconds, Vector3 startScale, Vector3 move)
    {
        var r = go.AddComponent<VaultReveal>();
        r.Configure(kind, delay, seconds, startScale, move);
        return r;
    }

    private static float WallFace(int room) => BackZ[room] - Face - 0.02f;

    // ---------- room 1: growth mural ----------

    private static void BuildGrowthRoom(Transform t, RuinDoor door)
    {
        float wz = WallFace(0);
        float[] px = { -7.4f, -4.6f, -1.8f, 1f };
        VaultPuzzle.Icon[] growth = { VaultPuzzle.Icon.Seed, VaultPuzzle.Icon.Sprout, VaultPuzzle.Icon.Sapling, VaultPuzzle.Icon.Bloom };
        Transform mural = ForestBuildKit.New("Growth Mural", t).transform;
        for (int i = 0; i < 4; i++)
        {
            ForestBuildKit.Box("Panel", mural, new Vector3(px[i], 2.7f, wz - 0.03f), new Vector3(2.4f, 2.3f, 0.06f), m.sand, false);
            Icon(mural, growth[i], new Vector3(px[i], 2.75f, wz - 0.07f), 1.9f);
        }
        // The groove: it starts at a spout beside the first scene (water drips in there) and runs
        // under all four, so it shows where to start reading.
        ForestBuildKit.Box("Groove", mural, new Vector3(-3.2f, 1.35f, wz - 0.12f), new Vector3(11.2f, 0.2f, 0.24f), m.stoneDark, false);
        ForestBuildKit.Box("Spout", mural, new Vector3(-8.75f, 1.75f, wz - 0.25f), new Vector3(0.45f, 0.6f, 0.5f), m.stone);
        ForestBuildKit.Box("Drip", mural, new Vector3(-8.75f, 1.42f, wz - 0.3f), new Vector3(0.14f, 0.2f, 0.14f), m.water, false);
        var reveals = new List<VaultReveal>();
        for (int i = 0; i < 4; i++)
        {
            float x0 = i == 0 ? -8.75f : px[i] - 1.4f, x1 = px[i] + 1.4f;
            var seg = ForestBuildKit.New($"Water {i + 1}", mural);
            seg.transform.localPosition = new Vector3(x0, 1.44f, wz - 0.12f);
            ForestBuildKit.Box("Water", seg.transform, new Vector3((x1 - x0) * 0.5f, 0f, 0f), new Vector3(x1 - x0, 0.06f, 0.18f), m.water, false);
            reveals.Add(Reveal(seg, VaultReveal.Kind.Grow, i * 0.55f, 0.55f, new Vector3(0f, 1f, 1f), Vector3.zero));
        }
        var flower = ForestBuildKit.New("Real Flower", mural);
        flower.transform.localPosition = new Vector3(px[3], 0f, wz - 0.9f);
        ForestBuildKit.Nature(flower.transform, "plant_bushDetailed", Vector3.zero, 0.8f, 0f);
        ForestBuildKit.Nature(flower.transform, "flower_redA", new Vector3(-0.4f, 0f, -0.2f), 0.6f, 0f);
        ForestBuildKit.Nature(flower.transform, "flower_purpleB", new Vector3(0.4f, 0f, -0.1f), 0.6f, 40f);
        ForestBuildKit.Nature(flower.transform, "flower_yellowA", new Vector3(0f, 0f, -0.45f), 0.5f, 80f);
        reveals.Add(Reveal(flower, VaultReveal.Kind.Grow, 2.3f, 1.2f, Vector3.zero, Vector3.zero));

        // Four slabs, one picture per side; a button in front turns each a quarter.
        GameObject seal = Seal(t, "Seal 1 (growth mural)", 15f);
        var puzzle = seal.AddComponent<VaultPuzzle>();
        int[] start = { 2, 0, 3, 1 };
        var slabs = new VaultSelector[4];
        for (int i = 0; i < 4; i++)
        {
            var holder = ForestBuildKit.New($"Slab {i + 1}", seal.transform);
            holder.transform.localPosition = new Vector3(px[i], 0f, 0f);
            ForestBuildKit.Box("Pedestal", holder.transform, new Vector3(0f, 0.25f, 0f), new Vector3(1.9f, 0.5f, 1.9f), m.stone);
            var rotor = ForestBuildKit.New("Rotor", holder.transform);
            rotor.transform.localPosition = new Vector3(0f, 0.5f, 0f);
            ForestBuildKit.Box("Block", rotor.transform, new Vector3(0f, 0.8f, 0f), new Vector3(1.6f, 1.6f, 1.6f), m.sand);
            for (int k = 0; k < 4; k++)
            {
                Vector3 dir = Quaternion.Euler(0f, -k * 90f, 0f) * Vector3.back;
                Icon(rotor.transform, growth[k], dir * 0.81f + Vector3.up * 0.8f, 1.3f, Quaternion.LookRotation(-dir).eulerAngles.y);
            }
            slabs[i] = holder.AddComponent<VaultSelector>();
            slabs[i].Configure(rotor.transform, 4, start[i], -1, new GameObject[0], new VaultReveal[0], null);
            TurnButton(seal.transform, new Vector3(px[i], 0f, -1.9f), puzzle, slabs[i]);
        }
        puzzle.Configure(VaultPuzzle.Kind.Selectors, new[] { 0, 1, 2, 3 }, door, new VaultSlot[0], slabs, reveals.ToArray(), "성장 벽화");
        Lever(seal.transform, new Vector3(4.4f, 0f, -0.5f), puzzle);
    }

    // ---------- room 2: shadow devices ----------

    // Statue shapes (boxes: centre, size) on the turntable; their 4 shadows are all different.
    private static readonly (Vector3 c, Vector3 s)[][] Shapes =
    {
        new[] { (new Vector3(0f, 0.35f, 0f), new Vector3(0.3f, 0.7f, 0.3f)), (new Vector3(0.35f, 0.6f, 0f), new Vector3(0.4f, 0.15f, 0.2f)),
                (new Vector3(0f, 0.15f, 0.35f), new Vector3(0.25f, 0.3f, 0.4f)) },
        new[] { (new Vector3(0f, 0.3f, 0f), new Vector3(0.3f, 0.6f, 0.3f)), (new Vector3(0f, 0.7f, 0.25f), new Vector3(0.2f, 0.2f, 0.5f)),
                (new Vector3(-0.35f, 0.1f, 0f), new Vector3(0.4f, 0.2f, 0.3f)) },
        new[] { (new Vector3(0f, 0.4f, 0f), new Vector3(0.25f, 0.8f, 0.25f)), (new Vector3(0.27f, 0.72f, 0f), new Vector3(0.3f, 0.14f, 0.12f)),
                (new Vector3(0f, 0.3f, -0.35f), new Vector3(0.2f, 0.14f, 0.45f)) },
    };

    private static void BuildShadowRoom(Transform t, RuinDoor door)
    {
        float wz = WallFace(1);
        float[] sx = { -6.5f, -2.5f, 1.5f };
        int[] dots = { 2, 3, 1 };
        VaultPuzzle.Icon[] emblem = { VaultPuzzle.Icon.Leaf, VaultPuzzle.Icon.Sun, VaultPuzzle.Icon.Wave };
        int[] target = { 1, 3, 2 };
        const float lampZ = 37.9f, statueZ = 39.1f, baseY = 0.3f;
        float f = (wz - lampZ) / (statueZ - lampZ);   // shadow magnification (the light is just in front)

        GameObject seal = Seal(t, "Seal 2 (shadow devices)", 36f);
        var puzzle = seal.AddComponent<VaultPuzzle>();
        for (int i = 0; i < 3; i++)
        {
            Transform st = ForestBuildKit.New($"Shadow Device {i + 1} ({dots[i]} dots)", t).transform;
            // Wall: a pale panel, the carved outline (the shadow at the right turn), the 4 shadows.
            ForestBuildKit.Box("Shadow Panel", st, new Vector3(sx[i], 1.75f, wz - 0.02f), new Vector3(3.7f, 3.5f, 0.04f), m.sand, false);
            (Vector3 c, Vector3 s)[] shape = Shapes[i];
            BuildSilhouette(st, "Outline", shape, target[i], sx[i], baseY, f, wz - 0.05f, OutlineMat, 1.08f);
            var shadows = new GameObject[4];
            for (int r = 0; r < 4; r++) shadows[r] = BuildSilhouette(st, $"Shadow {r}", shape, r, sx[i], baseY, f, wz - 0.08f, ShadowMat, 1f);
            // Hidden emblem above, in an empty frame; dots under the frame.
            ForestBuildKit.Box("Emblem Frame", st, new Vector3(sx[i], 4.35f, wz - 0.03f), new Vector3(1.5f, 1.5f, 0.05f), m.stoneDark, false);
            GameObject emblemGo = Icon(st, emblem[i], new Vector3(sx[i], 4.35f, wz - 0.07f), 1.25f);
            VaultReveal emblemReveal = Reveal(emblemGo, VaultReveal.Kind.Grow, 0.2f, 0.6f, Vector3.zero, Vector3.zero);
            Dots(st, new Vector3(sx[i], 3.72f, wz - 0.06f), dots[i]);

            // The statue on its turntable, the light in front of it, the button beside.
            var holder = ForestBuildKit.New("Statue", st);
            holder.transform.localPosition = new Vector3(sx[i], 0f, statueZ);
            ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Turntable", holder.transform, new Vector3(0f, baseY * 0.5f, 0f),
                new Vector3(1.5f, baseY * 0.5f, 1.5f), Quaternion.identity, m.stone);
            Dots(holder.transform, new Vector3(0f, 0.16f, -0.77f), dots[i]);
            var rotor = ForestBuildKit.New("Rotor", holder.transform);
            rotor.transform.localPosition = new Vector3(0f, baseY, 0f);
            foreach (var (c, s) in shape) ForestBuildKit.Box("Stone", rotor.transform, c, s, m.stone, false);
            var solid = ForestBuildKit.New("Statue Collider", holder.transform);
            solid.layer = ForestBuildKit.GroundLayer;
            var sb = solid.AddComponent<BoxCollider>();
            sb.center = new Vector3(0f, 0.6f, 0f);
            sb.size = new Vector3(1.4f, 1.2f, 1.4f);

            var lampGo = ForestBuildKit.New("Shadow Lamp", st);
            lampGo.transform.localPosition = new Vector3(sx[i], 0f, lampZ);
            ForestBuildKit.Box("Lamp Base", lampGo.transform, new Vector3(0f, 0.12f, 0f), new Vector3(0.5f, 0.24f, 0.5f), m.stoneDark);
            ForestBuildKit.Primitive(PrimitiveType.Sphere, "Lamp Stone", lampGo.transform, new Vector3(0f, 0.36f, 0f), Vector3.one * 0.26f, Quaternion.identity, m.gold);
            Dots(lampGo.transform, new Vector3(0f, 0.12f, -0.26f), dots[i]);
            var lightGo = ForestBuildKit.New("Light", lampGo.transform);
            lightGo.transform.localPosition = new Vector3(0f, 1.2f, 0.6f);
            Light light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.85f, 0.5f);
            light.range = 6f;
            light.intensity = 0.3f;
            light.shadows = LightShadows.None;

            var selector = holder.AddComponent<VaultSelector>();
            selector.Configure(rotor.transform, 4, 0, target[i], shadows, new[] { emblemReveal }, light);
            TurnButton(st, new Vector3(sx[i] - 1.35f, 0f, lampZ + 0.2f), puzzle, selector);
        }

        // Exit: emblem buttons (in any order on the floor), the entered pictures over the door, lever.
        PictureButton(seal.transform, new Vector3(4f, 0f, -2.5f), puzzle, VaultPuzzle.Icon.Sun);
        PictureButton(seal.transform, new Vector3(5.9f, 0f, -2.5f), puzzle, VaultPuzzle.Icon.Wave);
        PictureButton(seal.transform, new Vector3(7.8f, 0f, -2.5f), puzzle, VaultPuzzle.Icon.Leaf);
        var options = new[] { VaultPuzzle.Icon.Wave, VaultPuzzle.Icon.Leaf, VaultPuzzle.Icon.Sun };
        var slots = new VaultSlot[3];
        for (int k = 0; k < 3; k++) slots[k] = Slot(t, new Vector3(DoorX + (k - 1) * 1f, 4.75f, wz - 0.04f), options, 0.8f);
        puzzle.Configure(VaultPuzzle.Kind.Sequence, new[] { Id(VaultPuzzle.Icon.Wave), Id(VaultPuzzle.Icon.Leaf), Id(VaultPuzzle.Icon.Sun) },
            door, slots, new VaultSelector[0], new VaultReveal[0], "그림자 장치");
        ClearButton(puzzle);
        Lever(seal.transform, new Vector3(DoorX, 0f, 2.6f), puzzle);
    }

    // The shadow of a statue turned r quarters, on the wall: one dark box per stone box (the
    // light is just in front of the statue, so the shadow is f times bigger).
    private static GameObject BuildSilhouette(Transform parent, string name, (Vector3 c, Vector3 s)[] shape, int r, float x0, float baseY,
        float f, float z, Material mat, float grow)
    {
        var go = ForestBuildKit.New(name, parent);
        Quaternion q = Quaternion.Euler(0f, r * 90f, 0f);
        foreach (var (c, s) in shape)
        {
            Vector3 rc = q * c;
            float w = (r % 2 == 0 ? s.x : s.z) * f, h = s.y * f, pad = (grow - 1f) * 0.6f;
            ForestBuildKit.Box("Part", go.transform, new Vector3(x0 + rc.x * f, baseY + c.y * f, z), new Vector3(w * grow + pad, h * grow + pad, 0.02f), mat, false);
        }
        return go;
    }

    private static void Dots(Transform parent, Vector3 center, int count)
    {
        for (int i = 0; i < count; i++)
        {
            float o = (i - (count - 1) * 0.5f) * 0.3f;
            ForestBuildKit.Primitive(PrimitiveType.Sphere, "Dot", parent, center + Vector3.right * o, Vector3.one * 0.17f, Quaternion.identity, Ink);
        }
    }

    // ---------- room 3: guardian tablets ----------

    private static void BuildGuardianRoom(Transform t, RuinDoor door)
    {
        float wz = WallFace(2);
        float[] sx = { -6f, -1.5f, 3f };
        VaultPuzzle.Icon[] animal = { VaultPuzzle.Icon.Bird, VaultPuzzle.Icon.Snake, VaultPuzzle.Icon.Monkey };
        VaultPuzzle.Icon[] link = { VaultPuzzle.Icon.Sun, VaultPuzzle.Icon.Wave, VaultPuzzle.Icon.Leaf };
        VaultPuzzle.Icon[] tablets = { VaultPuzzle.Icon.Wave, VaultPuzzle.Icon.Leaf, VaultPuzzle.Icon.Sun };

        // The last mural, behind the middle statue: sun, wave, leaf from top to bottom, a light falling down it.
        Transform last = ForestBuildKit.New("Last Mural (behind the snake)", t).transform;
        ForestBuildKit.Box("Panel", last, new Vector3(sx[1], 1.85f, wz - 0.02f), new Vector3(1.3f, 3.1f, 0.04f), m.stoneDark, false);
        Icon(last, VaultPuzzle.Icon.Sun, new Vector3(sx[1], 2.85f, wz - 0.05f), 0.75f);
        Icon(last, VaultPuzzle.Icon.Wave, new Vector3(sx[1], 1.95f, wz - 0.05f), 0.75f);
        Icon(last, VaultPuzzle.Icon.Leaf, new Vector3(sx[1], 1.05f, wz - 0.05f), 0.75f);
        var fallGo = ForestBuildKit.New("Falling Light", last);
        fallGo.transform.localPosition = new Vector3(sx[1] - 0.55f, 0f, wz - 0.15f);
        GameObject orb = ForestBuildKit.Primitive(PrimitiveType.Sphere, "Orb", fallGo.transform, new Vector3(0f, 3.3f, 0f), Vector3.one * 0.18f, Quaternion.identity, m.gold);
        var orbLight = ForestBuildKit.New("Glow", orb.transform);
        Light ol = orbLight.AddComponent<Light>();
        ol.type = LightType.Point;
        ol.color = new Color(1f, 0.9f, 0.6f);
        ol.range = 1.6f;
        ol.intensity = 2.5f;
        ol.shadows = LightShadows.None;
        fallGo.AddComponent<VaultLightFall>().Configure(orb.transform, 3.3f, 0.6f);

        GameObject seal = Seal(t, "Seal 3 (guardian tablets)", 57f);
        var puzzle = seal.AddComponent<VaultPuzzle>();
        var drums = new VaultSelector[3];
        VaultReveal slide = null;
        for (int i = 0; i < 3; i++)
        {
            // The relief over the statue: its emblem with the animal in front of it.
            Transform rel = ForestBuildKit.New($"Relief {animal[i]}", t).transform;
            ForestBuildKit.Box("Panel", rel, new Vector3(sx[i], 4.4f, wz - 0.02f), new Vector3(2.3f, 1.9f, 0.04f), m.sand, false);
            Vector3 at = new Vector3(sx[i], 4.4f, wz - 0.05f);
            if (animal[i] == VaultPuzzle.Icon.Bird)
            {
                Icon(rel, link[i], at + new Vector3(0.25f, 0.15f, 0f), 1.5f);
                Icon(rel, animal[i], at + new Vector3(-0.2f, -0.2f, -0.1f), 1f);
            }
            else if (animal[i] == VaultPuzzle.Icon.Snake)
            {
                Icon(rel, link[i], at + new Vector3(0f, -0.25f, 0f), 1.7f);
                Icon(rel, animal[i], at + new Vector3(0f, 0.2f, -0.1f), 1.2f);
            }
            else
            {
                Icon(rel, link[i], at + new Vector3(0.45f, 0.15f, 0f), 1.1f);
                Icon(rel, animal[i], at + new Vector3(-0.3f, -0.1f, -0.1f), 1.2f);
            }

            // The statue (a carved stone slab of the animal) against the wall.
            var statue = ForestBuildKit.New($"Guardian {animal[i]}", t);
            statue.transform.localPosition = new Vector3(sx[i], 0f, wz - 0.9f);
            ForestBuildKit.Box("Pedestal", statue.transform, new Vector3(0f, 0.2f, 0f), new Vector3(2.4f, 0.4f, 1.4f), m.stone);
            ForestBuildKit.Box("Slab", statue.transform, new Vector3(0f, 1.85f, 0.15f), new Vector3(2.3f, 2.9f, 0.35f), m.stone);
            Icon(statue.transform, animal[i], new Vector3(0f, 1.85f, -0.03f), 2f, 0f, 0.25f);
            if (i == 1) slide = Reveal(statue, VaultReveal.Kind.Slide, 0.3f, 1.8f, Vector3.one, new Vector3(2f, 0f, 0f));

            // Its tablet drum (wave / leaf / sun around it) and the button that turns it.
            var holder = ForestBuildKit.New($"Tablet Drum {animal[i]}", seal.transform);
            holder.transform.localPosition = new Vector3(sx[i], 0f, 0f);
            ForestBuildKit.Box("Pedestal", holder.transform, new Vector3(0f, 0.25f, 0f), new Vector3(1.4f, 0.5f, 1.4f), m.stone);
            var rotor = ForestBuildKit.New("Rotor", holder.transform);
            rotor.transform.localPosition = new Vector3(0f, 0.5f, 0f);
            ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Drum", rotor.transform, new Vector3(0f, 0.6f, 0f), new Vector3(1.15f, 0.6f, 1.15f), Quaternion.identity, m.sand);
            for (int k = 0; k < 3; k++)
            {
                Vector3 dir = Quaternion.Euler(0f, -k * 120f, 0f) * Vector3.back;
                Icon(rotor.transform, tablets[k], dir * 0.58f + Vector3.up * 0.6f, 0.75f, Quaternion.LookRotation(-dir).eulerAngles.y);
            }
            drums[i] = holder.AddComponent<VaultSelector>();
            drums[i].Configure(rotor.transform, 3, i, -1, new GameObject[0], new VaultReveal[0], null);
            TurnButton(seal.transform, new Vector3(sx[i], 0f, -1.6f), puzzle, drums[i]);
        }
        // Bird -> sun (2), snake -> wave (0), monkey -> leaf (1); the drums start at 0, 1, 2.
        puzzle.Configure(VaultPuzzle.Kind.Selectors, new[] { 2, 0, 1 }, door, new VaultSlot[0], drums,
            slide != null ? new[] { slide } : new VaultReveal[0], "수호자 석판");
        Lever(seal.transform, new Vector3(DoorX, 0f, 0.8f), puzzle);
    }

    // ---------- room 4: the last seal ----------

    private static void BuildLastSeal(Transform t, RuinDoor treasureDoor)
    {
        float wz = WallFace(3);
        GameObject seal = Seal(t, "Seal 4 (last seal)", 68f);
        var puzzle = seal.AddComponent<VaultPuzzle>();

        // The altar: the chosen pictures appear on it, left to right.
        ForestBuildKit.Box("Altar", seal.transform, new Vector3(0f, 0.5f, 3f), new Vector3(3.4f, 1f, 1.4f), m.stone);
        ForestBuildKit.Box("Altar Top", seal.transform, new Vector3(0f, 1.03f, 3f), new Vector3(3.6f, 0.06f, 1.6f), m.gold, false);
        var options = new[] { VaultPuzzle.Icon.Bird, VaultPuzzle.Icon.Snake, VaultPuzzle.Icon.Monkey };
        var slots = new VaultSlot[3];
        for (int k = 0; k < 3; k++) slots[k] = Slot(seal.transform, new Vector3((k - 1) * 1.05f, 1.5f, 2.35f), options, 0.8f);
        PictureButton(seal.transform, new Vector3(-4.5f, 0f, -2.5f), puzzle, VaultPuzzle.Icon.Monkey);
        PictureButton(seal.transform, new Vector3(0f, 0f, -2.5f), puzzle, VaultPuzzle.Icon.Bird);
        PictureButton(seal.transform, new Vector3(4.5f, 0f, -2.5f), puzzle, VaultPuzzle.Icon.Snake);
        Lever(seal.transform, new Vector3(2.9f, 0f, 3.2f), puzzle);

        // Roots grown over the treasure door; they pull back into the floor.
        var roots = ForestBuildKit.New("Roots", t);
        roots.transform.localPosition = new Vector3(0f, 0f, wz - 0.35f);
        for (int i = 0; i < 6; i++)
        {
            float x = -1.6f + i * 0.64f;
            ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Root", roots.transform, new Vector3(x, 2.2f, -0.1f * (i % 2)),
                new Vector3(0.32f, 2.3f, 0.32f), Quaternion.Euler(0f, 0f, (i % 2 == 0 ? 1f : -1f) * 9f), m.wood);
        }
        for (int i = 0; i < 3; i++)
            ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Root", roots.transform, new Vector3(0f, 1f + i * 1.3f, -0.25f),
                new Vector3(0.26f, 2.1f, 0.26f), Quaternion.Euler(0f, 0f, 90f + (i - 1) * 12f), m.wood);
        ForestBuildKit.Nature(roots.transform, "hanging_moss", new Vector3(0f, 4.2f, -0.3f), 1.6f, 180f);
        VaultReveal pull = Reveal(roots, VaultReveal.Kind.Slide, 0f, 2f, Vector3.one, new Vector3(0f, -4.8f, 0f));

        puzzle.Configure(VaultPuzzle.Kind.Sequence,
            new[] { Id(VaultPuzzle.Icon.Bird), Id(VaultPuzzle.Icon.Snake), Id(VaultPuzzle.Icon.Monkey) },
            treasureDoor, slots, new VaultSelector[0], new[] { pull }, "마지막 봉인");
        ClearButton(puzzle);
    }

    // ---------- treasure ----------

    private static VaultTreasure BuildTreasure(Transform t)
    {
        float wallZ = BackZ[3];
        for (int i = 0; i < 6; i++)
            ForestBuildKit.Slab($"Stair {i + 1}", t, -2f, 2f, wallZ + 0.5f + i * 0.9f, wallZ + 1.4f + i * 0.9f, -1f, (i + 1) * 0.4f, m.stone);
        float top = 2.4f, z0 = wallZ + 5.9f;
        ForestBuildKit.Slab("Treasure Floor", t, -4f, 4f, z0, z0 + 7f, -1f, top, m.stone);
        ForestBuildKit.Slab("Stair Wall L", t, -5f, -2f, wallZ + 0.4f, z0, 0f, 7f, m.stoneDark);
        ForestBuildKit.Slab("Stair Wall R", t, 2f, 5f, wallZ + 0.4f, z0, 0f, 7f, m.stoneDark);
        ForestBuildKit.Slab("Chamber Wall L", t, -5f, -4f, z0, z0 + 7f, top, top + 5f, m.stoneDark);
        ForestBuildKit.Slab("Chamber Wall R", t, 4f, 5f, z0, z0 + 7f, top, top + 5f, m.stoneDark);
        ForestBuildKit.Slab("Treasure Back Wall", t, -5f, 5f, z0 + 7f, z0 + 8f, 0f, top + 5f, m.stoneDark);
        ForestBuildKit.Slab("Chamber Ceiling", t, -5f, 5f, wallZ + 0.4f, z0 + 8f, top + 5f, top + 5.6f, m.stone, false);
        foreach (float x in new[] { -3.6f, 3.6f })
        {
            ForestBuildKit.Box("Gold Band", t, new Vector3(x * 1.08f, top + 3.5f, z0 + 3.5f), new Vector3(0.1f, 0.4f, 7f), m.gold, false);
            Brazier(new Vector3(x * 0.85f, top, z0 + 1.2f));
        }
        ForestBuildKit.Nature(deco, "statue_head", new Vector3(0f, top + 2.5f, z0 + 6.8f), 2f, 180f);
        ForestBuildKit.Lamp(lights, new Vector3(0f, top + 3f, z0 + 3.5f), new Color(1f, 0.82f, 0.4f), 10f, 2f);

        var go = ForestBuildKit.New("Treasure", t);
        go.layer = ForestBuildKit.IgnoreRaycast;
        go.transform.localPosition = new Vector3(0f, top, z0 + 4f);
        Transform chest = null;
        GameObject chestPrefab = ForestBuildKit.Kit(ForestBuildKit.PlatformerFolder, "chest");
        if (chestPrefab != null)
        {
            Bounds b = ForestBuildKit.Measure(chestPrefab);
            var holder = ForestBuildKit.New("Chest", go.transform);
            ForestBuildKit.Place(holder.transform, chestPrefab, Vector3.zero, 180f, 1.1f / Mathf.Max(0.01f, b.size.y));
            chest = holder.transform;
            var solid = ForestBuildKit.New("Chest Collider", holder.transform);
            solid.layer = ForestBuildKit.GroundLayer;
            var sb = solid.AddComponent<BoxCollider>();
            sb.center = Vector3.up * 0.55f;
            sb.size = new Vector3(1.4f, 1.1f, 1f);
        }
        // Top 1.5 cm above the floor: level with it, the two faces flicker (z-fighting).
        ForestBuildKit.Box("Pedestal", go.transform, new Vector3(0f, -0.035f, 0f), new Vector3(2.4f, 0.1f, 2.4f), m.gold, false);
        GameObject coin = ForestBuildKit.Kit(ForestBuildKit.PlatformerFolder, "coin-gold");
        if (coin != null)
        {
            float scale = 0.45f / Mathf.Max(0.01f, ForestBuildKit.Measure(coin).size.y);
            for (int i = 0; i < 10; i++)
            {
                float a = i * 0.7f;
                ForestBuildKit.Place(deco, coin, new Vector3(Mathf.Cos(a) * (1.8f + i * 0.08f), top, z0 + 4f + Mathf.Sin(a) * 1.6f), i * 40f, scale);
            }
        }
        TreasureFxBuilder.Add(go, chest, ForestBuildKit.UndoName);
        var trigger = go.AddComponent<BoxCollider>();
        trigger.isTrigger = true;
        trigger.center = Vector3.up * 1f;
        trigger.size = new Vector3(3f, 2f, 3f);
        return go.AddComponent<VaultTreasure>();
    }
}
