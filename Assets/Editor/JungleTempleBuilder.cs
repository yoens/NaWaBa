using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class JungleTempleBuilder
{
    public const string Path="Assets/Scenes/Prototype/Proto_JungleTemple.unity";
    private const string LayoutPath="Assets/Scenes/Prototype/JungleTempleLayout.asset";
    private const string Root="Jungle Temple (built)";
    [MenuItem("NaWaBa/정글 신전 만들기")]
    private static void Menu()
    {
        if(EditorApplication.isPlaying || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        bool exists=AssetDatabase.LoadAssetAtPath<SceneAsset>(Path)!=null;
        if(exists && !EditorUtility.DisplayDialog("정글 신전","프로토타입의 신전 생성물을 다시 만들까요? Undo 한 번으로 되돌릴 수 있습니다.","만들기","취소")) return;
        var scene=Open();Build(scene);
        Selection.activeGameObject=ForestBuildKit.FindRoot(scene,Root);
    }

    private static void EnsureFile()
    {
        if(AssetDatabase.LoadAssetAtPath<SceneAsset>(Path)==null &&
            !AssetDatabase.CopyAsset("Assets/Scenes/Stage3/Stage_Vault.unity",Path))
            throw new System.InvalidOperationException("Cannot copy the vault rig.");
    }
    private static Scene Open(){EnsureFile();return EditorSceneManager.OpenScene(Path);}
    public static void CreateFirst()
    {
        if(AssetDatabase.LoadAssetAtPath<SceneAsset>(Path)!=null) return;
        EnsureFile();
        var scene=EditorSceneManager.OpenScene(Path,OpenSceneMode.Additive);
        var previous=SceneManager.GetActiveScene();
        try{SceneManager.SetActiveScene(scene);Build(scene);}
        finally{SceneManager.SetActiveScene(previous);EditorSceneManager.CloseScene(scene,true);}
    }
    [MenuItem("NaWaBa/프로토타입/정글 신전 열기")]
    private static void OpenPrototype()
    {
        if(EditorApplication.isPlaying || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())return;
        CreateFirst(); EditorSceneManager.OpenScene(Path);
    }
    // An opt-in scene entry lets matching player builds load the prototype by name.
    // It stays outside the region list and does not change world-map progression.
    [MenuItem("NaWaBa/프로토타입/정글 신전 테스트 빌드에 포함")]
    private static void IncludeForPlaytest()
    {
        CreateFirst();
        var scenes=new System.Collections.Generic.List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        int index=scenes.FindIndex(s=>s.path==Path);
        if(index<0) scenes.Add(new EditorBuildSettingsScene(Path,true));
        else scenes[index].enabled=true;
        EditorBuildSettings.scenes=scenes.ToArray();
    }
    [MenuItem("NaWaBa/프로토타입/플레이 중인 방에서 정글 신전 시작")]
    private static void EnterFromLobby()
    {
        if(!EditorApplication.isPlaying || GameSession.IsGamePlayer) return;
        if(SceneManager.GetActiveScene().name!=GameHostNet.LobbyScene) return;
        RunRecord.BeginRun();
        EditorSceneManager.LoadSceneInPlayMode(Path,new LoadSceneParameters(LoadSceneMode.Single));
    }
    private static void Build(Scene scene)
    {
        var layout=AssetDatabase.LoadAssetAtPath<JungleTempleLayout>(LayoutPath);
        if(layout==null)
        {
            layout=ScriptableObject.CreateInstance<JungleTempleLayout>();layout.SetDefaults();
            AssetDatabase.CreateAsset(layout,LayoutPath);
        }
        Undo.IncrementCurrentGroup();
        int group=Undo.GetCurrentGroup();const string label="Build jungle temple";Undo.SetCurrentGroupName(label);
        string previous=ForestBuildKit.UndoName;ForestBuildKit.UndoName=label;
        try
        {
            ClimbActorController actor=null;
            foreach(var obj in scene.GetRootGameObjects())
            {
                if(obj.name==Root || obj.name=="RuinVault (built)") {Undo.DestroyObjectImmediate(obj);continue;}
                var old=obj.GetComponentInChildren<VaultStageController>(true);
                if(old!=null) Undo.DestroyObjectImmediate(old);
                if(obj.TryGetComponent<ClimbActorController>(out var found))actor=found;
            }
            if(actor==null)throw new System.InvalidOperationException("No player in prototype scene.");
            var root=ForestBuildKit.New(Root,null);
            root.transform.rotation=Quaternion.Euler(0,actor.transform.eulerAngles.y,0);
            root.transform.position=actor.transform.position+root.transform.forward*5-Vector3.up*.06f;
            var view=Undo.AddComponent<JungleTempleView>(root);view.layout=layout;
            Undo.AddComponent<JungleTempleStage>(root);
            var camera=Object.FindFirstObjectByType<ClimbCameraController>();
            foreach(var obj in scene.GetRootGameObjects())
                if(obj.TryGetComponent<ClimbCameraController>(out camera)){
                    var so=new SerializedObject(camera);so.FindProperty("minPitch").floatValue=-62;so.ApplyModifiedProperties();break;
                }
            foreach(var s in layout.devices)
            {
                var g=ForestBuildKit.New(s.kind+" "+s.index,root.transform);g.transform.localPosition=s.position;
                Undo.AddComponent<TempleInteractable>(g).station=s;
            }
            var m=ForestBuildKit.Mats.Load();
            void Box(string name,Vector3 at,Vector3 size,Material mat,bool solid=true)=>
                ForestBuildKit.Box(name,root.transform,at,size,mat,solid);
            for(int i=0;i<layout.rooms.Length;i++)
            {
                var room=layout.rooms[i];float x=room.center.x,z=room.center.y,w=room.size.x,d=room.size.y;
                Box(room.name+" floor",new Vector3(x,-.3f,z),new Vector3(w,.6f,d),m.stone);
                // Each side has a central opening or two openings where the hub meets the northern chambers.
                for(int side=0;side<4;side++)
                {
                    bool alongX=side%2==0;float span=alongX?w:d;
                    float start=(alongX?x:z)-span*.5f,end=start+span;
                    float at=alongX?z+(side==0?d:-d)*.5f:x+(side==1?w:-w)*.5f;
                    void Wall(float from,float to)
                    {
                        if(to<=from)return;
                        float mid=(from+to)*.5f;
                        Box("Moss stone wall",alongX?new Vector3(mid,2.9f,at):new Vector3(at,2.9f,mid),
                            alongX?new Vector3(to-from,5.8f,.35f):new Vector3(.35f,5.8f,to-from),m.stoneDark);
                    }
                    if(i==4 && side==0){Wall(start,-7.2f);Wall(-2.8f,4.4f);Wall(9.6f,end);continue;}
                    float gap=float.NaN,half=2.2f;
                    if(i==0 && side==0 || i==4 && side==2)gap=0;
                    if(i==1 && side==1 || i==2 && side==3 || i==4 && (side==1||side==3))gap=16;
                    if(i==3 && side==2)gap=-5;
                    if(i==5 && side==2){gap=7;half=2.6f;}
                    if(float.IsNaN(gap))Wall(start,end);else{Wall(start,gap-half);Wall(gap+half,end);}
                }
                if(i!=5)
                {
                    for(int j=0;j<4;j++)
                    {
                        float px=x+(j%2==0?-1:1)*(w*.5f-1.25f),pz=z+(j<2?-1:1)*(d*.5f-1.25f);
                        Box("Carved pillar",new Vector3(px,2.5f,pz),new Vector3(.8f,5,.8f),m.stone);
                        Box("Moss capital",new Vector3(px,4.9f,pz),new Vector3(1.45f,.35f,1.45f),m.moss);
                        ForestBuildKit.Nature(root.transform,"tree_palmShort",new Vector3(px+.25f,0,pz),3.2f,j*81);
                    }
                    ForestBuildKit.Lamp(root.transform,new Vector3(x,4,z),new Color(1,.88f,.65f),14,4);
                    // Stone ceiling beams leave daylight and a real opening over the mirrors.
                    for(int j=-1;j<=1;j++) Box("Lintel",new Vector3(x+j*w*.36f,5.93f,z),new Vector3(.65f,.36f,d),m.stoneDark,false);
                }
                else for(float arch=z-d*.5f+5;arch<z+d*.5f;arch+=12)
                {
                    for(int k=-1;k<=1;k+=2) Box("Exit pillar",new Vector3(x+k*2.65f,2.25f,arch),new Vector3(.62f,4.5f,.85f),m.stone);
                    Box("Exit arch",new Vector3(x,4.65f,arch),new Vector3(w,.58f,1),m.moss,false);
                }
            }
            EditorSceneManager.MarkSceneDirty(scene);
            if(!EditorSceneManager.SaveScene(scene))throw new System.InvalidOperationException("Cannot save prototype.");
        }
        finally{ForestBuildKit.UndoName=previous;Undo.CollapseUndoOperations(group);}
    }
}
