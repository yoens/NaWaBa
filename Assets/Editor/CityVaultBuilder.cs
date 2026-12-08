using UnityEditor;
using UnityEngine;

// Menu: NaWaBa > 도시 움직이는 보물고 만들기 (Stage_CityVault)
// Region 4 (도시, code region 3), game 4 - the last city game. First run copies a forest stage to
// Assets/Scenes/Stage4/Stage_CityVault, swaps the controller for CityVaultStageController and
// registers it last among the city games. Every run (re)builds "CityVault (built)": a run over the
// rooftops (2026-12-03 피드백: "빌딩 옥상에서, 금고 빌딩으로 달려가는 느낌") from the player's spot
// straight ahead (+Z) to the vault tower about 90 m away, 60 m above the streets at dusk:
//   start roof -> 1 a narrow steel girder crossed by crane containers -> 2 the next roof with three
//   security shutters that open in turn -> 3 window-cleaning gondolas over a gap, vanishing in turn
//   -> a small roof -> 4 the skybridge to the vault tower's terrace and the treasure chest.
// The vault tower (a giant gold vault door on its face, a beacon on top) is in view from the start.
// Every walking piece (and the props and shutter walls on it) carries CityCollapse with where along
// the run it ends: it falls once the player is a few metres past it. Containers, shutters and
// gondolas run on the shared trap clock. The city below and around has no colliders.
public static class CityVaultBuilder
{
    private const string StageTitle = "도시 4 · 움직이는 보물고";
    private const string RootName = "CityVault (built)";
    private const string DialogTitle = "NaWaBa · 도시 움직이는 보물고";
    private const string PlatformerFolder = "Assets/Prefabs/3D_Back/New Folder";
    private const float Piece = 2f;           // walking pieces fall one by one
    private const float Street = -60f;        // the street far below the roofs
    private const float TowerFront = 97f;     // the vault tower's face (the terrace is in front of it)

    private static readonly string[] Towers =
    {
        "building-skyscraper-a", "building-skyscraper-b", "building-skyscraper-c", "building-skyscraper-d", "building-skyscraper-e",
    };

    private sealed class Mats
    {
        public Material roof, edge, parapet, steel, girder, shutter, stripe, gold, glass, gondola, street, paint, beacon, vault;
    }

