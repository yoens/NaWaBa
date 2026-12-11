using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Shared pieces for the space game builders (우주 = code region 4, 2026-12-08):
//   SpaceDebrisBuilder (1 잔해 지대 돌파), SpaceGravityBuilder (2 중력 전환실),
//   SpaceObservatoryBuilder (3 orbital observatory), SpacewalkBuilder (4 spacewalk).
// Begin = ForestBuildKit.Begin for a space scene (Assets/Scenes/Stage5, copied from the last city
// stage), then the space games are put in their order in NaWaBaStages (each builder can run first).
public static class SpaceBuildKit
{
    public const string SceneFolder = "Assets/Scenes/Stage5";
    public const string SpaceFolder = "Assets/Prefabs/space";
    public const int Region = 4;

    public static readonly string[] SourceScenes =
    {
        "Assets/Scenes/Stage4/Stage_CityVault.unity", "Assets/Scenes/Stage3/Stage_Vault.unity", "Assets/Scenes/Stage1/Stage_Gate.unity",
    };

    public static readonly string[] PlayOrder = { "Stage_Debris", "Stage_Gravity", "Stage_Observatory", "Stage_Spacewalk" };

    public static readonly string[] SpaceRoots =
        { "SpaceDebris (built)", "SpaceGravity (built)", "Spacewalk (built)", "SpaceObservatory (built)", "Space Sky (built)" };

    public static ClimbActorController Begin<T>(string sceneName, string title, string rootName, string dialogTitle)
        where T : MonoBehaviour, IStageFlow
    {
        if (EditorApplication.isPlaying) return null;
        if (!AssetDatabase.IsValidFolder(SceneFolder)) AssetDatabase.CreateFolder("Assets/Scenes", "Stage5");
        if (ForestBuildKit.Kit(SpaceFolder, "meteor") == null)
        {
            EditorUtility.DisplayDialog(dialogTitle, SpaceFolder + " 에서 Kenney 우주 프리팹(meteor)을 찾지 못했습니다.", "OK");
            return null;
        }
        var remove = new List<string>(ForestBuildKit.CopiedCourses);
        remove.AddRange(CityBuildKit.CityRoots);
        remove.AddRange(SpaceRoots);
        ClimbActorController actor = ForestBuildKit.Begin<T>(SceneFolder + "/" + sceneName + ".unity", SourceScenes, title, Region,
            dialogTitle, rootName, remove.ToArray(), out _);
        if (actor == null) return null;
        // A sky left from an earlier build (the stars are rebuilt with the map).
        GameObject oldSky = ForestBuildKit.FindRoot(actor.gameObject.scene, "Space Sky (built)");
        if (oldSky != null) Undo.DestroyObjectImmediate(oldSky);
        OrderRegion();
        MirrorCaveBuilder.RoundPlayerCollider(actor);
        return actor;
    }

    public static void SetFallBelow(ClimbActorController actor, float metres)
    {
        var so = new SerializedObject(actor);
        SerializedProperty fall = so.FindProperty("fallResetY");
        if (fall == null) return;
        fall.floatValue = actor.transform.position.y - metres;
        so.ApplyModifiedProperties();
    }

    // The space games in PlayOrder, wherever each was registered (the stage list and the Build Profile).
    public static void OrderRegion()
    {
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
        if (OrderScenes(EditorBuildSettings.globalScenes, out var global)) EditorBuildSettings.globalScenes = global;
        if (OrderScenes(EditorBuildSettings.scenes, out var active)) EditorBuildSettings.scenes = active;
    }

    private static bool OrderScenes(EditorBuildSettingsScene[] scenes, out EditorBuildSettingsScene[] ordered)
    {
        ordered = scenes;
        var bSlots = new List<int>();
        for (int i = 0; i < scenes.Length; i++)
            if (System.Array.IndexOf(PlayOrder, System.IO.Path.GetFileNameWithoutExtension(scenes[i].path)) >= 0) bSlots.Add(i);
        var bSorted = bSlots.Select(i => scenes[i])
            .OrderBy(s => System.Array.IndexOf(PlayOrder, System.IO.Path.GetFileNameWithoutExtension(s.path))).ToList();
        bool bChanged = false;
        for (int k = 0; k < bSlots.Count; k++)
            if (scenes[bSlots[k]].path != bSorted[k].path) { scenes[bSlots[k]] = bSorted[k]; bChanged = true; }
        return bChanged;
    }

    // ---------- materials ----------

    public static Material Mat(string name, Color color) => ClimbCourseBuilder.MaterialAsset(name, color);

    // A glowing material (emission on): stars, lamps, beacons, pads. Kept up to date on every build.
    public static Material Glow(string name, Color color, float strength = 2f)
    {
        Material m = ClimbCourseBuilder.MaterialAsset(name, color);
        if (m == null) return null;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        m.color = color;
        m.EnableKeyword("_EMISSION");
        if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", color * strength);
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        EditorUtility.SetDirty(m);
        return m;
    }

    // ---------- models ----------

    public static GameObject Fitted(Transform parent, string name, Vector3 bottom, Vector3 size, float yaw = 0f) =>
        CityBuildKit.Fitted(parent, SpaceFolder, name, bottom, size, yaw, false);

    public static GameObject Scaled(Transform parent, string name, Vector3 bottom, float height, float yaw = 0f) =>
        ForestBuildKit.Scaled(parent, SpaceFolder, name, bottom, height, yaw);

