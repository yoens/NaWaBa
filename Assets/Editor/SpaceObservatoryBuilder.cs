using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Menu: NaWaBa > 우주 별자리 금고 만들기 (Stage_Observatory)
// Region 5 (우주, code region 4), game 4 - the last space game. First run copies the last city
// stage to Assets/Scenes/Stage5/Stage_Observatory, swaps the controller for
// SpaceObservatoryStageController and registers it last among the space games. Every run (re)builds
// "SpaceObservatory (built)": an observatory room (16 x 14 m) entered from the hatch at the back
// (the player's spot), the vault in the middle with three marks on its door, a big window ahead
// (+Z) and a telescope on a rail along it. Outside the window three constellations of glowing
// stars at 20-65 m: each lines up into its mark only from one point of the telescope's rail and
// height (made by putting every star on the line from that point through the mark, at a different
// distance). The third swings round the line of sight.
public static class SpaceObservatoryBuilder
{
    private const string StageTitle = "우주 4 · 별자리 금고";
    private const string RootName = "SpaceObservatory (built)";
    private const string DialogTitle = "NaWaBa · 우주 별자리 금고";
    private const float RoomHalfX = 8f, RoomDepth = 14f, RoomHeight = 5.5f;
    private const float RailZ = 12.5f, RailHalf = 5f, EyeLow = 1.3f, EyeHigh = 3.3f;

    private sealed class Mark
    {
        public Vector2[] shape;
        public Vector2Int[] strokes;
        public float along, height;      // the telescope point it fits from
        public float yaw, pitch;         // where it is seen from there
        public bool swings;
    }

    private static readonly Mark[] Marks =
    {
        new Mark   // a kite / arrow
        {
            shape = new[] { new Vector2(0f, 1f), new Vector2(-0.6f, 0.1f), new Vector2(0.6f, 0.1f), new Vector2(0f, -0.2f), new Vector2(0f, -1f) },
            strokes = new[] { new Vector2Int(0, 1), new Vector2Int(0, 2), new Vector2Int(1, 3), new Vector2Int(2, 3), new Vector2Int(3, 4) },
            along = 0.2f, height = 0.25f, yaw = -22f, pitch = 12f,
        },
        new Mark   // a crown
        {
            shape = new[] { new Vector2(-1f, 0.6f), new Vector2(-0.5f, -0.4f), new Vector2(0f, 0.45f), new Vector2(0.5f, -0.4f), new Vector2(1f, 0.6f), new Vector2(0f, -0.9f) },
            strokes = new[] { new Vector2Int(0, 1), new Vector2Int(1, 2), new Vector2Int(2, 3), new Vector2Int(3, 4), new Vector2Int(1, 5), new Vector2Int(3, 5) },
            along = 0.78f, height = 0.7f, yaw = 20f, pitch = 22f,
        },
        new Mark   // a five-pointed star (swings round)
        {
            shape = new[] { new Vector2(0f, 1f), new Vector2(0.95f, 0.31f), new Vector2(0.59f, -0.81f), new Vector2(-0.59f, -0.81f), new Vector2(-0.95f, 0.31f) },
            strokes = new[] { new Vector2Int(0, 2), new Vector2Int(2, 4), new Vector2Int(4, 1), new Vector2Int(1, 3), new Vector2Int(3, 0) },
            along = 0.45f, height = 0.45f, yaw = 2f, pitch = 34f, swings = true,
        },
    };

    private sealed class Mats
    {
        public Material floor, wall, dark, frame, rail, scope, vault, gold, lampOff, lampOn, starDim, starBright, stroke, seat, screen, stripe;
    }

