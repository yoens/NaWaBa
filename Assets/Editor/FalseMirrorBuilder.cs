using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Menu: NaWaBa > 도시 거짓 거울 만들기 (Stage_FalseMirror)
// Region 4 (도시, code region 3), game 3 - the first city game built (user plan 2026-12-03: the
// mirror room is prototyped first). First run copies Stage_Vault (or Stage_Aqueduct / Stage_Gate)
// to Assets/Scenes/Stage4/Stage_FalseMirror, swaps the controller for FalseMirrorStageController
// and registers the scene in region 3. Every run (re)builds "FalseMirror (built)":
//   · a 12 x 12 m office-like room, 4.2 m high, a floor-length mirror (4.4 x 3.2 m) in the middle
//     of each wall, furniture kit props in the corners (different in each corner, so the
//     reflections can be read);
//   · in front of each mirror a floor panel on a hinge over a dark shaft (a false mirror drops it);
//   · FalseMirrorRoom on the root: at run time it copies "Interior" mirrored behind each glass and
//     a mirrored copy of the character into it. Anything moved or added inside Interior is
//     reflected too (keep it inside the room; nothing static-batched).
// The glass ("Mirrors") is not part of Interior. Its collider keeps the player and the camera out.
public static class FalseMirrorBuilder
{
    private const string ScenePath = CityBuildKit.SceneFolder + "/Stage_FalseMirror.unity";
    private const string StageTitle = "도시 3 · 거짓 거울";
    private const string RootName = "FalseMirror (built)";
    private const string DialogTitle = "NaWaBa · 도시 거짓 거울";
    private const string FurnitureFolder = CityBuildKit.FurnitureFolder;

    // Room measures (m). The player starts 1.2 m south of the middle, facing +Z.
    private const float R = 6f;          // half size (inner)
    private const float H = 4.2f;        // ceiling
    private const float T = 0.12f;       // wall thickness (thin: the mirror opening shows little reveal)
    private const float W = 4.4f;        // mirror width
    private const float MH = 3.2f;       // mirror height
    private const float D = 2.2f;        // floor panel depth in front of a mirror
    private const float Shaft = 14f;     // depth of the dark shaft below

    private static readonly Vector3 StartLocal = new Vector3(0f, 0f, -1.2f);

    private sealed class Mats
    {
        public Material floor, panel, wall, wainscot, frame, ceiling, lamp, dark, rug, gold, glass;
    }

    [MenuItem("NaWaBa/도시 거짓 거울 만들기 (Stage_FalseMirror)")]
    private static void Build()
    {
        ClimbActorController actor = CityBuildKit.Begin<FalseMirrorStageController>("Stage_FalseMirror", StageTitle, RootName, DialogTitle);
        if (actor == null) return;
        FalseMirrorStageController stage = Object.FindFirstObjectByType<FalseMirrorStageController>();
        Mats m = LoadMats();

        // The room around the player: the player stands at StartLocal, facing the +Z mirror.
        Quaternion yaw = Quaternion.Euler(0f, actor.transform.eulerAngles.y, 0f);
        GameObject root = ForestBuildKit.New(RootName, null);
        root.transform.SetPositionAndRotation(actor.transform.position - yaw * StartLocal, yaw);
        Transform t = root.transform;
        Transform interior = ForestBuildKit.New("Interior", t).transform;
        Transform mirrors = ForestBuildKit.New("Mirrors", t).transform;

        BuildFloor(interior, m);
        ForestBuildKit.Slab("Ceiling", interior, -R - T, R + T, -R - T, R + T, H, H + T, m.ceiling)
            .GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        for (int x = -1; x <= 1; x += 2)
            for (int z = -1; z <= 1; z += 2)
                NoShadow(ForestBuildKit.Box("Ceiling Lamp", interior, new Vector3(x * 2.6f, H - 0.03f, z * 2.6f),
                    new Vector3(1.4f, 0.06f, 1.4f), m.lamp, false));

        var trapdoors = new Transform[4];
        var glass = new Renderer[4];
        var glassColliders = new Collider[4];
        for (int i = 0; i < 4; i++)
        {
            trapdoors[i] = BuildWall(interior, i, m);
            BuildGlass(mirrors, i, m, out glass[i], out glassColliders[i]);
        }
        BuildProps(interior, m);

        FalseMirrorRoom room = Undo.AddComponent<FalseMirrorRoom>(root);
        var so = new SerializedObject(room);
        so.FindProperty("interior").objectReferenceValue = interior;
        so.FindProperty("halfSize").floatValue = R;
        so.FindProperty("mirrorWidth").floatValue = W;
        so.FindProperty("mirrorHeight").floatValue = MH;
        SetArray(so.FindProperty("trapdoors"), trapdoors);
        SetArray(so.FindProperty("glass"), glass);
        SetArray(so.FindProperty("glassColliders"), glassColliders);
        so.ApplyModifiedPropertiesWithoutUndo();
        ForestBuildKit.SetRef(stage, "room", room);
        ApplyRoomLight();

        ForestBuildKit.Finish(root,
            "거짓 거울 방을 만들고 씬을 저장했습니다.\n" + ScenePath + "\n\n" +
            "· 12 × 12 m 방, 벽마다 바닥까지 닿는 거울(4.4 × 3.2 m), 모서리마다 다른 가구\n" +
            "· 거울은 실행 중에 방(Interior)을 뒤집어 복사하고 캐릭터를 따라 움직이는 방식 — Interior 안에서 옮긴 것도 비침\n" +
            "· 네 거울 중 셋은 가짜(저마다 다르게 이상함), 하나만 진짜. 진짜로 걸어 들어가면 통과, 가짜면 앞 바닥이 꺼져 떨어짐(목숨 3)\n" +
            "· 난이도: 통과할 거울 수 False Mirror Passes(쉬움 4 · 보통 5 · 어려움 6), 늦게 따라 하는 시간 False Mirror Delay(1.2 · 0.9 · 0.7초)\n" +
            "· 도시 3번째 게임: 1 반복되는 거리 → 2 끝없는 엘리베이터 → 3 거짓 거울 → 4 움직이는 보물고 (순서는 자동 정리)", DialogTitle);
    }

