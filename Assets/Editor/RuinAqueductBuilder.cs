using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Menu: NaWaBa > 숲 유적 수로 만들기 (Stage_Aqueduct)
// Region 3 (숲, code region 2), game 3. First run copies Stage_Vine (or Stage_River / Stage_Gate)
// to Stage_Aqueduct, swaps the controller for AqueductStageController and registers the scene
// after the vine canyon. Every run (re)builds "RuinAqueduct (built)": the player starts on the
// path where the vine canyon ended, in front of the same ruin courtyard (ForestBuildKit shell),
// now with the four water puzzles (ForestBuildKit.Sections) on its terraces. 3D channels
// (2026-12-12, user choice of the terrace + layers mock-ups): pieces stand on stepped terraces and
// on a deck over the ground channels, water runs only level or downhill and falls onto overshot
// wheels from chutes (the terrain, wheels and springs are part of ForestBuildKit's shell):
//   1 첫 물레 (3x3, a waterfall from a terrace row) -> 2 계단 물길 (4x5, three levels, two wheels)
//   -> 3 수로 다리 (4x4, a deck over the ground layer, a drop hole, two wheels)
//   -> 4 두 물레 (5x5, deck + terrace, a T splits the water to both wheels by the great door).
// Light sandstone pieces turn (jump next to them), dark ones are fixed. Pieces can be moved or
// turned in the editor afterwards (the grid reads their cell and turn on Awake), but the stored
// solution (used when the difficulty skips a section) then needs the same change.
public static class RuinAqueductBuilder
{
    private const string ScenePath = "Assets/Scenes/Stage3/Stage_Aqueduct.unity";
    private static readonly string[] SourceScenes =
        { "Assets/Scenes/Stage3/Stage_Vine.unity", "Assets/Scenes/Stage3/Stage_River.unity", "Assets/Scenes/Stage1/Stage_Gate.unity" };
    private const string StageTitle = "숲 3 · 유적 수로";
    private const int Region = 2;
    private const string RootName = "RuinAqueduct (built)";
    private const string DialogTitle = "NaWaBa · 숲 유적 수로";
    // The clear trigger: a few steps inside the temple passage, past the door's line.
    private static readonly Vector3 ExitCenter = new Vector3(0f, 1.2f, ForestBuildKit.GreatDoorZ + 6f);
    private static readonly Vector3 ExitSize = new Vector3(5f, 2.4f, 4f);