    [MenuItem("NaWaBa/우주 별자리 금고 만들기 (Stage_Observatory)")]
    private static void Build()
    {
        ClimbActorController actor = SpaceBuildKit.Begin<SpaceObservatoryStageController>("Stage_Observatory", StageTitle, RootName, DialogTitle);
        if (actor == null) return;
        SpaceObservatoryStageController stage = Object.FindFirstObjectByType<SpaceObservatoryStageController>();
        var m = new Mats
        {
            floor = SpaceBuildKit.Mat("StationFloor", new Color(0.42f, 0.44f, 0.5f)),
            wall = SpaceBuildKit.Mat("StationHull", new Color(0.82f, 0.84f, 0.88f)),
            dark = SpaceBuildKit.Mat("StationHullDark", new Color(0.3f, 0.32f, 0.38f)),
            frame = SpaceBuildKit.Mat("SpaceMetal", new Color(0.55f, 0.57f, 0.62f)),
            rail = SpaceBuildKit.Mat("PowerStripe", new Color(1f, 0.85f, 0.1f)),
            scope = SpaceBuildKit.Mat("TelescopeWhite", new Color(0.9f, 0.9f, 0.86f)),
            vault = SpaceBuildKit.Mat("VaultDoorSteel", new Color(0.62f, 0.62f, 0.66f)),
            gold = SpaceBuildKit.Mat("RuinGold", new Color(1f, 0.8f, 0.25f)),
            lampOff = SpaceBuildKit.Mat("MarkLampOff", new Color(0.2f, 0.2f, 0.24f)),
            lampOn = SpaceBuildKit.Glow("MarkLampOn", new Color(1f, 0.85f, 0.35f), 4f),
            starDim = SpaceBuildKit.Glow("ConstellationStar", new Color(0.85f, 0.92f, 1f), 3f),
            starBright = SpaceBuildKit.Glow("ConstellationStarLit", new Color(1f, 0.85f, 0.4f), 6f),
            stroke = SpaceBuildKit.Glow("ConstellationLine", new Color(1f, 0.8f, 0.35f), 2.5f),
            seat = SpaceBuildKit.Glow("TelescopeSeat", new Color(0.3f, 0.95f, 1f), 1.6f),
            screen = SpaceBuildKit.Glow("ScreenGlow", new Color(0.35f, 0.75f, 1f), 1.4f),
            stripe = SpaceBuildKit.Mat("PowerStripe", new Color(1f, 0.85f, 0.1f)),
        };

        GameObject root = ForestBuildKit.New(RootName, null);
        root.transform.SetPositionAndRotation(actor.transform.position - actor.transform.forward * 1.2f,
            Quaternion.Euler(0f, actor.transform.eulerAngles.y, 0f));
        Transform t = root.transform;

        Room(t, m);
        SpaceTelescope telescope = Telescope(t, m, out Transform railStart, out Transform railEnd);
        var patterns = new StarPattern[Marks.Length];
        for (int i = 0; i < Marks.Length; i++) patterns[i] = Constellation(t, i, Marks[i], railStart, railEnd, m);
        Undo.RecordObject(telescope, ForestBuildKit.UndoName);
        telescope.Configure(railStart, railEnd, telescope.transform.Find("Carriage"), telescope.transform.Find("Carriage/Mast"),
            telescope.transform.Find("Tube"), EyeLow, EyeHigh, patterns);
        EditorUtility.SetDirty(telescope);
        RuinDoor door = Vault(t, m, out Renderer[] lamps, out TreasureChestFx treasure);

        var so = new SerializedObject(stage);
        so.FindProperty("telescope").objectReferenceValue = telescope;
        CityBuildKit.SetArray(so.FindProperty("lockLamps"), lamps);
        so.FindProperty("lampOn").objectReferenceValue = m.lampOn;
        so.FindProperty("vaultDoor").objectReferenceValue = door;
        so.FindProperty("treasure").objectReferenceValue = treasure;
        so.ApplyModifiedProperties();
        SpaceBuildKit.SetFallBelow(actor, 10f);
        SpaceBuildKit.Sky(actor.gameObject.scene, actor.transform.position, 31);

        ForestBuildKit.Finish(root,
            "별자리 금고(관측실)를 만들고 씬을 저장했습니다.\n" + SpaceBuildKit.SceneFolder + "/Stage_Observatory.unity\n\n" +
            "· 관측실 16×14 m: 가운데 금고(문에 문양 3개), 앞 큰 창, 창 옆 레일 위 망원경(높이 조절)\n" +
            "· 망원경으로 걸어가면 들여다보기: A/D 레일 이동, W/S 높이, 점프 = 내리기\n" +
            "· 창밖 별 무리 3개가 각각 한 지점에서만 문양으로 겹침(세 번째는 천천히 돎), 맞추면 문양 등이 켜짐\n" +
            "· 셋 다 = 금고 문이 내려가고 보물상자 = 우주 지역 클리어\n" +
            "· 난이도: 허용 각도 Space Star Tolerance (1.6/1.1/0.8°), 세 번째 회전 속도 Space Orbit Speed (0.7/0.85/1)", DialogTitle);
    }

    // ---------- the room ----------

