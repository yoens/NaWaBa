using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Bake the visible parts of the saved lobby ship without its gameplay or physics.
internal sealed class GraveArrivalShipBuilder : IPreprocessBuildWithReport
{
    private const string Path = "Assets/Resources/GraveArrivalShip.prefab";
    private const string Lobby = "Assets/Scenes/Lobby.unity";
    public int callbackOrder => 0;

    [InitializeOnLoadMethod]
    private static void Schedule() => EditorApplication.delayCall += Ensure;

    public void OnPreprocessBuild(BuildReport report) => Ensure();

    private static void Ensure()
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(Path) == null) Bake();
    }

    [MenuItem("NaWaBa/무덤 도착 연출용 로비 하늘배 갱신")]
    private static void Bake()
    {
        Scene preview = EditorSceneManager.OpenPreviewScene(Lobby);
        try
        {
            GameObject lobbyShip = System.Array.Find(preview.GetRootGameObjects(), root => root.name == "LobbyShip (built)");
            Transform hull = lobbyShip != null ? lobbyShip.transform.Find("Ship (ship-large x8)") : null;
            Transform wings = lobbyShip != null ? lobbyShip.transform.Find("Sky Parts") : null;
            if (hull == null || wings == null) throw new BuildFailedException("로비 하늘배의 선체 또는 날개를 찾지 못했습니다.");
            var ship = new GameObject("GraveArrivalShip");
            SceneManager.MoveGameObjectToScene(ship, preview);
            Object.Instantiate(hull, ship.transform, false);
            Object.Instantiate(wings, ship.transform, false);
            foreach (Collider collider in ship.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(collider);
            PrefabUtility.SaveAsPrefabAsset(ship, Path, out bool saved);
            if (!saved) throw new BuildFailedException("무덤 도착 연출용 하늘배 프리팹 저장에 실패했습니다.");
        }
        finally { EditorSceneManager.ClosePreviewScene(preview); }
    }
}
