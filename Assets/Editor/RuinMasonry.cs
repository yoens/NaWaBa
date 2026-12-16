using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Menu: NaWaBa > 유적 벽 다듬기 (열린 씬)
// The jungle ruin's walls (ForestBuildKit.BuildShell) dressed in the same temple style as the
// treasure vault inside (RuinVaultBuilder: dark stone, a light stone plinth, a sand frieze with
// gold marks, pillars with sand caps) - user 2026-12-16: "the walls should go with the game 4
// temple and feel like going to the temple":
//   · the plain wall box stays (same collider, same size) as the dark mortar core; over it one mesh
//     of laid dark stone per wall ("<wall> (masonry)", no collider), blocks only 1.2-9 cm proud,
//   · it gets more of a temple the closer to the great door: the first terraces are a crumbling
//     ruin (frieze broken, gold gone, moss, coping missing, pillar stumps), the last one is whole
//     (full frieze and gold, tall pillars with caps above the wall, torches),
//   · behind the great door the temple itself rises in tiers ("Temple Mass (masonry)"), seen from
//     the whole ruin (and from the vine canyon), with a stair, a shrine and a stone head on top.
// Run again = all of it is replaced. Meshes: Assets/Data/RuinMasonry_<scene>.asset.
// BuildShell and the temple passage menu run this themselves.
public static class RuinMasonry
{
    private static readonly string[] WallNames =
    {
        "Wall Left", "Wall Right", "Entrance Wall L", "Entrance Wall R",
        "Cross Wall 1 L", "Cross Wall 1 R", "Cross Wall 2 L", "Cross Wall 2 R", "Cross Wall 3 L", "Cross Wall 3 R",
        "Back Wall L", "Back Wall R", "Gate 1 Above", "Gate 2 Above", "Gate 3 Above",
        "Passage Wall L", "Passage Wall R", "Passage End L", "Passage End R", "Passage End Top",
    };
    private const string Suffix = " (masonry)";
    private const string TempleName = "Temple Mass" + Suffix;

    // Sub-meshes.
    private const int DarkA = 0, DarkB = 1, Dark = 2, Stone = 3, Sand = 4, Gold = 5, Moss = 6;

    private static Material[] LoadMaterials() => new[]
    {
        ClimbCourseBuilder.MaterialAsset("TempleStoneA", new Color(0.32f, 0.31f, 0.27f)),
        ClimbCourseBuilder.MaterialAsset("TempleStoneB", new Color(0.4f, 0.38f, 0.33f)),
        ClimbCourseBuilder.MaterialAsset("RuinStoneDark", new Color(0.36f, 0.35f, 0.31f)),
        ClimbCourseBuilder.MaterialAsset("RuinStone", new Color(0.62f, 0.6f, 0.52f)),
        ClimbCourseBuilder.MaterialAsset("RuinSand", new Color(0.82f, 0.71f, 0.5f)),
        ClimbCourseBuilder.MaterialAsset("RuinGold", new Color(1f, 0.8f, 0.25f)),
        ClimbCourseBuilder.MaterialAsset("RuinMoss", new Color(0.3f, 0.44f, 0.2f)),
    };

    private static Material Mortar => ClimbCourseBuilder.MaterialAsset("RuinMortar", new Color(0.13f, 0.12f, 0.1f));

