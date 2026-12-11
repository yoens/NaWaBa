using UnityEditor;
using UnityEngine;

// Menu: NaWaBa > 우주 잔해 지대 만들기 (Stage_Debris)
// Region 5 (우주, code region 4), game 1. First run copies the last city stage to
// Assets/Scenes/Stage5/Stage_Debris, swaps the controller for SpaceDebrisStageController and
// registers it first among the space games. Every run (re)builds "SpaceDebris (built)": a lane
// (18 m wide, 12 m high, marked by buoys at its four edges) from the player's spot straight ahead
// (+Z) to a spinning station (play feedback 2026-12-08: up / down too, no rows, a spinning dock):
//   1 a scattered rock field (z 16-62): rocks of every size at no pattern, each drifting its own
//     way and tumbling,
//   beacon 1 (z 68),
//   2 two broken satellites off the lane's centre turning their long solar arms like windmills
//     (z 84, 104; no corner is out of reach),
//   beacon 2 (z 122),
//   3 three wreck walls filling the lane with one hole each, the walls sliding sideways, up and
//     down, and both (z 138, 168, 198: 30 m apart),
//   beacon 3 (z 208) = the docking line: the craft lines up by itself in front of the station,
//   the station (a hub with the docking slot and a ring of modules on four spokes) spinning round
//   the lane at 40 degrees per (trap-clock) second; the port's face is at z 228.
// Rocks, arms and walls carry SpaceHazard (their spheres) and move on the trap clock (SpaceDrifter).
// The craft is drawn under the shown character (SpaceCraftRide).
public static class SpaceDebrisBuilder
{
    private const string StageTitle = "우주 1 · 잔해 지대 돌파";
    private const string RootName = "SpaceDebris (built)";
    private const string DialogTitle = "NaWaBa · 우주 잔해 지대";
    private const float HalfW = 9f, HalfH = 6f;
    // Wreck walls 30 m apart (2026-12-10 user request: one hole, then room before the next; was 14 m).
    private const float WallFirst = 138f, WallGap = 30f;
    private const float DockStart = 208f, Hold = 216f, Port = 228f, DockAt = 226f;
    private const float StationSpin = 40f;

    private sealed class Mats
    {
        public Material rock, panel, frame, hull, hullDark, buoy, beacon, dock, metal, stripe, warn, slot, lightOff, lightNear, lightOn, window;
    }

