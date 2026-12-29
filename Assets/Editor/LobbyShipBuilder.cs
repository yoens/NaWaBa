using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Menu "NaWaBa/로비 하늘 배 만들기 (Lobby)": turns the lobby into the deck of a big sky ship about to
// set off: the Kenney watercraft "ship-large" at 8x size, with wings and propellers, sailing over
// the clouds. Its decks are walkable through colliders made from the measured deck (LobbyShipDeck)
// and ramps over its stairs. The player walks around on it as the chosen character (the camera works as in the
// stages: click = mouse look, ESC frees the mouse) and does everything by stepping on pads:
//   · the mirror on the port side changes the character (< / >),
//   · the three flags beside the set-sail pad on the fore deck pick the difficulty,
//   · the pad at the bow sets sail (same as the START button),
//   · the pad at the stern gangway goes back to the main menu (same as BACK),
//   · pedestals along the rails show something from every game (snowball, lamp buttons that
//     play their notes, traps, a ghost, a mirror and crystal, the canoe, a vine, a water wheel,
//     the treasure chest) and a crate for the regions still to come.
// The player rig (input, player, follow camera) is copied from Stage_Gate. The old lobby view
// (full-screen background canvas, fixed camera, standing preview) and the menu buttons the pads
// replace (character < >, difficulty, START, BACK) are switched off, not deleted. The multiplayer
// panel (invite link) stays. Running the menu again rebuilds only the "(built)" objects.
public static class LobbyShipBuilder
{
    private const string LobbyScene = "Assets/Scenes/Lobby.unity";
    private const string RigScene = "Assets/Scenes/Stage1/Stage_Gate.unity";
    private const string ShipName = "LobbyShip (built)";
    private const string RigName = "Lobby Player Rig (built)";
    private const string Platformer = ForestBuildKit.PlatformerFolder;
    private const string Graveyard = ForestBuildKit.GraveyardFolder;
    private const string Nature = ForestBuildKit.NatureFolder;
    private const string Space = "Assets/Prefabs/space";
    private const string Castle = "Assets/Prefabs/Castle";

    // Kenney watercraft "ship-large", 8 times its size (about 105 m long, 38 m wide). Model units are
    // cm; one model cm = K metres. The main deck (210 cm in the model) is at y 0, the fore deck at
    // y 2.8 and the stern deck at y 5.6; the bow points to +Z.
    private const string ShipPrefab = "Assets/Prefabs/watercraft/ship-large.prefab";
    private const float ShipScale = 8f;   // 2026-11-29: twice the first 4x, for room to walk around
    private const float K = ShipScale / 100f;
    private const float WaistCm = 210f;
    private static float Y(float cm) => (cm - WaistCm) * K;
    private static readonly float ForeY = Y(280f), SternY = Y(350f);
    private static readonly Vector3 Spawn = new Vector3(0f, 0f, 30f * K);

    // Walkable ramps over the model's own stairs (too steep at this size): x range and the two ends
    // (z, floor height) in model cm. Deck cells under a ramp that stand higher than the main deck
    // (the model's steps) get no collider; the ramp carries the player instead.
    private static readonly (float x0, float x1, float zLow, float zHigh, float yHigh)[] Ramps =
    {
        (-160f, -110f, -215f, -405f, 348f),   // up to the stern deck, port side (above every step)
        (115f, 165f, -215f, -405f, 348f),     // starboard side
        (-160f, -85f, 11f, 132f, 280f),       // up to the fore deck, port side
        (90f, 165f, 11f, 132f, 280f),         // starboard side
    };

    // Menu buttons the deck pads replace (hidden, not deleted).
    private static readonly string[] ReplacedButtons =
        { "PreviousCharacterButton", "NextCharacterButton", "DifficultySelector", "StartStageButton", "BACK" };

    private static readonly Color[] ChimeColours =
    {
        new Color(0.95f, 0.3f, 0.3f), new Color(0.3f, 0.55f, 1f), new Color(0.35f, 0.85f, 0.35f), new Color(1f, 0.85f, 0.25f),
    };

    private sealed class Mats
    {
        public Material deck, hull, dark, gold, sail, balloon, balloonBand, rope, cloud, stone, metal, glass, snow, water;
    }

    private static Mats m;

    [MenuItem("NaWaBa/로비 하늘 배 만들기 (Lobby)")]
    private static void Build()
    {
        if (!System.IO.File.Exists(LobbyScene) || !System.IO.File.Exists(RigScene))
        {
            EditorUtility.DisplayDialog("NaWaBa 로비", "Lobby 또는 Stage_Gate 씬이 없습니다.", "확인");
            return;
        }
        if (!EditorUtility.DisplayDialog("NaWaBa 로비 하늘 배",
                "로비를 하늘 배(watercraft ship-large, 8배 크기) 갑판으로 만듭니다.\n\n" +
                "· 갑판을 걸어 다니며 발판으로 캐릭터(거울)·난이도(깃발)를 고르고, 뱃머리 발판으로 출발, 뒤쪽 발판으로 메인 메뉴.\n" +
                "· 곳곳에 각 게임의 오브젝트를 전시합니다.\n" +
                "· 기존 화면 배경·고정 카메라·서 있는 미리보기와, 발판으로 대신하는 버튼(캐릭터 < >, 난이도, START, BACK)은 끄기만 합니다(삭제 안 함).\n" +
                "· 멀티 초대 링크 패널은 그대로입니다(ESC로 마우스를 풀고 사용).\n" +
                "· 다시 실행하면 '(built)' 오브젝트만 새로 만듭니다.",
                "만들기", "취소"))
            return;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        Scene lobby = EditorSceneManager.OpenScene(LobbyScene, OpenSceneMode.Single);
        ForestBuildKit.UndoName = "Build Lobby Ship";
        ForestBuildKit.ClearCaches();
        ForestBuildKit.Random = new System.Random(7);
        LoadMats();

        foreach (string old in new[] { ShipName, RigName })
        {
            GameObject found = ForestBuildKit.FindRoot(lobby, old);
            if (found != null) Undo.DestroyObjectImmediate(found);
        }
        HideOldView(lobby);

        var ship = new GameObject(ShipName);
        Undo.RegisterCreatedObjectUndo(ship, ForestBuildKit.UndoName);
        SceneManager.MoveGameObjectToScene(ship, lobby);
        Transform t = ship.transform;

        GameObject model = PlaceShip(t);
        BuildWalk(t, model);
        BuildHatchSpring(t);
        BuildSkyParts(t, model);
        BuildClouds(t);
        BuildStations(t);
        BuildExhibits(t);
        Props(t);

        bool rig = CopyRig(lobby, Spawn);
        EditorSceneManager.MarkSceneDirty(lobby);
        EditorSceneManager.SaveScene(lobby);
        EditorUtility.DisplayDialog("NaWaBa 로비 하늘 배",
            rig ? "하늘 배를 만들었습니다. Play로 확인하세요.\n화면 클릭: 마우스 시점 · WASD 이동 · SPACE 점프 · ESC: 마우스 풀기"
                : "하늘 배는 만들었지만 Stage_Gate에서 플레이어(InputRoot·Player·카메라)를 찾지 못했습니다.", "확인");
    }