    [MenuItem("NaWaBa/유적 벽 다듬기 (열린 씬)")]
    private static void DressOpenScene()
    {
        if (EditorApplication.isPlaying) return;
        Scene scene = EditorSceneManager.GetActiveScene();
        var roots = new List<Transform>();
        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == "Wall Left" && t.parent != null && !roots.Contains(t.parent)) roots.Add(t.parent);
        if (roots.Count == 0)
        {
            EditorUtility.DisplayDialog("NaWaBa", "이 씬에 유적(\"Wall Left\"가 있는 Ruin)이 없습니다.\nStage_Aqueduct 또는 Stage_Vine을 열고 실행하세요.", "OK");
            return;
        }
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Dress Ruin Walls");
        int walls = 0;
        foreach (Transform ruin in roots) walls += Dress(ruin, scene.name);
        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        EditorUtility.DisplayDialog("NaWaBa · 유적 벽",
            $"벽 {walls}개를 사원 양식으로 다듬고(입구 쪽은 무너진 유적 → 석문 쪽은 온전한 사원) 석문 뒤에 사원을 세운 뒤 씬을 저장했습니다.\n" +
            "(충돌·크기는 그대로, 다시 실행하면 새로 만듦)", "OK");
    }

    // Dresses every known wall under a ruin root (the shell's "Ruin") and raises the temple
    // behind the great door. Returns how many walls.
    public static int Dress(Transform ruin, string sceneName)
    {
        Material[] materials = LoadMaterials();
        Material mortar = Mortar;
        string assetPath = "Assets/Data/RuinMasonry_" + sceneName + ".asset";

        // Replace what was made last time.
        foreach (Transform old in ruin.GetComponentsInChildren<Transform>(true).Where(x => x.name.EndsWith(Suffix)).ToList())
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);

        RaiseWalls(ruin);

        int count = 0;
        foreach (Transform wall in ruin.GetComponentsInChildren<Transform>(true).ToList())
        {
            if (!WallNames.Contains(wall.name)) continue;
            MeshRenderer box = wall.GetComponent<MeshRenderer>();
            if (box == null || Quaternion.Angle(wall.localRotation, Quaternion.identity) > 0.5f) continue;

            string meshName = Path(wall, ruin);
            GameObject go = NewPart(wall.name + Suffix, wall.parent, materials, MeshAsset(assetPath, meshName), out Mesh mesh);
            go.transform.SetSiblingIndex(wall.GetSiblingIndex() + 1);
            Begin(new System.Random(Stable(meshName)));
            Wall(wall, wall.name.StartsWith("Passage"), go.transform);
            End(mesh);
            Undo.RecordObject(box, "Dress Ruin Walls");
            box.sharedMaterial = mortar;
            count++;
        }

        GameObject temple = NewPart(TempleName, ruin, materials, MeshAsset(assetPath, "Temple Mass"), out Mesh templeMesh);
        Begin(new System.Random(86));
        TempleMass(temple.transform);
        End(templeMesh);

        AssetDatabase.SaveAssets();
        return count;
    }

    // Walls you cannot get over (2026-12-16 user: from the spring pillars and decks - up to ~3.8 m -
    // a jump took you over the 3-3.6 m walls into the next terrace or out of the ruin). Outer and
    // cross walls 7 m, the back walls by the great door up to the pillars, and a block over each
    // gate's lintel (from the lintel's top to the wall's top). Bottoms stay on the floor.
    public const float WallHeight = 7f, BackWallHeight = 8.3f;

    private static void RaiseWalls(Transform ruin)
    {
        foreach (Transform wall in ruin.GetComponentsInChildren<Transform>(true).ToList())
        {
            float h = wall.name == "Wall Left" || wall.name == "Wall Right" || wall.name.StartsWith("Cross Wall ") ? WallHeight
                : wall.name == "Back Wall L" || wall.name == "Back Wall R" ? BackWallHeight : 0f;
            if (h <= 0f || wall.GetComponent<BoxCollider>() == null) continue;
            float bottom = wall.localPosition.y - wall.localScale.y * 0.5f;
            if (wall.localScale.y >= h - 0.01f) continue;
            Undo.RecordObject(wall, "Dress Ruin Walls");
            wall.localScale = new Vector3(wall.localScale.x, h - bottom, wall.localScale.z);
            wall.localPosition = new Vector3(wall.localPosition.x, (bottom + h) * 0.5f, wall.localPosition.z);
        }
        // The vine canyon's look at the great door from the last landing: over the taller walls.
        Transform view = ruin.Cast<Transform>().FirstOrDefault(x => x.name == "Reveal View");
        if (view != null && view.localPosition.y < 12f)
        {
            Undo.RecordObject(view, "Dress Ruin Walls");
            view.localPosition = new Vector3(view.localPosition.x, 12f, view.localPosition.z);
        }
        for (int i = 1; i <= 3; i++)
        {
            Transform lintel = ruin.Cast<Transform>().FirstOrDefault(x => x.name == $"Gate {i} Lintel");
            if (lintel == null) continue;
            Transform above = ruin.Cast<Transform>().FirstOrDefault(x => x.name == $"Gate {i} Above");
            float y0 = lintel.localPosition.y + lintel.localScale.y * 0.5f;   // the lintel's top
            float z = lintel.localPosition.z, half = 2.2f;
            if (above == null)
            {
                GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Undo.RegisterCreatedObjectUndo(box, "Dress Ruin Walls");
                box.name = $"Gate {i} Above";
                box.layer = ForestBuildKit.GroundLayer;
                box.transform.SetParent(ruin, false);
                box.transform.SetSiblingIndex(lintel.GetSiblingIndex() + 1);
                box.GetComponent<Renderer>().sharedMaterial = Mortar;
                above = box.transform;
            }
            else Undo.RecordObject(above, "Dress Ruin Walls");
            // 1 cm narrower than the gap between the cross walls' ends and thinner than them (no shared faces).
            above.localPosition = new Vector3(0f, (y0 + WallHeight) * 0.5f + 0.005f, z);
            above.localScale = new Vector3(half * 2f - 0.02f, WallHeight - y0 - 0.01f, 0.98f);
        }
    }

    private static GameObject NewPart(string name, Transform parent, Material[] materials, Mesh mesh, out Mesh outMesh)
    {
        var go = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(go, "Dress Ruin Walls");
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterials = materials;
        outMesh = mesh;
        return go;
    }

    private static int Stable(string s)
    {
        unchecked
        {
            int h = 23;
            foreach (char ch in s) h = h * 31 + ch;
            return h;
        }
    }

    private static string Path(Transform t, Transform root)
    {
        string path = t.name;
        for (Transform p = t.parent; p != null && p != root; p = p.parent) path = p.name + "/" + path;
        return path;
    }

    private static Mesh MeshAsset(string path, string name)
    {
        Mesh mesh = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>().FirstOrDefault(x => x.name == name);
        if (mesh != null)
        {
            mesh.Clear();
            return mesh;
        }
        mesh = new Mesh { name = name };
        if (!System.IO.File.Exists(path))
        {
            if (!AssetDatabase.IsValidFolder("Assets/Data")) AssetDatabase.CreateFolder("Assets", "Data");
            AssetDatabase.CreateAsset(mesh, path);
        }
        else AssetDatabase.AddObjectToAsset(mesh, path);
        return mesh;
    }

    // ---------- how much of a ruin (1) or of a temple (0) a place is ----------

    // Terrace 1 (z ~2-22) crumbling, terrace 4 (z ~62-86) whole, the passage whole.
    private static float Decay(float z) => Mathf.Clamp01((60f - z) / 48f);

    // ---------- the walls ----------

    private static System.Random random;
    private static float R(float a, float b) => a + (float)random.NextDouble() * (b - a);
    private static bool Chance(float p) => random.NextDouble() < p;

    // Wall boxes and the masonry holder share a parent (the ruin or the temple passage, both at
    // the ruin's origin), so the wall's local position is its place in the ruin.
    private static void Wall(Transform wall, bool passage, Transform holder)
    {
        Vector3 c = wall.localPosition, size = wall.localScale;
        bool alongX = size.x >= size.z;
        Vector3 along = alongX ? Vector3.right : Vector3.forward;
        Vector3 across = alongX ? Vector3.forward : Vector3.right;
        float length = alongX ? size.x : size.z, thick = alongX ? size.z : size.x;
        float bottom = c.y - size.y * 0.5f, top = c.y + size.y * 0.5f, height = size.y;
        float DecayAt(float a) => passage ? 0f : Decay(alongX ? c.z : c.z + a);

        // Courses: plinth, dark ashlar, sand frieze (walls standing on the floor, taller than 2 m), coping.
        bool frieze = height > 2f && bottom < 0.5f;
        float plinthH = Mathf.Min(0.5f, height * 0.2f);
        float copeH = Mathf.Min(0.3f, height * 0.1f);
        float friezeH = frieze ? 0.42f : 0f, friezeGap = frieze ? 0.3f : 0f;
        float friezeTop = top - copeH - friezeGap, friezeBottom = friezeTop - friezeH;
        float bodyTop = frieze ? friezeBottom : top - copeH;

        Course(c, along, across, length, thick, bottom, bottom + plinthH, 1.4f, 2.4f, 0.09f, a => Stone, DecayAt, false);
        float y = bottom + plinthH;
        while (y < bodyTop - 0.05f)
        {
            float h = R(0.5f, 0.75f);
            if (bodyTop - (y + h) < 0.35f) h = bodyTop - y;
            float y01 = (y - bottom) / Mathf.Max(0.01f, height);
            Course(c, along, across, length, thick, y, y + h, 0.9f, 1.9f, 0f, a => Ashlar(y01, DecayAt(a)), DecayAt, false);
            y += h;
        }
        if (frieze)
        {
            // Frieze band of sand blocks, each with a gold mark (as in the vault); on a ruin many
            // are broken (plain dark stone) and the gold is gone. Dark stone above it.
            Course(c, along, across, length, thick, friezeBottom, friezeTop, 1.6f, 1.6f, 0.05f,
                a => Chance(DecayAt(a) * 0.6f) ? Dark : Sand, DecayAt, true);
            Course(c, along, across, length, thick, friezeTop, top - copeH, 0.9f, 1.9f, 0f, a => Ashlar(0.9f, DecayAt(a)), DecayAt, false);
        }
        // Coping: on a ruin, stones missing (the dark core shows) and some knocked askew.
        Course(c, along, across, length, thick, top - copeH, top + 0.015f, 1.2f, 2f, 0.07f, a => Stone, DecayAt, false, true);

        // Pillars on the inside of the long outer walls.
        if (!alongX && (wall.name == "Wall Left" || wall.name == "Wall Right"))
        {
            float inward = c.x < 0f ? 1f : -1f, face = c.x + inward * thick * 0.5f;
            int n = 0;
            for (float a = -length * 0.5f + 3f; a < length * 0.5f - 2f; a += 6f, n++)
            {
                float z = c.z + a;
                if (ForestBuildKit.TerraceEnd.Any(e => Mathf.Abs(z - e) < 1.8f)) continue;
                float d = Decay(z);
                float pillarTop = d > 0.7f ? bottom + R(1f, 2f)            // stump
                    : d > 0.3f ? top - 0.02f                               // to the wall top
                    : top + 1.4f;                                           // rises above it
                Pillar(new Vector3(face, bottom, z), inward, pillarTop, d <= 0.7f);
                if (d < 0.3f && n % 2 == 0) Torch(holder, new Vector3(face + inward * 0.42f, 2.4f, z), Vector3.right * inward);
            }
        }

        // Torches on the back walls either side of the great door (the end of the walk).
        if (wall.name == "Back Wall L" || wall.name == "Back Wall R")
            Torch(holder, new Vector3(c.x * 0.6f, 2.6f, c.z - thick * 0.5f - 0.1f), Vector3.back);
    }

    private static int Ashlar(float y01, float decay)
    {
        if (Chance(y01 < 0.3f ? 0.08f + 0.35f * decay : 0.12f * decay)) return Moss;
        double r = random.NextDouble();
        return r < 0.4 ? Dark : r < 0.72 ? DarkA : DarkB;
    }

    // One course from end to end, joints staggered by a random first block.
    private static void Course(Vector3 c, Vector3 along, Vector3 across, float length, float thick, float y0, float y1,
        float minLen, float maxLen, float outset, System.Func<float, int> tone, System.Func<float, float> decayAt,
        bool marks, bool coping = false)
    {
        const float gap = 0.022f;
        float a = -length * 0.5f;
        bool first = true;
        while (a < length * 0.5f - 0.05f)
        {
            float len = first ? R(0.4f, 1f) * maxLen : R(minLen, maxLen);
            first = false;
            float b = Mathf.Min(length * 0.5f, a + len);
            if (length * 0.5f - b < minLen * 0.4f) b = length * 0.5f;
            float mid01 = (a + b) * 0.5f, decay = decayAt(mid01);
            if (coping && Chance(decay * 0.35f)) { a = b; continue; }   // a missing coping stone
            // At the wall's ends the block covers the end face (gate openings show stone, not the core).
            float a1 = a <= -length * 0.5f + 0.0001f ? a - 0.012f : a + gap;
            float b1 = b >= length * 0.5f - 0.0001f ? b + 0.012f : b - gap;
            float out1 = outset + R(0.012f, 0.034f) + (Chance(0.05f + decay * 0.1f) ? 0.04f : 0f);
            float out2 = outset + R(0.012f, 0.034f);
            float lift = coping && Chance(decay * 0.3f) ? R(0.02f, 0.06f) : 0f;   // knocked askew
            float yb = y0 + gap, yt = y1 - (coping ? 0f : gap) + lift;
            Vector3 mid = c + along * ((a1 + b1) * 0.5f) + across * ((out2 - out1) * 0.5f) + Vector3.up * ((yb + yt) * 0.5f - c.y);
            Vector3 ext = along * ((b1 - a1) * 0.5f) + across * (thick * 0.5f + (out1 + out2) * 0.5f) + Vector3.up * ((yt - yb) * 0.5f);
            int t = tone(mid01);
            Block(mid, Abs(ext), t);
            if (marks && t == Sand && !Chance(decay * 0.8f))
            {
                Vector3 core = c + along * ((a1 + b1) * 0.5f) + Vector3.up * ((yb + yt) * 0.5f - c.y);
                Block(core - across * (thick * 0.5f + out1 + 0.02f), Abs(along * 0.25f + across * 0.025f + Vector3.up * 0.1f), Gold);
                Block(core + across * (thick * 0.5f + out2 + 0.02f), Abs(along * 0.25f + across * 0.025f + Vector3.up * 0.1f), Gold);
            }
            a = b;
        }
    }

    // A flat pillar against the wall (as in the vault): stone shaft, a cap of sand when whole.
    private static void Pillar(Vector3 foot, float inward, float pillarTop, bool cap)
    {
        float face = foot.x, z = foot.z, y = foot.y;
        Block(new Vector3(face + inward * 0.24f, y + 0.25f, z), new Vector3(0.26f, 0.25f, 0.55f), Stone);   // base
        float shaftTop = cap ? pillarTop - 0.3f : pillarTop;
        for (float py = y + 0.5f; py < shaftTop - 0.05f; py += 0.7f)
        {
            float y1 = Mathf.Min(py + 0.7f, shaftTop);
            Block(new Vector3(face + inward * 0.2f, (py + 0.02f + y1) * 0.5f, z), new Vector3(0.21f, (y1 - py - 0.02f) * 0.5f, 0.45f), Stone);
        }
        if (cap)
        {
            Block(new Vector3(face + inward * 0.26f, pillarTop - 0.15f, z), new Vector3(0.3f, 0.15f, 0.56f), Sand);
            Block(new Vector3(face + inward * 0.57f, pillarTop - 0.15f, z), new Vector3(0.012f, 0.05f, 0.3f), Gold);
        }
    }

    // A wall torch: a stone bracket, a gold flame and a warm light; outward = away from the wall.
    private static void Torch(Transform holder, Vector3 at, Vector3 outward)
    {
        Block(at - outward * 0.12f, Abs(outward * 0.14f) + new Vector3(0.09f, 0.09f, 0.09f), Stone);
        Block(at + outward * 0.02f + Vector3.up * 0.12f, new Vector3(0.11f, 0.06f, 0.11f), Stone);
        Block(at + outward * 0.02f + Vector3.up * 0.3f, new Vector3(0.07f, 0.12f, 0.07f), Gold);
        var go = new GameObject("Torch Light");
        Undo.RegisterCreatedObjectUndo(go, "Dress Ruin Walls");
        go.transform.SetParent(holder, false);
        go.transform.localPosition = at + outward * 0.4f + Vector3.up * 0.4f;
        Light l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = new Color(1f, 0.62f, 0.3f);
        l.range = 7f;
        l.intensity = 1.3f;
        l.shadows = LightShadows.None;
    }

    // ---------- the temple behind the great door ----------

    // Tiers of dark stone behind the back wall, each topped with a sand band with gold marks, a
    // stair of sand up the middle, a shrine on top with a dark door and a stone head. No
    // colliders. The temple passage runs inside the lowest tier: its front leaves the doorway
    // (behind the great lintel) open.
    private static void TempleMass(Transform holder)
    {
        float front = ForestBuildKit.GreatDoorZ + 0.62f;
        float doorHole = ForestBuildKit.GreatDoorWidth * 0.5f + 1.05f, holeTop = ForestBuildKit.GreatDoorHeight + 1.5f;
        var tiers = new (float half, float z0, float z1, float y0, float y1)[]
        {
            (17f, front, front + 28f, 0f, 9f),
            (13.5f, front + 3f, front + 25f, 9f, 14f),
            (10f, front + 6f, front + 22f, 14f, 18.5f),
        };
        for (int k = 0; k < tiers.Length; k++)
        {
            var tier = tiers[k];
            float zc = (tier.z0 + tier.z1) * 0.5f, zh = (tier.z1 - tier.z0) * 0.5f;
            // Courses of big blocks on the three faces seen from the ruin (front and sides).
            for (float y = tier.y0; y < tier.y1 - 0.4f; y += 1.2f)
            {
                float y1 = Mathf.Min(y + 1.2f, tier.y1 - 0.4f);
                Face(new Vector3(0f, 0f, tier.z0), Vector3.right, tier.half, y, y1, Vector3.back, k == 0 && y < holeTop ? doorHole : 0f);
                Face(new Vector3(-tier.half, 0f, zc), Vector3.forward, zh, y, y1, Vector3.left, 0f);
                Face(new Vector3(tier.half, 0f, zc), Vector3.forward, zh, y, y1, Vector3.right, 0f);
            }
            // The tier's top band (sand, gold marks along the front) and its roof.
            Block(new Vector3(0f, tier.y1 - 0.2f, zc), new Vector3(tier.half + 0.08f, 0.2f, zh + 0.08f), Sand);
            for (float x = -tier.half + 1f; x < tier.half - 0.5f; x += 2f)
                Block(new Vector3(x, tier.y1 - 0.2f, tier.z0 - 0.11f), new Vector3(0.3f, 0.08f, 0.03f), Gold);
            Block(new Vector3(0f, tier.y1 + 0.015f, zc), new Vector3(tier.half - 0.1f, 0.03f, zh - 0.1f), Dark);
        }
        // Moss on the lowest tier (beside the doorway, not in it).
        for (int i = 0; i < 14; i++)
        {
            float x = R(5.5f, 16f) * (i % 2 == 0 ? 1f : -1f);
            Block(new Vector3(x, R(1f, 8.4f), front - 0.1f), new Vector3(R(0.4f, 1.2f), R(0.3f, 1.2f), 0.04f), Moss);
        }

        // A stair of sand and stone up the middle, from the first tier's roof to the shrine.
        for (int i = 0; i < 24; i++)
        {
            float y = 9f + i * 0.4f, z = front + i * 0.5f;
            if (y >= 18.5f) break;
            Block(new Vector3(0f, (9f + y + 0.4f) * 0.5f + 0.03f, z + 0.25f), new Vector3(2.2f, (y + 0.4f - 9f) * 0.5f, 0.25f), i % 2 == 0 ? Sand : Stone);
        }
        // The shrine on top.
        float sy = 18.5f, sz0 = front + 11f, sz1 = front + 19f, szc = (sz0 + sz1) * 0.5f, szh = (sz1 - sz0) * 0.5f;
        Block(new Vector3(0f, sy + 2.3f, szc), new Vector3(5f, 2.3f, szh), DarkB);
        Block(new Vector3(0f, sy + 4.85f, szc), new Vector3(5.6f, 0.25f, szh + 0.6f), Sand);
        Block(new Vector3(0f, sy + 1.5f, sz0 - 0.04f), new Vector3(1.2f, 1.5f, 0.04f), Dark);
        foreach (float x in new[] { -4.2f, 4.2f })
        {
            Block(new Vector3(x, sy + 2.3f, sz0 - 0.25f), new Vector3(0.45f, 2.3f, 0.3f), Stone);
            Block(new Vector3(x, sy + 4.45f, sz0 - 0.58f), new Vector3(0.4f, 0.12f, 0.03f), Gold);
        }
        GameObject head = ForestBuildKit.Nature(holder, "statue_head", new Vector3(0f, sy + 5.1f, szc), 2.6f, 180f);
        if (head != null) head.name = "Shrine Head";
        foreach (float x in new[] { -15.5f, 15.5f })
            ForestBuildKit.Nature(holder, "statue_obelisk", new Vector3(x, 9.05f, front + 1.5f), 2.6f, 0f);
        foreach (float x in new[] { -12f, -7f, 7.5f, 13f })
            ForestBuildKit.Nature(holder, "hanging_moss", new Vector3(x, 8.4f, front - 0.15f), 3f, 180f);
    }

    // A face of big ashlar blocks: a plane through c with the given outward normal, running along
    // "along" for +-half, between y0 and y1; nothing within +-hole of the middle (when hole > 0).
    private static void Face(Vector3 c, Vector3 along, float half, float y0, float y1, Vector3 normal, float hole)
    {
        float a = -half;
        bool first = true;
        while (a < half - 0.05f)
        {
            float b = Mathf.Min(half, a + (first ? R(0.6f, 2.6f) : R(1.6f, 3f)));
            first = false;
            if (hole > 0f && a < -hole && b > -hole) b = -hole;
            if (hole > 0f && a >= -hole && a < hole) { a = hole; continue; }
            float a1 = a + 0.03f, b1 = b - 0.03f;
            float o = R(0.02f, 0.07f), depth = 0.3f;
            // From "depth" behind the plane to o in front of it.
            Vector3 mid = c + along * ((a1 + b1) * 0.5f) + normal * ((o - depth) * 0.5f) + Vector3.up * ((y0 + 0.03f + y1) * 0.5f);
            Vector3 ext = Abs(along * ((b1 - a1) * 0.5f)) + Abs(normal * ((o + depth) * 0.5f)) + Vector3.up * ((y1 - y0 - 0.03f) * 0.5f);
            double r = random.NextDouble();
            Block(mid, ext, r < 0.4 ? Dark : r < 0.75 ? DarkA : r < 0.92 ? DarkB : Moss);
            a = b;
        }
    }

    // ---------- mesh ----------

    private static List<Vector3> verts;
    private static List<Vector3> normals;
    private static List<Vector2> uvs;
    private static List<int>[] tris;

    private static void Begin(System.Random r)
    {
        random = r;
        verts = new List<Vector3>();
        normals = new List<Vector3>();
        uvs = new List<Vector2>();
        tris = new List<int>[7];
        for (int i = 0; i < tris.Length; i++) tris[i] = new List<int>();
    }

    private static void End(Mesh mesh)
    {
        mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(verts);
        mesh.SetNormals(normals);
        mesh.SetUVs(0, uvs);
        mesh.subMeshCount = tris.Length;
        for (int i = 0; i < tris.Length; i++) mesh.SetTriangles(tris[i], i);
        mesh.RecalculateBounds();
        EditorUtility.SetDirty(mesh);
    }

    private static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

    // Faces: normal n, then a and b with Cross(b, a) = n (Unity's front faces), no bottom face.
    private static readonly (Vector3 n, Vector3 a, Vector3 b)[] Faces =
    {
        (Vector3.right, Vector3.forward, Vector3.up),
        (Vector3.left, Vector3.up, Vector3.forward),
        (Vector3.up, Vector3.right, Vector3.forward),
        (Vector3.forward, Vector3.up, Vector3.right),
        (Vector3.back, Vector3.right, Vector3.up),
    };

    private static void Block(Vector3 center, Vector3 ext, int tone)
    {
        foreach (var (n, a, b) in Faces)
        {
            float en = Vector3.Dot(Abs(n), ext), ea = Vector3.Dot(Abs(a), ext), eb = Vector3.Dot(Abs(b), ext);
            Vector3 f = center + n * en;
            int start = verts.Count;
            verts.Add(f - a * ea - b * eb);
            verts.Add(f - a * ea + b * eb);
            verts.Add(f + a * ea + b * eb);
            verts.Add(f + a * ea - b * eb);
            for (int k = 0; k < 4; k++) normals.Add(n);
            uvs.Add(new Vector2(0f, 0f)); uvs.Add(new Vector2(0f, 1f)); uvs.Add(new Vector2(1f, 1f)); uvs.Add(new Vector2(1f, 0f));
            List<int> list = tris[tone];
            list.Add(start); list.Add(start + 1); list.Add(start + 2);
            list.Add(start); list.Add(start + 2); list.Add(start + 3);
        }
    }
}