    [MenuItem("NaWaBa/도시 움직이는 보물고 만들기 (Stage_CityVault)")]
    private static void Build()
    {
        ClimbActorController actor = CityBuildKit.Begin<CityVaultStageController>("Stage_CityVault", StageTitle, RootName, DialogTitle);
        if (actor == null) return;
        CityVaultStageController stage = Object.FindFirstObjectByType<CityVaultStageController>();
        var m = new Mats
        {
            roof = CityBuildKit.Mat("RooftopConcrete", new Color(0.52f, 0.5f, 0.48f)),
            edge = CityBuildKit.Mat("VaultEdgeGold", new Color(0.8f, 0.62f, 0.25f)),
            parapet = CityBuildKit.Mat("RooftopParapet", new Color(0.66f, 0.63f, 0.58f)),
            steel = CityBuildKit.Mat("VaultSteel", new Color(0.5f, 0.52f, 0.56f)),
            girder = CityBuildKit.Mat("CraneGirder", new Color(0.85f, 0.55f, 0.12f)),
            shutter = CityBuildKit.Mat("VaultDoor", new Color(0.38f, 0.4f, 0.44f)),
            stripe = CityBuildKit.Mat("PowerStripe", new Color(1f, 0.85f, 0.1f)),
            gold = CityBuildKit.Mat("RuinGold", new Color(1f, 0.8f, 0.25f)),
            glass = CityBuildKit.Mat("MirrorGlass", new Color(0.75f, 0.85f, 0.95f, 0.1f)),
            gondola = CityBuildKit.Mat("GondolaDeck", new Color(0.3f, 0.36f, 0.44f)),
            street = CityBuildKit.Mat("CityAsphalt", new Color(0.17f, 0.18f, 0.2f)),
            paint = CityBuildKit.Mat("CityRoadPaint", new Color(0.92f, 0.92f, 0.86f)),
            beacon = CityBuildKit.Mat("BeaconRed", new Color(1f, 0.2f, 0.15f)),
            vault = CityBuildKit.Mat("VaultDoorSteel", new Color(0.62f, 0.62f, 0.66f)),
        };

        GameObject root = ForestBuildKit.New(RootName, null);
        root.transform.SetPositionAndRotation(actor.transform.position, Quaternion.Euler(0f, actor.transform.eulerAngles.y, 0f));
        Transform t = root.transform;
        Transform run = ForestBuildKit.New("Run", t).transform;
        Transform city = ForestBuildKit.New("City", t).transform;
        var random = new System.Random(11);

        // ---- 0 the start roof (building A) ----
        Building(city, "Building A", -5f, 5f, -6f, 4f, random);
        Floor(run, "Start Roof", -5f, 5f, -6f, 4f, m, true, true);
        Prop(run, "water-tower", new Vector3(-3.5f, 0f, -4.5f), new Vector3(2.2f, 4.5f, 2.2f), -4f);
        Prop(run, "solar-panel-landscape-group", new Vector3(3.3f, 0f, -4.4f), new Vector3(2.6f, 0.9f, 2.4f), -4f);
        Prop(run, "detail-tank", new Vector3(4f, 0f, 2.4f), new Vector3(1.2f, 1.4f, 1.2f), 4f);
        Prop(run, "chimney-medium", new Vector3(-4.1f, 0f, 2.6f), new Vector3(0.9f, 1.8f, 0.9f), 4f);

        // ---- 1 the girder and the crane containers ----
        Girder(run, 4f, 30f, m);
        float[] containerZ = { 9f, 15f, 21f, 27f };
        float[] periods = { 4.2f, 3.6f, 4.8f, 3.9f };
        float[] phases = { 0f, 0.3f, 0.6f, 0.15f };
        for (int i = 0; i < containerZ.Length; i++) Container(run, city, i, containerZ[i], periods[i], phases[i], m);

        // ---- 2 the security roof (building B) ----
        Building(city, "Building B", -4f, 4f, 30f, 56f, random);
        Floor(run, "Roof B", -4f, 4f, 30f, 56f, m, true, false);
        float[] doorZ = { 38f, 44f, 50f };
        float[] doorPeriods = { 3.4f, 3.0f, 2.7f };
        for (int i = 0; i < doorZ.Length; i++) Shutter(run, i, doorZ[i], doorPeriods[i], 0.25f + i * 0.3f, m);

        // ---- 3 gondolas over the gap ----
        for (int i = 0; i < 5; i++) Gondola(run, i, new Vector3(i % 2 == 0 ? -0.7f : 0.7f, 0f, 57.1f + i * 3.2f), m);
        Davit(run, 55.2f, 72.8f, m);

        // ---- 4 a small roof (building C), the skybridge and the vault tower ----
        Building(city, "Building C", -4f, 4f, 72f, 77f, random);
        Floor(run, "Roof C", -4f, 4f, 72f, 77f, m, true, false);
        Prop(run, "detail-tank-large", new Vector3(-2.9f, 0f, 75.8f), new Vector3(1.4f, 2f, 1.4f), 77f);
        Skybridge(run, 77f, 89f, m);
        VaultTower(city, m);
        Floor(run, "Vault Terrace", -11f, 11f, 89f, TowerFront, m, true, false);
        ForestBuildKit.Box("Treasure Pedestal", run, new Vector3(0f, 0.2f, 92.5f), new Vector3(2.4f, 0.4f, 2.4f), m.edge);
        TreasureChestFx fx = Treasure(run, new Vector3(0f, 0.4f, 92.5f));

        City(city, random, m);
        foreach (float z in new[] { -2f, 32f, 54f, 74f })
            CityBuildKit.Point(run, new Vector3(0f, 4f, z), new Color(1f, 0.78f, 0.5f), 14f, 1.6f);

        var so = new SerializedObject(stage);
        so.FindProperty("runFrame").objectReferenceValue = run;
        so.FindProperty("treasure").objectReferenceValue = fx;
        so.ApplyModifiedProperties();
        // Dusk: a low warm sun from behind the start, lighting the vault tower's face.
        var dusk = new Color(0.46f, 0.38f, 0.48f);
        CityBuildKit.Look(new Color(0.44f, 0.4f, 0.48f), new Color(1f, 0.72f, 0.48f), 0.95f, new Vector3(14f, 15f, 0f), dusk, 0.0055f);

        ForestBuildKit.Finish(root,
            "움직이는 보물고(옥상 달리기)를 만들고 씬을 저장했습니다.\n" + CityBuildKit.SceneFolder + "/Stage_CityVault.unity\n\n" +
            "· 해 질 녘 도시 60 m 위: 시작 옥상 → 크레인 컨테이너가 지나가는 철골 → 셔터 3개 옥상 → 사라지는 곤돌라 → 작은 옥상 → 스카이브리지 → 금고 빌딩 테라스의 보물상자(약 90 m)\n" +
            "· 시작부터 정면에 금고 빌딩(큰 금색 금고 문·꼭대기 불빛)이 보임\n" +
            "· 지나온 옥상은 5 m 뒤에서 무너짐(쫓아오지 않음), 떨어지면 처음부터·바닥 복구, 시간 제한 없음\n" +
            "· 난이도: 컨테이너·셔터·곤돌라 속도 City Vault Speed (쉬움 0.8 · 보통 1 · 어려움 1.2)\n" +
            "· 도시의 마지막 게임: 보물상자를 열면 지역 결과 화면", DialogTitle);
    }

