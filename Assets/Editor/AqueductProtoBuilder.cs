using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Menu "NaWaBa/수로 3D 시안 테스트 씬 만들기": three small test scenes for the 3D water channel idea
// (숲 3 유적 수로 시안, 2026-12-12) so the user can play each and pick one. Not registered in the
// stage list or the Build Profile. Each scene = floors / ramps / deck (scene objects, made here) +
// one AqueductProtoBoard (pieces, wheels and water are made when play starts) + the player rig
// copied from Stage_Gate (as the lobby builder does, without the network part).
//
// The three puzzles were checked with a small simulator of the same flow rule: the start state
// turns no wheel, the stored solution (solvedTurn / solvedUp) turns every wheel.
public static class AqueductProtoBuilder
{
    private const string Folder = "Assets/Scenes/Prototype";
    private const string RigScene = "Assets/Scenes/Stage1/Stage_Gate.unity";
    private const float Cell = 2.4f;
    private const float Bottom = -3f;

    private static readonly string[] Scenes =
    {
        Folder + "/Proto_Aqueduct_A_Terrace.unity",
        Folder + "/Proto_Aqueduct_B_Layers.unity",
        Folder + "/Proto_Aqueduct_C_Lift.unity",
    };

    private static Material stone, stoneDark, deck, ground;

    [MenuItem("NaWaBa/수로 3D 시안 테스트 씬 만들기 (A 계단식 · B 여러 층 · C 높이 조작)")]
    private static void BuildAll()
    {
        if (EditorApplication.isPlaying) return;
        if (!System.IO.File.Exists(RigScene))
        {
            EditorUtility.DisplayDialog("수로 3D 시안", "플레이어를 복사할 " + RigScene + " 씬이 없습니다.", "확인");
            return;
        }
        if (!EditorUtility.DisplayDialog("수로 3D 시안",
                "테스트 씬 3개를 " + Folder + "에 만듭니다(이미 있으면 새로 만들어 덮어씀).\n" +
                "스테이지 목록·Build Profile에는 넣지 않습니다.", "만들기", "취소"))
            return;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Scenes", "Prototype");

        stone = ClimbCourseBuilder.MaterialAsset("Proto_AqueductStone", new Color(0.70f, 0.66f, 0.58f));
        stoneDark = ClimbCourseBuilder.MaterialAsset("Proto_AqueductStoneDark", new Color(0.52f, 0.50f, 0.46f));
        deck = ClimbCourseBuilder.MaterialAsset("Proto_AqueductDeck", new Color(0.62f, 0.56f, 0.46f));
        ground = ClimbCourseBuilder.MaterialAsset("Proto_AqueductGround", new Color(0.30f, 0.45f, 0.26f));

        var failed = new List<string>();
        if (!Build(Scenes[0], BuildTerrace)) failed.Add("A");
        if (!Build(Scenes[1], BuildLayers)) failed.Add("B");
        if (!Build(Scenes[2], BuildLift)) failed.Add("C");
        EditorSceneManager.OpenScene(Scenes[0], OpenSceneMode.Single);
        EditorUtility.DisplayDialog("수로 3D 시안",
            failed.Count == 0
                ? "테스트 씬 3개를 만들었습니다. Project 창의 Assets/Scenes/Prototype에서 씬을 열고 Play 하세요.\n" +
                  "A 계단식 · B 여러 층(수로 다리·낙수구) · C 높이 조작"
                : "플레이어를 복사하지 못한 씬: " + string.Join(", ", failed), "확인");
    }

    private delegate (Vector2Int spawn, AqueductProtoBoard board) Builder(Transform root);

