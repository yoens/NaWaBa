using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Shared pieces for the city game builders (도시 = code region 3):
//   CityStreetsBuilder (1 반복되는 거리), LedFloorBuilder (2 빛나는 바닥),
//   FalseMirrorBuilder (3 거짓 거울), CityVaultBuilder (4 움직이는 보물고).
// Begin = ForestBuildKit.Begin for a city scene (Assets/Scenes/Stage4, copied from a forest
// stage), then the city games are put in their order in NaWaBaStages (each builder can run first).
public static class CityBuildKit
{
    public const string SceneFolder = "Assets/Scenes/Stage4";
    public const string CityFolder = "Assets/Prefabs/city";
    public const string FurnitureFolder = "Assets/Prefabs/furniture_kit";
    public const int Region = 3;

    public static readonly string[] SourceScenes =
    {
        // A clean city scene first: Stage_Vault now holds the jungle temple.
        "Assets/Scenes/Stage4/Stage_FalseMirror.unity", "Assets/Scenes/Stage3/Stage_Vault.unity", "Assets/Scenes/Stage3/Stage_Aqueduct.unity", "Assets/Scenes/Stage1/Stage_Gate.unity",
    };

    // The city games in play order (scene names).
    public static readonly string[] PlayOrder = { "Stage_CityStreets", "Stage_LedFloor", "Stage_FalseMirror", "Stage_CityVault" };

    // Roots of every city builder: removed from a copied scene.
    public static readonly string[] CityRoots =
        { "CityStreets (built)", "CityElevator (built)", "LedFloor (built)", "FalseMirror (built)", "CityVault (built)", "Cave Ceiling (built)", "Jungle Temple B (built)" };

    public static ClimbActorController Begin<T>(string sceneName, string title, string rootName, string dialogTitle)
        where T : MonoBehaviour, IStageFlow
    {
        if (EditorApplication.isPlaying) return null;
        if (!AssetDatabase.IsValidFolder(SceneFolder)) AssetDatabase.CreateFolder("Assets/Scenes", "Stage4");
        if (ForestBuildKit.Kit(FurnitureFolder, "desk") == null || ForestBuildKit.Kit(CityFolder, "building-a") == null)
        {
            EditorUtility.DisplayDialog(dialogTitle, CityFolder + " 와 " + FurnitureFolder + " 에서 Kenney 프리팹을 찾지 못했습니다.", "OK");
            return null;
        }
        var remove = new List<string>(ForestBuildKit.CopiedCourses);
        remove.AddRange(CityRoots);
        ClimbActorController actor = ForestBuildKit.Begin<T>(SceneFolder + "/" + sceneName + ".unity", SourceScenes, title, Region,
            dialogTitle, rootName, remove.ToArray(), out _);
        if (actor == null) return null;
        OrderRegion();
        MirrorCaveBuilder.RoundPlayerCollider(actor);
        // Falls count a little below this map's floor (the copied scene had its own height).
        var so = new SerializedObject(actor);
        SerializedProperty fall = so.FindProperty("fallResetY");
        if (fall != null)
        {
            fall.floatValue = actor.transform.position.y - 10f;
            so.ApplyModifiedProperties();
        }
        return actor;
    }

    // The city games in PlayOrder, wherever each was registered (the stage list and the Build Profile).
    public static void OrderRegion()
    {
        RetireElevator();
        var list = AssetDatabase.LoadAssetAtPath<NaWaBaStageList>("Assets/Resources/NaWaBaStages.asset");
        if (list != null)
        {
            var slots = new List<int>();
            for (int i = 0; i < list.stages.Count; i++)
                if (list.stages[i] != null && System.Array.IndexOf(PlayOrder, list.stages[i].sceneName) >= 0) slots.Add(i);
            var sorted = slots.Select(i => list.stages[i]).OrderBy(s => System.Array.IndexOf(PlayOrder, s.sceneName)).ToList();
            bool changed = false;
            for (int k = 0; k < slots.Count; k++)
                if (list.stages[slots[k]] != sorted[k]) { list.stages[slots[k]] = sorted[k]; changed = true; }
            if (changed)
            {
                EditorUtility.SetDirty(list);
                AssetDatabase.SaveAssets();
            }
        }
        var scenes = EditorBuildSettings.scenes.ToList();
        var bSlots = new List<int>();
        for (int i = 0; i < scenes.Count; i++)
            if (System.Array.IndexOf(PlayOrder, System.IO.Path.GetFileNameWithoutExtension(scenes[i].path)) >= 0) bSlots.Add(i);
        var bSorted = bSlots.Select(i => scenes[i])
            .OrderBy(s => System.Array.IndexOf(PlayOrder, System.IO.Path.GetFileNameWithoutExtension(s.path))).ToList();
        bool bChanged = false;
        for (int k = 0; k < bSlots.Count; k++)
            if (scenes[bSlots[k]].path != bSorted[k].path) { scenes[bSlots[k]] = bSorted[k]; bChanged = true; }
        if (bChanged) EditorBuildSettings.scenes = scenes.ToArray();
    }