    // ---------- walking pieces ----------

    // A roof / walkway strip cut into pieces that fall behind the player. Each piece is a holder at
    // its centre (CityCollapse, along = piece end) with the slab, gold edges and parapets in it.
    private static void Floor(Transform run, string name, float x0, float x1, float z0, float z1, Mats m, bool parapets, bool backWall)
    {
        for (float z = z0; z < z1 - 0.01f; z += Piece)
        {
            float end = Mathf.Min(z + Piece, z1);
            Transform piece = Holder(run, name, new Vector3((x0 + x1) * 0.5f, 0f, (z + end) * 0.5f), end);
            float w = x1 - x0, d = end - z;
            ForestBuildKit.Box("Slab", piece, new Vector3(0f, -0.25f, 0f), new Vector3(w, 0.5f, d), m.roof);
            for (int side = -1; side <= 1; side += 2)
            {
                if (parapets)
                {
                    // A knee-high wall along the roof edge (solid: no fall off the side here).
                    ForestBuildKit.Box("Parapet", piece, new Vector3(side * (w * 0.5f - 0.15f), 0.35f, 0f), new Vector3(0.3f, 0.7f, d), m.parapet);
                    CityBuildKit.NoShadow(ForestBuildKit.Box("Parapet Cap", piece, new Vector3(side * (w * 0.5f - 0.15f), 0.72f, 0f),
                        new Vector3(0.36f, 0.04f, d), m.edge, false));
                }
                else
                    CityBuildKit.NoShadow(ForestBuildKit.Box("Edge", piece, new Vector3(side * (w * 0.5f - 0.06f), 0.01f, 0f),
                        new Vector3(0.12f, 0.02f, d), m.edge, false));
            }
            if (backWall && z <= z0 + 0.01f)
                ForestBuildKit.Box("Parapet (back)", piece, new Vector3(0f, 0.35f, -d * 0.5f + 0.15f), new Vector3(w - 0.6f, 0.7f, 0.3f), m.parapet);
        }
    }

    private static Transform Holder(Transform run, string name, Vector3 at, float along)
    {
        Transform holder = ForestBuildKit.New(name, run).transform;
        holder.localPosition = at;
        Collapse(holder.gameObject, along);
        return holder;
    }