    private static void Room(Transform t, Mats m)
    {
        Transform room = ForestBuildKit.New("Room", t).transform;
        ForestBuildKit.Slab("Floor", room, -RoomHalfX, RoomHalfX, 0f, RoomDepth, -0.4f, 0f, m.floor);
        ForestBuildKit.Slab("Ceiling", room, -RoomHalfX, RoomHalfX, 0f, RoomDepth, RoomHeight, RoomHeight + 0.3f, m.dark, false);
        ForestBuildKit.Slab("Wall (back)", room, -RoomHalfX, RoomHalfX, -0.3f, 0f, 0f, RoomHeight, m.wall);
        for (int s = -1; s <= 1; s += 2)
            ForestBuildKit.Slab(s < 0 ? "Wall (left)" : "Wall (right)", room, s * RoomHalfX, s * (RoomHalfX + 0.3f), 0f, RoomDepth, 0f, RoomHeight, m.wall);
        // The window wall: a low sill, a top band and slim mullions; glass is open (stars show), an
        // invisible wall keeps the player in.
        ForestBuildKit.Slab("Window Sill", room, -RoomHalfX, RoomHalfX, RoomDepth, RoomDepth + 0.3f, 0f, 0.6f, m.wall);
        ForestBuildKit.Slab("Window Top", room, -RoomHalfX, RoomHalfX, RoomDepth, RoomDepth + 0.3f, 4.8f, RoomHeight, m.wall, false);
        for (float x = -RoomHalfX; x <= RoomHalfX + 0.01f; x += 4f)
            ForestBuildKit.Box("Mullion", room, new Vector3(x, 2.7f, RoomDepth + 0.15f), new Vector3(0.12f, 4.2f, 0.12f), m.frame, false);
        CityBuildKit.Solid(room, "Window (invisible)", new Vector3(0f, 2.7f, RoomDepth + 0.15f), new Vector3(RoomHalfX * 2f, 4.2f, 0.3f));
        // The hatch the player came in by.
        ForestBuildKit.Box("Hatch", room, new Vector3(0f, 1.1f, 0.02f), new Vector3(1.6f, 2.2f, 0.06f), m.dark, false);
        SpaceBuildKit.NoShadow(ForestBuildKit.Box("Hatch Rim", room, new Vector3(0f, 2.25f, 0.04f), new Vector3(1.8f, 0.1f, 0.06f), m.stripe, false));
        // Desks with screens along the sides.
        for (int s = -1; s <= 1; s += 2)
            for (int k = 0; k < 2; k++)
            {
                float z = 3f + k * 5f;
                float yaw = s < 0 ? 90f : -90f;
                if (SpaceBuildKit.Fitted(room, "desk_computer", new Vector3(s * (RoomHalfX - 0.7f), 0f, z), new Vector3(1.2f, 1.1f, 1.8f), yaw) == null)
                    ForestBuildKit.Box("Desk", room, new Vector3(s * (RoomHalfX - 0.7f), 0.45f, z), new Vector3(1.2f, 0.9f, 1.8f), m.dark);
                SpaceBuildKit.Fitted(room, "desk_chair", new Vector3(s * (RoomHalfX - 1.7f), 0f, z), new Vector3(0.7f, 1f, 0.7f), yaw);
                SpaceBuildKit.NoShadow(ForestBuildKit.Box("Wall Screen", room, new Vector3(s * (RoomHalfX - 0.03f), 2.4f, z), new Vector3(0.04f, 1f, 1.7f), m.screen, false));
            }
        SpaceBuildKit.Fitted(room, "table-display-planet", new Vector3(-5f, 0f, 11.5f), new Vector3(1.4f, 1.3f, 1.4f));
        // Dim lights: the stars must stand out.
        foreach (Vector3 p in new[] { new Vector3(-4f, 4.8f, 3f), new Vector3(4f, 4.8f, 3f), new Vector3(0f, 4.8f, 10f) })
            SpaceBuildKit.Point(room, p, new Color(0.7f, 0.8f, 1f), 9f, 0.9f);
    }

    // ---------- the telescope ----------

