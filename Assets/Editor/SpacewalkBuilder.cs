using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Menu: NaWaBa > 우주 유영 만들기 (Stage_Spacewalk)
// Region 5 (우주, code region 4), game 3. First run copies the last city stage to
// Assets/Scenes/Stage5/Stage_Spacewalk, swaps the controller for SpacewalkStageController and
// registers it. Every run (re)builds "Spacewalk (built)": the station's outside from the airlock
// (the player's spot) straight ahead (+Z) to the observatory dome, about 85 m:
//   module A (a long cylinder, 5 handholds) - a solar wheel turning across the way at z 25 -
//   the junction node (airlock light 2) - a truss with a swinging antenna arm across it - module B
//   (a drifting rock crosses at z 66) - airlock light 3 - three handholds up the observatory dome to
//   the hatch on top (the last handhold).
// Every flight line was checked to stay clear of the hull. Handholds stand on posts (the body hangs
// 0.95 m under the hand). The wheel, the arm and the rock carry SpaceHazard and move on the trap
// clock (SpaceDrifter).
public static class SpacewalkBuilder
{
    private const string StageTitle = "우주 4 · 우주 유영";
    private const string RootName = "Spacewalk (built)";
    private const string DialogTitle = "NaWaBa · 우주 유영";
    private const float Hang = 0.95f;

    private static readonly Vector3 DomeCentre = new Vector3(0f, 4f, 82f);
    private const float DomeRadius = 5.5f;

    private sealed class Mats
    {
        public Material hull, hullDark, rib, panel, foil, handle, post, glow, green, dot, lit, line, ring, stripe, glass;
    }

    private static float CylA(float x) => -4.2f + Mathf.Sqrt(9f - x * x);   // module A top
    private static float CylB(float x) => -2f + Mathf.Sqrt(9f - x * x);     // module B top

    private static Vector3 Dome(float yaw, float elevation, float out_)
    {
        float y = yaw * Mathf.Deg2Rad, e = elevation * Mathf.Deg2Rad;
        var dir = new Vector3(Mathf.Sin(y) * Mathf.Cos(e), Mathf.Sin(e), -Mathf.Cos(y) * Mathf.Cos(e));
        return DomeCentre + dir * (DomeRadius + out_);
    }