    private static bool Build(string path, Builder build)
    {
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        foreach (GameObject go in scene.GetRootGameObjects())
            if (go.GetComponent<Camera>() != null) Object.DestroyImmediate(go);

        var root = new GameObject("Aqueduct Prototype (built)").transform;
        // Far ground for the look only (no collider: falling ends in a respawn).
        GameObject far = GameObject.CreatePrimitive(PrimitiveType.Cube);
        far.name = "Far Ground (look only)";
        Object.DestroyImmediate(far.GetComponent<Collider>());
        far.transform.SetParent(root, false);
        far.transform.localPosition = new Vector3(5f, -6.5f, 5f);
        far.transform.localScale = new Vector3(80f, 1f, 80f);
        far.GetComponent<Renderer>().sharedMaterial = ground;

        (Vector2Int spawn, _) = build(root);
        bool rig = CopyRig(scene, new Vector3(spawn.x * Cell, 0f, spawn.y * Cell));
        EditorSceneManager.SaveScene(scene, path);
        return rig;
    }

    // ---------- A: terraces ----------

    private static (Vector2Int, AqueductProtoBoard) BuildTerrace(Transform root)
    {
        List<AqueductProtoPiece> pieces = new List<AqueductProtoPiece>
        {
            P(4, 4, 2.40f, 'L', 3, 1, "r"),
            P(3, 4, 2.40f, 'L', 1, 0, "r"),
            P(3, 3, 1.20f, 'I', 0, 0, ""),
            P(3, 2, 1.20f, 'T', 3, 1, "r"),
            P(4, 2, 1.20f, 'I', 1, 0, "r"),
            P(2, 2, 1.20f, 'L', 1, 3, "r"),
            P(2, 1, 1.20f, 'I', 0, 0, ""),
            P(2, 0, 0f, 'L', 3, 1, "r"),
            P(1, 0, 0f, 'L', 1, 2, "r"),
            P(4, 3, 2.40f, 'I', 0, 0, "r"),
            P(2, 3, 2.40f, 'L', 0, 0, "r"),
            P(1, 3, 1.20f, 'T', 0, 0, "r"),
            P(1, 4, 2.40f, 'I', 1, 1, "r"),
            P(2, 4, 2.40f, 'L', 2, 2, "r"),
            P(1, 2, 1.20f, 'I', 0, 0, "r"),
            P(1, 1, 0f, 'L', 1, 1, "r"),
            P(3, 1, 0f, 'T', 2, 2, "r"),
            P(4, 1, 0f, 'L', 3, 3, "r"),
            P(3, 0, 0f, 'I', 1, 1, "r"),
            P(4, 0, 0f, 'L', 0, 0, "r"),
        };
        var wheels = new List<AqueductProtoWheel> { W(1, 0, 2, -0.35f), W(4, 2, 1, 1.20f - 0.35f) };

        // Terraces: one solid block per piece cell up to its height; the left column is the way up.
        foreach (AqueductProtoPiece p in pieces) Column(root, p.cell, p.height, p.height > 0f ? stone : stoneDark);
        Column(root, new Vector2Int(0, 0), 0f, stoneDark);
        Ramp(root, new Vector2Int(0, 1), 0f, 1.2f);
        Column(root, new Vector2Int(0, 2), 1.2f, stone);
        Ramp(root, new Vector2Int(0, 3), 1.2f, 2.4f);
        Column(root, new Vector2Int(0, 4), 2.4f, stone);

        var blocked = new List<Vector2Int>();
        for (int z = 0; z <= 4; z++) blocked.Add(new Vector2Int(0, z));
        return (new Vector2Int(0, 0), Board(root, AqueductProtoMode.Terrace, "시안 A · 계단식 수로", pieces, wheels, blocked));
    }

    // ---------- B: ground layer + upper deck ----------

