using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Menu: NaWaBa > 도시 거리 행인 만들기 (Stage_CityStreets)
// The crowd of the repeating streets: under "CityStreets (built)" a "Crowd" of ten passers-by
// (2026-12-07: no courier any more — the way is the street none of them walks into; a few carry
// plain bags), each a CityWalker + CityWalkerGait with one of the playable character models. Re-running replaces
// only "Crowd"; the street builder calls this too. Where they stand here does not matter: the stage
// moves them at run time.
public static class CityStreetsCrowdBuilder
{
    private const string RootName = "CityStreets (built)";
    private const string CrowdName = "Crowd";
    private const string DialogTitle = "NaWaBa · 도시 거리 행인";
    private const int PassersBy = 10;

    [MenuItem("NaWaBa/도시 거리 행인 만들기 (Stage_CityStreets)")]
    private static void BuildMenu()
    {
        if (EditorApplication.isPlaying) return;
        string path = CityBuildKit.SceneFolder + "/Stage_CityStreets.unity";
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Scene scene = EditorSceneManager.GetActiveScene();
        if (scene.path != path)
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null)
            {
                EditorUtility.DisplayDialog(DialogTitle, path + " 이 없습니다. 먼저 '도시 반복되는 거리 만들기'를 실행하세요.", "확인");
                return;
            }
            scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
        }
        GameObject root = ForestBuildKit.FindRoot(scene, RootName);
        if (root == null)
        {
            EditorUtility.DisplayDialog(DialogTitle, "\"" + RootName + "\"가 없습니다. 먼저 '도시 반복되는 거리 만들기'를 실행하세요.", "확인");
            return;
        }
        ForestBuildKit.UndoName = "Build " + CrowdName;
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName(ForestBuildKit.UndoName);
        int made = Build(root.transform);
        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        EditorUtility.DisplayDialog(DialogTitle, made > 0
            ? $"행인 {made}명을 만들고 씬을 저장했습니다.\n실행하면 교차로를 돌아다니며, 아무도 들어가지 않는 골목이 맞는 길입니다."
            : "캐릭터 모델(Assets/Data/Characters)을 찾지 못해 행인을 만들지 못했습니다.", "확인");
    }

    // Replaces "Crowd" under the streets' root. Returns how many walkers were made.
    internal static int Build(Transform root)
    {
        Transform old = root.Find(CrowdName);
        if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
        List<CharacterDefinition> models = Characters();
        if (models.Count == 0)
        {
            Debug.LogError("[CityStreets] no CharacterDefinition with a model under Assets: no crowd.");
            return 0;
        }

        Material[] plain =
        {
            CityBuildKit.Mat("CityBagBrown", new Color(0.36f, 0.24f, 0.14f)),
            CityBuildKit.Mat("CityBagBlue", new Color(0.18f, 0.26f, 0.45f)),
            CityBuildKit.Mat("CityBagGrey", new Color(0.4f, 0.41f, 0.44f)),
        };
        Material strap = CityBuildKit.Mat("CityBagStrap", new Color(0.12f, 0.1f, 0.09f));

        Transform crowd = ForestBuildKit.New(CrowdName, root).transform;
        var random = new System.Random(5);
        int first = random.Next(models.Count);
        for (int i = 0; i < PassersBy; i++)
        {
            Material bag = i % 3 == 0 ? null : plain[i % plain.Length];
            float a = i * Mathf.PI * 2f / PassersBy;
            Walker(crowd, $"Passer-by {i:00}", models[(first + i) % models.Count], bag, strap,
                new Vector3(Mathf.Sin(a) * 3.2f, 0f, Mathf.Cos(a) * 3.2f), a * Mathf.Rad2Deg + 180f);
        }
        return PassersBy;
    }

    private static void Walker(Transform crowd, string name, CharacterDefinition model, Material bag, Material strap,
        Vector3 at, float yaw)
    {
        GameObject go = ForestBuildKit.New(name, crowd);
        go.transform.localPosition = at;
        go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        var visual = (GameObject)PrefabUtility.InstantiatePrefab(model.VisualPrefab, crowd.gameObject.scene);
        Undo.RegisterCreatedObjectUndo(visual, ForestBuildKit.UndoName);
        visual.transform.SetParent(go.transform, false);
        // The character prefabs keep an offset on their root (see RemoteAvatar): stand on the walker.
        visual.transform.localPosition = Vector3.zero;
        visual.transform.localRotation = Quaternion.identity;
        foreach (Collider c in visual.GetComponentsInChildren<Collider>(true)) c.enabled = false;

        float h = 1f;
        Renderer[] rs = visual.GetComponentsInChildren<Renderer>();
        if (rs.Length > 0)
        {
            Bounds b = rs[0].bounds;
            foreach (Renderer r in rs) b.Encapsulate(r.bounds);
            h = Mathf.Max(0.3f, b.size.y);
        }
        if (bag != null)
        {
            // A satchel on the back (on the walker, not a bone: it stays readable on video).
            const float k = 1f;
            ForestBuildKit.Box("Bag", go.transform, new Vector3(0f, h * 0.5f, -h * 0.2f), new Vector3(0.34f, 0.32f, 0.16f) * h * k, bag, false);
            ForestBuildKit.Box("Bag Flap", go.transform, new Vector3(0f, h * 0.62f, -h * 0.2f - 0.08f * h * k), new Vector3(0.3f, 0.1f, 0.04f) * h * k, bag, false);
            ForestBuildKit.Box("Strap", go.transform, new Vector3(0f, h * 0.66f, -h * 0.1f), new Vector3(0.36f, 0.04f, 0.06f) * h, strap, false);
        }
        Undo.AddComponent<CityWalker>(go);
        Undo.AddComponent<CityWalkerGait>(go);
    }

    private static List<CharacterDefinition> Characters()
    {
        var list = new List<CharacterDefinition>();
        foreach (string guid in AssetDatabase.FindAssets("t:CharacterDefinition"))
        {
            var d = AssetDatabase.LoadAssetAtPath<CharacterDefinition>(AssetDatabase.GUIDToAssetPath(guid));
            if (d != null && d.VisualPrefab != null) list.Add(d);
        }
        list.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        return list;
    }
}
