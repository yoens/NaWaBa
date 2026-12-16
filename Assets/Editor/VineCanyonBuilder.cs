using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Menu: NaWaBa > 숲 덩굴 협곡 만들기 (Stage_Vine)
// Region 3 (숲, code region 2), game 2. First run copies Stage_River (or Stage_Gate) to
// Stage_Vine, swaps the controller for VineStageController and registers the scene after the
// rapids (StageSceneSetup). Every run (re)builds "VineCanyon (built)" from where the player
// stands, played with the usual follow camera:
//   dock (the boat from the rapids moored at it) -> shore
//   -> practice vine -> CP 1 -> 3 vines -> CP 2 (bend right)
//   -> vine / tree platform / vine / tree platform / vine -> CP 3 (bend left)
//   -> 4 vines -> CP 4 -> vine / tree platform / 2 vines -> CP 5 (bend right)
//   -> the long vine -> the far ledge (reveal: the camera shows the closed stone door and the
//   still water wheels) -> steps up -> the ruin courtyard (goal). The ruin is ForestBuildKit's
//   shell, the same one the water channel game is played in.
// The path is a list (Course) walked with a cursor; each vine swings along its own forward.
// Gaps come from a swing simulation: platform edge -> vine 2.4 m, vine -> vine 7.6 m,
// vine -> landing 4.5 m, the long vine (6.5 m) -> far ledge (1 m lower) 10.6 m.
public static class VineCanyonBuilder
{
    private const string ScenePath = "Assets/Scenes/Stage3/Stage_Vine.unity";
    private static readonly string[] SourceScenes = { "Assets/Scenes/Stage3/Stage_River.unity", "Assets/Scenes/Stage1/Stage_Gate.unity" };
    private const string StageTitle = "숲 2 · 덩굴 협곡";
    private const int Region = 2;
    private const string RootName = "VineCanyon (built)";
    private const string DialogTitle = "NaWaBa · 숲 덩굴 협곡";

    private const float CanyonBottom = -16f;
    private const float EdgeToVine = 2.4f, VineToVine = 7.6f, VineToLanding = 4.5f, LongVineToLedge = 10.6f;
    private const float WallOffset = 10f;

    private enum Kind { Vine, LongVine, Rock, Tree, Ledge }

    private struct Step
    {
        public Kind kind;
        public float length, half, turn;
        public bool checkpoint;
        public Step(Kind kind, float length = 0f, float half = 0f, bool checkpoint = false, float turn = 0f)
        { this.kind = kind; this.length = length; this.half = half; this.checkpoint = checkpoint; this.turn = turn; }
    }

    private static Step V => new Step(Kind.Vine);
    private static Step Rock(float length, float half, bool cp, float turn = 0f) => new Step(Kind.Rock, length, half, cp, turn);
    private static Step Tree => new Step(Kind.Tree, 3f, 1.8f);

    private static readonly Step[] Course =
    {
        V, Rock(7f, 2.5f, true),                                  // practice
        V, V, V, Rock(6f, 3f, true, 30f),                         // a row, bend right
        V, Tree, V, Tree, V, Rock(6f, 3f, true, -35f),            // tree platforms, bend left
        V, V, V, V, Rock(7f, 2.5f, true),                         // a long row
        V, Tree, V, V, Rock(6f, 3f, true, 25f),                   // mixed, bend right
        new Step(Kind.LongVine), new Step(Kind.Ledge, 10f, 3f),   // the long leap
    };

    private static ForestBuildKit.Mats m;
    private static Transform root, deco;
    private static readonly List<Vector3> path = new List<Vector3>();   // for the canyon walls
    private static readonly List<float> pathYaw = new List<float>();

