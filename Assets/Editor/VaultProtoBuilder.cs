using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Menu "NaWaBa/보물방 개선 시안 테스트 씬 만들기": four small test scenes for raising the quality of
// 숲 4 · 보물방 (2026-12-12) so the user can play each idea: A hands-on controls, B instant feedback
// and the fail rule, C presentation, D a finale room. Not registered in the stage list or the Build
// Profile. Each scene = a room shell (scene objects made here) + one VaultProtoRoom (devices made
// when play starts) + the player rig copied from Stage_Gate (AqueductProtoBuilder.CopyRig).
public static class VaultProtoBuilder
{
    private const string Folder = "Assets/Scenes/Prototype";
    private const string RigScene = "Assets/Scenes/Stage1/Stage_Gate.unity";

    private static readonly (string path, VaultProtoMode mode, string title, bool door)[] Rooms =
    {
        (Folder + "/Proto_Vault_A_Hands.unity", VaultProtoMode.Hands, "시안 A · 장치마다 다른 조작", false),
        (Folder + "/Proto_Vault_B_Feedback.unity", VaultProtoMode.Feedback, "시안 B · 중간 반응 + 실패 규칙", true),
        (Folder + "/Proto_Vault_C_Show.unity", VaultProtoMode.Show, "시안 C · 연출 (단서 비추기 · 조명 · 열림)", true),
        (Folder + "/Proto_Vault_D_Finale.unity", VaultProtoMode.Finale, "시안 D · 마지막 방 (세 장치 동시)", true),
    };

    private static Material stone, stoneDark, floor, ground;

    internal const string RelayScene = Folder + "/Proto_Vault_E_SeedRelay.unity";

