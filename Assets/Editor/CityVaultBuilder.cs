using UnityEditor;
using UnityEngine;

// Menu: NaWaBa > 도시 움직이는 보물고 만들기 (Stage_CityVault)
// Region 4 (도시, code region 3), game 4 - the last city game. First run copies a forest stage to
// Assets/Scenes/Stage4/Stage_CityVault, swaps the controller for CityVaultStageController and
// registers it last among the city games. Every run (re)builds "CityVault (built)": a run over the
// rooftops (2026-12-03 피드백: "빌딩 옥상에서, 금고 빌딩으로 달려가는 느낌") from the player's spot
// to the vault tower, 60 m above the streets at dusk. 2026-12-28 (user: longer, not one straight line;
// then: no forks - ONE route, but not a simple one): seven legs that turn at every corner roof, each
// with its own way of moving, going down and up on the way. One checkpoint, about half way.
//   1 ahead   a girder crossed by crane containers, then scaffolding zigzagging down 2.4 m
//   2 right   a ledge and signs on the side of a tower, climbing 3.2 m
//   3 ahead   a security roof: shutters left, right, left
//   (corner roof = the checkpoint)
//   4 left    gondolas vanishing in turn, a rest deck, then more of them climbing 2 m
//   5 ahead   a crane platform gliding forward, then one gliding sideways
//   6 left    a ramp 3 m up, a narrow roof with containers and a shutter
//   7 ahead   the skybridge to the vault tower's terrace.
// Each leg is a frame turned its own way whose local z is the distance along the whole run (metres
// from the start), so every piece is placed by that distance and falls by it (CityCollapse). Inside a
// leg the route only goes forward or sideways. A corner roof stays whole until it has been left.
// The buildings are the Kenney city prefabs in their own proportions (CityTowerKit, 2026-12-28).
// Containers, shutters and gondolas run on the shared trap clock, the crane platforms on
// ClimbMover's (the player rides along). The city below and around has no colliders.
public static class CityVaultBuilder
{
    private const string StageTitle = "도시 4 · 움직이는 보물고";
    private const string RootName = "CityVault (built)";
    private const string DialogTitle = "NaWaBa · 도시 움직이는 보물고";
    private const string PlatformerFolder = "Assets/Prefabs/3D_Back/New Folder";
    private const float Piece = 2f;           // walking pieces fall one by one
    private const float Street = -60f;        // the street far below the roofs
    private const float TowerFront = 254f;    // the vault tower's face (the terrace is in front of it)
    private const float Far = 157f;           // the tower was built for a 97 m run: its shift along leg 7
    private const float Corner = 10f;         // the corner roofs are squares of this size
    private const float Rise = 3f;            // the ramp of leg 6 climbs this much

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

        baseHeight = root.transform.position.y;
        // Where each leg leaves its roof (x, height, z from the start), its heading and the distance there.
        int legCount = LegFrom.Length;
        Transform[] leg = new Transform[legCount], under = new Transform[legCount];
        for (int i = 0; i < legCount; i++)
        {
            leg[i] = Leg(run, i);
            under[i] = Leg(city, i);
        }

        // ---- the start roof ----
        Building(city, "Building A", -8f, 8f, -6f, 4f, random);
        Floor(run, "Start Roof", -8f, 8f, -6f, 4f, m, true, true);
        Prop(run, "water-tower", new Vector3(-6f, 0f, -4.5f), new Vector3(2.2f, 4.5f, 2.2f), -4f);
        Prop(run, "solar-panel-landscape-group", new Vector3(5.6f, 0f, -4.4f), new Vector3(2.6f, 0.9f, 2.4f), -4f);
        Prop(run, "detail-tank-large", new Vector3(6.4f, 0f, 2.4f), new Vector3(2f, 1.3f, 2f), 4f);
        Prop(run, "chimney-small", new Vector3(-3.6f, 0f, -5.1f), new Vector3(0.7f, 1.8f, 0.7f), -4f);
        Prop(run, "planter", new Vector3(-6.7f, 0f, 1.4f), new Vector3(1.5f, 0.8f, 1.1f), 2f);
        Prop(run, "construction-light", new Vector3(-2f, 0f, 3.3f), new Vector3(0.4f, 1.1f, 0.4f), 4f);
        Prop(run, "construction-light", new Vector3(2f, 0f, 3.3f), new Vector3(0.4f, 1.1f, 0.4f), 4f);