    [MenuItem("NaWaBa/숲 유적 수로 만들기 (Stage_Aqueduct)")]
    private static void Build()
    {
        ClimbActorController actor = ForestBuildKit.Begin<AqueductStageController>(ScenePath, SourceScenes, StageTitle, Region,
            DialogTitle, RootName, ForestBuildKit.CopiedCourses, out _);
        if (actor == null) return;
        AqueductStageController stage = Object.FindFirstObjectByType<AqueductStageController>();
        var m = ForestBuildKit.Mats.Load();

        GameObject root = ForestBuildKit.New(RootName, null);
        root.transform.SetPositionAndRotation(actor.transform.position, Quaternion.Euler(0f, actor.transform.eulerAngles.y, 0f));
        Transform t = root.transform;

        // Where the vine canyon ended: the top of the steps from the far ledge.
        // The courtyard starts at z=1 (shell origin 2 plus floor edge -1).
        ForestBuildKit.Slab("Path from the Canyon", t, -3f, 3f, -8f, 1f, -6f, 0f, m.stone);
        ForestBuildKit.Slab("Canyon Edge", t, -3f, 3f, -9f, -8f, 0f, 1f, m.rock);
        ForestBuildKit.Nature(t, "rock_largeA", new Vector3(-3.6f, 0f, -6f), 1.6f);
        ForestBuildKit.Nature(t, "tree_palmBend", new Vector3(3.8f, 0f, -5f), 4f, 0f);

        ForestBuildKit.Shell shell = ForestBuildKit.BuildShell(t, new Vector3(0f, 0f, 2f), m, true);
        BuildBackdrop(shell.root);
        int pieces = 0;
        for (int s = 0; s < ForestBuildKit.Sections.Length; s++)
            pieces += BuildSection(shell, s, m);

        ForestBuildKit.Trigger("Exit (behind the great door)", shell.root,
            ExitCenter, ExitSize, out GameObject exit);
        exit.AddComponent<AqueductExit>();

        ForestBuildKit.SetRef(stage, "greatDoor", shell.greatDoor);
        ForestBuildKit.ApplyJungleLook(0.011f);

        ForestBuildKit.Finish(root,
            "유적 수로를 만들고 씬을 저장했습니다.\n" + ScenePath + "\n\n" +
            $"· 수로 퍼즐 4개(조각 {pieces}개): 첫 물레 → 계단 물길 → 수로 다리 → 두 물레(석문)\n" +
            "· 3D 수로: 계단 단·위층 수로 다리, 물은 같은 높이나 아래로만, 물레는 위에서 떨어지는 물로 돎\n" +
            "· 밝은 조각 = 돌릴 수 있음(옆에서 점프, 비슷한 높이만), 어두운 조각 = 고정, 파란 판 = 그 구역 초기화\n" +
            "· 난이도: 모든 구역을 풂, 틀린 채 시작하는 조각 비율 Aqueduct Turn Share (쉬움 0.35 · 보통 0.65 · 어려움 1)\n" +
            "· 석문 안 = 사원 통로(지붕·횃불·안쪽 어두운 문), 들어가면 클리어하고 안쪽으로 걸어 들어감", DialogTitle);
    }

    internal static void BuildBackdrop(Transform shell)
    {
        var scenery = ForestBuildKit.New("Overgrown aqueduct",shell).transform;
        var palette = ForestBuildKit.Mats.Load();
        for (int bank = -1; bank <= 1; bank += 2)
        {
            for (int bay = 0; bay < 6; bay++)
            {
                float z = 6f + bay * 14f + (bank > 0 ? 5f : 0f);
                float x = bank * (25f + 1.4f * Mathf.Sin(bay));
                var pier = new Vector3(x,0,z);
                ForestBuildKit.Nature(scenery,"cliff_blockSlope_rock",pier + new Vector3(bank*10,-2,0),8f + bay%3*3,bank*90);
                ForestBuildKit.Nature(scenery,"tree_palmDetailedTall",pier + new Vector3(bank*3,0,4),13f + bay%3,37f*bay);
                ForestBuildKit.Box("Weathered pier",scenery,pier+Vector3.up*2.6f,new Vector3(2.6f,5.2f,2.6f),palette.stone,false);
                if (bay == 5 || bay == (bank < 0 ? 3 : 1)) continue;
                for (int voussoir = 0; voussoir < 11; voussoir++)
                {
                    float angle = (voussoir + .5f) * Mathf.PI / 11;
                    Vector3 at = pier + new Vector3(0,5.1f+6f*Mathf.Sin(angle),7f+7f*Mathf.Cos(angle));
                    var block = ForestBuildKit.Box("Arch stone",scenery,at,new Vector3(2.4f,1.9f,2.15f),palette.stone,false);
                    block.transform.localRotation = Quaternion.Euler((90f-angle*Mathf.Rad2Deg),0,0);
                }
                ForestBuildKit.Nature(scenery,"hanging_moss",pier+new Vector3(-bank*1.25f,7,2.1f),3.4f,bank*90);
            }
        }
    }