    [MenuItem("NaWaBa/우주 유영 만들기 (Stage_Spacewalk)")]
    private static void Build()
    {
        ClimbActorController actor = SpaceBuildKit.Begin<SpacewalkStageController>("Stage_Spacewalk", StageTitle, RootName, DialogTitle);
        if (actor == null) return;
        SpacewalkStageController stage = Object.FindFirstObjectByType<SpacewalkStageController>();
        var m = new Mats
        {
            hull = SpaceBuildKit.Mat("StationHull", new Color(0.82f, 0.84f, 0.88f)),
            hullDark = SpaceBuildKit.Mat("StationHullDark", new Color(0.3f, 0.32f, 0.38f)),
            rib = SpaceBuildKit.Mat("SpaceMetal", new Color(0.55f, 0.57f, 0.62f)),
            panel = SpaceBuildKit.Mat("SolarPanel", new Color(0.12f, 0.22f, 0.52f)),
            foil = SpaceBuildKit.Mat("SpaceGoldFoil", new Color(0.85f, 0.66f, 0.25f)),
            handle = SpaceBuildKit.Glow("HandholdYellow", new Color(1f, 0.82f, 0.2f), 1.2f),
            post = SpaceBuildKit.Mat("StationHullDark", new Color(0.3f, 0.32f, 0.38f)),
            glow = SpaceBuildKit.Glow("SpaceDockLight", new Color(1f, 0.8f, 0.35f), 3f),
            green = SpaceBuildKit.Glow("SpaceBeacon", new Color(0.35f, 1f, 0.55f), 2.5f),
            dot = SpaceBuildKit.Glow("AimDot", new Color(0.8f, 0.9f, 1f), 1.5f),
            lit = SpaceBuildKit.Glow("AimDotLit", new Color(1f, 0.5f, 0.15f), 3f),
            line = SpaceBuildKit.Glow("SafetyLine", new Color(1f, 0.85f, 0.3f), 1.2f),
            ring = SpaceBuildKit.Glow("TargetRing", new Color(0.3f, 0.95f, 1f), 2.5f),
            stripe = SpaceBuildKit.Mat("PowerStripe", new Color(1f, 0.85f, 0.1f)),
            glass = SpaceBuildKit.Glow("ObservatoryGlass", new Color(0.35f, 0.6f, 0.9f), 0.5f),
        };

        GameObject root = ForestBuildKit.New(RootName, null);
        root.transform.SetPositionAndRotation(actor.transform.position, Quaternion.Euler(0f, actor.transform.eulerAngles.y, 0f));
        Transform t = root.transform;
        Transform station = ForestBuildKit.New("Station", t).transform;

        ModuleA(station, m);
        Node(station, m);
        Truss(station, m);
        ModuleB(station, m);
        DomeShape(station, m);

        // ---- handholds: (handle, surface normal, checkpoint) ----
        var specs = new List<(Vector3 at, Vector3 normal, bool cp)>
        {
            (new Vector3(0f, CylA(0f) + 1.2f, 0f), Vector3.up, true),
            (new Vector3(1.2f, CylA(1.2f) + 1.2f, 7f), Vector3.up, false),
            (new Vector3(-1.4f, CylA(-1.4f) + 1.2f, 14f), Vector3.up, false),
            (new Vector3(0.8f, CylA(0.8f) + 1.2f, 21f), Vector3.up, false),
            (new Vector3(-0.6f, CylA(-0.6f) + 1.2f, 29f), Vector3.up, false),
            (new Vector3(1.5f, -0.2f + 1.2f, 35f), Vector3.up, true),
            (new Vector3(-2.2f, 3.2f, 43f), Vector3.up, false),
            (new Vector3(2.4f, 3.2f, 50f), Vector3.up, false),
            (new Vector3(1f, CylB(1f) + 1.2f, 57f), Vector3.up, false),
            (new Vector3(-1.2f, CylB(-1.2f) + 1.2f, 63.5f), Vector3.up, false),
            (new Vector3(0.6f, CylB(0.6f) + 1.2f, 70f), Vector3.up, true),
            (Dome(10f, 15f, 2.2f), (Dome(10f, 15f, 0f) - DomeCentre).normalized, false),
            (Dome(-20f, 45f, 2.2f), (Dome(-20f, 45f, 0f) - DomeCentre).normalized, false),
            (DomeCentre + Vector3.up * (DomeRadius + 2.2f), Vector3.up, false),
        };
        Transform holdRoot = ForestBuildKit.New("Handholds", t).transform;
        var holds = new List<SpaceHandhold>();
        for (int i = 0; i < specs.Count; i++)
            holds.Add(Handhold(holdRoot, i, specs[i].at, specs[i].normal, specs[i].cp, i == specs.Count - 1, m));

        // ---- hazards ----
        Wheel(t, m);
        Antenna(t, m);
        Drifter(t, m);
        Hatch(t, specs[0].at, specs[specs.Count - 1].at, m);

        // ---- the look (dots, ring, safety line) ----
        GameObject lookGo = ForestBuildKit.New("Spacewalk Look", t);
        SpacewalkLook look = Undo.AddComponent<SpacewalkLook>(lookGo);
        look.Configure(holds.ToArray(), m.dot, m.lit, m.line, m.ring);
        look.BakeRoute();
        EditorUtility.SetDirty(look);

        var so = new SerializedObject(stage);
        CityBuildKit.SetArray(so.FindProperty("holds"), look.Holds);
        so.FindProperty("look").objectReferenceValue = look;
        so.ApplyModifiedProperties();
        AddCargo(stage, holds[holds.Count - 1]);
        SpaceBuildKit.SetFallBelow(actor, 40f);
        SpaceBuildKit.Sky(actor.gameObject.scene, actor.transform.position, 23);

        ForestBuildKit.Finish(root,
            "우주 유영을 만들고 씬을 저장했습니다.\n" + SpaceBuildKit.SceneFolder + "/Stage_Spacewalk.unity\n\n" +
            "· 에어록 → 모듈 A(손잡이 5) → 도는 태양광 바퀴 → 연결 노드(에어록 표지 2) → 흔들리는 안테나 → 모듈 B(떠다니는 바위) → 에어록 표지 3 → 쌍등 화물 돔의 보물상자(외벽과 위성 경로)\n" +
            "· 시점 = 손잡이 고르기, 점프 = 힘 모으기, 다시 점프 = 출발(직선 비행, 방향 못 바꿈)\n" +
            "· 너무 세면 손이 미끄러지고 부딪히면 생명줄이 원래 손잡이로 당김, 산소가 다 떨어지면 마지막 표지로\n" +
            "· 난이도: 산소 Space Oxygen (81/63/45초), 잡을 수 있는 최고 속도 Space Catch Speed (8.5/7.5/6.5)", DialogTitle);
    }