    [MenuItem("NaWaBa/숲 덩굴 협곡 만들기 (Stage_Vine)")]
    private static void Build()
    {
        ClimbActorController actor = ForestBuildKit.Begin<VineStageController>(ScenePath, SourceScenes, StageTitle, Region,
            DialogTitle, RootName, ForestBuildKit.CopiedCourses, out _);
        if (actor == null) return;
        VineStageController stage = Object.FindFirstObjectByType<VineStageController>();
        m = ForestBuildKit.Mats.Load();
        path.Clear();
        pathYaw.Clear();

        GameObject rootGo = ForestBuildKit.New(RootName, null);
        rootGo.transform.SetPositionAndRotation(actor.transform.position, Quaternion.Euler(0f, actor.transform.eulerAngles.y, 0f));
        root = rootGo.transform;
        deco = ForestBuildKit.New("Scenery", root).transform;

        BuildDock();

        // Walk the course.
        Vector3 cursor = new Vector3(0f, 0f, 20f);   // the shore's edge
        float yaw = 0f;
        Vector3 lastAnchor = cursor;
        bool afterVine = false;
        int vines = 0, checkpoints = 0, platforms = 0;
        Vector3 ledgeCenter = Vector3.zero;
        float ledgeYaw = 0f;
        AddPath(cursor, yaw);
        foreach (Step s in Course)
        {
            Vector3 fwd = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            switch (s.kind)
            {
                case Kind.Vine:
                case Kind.LongVine:
                {
                    bool longVine = s.kind == Kind.LongVine;
                    Vector3 anchor = afterVine ? lastAnchor + fwd * VineToVine : cursor + fwd * EdgeToVine;
                    vines++;
                    BuildVine(vines, anchor, yaw, longVine ? 6.5f : 5f, longVine ? 7.5f : 6.2f, vines % 2 == 0 ? 1f : -1f);
                    lastAnchor = anchor;
                    cursor = anchor + fwd * (longVine ? LongVineToLedge : VineToLanding);
                    afterVine = true;
                    AddPath(anchor, yaw);
                    break;
                }
                default:
                {
                    float top = s.kind == Kind.Ledge ? -1f : 0f;
                    Vector3 center = cursor + fwd * (s.length * 0.5f);
                    platforms++;
                    BuildPlatform(platforms, s, center, yaw, top);
                    AddPath(center, yaw);
                    if (s.checkpoint) BuildCheckpoint(++checkpoints, center, yaw + s.turn, s.half, top);
                    if (s.kind == Kind.Ledge) { ledgeCenter = center; ledgeYaw = yaw; }
                    yaw += s.turn;
                    Vector3 newFwd = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                    cursor = center + newFwd * (s.length * 0.5f);
                    afterVine = false;
                    AddPath(cursor, yaw);
                    break;
                }
            }
        }

        // Steps from the far ledge up to the ruin courtyard, then the ruin (everything still).
        var end = ForestBuildKit.New("Ruin Approach", root);
        end.transform.localPosition = cursor;
        end.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        for (int i = 0; i < 4; i++)
            ForestBuildKit.Slab($"Step {i + 1}", end.transform, -2.5f, 2.5f, i * 1.5f, 1.5f + i * 1.5f, CanyonBottom, -0.75f + i * 0.25f, m.stone);
        ForestBuildKit.Slab("Path to Ruin", end.transform, -3f, 3f, 6f, 8f, CanyonBottom, 0f, m.stone);
        AddPath(cursor + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * 8f, yaw);
        ForestBuildKit.Shell shell = ForestBuildKit.BuildShell(end.transform, new Vector3(0f, 0f, 8f), m, false);

        BuildCanyonWalls();

        // Reveal on the far ledge, goal just inside the courtyard.
        var revealHolder = ForestBuildKit.New("Reveal (last landing)", root);
        revealHolder.transform.localPosition = ledgeCenter;
        revealHolder.transform.localRotation = Quaternion.Euler(0f, ledgeYaw, 0f);
        ForestBuildKit.Trigger("Trigger", revealHolder.transform, new Vector3(0f, 0.5f, 0f), new Vector3(6f, 3f, 9f), out GameObject reveal);
        var view = ForestBuildKit.New("Reveal View", shell.root);
        view.transform.localPosition = new Vector3(9f, 12f, 44f);   // above the 7 m cross walls (RuinMasonry)
        reveal.AddComponent<VineTrigger>().Configure(VineTrigger.Kind.Reveal, shell.greatDoorCenter, view.transform);
        ForestBuildKit.Trigger("Goal (ruin courtyard)", shell.root, new Vector3(0f, 1f, 4f), new Vector3(10f, 2.5f, 5f), out GameObject goal);
        goal.AddComponent<VineTrigger>().Configure(VineTrigger.Kind.Goal, null, null);

        ForestBuildKit.SetRef(stage, "courseRoot", root);
        ForestBuildKit.SetRef(stage, "introGoal", shell.greatDoorCenter);
        ForestBuildKit.ApplyJungleLook(0.011f);

        ForestBuildKit.Finish(rootGo,
            "덩굴 협곡을 만들고 씬을 저장했습니다.\n" + ScenePath + "\n\n" +
            $"· 덩굴 {vines}개, 발판 {platforms}개, 체크포인트 {checkpoints}개, 굽이 3번\n" +
            "· 마지막 긴 도약 뒤 착지에서 석문·물레 보기, 유적 마당 도착 = 클리어\n" +
            "· 덩굴 잡는 거리: 난이도 에셋의 Vine Grab Reach\n" +
            "· 덩굴(VineRope)과 발판은 옮겨도 됩니다(덩굴은 자기 앞쪽(+Z)으로 흔들림).", DialogTitle);
    }

    private static void AddPath(Vector3 p, float yaw)
    {
        path.Add(p);
        pathYaw.Add(yaw);
    }