    [MenuItem("NaWaBa/우주 잔해 지대 만들기 (Stage_Debris)")]
    private static void Build()
    {
        ClimbActorController actor = SpaceBuildKit.Begin<SpaceDebrisStageController>("Stage_Debris", StageTitle, RootName, DialogTitle);
        if (actor == null) return;
        SpaceDebrisStageController stage = Object.FindFirstObjectByType<SpaceDebrisStageController>();
        var m = new Mats
        {
            rock = SpaceBuildKit.Mat("SpaceRock", new Color(0.42f, 0.38f, 0.36f)),
            panel = SpaceBuildKit.Mat("SolarPanel", new Color(0.12f, 0.22f, 0.52f)),
            frame = SpaceBuildKit.Mat("SpaceGoldFoil", new Color(0.85f, 0.66f, 0.25f)),
            hull = SpaceBuildKit.Mat("StationHull", new Color(0.82f, 0.84f, 0.88f)),
            hullDark = SpaceBuildKit.Mat("StationHullDark", new Color(0.3f, 0.32f, 0.38f)),
            buoy = SpaceBuildKit.Glow("SpaceBuoy", new Color(0.35f, 0.7f, 1f), 2.5f),
            beacon = SpaceBuildKit.Glow("SpaceBeacon", new Color(0.35f, 1f, 0.55f), 2.5f),
            dock = SpaceBuildKit.Glow("SpaceDockLight", new Color(1f, 0.8f, 0.35f), 3f),
            metal = SpaceBuildKit.Mat("SpaceMetal", new Color(0.55f, 0.57f, 0.62f)),
            stripe = SpaceBuildKit.Mat("PowerStripe", new Color(1f, 0.85f, 0.1f)),
            warn = SpaceBuildKit.Glow("WreckWarning", new Color(1f, 0.35f, 0.15f), 3f),
            slot = SpaceBuildKit.Mat("DockSlot", new Color(0.04f, 0.04f, 0.06f)),
            lightOff = SpaceBuildKit.Glow("ClampRed", new Color(1f, 0.15f, 0.1f), 3f),
            lightNear = SpaceBuildKit.Glow("ClampAmber", new Color(1f, 0.65f, 0.1f), 3f),
            lightOn = SpaceBuildKit.Glow("ClampGreen", new Color(0.2f, 1f, 0.35f), 4f),
            window = SpaceBuildKit.Glow("StationWindow", new Color(1f, 0.88f, 0.6f), 1.6f),
        };

        GameObject root = ForestBuildKit.New(RootName, null);
        root.transform.SetPositionAndRotation(actor.transform.position, Quaternion.Euler(0f, actor.transform.eulerAngles.y, 0f));
        Transform t = root.transform;
        Transform course = ForestBuildKit.New("Course", t).transform;
        var random = new System.Random(7);

        Craft(t);
        Lane(course, m);
        Launch(course, m);

        // ---- 1 the scattered rock field ----
        Field(course, random, m);
        BeaconRing(course, "Beacon 1", 68f, m);

        // ---- 2 windmill satellites (off centre: the arms reach every corner) ----
        Satellite(course, "Satellite A", new Vector3(-2f, 1.5f, 84f), 4, 40f, 0f, m);
        Satellite(course, "Satellite B", new Vector3(2.5f, -1.5f, 104f), 3, -34f, 0.15f, m);
        BeaconRing(course, "Beacon 2", 122f, m);

        // ---- 3 wreck walls with a sliding hole ----
        Wall(course, 0, WallFirst, new Vector3(5f, 0f, 0f), 6.5f, 0f, m);
        Wall(course, 1, WallFirst + WallGap, new Vector3(0f, 4f, 0f), 5.5f, 0.3f, m);
        Wall(course, 2, WallFirst + WallGap * 2f, new Vector3(4.5f, 3.5f, 0f), 7.5f, 0.6f, m);
        BeaconRing(course, "Beacon 3 (docking line)", DockStart, m);

        // ---- the spinning station ----
        Station(course, m, out SpaceDockPort port, out SpaceDrifter spin);
        Drift(course, random, m);

        var view = SpaceBuildKit.ViewLock(t, SpaceViewLock.Mode.Follow, course, 12f, 10f);
        var so = new SerializedObject(stage);
        so.FindProperty("course").objectReferenceValue = course;
        so.FindProperty("viewLock").objectReferenceValue = view;
        so.FindProperty("halfWidth").floatValue = HalfW;
        so.FindProperty("halfHeight").floatValue = HalfH;
        so.FindProperty("dockStart").floatValue = DockStart;
        so.FindProperty("holdZ").floatValue = Hold;
        so.FindProperty("dockZ").floatValue = DockAt;
        so.FindProperty("port").objectReferenceValue = port;
        so.FindProperty("stationSpin").objectReferenceValue = spin;
        SerializedProperty beacons = so.FindProperty("beacons");
        beacons.arraySize = 3;
        beacons.GetArrayElementAtIndex(0).floatValue = 68f;
        beacons.GetArrayElementAtIndex(1).floatValue = 122f;
        beacons.GetArrayElementAtIndex(2).floatValue = DockStart;
        so.ApplyModifiedProperties();
        SpaceBuildKit.SetFallBelow(actor, 30f);
        SpaceBuildKit.Sky(actor.gameObject.scene, actor.transform.position, 7);

        ForestBuildKit.Finish(root,
            "잔해 지대를 만들고 씬을 저장했습니다.\n" + SpaceBuildKit.SceneFolder + "/Stage_Debris.unity\n\n" +
            "· 항로 18 × 12 m(네 모서리 부표): 흩어진 운석 지대(제각각 떠다니며 구름) → 표지 1 → 긴 팔이 도는 위성 2개 → 표지 2 → 구멍이 움직이는 잔해 벽 3개 → 표지 3 = 도킹 시작 → 도는 정거장\n" +
            "· W/S 위아래 · A/D 좌우 · SPACE 엔진 켜기/끄기(끄면 멈춤)\n" +
            "· 도킹: 정거장이 돎(초당 40°×잔해 속도), A/D 기체 회전 · SPACE 밀고 들어가기, 각도·회전이 어긋나면 부딪힘(선체 -1)\n" +
            "· 난이도: 선체 Space Hull (5/4/3), 잔해·정거장 속도 Space Debris Speed (0.8/1/1.2)", DialogTitle);
    }