    private static SpaceTelescope Telescope(Transform t, Mats m, out Transform railStart, out Transform railEnd)
    {
        Transform scope = ForestBuildKit.New("Telescope", t).transform;
        railStart = ForestBuildKit.New("Rail Start", scope).transform;
        railStart.localPosition = new Vector3(-RailHalf, 0f, RailZ);
        railEnd = ForestBuildKit.New("Rail End", scope).transform;
        railEnd.localPosition = new Vector3(RailHalf, 0f, RailZ);
        ForestBuildKit.Box("Rail", scope, new Vector3(0f, 0.03f, RailZ), new Vector3(RailHalf * 2f + 0.6f, 0.06f, 0.3f), m.rail, false);
        for (int s = -1; s <= 1; s += 2)
            ForestBuildKit.Box("Rail Stop", scope, new Vector3(s * (RailHalf + 0.35f), 0.15f, RailZ), new Vector3(0.12f, 0.3f, 0.4f), m.dark, false);

        Transform carriage = ForestBuildKit.New("Carriage", scope).transform;
        carriage.localPosition = new Vector3(0f, 0f, RailZ);
        ForestBuildKit.Box("Carriage Base", carriage, new Vector3(0f, 0.1f, 0f), new Vector3(0.9f, 0.2f, 0.7f), m.dark, false);
        GameObject seat = ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Seat Ring", carriage, new Vector3(0f, 0.012f, -0.9f),
            new Vector3(1.3f, 0.01f, 1.3f), Quaternion.identity, m.seat);
        SpaceBuildKit.NoShadow(seat);
        Transform mast = ForestBuildKit.New("Mast", carriage).transform;
        mast.localPosition = new Vector3(0f, 1f, 0f);
        ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Mast Pole", mast, Vector3.zero, new Vector3(0.14f, 0.5f, 0.14f), Quaternion.identity, m.scope);