    // Replaces only what is behind the great door with the temple passage (and moves the clear
    // trigger into it), without rebuilding the puzzles.
    [MenuItem("NaWaBa/유적 석문 안 사원 통로 만들기 (Stage_Aqueduct)")]
    private static void BuildPassageOnly()
    {
        if (EditorApplication.isPlaying) return;
        var scene = EditorSceneManager.GetActiveScene();
        AqueductStageController stage = Object.FindFirstObjectByType<AqueductStageController>();
        var so = stage != null ? new SerializedObject(stage) : null;
        var door = so != null ? so.FindProperty("greatDoor").objectReferenceValue as RuinDoor : null;
        Transform shellRoot = door != null ? door.transform.parent : null;
        if (shellRoot == null)
        {
            EditorUtility.DisplayDialog(DialogTitle, "Stage_Aqueduct 씬을 열고 실행하세요 (석문이 연결된 AqueductStageController가 필요합니다).", "OK");
            return;
        }
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Temple Passage");
        var old = new List<GameObject>();
        foreach (Transform child in shellRoot)
            if (child.name == ForestBuildKit.TemplePassageName || child.name.StartsWith("Passage "))
                old.Add(child.gameObject);
        foreach (GameObject go in old) Undo.DestroyObjectImmediate(go);
        ForestBuildKit.ClearCaches();
        ForestBuildKit.BuildTemplePassage(shellRoot, ForestBuildKit.Mats.Load());
        RuinMasonry.Dress(shellRoot, shellRoot.gameObject.scene.name);
        AqueductExit exit = shellRoot.GetComponentInChildren<AqueductExit>(true);
        if (exit != null)
        {
            Undo.RecordObject(exit.transform, "Temple Passage");
            exit.transform.localPosition = ExitCenter;
            if (exit.TryGetComponent(out BoxCollider box))
            {
                Undo.RecordObject(box, "Temple Passage");
                box.size = ExitSize;
            }
        }
        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        EditorUtility.DisplayDialog(DialogTitle,
            $"석문 안을 사원 통로로 바꾸고 씬을 저장했습니다(예전 통로 조각 {old.Count}개 교체).\n" +
            "지붕 덮인 24 m 통로, 반기둥·들보, 안으로 갈수록 어두워지는 횃불, 끝에 어두운 안쪽 문.\n" +
            (exit != null ? "클리어 지점을 통로 안쪽으로 옮겼습니다." : "AqueductExit를 찾지 못했습니다 — 클리어 지점은 그대로입니다."), "OK");
    }

    private static int BuildSection(ForestBuildKit.Shell shell, int s, ForestBuildKit.Mats m)
    {
        ForestBuildKit.SectionSpec spec = ForestBuildKit.Sections[s];
        var go = ForestBuildKit.New($"Section {s + 1} ({spec.label})", shell.root);
        go.transform.localPosition = new Vector3(0f, 0f, ForestBuildKit.SectionZ[s]);
        float cell = ForestBuildKit.Cell;

        foreach (ForestBuildKit.PieceSpec p in spec.pieces)
            BuildPiece(go.transform, spec, p, m);

        // Reset plate at the front right of the grid.
        Vector3 plateAt = new Vector3(spec.columns * cell * 0.5f + 1.6f, 0f, -spec.rows * cell * 0.5f + 0.8f);
        ForestBuildKit.Box("Reset Plate", go.transform, plateAt + Vector3.up * 0.025f, new Vector3(1.6f, 0.05f, 1.6f), m.plate, false);
        ForestBuildKit.Trigger("Reset Plate (trigger)", go.transform, plateAt + Vector3.up * 0.8f, new Vector3(1.4f, 1.6f, 1.4f), out GameObject plate);
        ForestBuildKit.Text("Reset Label", go.transform, "초기화", plateAt + new Vector3(0f, 0.9f, 0.9f), 0f, 3f, Color.white, 2f, 0.6f);

        var grid = go.AddComponent<AqueductGrid>();
        grid.Configure(cell, spec.columns, spec.rows, spec.source, spec.sourceSide, shell.wheels[s],
            s < shell.gates.Length ? shell.gates[s] : null, spec.rank, spec.label);
        plate.AddComponent<AqueductResetPlate>().Configure(grid);
        EditorUtility.SetDirty(grid);
        return spec.pieces.Length;
    }

