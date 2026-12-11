using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// The telescope fixes three bearings on the chart before the exterior airlock opens.
public static class SpaceObservatoryBuilder
{
    private const string StageTitle = "우주 3 · 궤도 관측소";
    private const string RootName = "SpaceObservatory (built)";
    private const string DialogTitle = "NaWaBa · 우주 궤도 관측소";
    private const float RoomHalfX = 8f, RoomDepth = 14f, RoomHeight = 5.5f;
    private const float RailZ = 12.5f, RailHalf = 5f, EyeLow = 1.3f, EyeHigh = 3.3f;

    private sealed class Mark
    {
        public string name;
        public string[] starNames;
        public float[] magnitudes;
        public Vector2[] shape;
        public Vector2Int[] strokes;
        public float along, height;      // the telescope point it fits from
        public float yaw, pitch;         // where it is seen from there
    }

    private static readonly Mark[] Marks =
    {
        // Recognisable figures, individually scaled and oriented to fit the observable field.
        new Mark
        {
            name = "Cassiopeia",
            starNames = new[] { "Caph", "Schedar", "Gamma Cassiopeiae", "Ruchbah", "Segin" },
            magnitudes = new[] { 2.3f, 2.2f, 2.5f, 2.7f, 3.4f },
            shape = new[] { new Vector2(-1f, 0.36f), new Vector2(-0.61f, -0.38f), new Vector2(-0.13f, 0.12f), new Vector2(0.46f, -0.30f), new Vector2(1f, 0.55f) },
            strokes = new[] { new Vector2Int(0, 1), new Vector2Int(1, 2), new Vector2Int(2, 3), new Vector2Int(3, 4) },
            along = 0.2f, height = 0.25f, yaw = -29f, pitch = 14f,
        },
        new Mark
        {
            name = "Cygnus",
            starNames = new[] { "Deneb", "Sadr", "Albireo", "Fawaris", "Aljanah", "Zeta Cygni" },
            magnitudes = new[] { 1.3f, 2.2f, 3.1f, 2.9f, 2.5f, 3.2f },
            shape = new[] { new Vector2(-0.16f, 0.83f), new Vector2(0f, 0.31f), new Vector2(0.32f, -1f), new Vector2(-0.85f, 0.01f), new Vector2(0.67f, 0.43f), new Vector2(1f, 0.49f) },
            strokes = new[] { new Vector2Int(0, 1), new Vector2Int(1, 2), new Vector2Int(3, 1), new Vector2Int(1, 4), new Vector2Int(4, 5) },
            along = 0.78f, height = 0.7f, yaw = 29f, pitch = 20f,
        },
        new Mark
        {
            name = "Lyra",
            starNames = new[] { "Vega", "Zeta Lyrae", "Delta Lyrae", "Sulafat", "Sheliak" },
            magnitudes = new[] { 0.0f, 4.3f, 4.2f, 3.3f, 3.5f },
            shape = new[] { new Vector2(-0.85f, 0.96f), new Vector2(-0.40f, 0.53f), new Vector2(0.34f, 0.34f), new Vector2(0.87f, -0.96f), new Vector2(0.11f, -0.74f) },
            strokes = new[] { new Vector2Int(0, 1), new Vector2Int(1, 2), new Vector2Int(2, 3), new Vector2Int(3, 4), new Vector2Int(4, 1) },
            along = 0.45f, height = 0.45f, yaw = 0f, pitch = 40f,
        },
    };

    private sealed class Mats
    {
        public Material floor, wall, dark, frame, rail, scope, vault, gold, lampOff, lampOn, starDim, starBright, stroke, seat, screen, stripe;
    }

    [MenuItem("NaWaBa/우주 궤도 관측소 만들기 (Stage_Observatory)")]
    private static void Build()
    {
        ClimbActorController actor = SpaceBuildKit.Begin<SpaceObservatoryStageController>("Stage_Observatory", StageTitle, RootName, DialogTitle);
        if (actor == null) return;
        SpaceObservatoryStageController stage = Object.FindFirstObjectByType<SpaceObservatoryStageController>();
        var m = Materials();

        GameObject root = ForestBuildKit.New(RootName, null);
        root.transform.SetPositionAndRotation(actor.transform.position - actor.transform.forward * 1.2f,
            Quaternion.Euler(0f, actor.transform.eulerAngles.y, 0f));
        Transform t = root.transform;

        Room(t, m);
        Transform instrument = Telescope(t, m, out Transform railStart, out Transform railEnd);
        SpaceTelescope telescope = Undo.AddComponent<SpaceTelescope>(instrument.gameObject);
        var patterns = new StarPattern[Marks.Length];
        for (int i = 0; i < Marks.Length; i++) patterns[i] = Constellation(t, i, Marks[i], railStart, railEnd, m);
        Undo.RecordObject(telescope, ForestBuildKit.UndoName);
        telescope.Configure(railStart, railEnd, telescope.transform.Find("Carriage"), telescope.transform.Find("Carriage/Mast"),
            telescope.transform.Find("Tube"), EyeLow, EyeHigh, patterns);
        EditorUtility.SetDirty(telescope);
        SurveyDeck(t, stage, telescope, m);
        SpaceBuildKit.SetFallBelow(actor, 10f);
        SpaceBuildKit.Sky(actor.gameObject.scene, actor.transform.position, 31);

        ForestBuildKit.Finish(root,
            "궤도 관측소를 저장했습니다. 망원경으로 잡은 방위선 세 개가 성도에서 만나면 외벽 에어록이 열립니다.", DialogTitle);
    }

