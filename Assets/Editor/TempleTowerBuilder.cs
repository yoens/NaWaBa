using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Prototype B of the jungle temple (NAWABA_SPEC_JungleTemple.md): a hub with a watchtower in the
// middle, the guardian and water chambers roofed (their clues painted on top), the light chamber
// open toward the hub over a low wall, the sealed exit gallery to the north.
// The scene stays outside the region list, like the first prototype.
public static class TempleTowerBuilder
{
    public const string Path = "Assets/Scenes/Prototype/" + TempleTowerStage.PrototypeScene + ".unity";
    private const string LayoutPath = "Assets/Scenes/Prototype/JungleTempleLayout_B.asset";
    private const string Root = "Jungle Temple B (built)";
    private const string Title = "정글 신전 B (전망탑)";

    [MenuItem("NaWaBa/프로토타입/정글 신전 B (전망탑) 만들기")]
    private static void Menu()
    {
        if (EditorApplication.isPlaying || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        bool exists = AssetDatabase.LoadAssetAtPath<SceneAsset>(Path) != null;
        if (exists && !EditorUtility.DisplayDialog(Title,"프로토타입의 신전 생성물을 다시 만들까요? Undo 한 번으로 되돌릴 수 있습니다.","만들기","취소")) return;
        if (!exists && !AssetDatabase.CopyAsset("Assets/Scenes/Stage3/Stage_Vault.unity",Path))
        {
            EditorUtility.DisplayDialog(Title,"Stage_Vault 씬을 복사하지 못했습니다.","확인");
            return;
        }
        var scene = EditorSceneManager.OpenScene(Path);
        Build(scene);
        Selection.activeGameObject = ForestBuildKit.FindRoot(scene,Root);
    }

    [MenuItem("NaWaBa/프로토타입/정글 신전 B (전망탑) 테스트 빌드에 포함")]
    private static void IncludeForPlaytest()
    {
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(Path) == null)
        {
            EditorUtility.DisplayDialog(Title,"먼저 'NaWaBa/프로토타입/정글 신전 B (전망탑) 만들기'를 실행하세요.","확인");
            return;
        }
        var scenes = new System.Collections.Generic.List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        int index = scenes.FindIndex(s => s.path == Path);
        if (index < 0) scenes.Add(new EditorBuildSettingsScene(Path,true));
        else scenes[index].enabled = true;
        EditorBuildSettings.scenes = scenes.ToArray();
    }

    [MenuItem("NaWaBa/프로토타입/플레이 중인 방에서 정글 신전 B 시작")]
    private static void EnterFromLobby()
    {
        if (!EditorApplication.isPlaying || GameSession.IsGamePlayer) return;
        if (SceneManager.GetActiveScene().name != GameHostNet.LobbyScene) return;
        RunRecord.BeginRun();
        EditorSceneManager.LoadSceneInPlayMode(Path,new LoadSceneParameters(LoadSceneMode.Single));
    }

    // The forest's last game (숲 4) becomes this temple: Stage_Vault keeps its place in the region,
    // its player, camera and UI; the old picture vault is replaced and the escape gallery ends
    // at the forest treasure (open -> carry-home shot -> region result).
    private const string VaultPath = "Assets/Scenes/Stage3/Stage_Vault.unity";
    [MenuItem("NaWaBa/숲 보물방을 정글 신전 B로 바꾸기 (Stage_Vault)")]
    private static void ApplyToVault()
    {
        if (EditorApplication.isPlaying || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(VaultPath) == null)
        {
            EditorUtility.DisplayDialog(Title,"Stage_Vault 씬이 없습니다.","확인");
            return;
        }
        if (!EditorUtility.DisplayDialog(Title,
            "Stage_Vault의 그림 퍼즐 보물방(RuinVault)을 지우고 정글 신전 B(전망탑)로 바꿉니다.\n" +
            "회랑 끝에 보물상자가 생기고, 숲 지역의 마지막 게임으로 이어집니다. 씬을 저장합니다(git으로 되돌릴 수 있음).",
            "바꾸기","취소")) return;
        var scene = EditorSceneManager.OpenScene(VaultPath);
        Build(scene,true);
        Selection.activeGameObject = ForestBuildKit.FindRoot(scene,Root);
    }