    private static (Vector2Int, AqueductProtoBoard) BuildLayers(Transform root)
    {
        const float D = 2.6f;
        List<AqueductProtoPiece> pieces = new List<AqueductProtoPiece>
        {
            P(3, 3, 2.60f, 'L', 3, 1, "r"),
            P(2, 3, 2.60f, 'T', 1, 3, "r"),
            P(1, 3, 2.60f, 'I', 1, 0, "r"),
            P(0, 3, 2.60f, 'L', 0, 2, "r"),
            P(2, 2, 2.60f, 'I', 0, 1, "r"),
            P(2, 1, 2.60f, 'E', 0, 0, "d"),
            P(2, 1, 0f, 'L', 1, 3, "r"),
            P(3, 1, 0f, 'L', 3, 0, "r"),
            P(3, 2, 0f, 'L', 2, 0, "r"),
            P(2, 2, 0f, 'I', 1, 0, "r"),
            P(1, 2, 0f, 'L', 1, 3, "r"),
            P(1, 1, 0f, 'I', 0, 0, ""),
            P(1, 0, 0f, 'I', 0, 1, "r"),
            P(0, 0, 0f, 'L', 0, 0, "r"),
            P(0, 1, 0f, 'T', 1, 1, "r"),
            P(0, 2, 0f, 'I', 0, 0, "r"),
            P(2, 0, 0f, 'L', 2, 2, "r"),
            P(3, 0, 0f, 'I', 1, 1, "r"),
            P(0, 3, 0f, 'L', 1, 1, "r"),
            P(1, 3, 0f, 'T', 2, 2, "r"),
            P(2, 3, 0f, 'I', 0, 0, "r"),
            P(3, 3, 0f, 'L', 3, 3, "r"),
        };
        var wheels = new List<AqueductProtoWheel> { W(1, 0, 2, -0.35f), W(0, 3, 0, D - 0.35f) };

        for (int x = 0; x < 4; x++)
            for (int z = 0; z < 4; z++)
                Column(root, new Vector2Int(x, z), 0f, stoneDark);
        // The way up: a ramp along the left side to a landing next to the deck.
        Column(root, new Vector2Int(-1, 0), 0f, stoneDark);
        Column(root, new Vector2Int(-1, 1), 0f, stoneDark);
        Column(root, new Vector2Int(-1, 2), 0f, stoneDark);
        LongRamp(root, -1, 0.5f, 2.5f, 0f, D);
        Column(root, new Vector2Int(-1, 3), D, stone);

        // Deck slabs (thin, on posts) with a hole under the drop piece.
        var deckCells = new[] { new Vector2Int(0, 3), new Vector2Int(1, 3), new Vector2Int(2, 3), new Vector2Int(3, 3), new Vector2Int(2, 2), new Vector2Int(2, 1) };
        var corners = new HashSet<Vector2Int>();
        foreach (Vector2Int c in deckCells)
        {
            Vector3 at = new Vector3(c.x * Cell, D - 0.15f, c.y * Cell);
            if (c == new Vector2Int(2, 1))
            {
                const float hole = 0.7f, side = (Cell - hole) * 0.5f;
                Block(root, "Deck (drop hole)", at + new Vector3(0f, 0f, (hole + side) * 0.5f), new Vector3(Cell, 0.3f, side), deck);
                Block(root, "Deck (drop hole)", at - new Vector3(0f, 0f, (hole + side) * 0.5f), new Vector3(Cell, 0.3f, side), deck);
                Block(root, "Deck (drop hole)", at + new Vector3((hole + side) * 0.5f, 0f, 0f), new Vector3(side, 0.3f, hole), deck);
                Block(root, "Deck (drop hole)", at - new Vector3((hole + side) * 0.5f, 0f, 0f), new Vector3(side, 0.3f, hole), deck);
            }
            else Block(root, "Deck", at, new Vector3(Cell, 0.3f, Cell), deck);
            for (int i = 0; i < 4; i++) corners.Add(new Vector2Int(c.x * 2 + (i & 1) * 2 - 1, c.y * 2 + (i >> 1) * 2 - 1));
        }
        foreach (Vector2Int k in corners)
        {
            if (k.x < 0) continue;   // the landing column holds that side
            Block(root, "Deck Post", new Vector3(k.x * Cell * 0.5f, (D - 0.3f) * 0.5f, k.y * Cell * 0.5f), new Vector3(0.28f, D - 0.3f, 0.28f), stone);
        }

        var blocked = new List<Vector2Int>();
        for (int z = 0; z <= 3; z++) blocked.Add(new Vector2Int(-1, z));
        return (new Vector2Int(-1, 0), Board(root, AqueductProtoMode.Layers, "시안 B · 여러 층 수로 (수로 다리 · 낙수구)", pieces, wheels, blocked));
    }