    // The craft model (2026-12-10 user request: the Kenney space kit's craft_speederD (C before); was the
    // hand-made DebrisCourier.dae). Its nose is +Z like the lane. Scaled to CraftWidth across the
    // wings and centred where the old courier was (CraftCentre, round the hit spheres).
    private const string CraftModel = "craft_speederD";
    private const float CraftWidth = 2.6f;
    private static readonly Vector3 CraftCentre = new Vector3(0f, 0.13f, 0f);

    private static void Craft(Transform parent)
    {
        Transform craft = ForestBuildKit.New("Craft", parent).transform;
        var ride = Undo.AddComponent<SpaceCraftRide>(craft.gameObject);
        ride.Configure(0.55f, BuildCourier(craft));
        EditorUtility.SetDirty(ride);
    }

    private static Transform BuildCourier(Transform craft)
    {
        GameObject source = ForestBuildKit.Kit(SpaceBuildKit.SpaceFolder, CraftModel);
        if (source == null) throw new System.InvalidOperationException("Missing craft model: " + SpaceBuildKit.SpaceFolder + "/" + CraftModel);
        Bounds b = ForestBuildKit.Measure(source);
        float scale = CraftWidth / Mathf.Max(0.01f, b.size.x);
        var hull = (GameObject)PrefabUtility.InstantiatePrefab(source, craft.gameObject.scene);
        Undo.RegisterCreatedObjectUndo(hull, ForestBuildKit.UndoName);
        hull.transform.SetParent(craft, false);
        hull.transform.localRotation = Quaternion.identity;
        hull.transform.localScale = hull.transform.localScale * scale;
        hull.transform.localPosition = CraftCentre - b.center * scale;

        // Twin plumes at the tail, either side of the middle.
        Vector3 size = b.size * scale;
        Transform exhaust = ForestBuildKit.New("Twin Exhaust", craft).transform;
        exhaust.localPosition = new Vector3(0f, CraftCentre.y, CraftCentre.z - size.z * 0.5f);
        var glow = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/NaWaBa/SpaceEngineFlame.mat");
        foreach (float x in new[] { -0.22f, 0.22f })
        {
            var plume = ForestBuildKit.Primitive(PrimitiveType.Sphere, "Ion Plume", exhaust,
                new Vector3(x * size.x * 0.5f, 0f, -0.17f), new Vector3(0.22f, 0.15f, 0.40f), Quaternion.identity, glow);
            SpaceBuildKit.NoShadow(plume);
        }
        return exhaust;
    }

    [MenuItem("NaWaBa/우주 잔해 지대 기체만 교체 (Stage_Debris)")]
    private static void ReplaceCraft()
    {
        if (EditorApplication.isPlaying) return;
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        var root = ForestBuildKit.FindRoot(scene, RootName);
        Transform craft = root != null ? root.transform.Find("Craft") : null;
        var ride = craft != null ? craft.GetComponent<SpaceCraftRide>() : null;
        if (scene.name != "Stage_Debris" || ride == null)
        {
            EditorUtility.DisplayDialog(DialogTitle, "Stage_Debris 씬을 열고 실행하세요.", "OK");
            return;
        }
        if (!EditorUtility.DisplayDialog(DialogTitle, "기체 외형과 엔진 불꽃을 교체할까요? 한 번의 Undo로 되돌릴 수 있습니다.", "교체", "취소")) return;
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        try
        {
            var old = new System.Collections.Generic.List<GameObject>();
            foreach (Transform child in craft) old.Add(child.gameObject);
            Transform exhaust = BuildCourier(craft);
            foreach (GameObject go in old) Undo.DestroyObjectImmediate(go);
            var so = new SerializedObject(ride);
            so.FindProperty("flame").objectReferenceValue = exhaust;
            so.ApplyModifiedProperties();
            Undo.SetCurrentGroupName("Replace Debris Craft");
            Undo.CollapseUndoOperations(group);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
        }
        catch
        {
            Undo.RevertAllDownToGroup(group);
            throw;
        }
    }

    // Buoys at the lane's four edges.
    private static void Lane(Transform course, Mats m)
    {
        Transform lane = ForestBuildKit.New("Lane Buoys", course).transform;
        for (float z = -4f; z <= DockStart; z += 12f)
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                {
                    var at = new Vector3(sx * (HalfW + 1.6f), sy * (HalfH + 1.4f), z);
                    SpaceBuildKit.NoShadow(ForestBuildKit.Primitive(PrimitiveType.Sphere, "Buoy", lane, at,
                        Vector3.one * 0.45f, Quaternion.identity, m.buoy));
                    GameObject arm = ForestBuildKit.Box("Buoy Arm", lane, at + new Vector3(-sx * 0.5f, 0f, 0f), new Vector3(1f, 0.1f, 0.1f), m.metal, false);
                    SpaceBuildKit.NoShadow(arm);
                }
    }