    private static void TreasureAtGalleryEnd(Transform root, TempleTowerStage stage)
    {
        var go = ForestBuildKit.New("Temple Treasure",root);
        go.transform.localPosition = new Vector3(8,0,146.6f);
        Transform chest = null;
        GameObject chestPrefab = ForestBuildKit.Kit(ForestBuildKit.PlatformerFolder,"chest");
        if (chestPrefab != null)
        {
            Bounds b = ForestBuildKit.Measure(chestPrefab);
            var holder = ForestBuildKit.New("Chest",go.transform);
            ForestBuildKit.Place(holder.transform,chestPrefab,Vector3.zero,180f,1.1f / Mathf.Max(.01f,b.size.y));
            chest = holder.transform;
            var solid = ForestBuildKit.New("Chest Collider",holder.transform);
            solid.layer = ForestBuildKit.GroundLayer;
            var box = solid.AddComponent<BoxCollider>();
            box.center = Vector3.up * .55f; box.size = new Vector3(1.4f,1.1f,1f);
        }
        else Debug.LogWarning("[Temple B] chest prefab not found: the treasure has only its glow.");
        // Top 1.5 cm above the floor (no z-fighting).
        ForestBuildKit.Box("Pedestal",go.transform,new Vector3(0,-.035f,0),new Vector3(2.4f,.1f,2.4f),m.gold,false);
        var fx = TreasureFxBuilder.Add(go,chest,ForestBuildKit.UndoName);
        var so = new SerializedObject(stage);
        so.FindProperty("treasure").objectReferenceValue = fx;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void Build(Scene scene, bool inRegion = false)
    {
        var layout = AssetDatabase.LoadAssetAtPath<JungleTempleLayout>(LayoutPath);
        if (layout == null)
        {
            layout = ScriptableObject.CreateInstance<JungleTempleLayout>();
            AssetDatabase.CreateAsset(layout,LayoutPath);
        }
        // The plan is code (TempleTowerView.Fill): every build writes it again.
        TempleTowerView.Fill(layout); EditorUtility.SetDirty(layout);
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup(); const string label = "Build jungle temple B";
        Undo.SetCurrentGroupName(label);
        string previous = ForestBuildKit.UndoName; ForestBuildKit.UndoName = label;
        try
        {
            ClimbActorController actor = null;
            foreach (var obj in scene.GetRootGameObjects())
            {
                if (obj.name == Root || obj.name == "RuinVault (built)" || obj.name == "Jungle Temple (built)") { Undo.DestroyObjectImmediate(obj); continue; }
                var old = obj.GetComponentInChildren<VaultStageController>(true);
                if (old != null) Undo.DestroyObjectImmediate(old);
                if (obj.TryGetComponent<ClimbActorController>(out var found)) actor = found;
                else if (actor == null) actor = obj.GetComponentInChildren<ClimbActorController>(true);
            }
            if (actor == null) throw new System.InvalidOperationException("No player in the prototype scene.");

            var root = ForestBuildKit.New(Root,null);
            root.transform.rotation = Quaternion.Euler(0,actor.transform.eulerAngles.y,0);
            // The player starts in the vine-gate court, 3 m in.
            root.transform.position = actor.transform.position - root.transform.forward * 3 - Vector3.up * .06f;
            var view = Undo.AddComponent<TempleTowerView>(root); view.layout = layout;
            m = Golden();
            view.looks = new TempleTowerView.Looks {
                stone = m.stone, stoneDark = m.stoneDark, moss = m.moss, wood = m.wood, water = m.water, gold = m.gold,
                rope = ClimbCourseBuilder.MaterialAsset("TempleRope",new Color(.72f,.58f,.36f)),
                log = ForestBuildKit.Kit(ForestBuildKit.NatureFolder,"log_large") };
            var stage = Undo.AddComponent<TempleTowerStage>(root);
            foreach (var obj in scene.GetRootGameObjects())
            {
                var camera = obj.GetComponentInChildren<ClimbCameraController>(true);
                if (camera == null) continue;
                var so = new SerializedObject(camera);
                var pitch = so.FindProperty("minPitch");
                if (pitch != null) { pitch.floatValue = -70; so.ApplyModifiedProperties(); }
                break;
            }
            foreach (var s in layout.devices)
            {
                var g = ForestBuildKit.New(s.kind + " " + s.index,root.transform); g.transform.localPosition = s.position;
                Undo.AddComponent<TempleTowerDevice>(g).station = s;
            }
            BuildShell(root.transform,layout);
            if (inRegion) TreasureAtGalleryEnd(root.transform,stage);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new System.InvalidOperationException("Cannot save the prototype.");
        }
        finally { ForestBuildKit.UndoName = previous; Undo.CollapseUndoOperations(group); }
    }

    // ---------- stone shell ----------

    private static ForestBuildKit.Mats m;
    // The golden temple: honey sandstone, darker gilded stone and polished gold leaf
    // (own material assets, the forest ruin materials stay as they are).
    private static ForestBuildKit.Mats Golden()
    {
        var g = ForestBuildKit.Mats.Load();
        g.stone = Tuned("TempleGoldStone",new Color(.82f,.66f,.38f),.15f,.25f);
        g.stoneDark = Tuned("TempleGoldStoneDark",new Color(.5f,.37f,.2f),.1f,.2f);
        g.gold = Tuned("TempleGoldLeaf",new Color(1f,.76f,.28f),.85f,.72f);
        return g;
    }
    private static Material Tuned(string name, Color color, float metallic, float smooth)
    {
        var mat = ClimbCourseBuilder.MaterialAsset(name,color);
        if (mat == null) return null;
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic",metallic);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness",smooth);
        EditorUtility.SetDirty(mat);
        return mat;
    }
    private static Transform parent;
    private static GameObject Box(string name, Vector3 at, Vector3 size, Material mat, bool solid = true) =>
        ForestBuildKit.Box(name,parent,at,size,mat,solid);