    // ---------- C: lift pieces ----------

    private static (Vector2Int, AqueductProtoBoard) BuildLift(Transform root)
    {
        List<AqueductProtoPiece> pieces = new List<AqueductProtoPiece>
        {
            P(0, 3, 1.40f, 'E', 1, 1, ""),
            P(1, 3, 0f, 'T', 1, 1, "uS"),
            P(2, 3, 0f, 'I', 1, 1, "uS"),
            P(3, 3, 0f, 'T', 1, 1, "uS"),
            P(3, 2, 0f, 'I', 0, 1, "r"),
            P(3, 1, 0f, 'I', 0, 0, "uU"),
            P(3, 0, 0f, 'I', 0, 1, "r"),
            P(0, 0, 0f, 'L', 0, 0, "r"),
            P(1, 0, 0f, 'I', 1, 1, "r"),
            P(2, 0, 0f, 'L', 1, 1, "r"),
            P(0, 1, 0f, 'T', 2, 2, "r"),
            P(1, 1, 0f, 'L', 0, 0, "uU"),
            P(2, 1, 0f, 'I', 0, 0, "r"),
            P(0, 2, 0f, 'I', 1, 1, "r"),
            P(1, 2, 0f, 'L', 2, 2, "r"),
            P(2, 2, 0f, 'T', 3, 3, "r"),
        };
        var wheels = new List<AqueductProtoWheel> { W(3, 0, 2, -0.35f), W(3, 3, 1, 1.40f - 0.35f) };

        for (int x = -1; x < 4; x++)
            for (int z = 0; z < 4; z++)
                Column(root, new Vector2Int(x, z), 0f, x < 0 ? stone : stoneDark);
        // The spring's channel stands on a fixed pillar.
        Block(root, "Spring Pillar", new Vector3(0f, 0.7f, 3 * Cell), new Vector3(Cell * 0.94f, 1.4f, Cell * 0.94f), stone);

        var blocked = new List<Vector2Int>();
        for (int z = 0; z <= 3; z++) blocked.Add(new Vector2Int(-1, z));
        return (new Vector2Int(-1, 0), Board(root, AqueductProtoMode.Lift, "시안 C · 높이 조작 수로", pieces, wheels, blocked));
    }

    // ---------- helpers ----------

    private static AqueductProtoPiece P(int x, int z, float h, char shape, int solved, int start, string flags)
    {
        int mask = shape == 'I' ? 5 : shape == 'L' ? 3 : shape == 'T' ? 7 : shape == 'X' ? 15 : 1;
        return new AqueductProtoPiece
        {
            cell = new Vector2Int(x, z), height = h, openings = mask, startTurn = start, solvedTurn = solved,
            rotatable = flags.Contains("r"), lift = flags.Contains("u"), liftHeight = 1.4f,
            startUp = flags.Contains("U"), solvedUp = flags.Contains("S"), drop = flags.Contains("d"),
        };
    }

    private static AqueductProtoWheel W(int x, int z, int side, float top) =>
        new AqueductProtoWheel { cell = new Vector2Int(x, z), side = side, top = top };

    private static AqueductProtoBoard Board(Transform root, AqueductProtoMode mode, string title,
        List<AqueductProtoPiece> pieces, List<AqueductProtoWheel> wheels, List<Vector2Int> blocked)
    {
        var go = new GameObject("Aqueduct Board");
        go.transform.SetParent(root, false);
        var board = go.AddComponent<AqueductProtoBoard>();
        board.Configure(mode, title, Cell, 0, pieces, wheels, blocked);
        EditorUtility.SetDirty(board);
        return board;
    }

    // Solid cell block from the plinth bottom up to "top".
    private static void Column(Transform root, Vector2Int c, float top, Material m) =>
        Block(root, $"Floor {c.x},{c.y}", new Vector3(c.x * Cell, (top + Bottom) * 0.5f, c.y * Cell), new Vector3(Cell, top - Bottom, Cell), m);