    // Behind the start: the city rocket that brought the craft (parts of the kit stacked).
    private static void Launch(Transform course, Mats m)
    {
        Transform rocket = ForestBuildKit.New("Rocket", course).transform;
        rocket.localPosition = new Vector3(-6f, -10f, -16f);
        rocket.localRotation = Quaternion.Euler(-14f, 20f, 8f);
        float y = 0f;
        foreach ((string part, float h) in new[] { ("rocket_baseA", 4f), ("rocket_fuelA", 5f), ("rocket_sidesA", 4f), ("rocket_topA", 5f) })
        {
            GameObject g = SpaceBuildKit.Scaled(rocket, part, new Vector3(0f, y, 0f), h);
            if (g == null) ForestBuildKit.Box(part, rocket, new Vector3(0f, y + h * 0.5f, 0f), new Vector3(3f, h, 3f), m.hull, false);
            y += h;
        }
        SpaceBuildKit.Point(course, new Vector3(-4f, 2f, -10f), new Color(0.8f, 0.85f, 1f), 18f, 1.2f);
    }

    // Rocks at no pattern between z 16 and 62: each drifts its own way (up, down, sideways, a little
    // along) and tumbles. Kept apart so there is always a way between them, if not always now.
    private static void Field(Transform course, System.Random random, Mats m)
    {
        Transform field = ForestBuildKit.New("Rock Field", course).transform;
        var placed = new System.Collections.Generic.List<Vector4>();
        int tries = 0;
        while (placed.Count < 34 && tries++ < 4000)
        {
            float size = 1.3f + (float)(random.NextDouble() * random.NextDouble()) * 3.4f;
            var at = new Vector3(Range(random, -HalfW, HalfW), Range(random, -HalfH, HalfH), Range(random, 16f, 62f));
            bool clear = true;
            foreach (Vector4 p in placed)
                if (Vector3.Distance(at, p) < (size + p.w) * 0.5f + 2.6f) { clear = false; break; }
            if (!clear) continue;
            placed.Add(new Vector4(at.x, at.y, at.z, size));
            Transform rock = Rock(field, at, size, random, m);
            float angle = Range(random, 0f, Mathf.PI * 2f);
            float reach = Range(random, 1f, 3.5f);
            var travel = new Vector3(Mathf.Cos(angle) * reach, Mathf.Sin(angle) * reach, Range(random, -0.8f, 0.8f));
            SpaceDrifter slide = Undo.AddComponent<SpaceDrifter>(rock.gameObject);
            slide.Configure(SpaceDrifter.Mode.Slide, travel, Vector3.up, 0f, Range(random, 3.5f, 8.5f), (float)random.NextDouble());
            EditorUtility.SetDirty(slide);
            var axis = new Vector3(Range(random, -1f, 1f), Range(random, -1f, 1f), Range(random, -1f, 1f));
            SpaceDrifter tumble = Undo.AddComponent<SpaceDrifter>(rock.gameObject);
            tumble.Configure(SpaceDrifter.Mode.Spin, Vector3.zero, axis.sqrMagnitude < 0.01f ? Vector3.up : axis.normalized,
                Range(random, 8f, 45f) * (random.NextDouble() < 0.5 ? -1f : 1f), 4f, (float)random.NextDouble());
            EditorUtility.SetDirty(tumble);
        }
        // A few big wrecked panels crossing slowly between the rocks.
        for (int i = 0; i < 3; i++)
        {
            Transform wreck = ForestBuildKit.New("Drifting Panel " + (i + 1), field).transform;
            wreck.localPosition = new Vector3(i == 1 ? 4f : -4f, i == 2 ? 3f : -2f, 26f + i * 14f);
            wreck.localRotation = Quaternion.Euler(0f, 0f, 30f + i * 50f);
            ForestBuildKit.Box("Panel", wreck, Vector3.zero, new Vector3(6f, 1.6f, 0.12f), m.panel, false);
            ForestBuildKit.Box("Panel Frame", wreck, new Vector3(0f, 0f, 0.07f), new Vector3(6.2f, 0.1f, 0.04f), m.frame, false);
            Hazard(wreck.gameObject, new Vector4(-2.2f, 0f, 0f, 0.95f), new Vector4(0f, 0f, 0f, 0.95f), new Vector4(2.2f, 0f, 0f, 0.95f));
            SpaceDrifter d = Undo.AddComponent<SpaceDrifter>(wreck.gameObject);
            d.Configure(SpaceDrifter.Mode.Slide, new Vector3(6f, 0f, 0f), Vector3.up, 0f, 9f + i * 2f, i * 0.31f);
            EditorUtility.SetDirty(d);
            SpaceDrifter spinD = Undo.AddComponent<SpaceDrifter>(wreck.gameObject);
            spinD.Configure(SpaceDrifter.Mode.Spin, Vector3.zero, Vector3.forward, i == 1 ? -18f : 15f, 4f, 0f);
            EditorUtility.SetDirty(spinD);
        }
    }