    // A wall along x (alongX) or z at 'at', from 'from' to 'to', leaving 4.4 m doorways at 'gaps'.
    private static void Wall(bool alongX, float at, float from, float to, float height, params float[] gaps)
    {
        float start = from;
        System.Array.Sort(gaps);
        foreach (float gap in gaps) { Piece(alongX,at,start,gap - 2.2f,height); start = gap + 2.2f; }
        Piece(alongX,at,start,to,height);
    }
    private static void Piece(bool alongX, float at, float from, float to, float height)
    {
        if (to - from < .05f) return;
        float mid = (from + to) * .5f, len = to - from;
        Box(height < 2 ? "Low parapet" : "Moss stone wall",
            alongX ? new Vector3(mid,height * .5f,at) : new Vector3(at,height * .5f,mid),
            alongX ? new Vector3(len,height,.35f) : new Vector3(.35f,height,len),height < 2 ? m.stone : m.stoneDark);
    }
    private static void Floor(JungleTempleLayout.Hall h) =>
        Box(h.name + " floor",new Vector3(h.center.x,-.3f,h.center.y),new Vector3(h.size.x,.6f,h.size.y),m.stone);

    private static void BuildShell(Transform root, JungleTempleLayout layout)
    {
        m = Golden(); parent = root;
        float H = TempleTowerView.WallHeight;
        var r = layout.rooms;
        foreach (var h in r) if (h.name != "Water chamber") Floor(h);
        // Water chamber: an entrance ledge (x 12..14) and a pool basin over the rest; the pools,
        // rafts, window walls and the far landing are made at run time (they follow the seed).
        float pf = TempleTowerView.PoolFloor, pw = TempleTowerView.PoolWest;
        Box("Water ledge floor",new Vector3((12 + pw) * .5f,-.3f,24),new Vector3(pw - 12,.6f,16),m.stone);
        Box("Pool bottom",new Vector3((pw + 32) * .5f,pf - .3f,24),new Vector3(32 - pw,.6f,16),m.stoneDark);
        Box("Ledge face",new Vector3(pw - .15f,pf * .5f,24),new Vector3(.3f,-pf,16),m.stone);
        Box("Pool side",new Vector3((pw + 32) * .5f,pf * .5f,15.85f),new Vector3(32 - pw,-pf,.3f),m.stone);
        Box("Pool side",new Vector3((pw + 32) * .5f,pf * .5f,32.15f),new Vector3(32 - pw,-pf,.3f),m.stone);
        Box("Pool side",new Vector3(32.15f,pf * .5f,24),new Vector3(.3f,-pf,16),m.stone);

        // Court (z 0..12): its north side is the hub's south wall.
        Wall(false,-7,0,12,H); Wall(false,7,0,12,H); Wall(true,0,-7,7,H);
        // Hub (x -12..12, z 12..36): doors south (court), west (A), east (B); to the north a low
        // wall over the light chamber, then the sealed exit door.
        Wall(true,12,-12,12,H,0);
        Wall(false,-12,12,36,H,24); Wall(false,12,12,36,H,24);
        // Low wall toward the light chamber; its doorway is clear of the sun disc at x -4.
        Wall(true,36,-12,4,1.2f,-9.5f);
        Piece(true,36,4,5.8f,H); Piece(true,36,10.2f,12,H);
        Box("Seal lintel",new Vector3(8,H - .4f,36),new Vector3(4.4f,.8f,.5f),m.stoneDark);
        // Guardian chamber A and water chamber B (x 12..32 each side, z 16..32), roofed.
        foreach (int side in new[]{-1,1})
        {
            float outer = side * 32, cx = side * 22;
            Wall(false,outer,16,32,H); Wall(true,16,side < 0 ? -32 : 12,side < 0 ? -12 : 32,H); Wall(true,32,side < 0 ? -32 : 12,side < 0 ? -12 : 32,H);
            Box(side < 0 ? "Guardian roof" : "Water roof",new Vector3(cx,(TempleTowerView.RoofBottom + TempleTowerView.RoofTop) * .5f,24),
                new Vector3(19.65f,TempleTowerView.RoofTop - TempleTowerView.RoofBottom,15.65f),m.stone);
            // The hub wall between z 12..16 / 32..36 closes the corners of the hub.
        }
        // Light chamber C (x -12..4, z 36..52): open sky, low wall toward the hub.
        Wall(false,-12,36,52,H); Wall(false,4,36,52,H); Wall(true,52,-12,4,H);
        // Escape gallery (x 5..11, z 36..148).
        Wall(false,5,36,148,4.5f); Wall(false,11,36,148,4.5f); Wall(true,148,5,11,4.5f);
        for (float z = 42; z < 148; z += 12)
        {
            for (int k = -1; k <= 1; k += 2) Box("Exit pillar",new Vector3(8 + k * 2.65f,2.25f,z),new Vector3(.62f,4.5f,.85f),m.stone);
            Box("Exit arch",new Vector3(8,4.65f,z),new Vector3(6,.58f,1),m.moss,false);
        }

        BuildTower(root);
        BuildGreatTemple(root);

        // Hub corner pillars and planting; court lamp.
        foreach (var c in new[]{new Vector2(-10.6f,13.4f),new Vector2(10.6f,13.4f),new Vector2(-10.6f,34.6f)})
        {
            Box("Carved pillar",new Vector3(c.x,2.6f,c.y),new Vector3(.8f,5.2f,.8f),m.stone);
            Box("Moss capital",new Vector3(c.x,5.3f,c.y),new Vector3(1.4f,.35f,1.4f),m.moss);
        }
        foreach (var c in new[]{new Vector2(-5.6f,1.4f),new Vector2(5.6f,1.4f),new Vector2(-30.6f,30.6f),new Vector2(30.6f,30.6f),new Vector2(-10.6f,50.6f)})
            ForestBuildKit.Nature(root,"tree_palmShort",new Vector3(c.x,0,c.y),3.2f);
        Dress(root);
    }