    internal static void AddCargo(SpacewalkStageController stage, SpaceHandhold final)
    {
        Transform grip = final.transform;
        Vector3 deck = new Vector3(0f, -2.1f, 1.3f);
        SpaceBuildKit.CargoLights(grip, deck);
        TreasureChestFx chest = SpaceBuildKit.Treasure(grip, deck, 180f);
        var so = new SerializedObject(stage);
        so.FindProperty("cargo").objectReferenceValue = chest;
        so.ApplyModifiedProperties();
    }

    // ---------- handholds ----------

    private static SpaceHandhold Handhold(Transform parent, int i, Vector3 at, Vector3 normal, bool checkpoint, bool final, Mats m)
    {
        Transform h = ForestBuildKit.New("Handhold " + (i + 1), parent).transform;
        h.localPosition = at;
        h.localRotation = Quaternion.FromToRotation(Vector3.up, normal);
        // The handle (a bar on two legs) and its post down to the hull.
        ForestBuildKit.Box("Handle", h, new Vector3(0f, 0.05f, 0f), new Vector3(0.6f, 0.07f, 0.07f), m.handle, false);
        for (int s = -1; s <= 1; s += 2)
            ForestBuildKit.Box("Handle Leg", h, new Vector3(s * 0.28f, -0.08f, 0f), new Vector3(0.06f, 0.26f, 0.06f), m.handle, false);
        ForestBuildKit.Box("Post", h, new Vector3(0f, -0.75f, 0f), new Vector3(0.1f, 1.2f, 0.1f), m.post, false);
        ForestBuildKit.Box("Post Foot", h, new Vector3(0f, -1.33f, 0f), new Vector3(0.4f, 0.06f, 0.4f), m.post, false);
        if (final) ForestBuildKit.Box("Post (long)", h, new Vector3(0f, -1.7f, 0f), new Vector3(0.1f, 1.2f, 0.1f), m.post, false);
        if (checkpoint || final)
        {
            Material light = final ? m.glow : m.green;
            SpaceBuildKit.NoShadow(ForestBuildKit.Primitive(PrimitiveType.Sphere, "Airlock Light", h, new Vector3(0.5f, 0.35f, 0f),
                Vector3.one * 0.3f, Quaternion.identity, light));
            SpaceBuildKit.Point(h, new Vector3(0.5f, 0.6f, 0f), final ? new Color(1f, 0.8f, 0.4f) : new Color(0.4f, 1f, 0.6f), 6f, 1.4f);
        }
        SpaceHandhold hold = Undo.AddComponent<SpaceHandhold>(h.gameObject);
        // The body hangs under the hand in the world (whatever the post's turn).
        hold.Configure(Quaternion.Inverse(h.localRotation) * (Vector3.down * Hang), checkpoint, final);
        EditorUtility.SetDirty(hold);
        return hold;
    }

