using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Menu: NaWaBa > 도시 반복되는 거리 만들기 (Stage_CityStreets)
// Region 4 (도시, code region 3), game 1. First run copies a forest stage to
// Assets/Scenes/Stage4/Stage_CityStreets, swaps the controller for CityStreetsStageController and
// registers it first among the city games. Every run (re)builds "CityStreets (built)": one night
// crossroads (the player starts in its middle) and four streets lined with city kit buildings, a
// lamp at the start of every street (since 2026-12-07 no sign gates; one "no pedestrians" sign in the middle), a lamp beside
// it (lit = already tried here), the crowd (CityStreetsCrowdBuilder: the street nobody walks into is the way),
// mist down the streets (CityFog: the loop
// back is hidden in it) and the treasure tower far to the north (nearer for each right street).
// Buildings are stretched to fill their plots; they can be moved / swapped afterwards.
public static class CityStreetsBuilder
{
    private const string StageTitle = "도시 1 · 반복되는 거리";
    private const string RootName = "CityStreets (built)";
    private const string DialogTitle = "NaWaBa · 도시 반복되는 거리";

    private const float Road = 3f;          // half width of the road
    private const float Walk = 4.6f;        // outer edge of the sidewalk (buildings start here)
    private const float Plot = 6.4f;        // building plot (square)
    private const float StreetEnd = 38f;    // the street is closed far in the mist
    private const float LoopAt = 29f;       // CityStreetsLook: the jump back happens past this

    // The one "no pedestrians" sign in the middle of the crossroads, beside the start (2026-12-07,
    // user: a hint for "the street nobody walks into"; no signs over the four streets).
    private const string StartSignName = "Start No Walking Sign";
    // What earlier runs put over each street (removed by the sign menu).
    private static readonly string[] OldStreetSigns = { "Sign", "No Walking Sign", "Sign Post", "Sign Beam" };
    private static readonly Vector3 StartSignAt = new Vector3(2.3f, 1.85f, 1.4f);
    private static readonly Quaternion StartSignTurn = Quaternion.Euler(0f, 238f, 0f);
    private const float StartSignSize = 1.1f;

    private static readonly string[] Buildings =
    {
        "building-a", "building-b", "building-c", "building-d", "building-e", "building-f", "building-g",
        "building-h", "building-i", "building-j", "building-k", "building-l", "building-m", "building-n",
    };