        // ---- leg 1: the girder and the crane containers, then scaffolding down to roof B ----
        Transform a = leg[0];
        Girder(a, 4f, 24f, m);
        Container(a, under[0], 0, 9f, 4.2f, 0f, m);
        Container(a, under[0], 1, 14.5f, 3.6f, 0.3f, m);
        Container(a, under[0], 2, 20f, 4.6f, 0.6f, m);
        Boards(a, 0.4f, 4.4f, 24.8f, 27.2f, -0.8f, m);
        Boards(a, 2.2f, 4.4f, 28f, 32f, -1.6f, m);
        Boards(a, -1.5f, 4.4f, 32.8f, 35.2f, -2.4f, m);
        Boards(a, -1.5f, 0.7f, 36f, 42f, -2.4f, m);
        CityTowerKit.Plot(under[0], "Building (under the scaffold)", -4.6f, 4.6f, 24.6f, 40.5f, Street, LowRoof, random);
        CornerRoof(leg[1], under[1], "Roof B", 52f, 1, 2.2f, m, random);

        // ---- leg 2: along the side of a tower, over its ledge and signs, climbing ----
        a = leg[1];
        // Three buildings side by side, their fronts on the ledge; a flat invisible wall in front of them.
        CityTowerKit.Plot(a, "Ledge Tower", TowerSide - 8.4f, TowerSide, 53f, 79f, Street - (a.position.y - baseHeight), 9f, random,
            new[] { "building-skyscraper-a", "building-skyscraper-d", "building-skyscraper-b" }, 90f);
        CityBuildKit.Solid(a, "Ledge Tower (solid)", new Vector3(TowerSide - 1.5f, (Street + 9f) * 0.5f, 66f), new Vector3(3f, 9f - Street, 26f));
        Boards(a, TowerSide, -0.2f, 52f, 57f, 0f, m, false);
        Sign(a, 0.2f, 2.6f, 57.8f, 60.4f, 0.7f, m);
        Boards(a, TowerSide, -0.2f, 61.4f, 65f, 1.4f, m, false);
        Sign(a, 0.2f, 2.6f, 66f, 68.6f, 2f, m);
        Sign(a, TowerSide, 0.6f, 69.6f, 72.2f, 2.6f, m);
        Boards(a, TowerSide, -0.2f, 73.2f, 80f, 3.2f, m, false);
        CornerRoof(leg[2], under[2], "Roof C", 90f, -1, 4f, m, random);

        // ---- leg 3: the security roof, its doors on alternate sides ----
        Building(under[2], "Security Building", -4f, 4f, 90f, 112f, random);
        Floor(leg[2], "Security Roof", -4f, 4f, 90f, 112f, m, true, false);
        Shutter(leg[2], 0, 95f, -2f, 3.4f, 0.25f, m);
        Shutter(leg[2], 1, 101f, 2f, 3.1f, 0.55f, m);
        Shutter(leg[2], 2, 107f, -2f, 2.8f, 0.85f, m);

        // ---- roof D: the checkpoint ----
        CornerRoof(leg[3], under[3], "Roof D", 122f, -1, 2.6f, m, random);
        Prop(leg[3], "detail-tank-large", new Vector3(3.6f, 0f, 113.6f), new Vector3(1.4f, 2f, 1.4f), 122f);
        CityLamp checkpoint = CityBuildKit.PostLamp(leg[3], "Checkpoint", new Vector3(0f, 0f, 117f), 3f, m.steel, true,
            new Color(0.35f, 1f, 0.5f), false);

        // ---- leg 4: gondolas, a fixed deck to rest on, then gondolas climbing to roof E ----
        a = leg[3];
        for (int i = 0; i < 4; i++) Gondola(a, i, new Vector3(i % 2 == 0 ? -1f : 1f, 0f, 123.1f + i * 3.2f), m);
        Boards(a, -1.6f, 1.6f, 134.8f, 138.4f, 0f, m);
        for (int i = 0; i < 4; i++) Gondola(a, i + 4, new Vector3(i % 2 == 0 ? -1f : 1f, 0.4f + i * 0.4f, 139.5f + i * 3.2f), m);
        Davit(a, 121.2f, 151.8f, m);
        CityTowerKit.Plot(under[3], "Building (under the rest deck)", -4.4f, 4.4f, 132f, 141f, Street - (under[3].position.y - baseHeight), LowRoof, random);
        CornerRoof(leg[4], under[4], "Roof E", 161f, 1, 2.2f, m, random);

        // ---- leg 5: a crane platform going forward, then one going sideways ----
        a = leg[4];
        Ferry(a, 1, new Vector3(0f, 0f, 167.5f), new Vector3(0f, 0f, 4f), 8f, 0.75f, m);
        Boards(a, -1.6f, 1.6f, 174f, 177f, 0f, m);
        Ferry(a, 2, new Vector3(3f, 0f, 179.5f), new Vector3(3f, 0f, 0f), 7f, 0.25f, m);
        Boards(a, 4.4f, 7.6f, 182f, 188f, 0f, m);
        CityTowerKit.Plot(under[4], "Building (under the crane decks)", -5f, 8.5f, 171f, 187f, Street - (under[4].position.y - baseHeight), LowRoof, random);
        CornerRoof(leg[5], under[5], "Roof F", 198f, -1, 2.5f, m, random);

