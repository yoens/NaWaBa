using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Menu "NaWaBa/거울 동굴 난이도 계산 (Stage_Mirror)": works out each mirror room's shortest push
// solution (MirrorSolver) from the scene as it is now (mirrors, pillars, rock markers, light,
// crystal) and stores it on the mirrors (MirrorPiece.solutionPath). At play time the easier
// difficulties start part-way along it (MirrorRoom.StartPartWay), so every room is played on
// every difficulty and none starts solved (user choice 2026-11-30). Nothing is moved.
// Run it again after moving mirrors / pillars by hand. MirrorCaveBuilder runs it after a build.
public static class MirrorPathBuilder
{
    [MenuItem("NaWaBa/거울 동굴 난이도 계산 (Stage_Mirror)")]
    private static void Menu()
    {
        if (EditorApplication.isPlaying) return;
        var scene = EditorSceneManager.GetActiveScene();
        MirrorRoom[] rooms = Object.FindObjectsByType<MirrorRoom>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(r => r.gameObject.scene == scene).OrderBy(r => r.name, System.StringComparer.Ordinal).ToArray();
        if (rooms.Length == 0)
        {
            EditorUtility.DisplayDialog("NaWaBa · 거울 동굴", "Stage_Mirror 씬을 연 뒤 실행하세요 (MirrorRoom이 없습니다).", "OK");
            return;
        }
        Undo.SetCurrentGroupName("Mirror Paths");
        var lines = rooms.Select(r => $"{r.name}: {Describe(Compute(r))}").ToList();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        string text = string.Join("\n", lines);
        Debug.Log("[Mirror] solutions\n" + text);
        EditorUtility.DisplayDialog("NaWaBa · 거울 동굴 난이도",
            "방마다 가장 짧은 풀이를 저장하고 씬을 저장했습니다.\n\n" + text +
            "\n\n쉬움 0.35 · 보통 0.65 · 어려움 1 = 풀이 중 남은 밀기 비율 (난이도 에셋 Mirror Push Share)", "OK");
    }

    private static string Describe(int pushes) => pushes switch
    {
        -1 => "풀이를 못 찾음 (모든 난이도에서 지금 배치 그대로)",
        0 => "이미 풀린 상태로 시작함 — 배치를 확인하세요",
        _ => $"밀기 {pushes}회 (쉬움 {Left(pushes, 0.35f)} · 보통 {Left(pushes, 0.65f)} · 어려움 {pushes})",
    };

    private static int Left(int pushes, float share) =>
        pushes - Mathf.Clamp(pushes - Mathf.RoundToInt(share * pushes), 0, pushes - 1);

    // Returns the pushes of the shortest solution (-1 none found, 0 = starts solved).
    public static int Compute(MirrorRoom room)
    {
        Transform t = room.transform;
        MirrorSolver.Cell CellAt(Vector3 world)
        {
            Vector2Int c = room.CellOf(t.InverseTransformPoint(world));
            return new MirrorSolver.Cell(c.x, c.y);
        }

        var blocked = room.GetComponentsInChildren<MirrorBlock>(true).Select(b => CellAt(b.transform.position)).ToList();
        MirrorPiece[] pieces = room.GetComponentsInChildren<MirrorPiece>(true);
        MirrorSource source = room.Source;
        MirrorTarget target = room.TargetInChildren;
        if (source == null || target == null || pieces.Length == 0)
        {
            Debug.LogWarning($"[Mirror] {room.name}: needs a light, a crystal and mirrors.", room);
            return -1;
        }
        Vector2Int axis = MirrorRoom.Axis(t.InverseTransformDirection(source.transform.forward));
        int size = room.Size;
        var solver = new MirrorSolver(size, blocked, CellAt(source.transform.position), new MirrorSolver.Cell(axis.x, axis.y),
            CellAt(target.transform.position), new MirrorSolver.Cell((size - 1) / 2, -1));   // the entrance: south, middle
        MirrorSolver.Cell[] start = pieces.Select(p => CellAt(p.transform.position)).ToArray();
        List<MirrorSolver.Cell[]> path = solver.ShortestPushes(start);

        foreach (MirrorPiece piece in pieces) Undo.RecordObject(piece, "Mirror Paths");
        for (int i = 0; i < pieces.Length; i++)
        {
            Vector2Int[] cells = path == null ? new Vector2Int[0]
                : path.Select(state => new Vector2Int(state[i].x, state[i].y)).ToArray();
            pieces[i].SetSolutionPath(cells);
            EditorUtility.SetDirty(pieces[i]);
        }
        if (path == null)
            Debug.LogWarning($"[Mirror] {room.name}: no solution found (checked {solver.StatesSeen} layouts). " +
                             "Every difficulty plays the built layout.", room);
        return path == null ? -1 : path.Count - 1;
    }
}