    // ---------- the great temple around everything ----------
    // Walls 24 m high round x -34..34, z -3..56 under one ceiling; a skylight over the sun disc of
    // the light chamber is the only daylight. Pilasters and beams give the hall its scale; the
    // sconces (their fire comes at run time, TempleTowerAtmosphere) sit on brackets.
    private const float HallW = 34, HallS = -3, HallN = 56, HallH = TempleTowerView.CeilingY;
    private static void BuildGreatTemple(Transform root)
    {
        float midZ = (HallS + HallN) * .5f, lenZ = HallN - HallS;
        for (int k = -1; k <= 1; k += 2)
            Box("Great wall",new Vector3(k * (HallW + .5f),HallH * .5f,midZ),new Vector3(1,HallH,lenZ + 2),m.stoneDark);
        Box("Great wall",new Vector3(0,HallH * .5f,HallS - .5f),new Vector3(HallW * 2 + 2,HallH,1),m.stoneDark);
        // North wall with the escape gallery's mouth (x 5..11, 4.6 high).
        Box("Great wall",new Vector3((-HallW + 5) * .5f,HallH * .5f,HallN + .5f),new Vector3(HallW + 5,HallH,1),m.stoneDark);
        Box("Great wall",new Vector3((11 + HallW) * .5f,HallH * .5f,HallN + .5f),new Vector3(HallW - 11,HallH,1),m.stoneDark);
        Box("Great wall",new Vector3(8,(4.6f + HallH) * .5f,HallN + .5f),new Vector3(6,HallH - 4.6f,1),m.stoneDark);
        // Ceiling with the skylight.
        Vector3 sun = TempleTowerView.GridPoint(TempleTowerState.Source); float h0 = sun.z - 1.5f, h1 = sun.z + 1.5f, w0 = sun.x - 1.5f, w1 = sun.x + 1.5f;
        float cy = HallH + .5f;
        Box("Ceiling",new Vector3(0,cy,(HallS + h0) * .5f),new Vector3(HallW * 2,1,h0 - HallS),m.stoneDark);
        Box("Ceiling",new Vector3(0,cy,(h1 + HallN) * .5f),new Vector3(HallW * 2,1,HallN - h1),m.stoneDark);
        Box("Ceiling",new Vector3((-HallW + w0) * .5f,cy,sun.z),new Vector3(w0 + HallW,1,3),m.stoneDark);
        Box("Ceiling",new Vector3((w1 + HallW) * .5f,cy,sun.z),new Vector3(HallW - w1,1,3),m.stoneDark);
        // Skylight frame.
        Box("Skylight rim",new Vector3(sun.x,HallH - .2f,h0 - .2f),new Vector3(3.8f,.4f,.4f),m.gold,false);
        Box("Skylight rim",new Vector3(sun.x,HallH - .2f,h1 + .2f),new Vector3(3.8f,.4f,.4f),m.gold,false);
        Box("Skylight rim",new Vector3(w0 - .2f,HallH - .2f,sun.z),new Vector3(.4f,.4f,3),m.gold,false);
        Box("Skylight rim",new Vector3(w1 + .2f,HallH - .2f,sun.z),new Vector3(.4f,.4f,3),m.gold,false);
        // Beams across the ceiling and pilasters on the long walls.
        for (float z = HallS + 5; z < HallN; z += 8)
        {
            if (Mathf.Abs(z - sun.z) < 2.5f) continue;
            Box("Ceiling beam",new Vector3(0,HallH - .6f,z),new Vector3(HallW * 2,1.2f,.9f),m.stone,false);
            for (int k = -1; k <= 1; k += 2)
            {
                Box("Pilaster",new Vector3(k * (HallW - .6f),HallH * .5f,z),new Vector3(1.2f,HallH,1.6f),m.stone,false);
                Box("Pilaster capital",new Vector3(k * (HallW - .8f),HallH - 1.6f,z),new Vector3(1.8f,.6f,2.2f),m.gold,false);
                Box("Pilaster foot",new Vector3(k * (HallW - .7f),.4f,z),new Vector3(1.5f,.8f,1.9f),m.gold,false);
            }
        }
        for (float x = -HallW + 6; x < HallW; x += 10)
            for (int k = 0; k < 2; k++)
                Box("Pilaster",new Vector3(x,HallH * .5f,k == 0 ? HallS + .6f : HallN - .6f),new Vector3(1.6f,HallH,1.2f),m.stone,false);
        // Gold friezes round the hall at two heights.
        foreach (float y in new[] { 7.5f, 19f })
        {
            for (int k = -1; k <= 1; k += 2)
                Box("Gold frieze",new Vector3(k * (HallW - .05f),y,(HallS + HallN) * .5f),new Vector3(.12f,.5f,HallN - HallS),m.gold,false);
            Box("Gold frieze",new Vector3(0,y,HallS + .05f),new Vector3(HallW * 2,.5f,.12f),m.gold,false);
            Box("Gold frieze",new Vector3((-HallW + 5) * .5f,y,HallN - .05f),new Vector3(HallW + 5,.5f,.12f),m.gold,false);
            Box("Gold frieze",new Vector3((11 + HallW) * .5f,y,HallN - .05f),new Vector3(HallW - 11,.5f,.12f),m.gold,false);
        }
        // Gold sun discs between the pilasters on the long walls.
        for (float z = HallS + 9; z < HallN - 2; z += 8)
            for (int k = -1; k <= 1; k += 2)
                ForestBuildKit.Box("Gold sun",parent,new Vector3(k * (HallW - .08f),13,z),new Vector3(.1f,2.2f,2.2f),m.gold,false).transform.localRotation = Quaternion.Euler(45,0,0);
        // A great carved face over the court, looking down at the start.
        Box("Temple face",new Vector3(0,15,HallS + .2f),new Vector3(9,8,.6f),m.gold,false);
        Box("Temple face brow",new Vector3(0,17.6f,HallS + .6f),new Vector3(9.4f,1.1f,.8f),m.stoneDark,false);
        for (int k = -1; k <= 1; k += 2) Box("Temple face eye",new Vector3(k * 2.1f,16.2f,HallS + .55f),new Vector3(1.8f,.9f,.2f),m.gold,false);
        Box("Temple face mouth",new Vector3(0,12.6f,HallS + .55f),new Vector3(3.6f,1.2f,.2f),m.stoneDark,false);
        // Escape gallery: a roofed tunnel beyond the hall.
        Box("Gallery roof",new Vector3(8,4.75f,(HallN + 148) * .5f),new Vector3(6.4f,.3f,148 - HallN),m.stoneDark);
        // Sconce brackets and fire baskets, lantern chains.
        foreach (var sc in TempleTowerAtmosphere.Sconces)
        {
            Vector3 n = sc.normal;
            var arm = Box("Sconce bracket",sc.at - n * .25f,n.x != 0 ? new Vector3(.5f,.12f,.14f) : new Vector3(.14f,.12f,.5f),m.stoneDark,false);
            Box("Sconce plate",sc.at - n * .03f + Vector3.up * .1f,n.x != 0 ? new Vector3(.06f,.6f,.4f) : new Vector3(.4f,.6f,.06f),m.stoneDark,false);
            ForestBuildKit.Scaled(root,"Assets/Prefabs/graveyard","fire-basket",sc.at - n * .45f - Vector3.up * .05f,.45f,0);
        }
        foreach (var at in TempleTowerAtmosphere.Lanterns)
        {
            Box("Lantern chain",new Vector3(at.x,(at.y + .6f + HallH) * .5f,at.z),new Vector3(.08f,HallH - at.y - .6f,.08f),m.stoneDark,false);
            ForestBuildKit.Scaled(root,"Assets/Prefabs/graveyard","lantern-glass",at - Vector3.up * .55f,1.1f,0);
        }
    }