    private static float Range(System.Random random, float a, float b) => a + (float)random.NextDouble() * (b - a);

    // One rock: a holder with the hazard sphere (radius = half its size), the model turned at random.
    private static Transform Rock(Transform parent, Vector3 at, float size, System.Random random, Mats m)
    {
        Transform holder = ForestBuildKit.New("Rock", parent).transform;
        holder.localPosition = at;
        Quaternion turn = Quaternion.Euler((float)random.NextDouble() * 360f, (float)random.NextDouble() * 360f, (float)random.NextDouble() * 360f);
        string model = random.NextDouble() < 0.5 ? "meteor" : "meteor_detailed";
        if (SpaceBuildKit.Centred(holder, model, Vector3.zero, size, turn) == null)
            ForestBuildKit.Primitive(PrimitiveType.Sphere, "Rock Ball", holder, Vector3.zero, Vector3.one * size, turn, m.rock);
        Hazard(holder.gameObject, new Vector4(0f, 0f, 0f, size * 0.45f));
        return holder;
    }

    private static void Hazard(GameObject go, params Vector4[] spheres)
    {
        SpaceHazard h = Undo.AddComponent<SpaceHazard>(go);
        h.Configure(spheres);
        EditorUtility.SetDirty(h);
    }

    // A ring of lights across the lane (a checkpoint).
    private static void BeaconRing(Transform course, string name, float z, Mats m)
    {
        Transform ring = ForestBuildKit.New(name, course).transform;
        ring.localPosition = new Vector3(0f, 0f, z);
        const int Pieces = 28;
        const float Radius = 11f;
        for (int k = 0; k < Pieces; k++)
        {
            float a = k * Mathf.PI * 2f / Pieces;
            GameObject p = ForestBuildKit.Box("Ring", ring, new Vector3(Mathf.Cos(a) * Radius, Mathf.Sin(a) * Radius, 0f),
                new Vector3(0.35f, 2.5f, 0.35f), k % 2 == 0 ? m.beacon : m.metal, false);
            p.transform.localRotation = Quaternion.Euler(0f, 0f, a * Mathf.Rad2Deg);
            SpaceBuildKit.NoShadow(p);
        }
        SpaceBuildKit.Point(ring, new Vector3(0f, 4f, 0f), new Color(0.4f, 1f, 0.6f), 16f, 1.4f);
    }