    // A channel piece: thin slab, a hub and one arm per opening (in the piece's own frame; the
    // whole piece is turned by its start turn). Water strips are hidden until water runs.
    private static void BuildPiece(Transform parent, ForestBuildKit.SectionSpec spec, ForestBuildKit.PieceSpec p, ForestBuildKit.Mats m)
    {
        var go = ForestBuildKit.New(p.h > 0.05f ? $"Pipe ({p.x},{p.z}) h{p.h:0.0}" : $"Pipe ({p.x},{p.z})", parent);
        go.transform.localPosition = ForestBuildKit.CellCenter(spec, new Vector2Int(p.x, p.z)) + Vector3.up * p.h;
        go.transform.localRotation = Quaternion.Euler(0f, p.start * 90f, 0f);
        Transform t = go.transform;
        float c = ForestBuildKit.Cell;
        Material slab = p.rotatable ? m.sand : m.stoneDark;
        if (p.drop)
        {
            // Slab and hub around a hole the water pours down through.
            Ring("Slab", t, 0.03f, c - 0.15f, 0.06f, 0.5f, slab);
            Ring("Hub", t, 0.13f, 0.8f, 0.14f, 0.36f, m.stone);
        }
        else
        {
            ForestBuildKit.Box("Slab", t, new Vector3(0f, 0.03f, 0f), new Vector3(c - 0.15f, 0.06f, c - 0.15f), slab, false);
            ForestBuildKit.Box("Hub", t, new Vector3(0f, 0.13f, 0f), new Vector3(0.8f, 0.14f, 0.8f), m.stone, false);
        }
        if (p.rotatable)
            ForestBuildKit.Box("Turn Mark", t, new Vector3(c * 0.36f, 0.07f, -c * 0.36f), new Vector3(0.25f, 0.03f, 0.25f), m.gold, false);
        var water = new List<GameObject> { ForestBuildKit.Box("Water Hub", t, new Vector3(0f, 0.21f, 0f), new Vector3(0.56f, 0.03f, 0.56f), m.water, false) };
        for (int side = 0; side < 4; side++)
        {
            if ((p.mask & (1 << side)) == 0) continue;
            Vector3 dir = ForestBuildKit.SideDir(side);
            bool alongZ = side % 2 == 0;
            float along = c * 0.5f - 0.4f;
            Vector3 mid = dir * (0.4f + along * 0.5f);
            Vector3 size(float perp, float h, float len) => alongZ ? new Vector3(perp, h, len) : new Vector3(len, h, perp);
            Vector3 perpDir = alongZ ? Vector3.right : Vector3.forward;
            ForestBuildKit.Box("Arm", t, mid + Vector3.up * 0.1f, size(0.56f, 0.08f, along), m.stone, false);
            foreach (float k in new[] { -1f, 1f })
                ForestBuildKit.Box("Rim", t, mid + perpDir * (k * 0.34f) + Vector3.up * 0.15f, size(0.12f, 0.24f, along), m.stone, false);
            water.Add(ForestBuildKit.Box("Water", t, mid + Vector3.up * 0.21f, size(0.5f, 0.03f, along + 0.02f), m.water, false));
        }
        var pipe = go.AddComponent<AqueductPipe>();
        pipe.Configure(p.mask, p.rotatable, p.solved, water.ToArray(), p.drop);
        foreach (GameObject w in water) w.SetActive(false);
    }

    // A square plate of "size" with a square hole of "hole" in the middle (four boxes).
    private static void Ring(string name, Transform t, float y, float size, float height, float hole, Material material)
    {
        float side = (size - hole) * 0.5f, off = (hole + side) * 0.5f;
        ForestBuildKit.Box(name, t, new Vector3(0f, y, off), new Vector3(size, height, side), material, false);
        ForestBuildKit.Box(name, t, new Vector3(0f, y, -off), new Vector3(size, height, side), material, false);
        ForestBuildKit.Box(name, t, new Vector3(off, y, 0f), new Vector3(side, height, hole), material, false);
        ForestBuildKit.Box(name, t, new Vector3(-off, y, 0f), new Vector3(side, height, hole), material, false);
    }
}