    // A kit model centred at "centre" and scaled to fit a cube of "size" (rocks and meteors, any turn).
    public static GameObject Centred(Transform parent, string name, Vector3 centre, float size, Quaternion rotation)
    {
        GameObject prefab = ForestBuildKit.Kit(SpaceFolder, name);
        if (prefab == null) return null;
        Bounds b = ForestBuildKit.Measure(prefab);
        float scale = size / Mathf.Max(0.01f, Mathf.Max(b.size.x, b.size.y, b.size.z));
        var piece = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent.gameObject.scene);
        Undo.RegisterCreatedObjectUndo(piece, ForestBuildKit.UndoName);
        piece.transform.SetParent(parent, false);
        piece.transform.localScale = piece.transform.localScale * scale;
        piece.transform.localRotation = rotation;
        piece.transform.localPosition = centre - rotation * (b.center * scale);
        return piece;
    }

    public static void NoShadow(GameObject go) => CityBuildKit.NoShadow(go);

    // ---------- the sky ----------

    // Dark space: no fog, a faint blue ambient, a hard white sun; stars round the camera, a far
    // planet with a ring and a distant sun glow. "Space Sky (built)" (a root of its own).
    public static void Sky(UnityEngine.SceneManagement.Scene scene, Vector3 around, int seed)
    {
        CityBuildKit.Look(new Color(0.22f, 0.25f, 0.34f), new Color(1f, 0.97f, 0.92f), 1.25f, new Vector3(38f, -40f, 0f),
            new Color(0.01f, 0.012f, 0.03f), 0f);
        GameObject sky = ForestBuildKit.New("Space Sky (built)", null);
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(sky, scene);
        sky.transform.position = around;
        GameObject stars = ForestBuildKit.New("Stars", sky.transform);
        SpaceStarfield field = Undo.AddComponent<SpaceStarfield>(stars);
        field.Configure(Glow("SpaceStar", new Color(0.95f, 0.95f, 1f), 3f), 1500, 420f, seed);
        EditorUtility.SetDirty(field);

        Material planet = Mat("SpacePlanet", new Color(0.36f, 0.5f, 0.78f));
        Material band = Mat("SpacePlanetBand", new Color(0.55f, 0.66f, 0.86f));
        Material ring = Glow("SpacePlanetRing", new Color(0.75f, 0.68f, 0.52f), 0.6f);
        Vector3 at = new Vector3(-160f, 40f, 300f);
        NoShadow(ForestBuildKit.Primitive(PrimitiveType.Sphere, "Planet", sky.transform, at, Vector3.one * 150f, Quaternion.identity, planet));
        NoShadow(ForestBuildKit.Primitive(PrimitiveType.Sphere, "Planet Band", sky.transform, at, new Vector3(151f, 40f, 151f),
            Quaternion.Euler(0f, 0f, 14f), band));
        NoShadow(ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Planet Ring", sky.transform, at, new Vector3(260f, 0.4f, 260f),
            Quaternion.Euler(8f, 0f, 14f), ring));
        NoShadow(ForestBuildKit.Primitive(PrimitiveType.Sphere, "Far Sun", sky.transform, new Vector3(260f, 120f, -200f), Vector3.one * 22f,
            Quaternion.identity, Glow("SpaceSun", new Color(1f, 0.92f, 0.75f), 4f)));
        NoShadow(ForestBuildKit.Primitive(PrimitiveType.Sphere, "Moon", sky.transform, new Vector3(120f, 70f, 260f), Vector3.one * 26f,
            Quaternion.identity, Mat("SpaceMoon", new Color(0.6f, 0.58f, 0.56f))));
        // The far camera plane must reach the sky.
        foreach (Camera cam in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (cam.gameObject.scene != scene || cam.farClipPlane >= 900f) continue;
            Undo.RecordObject(cam, ForestBuildKit.UndoName);
            cam.farClipPlane = 900f;
        }
    }

    // The camera lock of a space stage (Follow or Side), on its own object under the map root.
    public static SpaceViewLock ViewLock(Transform root, SpaceViewLock.Mode mode, Transform frame, float pitch, float distance,
        Transform[] rooms = null)
    {
        GameObject go = ForestBuildKit.New("View Lock", root);
        SpaceViewLock v = Undo.AddComponent<SpaceViewLock>(go);
        v.Configure(mode, frame, pitch, distance, rooms);
        EditorUtility.SetDirty(v);
        return v;
    }

    public static void Point(Transform parent, Vector3 at, Color color, float range, float intensity) =>
        ForestBuildKit.Lamp(parent, at, color, range, intensity);

    public static void CargoLights(Transform parent, Vector3 centre)
    {
        Material steel = Mat("SpaceMetal", new Color(0.55f, 0.57f, 0.62f));
        Material gold = Glow("MarkLampOn", new Color(1f, 0.85f, 0.35f), 4f);
        foreach (int side in new[] {-1, 1})
        {
            Vector3 foot = centre + new Vector3(side * 1.55f, 0f, 0f);
            ForestBuildKit.Box("Beacon Mast", parent, foot + Vector3.up * 0.7f, new Vector3(0.12f, 2f, 0.12f), steel, false);
            ForestBuildKit.Primitive(PrimitiveType.Sphere, "Twin Beacon", parent, foot + Vector3.up * 1.75f,
                Vector3.one * 0.48f, Quaternion.identity, gold);
        }
    }

    public static TreasureChestFx Treasure(Transform parent, Vector3 at, float yaw)
    {
        GameObject chest = ForestBuildKit.Scaled(parent, ForestBuildKit.PlatformerFolder, "chest", at, 1.3f, yaw);
        GameObject host = ForestBuildKit.New(TreasureFxBuilder.HostName, parent);
        host.transform.localPosition = at;
        return TreasureFxBuilder.Add(host, chest != null ? chest.transform : host.transform, ForestBuildKit.UndoName);
    }
}