    private static Mats LoadMats() => new Mats
    {
        floor = ClimbCourseBuilder.MaterialAsset("OfficeCarpet", new Color(0.36f, 0.4f, 0.46f)),
        panel = ClimbCourseBuilder.MaterialAsset("OfficeCarpet", new Color(0.36f, 0.4f, 0.46f)),
        wall = ClimbCourseBuilder.MaterialAsset("OfficeWall", new Color(0.86f, 0.84f, 0.78f)),
        wainscot = ClimbCourseBuilder.MaterialAsset("OfficeWainscot", new Color(0.42f, 0.32f, 0.24f)),
        frame = ClimbCourseBuilder.MaterialAsset("MirrorFrameGold", new Color(0.78f, 0.62f, 0.28f)),
        ceiling = ClimbCourseBuilder.MaterialAsset("OfficeCeiling", new Color(0.92f, 0.92f, 0.9f)),
        lamp = ClimbCourseBuilder.MaterialAsset("OfficeLampPanel", new Color(1f, 0.98f, 0.9f)),
        dark = ClimbCourseBuilder.MaterialAsset("MirrorShaftDark", new Color(0.02f, 0.02f, 0.03f)),
        rug = ClimbCourseBuilder.MaterialAsset("OfficeRugRed", new Color(0.55f, 0.18f, 0.16f)),
        gold = ClimbCourseBuilder.MaterialAsset("RuinGold", new Color(1f, 0.8f, 0.25f)),
        glass = GlassMaterial(),
    };

    // A clear, glossy pane (URP Lit, transparent). FalseMirrorRoom tints it per mirror.
    private static Material GlassMaterial()
    {
        Material g = ClimbCourseBuilder.MaterialAsset("MirrorGlass", new Color(0.75f, 0.85f, 0.95f, 0.1f));
        if (g == null) return null;
        var c = new Color(0.75f, 0.85f, 0.95f, 0.1f);
        g.SetColor("_BaseColor", c);
        g.color = c;
        g.SetFloat("_Surface", 1f);
        g.SetFloat("_Blend", 0f);
        g.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        g.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        if (g.HasProperty("_SrcBlendAlpha")) g.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        if (g.HasProperty("_DstBlendAlpha")) g.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        g.SetFloat("_ZWrite", 0f);
        if (g.HasProperty("_Smoothness")) g.SetFloat("_Smoothness", 0.95f);
        g.SetOverrideTag("RenderType", "Transparent");
        g.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        g.DisableKeyword("_ALPHATEST_ON");
        g.renderQueue = (int)RenderQueue.Transparent;
        EditorUtility.SetDirty(g);
        return g;
    }

    // ---------- floor ----------