    private static Mats Materials() => new Mats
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

    private static void SurveyDeck(Transform t, SpaceObservatoryStageController stage, SpaceTelescope telescope, Mats m)
    {
        RuinDoor door = Airlock(t, m, out Renderer[] lamps, out Transform exit);
        Transform table = ChartTable(t, m);
        Vector3 fix = new Vector3(0.35f, 1.28f, 0.2f);
        Vector3[] origins = {new Vector3(-1.5f, 1.28f, -1f), new Vector3(1.6f, 1.28f, -0.9f), new Vector3(-1.2f, 1.28f, 1.1f)};
        var bearings = new GameObject[origins.Length];
        for (int i = 0; i < origins.Length; i++)
        {
            Vector3 ray = fix - origins[i];
            ForestBuildKit.Primitive(PrimitiveType.Sphere, "Reference Star", table, origins[i], Vector3.one * 0.13f, Quaternion.identity, m.seat);
            bearings[i] = ForestBuildKit.Box("Bearing " + (i + 1), table, origins[i] + ray * 0.5f,
                new Vector3(0.045f, 0.045f, ray.magnitude), m.stroke, false);
            bearings[i].transform.localRotation = Quaternion.LookRotation(ray);
            bearings[i].SetActive(false);
        }
        Transform contact = ForestBuildKit.New("Cargo Signal", t).transform;
        // The last sight line leads beyond the stars to the same twin lights seen on the walk.
        StarPattern last = telescope.Patterns[telescope.Patterns.Length - 1];
        Vector3 direction = (last.Centre - last.ViewPoint).normalized;
        Transform dome = ForestBuildKit.New("Cargo Dome", contact).transform;
        dome.position = last.ViewPoint + direction * 85f + t.right * 9f - t.up * 4f;
        ForestBuildKit.Primitive(PrimitiveType.Sphere, "Remote Hull", dome, Vector3.zero, Vector3.one * 8f, Quaternion.identity, m.frame);
        SpaceBuildKit.CargoLights(dome, Vector3.up * 3.7f);
        GameObject pin = ForestBuildKit.Primitive(PrimitiveType.Sphere, "Cargo Fix", contact, Vector3.zero,
            Vector3.one * 0.24f, Quaternion.identity, m.lampOn);
        pin.transform.position = table.TransformPoint(fix);
        // Floor lights lead back from the rail to the now-open hatch.
        for (int i = 0; i < 7; i++)
            ForestBuildKit.Box("EVA Guide", contact, Vector3.Lerp(new Vector3(0f, 0.025f, 10.8f), new Vector3(3.7f, 0.025f, 6f), i / 6f),
                new Vector3(0.28f, 0.035f, 0.16f), m.seat, false);
        contact.gameObject.SetActive(false);
        var so = new SerializedObject(stage);
        so.FindProperty("telescope").objectReferenceValue = telescope;
        CityBuildKit.SetArray(so.FindProperty("lockLamps"), lamps);
        CityBuildKit.SetArray(so.FindProperty("bearings"), bearings);
        so.FindProperty("cargoContact").objectReferenceValue = contact.gameObject;
        so.FindProperty("lampOn").objectReferenceValue = m.lampOn;
        so.FindProperty("vaultDoor").objectReferenceValue = door;
        so.FindProperty("exitPoint").objectReferenceValue = exit;
        so.ApplyModifiedProperties();
    }

    // ---------- the room ----------

    private static Transform ChartTable(Transform t, Mats m)
    {
        Transform table = ForestBuildKit.New("Navigation Chart", t).transform;
        table.localPosition = new Vector3(-3.3f, 0f, 7.2f);
        ForestBuildKit.Box("Chart Plinth", table, new Vector3(0f, 0.5f, 0f), new Vector3(2.7f, 1f, 2.1f), m.dark);
        ForestBuildKit.Box("Chart Glass", table, new Vector3(0f, 1.03f, 0f), new Vector3(3.8f, 0.1f, 3f), m.frame, false);
        return table;
    }