    [MenuItem("NaWaBa/도시 반복되는 거리 만들기 (Stage_CityStreets)")]
    private static void Build()
    {
        ClimbActorController actor = CityBuildKit.Begin<CityStreetsStageController>("Stage_CityStreets", StageTitle, RootName, DialogTitle);
        if (actor == null) return;
        CityStreetsStageController stage = Object.FindFirstObjectByType<CityStreetsStageController>();

        Material asphalt = CityBuildKit.Mat("CityAsphalt", new Color(0.17f, 0.18f, 0.2f));
        Material sidewalk = CityBuildKit.Mat("CitySidewalk", new Color(0.5f, 0.5f, 0.52f));
        Material paint = CityBuildKit.Mat("CityRoadPaint", new Color(0.92f, 0.92f, 0.86f));
        Material metal = CityBuildKit.Mat("CityLampMetal", new Color(0.22f, 0.24f, 0.27f));
        Material beacon = CityBuildKit.Mat("CityBeacon", new Color(1f, 0.85f, 0.4f));

        // The crossroads' centre is where the player stands now.
        GameObject root = ForestBuildKit.New(RootName, null);
        root.transform.SetPositionAndRotation(actor.transform.position, Quaternion.Euler(0f, actor.transform.eulerAngles.y, 0f));
        Transform t = root.transform;

        // Ground: asphalt everywhere, raised sidewalks along the buildings (tops never on one plane).
        ForestBuildKit.Slab("Asphalt", t, -StreetEnd - 4f, StreetEnd + 4f, -StreetEnd - 4f, StreetEnd + 4f, -0.3f, 0f, asphalt);
        var random = new System.Random(7);
        Transform houses = ForestBuildKit.New("Buildings", t).transform;
        var lamps = new CityLamp[4];
        for (int street = 0; street < 4; street++)
        {
            Quaternion q = Quaternion.LookRotation(CityStreetsLook.StreetDirection(street));
            Transform s = ForestBuildKit.New("Street " + street, t).transform;
            s.localRotation = q;
            // In the street's frame: z = along the street, x = across.
            for (int side = -1; side <= 1; side += 2)
            {
                // The +Z / -Z streets' sidewalks run from the corner; the others stop at it (no overlap).
                float from = street % 2 == 0 ? Road : Walk;
                ForestBuildKit.Slab("Sidewalk", s, Mathf.Min(side * Road, side * Walk), Mathf.Max(side * Road, side * Walk),
                    from, StreetEnd + 2f, 0f, 0.15f, sidewalk);
                for (float along = 14.25f; along < StreetEnd + 2f; along += Plot + 0.1f)
                    House(houses, s, new Vector3(side * (Walk + Plot * 0.5f), 0f, along), random);
            }
            // Closed far in the mist.
            House(houses, s, new Vector3(0f, 0f, StreetEnd + Plot * 0.5f + 1f), random, 3f);
            // Crossing stripes and the dashed middle line (1.2 cm above the asphalt).
            for (float x = -Road + 0.5f; x < Road - 0.2f; x += 0.85f)
                ForestBuildKit.Box("Crossing Stripe", s, new Vector3(x, 0.006f, 3.9f), new Vector3(0.42f, 0.012f, 1.3f), paint, false);
            for (float z = 7f; z < StreetEnd; z += 3f)
                ForestBuildKit.Box("Middle Line", s, new Vector3(0f, 0.006f, z), new Vector3(0.12f, 0.012f, 1.5f), paint, false);

            // The lamp at the start of the street (lit = tried here).
            lamps[street] = CityBuildKit.PostLamp(s, "Tried Lamp", new Vector3(3.9f, 0f, 3.6f), 4.2f, metal, true,
                new Color(1f, 0.78f, 0.38f), false);
            // A dim street lamp further down (always on, no light: only the bulb).
            CityBuildKit.PostLamp(s, "Street Lamp", new Vector3(-3.9f, 0f, 16f), 4.2f, metal, false, new Color(0.85f, 0.85f, 0.7f), true);
        }

        // The corner buildings of the crossroads.
        for (int x = -1; x <= 1; x += 2)
            for (int z = -1; z <= 1; z += 2)
                House(houses, t, new Vector3(x * (Walk + Plot * 0.5f), 0f, z * (Walk + Plot * 0.5f)), random);

        // The one no-pedestrians sign, beside the start in the middle of the crossroads.
        ForestBuildKit.Box("Start Board Post", t, new Vector3(2.3f, 0.7f, 1.4f), new Vector3(0.12f, 1.4f, 0.12f), metal, false);
        NoWalkingSign(t, StartSignName, StartSignAt, StartSignTurn, StartSignSize);

        // The tower to the north (CityStreetsLook moves it nearer), with a beacon on top.
        Transform tower = ForestBuildKit.New("Treasure Tower", t).transform;
        tower.localPosition = new Vector3(0f, 0f, 230f);
        CityBuildKit.Fitted(tower, CityBuildKit.CityFolder, "building-skyscraper-a", Vector3.zero, new Vector3(22f, 80f, 22f), 0f, false);
        GameObject top = ForestBuildKit.Primitive(PrimitiveType.Sphere, "Beacon", tower, new Vector3(0f, 82f, 0f), Vector3.one * 3f,
            Quaternion.identity, beacon);
        CityBuildKit.NoShadow(top);

        // A far skyline all around (no colliders).
        Transform skyline = ForestBuildKit.New("Skyline", t).transform;
        for (int i = 0; i < 28; i++)
        {
            float a = i * Mathf.PI * 2f / 28f + 0.05f;
            float r = 120f + (float)random.NextDouble() * 70f;
            var at = new Vector3(Mathf.Sin(a) * r, 0f, Mathf.Cos(a) * r);
            if (Mathf.Abs(at.x) < 30f && at.z > 0f) continue;   // keep the view to the tower clear
            string name = "low-detail-building-" + (char)('a' + random.Next(14));
            CityBuildKit.Fitted(skyline, CityBuildKit.CityFolder, name, at, new Vector3(16f, 18f + (float)random.NextDouble() * 30f, 16f),
                random.Next(4) * 90f, false);
        }

        // The crowd (CityStreetsCrowdBuilder, also its own menu).
        CityStreetsCrowdBuilder.Build(t);

        // The look component, the mist, the light.
        CityStreetsLook look = Undo.AddComponent<CityStreetsLook>(root);
        var so = new SerializedObject(look);
        CityBuildKit.SetArray(so.FindProperty("signs"), new Object[4]);   // no treasure marks since 2026-12-07
        CityBuildKit.SetArray(so.FindProperty("lamps"), lamps);
        so.FindProperty("tower").objectReferenceValue = tower;
        so.FindProperty("halfStreet").floatValue = Walk;
        so.FindProperty("loopAt").floatValue = LoopAt;
        so.ApplyModifiedPropertiesWithoutUndo();
        Undo.AddComponent<CityFog>(root);
        ForestBuildKit.SetRef(stage, "look", look);
        var night = new Color(0.16f, 0.18f, 0.24f);
        CityBuildKit.Look(new Color(0.34f, 0.36f, 0.46f), new Color(0.65f, 0.72f, 0.95f), 0.35f, new Vector3(60f, 30f, 0f), night, 0.006f);

        ForestBuildKit.Finish(root,
            "반복되는 거리를 만들고 씬을 저장했습니다.\n" + CityBuildKit.SceneFolder + "/Stage_CityStreets.unity\n\n" +
            "· 밤의 교차로 하나 + 네 골목. 골목 끝 안개 속에서 반대편 골목으로 이어짐(같은 교차로로 돌아옴)\n" +
            "· 교차로를 오가는 행인 10명은 세 골목으로만 들어감 — 아무도 들어가지 않는 골목이 맞는 길(거기서 나오는 사람은 있음)\n" +
            "· 틀린 길로 돌아오면 그 골목의 가로등이 켜져 있음, 맞는 길이면 북쪽 빌딩이 가까워짐\n" +
            "· 난이도: 교차로 수 City Street Crossings (쉬움 4 · 보통 5 · 어려움 6)\n" +
            "· 건물은 칸에 맞춰 늘려 놓았습니다. 옮기거나 바꿔도 됩니다.", DialogTitle);
    }