    private static void BuildFloor(Transform interior, Mats m)
    {
        float inner = R - D;
        ForestBuildKit.Slab("Floor (middle)", interior, -inner, inner, -inner, inner, -T, 0f, m.floor);
        for (int x = -1; x <= 1; x += 2)
            for (int z = -1; z <= 1; z += 2)
                ForestBuildKit.Slab("Floor (corner)", interior, Mathf.Min(x * inner, x * (R + T)), Mathf.Max(x * inner, x * (R + T)),
                    Mathf.Min(z * inner, z * (R + T)), Mathf.Max(z * inner, z * (R + T)), -T, 0f, m.floor);
        // The rug and a gold mark where every mirror room starts (1.2 cm above the floor: no flicker).
        GameObject rug = ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Rug", interior, new Vector3(0f, 0.006f, 0f),
            new Vector3(3.6f, 0.006f, 3.6f), Quaternion.identity, m.rug);
        NoShadow(rug);
        NoShadow(ForestBuildKit.Primitive(PrimitiveType.Cube, "Start Mark", interior, new Vector3(0f, 0.014f, StartLocal.z),
            new Vector3(0.5f, 0.004f, 0.5f), Quaternion.Euler(0f, 45f, 0f), m.gold));
    }

    // ---------- one wall: wall pieces around the mirror, frame, floor beside the panel, the panel, the shaft ----------

    // The wall's frame: local x along the wall, local z = outward (towards the mirror plane at z = R).
    private static Transform BuildWall(Transform interior, int i, Mats m)
    {
        Vector3 n = FalseMirrorRoom.WallNormal(i);
        Transform w = ForestBuildKit.New(FalseMirrorRoom.WallFrameName(i), interior).transform;
        w.localRotation = Quaternion.LookRotation(n, Vector3.up);

        float half = W * 0.5f, post = 0.14f;
        ForestBuildKit.Slab("Wall (left)", w, -R - T, -half, R, R + T, 0f, H, m.wall);
        ForestBuildKit.Slab("Wall (right)", w, half, R + T, R, R + T, 0f, H, m.wall);
        ForestBuildKit.Slab("Wall (over the mirror)", w, -half, half, R, R + T, MH, H, m.wall);
        // Wainscot 1 cm proud of the wall (no flicker), up to the frame.
        ForestBuildKit.Slab("Wainscot (left)", w, -R, -half - post, R - 0.01f, R, 0f, 1.1f, m.wainscot, false);
        ForestBuildKit.Slab("Wainscot (right)", w, half + post, R, R - 0.01f, R, 0f, 1.1f, m.wainscot, false);
        // Gold frame.
        ForestBuildKit.Slab("Frame (left)", w, -half - post, -half, R - 0.09f, R, 0f, MH + post, m.frame, false);
        ForestBuildKit.Slab("Frame (right)", w, half, half + post, R - 0.09f, R, 0f, MH + post, m.frame, false);
        ForestBuildKit.Slab("Frame (top)", w, -half - post, half + post, R - 0.09f, R, MH, MH + post, m.frame, false);

        // Floor beside the panel (between the middle floor and the corners).
        float inner = R - D;
        ForestBuildKit.Slab("Floor (beside the mirror)", w, half, inner, inner, R, -T, 0f, m.floor);
        ForestBuildKit.Slab("Floor (beside the mirror)", w, -inner, -half, inner, R, -T, 0f, m.floor);

        // The panel: hinged at the mirror, it swings down into the shaft (FalseMirrorRoom).
        Transform hinge = ForestBuildKit.New("Trapdoor " + i, w).transform;
        hinge.localPosition = new Vector3(0f, 0f, R);
        hinge.localRotation = Quaternion.Euler(0f, 180f, 0f);   // its +Z points into the room
        ForestBuildKit.Slab("Floor Panel", hinge, -half, half, 0f, D, -T, 0f, m.panel);

        // The dark shaft below the panel (no colliders: the fall is scripted).
        ForestBuildKit.Slab("Shaft (left)", w, -half - 0.2f, -half, inner, R, -Shaft, -T, m.dark, false);
        ForestBuildKit.Slab("Shaft (right)", w, half, half + 0.2f, inner, R, -Shaft, -T, m.dark, false);
        ForestBuildKit.Slab("Shaft (inner)", w, -half, half, inner - 0.2f, inner, -Shaft, -T, m.dark, false);
        ForestBuildKit.Slab("Shaft (outer)", w, -half, half, R, R + 0.2f, -Shaft, -T, m.dark, false);
        ForestBuildKit.Slab("Shaft (bottom)", w, -half - 0.2f, half + 0.2f, inner - 0.2f, R + 0.2f, -Shaft - 0.2f, -Shaft, m.dark, false);
        return hinge;
    }

    private static void BuildGlass(Transform mirrors, int i, Mats m, out Renderer glass, out Collider solid)
    {
        Vector3 n = FalseMirrorRoom.WallNormal(i);
        Transform f = ForestBuildKit.New("Mirror " + i, mirrors).transform;
        f.localRotation = Quaternion.LookRotation(n, Vector3.up);
        GameObject pane = ForestBuildKit.Box("Glass", f, new Vector3(0f, MH * 0.5f, R - 0.005f), new Vector3(W, MH, 0.01f), m.glass, false);
        pane.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        glass = pane.GetComponent<Renderer>();
        // Keeps the player (and the follow camera) on this side; off while walking through.
        GameObject block = ForestBuildKit.New("Glass (solid)", f);
        block.layer = ForestBuildKit.GroundLayer;
        block.transform.localPosition = new Vector3(0f, MH * 0.5f, R + 0.1f);
        var box = block.AddComponent<BoxCollider>();
        box.size = new Vector3(W, MH, 0.2f);
        solid = box;
    }

    // ---------- props: a different piece in each corner, so the reflections can be read ----------

    private static void BuildProps(Transform interior, Mats m)
    {
        Transform props = ForestBuildKit.New("Props", interior).transform;
        Prop(props, "bookcaseOpen", new Vector3(4.6f, 0f, 5.55f), 180f, 2.2f);
        Prop(props, "pottedPlant", new Vector3(-5.2f, 0f, 5.2f), 0f, 1.6f);
        Prop(props, "loungeChair", new Vector3(5.0f, 0f, -5.0f), -135f, 1.0f);
        Prop(props, "lampSquareFloor", new Vector3(-5.3f, 0f, -5.3f), 45f, 1.9f);
        Prop(props, "sideTable", new Vector3(5.45f, 0f, 3.0f), 270f, 0.6f);
        Prop(props, "radio", new Vector3(5.45f, 0.6f, 3.0f), 270f, 0.3f, false);
        Prop(props, "coatRackStanding", new Vector3(-5.4f, 0f, -3.0f), 90f, 1.8f);
        Prop(props, "plantSmall2", new Vector3(-3.0f, 0f, 5.5f), 0f, 0.7f);
    }

    private static void Prop(Transform parent, string name, Vector3 bottom, float yaw, float height, bool solid = true)
    {
        GameObject piece = ForestBuildKit.Scaled(parent, FurnitureFolder, name, bottom, height, yaw);
        if (piece == null || !solid) return;
        // A plain box collider around the model (furniture prefabs have none).
        Renderer[] renderers = piece.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return;
        Bounds b = renderers[0].bounds;
        foreach (Renderer r in renderers) b.Encapsulate(r.bounds);
        GameObject block = ForestBuildKit.New(name + " (solid)", parent);
        block.layer = ForestBuildKit.GroundLayer;
        block.transform.position = b.center;
        block.transform.rotation = parent.rotation;
        var box = block.AddComponent<BoxCollider>();
        box.size = parent.InverseTransformVector(b.size);
        box.size = new Vector3(Mathf.Abs(box.size.x), Mathf.Abs(box.size.y), Mathf.Abs(box.size.z));
    }

    // ---------- light ----------

    // Light straight down and an even ambient: the same in the room and in its mirrored copies
    // (a slanted sun would light the reflections from the wrong side and look like a "difference").
    private static void ApplyRoomLight()
    {
        string undo = ForestBuildKit.UndoName;
        foreach (Light light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
        {
            if (light.type != LightType.Directional) continue;
            Undo.RecordObject(light, undo);
            Undo.RecordObject(light.transform, undo);
            light.color = new Color(1f, 0.97f, 0.9f);
            light.intensity = 0.9f;
            light.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        }
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.5f, 0.5f, 0.54f);
        RenderSettings.fog = false;
        foreach (ClimbCameraController follow in Object.FindObjectsByType<ClimbCameraController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            Camera camera = follow.GetComponent<Camera>();
            if (camera == null) continue;
            Undo.RecordObject(camera, undo);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
        }
    }

    // ---------- helpers ----------

    private static void NoShadow(GameObject go)
    {
        foreach (Renderer r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
    }

    private static void SetArray(SerializedProperty array, Object[] values)
    {
        array.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
    }
}
