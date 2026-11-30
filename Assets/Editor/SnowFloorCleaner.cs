using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Menu "NaWaBa/눈 바닥 블록 없애기 (1~3스테이지)": takes the Kenney snow blocks off the walking floor
// of stage 1 (start pad, slope, summit), stage 2's start (the same summit) and the castle
// courtyard (stage 2's arrival = stage 3's courtyard), leaving one smooth snow surface (the blocks' edges showed as a grid of squares). Only those
// blocks are deleted; walls, trees, props and everything else stay. The start pad gets the
// summit's snow material (it was grey under the blocks). The builders no longer lay these blocks.
public static class SnowFloorCleaner
{
    private const string DodgeScene = "Assets/Scenes/Stage1/Stage_Dodge.unity";
    private const string ClimbScene = "Assets/Scenes/Stage1/Stage_Climb.unity";
    private const string GateScene = "Assets/Scenes/Stage1/Stage_Gate.unity";

    [MenuItem("NaWaBa/눈 바닥 블록 없애기 (1~3스테이지)")]
    private static void Run()
    {
        if (!EditorUtility.DisplayDialog("NaWaBa 눈 바닥",
                "1스테이지(시작판·경사·정상), 2스테이지 시작 부분, 성 앞 마당(2스테이지 도착·3스테이지)의 바닥 눈 블록을 지우고 매끈한 눈 바닥만 남깁니다.\n\n" +
                "· 벽·나무·소품·체크포인트 등 다른 것은 그대로입니다.\n" +
                "· 세 씬이 저장됩니다. 되돌리려면 git을 사용하세요.",
                "지우기", "취소"))
            return;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        string start = SceneManager.GetActiveScene().path;
        var report = new List<string>();
        try
        {
            report.Add(CleanDodge());
            report.Add(CleanClimb());
            report.Add(CleanGate());
        }
        finally
        {
            if (!string.IsNullOrEmpty(start) && File.Exists(start)) EditorSceneManager.OpenScene(start, OpenSceneMode.Single);
        }
        string text = string.Join("\n", report);
        Debug.Log("[눈 바닥] " + text);
        EditorUtility.DisplayDialog("NaWaBa 눈 바닥", text, "확인");
    }

    private static string CleanDodge()
    {
        if (!File.Exists(DodgeScene)) return "Stage_Dodge: 씬 없음";
        Scene scene = EditorSceneManager.OpenScene(DodgeScene, OpenSceneMode.Single);
        SnowSlope slope = Object.FindFirstObjectByType<SnowSlope>();
        if (slope == null) return "Stage_Dodge: SnowSlope 없음";
        Transform ground = slope.transform.Find(SnowSlope.BuiltName + "/Ground");
        if (ground == null) return "Stage_Dodge: 'SnowSlope (built)/Ground' 없음 (눈 비탈 만들기를 먼저 실행)";

        int removed = 0;
        var tiles = new List<GameObject>();
        foreach (Transform child in ground)
            if (child.name.StartsWith("SnowTile")) tiles.Add(child.gameObject);
        foreach (GameObject tile in tiles)
        {
            Undo.DestroyObjectImmediate(tile);
            removed++;
        }

        // The pad was grey under the blocks: give it the summit's snow.
        Transform pad = ground.Find("StartPad"), summit = ground.Find("Summit");
        Renderer padRenderer = pad != null ? pad.GetComponent<Renderer>() : null;
        Renderer summitRenderer = summit != null ? summit.GetComponent<Renderer>() : null;
        if (padRenderer != null && summitRenderer != null && summitRenderer.sharedMaterial != null)
        {
            Undo.RecordObject(padRenderer, "NaWaBa 눈 바닥");
            padRenderer.sharedMaterial = summitRenderer.sharedMaterial;
        }

        // Later rebuilds (눈 비탈 만들기) keep the smooth floor.
        var so = new SerializedObject(slope);
        SerializedProperty flag = so.FindProperty("groundTiles");
        if (flag != null)
        {
            flag.boolValue = false;
            so.ApplyModifiedProperties();
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        return $"Stage_Dodge: 눈 블록 {removed}개 삭제";
    }

    private static string CleanClimb()
    {
        if (!File.Exists(ClimbScene)) return "Stage_Climb: 씬 없음";
        Scene scene = EditorSceneManager.OpenScene(ClimbScene, OpenSceneMode.Single);
        // Collect first, delete after: deleting while walking the hierarchy leaves destroyed
        // entries in the list being walked.
        int starts = 0;
        var tiles = new List<GameObject>();
        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "00_SummitStart")
                {
                    starts++;
                    foreach (Transform child in t)
                        if (child.name.StartsWith("block-snow-large")) tiles.Add(child.gameObject);
                }
                // The arrival courtyard's snow blocks sit in one "FloorTiles" group.
                else if (t.name == "FloorTiles") tiles.Add(t.gameObject);
            }
        int removed = 0;
        foreach (GameObject tile in tiles)
        {
            if (tile == null) continue;
            Undo.DestroyObjectImmediate(tile);
            removed++;
        }
        if (removed == 0) return starts == 0 ? "Stage_Climb: '00_SummitStart' 없음 (변경 없음)" : "Stage_Climb: 지울 눈 블록 없음";
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        return $"Stage_Climb: 시작 부분 블록 / 도착 마당 블록 묶음 {removed}개 삭제";
    }

    // Stage 3's courtyard: the "FloorTiles" group(s) of snow blocks.
    private static string CleanGate()
    {
        if (!File.Exists(GateScene)) return "Stage_Gate: 씬 없음";
        Scene scene = EditorSceneManager.OpenScene(GateScene, OpenSceneMode.Single);
        var groups = new List<GameObject>();
        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == "FloorTiles") groups.Add(t.gameObject);
        int removed = 0;
        foreach (GameObject g in groups)
        {
            if (g == null) continue;
            Undo.DestroyObjectImmediate(g);
            removed++;
        }
        if (removed == 0) return "Stage_Gate: 지울 눈 블록 없음";
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        return $"Stage_Gate: 마당 눈 블록 묶음 {removed}개 삭제";
    }
}