    [MenuItem("NaWaBa/프로토타입/보물방 E · 달빛 온실 열기")]
    private static void OpenRelay()
    {
        if (EditorApplication.isPlaying || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EnsureRelayScene();
        EditorSceneManager.OpenScene(RelayScene);
    }

    internal static void EnsureRelayScene()
    {
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(RelayScene) != null) return;
        if (!AssetDatabase.CopyAsset(Rooms[3].path, RelayScene))
            throw new System.InvalidOperationException("Could not copy the finale room shell.");
        Scene scene = EditorSceneManager.OpenScene(RelayScene, OpenSceneMode.Additive);
        try
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                var board = root.GetComponentInChildren<VaultProtoRoom>();
                if (board == null) continue;
                board.Configure(VaultProtoMode.SeedRelay, "숲 보물방 · 달빛 온실");
                EditorUtility.SetDirty(board);
                if (EditorSceneManager.SaveScene(scene)) return;
            }
            throw new System.InvalidOperationException("Could not save the seed relay room.");
        }
        finally { EditorSceneManager.CloseScene(scene, true); }
    }

    [MenuItem("NaWaBa/보물방 개선 시안 테스트 씬 만들기 (A 조작 · B 반응 · C 연출 · D 마지막 방)")]
    private static void BuildAll()
    {
        if (EditorApplication.isPlaying) return;
        if (!System.IO.File.Exists(RigScene))
        {
            EditorUtility.DisplayDialog("보물방 시안", "플레이어를 복사할 " + RigScene + " 씬이 없습니다.", "확인");
            return;
        }
        if (!EditorUtility.DisplayDialog("보물방 시안",
                "테스트 씬 4개를 " + Folder + "에 만듭니다(이미 있으면 새로 만들어 덮어씀).\n" +
                "스테이지 목록·Build Profile에는 넣지 않습니다.", "만들기", "취소"))
            return;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Scenes", "Prototype");

        stone = ClimbCourseBuilder.MaterialAsset("Proto_VaultStone", new Color(0.6f, 0.56f, 0.48f));
        stoneDark = ClimbCourseBuilder.MaterialAsset("Proto_VaultStoneDark", new Color(0.38f, 0.36f, 0.32f));
        floor = ClimbCourseBuilder.MaterialAsset("Proto_VaultFloor", new Color(0.48f, 0.45f, 0.39f));
        ground = ClimbCourseBuilder.MaterialAsset("Proto_AqueductGround", new Color(0.30f, 0.45f, 0.26f));

        string failed = "";
        foreach (var room in Rooms)
            if (!Build(room.path, room.mode, room.title, room.door)) failed += " " + room.mode;
        EditorSceneManager.OpenScene(Rooms[0].path, OpenSceneMode.Single);
        EditorUtility.DisplayDialog("보물방 시안",
            failed.Length == 0
                ? "테스트 씬 4개를 만들었습니다. 지금 열린 A 씬에서 Play 하고, 플레이 중 1~4 키로 다른 시안으로 바꿀 수 있습니다.\n" +
                  "A 조작 · B 중간 반응·실패 규칙 · C 연출 · D 마지막 방   (R = 처음부터)"
                : "플레이어를 복사하지 못한 씬:" + failed, "확인");
    }

    private static bool Build(string path, VaultProtoMode mode, string title, bool door)
    {
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        foreach (GameObject go in scene.GetRootGameObjects())
            if (go.GetComponent<Camera>() != null) Object.DestroyImmediate(go);

        var root = new GameObject("Vault Prototype (built)").transform;
        Shell(root, door);
        var board = new GameObject("Vault Room").AddComponent<VaultProtoRoom>();
        board.transform.SetParent(root, false);
        board.Configure(mode, title);
        EditorUtility.SetDirty(board);
        bool rig = AqueductProtoBuilder.CopyRig(scene, VaultProtoRoom.Spawn);
        EditorSceneManager.SaveScene(scene, path);
        return rig;
    }

    // Room: floor x -6..6, z -1.5..14.25 (y 0), walls 5.5 high, a ceiling (look only), the entrance
    // corridor in front (z -5..-1.5), the back wall face at z 13.75 with a door gap (x ±1.5, 3.2 high)
    // and an open-topped treasure alcove behind it.
    private static void Shell(Transform root, bool door)
    {
        const float h = 5.5f, w = 6f, back = VaultProtoRoom.WallZ, gap = VaultProtoRoom.DoorHalf, dh = VaultProtoRoom.DoorHeight;
        Slab(root, "Far Ground (look only)", -40f, 40f, -40f, 50f, -7f, -6.5f, ground, false);
        Slab(root, "Floor", -w - 0.5f, w + 0.5f, -1.5f, back + 0.5f, -1f, 0f, floor);
        Slab(root, "Corridor Floor", -gap, gap, -5f, -1.5f, -1f, 0f, floor);
        Slab(root, "Corridor Wall", -gap - 0.5f, -gap, -5f, -1.5f, 0f, 3.5f, stoneDark);
        Slab(root, "Corridor Wall", gap, gap + 0.5f, -5f, -1.5f, 0f, 3.5f, stoneDark);
        Slab(root, "Wall Left", -w - 0.5f, -w, -1f, back + 0.5f, 0f, h, stone);
        Slab(root, "Wall Right", w, w + 0.5f, -1f, back + 0.5f, 0f, h, stone);
        Slab(root, "Front Wall", -w - 0.5f, -gap, -1.5f, -1f, 0f, h, stone);
        Slab(root, "Front Wall", gap, w + 0.5f, -1.5f, -1f, 0f, h, stone);
        Slab(root, "Front Lintel", -gap, gap, -1.5f, -1f, 3.5f, h, stone);
        Slab(root, "Ceiling (look only)", -w - 0.5f, w + 0.5f, -1.5f, back + 0.5f, h, h + 0.3f, stoneDark, false);
        if (!door)
        {
            Slab(root, "Back Wall", -w, w, back, back + 0.5f, 0f, h, stone);
            return;
        }
        Slab(root, "Back Wall", -w, -gap, back, back + 0.5f, 0f, h, stone);
        Slab(root, "Back Wall", gap, w, back, back + 0.5f, 0f, h, stone);
        Slab(root, "Back Wall (over the door)", -gap, gap, back, back + 0.5f, dh, h, stone);
        Slab(root, "Alcove Floor", -2f, 2f, back + 0.5f, back + 3.75f, -1f, 0f, floor);
        Slab(root, "Alcove Wall", -2.4f, -2f, back + 0.5f, back + 4.15f, 0f, 3.6f, stoneDark);
        Slab(root, "Alcove Wall", 2f, 2.4f, back + 0.5f, back + 4.15f, 0f, 3.6f, stoneDark);
        Slab(root, "Alcove Back", -2f, 2f, back + 3.75f, back + 4.15f, 0f, 3.6f, stoneDark);
    }

    private static void Slab(Transform root, string name, float x0, float x1, float z0, float z1, float y0, float y1, Material m, bool solid = true)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(root, false);
        go.transform.localPosition = new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f);
        go.transform.localScale = new Vector3(x1 - x0, y1 - y0, z1 - z0);
        go.GetComponent<Renderer>().sharedMaterial = m;
        if (solid) go.layer = 6;   // Ground
        else Object.DestroyImmediate(go.GetComponent<Collider>());
    }
}