        // ---- leg 6: a ramp up to a narrow roof with containers and a shutter ----
        a = leg[5];
        Ramp(a, 198f, 204f, 2.5f, m);
        Transform high = ForestBuildKit.New("High", a).transform;
        high.localPosition = Vector3.up * Rise;
        Building(under[5], "Building G (ramp)", -2.5f, 2.5f, 198f, 204f, random);
        Building(high, "Building G", -2.5f, 2.5f, 204f, 222f, random);
        Floor(high, "Narrow Roof", -2.5f, 2.5f, 204f, 222f, m, false, false);
        Container(high, high, 3, 208f, 4.4f, 0.1f, m);
        Shutter(high, 3, 213f, 1.2f, 3f, 0.4f, m);
        Container(high, high, 4, 218f, 3.9f, 0.55f, m);
        CornerRoof(leg[6], under[6], "Roof G", 232f, 1, 1.8f, m, random);

        // ---- leg 7: the skybridge and the vault tower ----
        a = leg[6];
        Skybridge(a, 232f, 246f, m);
        VaultTower(under[6], m, random);
        Floor(a, "Vault Terrace", -11f, 11f, 246f, TowerFront, m, true, false);
        ForestBuildKit.Box("Treasure Pedestal", a, new Vector3(0f, 0.2f, 249.5f), new Vector3(2.4f, 0.4f, 2.4f), m.edge);
        TreasureChestFx fx = Treasure(a, new Vector3(0f, 0.4f, 249.5f));

        City(city, random, m);
        float[][] lampZ =
        {
            new[] { -2f, 14f, 32f }, new[] { 47f, 66f }, new[] { 85f, 104f }, new[] { 117f, 136f },
            new[] { 156f, 178f }, new[] { 193f, 213f }, new[] { 227f, 239f },
        };
        for (int i = 0; i < legCount; i++)
            foreach (float z in lampZ[i])
                CityBuildKit.Point(leg[i], new Vector3(0f, i == 5 && z > 200f ? 4f + Rise : 4f, z), new Color(1f, 0.78f, 0.5f), 14f, 1.6f);

        var so = new SerializedObject(stage);
        so.FindProperty("runFrame").objectReferenceValue = run;
        so.FindProperty("treasure").objectReferenceValue = fx;
        so.FindProperty("checkpoint").objectReferenceValue = checkpoint;
        so.FindProperty("checkpointAlong").floatValue = LegTo[2];
        so.FindProperty("checkpointReach").floatValue = 7.5f;
        CityBuildKit.SetArray(so.FindProperty("legs"), leg);
        SetFloats(so.FindProperty("legFrom"), LegFrom);
        SetFloats(so.FindProperty("legTo"), LegTo);
        so.ApplyModifiedProperties();
        // Dusk: a low warm sun from behind the start, lighting the vault tower's face.
        var dusk = new Color(0.46f, 0.38f, 0.48f);
        CityBuildKit.Look(new Color(0.44f, 0.4f, 0.48f), new Color(1f, 0.72f, 0.48f), 0.95f, new Vector3(14f, 15f, 0f), dusk, 0.0032f);
        // The run is twice as long as the copied camera saw (100 m): the tower must show from the start.
        foreach (ClimbCameraController follow in Object.FindObjectsByType<ClimbCameraController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            Camera camera = follow.GetComponent<Camera>();
            if (camera == null) continue;
            Undo.RecordObject(camera, ForestBuildKit.UndoName);
            camera.farClipPlane = Mathf.Max(camera.farClipPlane, 400f);
        }