    // The closing shot of the gravity stage looks into the same room as the next scene.
    internal static void BuildEntranceView(Transform frame, Vector3 doorway)
    {
        Transform deck = ForestBuildKit.New("Observation Deck Interior", frame).transform;
        deck.localPosition = doorway;
        var m = Materials();
        Room(deck, m, true);
        ChartTable(deck, m);
        Transform scope = Telescope(deck, m, out _, out _);
        scope.Find("Tube").localRotation = Quaternion.Euler(-16f, 0f, 0f);
        deck.gameObject.SetActive(false);
    }

    private static void Room(Transform t, Mats m, bool openEntrance = false)
    {
        Transform room = ForestBuildKit.New("Room", t).transform;
        ForestBuildKit.Slab("Floor", room, -RoomHalfX, RoomHalfX, 0f, RoomDepth, -0.4f, 0f, m.floor);
        ForestBuildKit.Slab("Ceiling", room, -RoomHalfX, RoomHalfX, 0f, RoomDepth, RoomHeight, RoomHeight + 0.3f, m.dark, false);
        if (openEntrance)
        {
            ForestBuildKit.Slab("Entry Left", room, -RoomHalfX, -1.9f, -0.3f, 0f, 0f, RoomHeight, m.wall);
            ForestBuildKit.Slab("Entry Right", room, 1.9f, RoomHalfX, -0.3f, 0f, 0f, RoomHeight, m.wall);
            ForestBuildKit.Slab("Entry Lintel", room, -1.9f, 1.9f, -0.3f, 0f, 3.9f, RoomHeight, m.wall);
        }
        else ForestBuildKit.Slab("Wall (back)", room, -RoomHalfX, RoomHalfX, -0.3f, 0f, 0f, RoomHeight, m.wall);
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
        if (!openEntrance)
        {
            ForestBuildKit.Box("Hatch", room, new Vector3(0f, 1.1f, 0.02f), new Vector3(1.6f, 2.2f, 0.06f), m.dark, false);
            SpaceBuildKit.NoShadow(ForestBuildKit.Box("Hatch Rim", room, new Vector3(0f, 2.25f, 0.04f), new Vector3(1.8f, 0.1f, 0.06f), m.stripe, false));
        }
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

    private static Transform Telescope(Transform t, Mats m, out Transform railStart, out Transform railEnd)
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

        return scope;
    }

    private static Vector3 EyeAt(Transform railStart, Transform railEnd, Transform t, float along, float height) =>
        t.InverseTransformPoint(Vector3.Lerp(railStart.position, railEnd.position, along)) + Vector3.up * Mathf.Lerp(EyeLow, EyeHigh, height);

    // ---------- a constellation ----------

    private static readonly float[] Depths = { 0.55f, 1.35f, 0.8f, 1.6f, 1.05f, 0.68f };

    private static StarPattern Constellation(Transform t, int index, Mark mark, Transform railStart, Transform railEnd, Mats m)
    {
        Transform group = ForestBuildKit.New(mark.name, t).transform;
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
            GameObject star = ForestBuildKit.Primitive(PrimitiveType.Sphere, mark.starNames[i], pivot, at, Vector3.one * 0.55f * depth,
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
        StarPattern p = Undo.AddComponent<StarPattern>(group.gameObject);
        p.Configure(viewMark, pivot, stars, renderers, strokes, mark.shape, mark.strokes, mark.magnitudes, m.starDim, m.starBright);
        EditorUtility.SetDirty(p);
        return p;
    }

    private static void DrawPlate(Transform plate, Mark mark, Mats m)
    {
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
    }

    // ---------- the vault ----------

    private static RuinDoor Airlock(Transform t, Mats m, out Renderer[] lamps, out Transform exit)
    {
        Transform vault = ForestBuildKit.New("EVA Airlock", t).transform;
        vault.localPosition = new Vector3(5.25f, 0f, 6f);
        vault.localRotation = Quaternion.Euler(0f, 90f, 0f);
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
            DrawPlate(plate, Marks[i], m);
            GameObject lamp = ForestBuildKit.Primitive(PrimitiveType.Sphere, "Mark Lamp", door, new Vector3(x, 1.85f, -0.17f),
                Vector3.one * 0.14f, Quaternion.identity, m.lampOff);
            lamps[i] = lamp.GetComponent<Renderer>();
        }
        RuinDoor ruin = Undo.AddComponent<RuinDoor>(door.gameObject);
        ruin.Configure(H + 0.1f, 2.2f, false);
        EditorUtility.SetDirty(ruin);

        exit = ForestBuildKit.New("EVA Threshold", vault).transform;
        exit.localPosition = new Vector3(0f, 0.35f, 0.4f);
        ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Hatch Rim", vault, new Vector3(0f, 0.025f, 0.25f),
            new Vector3(1.7f, 0.02f, 1.7f), Quaternion.identity, m.seat);
        return ruin;
    }
}