    // 2026-12-28 (user): the LED floor replaces the endless elevator. Once Stage_LedFloor exists the
    // elevator leaves the stage list and the Build Profile; its scene and scripts are kept.
    private static void RetireElevator()
    {
        const string old = "Stage_Elevator";
        var list = AssetDatabase.LoadAssetAtPath<NaWaBaStageList>("Assets/Resources/NaWaBaStages.asset");
        if (list == null || list.IndexOf("Stage_LedFloor") < 0) return;
        if (list.stages.RemoveAll(s => s != null && s.sceneName == old) > 0)
        {
            EditorUtility.SetDirty(list);
            AssetDatabase.SaveAssets();
        }
        var scenes = EditorBuildSettings.scenes.ToList();
        if (scenes.RemoveAll(s => System.IO.Path.GetFileNameWithoutExtension(s.path) == old) > 0)
            EditorBuildSettings.scenes = scenes.ToArray();
    }

    public static Material Mat(string name, Color color) => ClimbCourseBuilder.MaterialAsset(name, color);

    // ---------- models ----------

    // A kit model stretched to fill a box (local centre bottom, size); optionally with a box collider
    // of that size (Ground). Returns the model.
    public static GameObject Fitted(Transform parent, string folder, string name, Vector3 bottom, Vector3 size, float yaw, bool solid)
    {
        GameObject prefab = ForestBuildKit.Kit(folder, name);
        if (prefab == null) return null;
        Bounds b = ForestBuildKit.Measure(prefab);
        bool turned = Mathf.Abs(Mathf.DeltaAngle(yaw, 90f)) < 1f || Mathf.Abs(Mathf.DeltaAngle(yaw, 270f)) < 1f;
        Vector3 want = turned ? new Vector3(size.z, size.y, size.x) : size;
        var scale = new Vector3(want.x / Mathf.Max(0.01f, b.size.x), want.y / Mathf.Max(0.01f, b.size.y), want.z / Mathf.Max(0.01f, b.size.z));
        var piece = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent.gameObject.scene);
        Undo.RegisterCreatedObjectUndo(piece, ForestBuildKit.UndoName);
        piece.transform.SetParent(parent, false);
        piece.transform.localScale = Vector3.Scale(piece.transform.localScale, scale);
        Quaternion rotation = Quaternion.Euler(0f, yaw, 0f);
        piece.transform.localRotation = rotation;
        piece.transform.localPosition = bottom - rotation * Vector3.Scale(new Vector3(b.center.x, b.min.y, b.center.z), scale);
        if (solid) Solid(parent, name + " (solid)", bottom + Vector3.up * (size.y * 0.5f), size);
        return piece;
    }

    // An invisible box collider (Ground) - kit models have none.
    public static GameObject Solid(Transform parent, string name, Vector3 center, Vector3 size)
    {
        GameObject go = ForestBuildKit.New(name, parent);
        go.layer = ForestBuildKit.GroundLayer;
        go.transform.localPosition = center;
        go.AddComponent<BoxCollider>().size = size;
        return go;
    }

    public static void NoShadow(GameObject go)
    {
        if (go == null) return;
        foreach (Renderer r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
    }

    // ---------- the treasure mark (CitySymbol) ----------

    // A board with the mark on its local +Z side, centred at "center". size = board height (m).
    public static CitySymbol Symbol(Transform parent, string name, Vector3 center, Quaternion rotation, float size,
        Material board, Material gold, bool withBoard = true)
    {
        Transform root = ForestBuildKit.New(name, parent).transform;
        root.localPosition = center;
        root.localRotation = rotation;
        float s = size;
        if (withBoard)
            NoShadow(ForestBuildKit.Box("Board", root, Vector3.zero, new Vector3(s * 1.5f, s, 0.1f), board, false));
        Transform mark = ForestBuildKit.New("Mark", root).transform;
        mark.localPosition = new Vector3(0f, 0f, 0.075f);
        float z = 0f, d = 0.03f;
        GameObject left = ForestBuildKit.Primitive(PrimitiveType.Cube, "Gem (left)", mark, new Vector3(-0.11f * s, 0.02f * s, z),
            new Vector3(0.16f * s, 0.42f * s, d), Quaternion.Euler(0f, 0f, -28f), gold);
        GameObject right = ForestBuildKit.Primitive(PrimitiveType.Cube, "Gem (right)", mark, new Vector3(0.11f * s, 0.02f * s, z),
            new Vector3(0.16f * s, 0.42f * s, d), Quaternion.Euler(0f, 0f, 28f), gold);
        GameObject dot = ForestBuildKit.Primitive(PrimitiveType.Sphere, "Dot", mark, new Vector3(0f, 0.34f * s, z),
            new Vector3(0.14f * s, 0.14f * s, d), Quaternion.identity, gold);
        ForestBuildKit.Primitive(PrimitiveType.Cube, "Bar", mark, new Vector3(0f, -0.3f * s, z),
            new Vector3(0.56f * s, 0.08f * s, d), Quaternion.identity, gold);
        NoShadow(mark.gameObject);
        CitySymbol symbol = Undo.AddComponent<CitySymbol>(root.gameObject);
        symbol.Configure(mark, dot, left.transform, right.transform);
        EditorUtility.SetDirty(symbol);
        return symbol;
    }

    // ---------- lamps ----------

    // A post lamp; returns its switch (CityLamp), with a point light when "light" is set.
    public static CityLamp PostLamp(Transform parent, string name, Vector3 bottom, float height, Material post, bool light,
        Color on, bool startLit)
    {
        Transform root = ForestBuildKit.New(name, parent).transform;
        root.localPosition = bottom;
        ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Post", root, new Vector3(0f, height * 0.5f, 0f),
            new Vector3(0.14f, height * 0.5f, 0.14f), Quaternion.identity, post);
        ForestBuildKit.Primitive(PrimitiveType.Cube, "Arm", root, new Vector3(0f, height, 0.25f),
            new Vector3(0.1f, 0.1f, 0.6f), Quaternion.identity, post);
        GameObject bulb = ForestBuildKit.Primitive(PrimitiveType.Sphere, "Bulb", root, new Vector3(0f, height - 0.12f, 0.5f),
            Vector3.one * 0.34f, Quaternion.identity, post);
        NoShadow(bulb);
        Light glow = null;
        if (light)
        {
            GameObject lightGo = ForestBuildKit.New("Light", root);
            lightGo.transform.localPosition = new Vector3(0f, height - 0.5f, 0.5f);
            glow = lightGo.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = on;
            glow.range = 11f;
            glow.intensity = 2.2f;
            glow.shadows = LightShadows.None;
        }
        CityLamp lamp = Undo.AddComponent<CityLamp>(root.gameObject);
        lamp.Configure(bulb.GetComponent<Renderer>(), glow, on, new Color(0.16f, 0.16f, 0.18f), startLit);
        EditorUtility.SetDirty(lamp);
        return lamp;
    }

    public static void Point(Transform parent, Vector3 at, Color color, float range, float intensity) =>
        ForestBuildKit.Lamp(parent, at, color, range, intensity);

    public static void SetArray(SerializedProperty array, Object[] values)
    {
        array.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
    }

    public static void SetInts(SerializedProperty array, int[] values)
    {
        array.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++) array.GetArrayElementAtIndex(i).intValue = values[i];
    }

    // Lights and ambient for the scene, and the follow camera's background.
    public static void Look(Color ambient, Color sun, float sunIntensity, Vector3 sunEuler, Color background, float fogDensity)
    {
        string undo = ForestBuildKit.UndoName;
        foreach (Light light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
        {
            if (light.type != LightType.Directional) continue;
            Undo.RecordObject(light, undo);
            Undo.RecordObject(light.transform, undo);
            light.color = sun;
            light.intensity = sunIntensity;
            light.transform.rotation = Quaternion.Euler(sunEuler);
        }
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = ambient;
        RenderSettings.fog = fogDensity > 0f;
        RenderSettings.fogMode = FogMode.Exponential;
        RenderSettings.fogDensity = fogDensity;
        RenderSettings.fogColor = background;
        foreach (ClimbCameraController follow in Object.FindObjectsByType<ClimbCameraController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            Camera camera = follow.GetComponent<Camera>();
            if (camera == null) continue;
            Undo.RecordObject(camera, undo);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = background;
        }
    }
}