        ForestBuildKit.Finish(root,
            "움직이는 보물고(옥상 달리기)를 만들고 씬을 저장했습니다.\n" + CityBuildKit.SceneFolder + "/Stage_CityVault.unity\n\n" +
            "· 해 질 녘 도시 60 m 위: 금고 빌딩 테라스의 보물상자까지 약 250 m, 갈림길 없는 한 길이 옥상마다 꺾임(7구간)\n" +
            "· 1 컨테이너 철골 → 비계로 내려가기 · 2 건물 난간과 간판을 타고 오르기 · 3 문이 좌우로 엇갈린 셔터 옥상\n" +
            "· 4 사라지는 곤돌라(뒤쪽은 점점 높아짐) · 5 앞으로·옆으로 움직이는 크레인 발판 · 6 경사로와 컨테이너·셔터 · 7 스카이브리지\n" +
            "· 셔터 옥상 다음 모퉁이 옥상 = 체크포인트\n" +
            "· 시작부터 앞쪽(조금 왼쪽)에 금고 빌딩(큰 금색 금고 문·꼭대기 불빛)이 보임\n" +
            "· 지나온 옥상은 5 m 뒤에서 무너짐(쫓아오지 않음), 떨어지면 처음부터(체크포인트를 지났으면 그 옥상부터)·바닥 복구, 시간 제한 없음\n" +
            "· 난이도: 컨테이너·셔터·곤돌라 속도 City Vault Speed (쉬움 0.8 · 보통 1 · 어려움 1.2)\n" +
            "· 도시의 마지막 게임: 보물상자를 열면 지역 결과 화면", DialogTitle);
    }

    // ---------- legs and corner roofs ----------

    // The distance along the run where each leg's way begins and ends; between them is a corner roof.
    private static readonly float[] LegFrom = { -6f, 52f, 90f, 122f, 161f, 198f, 232f };
    private static readonly float[] LegTo = { 42f, 80f, 112f, 151f, 188f, 222f, 254f };
    // Where each leg leaves its roof, seen from the start (x right, y up, z ahead), and its heading.
    private static readonly Vector3[] LegAt =
    {
        new Vector3(0f, 0f, -6f), new Vector3(5f, -2.4f, 47f), new Vector3(38f, 0.8f, 52f), new Vector3(33f, 0.8f, 79f),
        new Vector3(-1f, 2.8f, 84f), new Vector3(0f, 2.8f, 116f), new Vector3(-29f, 2.8f + Rise, 121f),
    };
    private static readonly float[] LegYaw = { 0f, 90f, 0f, -90f, 0f, -90f, 0f };
    private const float LowRoof = -14f;       // roofs under the scaffolds: below the height a fall counts at
    private const float TowerSide = -1.8f;    // leg 2: the face of the tower the ledge and signs are on
    private static float baseHeight;

    // A frame facing the leg's way, placed so its local z is the distance along the run.
    private static Transform Leg(Transform parent, int i)
    {
        Transform leg = ForestBuildKit.New("Leg " + (i + 1), parent).transform;
        Quaternion turn = Quaternion.Euler(0f, LegYaw[i], 0f);
        leg.localRotation = turn;
        leg.localPosition = LegAt[i] - turn * new Vector3(0f, 0f, LegFrom[i]);
        return leg;
    }

    private static void SetFloats(SerializedProperty array, float[] values)
    {
        array.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++) array.GetArrayElementAtIndex(i).floatValue = values[i];
    }

    // A square roof where the run turns, in the frame of the leg that leaves it at
    // "exit" (z). enterSide: the player comes in over the right (1) or left (-1) edge. The far edges
    // have parapets, the leaving edge too beside the way out (exitHalf). It falls once it is left.
    private static void CornerRoof(Transform leg, Transform under, string name, float exit, int enterSide, float exitHalf,
        Mats m, System.Random random)
    {
        const float h = Corner * 0.5f;
        float z0 = exit - Corner;
        Building(under, name + " Building", -h, h, z0, exit, random);
        for (int x = -1; x <= 1; x += 2)
            for (int z = -1; z <= 1; z += 2)
            {
                Transform piece = Holder(leg, name, new Vector3(x * h * 0.5f, 0f, exit - h + z * h * 0.5f), exit);
                ForestBuildKit.Box("Slab", piece, new Vector3(0f, -0.25f, 0f), new Vector3(h, 0.5f, h), m.roof);
            }
        RoofEdge(leg, new Vector3(-enterSide * (h - 0.15f), 0f, exit - h), new Vector2(0.3f, Corner), exit, m);
        RoofEdge(leg, new Vector3(0f, 0f, z0 + 0.15f), new Vector2(Corner - 0.6f, 0.3f), exit, m);
        CornerProps(leg, exit, enterSide, exitHalf, random);
        float beside = h - exitHalf;
        if (beside < 0.5f) return;
        for (int side = -1; side <= 1; side += 2)
            RoofEdge(leg, new Vector3(side * (exitHalf + beside * 0.5f), 0f, exit - 0.15f), new Vector2(beside - 0.6f, 0.3f), exit, m);
    }

    // Things standing in the corners of a roof, away from the way over it: a big one in the far back
    // corner (solid), small ones beside the way out.
    private static void CornerProps(Transform leg, float exit, int enterSide, float exitHalf, System.Random random)
    {
        float back = exit - Corner + 1.5f, far = -enterSide * 3.4f;
        switch (random.Next(4))
        {
            case 0: Prop(leg, "water-tower", new Vector3(far, 0f, back), new Vector3(1.9f, 4.4f, 1.9f), exit, true); break;
            case 1: Prop(leg, "detail-tank-large", new Vector3(far, 0f, back), new Vector3(2.2f, 1.4f, 2.2f), exit, true); break;
            case 2: Prop(leg, "chimney-large", new Vector3(far, 0f, back), new Vector3(1.8f, 2.8f, 1.8f), exit, true); break;
            default: Prop(leg, "solar-panel-landscape-group", new Vector3(far, 0f, back), new Vector3(2.4f, 0.8f, 2f), exit, true); break;
        }
        Prop(leg, "chimney-small", new Vector3(enterSide * 4.3f, 0f, exit - Corner + 0.7f), new Vector3(0.6f, 1.6f, 0.6f), exit);
        if (exitHalf > 3f) return;
        Prop(leg, random.Next(2) == 0 ? "planter" : "dumpster", new Vector3(-enterSide * 4.1f, 0f, exit - 1f), new Vector3(1.1f, 0.8f, 1.1f), exit);
        Prop(leg, "construction-light", new Vector3(exitHalf + 0.35f, 0f, exit - 0.55f), new Vector3(0.36f, 1f, 0.36f), exit);
        Prop(leg, "construction-light", new Vector3(-exitHalf - 0.35f, 0f, exit - 0.55f), new Vector3(0.36f, 1f, 0.36f), exit);
    }

    private static void RoofEdge(Transform leg, Vector3 at, Vector2 size, float along, Mats m)
    {
        Transform edge = Holder(leg, "Roof Edge", at, along);
        ForestBuildKit.Box("Parapet", edge, new Vector3(0f, 0.35f, 0f), new Vector3(size.x, 0.7f, size.y), m.parapet);
        CityBuildKit.NoShadow(ForestBuildKit.Box("Parapet Cap", edge, new Vector3(0f, 0.72f, 0f), new Vector3(size.x, 0.04f, size.y), m.edge, false));
    }

    // A sloping deck from height 0 up to Rise, in pieces.
    private static void Ramp(Transform run, float z0, float z1, float half, Mats m)
    {
        float slope = Rise / (z1 - z0);
        float angle = Mathf.Atan(slope) * Mathf.Rad2Deg;
        for (float z = z0; z < z1 - 0.01f; z += Piece)
        {
            float end = Mathf.Min(z + Piece, z1), mid = (z + end) * 0.5f;
            Transform piece = Holder(run, "Ramp", new Vector3(0f, (mid - z0) * slope, mid), end);
            piece.localRotation = Quaternion.Euler(-angle, 0f, 0f);
            float d = (end - z) / Mathf.Cos(angle * Mathf.Deg2Rad);
            ForestBuildKit.Box("Deck", piece, new Vector3(0f, -0.15f, 0f), new Vector3(half * 2f, 0.3f, d), m.steel);
            for (int side = -1; side <= 1; side += 2)
                CityBuildKit.NoShadow(ForestBuildKit.Box("Hazard Edge", piece, new Vector3(side * (half - 0.08f), 0.01f, 0f),
                    new Vector3(0.12f, 0.02f, d), m.stripe, false));
        }
    }

    // ---------- scaffolding, signs and crane platforms ----------

    // Steel boards at a height, cut into pieces that fall behind the player; open at the sides.
    // "poles" = standing on scaffold pipes from the street (they fall with the last piece).
    private static void Boards(Transform run, float x0, float x1, float z0, float z1, float y, Mats m, bool poles = true)
    {
        if (poles)
        {
            Transform frame = Holder(run, "Scaffold Pipes", new Vector3((x0 + x1) * 0.5f, y, (z0 + z1) * 0.5f), z1);
            for (int side = -1; side <= 1; side += 2)
                for (int end = -1; end <= 1; end += 2)
                    ForestBuildKit.Box("Pipe", frame, new Vector3(side * ((x1 - x0) * 0.5f - 0.2f), Street * 0.5f - 0.25f, end * ((z1 - z0) * 0.5f - 0.2f)),
                        new Vector3(0.12f, -Street, 0.12f), m.steel, false);
        }
        for (float z = z0; z < z1 - 0.01f; z += Piece)
        {
            float end = Mathf.Min(z + Piece, z1);
            Transform piece = Holder(run, "Boards", new Vector3((x0 + x1) * 0.5f, y, (z + end) * 0.5f), end);
            float w = x1 - x0, d = end - z;
            ForestBuildKit.Box("Deck", piece, new Vector3(0f, -0.12f, 0f), new Vector3(w, 0.24f, d), m.steel);
            for (int side = -1; side <= 1; side += 2)
                CityBuildKit.NoShadow(ForestBuildKit.Box("Hazard Edge", piece, new Vector3(side * (w * 0.5f - 0.08f), 0.01f, 0f),
                    new Vector3(0.12f, 0.02f, d), m.stripe, false));
        }
    }

    // The top of a big sign on the tower: one piece to jump onto.
    private static void Sign(Transform run, float x0, float x1, float z0, float z1, float y, Mats m)
    {
        Transform sign = Holder(run, "Sign", new Vector3((x0 + x1) * 0.5f, y, (z0 + z1) * 0.5f), z1);
        float w = x1 - x0, d = z1 - z0;
        ForestBuildKit.Box("Sign Top", sign, new Vector3(0f, -0.15f, 0f), new Vector3(w, 0.3f, d), m.gondola);
        ForestBuildKit.Box("Sign Face", sign, new Vector3(0f, -1.2f, 0f), new Vector3(w - 0.3f, 1.8f, 0.2f), m.gold, false);
        CityBuildKit.Symbol(sign, "Sign Mark", new Vector3(0f, -1.2f, -0.13f), Quaternion.Euler(0f, 180f, 0f), 1.5f, m.shutter, m.gold);
        // The arm that holds it to the tower.
        float arm = x0 - TowerSide;
        if (arm > 0.1f)
            ForestBuildKit.Box("Sign Arm", sign, new Vector3(-w * 0.5f - arm * 0.5f, -0.5f, 0f), new Vector3(arm, 0.14f, 0.14f), m.steel, false);
        CityBuildKit.NoShadow(ForestBuildKit.Box("Rim", sign, new Vector3(0f, 0.008f, 0f), new Vector3(w - 0.3f, 0.016f, d - 0.3f), m.edge, false));
    }

    // A platform hanging from a crane, gliding slowly forward or sideways; the player rides along
    // (ClimbMover; game players' PCs get its clock with the world message).
    private static void Ferry(Transform run, int i, Vector3 at, Vector3 travel, float period, float phase, Mats m)
    {
        Transform f = ForestBuildKit.New("Crane Platform " + i, run).transform;
        f.localPosition = at;
        ForestBuildKit.Box("Deck", f, new Vector3(0f, -0.15f, 0f), new Vector3(3.2f, 0.3f, 3f), m.girder);
        CityBuildKit.NoShadow(ForestBuildKit.Box("Rim", f, new Vector3(0f, 0.008f, 0f), new Vector3(2.9f, 0.016f, 2.7f), m.edge, false));
        for (int side = -1; side <= 1; side += 2)
            for (int end = -1; end <= 1; end += 2)
                ForestBuildKit.Box("Cable", f, new Vector3(side * 1.5f, 3.4f, end * 1.4f), new Vector3(0.05f, 7.1f, 0.05f), m.steel, false);
        float length = travel.magnitude * 2f + 4f;
        ForestBuildKit.Box("Crane Beam", run, at + Vector3.up * 7.1f, Mathf.Abs(travel.x) > Mathf.Abs(travel.z) ? new Vector3(length, 0.4f, 0.5f) : new Vector3(0.5f, 0.4f, length), m.girder, false);
        ForestBuildKit.Box("Crane Beam (cross)", run, at + new Vector3(0f, 7.3f, 0f), new Vector3(3.4f, 0.25f, 0.4f), m.girder, false);
        ClimbMover mover = Undo.AddComponent<ClimbMover>(f.gameObject);
        mover.Configure(run.TransformVector(travel), period, phase);
        EditorUtility.SetDirty(mover);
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

    // A roof prop that falls with its roof (no collider unless it stands well away from the run).
    private static void Prop(Transform run, string model, Vector3 bottom, Vector3 size, float along, bool solid = false)
    {
        Transform holder = Holder(run, "Roof Prop", bottom, along);
        CityBuildKit.Fitted(holder, CityBuildKit.CityFolder, model, Vector3.zero, size, 0f, solid);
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

    // A security wall across the roof with a doorway at doorX; a heavy shutter slides sideways and
    // back (towards the wider side of the wall).
    private static void Shutter(Transform run, int i, float z, float doorX, float period, float phase, Mats m)
    {
        Transform wall = Holder(run, "Security Wall " + (i + 1), new Vector3(0f, 0f, z), z + 0.4f);
        ForestBuildKit.Slab("Wall (left)", wall, -4.2f, doorX - 1.2f, -0.4f, 0.4f, 0f, 3.6f, m.steel);
        ForestBuildKit.Slab("Wall (right)", wall, doorX + 1.2f, 4.2f, -0.4f, 0.4f, 0f, 3.6f, m.steel);
        ForestBuildKit.Slab("Wall (top)", wall, doorX - 1.2f, doorX + 1.2f, -0.4f, 0.4f, 2.8f, 3.6f, m.steel);
        for (int side = -1; side <= 1; side += 2)
        {
            CityBuildKit.NoShadow(ForestBuildKit.Box("Warning Stripe", wall, new Vector3(side * 2.7f, 3.2f, -0.41f),
                new Vector3(3f, 0.25f, 0.02f), m.stripe, false));
            CityBuildKit.NoShadow(ForestBuildKit.Primitive(PrimitiveType.Sphere, "Warning Lamp", wall, new Vector3(doorX + side * 1.5f, 3.3f, -0.45f),
                Vector3.one * 0.22f, Quaternion.identity, m.beacon));
        }
        Transform door = ForestBuildKit.New("Shutter " + (i + 1), run).transform;
        door.localPosition = new Vector3(doorX, 0f, z);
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
        mover.Configure(CityMover.Mode.Gate, new Vector3(doorX > 0f ? -2.5f : 2.5f, 0f, 0f), period, phase, 0.38f);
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
            ForestBuildKit.Box("Cable", g, new Vector3(side * 1.05f, 4.95f - at.y * 0.5f, 0f), new Vector3(0.04f, 8.1f - at.y, 0.04f), m.steel, false);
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
    private static void VaultTower(Transform city, Mats m, System.Random random)
    {
        Transform tower = ForestBuildKit.New("Vault Tower", city).transform;
        // The terrace stands on its own buildings; behind it the bank: a broad middle that carries the
        // door, two slimmer towers beside it and a stepped crown.
        float street = Street - (tower.position.y - baseHeight), z = 106f + Far;
        CityTowerKit.Plot(tower, "Terrace Buildings", -11f, 11f, 89f + Far, 97f + Far, street, -0.5f, random);
        Material pale = CityTowerKit.Facade(0, true), sand = CityTowerKit.Facade(2, true);
        CityTowerKit.Tower(tower, Rect.MinMaxRect(-9.4f, z - 8.8f, 9.4f, z + 9f), street, 30f, "building-skyscraper-a", pale, random, 0f);
        for (int side = -1; side <= 1; side += 2)
            CityTowerKit.Tower(tower, Rect.MinMaxRect(side * 13f - 4.2f, z - 7f, side * 13f + 4.2f, z + 1.4f), street, 38f,
                "building-skyscraper-d", sand, random, 0f);
        CityTowerKit.Tower(tower, Rect.MinMaxRect(-6f, z - 5f, 6f, z + 7f), 29f, 46f, "building-skyscraper-a", sand, random, 0f);
        CityBuildKit.Solid(tower, "Tower Face (solid)", new Vector3(0f, 23f, 106f + Far), new Vector3(22f, 46f, 18f));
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
        CityBuildKit.NoShadow(ForestBuildKit.Primitive(PrimitiveType.Sphere, "Beacon", tower, new Vector3(0f, 48f, 106f + Far), Vector3.one * 2.4f,
            Quaternion.identity, m.beacon));
        CityBuildKit.Point(tower, new Vector3(0f, 49f, 106f + Far), new Color(1f, 0.25f, 0.2f), 30f, 3f);
        CityBuildKit.Point(tower, new Vector3(-6f, 3f, 93f + Far), new Color(1f, 0.85f, 0.55f), 22f, 2.6f);
        CityBuildKit.Point(tower, new Vector3(6f, 3f, 93f + Far), new Color(1f, 0.85f, 0.55f), 22f, 2.6f);
    }

    private static TreasureChestFx Treasure(Transform run, Vector3 at)
    {
        GameObject chest = ForestBuildKit.Scaled(run, PlatformerFolder, "chest", at, 1.3f, 180f);
        GameObject host = ForestBuildKit.New(TreasureFxBuilder.HostName, run);
        host.transform.localPosition = at;
        return TreasureFxBuilder.Add(host, chest != null ? chest.transform : host.transform, ForestBuildKit.UndoName);
    }

    // ---------- the city ----------

    // Seen from the start: the seven legs with their roofs and swinging loads, and the tower.
    private static readonly Rect[] Course =
    {
        Rect.MinMaxRect(-8f, -7f, 8f, 53f), Rect.MinMaxRect(4f, 38f, 44f, 58f), Rect.MinMaxRect(32f, 51f, 44f, 85f),
        Rect.MinMaxRect(-7f, 73f, 44f, 85f), Rect.MinMaxRect(-7f, 83f, 11f, 122f), Rect.MinMaxRect(-35f, 108f, 11f, 124f),
        Rect.MinMaxRect(-41f, 120f, -17f, 163f),
    };

    private static bool NearCourse(float x, float z, float margin)
    {
        foreach (Rect r in Course)
            if (x > r.xMin - margin && x < r.xMax + margin && z > r.yMin - margin && z < r.yMax + margin) return true;
        return false;
    }

    // The buildings under a roof: from the street up to just under the roof slab (no collider).
    private static void Building(Transform parent, string name, float x0, float x1, float z0, float z1, System.Random random)
    {
        CityTowerKit.Plot(parent, name, x0, x1, z0, z1, Street - (parent.position.y - baseHeight), -0.5f, random);
    }

    // Streets far below, neighbouring rooftops a little lower than the run, towers all around and
    // a far skyline (no colliders).
    private static void City(Transform city, System.Random random, Mats m)
    {
        ForestBuildKit.Slab("Street Level", city, -260f, 260f, -220f, 440f, Street - 0.5f, Street, m.street, false);
        Transform lines = ForestBuildKit.New("Road Lines", city).transform;
        foreach (float x in new[] { -16f, 16f, -48f, 48f })
            for (float z = -180f; z < 400f; z += 6f)
                ForestBuildKit.Box("Road Line", lines, new Vector3(x, Street + 0.006f, z), new Vector3(0.2f, 0.012f, 3f), m.paint, false);
        foreach (float z in new[] { -18f, 64f, 128f, 232f })
            for (float x = -240f; x < 240f; x += 6f)
                ForestBuildKit.Box("Road Line", lines, new Vector3(x, Street + 0.006f, z), new Vector3(3f, 0.012f, 0.2f), m.paint, false);
        for (int i = 0; i < 14; i++)
            CityBuildKit.Point(city, new Vector3(i % 2 == 0 ? -16f : 16f, Street + 6f, -10f + i * 16f), new Color(1f, 0.8f, 0.45f), 26f, 2f);

        // Blocks round the run, on a grid with the course left free: low roofs inside its bends (the
        // later legs and the vault tower stay in view), some tall ones only outside.
        Transform blocks = ForestBuildKit.New("Blocks", city).transform;
        for (float gx = -94f; gx <= 116f; gx += 15f)
            for (float gz = -36f; gz <= 186f; gz += 15f)
            {
                float x = gx + (float)random.NextDouble() * 3f, z = gz + (float)random.NextDouble() * 3f;
                bool outside = x < -52f || x > 62f;
                bool tall = outside && random.NextDouble() < 0.45;
                string model = tall ? CityTowerKit.High[random.Next(CityTowerKit.High.Length)] : CityTowerKit.Around[random.Next(CityTowerKit.Around.Length)];
                // The longest models a little smaller, so that they stay on their plot.
                float scale = Mathf.Min(6.6f + (float)random.NextDouble() * 1.8f, 13f / CityTowerKit.Reach(model, 1f));
                if (NearCourse(x, z, CityTowerKit.Reach(model, scale) * 0.5f + 1.5f)) continue;
                float top = tall ? 12f + (float)random.NextDouble() * 30f : -4f - (float)random.NextDouble() * 10f;
                CityTowerKit.Free(blocks, model, new Vector3(x, top, z), scale, Street, random);
            }
        // Taller towers framing the vault tower, and a far skyline ring.
        Transform skyline = ForestBuildKit.New("Skyline", city).transform;
        for (int k = 0; k < 6; k++)
        {
            float x = LegAt[6].x + (k % 2 == 0 ? -1f : 1f) * (30f + k * 6f);
            CityTowerKit.Free(skyline, CityTowerKit.High[random.Next(5)], new Vector3(x, 14f + k * 8f + (float)random.NextDouble() * 16f, 168f + k * 12f),
                9.5f, Street, random);
        }
        for (int i = 0; i < 36; i++)
        {
            float a = i * Mathf.PI * 2f / 36f;
            float r = 190f + (float)random.NextDouble() * 60f;
            var at = new Vector3(Mathf.Sin(a) * r, Street, 70f + Mathf.Cos(a) * r);
            // The far ring keeps the plain skyline models, in their own proportions.
            string name = "low-detail-building-" + (char)('a' + random.Next(14));
            Bounds b = ForestBuildKit.Measure(ForestBuildKit.Kit(CityBuildKit.CityFolder, name));
            float height = 60f + (float)random.NextDouble() * 50f, wide = Mathf.Min(b.size.x * height / b.size.y, 26f);
            CityTowerKit.Paint(CityBuildKit.Fitted(skyline, CityBuildKit.CityFolder, name, at, new Vector3(wide, height, wide),
                random.Next(4) * 90f, false), CityTowerKit.Facade(random.Next(6), false));
        }
    }
}