    private static void LoadMats()
    {
        Material M(string name, Color c) => ClimbCourseBuilder.MaterialAsset(name, c);
        m = new Mats
        {
            deck = M("LobbyDeck", new Color(0.72f, 0.52f, 0.32f)),
            hull = M("LobbyHull", new Color(0.46f, 0.29f, 0.16f)),
            dark = M("LobbyHullDark", new Color(0.3f, 0.19f, 0.11f)),
            gold = M("LobbyGold", new Color(1f, 0.8f, 0.3f)),
            sail = M("LobbySail", new Color(0.96f, 0.93f, 0.85f)),
            balloon = M("LobbyBalloon", new Color(0.88f, 0.33f, 0.28f)),
            balloonBand = M("LobbyBalloonBand", new Color(0.98f, 0.9f, 0.7f)),
            rope = M("LobbyRope", new Color(0.55f, 0.43f, 0.28f)),
            cloud = M("LobbyCloud", new Color(0.97f, 0.98f, 1f)),
            stone = M("LobbyPedestal", new Color(0.7f, 0.68f, 0.64f)),
            metal = M("LobbyMetal", new Color(0.32f, 0.34f, 0.38f)),
            glass = M("LobbyMirrorGlass", new Color(0.7f, 0.88f, 1f)),
            snow = M("LobbySnow", new Color(0.95f, 0.97f, 1f)),
            water = M("LobbyWater", new Color(0.25f, 0.55f, 0.75f)),
        };
    }