    // ---------- the station ----------

    private static GameObject Cylinder(string name, Transform parent, Vector3 centre, float radius, float length, Material mat)
    {
        GameObject c = ForestBuildKit.Primitive(PrimitiveType.Cylinder, name, parent, centre,
            new Vector3(radius * 2f, length * 0.5f, radius * 2f), Quaternion.Euler(90f, 0f, 0f), mat);
        return c;
    }

    private static void Ribs(Transform parent, Vector3 centre, float radius, float z0, float z1, float step, Mats m)
    {
        for (float z = z0; z <= z1 + 0.01f; z += step)
            ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Rib", parent, new Vector3(centre.x, centre.y, z),
                new Vector3(radius * 2f + 0.12f, 0.12f, radius * 2f + 0.12f), Quaternion.Euler(90f, 0f, 0f), m.rib);
    }

    private static void ModuleA(Transform s, Mats m)
    {
        var c = new Vector3(0f, -4.2f, 12f);
        Cylinder("Module A", s, c, 3f, 36f, m.hull);
        Ribs(s, c, 3f, -6f, 30f, 4f, m);
        // End caps and the airlock the walk starts from.
        ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Module A Cap", s, new Vector3(0f, -4.2f, -6.1f), new Vector3(5.6f, 0.2f, 5.6f),
            Quaternion.Euler(90f, 0f, 0f), m.hullDark);
        // Solar wings out to the sides (far from the way).
        for (int side = -1; side <= 1; side += 2)
        {
            ForestBuildKit.Box("Wing Boom", s, new Vector3(side * 6f, -4.2f, 12f), new Vector3(6f, 0.25f, 0.25f), m.rib, false);
            for (int k = 0; k < 3; k++)
                ForestBuildKit.Box("Solar Wing", s, new Vector3(side * (12f + k * 6.2f), -4.2f, 12f), new Vector3(6f, 0.08f, 10f), m.panel, false);
        }
        SpaceBuildKit.Point(s, new Vector3(0f, 4f, 6f), new Color(0.85f, 0.9f, 1f), 30f, 1.2f);
    }

    private static void Node(Transform s, Mats m)
    {
        ForestBuildKit.Box("Junction Node", s, new Vector3(0f, -2.7f, 35f), new Vector3(7f, 5f, 7f), m.hull, false);
        ForestBuildKit.Box("Node Foil", s, new Vector3(0f, -0.18f, 35f), new Vector3(6.4f, 0.04f, 6.4f), m.foil, false);
        Cylinder("Node Neck", s, new Vector3(0f, -4.2f, 31f), 2f, 2f, m.hullDark);
        SpaceBuildKit.Fitted(s, "satelliteDish", new Vector3(-2.5f, -0.2f, 37f), new Vector3(1.8f, 1.8f, 1.8f), 150f);
    }

    private static void Truss(Transform s, Mats m)
    {
        ForestBuildKit.Box("Truss", s, new Vector3(0f, 1.2f, 46.25f), new Vector3(1.2f, 1f, 15.5f), m.rib, false);
        for (float z = 39f; z <= 53.5f; z += 1.5f)
            ForestBuildKit.Box("Truss Brace", s, new Vector3(0f, 1.2f, z), new Vector3(1.4f, 1.1f, 0.12f), m.hullDark, false);
        ForestBuildKit.Box("Truss Leg", s, new Vector3(0f, 0.3f, 38.5f), new Vector3(0.5f, 1.2f, 0.5f), m.rib, false);
        // Outriggers to the two handholds on it (their posts stand on these).
        ForestBuildKit.Box("Outrigger", s, new Vector3(-1.1f, 1.95f, 43f), new Vector3(2.4f, 0.12f, 0.3f), m.rib, false);
        ForestBuildKit.Box("Outrigger", s, new Vector3(1.2f, 1.95f, 50f), new Vector3(2.6f, 0.12f, 0.3f), m.rib, false);
    }

    private static void ModuleB(Transform s, Mats m)
    {
        var c = new Vector3(0f, -2f, 63f);
        Cylinder("Module B", s, c, 3f, 18f, m.hull);
        Ribs(s, c, 3f, 54f, 72f, 3f, m);
        Cylinder("Module B Neck", s, new Vector3(0f, 0f, 74f), 1.6f, 4f, m.hullDark);
        for (int side = -1; side <= 1; side += 2)
            ForestBuildKit.Box("Radiator", s, new Vector3(side * 7f, -2f, 63f), new Vector3(8f, 0.1f, 4f), m.hull, false);
    }

    private static void DomeShape(Transform s, Mats m)
    {
        ForestBuildKit.Primitive(PrimitiveType.Sphere, "Observatory Dome", s, DomeCentre, Vector3.one * DomeRadius * 2f, Quaternion.identity, m.glass);
        ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Dome Ring", s, DomeCentre, new Vector3(DomeRadius * 2.1f, 0.25f, DomeRadius * 2.1f),
            Quaternion.identity, m.rib);
        ForestBuildKit.Box("Dome Base", s, DomeCentre + Vector3.down * (DomeRadius * 0.6f), new Vector3(9f, 4f, 9f), m.hull, false);
        SpaceBuildKit.Point(s, DomeCentre + new Vector3(0f, 0f, -8f), new Color(0.6f, 0.8f, 1f), 18f, 1.4f);
    }

    // The hatch the walk starts from and the one it ends at.
    private static void Hatch(Transform t, Vector3 start, Vector3 end, Mats m)
    {
        GameObject a = ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Airlock Hatch", t, new Vector3(0f, CylA(0f) + 0.05f, -2.5f),
            new Vector3(1.6f, 0.08f, 1.6f), Quaternion.identity, m.hullDark);
        SpaceBuildKit.NoShadow(a);
        ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Airlock Rim", t, new Vector3(0f, CylA(0f) + 0.02f, -2.5f),
            new Vector3(1.9f, 0.05f, 1.9f), Quaternion.identity, m.stripe);
        ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Observatory Hatch", t, DomeCentre + Vector3.up * (DomeRadius + 0.02f) + new Vector3(0f, 0f, 1.2f),
            new Vector3(1.6f, 0.08f, 1.6f), Quaternion.identity, m.stripe);
    }

    // ---------- hazards ----------

    private static void Hazard(GameObject go, IList<Vector4> spheres)
    {
        SpaceHazard h = Undo.AddComponent<SpaceHazard>(go);
        h.Configure(new List<Vector4>(spheres).ToArray());
        EditorUtility.SetDirty(h);
    }

    // A solar wheel on a pylon beside module A; its three blades turn across the way at z 25.
    private static void Wheel(Transform t, Mats m)
    {
        var hub = new Vector3(5f, 4f, 25f);
        ForestBuildKit.Box("Wheel Pylon", t, new Vector3(5f, -0.4f, 25f), new Vector3(0.4f, 8.8f, 0.4f), m.rib, false);
        ForestBuildKit.Box("Wheel Pylon Foot", t, new Vector3(3.3f, -4.2f, 25f), new Vector3(3.6f, 0.4f, 0.4f), m.rib, false);
        Transform rotor = ForestBuildKit.New("Solar Wheel", t).transform;
        rotor.localPosition = hub;
        ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Wheel Hub", rotor, Vector3.zero, new Vector3(1.4f, 0.4f, 1.4f), Quaternion.Euler(90f, 0f, 0f), m.foil);
        var spheres = new List<Vector4> { new Vector4(0f, 0f, 0f, 0.8f) };
        for (int k = 0; k < 3; k++)
        {
            float a = k * 120f;
            Transform blade = ForestBuildKit.New("Blade " + (k + 1), rotor).transform;
            blade.localRotation = Quaternion.Euler(0f, 0f, a);
            ForestBuildKit.Box("Blade Panel", blade, new Vector3(4.6f, 0f, 0f), new Vector3(7f, 1.8f, 0.1f), m.panel, false);
            ForestBuildKit.Box("Blade Frame", blade, new Vector3(4.6f, 0f, 0.06f), new Vector3(7.1f, 0.1f, 0.04f), m.foil, false);
            for (float r = 1.4f; r <= 8.1f; r += 0.9f)
            {
                Vector3 c = Quaternion.Euler(0f, 0f, a) * new Vector3(r, 0f, 0f);
                spheres.Add(new Vector4(c.x, c.y, c.z, 0.95f));
            }
        }
        Hazard(rotor.gameObject, spheres);
        SpaceDrifter d = Undo.AddComponent<SpaceDrifter>(rotor.gameObject);
        d.Configure(SpaceDrifter.Mode.Spin, Vector3.zero, Vector3.forward, 48f, 4f, 0f);
        EditorUtility.SetDirty(d);
    }

    // An antenna arm on a mast beside the truss, swinging across the way between z 43 and 50.
    private static void Antenna(Transform t, Mats m)
    {
        var pivot = new Vector3(-5f, 3.15f, 46.5f);
        ForestBuildKit.Box("Antenna Mast", t, new Vector3(-5f, 1.9f, 46.5f), new Vector3(0.3f, 2.6f, 0.3f), m.rib, false);
        ForestBuildKit.Box("Antenna Strut", t, new Vector3(-2.8f, 1.2f, 46.5f), new Vector3(4.4f, 0.2f, 0.2f), m.rib, false);
        Transform arm = ForestBuildKit.New("Antenna Arm", t).transform;
        arm.localPosition = pivot;
        ForestBuildKit.Box("Arm", arm, new Vector3(3.6f, 0f, 0f), new Vector3(7f, 0.25f, 0.25f), m.hullDark, false);
        SpaceBuildKit.Fitted(arm, "satelliteDish", new Vector3(7f, -0.5f, 0f), new Vector3(1.2f, 1.2f, 1.2f), 90f);
        SpaceBuildKit.NoShadow(ForestBuildKit.Primitive(PrimitiveType.Sphere, "Arm Light", arm, new Vector3(7f, 0.5f, 0f), Vector3.one * 0.3f,
            Quaternion.identity, m.glow));
        var spheres = new List<Vector4>();
        for (float r = 1f; r <= 7.05f; r += 0.8f) spheres.Add(new Vector4(r, 0f, 0f, 0.7f));
        Hazard(arm.gameObject, spheres);
        SpaceDrifter d = Undo.AddComponent<SpaceDrifter>(arm.gameObject);
        d.Configure(SpaceDrifter.Mode.Swing, Vector3.zero, Vector3.up, 35f, 5f, 0.1f);
        EditorUtility.SetDirty(d);
    }

    // A rock drifting to and fro across the way over module B.
    private static void Drifter(Transform t, Mats m)
    {
        Transform rock = ForestBuildKit.New("Drifting Rock", t).transform;
        rock.localPosition = new Vector3(0f, 2f, 66.6f);
        if (SpaceBuildKit.Centred(rock, "meteor_detailed", Vector3.zero, 2f, Quaternion.Euler(30f, 60f, 10f)) == null)
            ForestBuildKit.Primitive(PrimitiveType.Sphere, "Rock Ball", rock, Vector3.zero, Vector3.one * 2f, Quaternion.identity, m.hullDark);
        Hazard(rock.gameObject, new[] { new Vector4(0f, 0f, 0f, 1f) });
        SpaceDrifter d = Undo.AddComponent<SpaceDrifter>(rock.gameObject);
        d.Configure(SpaceDrifter.Mode.Slide, new Vector3(5f, 0f, 0f), Vector3.up, 0f, 3.4f, 0.3f);
        EditorUtility.SetDirty(d);
    }
}