    // A broken satellite turning like a windmill across the lane (its arms sweep the lane's level).
    private static void Satellite(Transform course, string name, Vector3 at, int arms, float speed, float phase, Mats m)
    {
        Transform sat = ForestBuildKit.New(name, course).transform;
        sat.localPosition = at;
        Transform body = ForestBuildKit.New("Body", sat).transform;
        if (SpaceBuildKit.Centred(body, "machine_generatorLarge", Vector3.zero, 3.6f, Quaternion.Euler(90f, 0f, 0f)) == null)
            ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Hub", body, Vector3.zero, new Vector3(3f, 1.4f, 3f), Quaternion.Euler(90f, 0f, 0f), m.frame);
        SpaceBuildKit.Centred(body, "satelliteDish", new Vector3(0f, 0f, 2.6f), 2.6f, Quaternion.Euler(-90f, 0f, 0f));
        Hazard(body.gameObject, new Vector4(0f, 0f, 0f, 1.7f));

        Transform rotor = ForestBuildKit.New("Arms", sat).transform;
        var spheres = new System.Collections.Generic.List<Vector4>();
        for (int k = 0; k < arms; k++)
        {
            float a = k * 360f / arms;
            Transform arm = ForestBuildKit.New("Arm " + (k + 1), rotor).transform;
            arm.localRotation = Quaternion.Euler(0f, 0f, a);
            ForestBuildKit.Box("Boom", arm, new Vector3(1.5f, 0f, 0f), new Vector3(1.6f, 0.2f, 0.2f), m.metal, false);
            ForestBuildKit.Box("Panel", arm, new Vector3(8.5f, 0f, 0f), new Vector3(11.2f, 2.2f, 0.12f), m.panel, false);
            ForestBuildKit.Box("Panel Frame", arm, new Vector3(8.5f, 0f, 0.07f), new Vector3(11.4f, 0.12f, 0.04f), m.frame, false);
            SpaceBuildKit.NoShadow(ForestBuildKit.Primitive(PrimitiveType.Sphere, "Arm Light", arm, new Vector3(14.2f, 0f, 0f),
                Vector3.one * 0.4f, Quaternion.identity, m.warn));
            for (float r = 3f; r <= 14.1f; r += 1.1f)
            {
                Vector3 c = Quaternion.Euler(0f, 0f, a) * new Vector3(r, 0f, 0f);
                spheres.Add(new Vector4(c.x, c.y, c.z, 1.15f));
            }
        }
        Hazard(rotor.gameObject, spheres.ToArray());
        SpaceDrifter d = Undo.AddComponent<SpaceDrifter>(rotor.gameObject);
        d.Configure(SpaceDrifter.Mode.Spin, Vector3.zero, Vector3.forward, speed, 4f, phase);
        EditorUtility.SetDirty(d);
        SpaceBuildKit.Point(sat, new Vector3(0f, 5f, -3f), new Color(0.9f, 0.85f, 0.7f), 20f, 1.2f);
    }

    // A wreck wall filling the lane with one hole (5.5 m), the wall sliding along "travel".
    private static void Wall(Transform course, int i, float z, Vector3 travel, float period, float phase, Mats m)
    {
        Transform wall = ForestBuildKit.New("Wreck Wall " + (i + 1), course).transform;
        wall.localPosition = new Vector3(0f, 0f, z);
        const float Hole = 2.75f, X = 16.5f, Y = 13.5f, T = 0.5f;
        ForestBuildKit.Slab("Wall (left)", wall, -X, -Hole, -T * 0.5f, T * 0.5f, -Y, Y, m.hull, false);
        ForestBuildKit.Slab("Wall (right)", wall, Hole, X, -T * 0.5f, T * 0.5f, -Y, Y, m.hull, false);
        ForestBuildKit.Slab("Wall (top)", wall, -Hole, Hole, -T * 0.5f, T * 0.5f, Hole, Y, m.hull, false);
        ForestBuildKit.Slab("Wall (bottom)", wall, -Hole, Hole, -T * 0.5f, T * 0.5f, -Y, -Hole, m.hull, false);
        // Plating seams and a lit frame round the hole (reads from afar).
        for (float x = -X + 3f; x < X; x += 4.1f)
            SpaceBuildKit.NoShadow(ForestBuildKit.Box("Seam", wall, new Vector3(x, 0f, -T * 0.5f - 0.02f), new Vector3(0.12f, Y * 2f, 0.04f), m.hullDark, false));
        foreach (Vector2 c in new[] { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(-1, 1), new Vector2(1, 1) })
            SpaceBuildKit.NoShadow(ForestBuildKit.Primitive(PrimitiveType.Sphere, "Hole Light", wall,
                new Vector3(c.x * (Hole + 0.25f), c.y * (Hole + 0.25f), -T * 0.5f - 0.15f), Vector3.one * 0.45f, Quaternion.identity, m.buoy));
        for (int s = -1; s <= 1; s += 2)
        {
            SpaceBuildKit.NoShadow(ForestBuildKit.Box("Hole Frame", wall, new Vector3(0f, s * (Hole + 0.1f), -T * 0.5f - 0.05f), new Vector3(Hole * 2f + 0.4f, 0.2f, 0.1f), m.stripe, false));
            SpaceBuildKit.NoShadow(ForestBuildKit.Box("Hole Frame", wall, new Vector3(s * (Hole + 0.1f), 0f, -T * 0.5f - 0.05f), new Vector3(0.2f, Hole * 2f + 0.4f, 0.1f), m.stripe, false));
        }
        // Broken edges and warning lights on the plates.
        var random = new System.Random(31 + i);
        for (int k = 0; k < 6; k++)
        {
            var at = new Vector3(Range(random, -X + 1f, X - 1f), Range(random, -Y + 1f, Y - 1f), -T * 0.5f - 0.2f);
            if (Mathf.Abs(at.x) < Hole + 1f && Mathf.Abs(at.y) < Hole + 1f) continue;
            SpaceBuildKit.NoShadow(ForestBuildKit.Primitive(PrimitiveType.Sphere, "Warning Light", wall, at, Vector3.one * 0.35f, Quaternion.identity, m.warn));
        }
        // Hazard spheres tiling the plates (1.5 m apart, radius 1) except the hole.
        var spheres = new System.Collections.Generic.List<Vector4>();
        for (float x = -X + 0.75f; x < X; x += 1.5f)
            for (float y = -Y + 0.75f; y < Y; y += 1.5f)
                if (Mathf.Abs(x) > Hole + 0.5f || Mathf.Abs(y) > Hole + 0.5f) spheres.Add(new Vector4(x, y, 0f, 1f));
        Hazard(wall.gameObject, spheres.ToArray());
        SpaceDrifter d = Undo.AddComponent<SpaceDrifter>(wall.gameObject);
        d.Configure(SpaceDrifter.Mode.Slide, travel, Vector3.up, 0f, period, phase);
        EditorUtility.SetDirty(d);
        SpaceBuildKit.Point(course, new Vector3(0f, 4f, z - 6f), new Color(0.85f, 0.9f, 1f), 16f, 1.2f);
    }