    // The full-screen background canvas would cover the deck; the fixed camera / standing
    // preview are replaced by the walking player; the pads replace some menu buttons.
    // Everything is switched off only.
    private static void HideOldView(Scene lobby)
    {
        void Off(GameObject go)
        {
            if (go == null || !go.activeSelf) return;
            Undo.RecordObject(go, ForestBuildKit.UndoName);
            go.SetActive(false);
        }
        foreach (GameObject root in lobby.GetRootGameObjects())
        {
            if (root.name == ShipName || root.name == RigName) continue;
            if (root.name == "BackCanva" || root.GetComponent<Camera>() != null) Off(root);
            // Old world-space background prefabs (BackGround / Clouds) behind the lobby UI.
            if (PrefabUtility.IsAnyPrefabInstanceRoot(root))
            {
                string source = AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromSource(root));
                if (source.StartsWith("Assets/Prefabs/UI/")) Off(root);
            }
            foreach (Selectable s in root.GetComponentsInChildren<Selectable>(true))
                if (System.Array.IndexOf(ReplacedButtons, s.name) >= 0) Off(s.gameObject);
        }
        LobbyCharacterSelector selector = Object.FindFirstObjectByType<LobbyCharacterSelector>();
        if (selector != null)
        {
            var preview = new SerializedObject(selector).FindProperty("previewRoot").objectReferenceValue as Transform;
            if (preview != null && preview.GetComponentInParent<Canvas>() == null) Off(preview.gameObject);
        }
    }

    // ---------- the ship ----------

    private static GameObject PlaceShip(Transform t)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ShipPrefab);
        if (prefab == null)
        {
            Debug.LogError("[Lobby] " + ShipPrefab + " not found: the deck colliders are built, but the ship model is missing.");
            return null;
        }
        // Model bottom (keel, 0 cm) at y = Y(0), centred like the model's own origin.
        GameObject ship = ForestBuildKit.Place(t, prefab, new Vector3(0f, Y(0f), 0f), 0f, ShipScale);
        ship.name = $"Ship (ship-large x{ShipScale:0})";
        // Some imports face the other way: the bow flag (model z +421) must be at +Z.
        Transform bowFlag = FindChild(ship.transform, "flag-a");
        if (bowFlag != null && bowFlag.position.z < t.position.z)
        {
            ship.transform.RotateAround(t.position, Vector3.up, 180f);
            Debug.Log("[Lobby] ship-large faced -Z after import: turned it around.");
        }
        Bounds b = WorldBounds(ship);
        if (Mathf.Abs(b.size.z - LobbyShipDeck.LengthCm * K) > 1.5f)
            Debug.LogWarning($"[Lobby] ship-large is {b.size.z:0.0} m long here, expected {LobbyShipDeck.LengthCm * K:0.0} m: " +
                             "the walk colliders may not match the deck.");
        // Sails and flags move a little in the wind.
        foreach (string part in new[] { "sail-a", "sail-b" })
        {
            Transform sail = FindChild(ship.transform, part);
            if (sail != null) Undo.AddComponent<LobbyMotion>(sail.gameObject).Configure(LobbyMotion.Mode.Sway, Vector3.right, 3f, 0.25f, part.Length);
        }
        foreach (string part in new[] { "flag-a", "flag-b", "flag-c" })
        {
            Transform flag = FindChild(ship.transform, part);
            if (flag != null) Undo.AddComponent<LobbyMotion>(flag.gameObject).Configure(LobbyMotion.Mode.Sway, Vector3.up, 12f, 0.6f, part[5]);
        }
        return ship;
    }

    private static Transform FindChild(Transform root, string name)
    {
        foreach (Transform c in root.GetComponentsInChildren<Transform>(true))
            if (c.name == name) return c;
        return null;
    }

    private static Bounds WorldBounds(GameObject go)
    {
        Renderer[] rs = go.GetComponentsInChildren<Renderer>();
        Bounds b = rs.Length > 0 ? rs[0].bounds : new Bounds(go.transform.position, Vector3.zero);
        foreach (Renderer r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    // ---------- walking on it ----------

    // The player walks on the model itself (mesh colliders on the hull, not on sails and flags), so
    // the feet meet the real deck, steps and rims. From the measured deck (LobbyShipDeck) come only
    // the walls a jump cannot clear at the outer rails and open edges, and ramps over the model's
    // stairs (one step is 1.4 m at this size). Without the model, boxes from the measured deck
    // stand in for it.
    private static void BuildWalk(Transform t, GameObject model)
    {
        bool onModel = model != null && AddShipColliders(model) > 0;
        Transform walk = ForestBuildKit.New("Walk (colliders)", t).transform;
        int rows = LobbyShipDeck.Rows, cols = LobbyShipDeck.Columns;
        float cell = LobbyShipDeck.Cell;
        float CellX(int i) => LobbyShipDeck.X0 + (i + 0.5f) * cell;
        float CellZ(int j) => LobbyShipDeck.Z0 + (j + 0.5f) * cell;
        bool Inside(int i, int j) => i >= 0 && j >= 0 && i < rows && j < cols;
        int Floor(int i, int j) => Inside(i, j) ? LobbyShipDeck.Floor[i, j] : -1;
        int Obstacle(int i, int j) => Inside(i, j) ? LobbyShipDeck.Obstacle[i, j] : 0;
        bool UnderRamp(int i, int j)
        {
            float x = CellX(i), z = CellZ(j);
            foreach (var r in Ramps)
                if (x > Mathf.Min(r.x0, r.x1) && x < Mathf.Max(r.x0, r.x1) &&
                    z > Mathf.Min(r.zLow, r.zHigh) && z < Mathf.Max(r.zLow, r.zHigh)) return true;
            return false;
        }
        bool Skip(int i, int j) => UnderRamp(i, j) && (Floor(i, j) > WaistCm + 5 || Obstacle(i, j) > 0);
        bool Walkable(int i, int j) => Floor(i, j) >= 0 && Obstacle(i, j) == 0 && !Skip(i, j);
        bool Perimeter(int i, int j)
        {
            for (int di = -2; di <= 2; di++)
                for (int dj = -2; dj <= 2; dj++)
                    if (Floor(i + di, j + dj) < 0) return true;
            return false;
        }

        // Floors (only without the model): one box per run of cells with the same height along Z,
        // grown across X.
        var used = new bool[rows, cols];
        int floors = 0;
        for (int i = 0; i < rows && !onModel; i++)
            for (int j = 0; j < cols; j++)
            {
                if (used[i, j] || !Walkable(i, j)) continue;
                int h = Round(Floor(i, j));
                int j1 = j;
                while (j1 + 1 < cols && !used[i, j1 + 1] && Walkable(i, j1 + 1) && Round(Floor(i, j1 + 1)) == h) j1++;
                int i1 = i;
                while (i1 + 1 < rows)
                {
                    bool same = true;
                    for (int jj = j; jj <= j1 && same; jj++)
                        same = !used[i1 + 1, jj] && Walkable(i1 + 1, jj) && Round(Floor(i1 + 1, jj)) == h;
                    if (!same) break;
                    i1++;
                }
                for (int ii = i; ii <= i1; ii++) for (int jj = j; jj <= j1; jj++) used[ii, jj] = true;
                float top = Y(h), bottom = Mathf.Min(top, 0f) - 0.6f;
                Solid(walk, "Deck", ForestBuildKit.GroundLayer, CellX(i) - cell * 0.5f, CellX(i1) + cell * 0.5f,
                    CellZ(j) - cell * 0.5f, CellZ(j1) + cell * 0.5f, bottom, top);
                floors++;
            }

        // Things standing up: their own height inside the deck, a wall at the rails.
        int blocks = 0;
        for (int i = 0; i < rows; i++)
            for (int j = 0; j < cols; j++)
            {
                if (Floor(i, j) < 0 || Obstacle(i, j) == 0 || Skip(i, j)) continue;
                if (onModel && !Perimeter(i, j)) continue;   // the model's own masts, rims and beams are solid
                float baseY = Y(Floor(i, j));
                float height = Perimeter(i, j) ? Mathf.Max(Obstacle(i, j) * K, 3.4f) : Mathf.Max(Obstacle(i, j) * K, 0.3f);
                Solid(walk, "Block", 0, CellX(i) - cell * 0.5f, CellX(i) + cell * 0.5f, CellZ(j) - cell * 0.5f, CellZ(j) + cell * 0.5f,
                    Mathf.Min(baseY, 0f) - 0.6f, baseY + height);
                blocks++;
            }
        // Open edges (a walkable cell next to nothing): a wall in the empty cell.
        for (int i = -1; i <= rows; i++)
            for (int j = -1; j <= cols; j++)
            {
                if (Floor(i, j) >= 0) continue;
                int best = int.MinValue;
                foreach ((int di, int dj) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                    if (Walkable(i + di, j + dj)) best = Mathf.Max(best, Floor(i + di, j + dj));
                if (best == int.MinValue) continue;
                float y = Y(best);
                Solid(walk, "Edge Wall", 0, CellX(i) - cell * 0.5f, CellX(i) + cell * 0.5f, CellZ(j) - cell * 0.5f, CellZ(j) + cell * 0.5f,
                    y - 0.6f, y + 3.4f);
            }

        // Stairs over the model's own (too steep) stairs: what is seen are wooden steps; what the feet
        // walk on is a smooth invisible slope through the middle of every tread (no catching on each
        // step edge).
        int n = 0;
        foreach (var r in Ramps)
        {
            float x0 = r.x0 * K, x1 = r.x1 * K;
            var low = new Vector3((x0 + x1) * 0.5f, 0f, r.zLow * K);
            var high = new Vector3((x0 + x1) * 0.5f, Y(r.yHigh), r.zHigh * K);
            Vector3 along = high - low;
            Quaternion turn = Quaternion.LookRotation(along.normalized, Vector3.up);
            Vector3 normal = turn * Vector3.up;
            float width = Mathf.Abs(x1 - x0);
            GameObject ramp = ForestBuildKit.New($"Stairs Slope {++n}", walk);
            ramp.layer = ForestBuildKit.GroundLayer;
            ramp.transform.localPosition = (low + high) * 0.5f - normal * 0.2f;
            ramp.transform.localRotation = turn;
            var box = ramp.AddComponent<BoxCollider>();
            box.size = new Vector3(width, 0.4f, along.magnitude + 0.3f);
            BuildStairs(t, $"Stairs {n}", low, high, x0, x1);
        }
        Debug.Log($"[Lobby] walk: " + (onModel ? "on the ship model" : $"{floors} deck boxes (no model)") +
                  $", {blocks} wall/obstacle boxes, {Ramps.Length} stairs");
    }

    // Wooden steps from "low" to "high" between x0 and x1 (deck wood, darker side boards and step
    // edges). Each tread's middle is on the line low-high, where the invisible slope is.
    private static void BuildStairs(Transform parent, string name, Vector3 low, Vector3 high, float x0, float x1)
    {
        Transform stairs = ForestBuildKit.New(name, parent).transform;
        float rise = high.y - low.y;
        int count = Mathf.Max(4, Mathf.CeilToInt(rise / 0.35f));
        float width = Mathf.Abs(x1 - x0), cx = (x0 + x1) * 0.5f;
        float bottom = low.y - 0.3f;
        for (int i = 0; i < count; i++)
        {
            float z0 = Mathf.Lerp(low.z, high.z, (float)i / count), z1 = Mathf.Lerp(low.z, high.z, (float)(i + 1) / count);
            float top = Mathf.Lerp(low.y, high.y, (i + 0.5f) / count);
            ForestBuildKit.Box("Step", stairs, new Vector3(cx, (bottom + top) * 0.5f, (z0 + z1) * 0.5f),
                new Vector3(width - 0.3f, top - bottom, Mathf.Abs(z1 - z0)), m.deck, false);
            // A darker edge at the front of each tread, a hair above it.
            ForestBuildKit.Box("Step Edge", stairs, new Vector3(cx, top + 0.015f, z0 + Mathf.Sign(z1 - z0) * 0.06f),
                new Vector3(width - 0.3f, 0.03f, 0.12f), m.dark, false);
        }
        // Side boards along the steps, both sides.
        Vector3 along = high - low;
        Quaternion turn = Quaternion.LookRotation(along.normalized, Vector3.up);
        Vector3 normal = turn * Vector3.up;
        foreach (float x in new[] { x0, x1 })
        {
            float inward = Mathf.Sign(cx - x);
            Vector3 mid = new Vector3(x + inward * 0.075f, 0f, 0f) + new Vector3(0f, (low.y + high.y) * 0.5f, (low.z + high.z) * 0.5f) + normal * 0.15f;
            GameObject side = ForestBuildKit.Box("Side Board", stairs, mid, new Vector3(0.15f, 0.9f, along.magnitude + 0.2f), m.hull, false);
            side.transform.localRotation = turn;
        }
    }

    private static int Round(int cm) => Mathf.RoundToInt(cm / 10f) * 10;

    // Mesh colliders on the hull (Ground layer, so it can be stood on); sails and flags stay
    // without (nobody stands on a sail). Returns how many were added.
    private static int AddShipColliders(GameObject model)
    {
        int added = 0;
        foreach (MeshFilter mf in model.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null) continue;
            bool cloth = false;
            for (Transform p = mf.transform; p != null && p != model.transform.parent; p = p.parent)
                if (p.name.StartsWith("sail") || p.name.StartsWith("flag")) cloth = true;
            if (cloth) continue;
            var mc = Undo.AddComponent<MeshCollider>(mf.gameObject);
            mc.sharedMesh = mf.sharedMesh;
            Undo.RecordObject(mf.gameObject, ForestBuildKit.UndoName);
            mf.gameObject.layer = ForestBuildKit.GroundLayer;
            added++;
        }
        return added;
    }

    // The cargo hatch in the main deck is a pit whose rims are higher than a jump: a spring on its
    // floor throws whoever lands there back up over the rims. The pit is found in the deck data
    // (cells lower than the main deck).
    private static void BuildHatchSpring(Transform t)
    {
        int rows = LobbyShipDeck.Rows, cols = LobbyShipDeck.Columns;
        float cell = LobbyShipDeck.Cell;
        float xMin = float.MaxValue, xMax = float.MinValue, zMin = float.MaxValue, zMax = float.MinValue, floor = float.MaxValue;
        for (int i = 0; i < rows; i++)
            for (int j = 0; j < cols; j++)
            {
                int f = LobbyShipDeck.Floor[i, j];
                if (f < 0 || f > WaistCm - 20 || LobbyShipDeck.Obstacle[i, j] > 0) continue;
                float x = LobbyShipDeck.X0 + i * cell, z = LobbyShipDeck.Z0 + j * cell;
                xMin = Mathf.Min(xMin, x); xMax = Mathf.Max(xMax, x + cell);
                zMin = Mathf.Min(zMin, z); zMax = Mathf.Max(zMax, z + cell);
                floor = Mathf.Min(floor, f);
            }
        if (floor == float.MaxValue) return;
        // Highest rim around the pit.
        float rimTop = 0f;
        for (int i = 0; i < rows; i++)
            for (int j = 0; j < cols; j++)
            {
                float x = LobbyShipDeck.X0 + (i + 0.5f) * cell, z = LobbyShipDeck.Z0 + (j + 0.5f) * cell;
                if (x < xMin - 2 * cell || x > xMax + 2 * cell || z < zMin - 2 * cell || z > zMax + 2 * cell) continue;
                int f = LobbyShipDeck.Floor[i, j];
                if (f >= 0) rimTop = Mathf.Max(rimTop, Y(f) + LobbyShipDeck.Obstacle[i, j] * K);
            }
        float pitY = Y(floor);
        var centre = new Vector3((xMin + xMax) * 0.5f * K, pitY, (zMin + zMax) * 0.5f * K);
        var size = new Vector3((xMax - xMin) * K, 1.2f, (zMax - zMin) * K);

        // A trampoline filling the pit floor: frame along the rims, a mat that sags when landed on.
        GameObject go = ForestBuildKit.New("Hatch Trampoline", t);
        go.layer = ForestBuildKit.IgnoreRaycast;
        go.transform.localPosition = centre;
        var box = go.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.center = new Vector3(0f, 0.9f, 0f);
        box.size = new Vector3(size.x, 1.8f, size.z);
        Material frame = ClimbCourseBuilder.MaterialAsset("LobbyTrampolineFrame", new Color(0.85f, 0.3f, 0.25f));
        Material mat = ClimbCourseBuilder.MaterialAsset("LobbyTrampolineMat", new Color(0.18f, 0.3f, 0.55f));
        const float rim = 0.35f, high = 0.7f;
        float hx = size.x * 0.5f, hz = size.z * 0.5f;
        ForestBuildKit.Box("Frame N", go.transform, new Vector3(0f, high, hz - rim * 0.5f), new Vector3(size.x, 0.25f, rim), frame, false);
        ForestBuildKit.Box("Frame S", go.transform, new Vector3(0f, high, -hz + rim * 0.5f), new Vector3(size.x, 0.25f, rim), frame, false);
        ForestBuildKit.Box("Frame E", go.transform, new Vector3(hx - rim * 0.5f, high, 0f), new Vector3(rim, 0.25f, size.z - rim * 2f), frame, false);
        ForestBuildKit.Box("Frame W", go.transform, new Vector3(-hx + rim * 0.5f, high, 0f), new Vector3(rim, 0.25f, size.z - rim * 2f), frame, false);
        foreach (float sx in new[] { -1f, 1f })
            foreach (float sz in new[] { -1f, 1f })
                ForestBuildKit.Box("Leg", go.transform, new Vector3(sx * (hx - rim * 0.5f), high * 0.5f, sz * (hz - rim * 0.5f)),
                    new Vector3(0.2f, high, 0.2f), frame, false);
        GameObject sheet = ForestBuildKit.Box("Mat", go.transform, new Vector3(0f, high - 0.02f, 0f),
            new Vector3(size.x - rim * 2f, 0.06f, size.z - rim * 2f), mat, false);
        // What the feet land on: the mat's height over the whole pit.
        GameObject stand = ForestBuildKit.New("Mat (walk)", go.transform);
        stand.layer = ForestBuildKit.GroundLayer;
        var standBox = stand.AddComponent<BoxCollider>();
        standBox.center = new Vector3(0f, high * 0.5f, 0f);
        standBox.size = new Vector3(size.x, high, size.z);
        // Springs between the mat and the frame (looks).
        for (float x = -hx + rim * 2f; x <= hx - rim * 2f + 0.01f; x += 0.9f)
            foreach (float sz in new[] { -1f, 1f })
                ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Spring", go.transform, new Vector3(x, high - 0.01f, sz * (hz - rim * 1.1f)),
                    new Vector3(0.08f, rim * 0.45f, 0.08f), Quaternion.Euler(90f, 0f, 0f), frame);
        go.AddComponent<LobbySpring>().Configure(rimTop - pitY + 1.8f, sheet.transform, 0.6f);
    }

    // A box collider without a picture (deck, obstacle, wall).
    private static void Solid(Transform parent, string name, int layer, float x0, float x1, float z0, float z1, float bottom, float top)
    {
        GameObject go = ForestBuildKit.New(name, parent);
        go.layer = layer;
        go.transform.localPosition = new Vector3((x0 + x1) * 0.5f * K, (bottom + top) * 0.5f, (z0 + z1) * 0.5f * K);
        var box = go.AddComponent<BoxCollider>();
        box.size = new Vector3(Mathf.Abs(x1 - x0) * K, Mathf.Max(0.05f, top - bottom), Mathf.Abs(z1 - z0) * K);
    }

    // What makes it fly: wings along the hull and propellers at the stern (model cm, so they grow
    // with the ship).
    private static void BuildSkyParts(Transform t, GameObject model)
    {
        Transform r = ForestBuildKit.New("Sky Parts", t).transform;
        float g = ShipScale / 4f;
        foreach (float s in new[] { -1f, 1f })
        {
            string side = s < 0 ? "L" : "R";
            ForestBuildKit.Slab("Wing " + side, r, s * 215f * K, s * 412f * K, -350f * K, -100f * K, Y(130f), Y(142f), m.hull, false);
            ForestBuildKit.Slab("Wing Edge " + side, r, s * 405f * K, s * 420f * K, -350f * K, -100f * K, Y(120f), Y(152f), m.gold, false);
            ForestBuildKit.Slab("Wing Rib " + side, r, s * 215f * K, s * 405f * K, -230f * K, -220f * K, Y(142f), Y(147f), m.gold, false);
        }
        foreach (float s in new[] { -100f, 100f })
        {
            Transform prop = ForestBuildKit.New("Propeller", r).transform;
            prop.localPosition = new Vector3(s * K, Y(120f), -675f * K);
            ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Hub", prop, Vector3.zero, new Vector3(1f, 0.4f, 1f) * g, Quaternion.Euler(90f, 0f, 0f), m.metal);
            for (int i = 0; i < 3; i++)
                ForestBuildKit.Primitive(PrimitiveType.Cube, "Blade", prop, Quaternion.Euler(0f, 0f, i * 120f) * new Vector3(0f, 1.6f, -0.15f) * g,
                    new Vector3(0.5f, 3.2f, 0.1f) * g, Quaternion.Euler(0f, 0f, i * 120f), m.gold);
            prop.gameObject.AddComponent<LobbyMotion>().Configure(LobbyMotion.Mode.Spin, Vector3.forward, 360f, 1f, 0f);
        }
    }

    // Clouds drifting past (the ship is under way) and a sea of cloud far below.
    private static void BuildClouds(Transform t)
    {
        Transform c = ForestBuildKit.New("Clouds", t).transform;
        var rnd = new System.Random(21);
        float g = ShipScale / 4f;
        float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
        for (int i = 0; i < 56; i++)
        {
            float side = i % 2 == 0 ? -1f : 1f;
            var puff = ForestBuildKit.New("Cloud", c).transform;
            puff.localPosition = new Vector3(side * R(26f, 95f) * g, R(-24f, 12f) * g, R(-110f, 110f) * g);
            int balls = 3 + rnd.Next(3);
            float size = R(5f, 11f) * g;
            for (int k = 0; k < balls; k++)
                ForestBuildKit.Primitive(PrimitiveType.Sphere, "Puff", puff, new Vector3(R(-size, size), R(-0.4f, 0.6f) * size * 0.4f, R(-size, size) * 0.5f),
                    Vector3.one * size * R(0.8f, 1.3f), Quaternion.identity, m.cloud);
            puff.gameObject.AddComponent<LobbyMotion>().Configure(LobbyMotion.Mode.Drift, Vector3.back, 230f * g, R(4f, 8f), R(0f, 1f));
        }
        for (int i = 0; i < 34; i++)
        {
            float a = i / 34f * Mathf.PI * 2f, d = R(50f, 150f) * g;
            ForestBuildKit.Primitive(PrimitiveType.Sphere, "Cloud Sea", c, new Vector3(Mathf.Cos(a) * d, R(-48f, -38f) * g, Mathf.Sin(a) * d),
                new Vector3(R(35f, 65f), R(8f, 14f), R(35f, 65f)) * g, Quaternion.identity, m.cloud);
        }
    }

    // ---------- stations ----------

    // Positions are in model cm (they spread out with the ship); pads, mirrors and labels keep a
    // person's size. Main deck: character mirror (port) between
    // the beam and the bow ramps. Fore deck: set sail, difficulty flags beside it. Stern deck: back to the main menu, by the wheel.
    private static Vector3 P(float xCm, float y, float zCm) => new Vector3(xCm * K, y, zCm * K);

    private static void BuildStations(Transform t)
    {
        Transform s = ForestBuildKit.New("Stations", t).transform;

        // Character mirror (port side, facing the deck) with the current character's name.
        Transform mirror = ForestBuildKit.New("Character Mirror", s).transform;
        mirror.localPosition = P(-150f, 0f, -75f);
        mirror.localRotation = Quaternion.Euler(0f, 90f, 0f);
        ForestBuildKit.Box("Frame", mirror, new Vector3(0f, 1.6f, 0f), new Vector3(2.2f, 3.2f, 0.2f), m.gold).layer = 0;
        ForestBuildKit.Box("Glass", mirror, new Vector3(0f, 1.6f, 0.11f), new Vector3(1.8f, 2.8f, 0.04f), m.glass, false);
        Label(s, "CHARACTER", P(-150f, 4.1f, -75f) + new Vector3(0.2f, 0f, 0f), -90f, 3f, NaWaBaUIArt.Gold);
        Vector3 prev = P(-150f, 0f, -75f) + new Vector3(1.6f, 0f, -1.6f), next = P(-150f, 0f, -75f) + new Vector3(1.6f, 0f, 1.6f);
        Pad(s, "Previous Character", prev, 0.75f, new Color(0.4f, 0.65f, 1f), LobbyStation.Kind.PreviousCharacter, "");
        Pad(s, "Next Character", next, 0.75f, new Color(0.4f, 0.65f, 1f), LobbyStation.Kind.NextCharacter, "");
        Label(s, "<", prev + Vector3.up * 1.2f, -90f, 5f, Color.white, false);
        Label(s, ">", next + Vector3.up * 1.2f, -90f, 5f, Color.white, false);

        BuildDifficulty(s);

        // Set sail on the fore deck, back to the main menu on the stern deck.
        Pad(s, "Set Sail", P(0f, ForeY, 280f), 1.3f, new Color(0.35f, 0.85f, 0.45f), LobbyStation.Kind.Start, "");
        Label(s, "SET SAIL!", P(0f, ForeY + 2.6f, 280f) + new Vector3(0f, 0f, 1.6f), 0f, 4.5f, NaWaBaUIArt.Gold, true, true, 6f);
        Pad(s, "Main Menu", P(0f, SternY, -605f), 1.0f, new Color(0.55f, 0.6f, 0.7f), LobbyStation.Kind.MainMenu, "");
        Label(s, "MAIN MENU", P(0f, SternY + 2.0f, -605f) + new Vector3(0f, 0f, -0.9f), 180f, 3f, Color.white, true, true, 5f);
        Transform helm = ForestBuildKit.New("Helm", s).transform;
        helm.localPosition = P(0f, SternY, -605f) + new Vector3(2.8f, 0f, -0.2f);
        ForestBuildKit.Box("Helm Post", helm, new Vector3(0f, 0.55f, 0f), new Vector3(0.3f, 1.1f, 0.3f), m.dark).layer = 0;
        Transform wheel = ForestBuildKit.New("Wheel", helm).transform;
        wheel.localPosition = new Vector3(0f, 1.3f, 0.2f);
        ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Rim", wheel, Vector3.zero, new Vector3(1.3f, 0.04f, 1.3f), Quaternion.Euler(90f, 0f, 0f), m.hull);
        for (int i = 0; i < 4; i++)
            ForestBuildKit.Primitive(PrimitiveType.Cube, "Spoke", wheel, Vector3.zero, new Vector3(0.08f, 1.6f, 0.08f), Quaternion.Euler(0f, 0f, i * 45f), m.gold);
        wheel.gameObject.AddComponent<LobbyMotion>().Configure(LobbyMotion.Mode.Sway, Vector3.forward, 25f, 0.12f, 0f);

        // How to move and a nudge towards the pads, on the fore deck's front wall facing the start.
        Label(s, "STEP ON THE PADS", P(0f, 5.0f, 150f), 0f, 2.6f, NaWaBaUIArt.Gold, true, true, 12f);
        Label(s, "CLICK: MOUSE LOOK · WASD: WALK · SPACE: JUMP · ESC: FREE THE MOUSE", P(0f, 4.3f, 150f), 0f, 1.7f,
            Color.white, true, true, 12f);
    }

    // Difficulty flags on the fore deck, in a row 3.6 m in front of the set-sail pad (stern side),
    // centred (2026-12-21, user request: pick the difficulty right before setting off). Not beside
    // it: the Vault / ??? exhibits stand at x +-6.8 m there, leaving no room for three pads.
    // Easy · Normal · Hard read left to right walking towards the bow; the poles stand on the bow
    // side of the pads. The deck there (z 235 cm) is free from x -11.8 to +10.2 m (LobbyShipDeck).
    // Since 2026-12-29 players see a lever instead (VoyageLever, made at run time): it hides these pads
    // and flags and uses their labels.
    private static readonly string[] DifficultyLevels = { "Easy", "Normal", "Hard" };
    private static readonly string[] DifficultyKeys = { "EASY", "NORMAL", "HARD" };
    private static readonly string[] DifficultyObjects =
        { "Difficulty Easy", "Difficulty Normal", "Difficulty Hard", "Flag Pole", "Flag Cloth",
          "Label DIFFICULTY", "Label EASY", "Label NORMAL", "Label HARD" };

    private static void BuildDifficulty(Transform s)
    {
        Color[] colours = { new Color(0.35f, 0.8f, 0.4f), new Color(1f, 0.78f, 0.25f), new Color(0.92f, 0.32f, 0.3f) };
        Vector3 sail = P(0f, ForeY, 280f);
        Label(s, "DIFFICULTY", sail + new Vector3(0f, 3.7f, -2.5f), 0f, 3f, NaWaBaUIArt.Gold);
        for (int i = 0; i < 3; i++)
        {
            Vector3 at = sail + new Vector3((i - 1) * 2.1f, 0f, -3.6f);
            Pad(s, $"Difficulty {DifficultyLevels[i]}", at, 0.75f, colours[i], LobbyStation.Kind.Difficulty, DifficultyLevels[i]);
            ForestBuildKit.Box("Flag Pole", s, at + new Vector3(0f, 1.3f, 1.1f), new Vector3(0.12f, 2.6f, 0.12f), m.dark, false);
            ForestBuildKit.Box("Flag Cloth", s, at + new Vector3(-0.5f, 2.25f, 1.1f), new Vector3(0.9f, 0.7f, 0.05f), Paint(colours[i], DifficultyLevels[i]), false);
            Label(s, DifficultyKeys[i], at + Vector3.up * 1.2f, 0f, 2.8f, Color.white);
        }
    }

    // Moves only the difficulty flags of the built lobby next to the set-sail pad, without rebuilding
    // the ship (everything else, including what was moved by hand, stays).
    [MenuItem("NaWaBa/로비 난이도 발판을 출발 옆으로 (Lobby)")]
    private static void MoveDifficultyToStart()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Scene lobby = EditorSceneManager.OpenScene(LobbyScene, OpenSceneMode.Single);
        GameObject ship = ForestBuildKit.FindRoot(lobby, ShipName);
        Transform stations = ship != null ? ship.transform.Find("Stations") : null;
        if (stations == null)
        {
            EditorUtility.DisplayDialog("NaWaBa 로비", "로비에 하늘 배(Stations)가 없습니다. 먼저 '로비 하늘 배 만들기'를 실행하세요.", "확인");
            return;
        }
        ForestBuildKit.UndoName = "Move Lobby Difficulty";
        ForestBuildKit.ClearCaches();
        LoadMats();
        var old = new List<GameObject>();
        foreach (Transform child in stations)
            if (System.Array.IndexOf(DifficultyObjects, child.name) >= 0) old.Add(child.gameObject);
        foreach (GameObject go in old) Undo.DestroyObjectImmediate(go);
        BuildDifficulty(stations);
        EditorSceneManager.MarkSceneDirty(lobby);
        EditorSceneManager.SaveScene(lobby);
        EditorUtility.DisplayDialog("NaWaBa 로비", $"난이도 발판을 출발 발판 바로 앞으로 옮겼습니다(예전 것 {old.Count}개 삭제).", "확인");
    }

    // Made by the menu "NaWaBa/UI 디자인·언어 적용" (same Korean font as the world text).
    private static Material outlineMaterial;
    private static Material OutlineMaterial
    {
        get
        {
            if (outlineMaterial == null)
                outlineMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/UI/Theme/NotoSansKR Outline.mat");
            return outlineMaterial;
        }
    }

    private static Material Paint(Color c, string name) => ClimbCourseBuilder.MaterialAsset("LobbyFlag" + name, c);

    // A floor button like the game's (raised cap that goes down): LobbyStation + PressButton.
    private static GameObject Pad(Transform parent, string name, Vector3 at, float radius, Color colour, LobbyStation.Kind kind, string value)
    {
        GameObject go = ForestBuildKit.New(name, parent);
        go.layer = ForestBuildKit.IgnoreRaycast;
        go.transform.localPosition = at;
        ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Rim", go.transform, new Vector3(0f, 0.02f, 0f),
            new Vector3(radius * 2.3f, 0.02f, radius * 2.3f), Quaternion.identity, m.metal);
        GameObject cap = ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Cap", go.transform, new Vector3(0f, 0.1f, 0f),
            new Vector3(radius * 2f, 0.08f, radius * 2f), Quaternion.identity,
            ClimbCourseBuilder.MaterialAsset("LobbyPad" + name.Replace(" ", ""), colour * 0.5f));
        var box = go.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.center = new Vector3(0f, 0.6f, 0f);
        box.size = new Vector3(radius * 2f, 1.2f, radius * 2f);
        go.AddComponent<PressButton>().Configure(cap.transform, 0.1f);
        go.AddComponent<LobbyStation>().Configure(kind, value, cap.GetComponent<Renderer>(), colour);
        return go;
    }

    // World text in the game's language (LocalizedText; the key is the table entry).
    private static TextMeshPro Label(Transform parent, string key, Vector3 at, float yaw, float size, Color colour,
        bool localized = true, bool outline = true, float width = 5f)
    {
        TextMeshPro text = ForestBuildKit.Text("Label " + key, parent, Loc.T(key), at, yaw, size, colour, width, 1.6f);
        text.fontStyle = FontStyles.Bold;
        text.textWrappingMode = TextWrappingModes.Normal;
        // Outline through the shared material asset (setting outlineWidth here would make a new
        // material per text and leak it into the scene).
        if (outline && OutlineMaterial != null && text.font != null && OutlineMaterial.mainTexture == text.font.material.mainTexture)
            text.fontSharedMaterial = OutlineMaterial;
        if (localized) text.gameObject.AddComponent<LocalizedText>().Key = key;
        return text;
    }

    // ---------- exhibits: one thing from every game ----------

    // Stern deck: the castle games and the first graveyard game; main deck: the rest of the
    // graveyard and the rapids; fore deck: the forest and what is still to come. Model cm.
    private static void BuildExhibits(Transform t)
    {
        Transform e = ForestBuildKit.New("Exhibits", t).transform;
        NaWaBaStageList list = NaWaBaStageList.Instance;
        string Title(string scene)
        {
            int i = list != null ? list.IndexOf(scene) : -1;
            return i >= 0 ? list.stages[i].title : scene;
        }
        string Region(int region) => list != null ? list.RegionTitle(region) : "";

        Exhibit(e, P(-105f, SternY, -535f), -90f, Region(0), Title("Stage_Dodge"), SnowExhibit);
        Exhibit(e, P(105f, SternY, -535f), 90f, Region(0), Title("Stage_Climb"), PlatformExhibit);
        Exhibit(e, P(-110f, SternY, -605f), -90f, Region(0), Title("Stage_Keep"), TrapExhibit);
        Exhibit(e, P(110f, SternY, -605f), 90f, Region(1), Title("Stage_Grave"), GhostExhibit);

        ChimeExhibit(e, P(-115f, 0f, -170f), Region(0), Title("Stage_Gate"));
        Exhibit(e, P(115f, 0f, -175f), 90f, Region(1), Title("Stage_Crypt"), ForkExhibit);
        Exhibit(e, P(-47f, 0f, 122f), 0f, Region(1), Title("Stage_Mirror"), MirrorExhibit);
        Exhibit(e, P(47f, 0f, 122f), 0f, Region(2), Title("Stage_River"), CanoeExhibit);

        Exhibit(e, P(-105f, ForeY, 200f), -90f, Region(2), Title("Stage_Vine"), VineExhibit);
        Exhibit(e, P(105f, ForeY, 200f), 90f, Region(2), Title("Stage_Aqueduct"), WheelExhibit);
        Exhibit(e, P(-85f, ForeY, 285f), -90f, Region(2), Title("Stage_Vault"), TreasureExhibit);
        Exhibit(e, P(85f, ForeY, 285f), 90f, "???", "COMING SOON", MysteryExhibit);
    }

    // A pedestal with the thing on top and two lines of text above it (region, game).
    private static void Exhibit(Transform parent, Vector3 at, float yaw, string region, string title, System.Action<Transform> fill)
    {
        Transform ex = ForestBuildKit.New("Exhibit " + title, parent).transform;
        ex.localPosition = at;
        ForestBuildKit.Box("Pedestal", ex, new Vector3(0f, 0.3f, 0f), new Vector3(1.6f, 0.6f, 1.6f), m.stone).layer = 0;
        ForestBuildKit.Box("Pedestal Trim", ex, new Vector3(0f, 0.63f, 0f), new Vector3(1.7f, 0.06f, 1.7f), m.gold, false);
        Transform top = ForestBuildKit.New("Show", ex).transform;
        top.localPosition = new Vector3(0f, 0.66f, 0f);
        fill(top);
        if (!string.IsNullOrEmpty(region)) Label(ex, region, new Vector3(0f, 3.15f, 0f), yaw, 2f, NaWaBaUIArt.Gold);
        Label(ex, title, new Vector3(0f, 2.65f, 0f), yaw, 2.4f, Color.white, true, true, 4f);
    }

    private static GameObject Model(Transform parent, string folder, string name, Vector3 at, float height, float yaw = 0f)
    {
        GameObject prefab = ForestBuildKit.Kit(folder, name);
        if (prefab == null) return null;
        return ForestBuildKit.Place(parent, prefab, at, yaw, height / Mathf.Max(0.01f, ForestBuildKit.Measure(prefab).size.y));
    }

    private static void SnowExhibit(Transform top)
    {
        Model(top, Platformer, "block-snow", Vector3.zero, 0.6f);
        GameObject ball = ForestBuildKit.Primitive(PrimitiveType.Sphere, "Snowball", top, new Vector3(0f, 1.05f, 0f), Vector3.one * 0.85f, Quaternion.identity, m.snow);
        ball.AddComponent<LobbyMotion>().Configure(LobbyMotion.Mode.Spin, Vector3.right, 120f, 1f, 0f);
    }

    private static void PlatformExhibit(Transform top)
    {
        Transform floating = ForestBuildKit.New("Floating", top).transform;
        Model(floating, Platformer, "block-grass-large", new Vector3(0f, 0.2f, 0f), 0.7f);
        Model(floating, Platformer, "flag", new Vector3(0.3f, 0.9f, 0f), 0.9f);
        floating.gameObject.AddComponent<LobbyMotion>().Configure(LobbyMotion.Mode.Bob, Vector3.up, 0.15f, 0.35f, 0f);
    }

    private static void TrapExhibit(Transform top)
    {
        Model(top, Platformer, "trap-spikes", Vector3.zero, 0.35f);
        GameObject saw = Model(top, Platformer, "saw", new Vector3(0f, 0.3f, 0f), 1f, 90f);
        if (saw != null) saw.AddComponent<LobbyMotion>().Configure(LobbyMotion.Mode.Spin, Vector3.forward, 200f, 1f, 0f);
    }

    private static void GhostExhibit(Transform top)
    {
        Model(top, Graveyard, "gravestone-cross", new Vector3(0.35f, 0f, 0.3f), 0.9f, 20f);
        Transform hover = ForestBuildKit.New("Ghost", top).transform;
        Model(hover, Graveyard, "character-ghost", new Vector3(-0.2f, 0.3f, -0.1f), 1.1f, 180f);
        hover.gameObject.AddComponent<LobbyMotion>().Configure(LobbyMotion.Mode.Bob, Vector3.up, 0.2f, 0.4f, 0f);
    }

    private static void ForkExhibit(Transform top)
    {
        Model(top, Graveyard, "coffin", new Vector3(0f, 0f, 0f), 0.4f, 90f);
        GameObject a = Model(top, Platformer, "arrow", new Vector3(-0.35f, 0.5f, 0f), 0.7f, -90f);
        GameObject b = Model(top, Platformer, "arrow", new Vector3(0.35f, 0.5f, 0f), 0.7f, 90f);
        if (a != null) a.AddComponent<LobbyMotion>().Configure(LobbyMotion.Mode.Bob, Vector3.left, 0.08f, 0.8f, 0f);
        if (b != null) b.AddComponent<LobbyMotion>().Configure(LobbyMotion.Mode.Bob, Vector3.right, 0.08f, 0.8f, 0.5f);
    }

    private static void MirrorExhibit(Transform top)
    {
        Transform pane = ForestBuildKit.New("Mirror", top).transform;
        pane.localPosition = new Vector3(-0.25f, 0f, 0f);
        ForestBuildKit.Box("Stand", pane, new Vector3(0f, 0.25f, 0f), new Vector3(0.15f, 0.5f, 0.15f), m.metal, false);
        ForestBuildKit.Box("Frame", pane, new Vector3(0f, 0.85f, 0f), new Vector3(0.9f, 0.75f, 0.08f), m.gold, false);
        ForestBuildKit.Box("Glass", pane, new Vector3(0f, 0.85f, -0.05f), new Vector3(0.75f, 0.6f, 0.02f), m.glass, false);
        pane.gameObject.AddComponent<LobbyMotion>().Configure(LobbyMotion.Mode.Sway, Vector3.up, 40f, 0.15f, 0f);
        Model(top, Space, "rock_crystals", new Vector3(0.4f, 0f, 0.2f), 0.7f);
        ForestBuildKit.Lamp(top, new Vector3(0.4f, 0.8f, 0.2f), new Color(0.5f, 0.9f, 1f), 3f, 1.5f);
    }

    private static void CanoeExhibit(Transform top)
    {
        Transform boat = ForestBuildKit.New("Canoe", top).transform;
        ForestBuildKit.Box("Water", top, new Vector3(0f, 0.02f, 0f), new Vector3(1.4f, 0.04f, 1.4f), m.water, false);
        Model(boat, Nature, "canoe", new Vector3(0f, 0.05f, 0f), 0.35f, 30f);
        Model(boat, Nature, "canoe_paddle", new Vector3(0.2f, 0.25f, 0.1f), 0.2f, 70f);
        boat.gameObject.AddComponent<LobbyMotion>().Configure(LobbyMotion.Mode.Sway, Vector3.forward, 4f, 0.4f, 0f);
    }

    private static void VineExhibit(Transform top)
    {
        ForestBuildKit.Box("Arch L", top, new Vector3(-0.55f, 0.8f, 0f), new Vector3(0.12f, 1.6f, 0.12f), m.hull, false);
        ForestBuildKit.Box("Arch R", top, new Vector3(0.55f, 0.8f, 0f), new Vector3(0.12f, 1.6f, 0.12f), m.hull, false);
        ForestBuildKit.Box("Arch Top", top, new Vector3(0f, 1.6f, 0f), new Vector3(1.3f, 0.12f, 0.12f), m.hull, false);
        Transform swing = ForestBuildKit.New("Vine", top).transform;
        swing.localPosition = new Vector3(0f, 1.55f, 0f);
        Material vine = ClimbCourseBuilder.MaterialAsset("JungleVine", new Color(0.32f, 0.42f, 0.16f));
        Material leaf = ClimbCourseBuilder.MaterialAsset("JungleLeaf", new Color(0.25f, 0.5f, 0.15f));
        ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Rope", swing, new Vector3(0f, -0.6f, 0f), new Vector3(0.06f, 0.6f, 0.06f), Quaternion.identity, vine);
        for (int i = 0; i < 4; i++)
            ForestBuildKit.Primitive(PrimitiveType.Sphere, "Leaf", swing, new Vector3(i % 2 == 0 ? 0.08f : -0.08f, -0.2f - i * 0.25f, 0f),
                new Vector3(0.18f, 0.08f, 0.12f), Quaternion.identity, leaf);
        swing.gameObject.AddComponent<LobbyMotion>().Configure(LobbyMotion.Mode.Sway, Vector3.forward, 25f, 0.35f, 0f);
    }

    private static void WheelExhibit(Transform top)
    {
        ForestBuildKit.Box("Channel", top, new Vector3(0f, 0.15f, 0f), new Vector3(1.2f, 0.3f, 0.45f), m.stone, false);
        ForestBuildKit.Box("Water", top, new Vector3(0f, 0.31f, 0f), new Vector3(1.1f, 0.03f, 0.3f), m.water, false);
        Transform wheel = ForestBuildKit.New("Wheel", top).transform;
        wheel.localPosition = new Vector3(0f, 0.75f, 0.35f);
        ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Hub", wheel, Vector3.zero, new Vector3(0.2f, 0.12f, 0.2f), Quaternion.Euler(90f, 0f, 0f), m.metal);
        for (int i = 0; i < 6; i++)
            ForestBuildKit.Primitive(PrimitiveType.Cube, "Paddle", wheel, Quaternion.Euler(0f, 0f, i * 60f) * new Vector3(0f, 0.32f, 0f),
                new Vector3(0.1f, 0.32f, 0.16f), Quaternion.Euler(0f, 0f, i * 60f), m.hull);
        wheel.gameObject.AddComponent<LobbyMotion>().Configure(LobbyMotion.Mode.Spin, Vector3.forward, -90f, 1f, 0f);
    }

    private static void TreasureExhibit(Transform top)
    {
        Model(top, Platformer, "chest", Vector3.zero, 0.6f, 180f);
        Transform ring = ForestBuildKit.New("Coins", top).transform;
        ring.localPosition = new Vector3(0f, 0.95f, 0f);
        for (int i = 0; i < 5; i++)
        {
            float a = i / 5f * Mathf.PI * 2f;
            GameObject coin = Model(ring, Platformer, "coin-gold", new Vector3(Mathf.Cos(a) * 0.5f, 0f, Mathf.Sin(a) * 0.5f), 0.3f);
            if (coin != null) coin.AddComponent<LobbyMotion>().Configure(LobbyMotion.Mode.Spin, Vector3.up, 180f, 1f, 0f);
        }
        ring.gameObject.AddComponent<LobbyMotion>().Configure(LobbyMotion.Mode.Spin, Vector3.up, 40f, 1f, 0f);
        ForestBuildKit.Lamp(top, new Vector3(0f, 1f, 0f), new Color(1f, 0.82f, 0.4f), 3f, 1.2f);
    }

    private static void MysteryExhibit(Transform top)
    {
        Model(top, Platformer, "crate", Vector3.zero, 0.8f, 15f);
        TextMeshPro q = Label(top, "?", new Vector3(0f, 1.4f, 0f), 90f, 6f, NaWaBaUIArt.Gold, false);
        q.gameObject.AddComponent<LobbyMotion>().Configure(LobbyMotion.Mode.Spin, Vector3.up, 60f, 1f, 0f);
    }

    // Stage 3's lamp buttons: four pads that light up and play their note when stepped on.
    private static void ChimeExhibit(Transform parent, Vector3 at, string region, string title)
    {
        Transform ex = ForestBuildKit.New("Exhibit " + title, parent).transform;
        ex.localPosition = at;
        for (int i = 0; i < 4; i++)
        {
            var offset = new Vector3((i % 2) * 1.2f - 0.6f, 0f, (i / 2) * 1.2f - 0.6f);
            Pad(ex, $"Chime {i + 1}", offset, 0.48f, ChimeColours[i], LobbyStation.Kind.Chime, i.ToString());
        }
        Label(ex, region, new Vector3(-0.6f, 2.55f, 0f), -90f, 2f, NaWaBaUIArt.Gold);
        Label(ex, title, new Vector3(-0.6f, 2.1f, 0f), -90f, 2.4f, Color.white, true, true, 4f);
    }

    private static void Props(Transform t)
    {
        Transform p = ForestBuildKit.New("Props", t).transform;
        Solid(Model(p, Platformer, "barrel", P(-85f, 0f, -315f), 0.9f));
        Solid(Model(p, Platformer, "crate", P(85f, 0f, -315f), 0.9f, 15f));
    }

    // Kit models have no colliders: a box around the placed model.
    private static void Solid(GameObject piece)
    {
        if (piece == null) return;
        Renderer[] rs = piece.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return;
        Bounds b = rs[0].bounds;
        foreach (Renderer r in rs) b.Encapsulate(r.bounds);
        var box = Undo.AddComponent<BoxCollider>(piece);
        Vector3 scale = piece.transform.lossyScale;
        box.center = piece.transform.InverseTransformPoint(b.center);
        box.size = new Vector3(b.size.x / Mathf.Max(0.001f, Mathf.Abs(scale.x)), b.size.y / Mathf.Max(0.001f, Mathf.Abs(scale.y)),
            b.size.z / Mathf.Max(0.001f, Mathf.Abs(scale.z)));
    }

    // ---------- the player ----------

    // InputRoot + Player + follow camera from Stage_Gate, copied together so they keep pointing at
    // each other; the network part (RemoteInputGateway) is left out (the lobby has its own session).
    private static bool CopyRig(Scene lobby, Vector3 spawn)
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

            var holder = new GameObject(RigName);
            SceneManager.MoveGameObjectToScene(holder, gate);
            input.transform.SetParent(holder.transform, true);
            player.transform.SetParent(holder.transform, true);
            camera.transform.SetParent(holder.transform, true);
            GameObject copy = Object.Instantiate(holder);
            copy.name = RigName;
            SceneManager.MoveGameObjectToScene(copy, lobby);
            Undo.RegisterCreatedObjectUndo(copy, ForestBuildKit.UndoName);

            foreach (RemoteInputGateway g in copy.GetComponentsInChildren<RemoteInputGateway>(true)) Object.DestroyImmediate(g);

            ClimbActorController actor = copy.GetComponentInChildren<ClimbActorController>(true);
            ClimbCameraController follow = copy.GetComponentInChildren<ClimbCameraController>(true);
            Transform body = actor.transform;
            // Feet on the deck: the collider's bottom at y 0.05.
            Collider col = body.GetComponent<Collider>();
            float feet = col != null ? col.bounds.min.y - body.position.y : 0f;
            body.SetPositionAndRotation(spawn + Vector3.up * (0.05f - feet), Quaternion.identity);
            follow.transform.SetPositionAndRotation(body.position + new Vector3(0f, 2.5f, -5f), Quaternion.Euler(20f, 0f, 0f));

            // Keys walk even with the mouse free (the invite panel); the camera works as in the stages.
            SetField(actor, "moveWithoutCursorLock", p => p.boolValue = true);
            SetField(actor, "fallResetY", p => p.floatValue = -15f);
            SetField(follow, "freeCursor", p => p.boolValue = false);
            return true;
        }
        finally
        {
            EditorSceneManager.CloseScene(gate, true);   // unsaved: Stage_Gate itself is not changed
        }
    }

    private static void SetField(Object target, string field, System.Action<SerializedProperty> set)
    {
        var so = new SerializedObject(target);
        SerializedProperty p = so.FindProperty(field);
        if (p == null) { Debug.LogWarning($"[Lobby] {target.GetType().Name}.{field} not found"); return; }
        set(p);
        so.ApplyModifiedPropertiesWithoutUndo();
    }
}