    private static Transform Holder(string name, Vector3 at, float yaw)
    {
        var go = ForestBuildKit.New(name, root);
        go.transform.localPosition = at;
        go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        return go.transform;
    }

    private static void BuildDock()
    {
        // The lake at the end of the rapids, the dock and the moored boat.
        ForestBuildKit.Slab("Lake", root, -20f, 20f, -26f, 8f, -1.6f, -1.3f, m.water, false);
        ForestBuildKit.Slab("Lake Bed", root, -20f, 20f, -26f, 8f, -3f, -1.6f, m.rock, false);
        ForestBuildKit.Slab("Dock", root, -1.6f, 1.6f, -10f, 4f, -0.3f, 0f, m.wood);
        for (float z = -9.5f; z <= 3.5f; z += 3.25f)
            foreach (float x in new[] { -1.5f, 1.5f })
                ForestBuildKit.Box("Dock Post", root, new Vector3(x, -0.6f, z), new Vector3(0.25f, 1.6f, 0.25f), m.wood, false);
        GameObject boat = ForestBuildKit.Kit(ForestBuildKit.WatercraftFolder, "boat-speed-e") ?? ForestBuildKit.Kit(ForestBuildKit.NatureFolder, "canoe");
        if (boat != null)
        {
            Bounds b = ForestBuildKit.Measure(boat);
            bool alongX = b.size.x > b.size.z;
            float scale = 1.8f / Mathf.Max(0.01f, alongX ? b.size.x : b.size.z);   // = RiverRapidsBuilder.BoatLength
            ForestBuildKit.Place(deco, boat, new Vector3(2.4f, -1.6f, -4f), alongX ? 90f : 0f, scale).name = "Moored Boat (from the rapids)";
        }
        ForestBuildKit.Nature(deco, "sign", new Vector3(-1.2f, 0f, 2.5f), 1.4f, 180f);
        ForestBuildKit.Nature(deco, "tent_smallOpen", new Vector3(-5f, 0f, 9f), 2.2f, 120f);
        ForestBuildKit.Nature(deco, "campfire_logs", new Vector3(-3.2f, 0f, 12f), 0.6f);
        ForestBuildKit.Slab("Shore", root, -5f, 5f, 4f, 20f, CanyonBottom, 0f, m.moss);
        ForestBuildKit.Nature(deco, "rock_largeB", new Vector3(-4.2f, 0f, 16f), 1.6f);
        ForestBuildKit.Nature(deco, "plant_bushLarge", new Vector3(3.8f, 0f, 8f), 1f);
    }