    private static void Collapse(GameObject piece, float along)
    {
        CityCollapse c = Undo.AddComponent<CityCollapse>(piece);
        c.Configure(along);
        EditorUtility.SetDirty(c);
    }

    // A roof prop that falls with its roof (no collider: it never blocks the run).
    private static void Prop(Transform run, string model, Vector3 bottom, Vector3 size, float along)
    {
        Transform holder = Holder(run, "Roof Prop", bottom, along);
        CityBuildKit.Fitted(holder, CityBuildKit.CityFolder, model, Vector3.zero, size, 0f, false);
    }

    // ---------- 1 the girder and the containers ----------

    private static void Girder(Transform run, float z0, float z1, Mats m)
    {
        for (float z = z0; z < z1 - 0.01f; z += Piece)
        {
            float end = Mathf.Min(z + Piece, z1);
            Transform piece = Holder(run, "Girder", new Vector3(0f, 0f, (z + end) * 0.5f), end);
            float d = end - z;
            ForestBuildKit.Box("Deck", piece, new Vector3(0f, -0.1f, 0f), new Vector3(3f, 0.2f, d), m.girder);
            ForestBuildKit.Box("Web", piece, new Vector3(0f, -0.65f, 0f), new Vector3(0.25f, 0.9f, d), m.girder, false);
            ForestBuildKit.Box("Flange", piece, new Vector3(0f, -1.15f, 0f), new Vector3(1.6f, 0.15f, d), m.girder, false);
            for (int side = -1; side <= 1; side += 2)
                CityBuildKit.NoShadow(ForestBuildKit.Box("Hazard Edge", piece, new Vector3(side * 1.42f, 0.01f, 0f),
                    new Vector3(0.16f, 0.02f, d), m.stripe, false));
        }
    }

    // A container hanging from a crane rail over the girder, sliding across it.
    private static void Container(Transform run, Transform city, int i, float z, float period, float phase, Mats m)
    {
        ForestBuildKit.Box("Crane Rail", run, new Vector3(0f, 4.6f, z), new Vector3(15f, 0.3f, 0.4f), m.girder, false);
        for (int side = -1; side <= 1; side += 2)
            ForestBuildKit.Box("Crane Column", city, new Vector3(side * 7.3f, (4.75f + Street) * 0.5f, z),
                new Vector3(0.4f, 4.75f - Street, 0.4f), m.girder, false);
        Transform box = ForestBuildKit.New("Crane Container " + (i + 1), run).transform;
        box.localPosition = new Vector3(0f, 0.15f, z);
        Rigidbody body = Undo.AddComponent<Rigidbody>(box.gameObject);
        body.isKinematic = true;
        body.useGravity = false;
        var solid = Undo.AddComponent<BoxCollider>(box.gameObject);
        solid.center = new Vector3(0f, 1.4f, 0f);
        solid.size = new Vector3(3.6f, 2.8f, 1.6f);
        string model = "shipping-container-" + (char)('a' + i % 3);
        CityBuildKit.Fitted(box, CityBuildKit.CityFolder, model, Vector3.zero, new Vector3(3.6f, 2.8f, 1.6f), 90f, false);
        for (int side = -1; side <= 1; side += 2)
            ForestBuildKit.Box("Cable", box, new Vector3(side * 1.2f, 3.6f, 0f), new Vector3(0.05f, 1.6f, 0.05f), m.steel, false);
        ForestBuildKit.Box("Trolley", box, new Vector3(0f, 4.4f, 0f), new Vector3(2.8f, 0.2f, 0.5f), m.steel, false);
        CityMover mover = Undo.AddComponent<CityMover>(box.gameObject);
        mover.Configure(CityMover.Mode.Slide, new Vector3(4.2f, 0f, 0f), period, phase);
        EditorUtility.SetDirty(mover);
    }

    // ---------- 2 the shutters ----------

