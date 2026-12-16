using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class JungleTempleView : MonoBehaviour, IStageVisualSync, IClientHud
{
    public JungleTempleLayout layout;
    public TemplePuzzleState State { get; private set; }
    public TempleInteractable[] Devices { get; private set; }
    public bool ReplacesRelayedHud => false;
    private readonly Dictionary<int,Transform> bodies=new Dictionary<int,Transform>();
    private readonly Dictionary<int,Renderer> faces=new Dictionary<int,Renderer>();
    private readonly Transform[] mural=new Transform[4], bowls=new Transform[3], relief=new Transform[3], sigils=new Transform[4];
    private readonly List<Vector2Int> route=new List<Vector2Int>();
    private readonly List<Transform> rays=new List<Transform>();
    private readonly List<Transform> rubble=new List<Transform>();
    private Transform vines, seal, cistern, raft, floorSeal, eagle, shaft, halo, monkey, torchInHand, cover;
    private readonly Color stone=new Color(.28f,.34f,.31f), gold=new Color(1,.73f,.25f), water=new Color(.18f,.63f,.78f);
    private readonly Color flame=new Color(1,.39f,.08f);
    private static readonly string[] Beast={"재규어","뱀","독수리","원숭이"};
    private static readonly string[] Walls={"해","달","강","산"};
    public static readonly string[] Rooms={"덩굴 문","수호신의 방","물의 방","빛의 방","봉인 제단"};
    private int drawnRevision=-1, drawnSeed;
    private int lastSeenFocus=-2;
    private float renderedWater=1;
    private Transform runner;
    public string Capture()=>State?.Capture() ?? "";
    public void Apply(string data)
    {
        if(string.IsNullOrEmpty(data)) return;
        Ensure(); State.Apply(data); DrawState(true);
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Register() => StageVisualSync.Factories.Add(scene => {
        var view=SceneIndex.Get<JungleTempleView>(0);
        return view!=null && view.gameObject.scene==scene ? view : null;
    });
    private void Start() { Ensure(); DrawState(true); }

    private Transform Node(string label,Transform parent,Vector3 at)
    {
        var t=new GameObject(label).transform; t.SetParent(parent,false);t.localPosition=at;return t;
    }
    private Transform Shape(string label,Transform parent,Vector3 pos,Vector3 size,Color tint,
        PrimitiveType type=PrimitiveType.Cube,bool solid=false)
    {
        var go=GameObject.CreatePrimitive(type);go.name=label;go.transform.SetParent(parent,false);
        go.transform.localPosition=pos;go.transform.localScale=size;
        var col=go.GetComponent<Collider>();if(solid) go.layer=6; else if(col!=null){col.enabled=false;Destroy(col);}
        RuntimeMaterials.Paint(go.GetComponent<Renderer>(),tint);return go.transform;
    }
    private Transform Glyph(Transform parent,int id,Vector3 at,float size,Quaternion rotation)
    {
        var t=Shape("Carved relief",parent,at,Vector3.one*size,Color.white,PrimitiveType.Quad);
        t.localRotation=rotation;t.GetComponent<Renderer>().sharedMaterial=TempleGlyphs.Material(id);return t;
    }
    private void SetGlyph(Transform t,int id)=>t.GetComponent<Renderer>().sharedMaterial=TempleGlyphs.Material(id);
    private Transform Relief(Transform parent,int id,Vector3 at,float size)=>Glyph(parent,id,at,size,Quaternion.identity);
    private Transform Beam(string label,Vector3 a,Vector3 b,float width,Color tint)
    {
        var t=Shape(label,transform,(a+b)*.5f,new Vector3(width,width,Vector3.Distance(a,b)),tint);
        t.localRotation=Quaternion.LookRotation(b-a);return t;
    }

    public void Ensure()
    {
        if(State!=null) return;
        if (!GameSession.IsGamePlayer) RunRecord.BeginRunIfIdle();
        State=TemplePuzzleState.New(GameSession.IsGamePlayer ? 0 : RunRecord.RunSeed);
        Devices=GetComponentsInChildren<TempleInteractable>(true);
        foreach(var d in Devices)
        {
            var s=d.station;
            Transform t=Node(s.kind.ToString(),d.transform,Vector3.zero);
            bodies.Add(d.NetId,t);
            float size=s.size;
            if(s.kind==TempleDevice.Torch || s.kind==TempleDevice.Brazier)
            {
                Shape("Bowl",t,new Vector3(0,.48f,0),new Vector3(size,.5f,size),stone,PrimitiveType.Cylinder);
                if(s.kind==TempleDevice.Torch) Shape("Torch handle",t,new Vector3(0,.95f,0),new Vector3(.17f,1,.17f),gold);
                Shape("Fire",t,new Vector3(0,1.3f,0),new Vector3(.5f,.76f,.5f),flame,PrimitiveType.Sphere);
            }
            else if(s.kind==TempleDevice.Readable)
            {
                int n=s.index;
                if(n==0 || n==6) continue;
                if(n==1){ for(int i=0;i<3;i++) { relief[i]=Node("Scale marks",t,new Vector3((i-1)*1.5f,1,0)); } continue; }
                if(n==2){Relief(t,2,Vector3.up*1.3f,1.5f);continue;}
                var f=Relief(t,0,Vector3.up*1.45f,1.65f);
                if(n==4){ f.localPosition=Vector3.up*.08f;f.localRotation=Quaternion.Euler(90,0,0); }
                faces[d.NetId]=f.GetComponent<Renderer>();
                for(int i=0;i<n-2;i++) Shape("Dial index",t,new Vector3((i-(n-3)*.5f)*.32f,n==4?.09f:.49f,n==4?-1.1f:0),Vector3.one*.19f,gold,PrimitiveType.Sphere);
            }
            else if(s.kind==TempleDevice.Mirror)
            {
                Shape("Mirror pedestal",t,Vector3.up*.55f,new Vector3(.5f,1.1f,.5f),stone);
                Shape("Silver mirror",t,Vector3.up*1.5f,new Vector3(.14f,1.05f,1.55f),new Color(.67f,.9f,.98f));
                Shape("Mirror rim",t,Vector3.up*2.06f,new Vector3(.17f,.11f,1.65f),gold);
            }
            else if(s.kind==TempleDevice.Lever)
            {
                Shape("Sluice base",d.transform,Vector3.up*.33f,new Vector3(1.1f,.66f,1),stone);
                Shape("Handle",t,Vector3.up*.9f,new Vector3(.16f,1.5f,.16f),gold);
                Shape("Grip",t,Vector3.up*1.62f,new Vector3(.64f,.2f,.2f),stone);
            }
            else
            {
                int glyph=s.kind==TempleDevice.Hint ? 3 : s.index%4;
                float h=s.kind==TempleDevice.Statue ? 1.7f : 1.25f;
                Shape("Plinth",t,new Vector3(0,h*.48f,0),new Vector3(size,h,size),stone);
                var f=Relief(t,glyph,new Vector3(0,h,-size*.52f),size*1.35f);
                faces[d.NetId]=f.GetComponent<Renderer>();
                if(s.kind==TempleDevice.Statue)
                    Shape("Stone muzzle",t,new Vector3(0,h*.7f,-.83f),new Vector3(.43f,.29f,.84f),gold);
                if(s.kind==TempleDevice.Hint)
                    Shape("Upturned face",t,new Vector3(0,h+.25f,0),new Vector3(.38f,.62f,.38f),gold,PrimitiveType.Sphere);
            }
        }
        Vector3 a=Centre(1),b=Centre(2),c=Centre(3);
        for(int i=0;i<4;i++)
        {
            Vector3 heading=Quaternion.Euler(0,i*90,0)*Vector3.forward;
            Vector2 half=layout.rooms[1].size*.5f;
            Vector3 wall=a+heading*(i%2==0?half.y-.3f:half.x-.3f)+Vector3.up*3.6f;
            Glyph(transform,4+i,wall,2.2f,Quaternion.Euler(0,i*90,0));
            Vector3 top=a+new Vector3((i-1.5f)*2.25f,5.6f,1.7f);
            Quaternion down=Quaternion.Euler(-72,0,0);
            Glyph(transform,i,top,1.75f,down);
            mural[i]=Glyph(transform,4,top+new Vector3(0,-.3f,1.85f),1.6f,down);
            sigils[i]=Relief(transform,i,c+new Vector3((i-1.5f)*1.8f,2.3f,9.5f),1.65f);
        }
        for(int i=0;i<3;i++)
        {
            Vector3 pos=b+new Vector3(-5+i*5,0,.2f);
            Shape("Basin lip",transform,pos+Vector3.up*.16f,new Vector3(2.1f,.16f,2.1f),stone,PrimitiveType.Cylinder);
            bowls[i]=Shape("Water level",transform,pos,new Vector3(1.62f,.1f,1.62f),water,PrimitiveType.Cylinder);
            for(int k=0;k<3;k++)
                Shape("Gauge notch",transform,pos+new Vector3(.92f,.48f+k*.35f,0),new Vector3(.2f,.08f,.38f),gold);
            Vector3 lever=Local(TempleDevice.Lever,i);
            Beam("Deep channel",lever+Vector3.up*.06f,pos+Vector3.up*.06f,.17f,water);
            Beam("Shallow channel",lever+Vector3.up*.04f,b+new Vector3(-5+((i+1)%3)*5,.04f,.2f),.08f,water);
        }
        cistern=Shape("Draining tank",transform,Local(TempleDevice.Readable,4)+new Vector3(1.25f,.68f,0),new Vector3(5.8f,1.2f,3.8f),water);
        raft=Shape("Floating gangplank",transform,Local(TempleDevice.Tablet,1)+new Vector3(0,1.6f,-1.5f),new Vector3(2.4f,.22f,3.2f),new Color(.42f,.27f,.15f),PrimitiveType.Cube,true);
        Shape("Tablet ledge",transform,Local(TempleDevice.Tablet,1)+Vector3.up*.45f,new Vector3(2.6f,.9f,2),stone,PrimitiveType.Cube,true);
        floorSeal=Shape("Guardian trapdoor",transform,Local(TempleDevice.Tablet,0)+Vector3.up*.08f,new Vector3(2.4f,.16f,2.4f),stone);
        cover=Shape("Moving wall",transform,Local(TempleDevice.Readable,3)+new Vector3(0,1.4f,-.2f),new Vector3(2.1f,2.8f,.34f),stone);
        vines=Shape("Vine curtain",transform,new Vector3(0,2.3f,8),new Vector3(4.4f,4.6f,.65f),new Color(.2f,.39f,.17f),PrimitiveType.Cube,true);
        for(int i=0;i<8;i++) Shape("Twisted vine",vines,new Vector3((i-3.5f)*.12f,0,-.5f),new Vector3(.035f,1,.35f),new Color(.31f,.49f,.18f)).localRotation=Quaternion.Euler(0,0,(i%3-1)*8);
        seal=Shape("Sealed exit",transform,new Vector3(7,2.4f,24),new Vector3(5.4f,4.8f,.7f),stone,PrimitiveType.Cube,true);
        monkey=Glyph(transform,3,new Vector3(-3,5.65f,16),2.4f,Quaternion.Euler(-72,0,0));
        eagle=Relief(transform,2,Vector3.zero,2);
        shaft=Shape("Skylight beam",transform,Vector3.zero,new Vector3(.18f,4,.18f),gold);
        halo=Shape("Selected device",transform,Vector3.zero,Vector3.one*.26f,gold);
        torchInHand=Shape("Carried firebrand",transform,Vector3.zero,new Vector3(.16f,.72f,.16f),gold);
        for(int i=0;i<15;i++) rubble.Add(Shape("Falling masonry",transform,new Vector3(7+(i%2==0?-2.3f:2.3f),5,28+i*7),Vector3.one*(.38f+.12f*(i%3)),stone));
        runner=FindFirstObjectByType<ClimbActorController>()?.transform;
    }
    private Vector3 Centre(int room) {var p=layout.rooms[room].center;return new Vector3(p.x,0,p.y);}
    private Vector3 Local(TempleDevice k,int i)=>bodies[(int)k*10+i].parent.localPosition;
    private Vector3 GridPoint(Vector2Int v)=>Centre(3)+new Vector3(v.x*1.85f,1.5f,v.y*1.85f);
    private void DrawState(bool snap)
    {
        var s=State;
        if(s==null) return;
        if(drawnRevision!=s.revision || drawnSeed!=s.seed)
        {
            drawnRevision=s.revision;drawnSeed=s.seed;
            foreach(var d in Devices)
            {
                var st=d.station;int i=st.index;var body=bodies[d.NetId];
                switch(st.kind)
                {
                    case TempleDevice.Torch: body.gameObject.SetActive(s.Can(st.kind,i));break;
                    case TempleDevice.Brazier: body.GetChild(1).gameObject.SetActive(TemplePuzzleState.Has(s.fire,i));break;
                    case TempleDevice.Statue: body.localRotation=Quaternion.Euler(0,180+s.statues[i]*90,0);SetGlyph(mural[i],4+s.facing[i]);break;
                    case TempleDevice.Mirror:
                        d.transform.localPosition=st.position+GridPoint(s.MirrorCell(i))-Centre(3)-Vector3.up*1.5f;
                        body.localRotation=Quaternion.Euler(0,s.mirrors[i]*45,0);break;
                    case TempleDevice.Lever: body.localRotation=Quaternion.Euler(TemplePuzzleState.Has(s.valves,i)?35:-35,0,0);break;
                    case TempleDevice.Tablet: body.gameObject.SetActive(s.Can(st.kind,i));if(i==1) body.localPosition=Vector3.up*.92f;break;
                    case TempleDevice.Socket: body.localScale=Vector3.one*(TemplePuzzleState.Has(s.sockets,i)?1.4f:1);break;
                    case TempleDevice.Dial: faces[d.NetId].sharedMaterial=TempleGlyphs.Material(s.dials[i]);break;
                    case TempleDevice.Readable:
                        if(i>=3 && i<=5){body.gameObject.SetActive(s.Can(st.kind,i));faces[d.NetId].sharedMaterial=TempleGlyphs.Material(s.code[i-3]);}
                        break;
                }
            }
            for(int i=0;i<3;i++)
            {
                int goal=TemplePuzzleState.Level(s.waterMask,i),level=TemplePuzzleState.Level(s.valves,i);
                // Four outlines make an empty target distinguishable from a missing carving.
                if(relief[i].childCount==0)
                    for(int j=0;j<4;j++) Shape("Snake scale",relief[i],new Vector3(0,j*.32f,0),new Vector3(.72f,.21f,.21f),stone,PrimitiveType.Sphere);
                for(int j=0;j<4;j++) RuntimeMaterials.Paint(relief[i].GetChild(j).GetComponent<Renderer>(),j<goal?gold:stone);
                float h=.09f+level*.35f;var t=bowls[i]; t.localScale=new Vector3(1.62f,h*.5f,1.62f);var p=t.localPosition;p.y=.32f+h*.5f;t.localPosition=p;
            }
            if(monkey.childCount==0)
            {
                Relief(monkey,0,new Vector3(.95f,0,-.01f),.75f);
                for(int i=0;i<3;i++) Shape("Monkey tally",monkey,new Vector3(.65f+i*.21f,-.5f,-.03f),Vector3.one*.13f,gold);
            }
            SetGlyph(monkey.GetChild(0),s.trickAnswer);
            for(int i=0;i<3;i++) monkey.GetChild(i+1).gameObject.SetActive(i<=s.trickSlot);
            s.Trace(route,out int touched);
            for(int i=0;i<4;i++) sigils[i].gameObject.SetActive(TemplePuzzleState.Has(touched,i)||TemplePuzzleState.Has(s.solved,2));
            eagle.localPosition=GridPoint(s.Receiver);
            shaft.localPosition=GridPoint(route[0])+Vector3.up*2;
            for(int i=1;i<route.Count;i++)
            {
                if(rays.Count<i) rays.Add(Shape("Light ray",transform,Vector3.zero,Vector3.one,gold));
                var ray=rays[i-1];Vector3 a=GridPoint(route[i-1]),b=GridPoint(route[i]);
                ray.gameObject.SetActive(true);ray.localPosition=(a+b)*.5f;ray.localRotation=Quaternion.LookRotation(b-a);ray.localScale=new Vector3(.09f,.09f,Vector3.Distance(a,b));
            }
            for(int i=route.Count-1;i<rays.Count;i++) rays[i].gameObject.SetActive(false);
        }
        MoveGate(vines,s.fire==3?7:2.3f,snap); MoveGate(seal,s.exitOpen!=0?7:2.4f,snap);
        MoveGate(cover,TemplePuzzleState.Has(s.solved,0)?4.8f:1.4f,snap);
        MoveGate(floorSeal,TemplePuzzleState.Has(s.solved,0)?-.4f:.08f,snap);
        float target=TemplePuzzleState.Has(s.solved,1)?0:1;
        renderedWater=snap?target:Mathf.MoveTowards(renderedWater,target,Time.deltaTime*.7f);
        cistern.gameObject.SetActive(renderedWater>.02f);MoveGate(cistern,-.6f+1.28f*renderedWater,true);
        MoveGate(raft,.4f+1.2f*renderedWater,true);
        if(lastSeenFocus!=s.focus)
        {
            lastSeenFocus=s.focus;halo.gameObject.SetActive(bodies.ContainsKey(s.focus));
            if(halo.gameObject.activeSelf) halo.position=bodies[s.focus].parent.position+Vector3.up*2.45f;
        }
        halo.Rotate(0,Time.deltaTime*75,0);
        torchInHand.gameObject.SetActive(TemplePuzzleState.Has(s.bag,0));
        if(runner!=null && torchInHand.gameObject.activeSelf) torchInHand.position=runner.position+runner.right*.53f+Vector3.up*1.12f;
        foreach(var rock in rubble)
        {
            bool active=s.exitOpen!=0;rock.gameObject.SetActive(active);
            if(active){var p=rock.localPosition;p.y=5.2f-5*Mathf.Pow(Mathf.Repeat(s.ticks*.37f+p.z*.19f,1),2);rock.localPosition=p;}
        }
    }
    private static void MoveGate(Transform t,float y,bool snap)
    {
        Vector3 p=t.localPosition;p.y=snap?y:Mathf.MoveTowards(p.y,y,Time.deltaTime*3.8f);t.localPosition=p;
    }
    public void Render()=>DrawState(false);
    public TempleInteractable Select(Transform actor)
    {
        TempleInteractable best=null;float score=float.PositiveInfinity;
        foreach(var d in Devices)
        {
            if(!d.CanInteract(State)) continue;
            Vector3 delta=d.transform.position-actor.position;
            if(delta.magnitude>d.Range) continue;
            float cost=delta.magnitude-.8f*Vector3.Dot(actor.forward,delta.normalized);
            if(cost<score){score=cost;best=d;}
        }
        return best;
    }
    public int RoomAt(Vector3 world)
    {
        var p=transform.InverseTransformPoint(world);
        for(int i=0;i<4;i++){var h=layout.rooms[i]; if(Mathf.Abs(p.x-h.center.x)<=h.size.x*.5f && Mathf.Abs(p.z-h.center.y)<=h.size.y*.5f) return i;}
        return 4;
    }
    // Journal and hint text in the current language (the web page never receives it).
    public string Observation(int page)
    {
        var s=State;
        string B(int i)=>Loc.T(Beast[i]);
        if(page==0){string t="";for(int i=0;i<4;i++) t+=(i==0?"":" · ")+B(i)+" → "+Loc.T(Walls[s.facing[i]]);return t;}
        if(page==1) return Loc.F("SCALE RELIEF   {0} · {1} · {2}",TemplePuzzleState.Level(s.waterMask,0),TemplePuzzleState.Level(s.waterMask,1),TemplePuzzleState.Level(s.waterMask,2));
        if(page==2) return Loc.T("천창의 빛이 거울을 스친 벽에 날개 자국이 보인다.");
        if(page<6) return Loc.F("{1} MARK UNDER {0} GROOVE(S)",new string('Ⅰ',page-2),B(s.code[page-3]));
        if(page==6) return Loc.F("MONKEY: {0} FINGER(S) · {1} MARK ON THE PALM",s.trickSlot+1,B(s.trickAnswer));
        if(page==7) return Loc.T("두 화로의 불꽃이 덩굴 끝에서 만났다.");
        return Loc.T(new[]{"석상 아래가 갈라졌다.","수조 밑바닥이 드러났다.","독수리의 눈에 빛이 들어왔다."}[page-8]);
    }
    public void DrawClientHud()=>DrawHud();
    public void DrawHud()
    {
        if(State==null || StageSceneLoader.ResultShowing) return;
        NaWaBaGUI.Begin();
        float x=NaWaBaGUI.W-270;
        for(int i=0;i<4;i++) if(TemplePuzzleState.Has(State.bag,i))
            GUI.DrawTexture(new Rect(x+i*46,65,42,42),TempleGlyphs.Texture(i==0?8:i-1));
        if(State.journal==0) return;
        float y=116;
        NaWaBaGUI.Panel(new Rect(x-165,y,425,350));
        NaWaBaGUI.Label(new Rect(x-150,y+8,390,35),Loc.T("신전 탐사 일지"),23,Color.white);
        y+=47;
        for(int p=0;p<=10;p++) if(TemplePuzzleState.Has(State.pages,p))
        {
            int room=p<3?p+1:p<6?p-2:p==6?4:p==7?0:p-7;
            GUI.DrawTexture(new Rect(x-151,y,23,23),TempleGlyphs.Texture(p>=3 && p<=5?State.code[p-3]:room==0?8:(room+2)%4));
            NaWaBaGUI.Label(new Rect(x-121,y,376,24),Loc.T(Rooms[room])+" · "+Observation(p),15,Color.white,TextAnchor.MiddleLeft);
            y+=25;
        }
    }
}