    private static void BuildPlatform(int n, Step s, Vector3 center, float yaw, float top)
    {
        Transform h = Holder($"Platform {n:00} ({s.kind})", center, yaw);
        float half = s.half, len = s.length * 0.5f;
        if (s.kind == Kind.Tree)
        {
            ForestBuildKit.Slab("Deck", h, -half, half, -len, len, top - 0.4f, top, m.wood);
            ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Trunk", h, new Vector3(0f, (CanyonBottom + top) * 0.5f - 0.2f, 0f),
                new Vector3(1.2f, (top - CanyonBottom) * 0.5f, 1.2f), Quaternion.identity, m.wood);
            foreach (float side in new[] { -1f, 1f })
                ForestBuildKit.Nature(h, "hanging_moss", new Vector3(side * (half - 0.2f), top - 0.4f, 0f), 1.6f, side < 0 ? 90f : -90f);
            return;
        }
        // Rock pillar from the river up (the far ledge is wider and a step lower).
        ForestBuildKit.Slab("Rock", h, -half, half, -len, len, CanyonBottom, top, m.rock);
        ForestBuildKit.Slab("Moss", h, -half, half, -len, len, top - 0.01f, top + 0.02f, m.moss, false);
        ForestBuildKit.Nature(h, "grass_large", new Vector3(-half + 0.5f, top, len - 0.8f), 0.6f);
        ForestBuildKit.Nature(h, "rock_smallC", new Vector3(half - 0.5f, top, -len + 0.6f), 0.5f);
        if (s.kind == Kind.Ledge)
        {
            ForestBuildKit.Nature(h, "statue_columnDamaged", new Vector3(-half + 0.6f, top, len - 1.2f), 2.6f, 0f);
            ForestBuildKit.Nature(h, "statue_block", new Vector3(half - 0.8f, top, len - 2f), 1f, 20f);
        }
    }

    private static void BuildCheckpoint(int order, Vector3 center, float yaw, float half, float top)
    {
        Transform h = Holder($"Checkpoint {order}", center + Vector3.up * (top + 0.05f), yaw);
        // The trigger sits on the holder so its position / facing are the respawn point.
        var box = h.gameObject.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.center = Vector3.up * 1.5f;
        box.size = new Vector3(half * 2f, 3f, half * 2f);
        h.gameObject.layer = ForestBuildKit.IgnoreRaycast;
        ForestBuildKit.Box("Torch Post", h, new Vector3(-half + 0.3f, 0.7f, 0f), new Vector3(0.18f, 1.4f, 0.18f), m.wood, false);
        GameObject orb = ForestBuildKit.Primitive(PrimitiveType.Sphere, "Checkpoint Orb", h, new Vector3(-half + 0.3f, 1.6f, 0f),
            Vector3.one * 0.4f, Quaternion.identity, m.plate);
        h.gameObject.AddComponent<VineCheckpoint>().Configure(order, orb.GetComponent<Renderer>());
    }

    // Vine hanging from a branch of a big tree that grows from the canyon floor on one side.
    private static void BuildVine(int n, Vector3 anchorAt, float yaw, float length, float height, float side)
    {
        Transform anchor = Holder($"Vine {n:00}", new Vector3(anchorAt.x, height, anchorAt.z), yaw);
        float reach = 6.5f;
        ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Branch", anchor, new Vector3(side * reach * 0.5f, 0.2f, 0f),
            new Vector3(0.45f, reach * 0.5f, 0.45f), Quaternion.Euler(0f, 0f, 90f), m.wood);
        ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Tree Trunk", anchor, new Vector3(side * reach, (CanyonBottom - height + 4f) * 0.5f, 0f),
            new Vector3(1.5f, (height + 4f - CanyonBottom) * 0.5f, 1.5f), Quaternion.identity, m.wood);
        ForestBuildKit.Nature(anchor, "tree_palmTall", new Vector3(side * reach, 3.5f, 0f), ForestBuildKit.R(5f, 7f));
        ForestBuildKit.Nature(anchor, "hanging_moss", new Vector3(side * 1.5f, -0.4f, 0f), 1.2f, 90f);
        var swing = ForestBuildKit.New("Swing", anchor);
        ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Rope", swing.transform, new Vector3(0f, -length * 0.5f, 0f),
            new Vector3(0.11f, length * 0.5f, 0.11f), Quaternion.identity, m.vine);
        for (float a = 0.8f; a < length - 0.3f; a += 0.9f)
            ForestBuildKit.Primitive(PrimitiveType.Cube, "Leaf", swing.transform, new Vector3(0.08f, -a, 0.05f),
                new Vector3(0.32f, 0.04f, 0.22f), Quaternion.Euler(0f, a * 70f, 25f), m.leaf);
        ForestBuildKit.Primitive(PrimitiveType.Sphere, "Knot", swing.transform, new Vector3(0f, -length, 0f),
            Vector3.one * 0.3f, Quaternion.identity, m.vine);
        anchor.gameObject.AddComponent<VineRope>().Configure(length, swing.transform);
    }

    // Rock walls on both sides and the river at the bottom, piece by piece along the path.
    private static void BuildCanyonWalls()
    {
        Transform walls = ForestBuildKit.New("Canyon", root).transform;
        for (int i = 0; i + 1 < path.Count; i++)
        {
            Vector3 a = path[i], b = path[i + 1];
            a.y = b.y = 0f;
            Vector3 d = b - a;
            if (d.magnitude < 0.5f) continue;
            float yaw = Quaternion.LookRotation(d).eulerAngles.y;
            var h = ForestBuildKit.New($"Canyon {i:00}", walls);
            h.transform.localPosition = (a + b) * 0.5f;
            h.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            float len = d.magnitude * 0.5f + 1.5f;
            foreach (float side in new[] { -1f, 1f })
            {
                float x = side * WallOffset;
                ForestBuildKit.Slab("Wall", h.transform, x - 2f, x + 2f, -len, len, CanyonBottom, 8f + (i % 3), m.rock);
                ForestBuildKit.Nature(h.transform, "tree_palmTall", new Vector3(x + side * 1f, 8f + (i % 3), ForestBuildKit.R(-len, len)), ForestBuildKit.R(6f, 9f));
                if (ForestBuildKit.Random.NextDouble() < 0.6)
                    ForestBuildKit.Nature(h.transform, "hanging_moss", new Vector3(x - side * 2.05f, ForestBuildKit.R(1f, 6f), ForestBuildKit.R(-len, len)),
                        ForestBuildKit.R(2f, 3.5f), side < 0 ? 90f : -90f);
            }
            ForestBuildKit.Slab("River", h.transform, -WallOffset, WallOffset, -len, len, CanyonBottom + 1.4f, CanyonBottom + 1.6f, m.water, false);
            if (ForestBuildKit.Random.NextDouble() < 0.5)
                ForestBuildKit.Nature(h.transform, "rock_tallA", new Vector3(ForestBuildKit.R(-7f, 7f), CanyonBottom + 1.5f, 0f), ForestBuildKit.R(3f, 6f));
        }
    }
}