        Transform tube = ForestBuildKit.New("Tube", scope).transform;
        tube.localPosition = new Vector3(0f, 2f, RailZ);
        ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Tube Body", tube, new Vector3(0f, 0f, 0.85f), new Vector3(0.34f, 0.75f, 0.34f),
            Quaternion.Euler(90f, 0f, 0f), m.scope);
        ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Tube Ring", tube, new Vector3(0f, 0f, 1.55f), new Vector3(0.4f, 0.06f, 0.4f),
            Quaternion.Euler(90f, 0f, 0f), m.rail);

        SpaceTelescope telescope = Undo.AddComponent<SpaceTelescope>(scope.gameObject);
        return telescope;
    }

    private static Vector3 EyeAt(Transform railStart, Transform railEnd, Transform t, float along, float height) =>
        t.InverseTransformPoint(Vector3.Lerp(railStart.position, railEnd.position, along)) + Vector3.up * Mathf.Lerp(EyeLow, EyeHigh, height);

    // ---------- a constellation ----------

    private static readonly float[] Depths = { 0.55f, 1.35f, 0.8f, 1.6f, 1.05f, 0.68f };

    private static StarPattern Constellation(Transform t, int index, Mark mark, Transform railStart, Transform railEnd, Mats m)
    {
        Transform group = ForestBuildKit.New("Constellation " + (index + 1), t).transform;
        Vector3 eye = EyeAt(railStart, railEnd, t, mark.along, mark.height);
        Transform viewMark = ForestBuildKit.New("View Point", group).transform;
        viewMark.localPosition = eye;
        Transform pivot = ForestBuildKit.New("Stars", group).transform;
        pivot.localPosition = eye;

        Quaternion look = Quaternion.Euler(-mark.pitch, mark.yaw, 0f);
        Vector3 forward = look * Vector3.forward, right = look * Vector3.right, up = look * Vector3.up;
        const float Distance = 40f, Size = 9f;
        var stars = new Transform[mark.shape.Length];
        var renderers = new Renderer[mark.shape.Length];
        for (int i = 0; i < mark.shape.Length; i++)
        {
            Vector3 onPlane = forward * Distance + (right * mark.shape[i].x + up * mark.shape[i].y) * Size;
            float depth = Depths[(i + index * 2) % Depths.Length];
            Vector3 at = onPlane * depth;
            GameObject star = ForestBuildKit.Primitive(PrimitiveType.Sphere, "Star " + (i + 1), pivot, at, Vector3.one * 0.55f * depth,
                Quaternion.identity, m.starDim);
            SpaceBuildKit.NoShadow(star);
            stars[i] = star.transform;
            renderers[i] = star.GetComponent<Renderer>();
        }
        GameObject strokes = ForestBuildKit.New("Strokes", pivot);
        foreach (Vector2Int s in mark.strokes)
        {
            Vector3 a = stars[s.x].localPosition, b = stars[s.y].localPosition;
            float thick = 0.07f * (a.magnitude + b.magnitude) / Distance;
            GameObject line = ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Stroke", strokes.transform, (a + b) * 0.5f,
                new Vector3(thick, (b - a).magnitude * 0.5f, thick), Quaternion.FromToRotation(Vector3.up, b - a), m.stroke);
            SpaceBuildKit.NoShadow(line);
        }
        if (mark.swings)
        {
            SpaceDrifter d = Undo.AddComponent<SpaceDrifter>(pivot.gameObject);
            d.Configure(SpaceDrifter.Mode.Swing, Vector3.zero, forward, 32f, 14f, 0.37f);
            EditorUtility.SetDirty(d);
        }
        StarPattern p = Undo.AddComponent<StarPattern>(group.gameObject);
        p.Configure(viewMark, pivot, stars, renderers, strokes, mark.shape, mark.strokes, m.starDim, m.starBright);
        EditorUtility.SetDirty(p);
        return p;
    }

    // ---------- the vault ----------

    private static RuinDoor Vault(Transform t, Mats m, out Renderer[] lamps, out TreasureChestFx treasure)
    {
        Transform vault = ForestBuildKit.New("Vault", t).transform;
        vault.localPosition = new Vector3(0f, 0f, 6f);
        const float Half = 1.6f, H = 2.8f, T = 0.3f;
        ForestBuildKit.Slab("Vault Back", vault, -Half, Half, Half - T, Half, 0f, H, m.vault);
        for (int s = -1; s <= 1; s += 2)
            ForestBuildKit.Slab("Vault Side", vault, s * (Half - T), s * Half, -Half, Half, 0f, H, m.vault);
        ForestBuildKit.Slab("Vault Top", vault, -Half, Half, -Half, Half, H, H + 0.3f, m.vault);
        ForestBuildKit.Slab("Vault Frame", vault, -Half, Half, -Half - 0.1f, -Half + 0.05f, H - 0.25f, H, m.gold, false);
        SpaceBuildKit.Point(vault, new Vector3(0f, H - 0.5f, 0f), new Color(1f, 0.85f, 0.5f), 4f, 1.2f);

        // The door (sinks into the floor) with the three marks and their lamps.
        Transform door = ForestBuildKit.New("Vault Door", vault).transform;
        door.localPosition = new Vector3(0f, 0f, -Half + 0.15f);
        ForestBuildKit.Box("Door Slab", door, new Vector3(0f, (H - 0.25f) * 0.5f, 0f), new Vector3(2f * (Half - T) + 0.02f, H - 0.25f, 0.3f), m.vault);
        lamps = new Renderer[Marks.Length];
        for (int i = 0; i < Marks.Length; i++)
        {
            float x = (i - 1) * 0.85f;
            Transform plate = ForestBuildKit.New("Mark " + (i + 1), door).transform;
            plate.localPosition = new Vector3(x, 1.25f, -0.16f);
            ForestBuildKit.Box("Mark Plate", plate, Vector3.zero, new Vector3(0.72f, 0.72f, 0.03f), m.dark, false);
            Mark mark = Marks[i];
            foreach (Vector2Int s in mark.strokes)
            {
                Vector3 a = mark.shape[s.x] * 0.28f, b = mark.shape[s.y] * 0.28f;
                GameObject line = ForestBuildKit.Box("Mark Stroke", plate, (a + b) * 0.5f + new Vector3(0f, 0f, -0.02f),
                    new Vector3(0.02f, (b - a).magnitude, 0.01f), m.gold, false);
                line.transform.localRotation = Quaternion.FromToRotation(Vector3.up, b - a);
            }
            foreach (Vector2 s in mark.shape)
                ForestBuildKit.Primitive(PrimitiveType.Sphere, "Mark Dot", plate, new Vector3(s.x * 0.28f, s.y * 0.28f, -0.03f),
                    Vector3.one * 0.06f, Quaternion.identity, m.gold);
            GameObject lamp = ForestBuildKit.Primitive(PrimitiveType.Sphere, "Mark Lamp", door, new Vector3(x, 1.85f, -0.17f),
                Vector3.one * 0.14f, Quaternion.identity, m.lampOff);
            lamps[i] = lamp.GetComponent<Renderer>();
        }
        RuinDoor ruin = Undo.AddComponent<RuinDoor>(door.gameObject);
        ruin.Configure(H + 0.1f, 2.2f, false);
        EditorUtility.SetDirty(ruin);

        ForestBuildKit.Box("Treasure Pedestal", vault, new Vector3(0f, 0.12f, 0.3f), new Vector3(1.4f, 0.24f, 1.2f), m.gold);
        treasure = SpaceBuildKit.Treasure(vault, new Vector3(0f, 0.24f, 0.3f), 180f);
        return ruin;
    }
}