    // A one-cell ramp rising north (+Z) from lo to hi, on a block up to lo.
    private static void Ramp(Transform root, Vector2Int c, float lo, float hi)
    {
        Column(root, c, lo, stoneDark);
        LongRamp(root, c.x, c.y - 0.5f, c.y + 0.5f, lo, hi);
    }

    // A walkable slope plank in column x from row zFrom (at lo) to row zTo (at hi), rows in cells.
    private static void LongRamp(Transform root, int x, float zFrom, float zTo, float lo, float hi)
    {
        float run = (zTo - zFrom) * Cell, rise = hi - lo;
        float angle = Mathf.Atan2(rise, run) * Mathf.Rad2Deg;
        float len = Mathf.Sqrt(run * run + rise * rise);
        const float thick = 0.3f;
        Vector3 mid = new Vector3(x * Cell, (lo + hi) * 0.5f, (zFrom + zTo) * 0.5f * Cell);
        Quaternion tilt = Quaternion.Euler(-angle, 0f, 0f);
        GameObject plank = Block(root, "Ramp", mid + tilt * (Vector3.down * thick * 0.5f), new Vector3(Cell * 0.9f, thick, len + 0.1f), stone);
        plank.transform.localRotation = tilt;
    }

    private static GameObject Block(Transform root, string name, Vector3 at, Vector3 size, Material m)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.layer = 6;   // Ground
        go.transform.SetParent(root, false);
        go.transform.localPosition = at;
        go.transform.localScale = size;
        go.GetComponent<Renderer>().sharedMaterial = m;
        return go;
    }

    // InputRoot + Player + follow camera from Stage_Gate (unsaved copy; Stage_Gate is not changed).
    internal static bool CopyRig(Scene target, Vector3 spawn)
    {
        Scene gate = EditorSceneManager.OpenScene(RigScene, OpenSceneMode.Additive);
        try
        {
            GameObject input = null, player = null, camera = null;
            foreach (GameObject root in gate.GetRootGameObjects())
            {
                if (root.GetComponent<InputRouter>() != null) input = root;
                else if (root.GetComponent<ClimbActorController>() != null) player = root;
                else if (root.GetComponent<ClimbCameraController>() != null) camera = root;
            }
            if (input == null || player == null || camera == null) return false;

            var holder = new GameObject("Player Rig (built)");
            SceneManager.MoveGameObjectToScene(holder, gate);
            input.transform.SetParent(holder.transform, true);
            player.transform.SetParent(holder.transform, true);
            camera.transform.SetParent(holder.transform, true);
            GameObject copy = Object.Instantiate(holder);
            copy.name = "Player Rig (built)";
            SceneManager.MoveGameObjectToScene(copy, target);
            foreach (RemoteInputGateway g in copy.GetComponentsInChildren<RemoteInputGateway>(true)) Object.DestroyImmediate(g);

            ClimbActorController actor = copy.GetComponentInChildren<ClimbActorController>(true);
            ClimbCameraController follow = copy.GetComponentInChildren<ClimbCameraController>(true);
            Transform body = actor.transform;
            Collider col = body.GetComponent<Collider>();
            float feet = col != null ? col.bounds.min.y - body.position.y : 0f;
            body.SetPositionAndRotation(spawn + Vector3.up * (0.05f - feet), Quaternion.identity);
            follow.transform.SetPositionAndRotation(body.position + new Vector3(0f, 2.5f, -5f), Quaternion.Euler(20f, 0f, 0f));
            SetField(actor, "moveWithoutCursorLock", p => p.boolValue = true);
            SetField(actor, "fallResetY", p => p.floatValue = -8f);
            return true;
        }
        finally
        {
            EditorSceneManager.CloseScene(gate, true);
        }
    }

    private static void SetField(Object target, string field, System.Action<SerializedProperty> set)
    {
        var so = new SerializedObject(target);
        SerializedProperty p = so.FindProperty(field);
        if (p == null) { Debug.LogWarning($"[Aqueduct prototype] {target.GetType().Name}.{field} not found"); return; }
        set(p);
        so.ApplyModifiedPropertiesWithoutUndo();
    }
}