    // Menu: in an existing Stage_CityStreets, removes the sign gates over the four streets (boards,
    // posts, beams) and puts the no-pedestrians sign beside the start in place of the treasure-mark
    // board; the rest of the street, and anything moved by hand, stays. A moved sign keeps its place.
    [MenuItem("NaWaBa/도시 거리 표지판 정리 (Stage_CityStreets)")]
    private static void SwapSignsMenu()
    {
        if (EditorApplication.isPlaying) return;
        string path = CityBuildKit.SceneFolder + "/Stage_CityStreets.unity";
        if (!UnityEditor.SceneManagement.EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        UnityEngine.SceneManagement.Scene scene = UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene();
        if (scene.path != path)
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null)
            {
                EditorUtility.DisplayDialog(DialogTitle, path + " 이 없습니다. 먼저 '도시 반복되는 거리 만들기'를 실행하세요.", "확인");
                return;
            }
            scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(path, UnityEditor.SceneManagement.OpenSceneMode.Single);
        }
        GameObject root = ForestBuildKit.FindRoot(scene, RootName);
        if (root == null)
        {
            EditorUtility.DisplayDialog(DialogTitle, "\"" + RootName + "\"가 없습니다. 먼저 '도시 반복되는 거리 만들기'를 실행하세요.", "확인");
            return;
        }
        ForestBuildKit.UndoName = "No Walking Signs";
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName(ForestBuildKit.UndoName);
        Transform t = root.transform;
        int removed = 0;
        for (int street = 0; street < 4; street++)
        {
            Transform s = t.Find("Street " + street);
            if (s == null) continue;
            foreach (string old in OldStreetSigns)
            {
                Transform o;
                while ((o = s.Find(old)) != null)
                {
                    Undo.DestroyObjectImmediate(o.gameObject);
                    removed++;
                }
            }
        }
        Swap(t, StartSignAt, StartSignTurn, StartSignSize, StartSignName, "Start Mark", StartSignName);
        CityStreetsLook look = root.GetComponent<CityStreetsLook>();
        if (look != null)
        {
            var so = new SerializedObject(look);
            Undo.RecordObject(look, ForestBuildKit.UndoName);
            CityBuildKit.SetArray(so.FindProperty("signs"), new Object[4]);
        }
        Undo.CollapseUndoOperations(group);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
        UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
        EditorUtility.DisplayDialog(DialogTitle,
            $"골목 위 표지판·기둥·들보 {removed}개를 지우고, 가운데(시작 위치) 표지판을 '사람 금지' 표지판으로 바꾼 뒤 씬을 저장했습니다.\n(Undo 한 번으로 되돌릴 수 있습니다)", "확인");
    }

    // Replaces the old sign(s) under "parent" by a no-pedestrians sign at the old one's place.
    private static void Swap(Transform parent, Vector3 at, Quaternion turn, float size, string name, params string[] oldNames)
    {
        foreach (string old in oldNames)
        {
            Transform o;
            while ((o = parent.Find(old)) != null)
            {
                at = o.localPosition;
                turn = o.localRotation;
                Undo.DestroyObjectImmediate(o.gameObject);
            }
        }
        NoWalkingSign(parent, name, at, turn, size);
    }

    // A round "no pedestrians" sign: red disc, white face, a black walking figure and a red slash,
    // on the local +Z side, centred at "center"; size = diameter (m). Layers 1.5-2.5 cm apart (no
    // two faces on one plane); no colliders, no shadows.
    internal static GameObject NoWalkingSign(Transform parent, string name, Vector3 center, Quaternion rotation, float size)
    {
        Material red = CityBuildKit.Mat("CitySignRed", new Color(0.82f, 0.1f, 0.1f));
        Material white = CityBuildKit.Mat("CitySignWhite", new Color(0.95f, 0.95f, 0.92f));
        Material black = CityBuildKit.Mat("CitySignFigure", new Color(0.07f, 0.07f, 0.08f));
        Transform root = ForestBuildKit.New(name, parent).transform;
        root.localPosition = center;
        root.localRotation = rotation;
        float d = size;
        Quaternion flat = Quaternion.Euler(90f, 0f, 0f);   // a cylinder's axis along local Z

        // Discs: the cylinder primitive is 2 m tall at scale 1, so scale.y = half the thickness.
        ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Red Ring", root, new Vector3(0f, 0f, 0f), new Vector3(d, 0.02f, d), flat, red);
        ForestBuildKit.Primitive(PrimitiveType.Cylinder, "White Face", root, new Vector3(0f, 0f, 0.025f), new Vector3(d * 0.78f, 0.02f, d * 0.78f), flat, white);

        // The walking figure.
        Transform fig = ForestBuildKit.New("Figure", root).transform;
        fig.localPosition = new Vector3(0f, 0f, 0.06f);
        const float t = 0.02f;
        ForestBuildKit.Primitive(PrimitiveType.Sphere, "Head", fig, new Vector3(0.02f * d, 0.22f * d, 0f), new Vector3(0.11f * d, 0.11f * d, t), Quaternion.identity, black);
        ForestBuildKit.Primitive(PrimitiveType.Cube, "Body", fig, new Vector3(0f, 0.05f * d, 0f), new Vector3(0.09f * d, 0.22f * d, t), Quaternion.Euler(0f, 0f, -8f), black);
        ForestBuildKit.Primitive(PrimitiveType.Cube, "Arm (front)", fig, new Vector3(0.05f * d, 0.06f * d, 0f), new Vector3(0.045f * d, 0.17f * d, t), Quaternion.Euler(0f, 0f, 32f), black);
        ForestBuildKit.Primitive(PrimitiveType.Cube, "Arm (back)", fig, new Vector3(-0.05f * d, 0.06f * d, 0f), new Vector3(0.045f * d, 0.17f * d, t), Quaternion.Euler(0f, 0f, -32f), black);
        ForestBuildKit.Primitive(PrimitiveType.Cube, "Leg (front)", fig, new Vector3(0.05f * d, -0.14f * d, 0f), new Vector3(0.055f * d, 0.22f * d, t), Quaternion.Euler(0f, 0f, 24f), black);
        ForestBuildKit.Primitive(PrimitiveType.Cube, "Leg (back)", fig, new Vector3(-0.05f * d, -0.14f * d, 0f), new Vector3(0.055f * d, 0.22f * d, t), Quaternion.Euler(0f, 0f, -24f), black);

        // The slash over it, top left to bottom right.
        ForestBuildKit.Primitive(PrimitiveType.Cube, "Slash", root, new Vector3(0f, 0f, 0.085f), new Vector3(0.08f * d, 0.76f * d, t), Quaternion.Euler(0f, 0f, 45f), red);

        CityBuildKit.NoShadow(root.gameObject);
        return root.gameObject;
    }

    // A city kit building filling a square plot (local to "frame", put under "parent").
    private static void House(Transform parent, Transform frame, Vector3 local, System.Random random, float widthScale = 1f)
    {
        Vector3 world = frame.TransformPoint(local);
        Vector3 bottom = parent.InverseTransformPoint(world);
        float yaw = Mathf.Round((frame.eulerAngles.y - parent.eulerAngles.y) / 90f) * 90f + random.Next(4) * 90f;
        float height = 9f + (float)random.NextDouble() * 9f;
        string name = Buildings[random.Next(Buildings.Length)];
        CityBuildKit.Fitted(parent, CityBuildKit.CityFolder, name, bottom, new Vector3(Plot * widthScale, height, Plot), yaw, true);
    }
}