    // Plants in the corners and vines on the walls, away from every device and clue
    // (decoration must never hide a puzzle).
    private static void Dress(Transform root)
    {
        ForestBuildKit.Random = new System.Random(7321);
        var plants = new (string name, float h, float x, float z)[] {
            ("plant_bushLarge",1.3f,-6.1f,11.2f), ("plant_bushLarge",1.2f,6.1f,11.2f), ("grass_large",.6f,-5.4f,6.5f), ("grass_large",.6f,5.6f,7.2f),
            ("plant_bushDetailed",1.1f,-11.1f,35.1f), ("mushroom_redGroup",.5f,-9.8f,35.2f), ("plant_flatShort",.7f,11.1f,12.9f),
            ("plant_bushLarge",1.3f,-31.1f,16.9f), ("plant_bushLarge",1.3f,-31.1f,31.1f), ("mushroom_tanGroup",.5f,-13.1f,31.2f), ("grass_leafsLarge",.8f,-13.2f,16.8f),
            ("plant_bushDetailed",1.1f,-11.2f,36.9f), ("plant_bushDetailed",1.1f,3.1f,51.1f), ("flower_yellowA",.5f,-11f,44f), ("grass_large",.6f,3.2f,37.2f),
            ("plant_flatShort",.7f,12.6f,16.6f), ("mushroom_redGroup",.5f,12.6f,31.4f),
            ("plant_bushSmall",.9f,-2.6f,13.2f), ("grass_leafs",.5f,4.9f,13.1f), ("flower_redA",.45f,-4.9f,18.3f) };
        foreach (var p in plants) ForestBuildKit.Nature(root,p.name,new Vector3(p.x,0,p.z),p.h);
        // Hanging vines on the upper walls: thin strands, never over a device's face.
        var spots = new (float x, float z, bool alongX, float side)[] {
            (-4.5f,0,true,1), (4.5f,0,true,1), (-12,17,false,-1), (-12,31,false,-1), (12,17,false,1), (12,31,false,1),
            (-32,20,false,1), (-32,28,false,1), (-10.6f,52,true,-1), (1.4f,52,true,-1), (-12,48,false,1), (4,48,false,-1) };
        foreach (var v in spots)
            for (int k = 0; k < 4; k++)
            {
                float len = ForestBuildKit.R(1.2f,2.8f), off = (k - 1.5f) * .35f + ForestBuildKit.R(-.08f,.08f);
                Vector3 at = v.alongX ? new Vector3(v.x + off,TempleTowerView.WallHeight - len * .5f,v.z + v.side * .2f)
                                      : new Vector3(v.x + v.side * .2f,TempleTowerView.WallHeight - len * .5f,v.z + off);
                Box("Hanging vine",at,new Vector3(.07f,len,.07f),m.vine,false);
            }
    }

