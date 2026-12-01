using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Menu "NaWaBa/메인 메뉴 방 만들기·참가 버튼 (MainMenu)" (user decision 2026-12-01): puts the menu's
// SINGLE PLAY / CREATE ROOM / JOIN ROOM into the MainMenu scene itself, so they can be seen and
// moved in the editor. MULTIPLAYER becomes CREATE ROOM (MainMenuController.OpenCreateRoom), a copy
// below it JOIN ROOM (OpenJoinRoom); the three are spaced to fit. Run again: only the click targets,
// labels and missing button are fixed; positions you changed are kept (spacing only the first time).
public static class MainMenuRoomButtons
{
    private const string ScenePath = "Assets/Scenes/MainMenu.unity";
    private const float Step = 130f;

    [MenuItem("NaWaBa/메인 메뉴 방 만들기·참가 버튼 (MainMenu)")]
    public static void Build()
    {
        if (!File.Exists(ScenePath))
        {
            EditorUtility.DisplayDialog("NaWaBa 메인 메뉴", ScenePath + " 이(가) 없습니다.", "확인");
            return;
        }
        if (!EditorUtility.DisplayDialog("NaWaBa 메인 메뉴 방 버튼",
                "MainMenu 씬의 MULTIPLAYER 버튼을 '방 만들기'로 바꾸고, 그 아래에 '방 참가' 버튼을 만듭니다.\n\n" +
                "· 처음 실행할 때만 세 버튼의 간격을 맞춥니다(이후에는 직접 옮긴 위치를 유지).\n" +
                "· 씬이 저장됩니다. 되돌리려면 Undo(이 씬이 열린 동안) 또는 git을 사용하세요.",
                "적용", "취소"))
            return;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        Scene scene = SceneManager.GetActiveScene().path == ScenePath
            ? SceneManager.GetActiveScene()
            : EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        MainMenuController controller = Find<MainMenuController>(scene);
        Button single = FindButton(scene, "SinglePlayButton");
        Button create = FindButton(scene, "MultiPlayButton");
        if (controller == null || create == null)
        {
            EditorUtility.DisplayDialog("NaWaBa 메인 메뉴", "MainMenuController 또는 MultiPlayButton을 찾지 못했습니다.", "확인");
            return;
        }

        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();

        // CREATE ROOM
        Undo.RecordObject(create, "NaWaBa 메인 메뉴");
        SetClick(create, controller, nameof(MainMenuController.OpenCreateRoom));
        SetLabel(create, "CREATE ROOM");

        // JOIN ROOM (a copy of it, once)
        Button join = FindButton(scene, MainMenuController.JoinButtonName);
        bool firstTime = join == null;
        if (join == null)
        {
            GameObject copy = Object.Instantiate(create.gameObject, create.transform.parent);
            copy.name = MainMenuController.JoinButtonName;
            copy.transform.SetSiblingIndex(create.transform.GetSiblingIndex() + 1);
            Undo.RegisterCreatedObjectUndo(copy, "NaWaBa 메인 메뉴");
            join = copy.GetComponent<Button>();
        }
        Undo.RecordObject(join, "NaWaBa 메인 메뉴");
        SetClick(join, controller, nameof(MainMenuController.OpenJoinRoom));
        SetLabel(join, "JOIN ROOM");

        if (firstTime && single != null && single.transform is RectTransform top &&
            create.transform is RectTransform middle && join.transform is RectTransform bottom)
        {
            Undo.RecordObject(top, "NaWaBa 메인 메뉴");
            Undo.RecordObject(middle, "NaWaBa 메인 메뉴");
            Undo.RecordObject(bottom, "NaWaBa 메인 메뉴");
            Vector2 start = top.anchoredPosition + new Vector2(0f, 70f);
            top.anchoredPosition = start;
            middle.anchoredPosition = start - new Vector2(0f, Step);
            bottom.anchoredPosition = start - new Vector2(0f, Step * 2f);
        }

        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Selection.activeGameObject = join.gameObject;
        Debug.Log("[NaWaBa] 메인 메뉴: 방 만들기·방 참가 버튼 적용 (MainMenu 저장됨)", join);
    }

    // The button's only click: the controller's method (old persistent targets removed).
    private static void SetClick(Button button, MainMenuController controller, string method)
    {
        for (int i = button.onClick.GetPersistentEventCount() - 1; i >= 0; i--)
            UnityEventTools.RemovePersistentListener(button.onClick, i);
        UnityAction action = (UnityAction)System.Delegate.CreateDelegate(typeof(UnityAction), controller, method);
        UnityEventTools.AddPersistentListener(button.onClick, action);
        EditorUtility.SetDirty(button);
    }

    private static void SetLabel(Button button, string key)
    {
        TMP_Text label = button.GetComponentInChildren<TMP_Text>(true);
        if (label == null) return;
        Undo.RecordObject(label, "NaWaBa 메인 메뉴");
        label.text = Loc.T(key);
        LocalizedText localized = label.GetComponent<LocalizedText>();
        if (localized == null) localized = Undo.AddComponent<LocalizedText>(label.gameObject);
        Undo.RecordObject(localized, "NaWaBa 메인 메뉴");
        var so = new SerializedObject(localized);
        so.FindProperty("key").stringValue = key;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static T Find<T>(Scene scene) where T : Component
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            T found = root.GetComponentInChildren<T>(true);
            if (found != null) return found;
        }
        return null;
    }

    private static Button FindButton(Scene scene, string name)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (Button button in root.GetComponentsInChildren<Button>(true))
                if (button.name == name) return button;
        return null;
    }
}