    // The station: a hub (the docking slot on its face) and a ring of 16 modules on four spokes, all
    // spinning round the lane. The slot is wide (it looks the same turned half round).
    private static void Station(Transform course, Mats m, out SpaceDockPort port, out SpaceDrifter spin)
    {
        Transform st = ForestBuildKit.New("Station", course).transform;
        st.localPosition = new Vector3(0f, 0f, Port);
        Transform wheel = ForestBuildKit.New("Station Wheel", st).transform;

        ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Hub", wheel, new Vector3(0f, 0f, 5f), new Vector3(8f, 5f, 8f),
            Quaternion.Euler(90f, 0f, 0f), m.hull);
        ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Hub Face", wheel, new Vector3(0f, 0f, -0.02f), new Vector3(7.4f, 0.03f, 7.4f),
            Quaternion.Euler(90f, 0f, 0f), m.hullDark);
        // The slot and its clamps.
        ForestBuildKit.Box("Dock Slot", wheel, new Vector3(0f, 0f, -0.06f), new Vector3(3.4f, 1.3f, 0.04f), m.slot, false);
        for (int s = -1; s <= 1; s += 2)
        {
            SpaceBuildKit.NoShadow(ForestBuildKit.Box("Slot Frame", wheel, new Vector3(0f, s * 0.75f, -0.08f), new Vector3(3.8f, 0.2f, 0.06f), m.stripe, false));
            SpaceBuildKit.NoShadow(ForestBuildKit.Box("Slot Frame", wheel, new Vector3(s * 1.8f, 0f, -0.08f), new Vector3(0.2f, 1.7f, 0.06f), m.stripe, false));
            // Guide bars out from the slot's ends (the line to match).
            SpaceBuildKit.NoShadow(ForestBuildKit.Box("Guide Bar", wheel, new Vector3(s * 2.75f, 0f, -0.08f), new Vector3(1.5f, 0.22f, 0.06f), m.dock, false));
        }
        var lights = new System.Collections.Generic.List<Renderer>();
        foreach (Vector3 p in new[] { new Vector3(-3.4f, 0f, -0.2f), new Vector3(3.4f, 0f, -0.2f), new Vector3(0f, 1.15f, -0.2f), new Vector3(0f, -1.15f, -0.2f) })
        {
            GameObject l = ForestBuildKit.Primitive(PrimitiveType.Sphere, "Clamp Light", wheel, p, Vector3.one * 0.45f, Quaternion.identity, m.lightOff);
            SpaceBuildKit.NoShadow(l);
            lights.Add(l.GetComponent<Renderer>());
        }

        // Spokes and the ring of modules.
        const float Ring = 20f;
        for (int k = 0; k < 4; k++)
        {
            Transform spoke = ForestBuildKit.New("Spoke " + (k + 1), wheel).transform;
            spoke.localRotation = Quaternion.Euler(0f, 0f, 45f + k * 90f);
            ForestBuildKit.Box("Spoke Beam", spoke, new Vector3(Ring * 0.5f + 2f, 0f, 5f), new Vector3(Ring - 4f, 1.2f, 1.2f), m.metal, false);
            for (float r = 6f; r < Ring - 2f; r += 3f)
                ForestBuildKit.Box("Spoke Rib", spoke, new Vector3(r, 0f, 5f), new Vector3(0.3f, 1.6f, 1.6f), m.hullDark, false);
        }
        const int Modules = 16;
        for (int k = 0; k < Modules; k++)
        {
            Transform mod = ForestBuildKit.New("Module " + (k + 1), wheel).transform;
            float a = k * 360f / Modules;
            mod.localRotation = Quaternion.Euler(0f, 0f, a);
            ForestBuildKit.Box("Module Body", mod, new Vector3(Ring, 0f, 5f), new Vector3(3.6f, 7.2f, 4.2f), k % 4 == 0 ? m.hullDark : m.hull, false);
            SpaceBuildKit.NoShadow(ForestBuildKit.Box("Module Window", mod, new Vector3(Ring, 0f, 2.88f), new Vector3(1.2f, 4.6f, 0.04f), m.window, false));
            SpaceBuildKit.NoShadow(ForestBuildKit.Box("Module Band", mod, new Vector3(Ring - 1.82f, 0f, 5f), new Vector3(0.04f, 7.2f, 0.5f), m.frame, false));
        }
        // Solar wings out the back.
        for (int s = -1; s <= 1; s += 2)
        {
            ForestBuildKit.Box("Wing Boom", wheel, new Vector3(0f, s * 7f, 12f), new Vector3(0.6f, 6f, 0.6f), m.metal, false);
            ForestBuildKit.Box("Solar Wing", wheel, new Vector3(0f, s * 14f, 12f), new Vector3(7f, 9f, 0.15f), m.panel, false);
        }
        SpaceBuildKit.Point(st, new Vector3(0f, 0f, -6f), new Color(1f, 0.85f, 0.55f), 16f, 2f);
        SpaceBuildKit.Point(st, new Vector3(0f, 14f, -10f), new Color(0.85f, 0.9f, 1f), 40f, 1.4f);

        port = Undo.AddComponent<SpaceDockPort>(wheel.gameObject);
        port.Configure(lights.ToArray(), m.hullDark, m.lightOff, m.lightNear, m.lightOn);
        EditorUtility.SetDirty(port);
        spin = Undo.AddComponent<SpaceDrifter>(wheel.gameObject);
        spin.Configure(SpaceDrifter.Mode.Spin, Vector3.zero, Vector3.forward, StationSpin, 4f, 0f);
        EditorUtility.SetDirty(spin);
    }

    // Harmless small debris floating around the lane (out of reach), for depth.
    private static void Drift(Transform course, System.Random random, Mats m)
    {
        Transform drift = ForestBuildKit.New("Far Debris", course).transform;
        for (int i = 0; i < 46; i++)
        {
            int side = i % 2 == 0 ? -1 : 1;
            var at = new Vector3(side * (14f + (float)random.NextDouble() * 30f), (float)random.NextDouble() * 24f - 12f,
                (float)random.NextDouble() * (Port - 6f) - 10f);
            float s = 0.8f + (float)random.NextDouble() * 3.5f;
            Quaternion turn = Quaternion.Euler((float)random.NextDouble() * 360f, (float)random.NextDouble() * 360f, 0f);
            if (SpaceBuildKit.Centred(drift, random.NextDouble() < 0.5 ? "meteor" : "meteor_half", at, s, turn) == null)
                ForestBuildKit.Primitive(PrimitiveType.Sphere, "Debris", drift, at, Vector3.one * s, turn, m.rock);
        }
        // A few broken panels.
        for (int i = 0; i < 8; i++)
        {
            int side = i % 2 == 0 ? -1 : 1;
            GameObject p = ForestBuildKit.Box("Broken Panel", drift, new Vector3(side * (16f + i * 3f), (float)random.NextDouble() * 8f - 4f, 20f + i * 20f),
                new Vector3(4f, 0.1f, 2f), m.panel, false);
            p.transform.localRotation = Quaternion.Euler((float)random.NextDouble() * 80f, (float)random.NextDouble() * 360f, 30f);
        }
    }
}