    // Square tower (core x -3..3, z 21..27). One rope hangs over the south parapet: E at its foot
    // climbs to the top in one go, E beside it on the top slides down (TempleTowerStage).
    private static void BuildTower(Transform root)
    {
        float top = TempleTowerView.TowerTop;
        Vector3 c = TempleTowerView.TowerCentre;
        Box("Watchtower core",c + new Vector3(0,top * .5f,0),new Vector3(6,top,6),m.stoneDark);
        Box("Watchtower floor",c + new Vector3(0,top + .005f,0),new Vector3(6,.01f,6),m.sand,false);
        // Courses of lighter stone and a cornice give the core some depth.
        for (float y = 1.8f; y < top - .5f; y += 2.4f)
            Box("Tower course",c + new Vector3(0,y,0),new Vector3(6.24f,.22f,6.24f),m.stone,false);
        Box("Tower cornice",c + new Vector3(0,top - .18f,0),new Vector3(6.5f,.36f,6.5f),m.stone,false);
        Box("Tower plinth",c + new Vector3(0,.3f,0),new Vector3(6.6f,.6f,6.6f),m.stone);
        float y1 = top + .5f;
        // Parapet with a gap at the middle of the south side for the rope.
        Box("Tower parapet",c + new Vector3(0,y1,2.9f),new Vector3(6,1,.2f),m.moss);
        Box("Tower parapet",c + new Vector3(-2.05f,y1,-2.9f),new Vector3(1.9f,1,.2f),m.moss);
        Box("Tower parapet",c + new Vector3(2.05f,y1,-2.9f),new Vector3(1.9f,1,.2f),m.moss);
        Box("Tower parapet",c + new Vector3(2.9f,y1,0),new Vector3(.2f,1,6),m.moss);
        Box("Tower parapet",c + new Vector3(-2.9f,y1,0),new Vector3(.2f,1,6),m.moss);
        // Rope frame: two posts and a beam over the gap, the rope hanging down the south face.
        var rope = ClimbCourseBuilder.MaterialAsset("TempleRope",new Color(.72f,.58f,.36f));
        Vector3 r = TempleTowerView.RopeFoot;
        for (int k = -1; k <= 1; k += 2) Box("Rope post",c + new Vector3(k * 1,top + 1.1f,-2.85f),new Vector3(.24f,2.2f,.24f),m.wood,false);
        Box("Rope beam",c + new Vector3(0,top + 2.15f,-2.95f),new Vector3(2.4f,.26f,.3f),m.wood,false);
        var arm = Box("Rope arm",new Vector3(0,top + 2.15f,(r.z + c.z - 2.85f) * .5f),new Vector3(.22f,.22f,c.z - 2.85f - r.z + .3f),m.wood,false);
        Box("Pulley",new Vector3(0,top + 2.0f,r.z),new Vector3(.5f,.5f,.16f),m.stoneDark,false);
        var line = ForestBuildKit.Box("Climbing rope",root,new Vector3(0,(top + 1.9f + .35f) * .5f,r.z),new Vector3(.13f,top + 1.9f - .35f,.13f),rope,false);
        for (float y = 1.2f; y < top + 1.5f; y += .9f)
            ForestBuildKit.Box("Rope knot",line.transform.parent,new Vector3(0,y,r.z),new Vector3(.24f,.16f,.24f),rope,false);
        for (int k = 0; k < 3; k++)
            ForestBuildKit.Box("Rope coil",root,new Vector3(.35f,.06f + k * .1f,r.z - .25f),new Vector3(.75f - k * .12f,.09f,.75f - k * .12f),rope,false);
    }
}