    // A security wall across the roof with a doorway; a heavy shutter slides sideways and back.
    private static void Shutter(Transform run, int i, float z, float period, float phase, Mats m)
    {
        Transform wall = Holder(run, "Security Wall " + (i + 1), new Vector3(0f, 0f, z), z + 0.4f);
        ForestBuildKit.Slab("Wall (left)", wall, -4.2f, -1.2f, -0.4f, 0.4f, 0f, 3.6f, m.steel);
        ForestBuildKit.Slab("Wall (right)", wall, 1.2f, 4.2f, -0.4f, 0.4f, 0f, 3.6f, m.steel);
        ForestBuildKit.Slab("Wall (top)", wall, -1.2f, 1.2f, -0.4f, 0.4f, 2.8f, 3.6f, m.steel);
        for (int side = -1; side <= 1; side += 2)
        {
            CityBuildKit.NoShadow(ForestBuildKit.Box("Warning Stripe", wall, new Vector3(side * 2.7f, 3.2f, -0.41f),
                new Vector3(3f, 0.25f, 0.02f), m.stripe, false));
            CityBuildKit.NoShadow(ForestBuildKit.Primitive(PrimitiveType.Sphere, "Warning Lamp", wall, new Vector3(side * 1.5f, 3.3f, -0.45f),
                Vector3.one * 0.22f, Quaternion.identity, m.beacon));
        }
        Transform door = ForestBuildKit.New("Shutter " + (i + 1), run).transform;
        door.localPosition = new Vector3(0f, 0f, z);
        Rigidbody body = Undo.AddComponent<Rigidbody>(door.gameObject);
        body.isKinematic = true;
        body.useGravity = false;
        var solid = Undo.AddComponent<BoxCollider>(door.gameObject);
        solid.center = new Vector3(0f, 1.4f, 0f);
        solid.size = new Vector3(2.4f, 2.8f, 0.4f);
        ForestBuildKit.Box("Door", door, new Vector3(0f, 1.4f, 0f), new Vector3(2.4f, 2.8f, 0.4f), m.shutter, false);
        for (int k = 0; k < 4; k++)
            CityBuildKit.NoShadow(ForestBuildKit.Box("Shutter Slat", door, new Vector3(0f, 0.5f + k * 0.6f, -0.21f),
                new Vector3(2.3f, 0.06f, 0.02f), m.steel, false));
        for (int side = -1; side <= 1; side += 2)
            ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Wheel", door, new Vector3(0f, 1.4f, side * 0.24f),
                new Vector3(0.9f, 0.04f, 0.9f), Quaternion.Euler(90f, 0f, 0f), m.gold);
        CityMover mover = Undo.AddComponent<CityMover>(door.gameObject);
        mover.Configure(CityMover.Mode.Gate, new Vector3(2.5f, 0f, 0f), period, phase, 0.38f);
        EditorUtility.SetDirty(mover);
    }

    // ---------- 3 the gondolas ----------

    // A window-cleaning gondola deck (vanishes and comes back on the trap clock), hung from the davit
    // beam above. CityBlinkFloor sits on the holder: deck, rails and cables go together.
    private static void Gondola(Transform run, int i, Vector3 at, Mats m)
    {
        Transform g = ForestBuildKit.New("Gondola " + (i + 1), run).transform;
        g.localPosition = at;
        ForestBuildKit.Box("Deck", g, new Vector3(0f, -0.15f, 0f), new Vector3(2.2f, 0.3f, 2.2f), m.gondola);
        CityBuildKit.NoShadow(ForestBuildKit.Box("Deck Rim", g, new Vector3(0f, 0.008f, 0f), new Vector3(2.0f, 0.016f, 2.0f), m.edge, false));
        // Low rails on the sides only (not across the way), no collider: they never stop a jump.
        for (int side = -1; side <= 1; side += 2)
        {
            ForestBuildKit.Box("Rail", g, new Vector3(side * 1.05f, 0.9f, 0f), new Vector3(0.06f, 0.06f, 2.2f), m.steel, false);
            for (int post = -1; post <= 1; post += 2)
                ForestBuildKit.Box("Rail Post", g, new Vector3(side * 1.05f, 0.45f, post * 1.05f), new Vector3(0.06f, 0.9f, 0.06f), m.steel, false);
            ForestBuildKit.Box("Cable", g, new Vector3(side * 1.05f, 4.95f, 0f), new Vector3(0.04f, 8.1f, 0.04f), m.steel, false);
        }
        CityBlinkFloor blink = Undo.AddComponent<CityBlinkFloor>(g.gameObject);
        // 2026-12-08 ("more time needed to get through"): there 72% of a 4 s period (was 62% of 3 s),
        // each next gondola 1.12 s later (was 0.48 s) - about 1.8 s to jump from one to the next.
        blink.Configure(4f, Mathf.Repeat(-0.28f * i, 1f), 0.72f);
        EditorUtility.SetDirty(blink);
    }

    // The beam the gondolas hang from, on arms standing at the edges of the two roofs.
    private static void Davit(Transform run, float z0, float z1, Mats m)
    {
        ForestBuildKit.Box("Davit Beam", run, new Vector3(0f, 9.1f, (z0 + z1) * 0.5f), new Vector3(4.8f, 0.25f, z1 - z0 + 0.6f), m.girder, false);
        foreach (float z in new[] { z0, z1 })
        {
            Transform arm = Holder(run, "Davit Arm", new Vector3(0f, 0f, z), z + 1f);
            for (int side = -1; side <= 1; side += 2)
                ForestBuildKit.Box("Post", arm, new Vector3(side * 2.3f, 4.6f, 0f), new Vector3(0.3f, 9.2f, 0.3f), m.girder, false);
        }
    }

    // ---------- 4 the skybridge and the vault tower ----------

    private static void Skybridge(Transform run, float z0, float z1, Mats m)
    {
        for (float z = z0; z < z1 - 0.01f; z += Piece)
        {
            float end = Mathf.Min(z + Piece, z1);
            Transform piece = Holder(run, "Skybridge", new Vector3(0f, 0f, (z + end) * 0.5f), end);
            float d = end - z;
            ForestBuildKit.Box("Deck", piece, new Vector3(0f, -0.2f, 0f), new Vector3(3.6f, 0.4f, d), m.steel);
            CityBuildKit.NoShadow(ForestBuildKit.Box("Runner", piece, new Vector3(0f, 0.008f, 0f), new Vector3(1.2f, 0.016f, d), m.edge, false));
            for (int side = -1; side <= 1; side += 2)
            {
                ForestBuildKit.Box("Glass Side", piece, new Vector3(side * 1.75f, 0.6f, 0f), new Vector3(0.06f, 1.2f, d), m.glass);
                ForestBuildKit.Box("Hand Rail", piece, new Vector3(side * 1.75f, 1.22f, 0f), new Vector3(0.1f, 0.06f, d), m.gold, false);
                ForestBuildKit.Box("Arch Post", piece, new Vector3(side * 1.8f, 1.6f, -d * 0.5f + 0.05f), new Vector3(0.12f, 3.2f, 0.12f), m.steel, false);
            }
            ForestBuildKit.Box("Arch Top", piece, new Vector3(0f, 3.2f, -d * 0.5f + 0.05f), new Vector3(3.72f, 0.12f, 0.12f), m.steel, false);
        }
    }

    // The tower: the body down to the street under the terrace, the upper tower behind it with the
    // giant round vault door on its face, a beacon on top. Only the upper tower is solid (the
    // terrace floor is a Floor run piece).
    private static void VaultTower(Transform city, Mats m)
    {
        Transform tower = ForestBuildKit.New("Vault Tower", city).transform;
        Building(tower, "Tower Base", -11f, 11f, 89f, 115f, null, "building-skyscraper-c");
        CityBuildKit.Fitted(tower, CityBuildKit.CityFolder, "building-skyscraper-c", new Vector3(0f, 0f, 106f), new Vector3(22f, 46f, 18f), 180f, false);
        CityBuildKit.Solid(tower, "Tower Face (solid)", new Vector3(0f, 23f, 106f), new Vector3(22f, 46f, 18f));
        // The giant vault door on the face (towards the start).
        float face = TowerFront - 0.1f;
        CityBuildKit.NoShadow(ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Vault Door Ring", tower, new Vector3(0f, 14f, face),
            new Vector3(17f, 0.2f, 17f), Quaternion.Euler(90f, 0f, 0f), m.gold));
        CityBuildKit.NoShadow(ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Vault Door", tower, new Vector3(0f, 14f, face - 0.25f),
            new Vector3(15f, 0.2f, 15f), Quaternion.Euler(90f, 0f, 0f), m.vault));
        CityBuildKit.NoShadow(ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Vault Hub", tower, new Vector3(0f, 14f, face - 0.55f),
            new Vector3(3f, 0.25f, 3f), Quaternion.Euler(90f, 0f, 0f), m.gold));
        for (int k = 0; k < 3; k++)
        {
            GameObject spoke = ForestBuildKit.Box("Vault Spoke", tower, new Vector3(0f, 14f, face - 0.45f), new Vector3(11f, 0.5f, 0.15f), m.gold, false);
            spoke.transform.localRotation = Quaternion.Euler(0f, 0f, k * 60f);
            CityBuildKit.NoShadow(spoke);
        }
        for (int k = 0; k < 8; k++)
        {
            float a = k * Mathf.PI / 4f;
            CityBuildKit.NoShadow(ForestBuildKit.Primitive(PrimitiveType.Sphere, "Vault Bolt", tower,
                new Vector3(Mathf.Cos(a) * 6.6f, 14f + Mathf.Sin(a) * 6.6f, face - 0.4f), Vector3.one * 0.8f, Quaternion.identity, m.gold));
        }
        // Beacon and floodlights.
        CityBuildKit.NoShadow(ForestBuildKit.Primitive(PrimitiveType.Sphere, "Beacon", tower, new Vector3(0f, 48f, 106f), Vector3.one * 2.4f,
            Quaternion.identity, m.beacon));
        CityBuildKit.Point(tower, new Vector3(0f, 49f, 106f), new Color(1f, 0.25f, 0.2f), 30f, 3f);
        CityBuildKit.Point(tower, new Vector3(-6f, 3f, 93f), new Color(1f, 0.85f, 0.55f), 22f, 2.6f);
        CityBuildKit.Point(tower, new Vector3(6f, 3f, 93f), new Color(1f, 0.85f, 0.55f), 22f, 2.6f);
    }

    private static TreasureChestFx Treasure(Transform run, Vector3 at)
    {
        GameObject chest = ForestBuildKit.Scaled(run, PlatformerFolder, "chest", at, 1.3f, 180f);
        GameObject host = ForestBuildKit.New(TreasureFxBuilder.HostName, run);
        host.transform.localPosition = at;
        return TreasureFxBuilder.Add(host, chest != null ? chest.transform : host.transform, ForestBuildKit.UndoName);
    }

    // ---------- the city ----------

    // A building body under a roof: from the street up to just under the roof slab (no collider).
    private static void Building(Transform parent, string name, float x0, float x1, float z0, float z1,
        System.Random random, string model = null)
    {
        model ??= Towers[random.Next(Towers.Length)];
        GameObject body = CityBuildKit.Fitted(parent, CityBuildKit.CityFolder, model, new Vector3((x0 + x1) * 0.5f, Street, (z0 + z1) * 0.5f),
            new Vector3(x1 - x0, -0.5f - Street, z1 - z0), 0f, false);
        if (body != null) body.name = name;
    }

    // Streets far below, neighbouring rooftops a little lower than the run, towers all around and
    // a far skyline (no colliders).
    private static void City(Transform city, System.Random random, Mats m)
    {
        ForestBuildKit.Slab("Street Level", city, -260f, 260f, -200f, 320f, Street - 0.5f, Street, m.street, false);
        Transform lines = ForestBuildKit.New("Road Lines", city).transform;
        foreach (float x in new[] { -16f, 16f, -48f, 48f })
            for (float z = -180f; z < 300f; z += 6f)
                ForestBuildKit.Box("Road Line", lines, new Vector3(x, Street + 0.006f, z), new Vector3(0.2f, 0.012f, 3f), m.paint, false);
        foreach (float z in new[] { -18f, 64f, 128f })
            for (float x = -240f; x < 240f; x += 6f)
                ForestBuildKit.Box("Road Line", lines, new Vector3(x, Street + 0.006f, z), new Vector3(3f, 0.012f, 0.2f), m.paint, false);
        for (int i = 0; i < 8; i++)
            CityBuildKit.Point(city, new Vector3(i % 2 == 0 ? -16f : 16f, Street + 6f, -10f + i * 16f), new Color(1f, 0.8f, 0.45f), 26f, 2f);

        // Blocks along the run: tops from under the roofs (rooftops to look across) to well above.
        Transform blocks = ForestBuildKit.New("Blocks", city).transform;
        for (int side = -1; side <= 1; side += 2)
            for (float z = -26f; z < 150f; z += 13f)
            {
                float x = side * (21f + (float)random.NextDouble() * 4f);
                float width = 9f + (float)random.NextDouble() * 4f;
                bool tall = random.NextDouble() < 0.35;
                float top = tall ? 12f + (float)random.NextDouble() * 30f : -2f - (float)random.NextDouble() * 10f;
                string model = tall ? Towers[random.Next(Towers.Length)] : "low-detail-building-" + (char)('a' + random.Next(14));
                CityBuildKit.Fitted(blocks, CityBuildKit.CityFolder, model, new Vector3(x, Street, z), new Vector3(width, top - Street, width),
                    random.Next(4) * 90f, false);
                if (!tall && random.NextDouble() < 0.6)
                {
                    bool tank = random.NextDouble() < 0.5;
                    CityBuildKit.Fitted(blocks, CityBuildKit.CityFolder, tank ? "water-tower" : "solar-panel-landscape-group",
                        new Vector3(x - side * 2f, top, z + 1.5f), tank ? new Vector3(2.4f, 5f, 2.4f) : new Vector3(3f, 1f, 2.6f), 0f, false);
                }
            }
        // Lower rooftops right beside the course (the run looks like one roof among many).
        for (int side = -1; side <= 1; side += 2)
            foreach (float z in new[] { -2f, 17f, 43f, 64f, 83f })
            {
                float top = -3f - (float)random.NextDouble() * 6f;
                CityBuildKit.Fitted(blocks, CityBuildKit.CityFolder, "low-detail-building-" + (char)('a' + random.Next(14)),
                    new Vector3(side * 11f, Street, z), new Vector3(6f, top - Street, 9f), random.Next(4) * 90f, false);
            }
        // Taller towers framing the vault tower, and a far skyline ring.
        Transform skyline = ForestBuildKit.New("Skyline", city).transform;
        for (int k = 0; k < 6; k++)
        {
            float x = (k % 2 == 0 ? -1f : 1f) * (26f + k * 6f);
            CityBuildKit.Fitted(skyline, CityBuildKit.CityFolder, Towers[random.Next(Towers.Length)], new Vector3(x, Street, 130f + k * 12f),
                new Vector3(16f, 70f + k * 8f + (float)random.NextDouble() * 20f, 16f), random.Next(4) * 90f, false);
        }
        for (int i = 0; i < 36; i++)
        {
            float a = i * Mathf.PI * 2f / 36f;
            float r = 170f + (float)random.NextDouble() * 60f;
            var at = new Vector3(Mathf.Sin(a) * r, Street, 50f + Mathf.Cos(a) * r);
            string name = random.NextDouble() < 0.4 ? Towers[random.Next(Towers.Length)] : "low-detail-building-" + (char)('a' + random.Next(14));
            CityBuildKit.Fitted(skyline, CityBuildKit.CityFolder, name, at, new Vector3(20f, 50f + (float)random.NextDouble() * 60f, 20f),
                random.Next(4) * 90f, false);
        }
    }
}
