using System.Collections.Generic;
using UnityEngine;

// Prototype B of the jungle temple: everything that is drawn from TempleTowerState (devices,
// roof paintings, water, light, doors, HUD and journal). The builder only makes the stone shell
// and the device anchors; all looks are made here at runtime so a snapshot shows them at once.
public sealed partial class TempleTowerView : MonoBehaviour, IStageVisualSync, IClientHud, ILocalPress
{
    // ---------- plan (local metres, shared with TempleTowerBuilder) ----------
    public const float WallHeight = 6.4f, RoofBottom = 6f, RoofTop = 6.25f, TowerTop = 11.6f, Cell = 2.4f;
    public static readonly Vector3 TowerCentre = new Vector3(0,0,24);
    public static readonly Vector3 LightCentre = new Vector3(-4,0,44);
    public const float EscapeZ = 145;
    // The tower rope: foot on the ground south of the tower, top just inside the parapet gap.
    public static readonly Vector3 RopeFoot = new Vector3(0,0,20.4f), RopeTop = new Vector3(0,TowerTop,21.7f),
        RopeArrive = new Vector3(0,TowerTop,23f), RopeLeave = new Vector3(0,0,19.1f);
    public static readonly string[] Rooms = {"덩굴 문","수호신의 방","물의 방","빛의 방","전망탑 제단"};
    // Directions 0 N (+z), 1 E, 2 S, 3 W; the wall glyphs 4..7 name them.
    public static readonly string[] Walls = {"해","달","강","산"};
    private static readonly string[] Beast = {"재규어","뱀","독수리","원숭이"};
    private static readonly Vector3[] Dir = { Vector3.forward, Vector3.right, Vector3.back, Vector3.left };

    public static void Fill(JungleTempleLayout layout)
    {
        layout.rooms = new[] {
            new JungleTempleLayout.Hall("Vine gate",0,6,14,12), new JungleTempleLayout.Hall("Guardian chamber",-22,24,20,16),
            new JungleTempleLayout.Hall("Water chamber",22,24,20,16), new JungleTempleLayout.Hall("Light chamber",-4,44,16,16),
            new JungleTempleLayout.Hall("Watchtower hub",0,24,24,24), new JungleTempleLayout.Hall("Escape gallery",8,92,6,112) };
        var list = layout.devices; list.Clear();
        void Add(TempleDevice k,int n,int r,float x,float y,float z,float size=1) =>
            list.Add(new JungleTempleLayout.Station{kind=k,index=n,room=r,position=new Vector3(x,y,z),size=size});
        Add(TempleDevice.Torch,0,0,-3,0,4); Add(TempleDevice.Brazier,0,0,-4,0,10); Add(TempleDevice.Brazier,1,0,4,0,10);
        for (int i = 0; i < 4; i++) Add(TempleDevice.Statue,i,1,i < 2 ? -26 : -18,0,i % 2 == 0 ? 20 : 28,1.2f);
        // Elephant handles: the first on the entrance ledge, the others on the stone before them.
        for (int i = 0; i < 3; i++) { var h = HandleSpot(i); Add(TempleDevice.Lever,i,2,h.x,0,h.z); }
        for (int i = 0; i < 6; i++)
        {
            Vector2Int c = TempleTowerState.MirrorCells[i];
            Add(TempleDevice.Mirror,i,3,LightCentre.x + c.x * Cell,0,LightCentre.z + c.y * Cell);
        }
        Add(TempleDevice.Tablet,0,1,-22,0,24); Add(TempleDevice.Tablet,1,2,30.4f,0,24); Add(TempleDevice.Tablet,2,3,2.8f,0,50.8f);
        Add(TempleDevice.Socket,0,4,-7.2f,0,24); Add(TempleDevice.Socket,1,4,7.2f,0,24); Add(TempleDevice.Socket,2,4,-4,0,31.5f);
        for (int i = 0; i < 3; i++) Add(TempleDevice.Dial,i,4,5.6f + 2.4f * i,0,34.2f);
        // Look-out posts on the tower top: west (guardians), east (water), north (light), monkey mosaic.
        Add(TempleDevice.Readable,0,4,-2.2f,TowerTop,24); Add(TempleDevice.Readable,1,4,2.2f,TowerTop,24);
        Add(TempleDevice.Readable,2,4,0,TowerTop,26.2f); Add(TempleDevice.Readable,3,4,0,TowerTop,23.2f);
        Add(TempleDevice.Hint,0,0,3.5f,0,4); Add(TempleDevice.Hint,1,1,-30,0,17.5f); Add(TempleDevice.Hint,2,2,13,0,31.2f);
        Add(TempleDevice.Hint,3,3,-10.5f,0,38); Add(TempleDevice.Hint,4,4,-10,0,14);
    }

    // ---------- runtime ----------
    public JungleTempleLayout layout;
    // Materials and models from the builder (the kit's stone, moss, wood, water, a log).
    [System.Serializable] public sealed class Looks
    {
        public Material stone, stoneDark, moss, wood, water, gold, rope;
        public GameObject log;
    }
    public Looks looks;
    private readonly Dictionary<Color,Material> skins = new Dictionary<Color,Material>();
    private static readonly Color raftWood = new Color(.52f,.36f,.2f), plankWood = new Color(.36f,.24f,.13f), mossy = new Color(.24f,.3f,.26f);
    public TempleTowerState State { get; private set; }
    public TempleTowerDevice[] Devices { get; private set; }
    public bool ReplacesRelayedHud => false;

    private readonly Dictionary<int,Transform> bodies = new Dictionary<int,Transform>();
    private readonly Transform[] arrows = new Transform[4];
    // Numbers are carved pips (dice faces 1-4), never floating text: the dial drums and, once a room
    // is solved, the four sides of its relic stand.
    private readonly Transform[] dialPips = new Transform[3];
    private readonly Transform[][] clueFaces = new Transform[3][];
    private readonly float[] clueShown = new float[3];
    private readonly List<Vector2Int> route = new List<Vector2Int>();
    private readonly List<Transform> rays = new List<Transform>();
    private readonly List<TempleFire> galleryFlames = new List<TempleFire>();
    private Transform greatDoor;
    private readonly Dictionary<int,TempleFire> fires = new Dictionary<int,TempleFire>();
    private readonly List<(int id, Renderer r)> coals = new List<(int, Renderer)>();
    private static readonly Color wood = new Color(.36f,.22f,.12f), cloth = new Color(.32f,.24f,.15f);
    // Tapered wooden shaft with a pitch-soaked cloth wrap and two bronze bands; bottom at 'at'.
    private void TorchModel(Transform parent, Vector3 at, float k)
    {
        Shape("Torch shaft",parent,at + new Vector3(0,.42f,0) * k,new Vector3(.07f,.42f,.07f) * k,wood,PrimitiveType.Cylinder);
        Shape("Torch shaft top",parent,at + new Vector3(0,.82f,0) * k,new Vector3(.09f,.12f,.09f) * k,wood,PrimitiveType.Cylinder);
        Shape("Torch wrap",parent,at + new Vector3(0,.95f,0) * k,new Vector3(.16f,.12f,.16f) * k,cloth,PrimitiveType.Cylinder);
        Shape("Torch wrap",parent,at + new Vector3(0,.88f,0) * k,new Vector3(.14f,.06f,.14f) * k,new Color(.2f,.14f,.09f),PrimitiveType.Cylinder);
        Shape("Charred head",parent,at + new Vector3(0,1.04f,0) * k,new Vector3(.17f,.1f,.17f) * k,new Color(.08f,.06f,.05f),PrimitiveType.Sphere);
        for (int i = 0; i < 2; i++)
            Shape("Torch band",parent,at + new Vector3(0,.3f + i * .35f,0) * k,new Vector3(.08f,.02f,.08f) * k,gold,PrimitiveType.Cylinder);
    }
    private readonly Transform[] fireTrails = new Transform[2];
    private readonly (Vector3 from, Vector3 to)[] trailEnds = new (Vector3, Vector3)[2];
    private float fireLitAt = -100;
    private Transform vines, seal, trapdoor, eagle, shaft, halo, torchInHand, wallGlow;
    private readonly Color stone = new Color(.28f,.34f,.31f), gold = new Color(1,.73f,.25f), water = new Color(.18f,.63f,.78f),
        flame = new Color(1,.39f,.08f), paint = new Color(.93f,.86f,.68f), dark = new Color(.16f,.18f,.17f);
    private int drawnRevision = -1, drawnSeed, lastFocus = -2;
    private Transform runner;

    // In Stage_Vault the text also carries the treasure: "<state>\u001f<open>,<return frame>".
    private const char TreasureMark = '\u001f';
    private TreasureReturnShot clientReturn;
    public string Capture()
    {
        string text = State?.Capture() ?? "";
        var stage = GetComponent<TempleTowerStage>();
        var chest = stage != null ? stage.ReturnChest : null;
        return chest == null ? text : text + TreasureMark + (chest.IsOpen ? 1 : 0) + "," + stage.ReturnFrame;
    }
    public void Apply(string data)
    {
        if (string.IsNullOrEmpty(data)) return;
        int mark = data.LastIndexOf(TreasureMark);
        if (mark >= 0)
        {
            ApplyTreasure(data.Substring(mark + 1));
            data = data.Substring(0,mark);
        }
        Ensure(); State.Apply(data); drawnRevision = -1; DrawState(true);
    }
    private void ApplyTreasure(string text)
    {
        var stage = GetComponent<TempleTowerStage>();
        var chest = stage != null ? stage.ReturnChest : null;
        string[] parts = text.Split(',');
        if (chest == null || parts.Length != 2 || !int.TryParse(parts[0],out int open) || !int.TryParse(parts[1],out int frame)) return;
        if (open != 0 && !chest.IsOpen) chest.Open();
        if (frame <= 0) return;
        if (clientReturn == null)
            clientReturn = TreasureReturnShot.Begin(SceneIndex.Get<ClimbCameraController>(0),SceneIndex.Get<ClimbActorController>(0),chest,false);
        if (clientReturn != null) clientReturn.ShowFrame(frame);
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Register() => StageVisualSync.Factories.Add(scene => {
        var view = SceneIndex.Get<TempleTowerView>(0);
        return view != null && view.gameObject.scene == scene ? view : null;
    });
    private void Start() { Ensure(); DrawState(true); }

    private Transform Shape(string label, Transform parent, Vector3 pos, Vector3 size, Color tint,
        PrimitiveType type = PrimitiveType.Cube, bool solid = false)
    {
        var go = GameObject.CreatePrimitive(type); go.name = label; go.transform.SetParent(parent,false);
        go.transform.localPosition = pos; go.transform.localScale = size;
        var col = go.GetComponent<Collider>(); if (solid) go.layer = 6; else if (col != null) { col.enabled = false; Destroy(col); }
        var renderer = go.GetComponent<Renderer>();
        if (skins.TryGetValue(tint,out var skin) && skin != null) renderer.sharedMaterial = skin;
        else RuntimeMaterials.Paint(renderer,tint);
        return go.transform;
    }
    private Transform Glyph(Transform parent, int id, Vector3 at, float size, Quaternion rotation)
    {
        var t = Shape("Glyph",parent,at,Vector3.one * size,Color.white,PrimitiveType.Quad);
        t.localRotation = rotation; t.GetComponent<Renderer>().sharedMaterial = id >= 4 && id <= 7 ? Inlay(compassArt[id - 4]) : TempleGlyphs.Material(id); return t;
    }
    private static readonly Quaternion FaceUp = Quaternion.Euler(90,0,0);
    private Transform RoofGlyph(int id, float x, float z, float size, float yaw = 0) =>
        Glyph(transform,id,new Vector3(x,RoofTop + .02f,z),size,Quaternion.Euler(90,yaw,0));
    // A flat arrow painted on a roof, from a glyph's edge toward a direction.
    private Transform RoofArrow(Vector3 from)
    {
        var t = new GameObject("Roof arrow").transform; t.SetParent(transform,false);
        t.localPosition = new Vector3(from.x,RoofTop + .03f,from.z);
        Shape("Shaft",t,new Vector3(0,0,2.05f),new Vector3(.5f,.04f,1.5f),paint);
        for (int k = -1; k <= 1; k += 2)
            Shape("Head",t,new Vector3(k * .3f,0,2.95f),new Vector3(.32f,.04f,1.05f),paint).localRotation = Quaternion.Euler(0,-k * 38,0);
        return t;
    }
    private Transform Beam(Transform parent, Vector3 a, Vector3 b, float width, Color tint)
    {
        var t = Shape("Channel",parent,(a + b) * .5f,new Vector3(width,width,Vector3.Distance(a,b)),tint);
        t.localRotation = Quaternion.LookRotation(b - a); return t;
    }
    private void Dots(Transform parent, int count, Vector3 at, Vector3 step, float size, Color tint)
    {
        for (int i = 0; i < count; i++)
            Shape("Dot",parent,at + step * (i - (count - 1) * .5f),new Vector3(size,.06f,size),tint,PrimitiveType.Cylinder);
    }
    private Vector3 Local(TempleDevice k, int i) => bodies[(int)k * 10 + i].parent.localPosition;
    public static Vector3 GridPoint(Vector2Int v) => LightCentre + new Vector3(v.x * Cell,1.5f,v.y * Cell);

    public void Ensure()
    {
        if (State != null) return;
        if (looks != null)
        {
            skins[stone] = looks.stone; skins[water] = looks.water; skins[raftWood] = looks.wood;
            skins[plankWood] = looks.wood; skins[mossy] = looks.moss; skins[dark] = looks.stoneDark;
            if (looks.gold != null) skins[gold] = looks.gold;
        }
        if (!GameSession.IsGamePlayer) RunRecord.BeginRunIfIdle();
        State = TempleTowerState.New(GameSession.IsGamePlayer ? 0 : RunRecord.RunSeed);
        Devices = GetComponentsInChildren<TempleTowerDevice>(true);
        foreach (var d in Devices) BuildDevice(d);
        var ropeLine = transform.Find("Climbing rope");
        if (ropeLine != null && !ropeLine.TryGetComponent<Collider>(out _))
        {
            ropeLine.gameObject.layer=6;
            ropeLine.gameObject.AddComponent<BoxCollider>();
        }
        DressSanctuary();
        if (gameObject.scene.name == "Stage_Vault") AqueductExit.BuildThreshold(transform,new Vector3(0,0,5.8f),8);
        BuildRoofs();
        BuildWater();
        BuildLight();
        // The first door: vines over a great stone door. Both braziers lit: the fire runs along the
        // floor grooves to the door, the vines burn, the temple's lamps light up, the door rises.
        greatDoor = Shape("Great door",transform,new Vector3(0,2.3f,12.25f),new Vector3(4.4f,4.6f,.5f),stone,PrimitiveType.Cube,true);
        Glyph(greatDoor,8,new Vector3(0,.18f,-.52f),.36f,Quaternion.identity);
        for (int k = -1; k <= 1; k += 2) Shape("Door band",greatDoor,new Vector3(0,k * .38f,-.51f),new Vector3(.98f,.04f,.02f),gold);
        vines = Shape("Vine curtain",transform,new Vector3(0,2.3f,11.85f),new Vector3(4.4f,4.6f,.3f),new Color(.2f,.39f,.17f));
        for (int i = 0; i < 8; i++)
            Shape("Twisted vine",vines,new Vector3((i - 3.5f) * .12f,0,-.6f),new Vector3(.035f,1,.5f),new Color(.31f,.49f,.18f)).localRotation = Quaternion.Euler(0,0,(i % 3 - 1) * 8);
        for (int k = -1; k <= 1; k += 2)
        {
            Vector3 from = new Vector3(k * 4,.03f,10), to = new Vector3(k * 2.3f,.03f,11.7f);
            Beam(transform,from,to,.34f,dark);
            fireTrails[(k + 1) / 2] = Beam(transform,from + Vector3.up * .01f,to + Vector3.up * .01f,.2f,flame);
            fireTrails[(k + 1) / 2].GetComponent<Renderer>().sharedMaterial = Glow(flame,3);
            trailEnds[(k + 1) / 2] = (from,to);
        }
        var atmosphere = gameObject.AddComponent<TempleTowerAtmosphere>();
        atmosphere.Init(this,Glow(flame,3.5f));
        seal = Shape("Sealed exit",transform,new Vector3(8,2.4f,36),new Vector3(4.6f,4.8f,.7f),stone,PrimitiveType.Cube,true);
        Glyph(seal,3,new Vector3(0,.12f,-.52f),.42f,Quaternion.identity);
        halo = Shape("Selected device",transform,Vector3.zero,Vector3.one * .26f,gold);
        torchInHand = new GameObject("Carried torch").transform; torchInHand.SetParent(transform,false);
        TorchModel(torchInHand,new Vector3(0,-.5f,0),.8f);
        TempleFire.Make(torchInHand,new Vector3(0,.36f,0),.6f,3.2f,true);
        for (int i = 0; i < 15; i++)
        {
            float side = i % 2 == 0 ? -1 : 1;
            Vector3 spot = new Vector3(8 + side * 2.55f, 1.7f, 40 + i * 7);
            Shape("Gallery brazier",transform,spot,new Vector3(.66f,.2f,.66f),gold,PrimitiveType.Cylinder);
            galleryFlames.Add(TempleFire.Make(transform,spot + Vector3.up * .2f,.85f,5f,false));
        }
        runner = FindFirstObjectByType<ClimbActorController>()?.transform;
    }

    private void BuildDevice(TempleTowerDevice d)
    {
        var s = d.station;
        // Mirrors stand on their grid cells (TempleTowerState.MirrorCells): scenes built before a
        // mirror moved (2026-12-18, mirror 6 to (0,1)) are put right here, the scene is not changed.
        if (s.kind == TempleDevice.Mirror && s.index >= 0 && s.index < TempleTowerState.MirrorCells.Length)
        {
            Vector2Int c = TempleTowerState.MirrorCells[s.index];
            Vector3 at = new Vector3(LightCentre.x + c.x * Cell, s.position.y, LightCentre.z + c.y * Cell);
            if ((d.transform.localPosition - s.position).sqrMagnitude < 0.01f) d.transform.localPosition = at;
            s.position = at;
            d.station = s;
        }
        if (s.kind == TempleDevice.Socket) d.transform.localPosition = new Vector3(5.6f + 2.4f*s.index,0,32.9f);
        var t = new GameObject(s.kind.ToString()).transform; t.SetParent(d.transform,false);
        bodies.Add(d.NetId,t);
        switch (s.kind)
        {
            case TempleDevice.Torch:
                // A stone holder (stays) and the burning torch standing in it (taken).
                Shape("Torch holder",d.transform,new Vector3(0,.45f,0),new Vector3(.5f,.9f,.5f),stone,PrimitiveType.Cylinder,solid:true);
                Shape("Holder ring",d.transform,new Vector3(0,.92f,0),new Vector3(.58f,.05f,.58f),gold,PrimitiveType.Cylinder);
                Shape("Holder base",d.transform,new Vector3(0,.06f,0),new Vector3(.8f,.12f,.8f),dark);
                TorchModel(t,new Vector3(0,.75f,0),1);
                fires[d.NetId] = TempleFire.Make(t,new Vector3(0,1.78f,0),.75f,2.2f,true);
                break;
            case TempleDevice.Brazier:
                // A gold bowl on three legs with dark coals; fire and glowing coals when lit.
                for (int l = 0; l < 3; l++)
                {
                    float a = l * 120 * Mathf.Deg2Rad;
                    Shape("Brazier leg",d.transform,new Vector3(Mathf.Sin(a) * .42f,.42f,Mathf.Cos(a) * .42f),new Vector3(.09f,.9f,.09f),gold)
                        .localRotation = Quaternion.Euler(Mathf.Cos(a) * -14,0,Mathf.Sin(a) * 14);
                    Shape("Leg foot",d.transform,new Vector3(Mathf.Sin(a) * .55f,.04f,Mathf.Cos(a) * .55f),new Vector3(.22f,.08f,.22f),gold,PrimitiveType.Sphere);
                }
                Shape("Brazier bowl",d.transform,new Vector3(0,.95f,0),new Vector3(1.15f,.22f,1.15f),gold,PrimitiveType.Cylinder,solid:true);
                Shape("Bowl lip",d.transform,new Vector3(0,1.17f,0),new Vector3(1.3f,.04f,1.3f),gold,PrimitiveType.Cylinder);
                Shape("Bowl band",d.transform,new Vector3(0,.95f,0),new Vector3(1.18f,.06f,1.18f),dark,PrimitiveType.Cylinder);
                for (int c = 0; c < 7; c++)
                {
                    float a = c * 1.9f;
                    var coal = Shape("Coal",t,new Vector3(Mathf.Sin(a) * .3f * (c % 3) * .5f,1.18f,Mathf.Cos(a) * .3f * (c % 3) * .5f),
                        new Vector3(.24f,.14f,.2f),new Color(.09f,.08f,.08f),PrimitiveType.Sphere);
                    coal.localRotation = Quaternion.Euler(0,c * 40,0);
                    coals.Add((d.NetId,coal.GetComponent<Renderer>()));
                }
                fires[d.NetId] = TempleFire.Make(t,new Vector3(0,1.2f,0),1.25f,4,false);
                break;
            case TempleDevice.Statue:
                // Fixed pedestal (with the beast's glyph on its front), the beast turns on a disc.
                Shape("Pedestal base",d.transform,new Vector3(0,.13f,0),new Vector3(1.6f,.26f,1.6f),stone,PrimitiveType.Cube,true);
                Shape("Pedestal",d.transform,new Vector3(0,.64f,0),new Vector3(1.24f,.78f,1.24f),stone,PrimitiveType.Cube,true);
                Shape("Pedestal cap",d.transform,new Vector3(0,1.07f,0),new Vector3(1.5f,.1f,1.5f),dark);
                Glyph(d.transform,s.index,new Vector3(0,.66f,-.63f),.6f,Quaternion.identity);
                Shape("Turning disc",t,new Vector3(0,1.14f,0),new Vector3(1.15f,.03f,1.15f),gold,PrimitiveType.Cylinder);
                var guardian = t.gameObject.AddComponent<CapsuleCollider>();
                guardian.center = new Vector3(0,1.89f,0); guardian.height = 1.52f; guardian.radius = .45f;
                t.gameObject.layer = 6;
                Beast3D(t,s.index);
                break;
            case TempleDevice.Lever:
                // A bronze post with a hanging pull ring and the elephant's dots.
                Shape("Handle post",d.transform,Vector3.up * .55f,new Vector3(.16f,.55f,.16f),gold,PrimitiveType.Cylinder,solid:true);
                Shape("Post head",d.transform,Vector3.up * 1.12f,new Vector3(.32f,.18f,.32f),gold,PrimitiveType.Sphere);
                // The ring hangs off an arm that turns round the post: one way per trunk height.
                Shape("Ring arm",t,new Vector3(0,1.12f,.14f),new Vector3(.06f,.06f,.28f),gold);
                Shape("Pull chain",t,new Vector3(0,.85f,.26f),new Vector3(.04f,.25f,.04f),dark,PrimitiveType.Cylinder);
                Shape("Pull ring",t,new Vector3(0,.55f,.26f),new Vector3(.3f,.03f,.3f),gold,PrimitiveType.Cylinder).localRotation = Quaternion.Euler(90,0,0);
                Dots(d.transform,s.index + 1,new Vector3(-.12f * s.index,.06f,-.3f),new Vector3(.24f,0,0),.14f,gold);
                break;
            case TempleDevice.Mirror:
                Shape("Mirror pedestal",d.transform,Vector3.up * .3f,new Vector3(.7f,.6f,.7f),stone,solid:true);
                Dots(d.transform,s.index + 1,new Vector3(0,.61f,-.26f),new Vector3(.11f,0,0),.09f,gold);
                ObservatoryMirror(t);
                break;
            case TempleDevice.Tablet:
                Relic(t,s.index,.5f);
                Shape("Relic stand",d.transform,new Vector3(0,.25f,0),new Vector3(1,.5f,1),stone,solid:true);
                break;
            case TempleDevice.Socket:
                Shape("Socket",d.transform,new Vector3(0,.45f,0),new Vector3(1.2f,.9f,1.2f),stone,solid:true);
                Glyph(d.transform,s.index,new Vector3(0,.92f,0),.9f,FaceUp);
                Relic(t,s.index,.92f);
                break;
            case TempleDevice.Dial:
                Shape("Dial post",d.transform,new Vector3(0,.6f,0),new Vector3(1,1.2f,.6f),stone,solid:true);
                Shape("Dial drum",t,new Vector3(0,1.75f,.05f),new Vector3(1.10f,1.10f,.18f),dark,solid:true);
                Shape("Dial face",t,new Vector3(0,1.75f,-.045f),new Vector3(.8f,.8f,.01f),stone);
                dialPips[s.index] = PipFace(t,new Vector3(0,1.75f,-.05f),Quaternion.LookRotation(Vector3.back),.24f,.17f);
                Glyph(d.transform,s.index,new Vector3(0,.72f,-.32f),.58f,Quaternion.identity);
                Dots(d.transform,s.index + 1,new Vector3(0,1.21f,-.12f),new Vector3(.26f,0,0),.17f,gold);
                break;
            case TempleDevice.Readable:
                if (s.index == 3) break;   // the floor mosaic itself
                Shape("Look-out rail",d.transform,new Vector3(0,.55f,0),new Vector3(.45f,1.1f,.45f),stone,solid:true);
                Glyph(d.transform,s.index,new Vector3(0,1.12f,0),.55f,FaceUp);
                break;
            case TempleDevice.Hint:
                Shape("Plinth",t,new Vector3(0,.6f,0),new Vector3(1,1.2f,1),stone,solid:true);
                OracleCarving(t);
                Shape("Upturned face",t,new Vector3(0,1.5f,0),new Vector3(.52f,.62f,.48f),jade,PrimitiveType.Sphere,solid:true);
                break;
        }
    }

    // ---------- the four guardian beasts (carved stone, gold eyes; the head looks along +z) ----------
    private static readonly Color carved = new Color(.55f,.53f,.46f), eyes = new Color(1,.78f,.2f), red = new Color(.7f,.12f,.1f);
    private Transform Part(Transform t, string name, Vector3 at, Vector3 size, Vector3 euler, PrimitiveType type = PrimitiveType.Cube, Color? tint = null)
    {
        var p = Shape(name,t,at,size,tint ?? carved,type); p.localRotation = Quaternion.Euler(euler); return p;
    }
    private const float BeastFeet = 1.17f;
    private void Beast3D(Transform turntable, int kind)
    {
        var t = new GameObject("Guardian carving").transform;
        t.SetParent(turntable,false);
        t.localPosition = Vector3.up * BeastFeet;
        t.localScale = Vector3.one * 1.12f;
        void Mass(string name, Vector3 at, Vector3 size, Color tint, float pitch = 0, float roll = 0)
        {
            var part = Part(t,name,at,size,new Vector3(pitch,0,roll),PrimitiveType.Sphere,tint);
            if (tint == carved || kind == 1 && tint == jade)
                part.GetComponent<Renderer>().sharedMaterial = Patina(kind == 0 ? "Pelt" : kind == 1 ? "Scales" : "Basalt");
        }
        switch (kind)
        {
            case 0:
                Mass("Jaguar flank",new Vector3(0,.56f,-.06f),new Vector3(.70f,.58f,1.36f),carved,-7);
                Mass("Shoulders",new Vector3(0,.75f,.36f),new Vector3(.69f,.70f,.69f),carved,-18);
                Mass("Jaguar mask",new Vector3(0,1.03f,.59f),new Vector3(.65f,.56f,.57f),carved);
                Mass("Onyx nose",new Vector3(0,.98f,.91f),new Vector3(.16f,.10f,.10f),dark);
                for (int side = -1; side <= 1; side += 2)
                {
                    Mass("Haunch",new Vector3(side*.24f,.46f,-.48f),new Vector3(.37f,.59f,.52f),carved,-26);
                    for (int foot = 0; foot < 2; foot++)
                    {
                        float z = foot == 0 ? .44f : -.43f;
                        Mass("Foreleg",new Vector3(side*.23f,.30f,z),new Vector3(.22f,.56f,.24f),carved);
                        Mass("Paw",new Vector3(side*.23f,.10f,z+.09f),new Vector3(.28f,.18f,.37f),carved);
                    }
                    Mass("Round ear",new Vector3(side*.23f,1.28f,.52f),new Vector3(.19f,.22f,.12f),gold,0,-side*18);
                    Mass("Whisker pad",new Vector3(side*.12f,.94f,.82f),new Vector3(.26f,.22f,.24f),ivory);
                    Mass("Carved brow",new Vector3(side*.18f,1.15f,.79f),new Vector3(.19f,.063f,.10f),dark,0,side*18);
                    Mass("Amber eye",new Vector3(side*.18f,1.11f,.81f),new Vector3(.10f,.066f,.064f),eyes,0,side*9);
                    for (int i = 0; i < 5; i++)
                        Mass("Rosette",new Vector3(side*(.31f-.012f*Mathf.Abs(i-2)),.62f+(i%2)*.08f,-.38f+i*.14f),
                            new Vector3(.073f,.10f,.115f),dark);
                }
                Casting("Jaguar sweeping tail",t,new Vector3(0,.57f,-.61f),1,carved,new Vector3(.11f,-.18f,-.82f),
                    new Vector3(.72f,.79f,-.85f),new Vector3(.47f,.91f,-.43f),.093f,.039f);
                break;
            case 1:
                SerpentCoil(t);
                Casting("Rising serpent",t,new Vector3(0,.43f,-.15f),1,jade,new Vector3(-.34f,.45f,-.24f),
                    new Vector3(.12f,.68f,.27f),new Vector3(0,.99f,.32f),.22f,.14f);
                Mass("Cobra hood",new Vector3(0,1.21f,.17f),new Vector3(.72f,.71f,.26f),jade,14);
                Mass("Cobra head",new Vector3(0,1.47f,.39f),new Vector3(.44f,.27f,.54f),jade);
                for (int side=-1; side<=1; side+=2)
                {
                    Mass("Gilded hood rib",new Vector3(side*.22f,1.21f,.28f),new Vector3(.065f,.49f,.055f),gold,13,-side*22);
                    Mass("Serpent eye",new Vector3(side*.14f,1.52f,.56f),Vector3.one*.083f,eyes);
                    Casting("Forked tongue",t,new Vector3(0,1.43f,.62f),side,red,new Vector3(0,0,.07f),
                        new Vector3(.04f,-.022f,.15f),new Vector3(.08f,0,.23f),.016f,.004f);
                }
                break;
            case 2:
                Mass("Eagle breast",new Vector3(0,.61f,0),new Vector3(.59f,.88f,.55f),carved,13);
                Mass("Ivory mantle",new Vector3(0,1.02f,.10f),new Vector3(.46f,.39f,.43f),ivory);
                Mass("Eagle head",new Vector3(0,1.21f,.19f),new Vector3(.38f,.36f,.39f),ivory);
                Casting("Hooked beak",t,new Vector3(0,1.19f,.33f),1,gold,new Vector3(0,.075f,.18f),
                    new Vector3(0,.015f,.29f),new Vector3(0,-.16f,.28f),.105f,.009f);
                for (int side=-1; side<=1; side+=2)
                {
                    Mass("Wing shoulder",new Vector3(side*.44f,.84f,-.04f),new Vector3(.81f,.43f,.30f),carved,0,side*33);
                    for (int i=0; i<6; i++)
                        ReliefLeaf(t,false,new Vector3(side*(.29f+i*.095f),.77f+i*.060f,-.10f-i*.012f),
                            new Vector3(side*.25f,.62f+i*.043f,.56f),new Vector3(-25,0,-side*(131-i*13)));
                    Mass("Eagle shin",new Vector3(side*.13f,.24f,.10f),new Vector3(.15f,.33f,.14f),gold);
                    for (int toe=-1;toe<=1;toe++)
                        Mass("Claw",new Vector3(side*.13f+toe*.051f,.065f,.24f),new Vector3(.052f,.080f,.24f),ivory);
                    Mass("Eagle eye",new Vector3(side*.13f,1.25f,.31f),Vector3.one*.060f,dark);
                    Mass("Talon",new Vector3(side*.13f,.12f,.15f),new Vector3(.15f,.22f,.31f),gold);
                }
                for (int i=-1;i<=1;i++)
                    Mass("Tail plume",new Vector3(i*.12f,.34f,-.35f),new Vector3(.17f,.10f,.62f),jade,-28);
                break;
            default:
                Mass("Seated body",new Vector3(0,.47f,-.05f),new Vector3(.63f,.77f,.55f),carved,-8);
                Mass("Monkey mask",new Vector3(0,1.05f,.08f),new Vector3(.55f,.51f,.47f),carved);
                Mass("Muzzle",new Vector3(0,.98f,.29f),new Vector3(.37f,.24f,.19f),ivory);
                for (int side=-1; side<=1; side+=2)
                {
                    Mass("Monkey ear",new Vector3(side*.30f,1.08f,.07f),new Vector3(.16f,.23f,.14f),gold);
                    Mass("Eye socket",new Vector3(side*.108f,1.11f,.285f),new Vector3(.18f,.15f,.08f),ivory);
                    Mass("Monkey brow",new Vector3(side*.11f,1.18f,.27f),new Vector3(.21f,.086f,.085f),carved,0,side*12);
                    Mass("Onyx eye",new Vector3(side*.108f,1.12f,.326f),Vector3.one*.069f,dark);
                    Mass("Bent knee",new Vector3(side*.255f,.25f,.09f),new Vector3(.32f,.41f,.36f),carved);
                    Casting("Monkey arm",t,new Vector3(side*.26f,.72f,.025f),side,carved,new Vector3(.21f,-.27f,.05f),
                        new Vector3(.13f,-.33f,.30f),new Vector3(-.06f,-.40f,.33f),.11f,.074f);
                    Mass("Foot",new Vector3(side*.25f,.073f,.15f),new Vector3(.21f,.14f,.35f),ivory);
                    Mass("Resting hand",new Vector3(side*.20f,.31f,.36f),new Vector3(.17f,.12f,.15f),ivory);
                }
                Casting("Monkey tail curl",t,new Vector3(0,.18f,-.22f),1,carved,new Vector3(-.93f,-.13f,-.42f),
                    new Vector3(-.98f,1.02f,-.36f),new Vector3(-.54f,.87f,-.25f),.096f,.065f);
                Casting("Monkey tail tip",t,new Vector3(-.54f,1.05f,-.47f),1,carved,new Vector3(.20f,-.05f,.05f),
                    new Vector3(.22f,-.33f,.09f),new Vector3(.018f,-.31f,.09f),.065f,.027f);
                break;
        }
    }

    private void BuildRoofs()
    {
        // Guardian roof: each statue's beast directly above it, an arrow where it must look,
        // and the four direction glyphs on the roof rim (the same as the walls below).
        for (int i = 0; i < 4; i++)
        {
            Vector3 p = Local(TempleDevice.Statue,i);
            RoofGlyph(i,p.x,p.z,2.5f);
            arrows[i] = RoofArrow(p);
        }
        for (int room = 1; room <= 2; room++)
        {
            var h = layout.rooms[room];
            for (int dir = 0; dir < 4; dir++)
            {
                Vector3 c = new Vector3(h.center.x,0,h.center.y) + Vector3.Scale(Dir[dir],new Vector3(h.size.x * .5f - 1.05f,0,h.size.y * .5f - 1.05f));
                if (room == 1 && dir == 1 || room == 2 && dir == 3) c += Vector3.forward * 4.5f;   // keep clear of the dial clue
                if (room == 2 && (dir == 0 || dir == 2)) c.x = 29.8f; // clear of all nine jar marks
                RoofGlyph(4 + dir,c.x,c.z,1.5f);
                // Inside: the same glyph high on that wall.
                Vector3 wall = new Vector3(h.center.x,4.2f,h.center.y) + Vector3.Scale(Dir[dir],new Vector3(h.size.x * .5f - .2f,0,h.size.y * .5f - .2f));
                Glyph(transform,4 + dir,wall + (room == 1 && dir == 1 || room == 2 && dir == 3 ? Vector3.forward * 4.5f : Vector3.zero),1.6f,
                    Quaternion.LookRotation(Dir[dir]));
            }
        }
        var c3 = layout.rooms[3];
        for (int dir = 0; dir < 4; dir++)
        {
            if (dir == 2) continue;   // the low wall toward the hub
            Vector3 wall = new Vector3(c3.center.x,4.4f,c3.center.y) + Vector3.Scale(Dir[dir],new Vector3(c3.size.x * .5f - .2f,0,c3.size.y * .5f - .2f));
            Glyph(transform,4 + dir,wall + (dir == 0 ? Vector3.left * 4.5f : Vector3.zero),1.8f,Quaternion.LookRotation(Dir[dir]));
        }
        // The dial clue of each room: a dark carved panel on every side of its relic stand (1 x 0.5 m);
        // when the room is solved gold pips (the dial's number) bloom out of the four panels.
        for (int i = 0; i < 3; i++)
        {
            var clue = new GameObject("Dial clue " + (i + 1)).transform;
            clue.SetParent(transform,false);
            clue.localPosition = Local(TempleDevice.Tablet,i) + Vector3.up * .25f;
            clueFaces[i] = new Transform[4];
            for (int dir = 0; dir < 4; dir++)
            {
                Quaternion face = Quaternion.LookRotation(Dir[dir]);
                Shape("Clue panel",clue,Dir[dir] * .505f,Abs(face * new Vector3(.4f,.36f,.02f)),dark);
                clueFaces[i][dir] = PipFace(clue,Dir[dir] * .515f,face,.1f,.085f);
            }
            clueShown[i] = 0;
        }
    }
    private static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x),Mathf.Abs(v.y),Mathf.Abs(v.z));

    // Five pip spots (centre, then corners) on a face looking along "facing"'s forward.
    private static readonly Vector2[] PipSpots = { Vector2.zero, new Vector2(-1,1), new Vector2(1,1), new Vector2(-1,-1), new Vector2(1,-1) };
    private Transform PipFace(Transform parent, Vector3 at, Quaternion facing, float spread, float size)
    {
        var face = new GameObject("Pips").transform;
        face.SetParent(parent,false); face.localPosition = at; face.localRotation = facing;
        foreach (Vector2 spot in PipSpots)
            Shape("Pip",face,new Vector3(spot.x * spread,spot.y * spread,0),new Vector3(size,size,size * .45f),gold,PrimitiveType.Sphere)
                .GetComponent<Renderer>().sharedMaterial = Glow(gold,.8f);
        return face;
    }
    // Dice faces: 1 centre, 2 and 3 on the diagonal, 4 the corners.
    private static bool PipOn(int value, int spot) => value switch
    {
        1 => spot == 0, 2 => spot == 1 || spot == 4, 3 => spot == 0 || spot == 1 || spot == 4, 4 => spot >= 1, _ => false,
    };
    private static void ShowPips(Transform face, int value)
    {
        for (int k = 0; k < face.childCount; k++) face.GetChild(k).gameObject.SetActive(PipOn(value,k));
    }
    public static string StoneName(int i) => Loc.T(new[]{"수호석","물의 돌","빛의 돌"}[i]);
    // Stands on a surface "top" metres up, on a low gold foot.
    private void Relic(Transform parent,int i,float top)
    {
        const float Foot = .06f;
        Shape("Relic foot",parent,Vector3.up * (top + Foot * .5f),i == 0 ? new Vector3(.62f,Foot * .5f,.98f) : new Vector3(.46f,Foot * .5f,.46f),gold,PrimitiveType.Cylinder);
        // The vessel and the lens are round: let them sink a little into the foot.
        Vector3 at = Vector3.up * (top + Foot + (i == 1 ? .34f : .38f));
        if (i == 0)
        {
            // The beast is modelled for the big pedestals: its feet are BeastFeet above its origin.
            at = Vector3.up * (top + Foot - BeastFeet * .55f);
            var bust = new GameObject("Guardian effigy").transform;
            bust.SetParent(parent,false); bust.localPosition = at;
            bust.localScale = Vector3.one * .55f;
            Beast3D(bust,0);
        }
        else if (i == 1)
        {
            Shape("Water vessel",parent,at,new Vector3(.72f,.73f,.72f),jade,PrimitiveType.Sphere);
            Shape("Vessel lip",parent,at+Vector3.up*.34f,new Vector3(.45f,.07f,.45f),gold,PrimitiveType.Cylinder);
            Shape("Water surface",parent,at+Vector3.up*.415f,new Vector3(.36f,.012f,.36f),water,PrimitiveType.Cylinder);
        }
        else
        {
            var sun = Shape("Solar lens",parent,at,new Vector3(.8f,.12f,.8f),gold,PrimitiveType.Cylinder);
            sun.localRotation = Quaternion.Euler(90,0,0);
            Glyph(parent,4,at + Vector3.back*.13f,.69f,Quaternion.identity);
        }
    }

    private void BuildWater()
    {
        trapdoor = Shape("Guardian trapdoor",transform,Local(TempleDevice.Tablet,0) + Vector3.up * .08f,new Vector3(2.4f,.16f,2.4f),stone);
    }

    // ---------- water chamber: elephants, jars and stepping stones ----------
    // Entrance ledge x 12..PoolWest, the stream x PoolWest..LandingWest (falling in = back to the
    // ledge), the landing x LandingWest..32 with the tablet. Lane k: an elephant on the south
    // shelf at StoneX[k] facing north, three jars in the water in front of it (near/middle/far),
    // the lane's stepping stone at z 24 between them. Handle 0 is on the ledge, handles 1 and 2
    // stand on the stone before (they rise and sink with it).
    public const float PoolWest = 14.6f, LandingWest = 28, PoolSouth = 16, PoolNorth = 32, PoolFloor = -4.6f;
    public const float Surface = -.6f, StoneDown = -2.4f, StoneSize = 2.4f, StoneZ = 24, ShelfTop = 1.8f, ShelfNorth = 18.2f;
    public static readonly float[] StoneX = { 16.6f, 21f, 25.4f }, JarZ = { 21.8f, 27.6f, 30.4f };
    // The trunk's root over the shelf; how near its middle the jet still falls into a jar.
    public const float TrunkZ = 18.42f, JarCatch = .8f;
    // Beside the elephant's own line, so that turning matters: standing jars in lanes 1 and 2,
    // drifting ones in lane 3.
    private static readonly float[,] JarSide = { { .9f, -1f, .3f }, { -1.3f, 1.4f, -.7f } };
    public static Vector2 JarAt(int lane, int jar, float time) => new Vector2(StoneX[lane] +
        (lane < 2 ? JarSide[lane,jar] : (jar == 0 ? 1.5f : 1.9f) * Mathf.Sin(time * .72f + jar * 2.1f)),JarZ[jar]);
    internal Vector3 JarSoundPoint(int lane, int jar) => transform.TransformPoint(JarMouth(lane,jar,State.waterTime));
    private static Vector3 JarMouth(int lane, int jar, float time) { Vector2 p = JarAt(lane,jar,time); return new Vector3(p.x,.9f,p.y); }
    internal Vector3 StoneSoundPoint(int lane) => transform.TransformPoint(new Vector3(StoneX[lane], 0, StoneZ));
    public static Vector3 HandleSpot(int k) => k == 0 ? new Vector3(13.6f,0,22.4f) : new Vector3(StoneX[k - 1] + .8f,0,StoneZ - .8f);
    public static bool InStream(Vector3 p) => p.x > PoolWest && p.x < LandingWest && p.z > PoolSouth && p.z < PoolNorth;
    public static bool OnLanding(Vector3 p) => p.x >= LandingWest && p.x <= 32 && p.z > PoolSouth && p.z < PoolNorth;
    public float StoneTop(int k) => float.IsNaN(stoneY[k]) ? StoneDown : stoneY[k];

    private Transform waterRoot, streamWater;
    private readonly Transform[] stones = new Transform[3], trunkRoot = new Transform[3];
    private readonly Transform[][] trunkSegs = { new Transform[6], new Transform[6], new Transform[6] };
    private readonly Transform[,] jarWater = new Transform[3,3], overflow = new Transform[3,3];
    private readonly Transform[,] jarRoot = new Transform[3,3];
    private Transform landingRing;
    private float shownTime, shownYaw, shownReach = TempleTowerState.AimStart;
    private int shownLane = -1;
    private readonly float[] stoneY = { float.NaN, float.NaN, float.NaN }, trunkShown = new float[3];
    private readonly LineRenderer[] jets = new LineRenderer[3];
    private readonly List<Transform> leaves = new List<Transform>(), drops = new List<Transform>();
    private readonly List<float> leafSeed = new List<float>();
    private int waterSeed = int.MinValue;
    private static readonly Color hide = new Color(.5f,.45f,.42f), jarTint = new Color(.62f,.36f,.2f);
    private const int JetSegs = 28;

    // True when the room was laid out anew (everything is then shown as it stands).
    private bool LayoutWater(TempleTowerState s)
    {
        if (waterSeed == s.seed) return false;
        waterSeed = s.seed;
        if (waterRoot != null) Destroy(waterRoot.gameObject);
        waterRoot = new GameObject("Elephant stream").transform; waterRoot.SetParent(transform,false);
        leaves.Clear(); leafSeed.Clear(); drops.Clear();
        float len = PoolNorth - PoolSouth, w = LandingWest - PoolWest;
        streamWater = Shape("Stream water",waterRoot,new Vector3((PoolWest + LandingWest) * .5f,(PoolFloor + Surface) * .5f,24),new Vector3(w,Surface - PoolFloor,len),water);
        if (poolMaterial == null)
        {
            poolMaterial = new Material(RuntimeMaterials.Template) { name = "Temple stream",
                mainTexture = Resources.Load<Texture2D>("TempleGlyphs/TowerWater"), mainTextureScale = new Vector2(3,4) };
            poolMaterial.SetFloat("_Smoothness",.84f);
        }
        streamWater.GetComponent<Renderer>().sharedMaterial = poolMaterial;
        Shape("Landing",waterRoot,new Vector3((LandingWest + 32) * .5f,(PoolFloor - .3f) * .5f,24),new Vector3(32 - LandingWest,-PoolFloor + .3f,len),stone,PrimitiveType.Cube,true);
        Shape("Landing edge",waterRoot,new Vector3(LandingWest + .1f,.03f,24),new Vector3(.2f,.06f,len),gold);
        Shape("Ledge edge",waterRoot,new Vector3(PoolWest - .1f,.03f,24),new Vector3(.2f,.06f,len),gold);
        // The elephants' shelf along the south wall (out of jump reach) and the spring's trough behind them.
        Shape("Elephant shelf",waterRoot,new Vector3((PoolWest + 32) * .5f,(PoolFloor + ShelfTop) * .5f,(PoolSouth + ShelfNorth) * .5f),
            new Vector3(32 - PoolWest,ShelfTop - PoolFloor,ShelfNorth - PoolSouth),stone,PrimitiveType.Cube,true);
        Shape("Shelf rim",waterRoot,new Vector3((PoolWest + 32) * .5f,ShelfTop + .05f,ShelfNorth - .1f),new Vector3(32 - PoolWest,.1f,.25f),gold);
        Shape("Trough",waterRoot,new Vector3((PoolWest + 31.3f) * .5f,ShelfTop + .15f,16.4f),new Vector3(31.3f - PoolWest,.3f,.6f),stone);
        Shape("Trough water",waterRoot,new Vector3((PoolWest + 31.3f) * .5f,ShelfTop + .31f,16.4f),new Vector3(31.3f - PoolWest - .2f,.04f,.4f),water);
        var head = new GameObject("Spring head").transform; head.SetParent(waterRoot,false);
        head.localPosition = new Vector3(31.55f,ShelfTop + 1.6f,16.6f); head.localRotation = Quaternion.Euler(0,-90,0);
        Shape("Head",head,Vector3.zero,new Vector3(1.5f,1.6f,.5f),carved);
        Shape("Brow",head,new Vector3(0,.5f,.3f),new Vector3(1.5f,.22f,.25f),dark);
        for (int k = -1; k <= 1; k += 2) Shape("Eye",head,new Vector3(k * .35f,.28f,.27f),new Vector3(.26f,.14f,.05f),eyes);
        Shape("Mouth",head,new Vector3(0,-.32f,.27f),new Vector3(.6f,.3f,.06f),dark);
        Shape("Spring water",waterRoot,new Vector3(31.0f,ShelfTop + .9f,16.5f),new Vector3(.45f,1.2f,.35f),water);
        Shape("Trough spill",waterRoot,new Vector3(31.0f,ShelfTop + .2f,16.5f),new Vector3(.8f,.05f,.6f),water);
        for (int l = 0; l < 6; l++) { leaves.Add(Shape("Trough leaf",waterRoot,Vector3.zero,new Vector3(.18f,.02f,.1f),new Color(.45f,.55f,.2f),PrimitiveType.Cylinder)); leafSeed.Add(-1 - l); }
        for (int l = 0; l < 10; l++)
        {
            bool pad = l < 4;
            leaves.Add(Shape(pad ? "Lily pad" : "Drifting leaf",waterRoot,Vector3.zero,pad ? new Vector3(.7f,.02f,.7f) : new Vector3(.22f,.02f,.12f),
                pad ? new Color(.22f,.45f,.18f) : new Color(.45f,.55f,.2f),PrimitiveType.Cylinder));
            leafSeed.Add(l + .5f);
        }
        for (int k = 0; k < 3; k++)
        {
            float x = StoneX[k];
            // Stepping stone (a tall block whose top rises from under the water to the floor).
            stones[k] = Shape("Stepping stone",waterRoot,new Vector3(x,StoneDown - 2.5f,StoneZ),new Vector3(StoneSize,5,StoneSize),stone,PrimitiveType.Cube,true);
            Shape("Stone cap",stones[k],new Vector3(0,.5f,0),new Vector3(1.04f,.02f,1.04f),mossy);
            Dots(stones[k],k + 1,new Vector3(-.3f,.512f,.3f),new Vector3(.12f,0,0),.08f,gold);
            stoneY[k] = float.NaN;
            Elephant(k,new Vector3(x,ShelfTop,17.1f));
            Dots(waterRoot,k + 1,new Vector3(x,ShelfTop * .5f,ShelfNorth + .01f),new Vector3(.45f,0,0),.3f,gold);
            foreach (var d in waterRoot.GetComponentsInChildren<Transform>())
                if (d.name == "Dot" && Mathf.Abs(d.localPosition.z - ShelfNorth - .01f) < .02f) d.localRotation = Quaternion.Euler(90,0,0);
            for (int j = 0; j < 3; j++)
            {
                var jar = new GameObject("Jar").transform; jar.SetParent(waterRoot,false);
                jarRoot[k,j] = jar;
                if (k < 2) Shape("Jar column",jar,new Vector3(0,(PoolFloor - .2f) * .5f,0),new Vector3(.62f,(-PoolFloor - .2f) * .5f,.62f),dark,PrimitiveType.Cylinder);
                else
                {   // drifting: a round raft under a short foot
                    Shape("Jar raft",jar,new Vector3(0,Surface + .06f,0),new Vector3(1.5f,.09f,1.5f),raftWood,PrimitiveType.Cylinder);
                    Shape("Raft rim",jar,new Vector3(0,Surface + .1f,0),new Vector3(1.62f,.04f,1.62f),gold,PrimitiveType.Cylinder);
                    Shape("Jar foot",jar,new Vector3(0,Surface * .5f,0),new Vector3(.6f,-Surface * .5f,.6f),dark,PrimitiveType.Cylinder);
                }
                OfferingJar(jar);
                jar.gameObject.layer=6;
                var shell=jar.gameObject.AddComponent<CapsuleCollider>();
                shell.center=Vector3.up*.38f; shell.radius=.44f; shell.height=1f;
                Dots(jar,j + 1,new Vector3(-.12f * j,.3f,-.5f),new Vector3(.24f,0,0),.12f,gold);
                jarWater[k,j] = Shape("Jar water",jar,new Vector3(0,.5f,0),new Vector3(.56f,.02f,.56f),water,PrimitiveType.Cylinder);
                overflow[k,j] = Shape("Overflow",jar,new Vector3(0,.2f,-.4f),new Vector3(.26f,.8f,.08f),water);
                overflow[k,j].GetComponent<Renderer>().sharedMaterial = Haze(new Color(.55f,.8f,.9f),.45f,.6f);
            }
            var jet = new GameObject("Water arc").AddComponent<LineRenderer>();
            jet.transform.SetParent(waterRoot,false);
            jet.useWorldSpace = false;
            jet.positionCount = JetSegs + 1;
            jet.startWidth = .13f; jet.endWidth = .084f;
            jet.numCornerVertices = 2;
            jet.sharedMaterial = Haze(new Color(.32f,.75f,.86f),.52f,.35f);
            jet.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            jet.receiveShadows = false;
            jets[k] = jet;
            // Roof over the lane: three jar places, the right one a gold drop (seen from the tower).
            for (int j = 0; j < 3; j++)
            {
                bool right = TempleTowerState.Has(s.wanted[k],j);
                var place = new Vector3(x + (k < 2 ? JarSide[k,j] : 0),RoofTop + .045f,JarZ[j]);
                if (right) ArtTile("Drop",waterRoot,place,2f,FaceUp);
                else Shape("Roof jar place",waterRoot,place,new Vector3(.9f,.02f,.9f),dark,PrimitiveType.Cylinder);
            }
            Dots(waterRoot,k + 1,new Vector3(x,RoofTop + .03f,17.4f),new Vector3(.42f,0,0),.3f,gold);
            Shape("Roof lane",waterRoot,new Vector3(x,RoofTop + .02f,24.6f),new Vector3(.12f,.02f,12),paint);
        }
        RoofGlyph(1,29.8f,18.9f,1.4f);
        landingRing = Shape("Jet landing",waterRoot,Vector3.zero,new Vector3(1.1f,.012f,1.1f),water,PrimitiveType.Cylinder);
        landingRing.GetComponent<Renderer>().sharedMaterial = Haze(new Color(.7f,.95f,1f),.35f,.7f);
        for (int i = 0; i < 18; i++) drops.Add(Shape("Splash drop",waterRoot,Vector3.zero,Vector3.one * .08f,water,PrimitiveType.Sphere));
        foreach (var d in Devices)
            if (d.station.kind == TempleDevice.Tablet && d.station.index == 1) d.transform.localPosition = new Vector3(30.4f,0,24);
        return true;
    }

    // A carved elephant in gold harness facing +z; its trunk is a chain of six segments.
    private void Elephant(int k, Vector3 at)
    {
        var e = new GameObject("Elephant").transform; e.SetParent(waterRoot,false); e.localPosition = at;
        Shape("Body",e,new Vector3(0,1.55f,-.3f),new Vector3(1.82f,1.67f,2.32f),hide,PrimitiveType.Sphere,solid:true).GetComponent<Renderer>().sharedMaterial = Patina("Basalt");
        for (int i = 0; i < 4; i++)
        {
            float x=i%2==0 ? -.51f : .51f, z=i<2 ? .34f : -.90f;
            Shape("Elephant haunch",e,new Vector3(x,.83f,z),new Vector3(.65f,1.24f,.73f),hide,PrimitiveType.Sphere,solid:true)
                .GetComponent<Renderer>().sharedMaterial=Patina("Basalt");
            Shape("Elephant foot",e,new Vector3(x,.34f,z),new Vector3(.55f,.34f,.60f),hide,PrimitiveType.Cylinder,solid:true)
                .GetComponent<Renderer>().sharedMaterial=Patina("Basalt");
            for (int toe=-1;toe<=1;toe++)
                Shape("Toenail",e,new Vector3(x+toe*.13f,.11f,z+.25f-Mathf.Abs(toe)*.028f),
                    new Vector3(.11f,.13f,.074f),ivory,PrimitiveType.Sphere);
        }
        Shape("Blanket",e,new Vector3(0,2.06f,-.3f),new Vector3(1.86f,.72f,1.38f),jade,PrimitiveType.Sphere)
            .GetComponent<Renderer>().sharedMaterial=Patina("Brocade");
        Dots(e,k + 1,new Vector3(-.2f * k,2.15f,-.95f),new Vector3(.4f,0,0),.22f,dark);
        Shape("Head",e,new Vector3(0,2.15f,.85f),new Vector3(1.18f,1.11f,1.07f),hide,PrimitiveType.Sphere,solid:true).GetComponent<Renderer>().sharedMaterial=Patina("Basalt");
        Shape("Diadem",e,new Vector3(0,2.62f,.86f),new Vector3(.67f,.055f,.60f),gold,PrimitiveType.Cylinder);
        for (int petal=0;petal<7;petal++)
        {
            var q=Quaternion.Euler(0,petal*360f/7,0);
            var leaf=Shape("Lotus crown petal",e,new Vector3(0,2.78f,.87f)+q*(Vector3.forward*.16f),
                new Vector3(.19f,.41f,.09f),gold,PrimitiveType.Sphere);
            leaf.localRotation=q*Quaternion.Euler(24,0,0);
        }
        for (int sx = -1; sx <= 1; sx += 2)
        {
            ReliefLeaf(e,true,new Vector3(sx*.40f,2.38f,.59f),new Vector3(sx*1.05f,1.12f,.78f),
                new Vector3(-8,sx*12,-sx*109));
            Shape("Elephant eye socket",e,new Vector3(sx*.39f,2.31f,1.24f),new Vector3(.21f,.13f,.10f),ivory,PrimitiveType.Sphere);
            Shape("Elephant pupil",e,new Vector3(sx*.40f,2.31f,1.286f),new Vector3(.088f,.10f,.048f),dark,PrimitiveType.Sphere);
            ElephantRegalia(e,sx);
        }
        Transform parent = new GameObject("Trunk").transform; parent.SetParent(e,false);
        parent.localPosition = new Vector3(0,1.95f,1.32f);
        trunkRoot[k] = parent;
        for (int i = 0; i < 6; i++)
        {
            var seg = new GameObject("Trunk joint").transform; seg.SetParent(i == 0 ? parent : trunkSegs[k][i - 1],false);
            seg.localPosition = i == 0 ? Vector3.zero : new Vector3(0,0,.3f);
            float r = .34f - i * .04f;
            var lobe=Shape("Trunk segment",seg,new Vector3(0,0,.15f),new Vector3(r,.46f,r),hide,PrimitiveType.Sphere);
            lobe.localRotation=Quaternion.Euler(90,0,0);
            lobe.GetComponent<Renderer>().sharedMaterial=Patina("Basalt");
            if (i == 2 || i == 4) Shape("Trunk band",seg,new Vector3(0,0,.15f),new Vector3(r + .03f,.03f,r + .03f),gold,PrimitiveType.Cylinder).localRotation = Quaternion.Euler(90,0,0);
            trunkSegs[k][i] = seg;
        }
    }

    // Bend per joint for a trunk state (0 hangs down, 1..3 raised ever higher).
    private static float TrunkBend(float state) => state <= 1 ? Mathf.Lerp(24,-2,state) : Mathf.Lerp(-2,-15,(state - 1) / 2);

    private void DrawWater(TempleTowerState s)
    {
        // Snapshots arrive ~20 times a second on a game player's PC: glide between them.
        bool snap = LayoutWater(s);
        float dt = Time.deltaTime, time = Time.time, ease = snap ? 1 : 1 - Mathf.Exp(-14 * dt);
        bool done = TempleTowerState.Has(s.solved,1);
        shownTime = Mathf.Lerp(shownTime,s.waterTime,ease);
        if (s.pumping != shownLane) { shownLane = s.pumping; shownYaw = s.aimYaw; shownReach = s.aimReach; }
        shownYaw = Mathf.Lerp(shownYaw,s.aimYaw,ease); shownReach = Mathf.Lerp(shownReach,s.aimReach,ease);
        int under = s.JarUnderJet(), drop = 0;
        landingRing.gameObject.SetActive(s.Jetting);
        for (int k = 0; k < 3; k++)
        {
            bool aimed = s.Jetting && s.pumping == k;
            // Trunk: turned and raised with the aim, up high when the room is done, hanging otherwise.
            float height = aimed ? Mathf.Lerp(1,3,Mathf.InverseLerp(TempleTowerState.MinReach,TempleTowerState.MaxReach,shownReach)) : done ? 3 : s.LaneDone(k) ? 1 : 0;
            trunkShown[k] = snap ? height : Mathf.MoveTowards(trunkShown[k],height,dt * 5f);
            trunkRoot[k].localRotation = Quaternion.RotateTowards(trunkRoot[k].localRotation,Quaternion.Euler(0,aimed ? shownYaw : 0,0),snap ? 360 : 240 * dt);
            float bend = TrunkBend(trunkShown[k]);
            for (int i = 0; i < 6; i++)
                trunkSegs[k][i].localRotation = Quaternion.Euler(i == 0 ? bend * .5f : bend + (aimed ? Mathf.Sin(time * 3 + i) * .6f : 0),0,0);
            for (int j = 0; j < 3; j++)
            {
                Vector2 p = JarAt(k,j,shownTime);
                jarRoot[k,j].localPosition = new Vector3(p.x,k < 2 ? 0 : Mathf.Sin(time * 1.7f + j) * .03f,p.y);
                float fill = s.water[k * 3 + j];
                var jw = jarWater[k,j];
                jw.gameObject.SetActive(fill > .02f);
                float wide = .4f + .3f * Mathf.Sin(Mathf.PI * Mathf.Min(1,.3f + fill * .7f));
                jw.localPosition = new Vector3(0,.05f + .78f * fill,0);
                jw.localScale = new Vector3(wide,.02f,wide);
                bool spill = aimed && under == j && fill >= 1;
                overflow[k,j].gameObject.SetActive(spill);
                if (spill) overflow[k,j].localScale = new Vector3(.26f + .04f * Mathf.Sin(time * 9),.9f,.08f);
            }
            var jet = jets[k];
            jet.enabled = aimed;
            if (aimed)
            {
                // From the trunk's tip in an arc to where it comes down.
                Vector3 tip = transform.InverseTransformPoint(trunkSegs[k][5].TransformPoint(new Vector3(0,0,.3f)));
                Vector2 at = TempleTowerState.Landing(k,shownYaw,shownReach);
                Vector3 end = new Vector3(at.x,under >= 0 ? .9f : LandingHeight(at),at.y);
                float arc = 1 + Vector2.Distance(at,new Vector2(tip.x,tip.z)) * .2f;
                for (int i = 0; i <= JetSegs; i++)
                {
                    float t = i / (float)JetSegs;
                    jet.SetPosition(i,Vector3.Lerp(tip,end,t) + Vector3.up * arc * 4 * t * (1 - t));
                }
                landingRing.localPosition = end + Vector3.up * .04f;
                landingRing.localScale = new Vector3(under >= 0 ? 1.35f : 1,.012f,under >= 0 ? 1.35f : 1);
                for (int q = 0; q < 12; q++, drop++)
                {
                    float u = Mathf.Repeat(time * 1.6f + q / 12f,1), a = q * 2.1f + time;
                    drops[drop].gameObject.SetActive(true);
                    drops[drop].localPosition = end + new Vector3(Mathf.Cos(a) * .6f * u,.1f + 1.4f * u * (1 - u),Mathf.Sin(a) * .6f * u);
                }
            }
            // Until the lane is done the stone only stirs under the surface.
            float up = s.LaneDone(k) ? 0 : Mathf.Lerp(StoneDown,Surface - .25f,s.LaneLevel(k));
            stoneY[k] = snap || float.IsNaN(stoneY[k]) ? up : Mathf.MoveTowards(stoneY[k],up,1.3f * dt);
            float shake = s.LaneDone(k) && stoneY[k] < 0 ? Mathf.Sin(time * 40) * .015f : 0;
            stones[k].localPosition = new Vector3(StoneX[k] + shake,stoneY[k] - 2.5f,StoneZ);
        }
        for (int i = drop; i < drops.Count; i++) drops[i].gameObject.SetActive(false);
        // Handles 1 and 2 ride on the stone before them.
        foreach (var d in Devices)
            if (d.station.kind == TempleDevice.Lever)
            {
                int k = d.station.index;
                Vector3 h = HandleSpot(k); if (k > 0) h.y = StoneTop(k - 1);
                d.transform.localPosition = h;
            }
        for (int l = 0; l < leaves.Count; l++)
        {
            float seed = leafSeed[l];
            if (seed < 0)
            {   // along the trough, west
                float u = Mathf.Repeat(time * .55f + seed * .21f,1);
                leaves[l].localPosition = new Vector3(Mathf.Lerp(31f,PoolWest + .3f,u),ShelfTop + .34f,16.4f + Mathf.Sin(u * 20 + seed) * .1f);
                continue;
            }
            bool pad = seed < 4;
            float t = time * (pad ? .015f : .05f) + seed * .173f;
            float x = PoolWest + .5f + Mathf.Repeat(t,1) * (LandingWest - PoolWest - 1);
            float z = ShelfNorth + .6f + Mathf.Repeat(seed * .37f,1) * (PoolNorth - ShelfNorth - 1.2f) + Mathf.Sin(t * 6.3f) * .3f;
            for (int k = 0; k < 3; k++) if (Mathf.Abs(x - StoneX[k]) < 1.7f && Mathf.Abs(z - StoneZ) < 1.7f) z += z > StoneZ ? 1.7f : -1.7f;
            leaves[l].localPosition = new Vector3(x,Surface + .015f,z);
            leaves[l].localRotation = Quaternion.Euler(0,t * 40 + seed * 50,0);
        }
        streamWater.localPosition = new Vector3((PoolWest + LandingWest) * .5f,(PoolFloor + Surface) * .5f + Mathf.Sin(time * 1.1f) * .015f,24);
        poolMaterial.mainTextureOffset = new Vector2(Mathf.Repeat(time*.015f,1),Mathf.Repeat(time*.009f,1));
    }

    // What the jet falls on: the water, a raised stone, the ledge or the landing.
    private float LandingHeight(Vector2 at)
    {
        if (at.x < PoolWest || at.x > LandingWest) return 0;
        for (int k = 0; k < 3; k++)
            if (Mathf.Abs(at.x - StoneX[k]) < StoneSize * .5f && Mathf.Abs(at.y - StoneZ) < StoneSize * .5f) return Mathf.Max(Surface,StoneTop(k));
        return Surface;
    }

    // The camera behind the steered elephant, on every PC that shows the stage.
    private TempleElephantView elephantView;
    private void ShowElephantView(TempleTowerState s)
    {
        if (elephantView == null)
        {
            if (s.pumping < 0) return;
            elephantView = gameObject.AddComponent<TempleElephantView>();
        }
        elephantView.Lane = s.pumping;
    }

    private void BuildLight()
    {
        Vector3 top = GridPoint(TempleTowerState.Source);
        // Sunlight falls through the hole in the great ceiling onto a bronze sun disc, which
        // throws it level into the chamber (the first cell of the grid).
        float hole = CeilingY;
        shaft = Shape("Sunlight shaft",transform,new Vector3(top.x,(hole + top.y) * .5f,top.z),new Vector3(1.65f,(hole - top.y) * .5f,1.65f),beamTint,PrimitiveType.Cylinder);
        shaft.GetComponent<Renderer>().sharedMaterial = SunbeamMaterial(false);
        var sunLamp = new GameObject("Sunlight").AddComponent<Light>(); sunLamp.transform.SetParent(transform,false);
        sunLamp.transform.localPosition = top + Vector3.up * 6; sunLamp.transform.localRotation = Quaternion.Euler(90,0,0);
        sunLamp.type = LightType.Spot; sunLamp.spotAngle = 38; sunLamp.range = 14; sunLamp.intensity = 9; sunLamp.color = beamTint;
        sunLamp.shadows = LightShadows.None;
        var disc = new GameObject("Sun disc").transform; disc.SetParent(transform,false);
        disc.localPosition = top; disc.localRotation = Quaternion.Euler(-45,0,0);
        Shape("Sun disc face",disc,Vector3.zero,new Vector3(1.05f,.05f,1.05f),gold,PrimitiveType.Cylinder).GetComponent<Renderer>().sharedMaterial = Glow(gold,1.6f);
        SolarCrown(disc);
        Shape("Sun disc rim",disc,Vector3.down * .04f,new Vector3(1.25f,.05f,1.25f),dark,PrimitiveType.Cylinder);
        for (int k = -1; k <= 1; k += 2) Shape("Disc arm",transform,top + new Vector3(k * .7f,-.75f,0),new Vector3(.1f,1.5f,.1f),dark);
        for (int i = 0; i < 26; i++)
        {
            var mote = Shape("Dust mote",transform,Vector3.zero,Vector3.one * .05f,beamTint,PrimitiveType.Sphere);
            mote.GetComponent<Renderer>().sharedMaterial = Glow(beamTint,3);
            motes.Add(mote);
        }
        eagle = new GameObject("Eagle statue").transform; eagle.SetParent(transform,false);
        Shape("Eagle plinth",eagle,new Vector3(0,-.6f,0),new Vector3(1,1.2f,1),stone);
        var receiver = new GameObject("Winged receiver").transform;
        receiver.SetParent(eagle,false);
        receiver.localPosition = Vector3.down * .98f;
        receiver.localRotation = Quaternion.Euler(0,180,0);
        receiver.localScale = Vector3.one*.86f;
        Beast3D(receiver,2);
        Glyph(eagle,2,new Vector3(0,-.56f,-.51f),.77f,Quaternion.identity).name = "Eagle face";
        wallGlow = Glyph(transform,2,Vector3.zero,1.2f,Quaternion.identity);
        wallGlow.name = "Light on the wall";
        // Faint floor grid: one slab per cell, so the path on the floor reads as cells.
        for (int x = -2; x <= 2; x++)
            for (int y = -2; y <= 2; y++)
                Shape("Light grid cell",transform,GridPoint(new Vector2Int(x,y)) - Vector3.up * 1.49f,
                    new Vector3(Cell - .14f,.02f,Cell - .14f),new Color(.36f,.4f,.36f));
        // Where the light ends: a bright spot on the wall that really lights the room.
        hitSpot = Shape("Light hit",transform,Vector3.zero,new Vector3(1.5f,.04f,1.5f),beamTint,PrimitiveType.Cylinder);
        hitSpot.GetComponent<Renderer>().sharedMaterial = Haze(beamTint,.22f,1.5f);
        hitLight = new GameObject("Light hit lamp").AddComponent<Light>();
        hitLight.transform.SetParent(transform,false);
        hitLight.type = LightType.Point; hitLight.range = 7; hitLight.intensity = 4; hitLight.color = beamTint;
        hitLight.shadows = LightShadows.None;
    }
    private readonly Color beamTint = new Color(1f,.86f,.45f);
    public const float CeilingY = 24;
    private readonly List<Transform> motes = new List<Transform>();
    private static readonly Dictionary<Color,Material> hazes = new Dictionary<Color,Material>();
    // Additive, see-through light (sun shafts, beams): bright where it overlaps, never hides anything.
    private static Material Haze(Color tint, float alpha, float glow)
    {
        Color key = new Color(tint.r * glow,tint.g * glow,tint.b * glow,alpha);
        if (hazes.TryGetValue(key,out var made) && made != null) return made;
        var mat = new Material(RuntimeMaterials.Template) { name = "Temple haze" };
        mat.SetFloat("_Surface",1); mat.SetFloat("_Blend",0); mat.SetFloat("_Cull",0);
        mat.SetFloat("_SrcBlend",(float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend",(float)UnityEngine.Rendering.BlendMode.One);
        mat.SetFloat("_ZWrite",0);
        mat.SetOverrideTag("RenderType","Transparent");
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        Color c = tint; c.a = alpha;
        mat.color = c; if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor",c);
        mat.EnableKeyword("_EMISSION");
        if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor",tint * glow * alpha);
        return hazes[key] = mat;
    }
    private Transform hitSpot;
    private Light hitLight;
    private readonly List<Transform> floorRays = new List<Transform>(), bounces = new List<Transform>();
    private static readonly Dictionary<Color,Material> glows = new Dictionary<Color,Material>();
    // An emissive copy of the runtime material (bright in the dark chamber and from the tower).
    private static Material Glow(Color tint, float strength)
    {
        Color key = tint * strength; key.a = 1;
        if (glows.TryGetValue(key,out var made) && made != null) return made;
        var mat = new Material(RuntimeMaterials.Template) { name = "Temple glow" };
        mat.color = tint;
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor",tint);
        mat.EnableKeyword("_EMISSION");
        if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor",tint * strength);
        mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        return glows[key] = mat;
    }

    private void DrawState(bool snap)
    {
        var s = State;
        if (s == null) return;
        if (drawnRevision != s.revision || drawnSeed != s.seed)
        {
            // The device just used pops and flashes (host and game players alike).
            if (drawnRevision >= 0 && drawnSeed == s.seed && s.revision > drawnRevision) Pulse(s.lastDevice);
            drawnRevision = s.revision; drawnSeed = s.seed;
            foreach (var d in Devices)
            {
                var st = d.station; int i = st.index; var body = bodies[d.NetId];
                switch (st.kind)
                {
                    case TempleDevice.Torch: body.gameObject.SetActive(s.Can(st.kind,i)); break;
                    case TempleDevice.Brazier:
                        bool burning = TempleTowerState.Has(s.fire,i);
                        fires[d.NetId].Lit = burning;
                        foreach (var (id,r) in coals) if (id == d.NetId) r.sharedMaterial = burning ? Glow(new Color(.9f,.25f,.05f),2.5f) : Glow(new Color(.09f,.08f,.08f),0);
                        break;
                    case TempleDevice.Statue: Aim(body,Quaternion.Euler(0,s.statues[i] * 90,0),Vector3.zero,snap); break;
                    case TempleDevice.Lever: Aim(body,Quaternion.Euler(0,s.pumping == i ? 90 : s.LaneDone(i) ? 180 : 0,0),Vector3.zero,snap); break;
                    case TempleDevice.Mirror:
                        int m = s.mirrors[i];
                        Aim(body,Quaternion.Euler(0,m == TempleTowerState.MirrorBackslash ? 135 : 45,0),
                            Vector3.down * (m == TempleTowerState.MirrorDown ? 1.15f : 0),snap); break;
                    case TempleDevice.Tablet: body.gameObject.SetActive(s.Can(st.kind,i)); break;
                    case TempleDevice.Socket: body.gameObject.SetActive(TempleTowerState.Has(s.sockets,i)); break;
                    case TempleDevice.Dial: if (dialPips[i] != null) ShowPips(dialPips[i],s.dials[i] + 1); break;
                }
            }
            for (int i = 0; i < 4; i++) arrows[i].localRotation = Quaternion.Euler(0,s.facing[i] * 90,0);
            for (int i = 0; i < 3; i++) foreach (Transform face in clueFaces[i]) ShowPips(face,s.code[i] + 1);
            DrawLight(s);
        }
        // Clue pips bloom out of the stand's panels when the room is solved (shrink back on a reset).
        for (int i = 0; i < 3; i++)
        {
            float target = TempleTowerState.Has(s.solved,i) ? 1 : 0;
            clueShown[i] = snap ? target : Mathf.MoveTowards(clueShown[i],target,Time.deltaTime * 1.6f);
            float k = Mathf.SmoothStep(0,1,clueShown[i]);
            foreach (Transform face in clueFaces[i])
            {
                face.localScale = Vector3.one * k;
                face.gameObject.SetActive(k > .001f);
            }
        }
        // Fire wave: trails (0..0.8 s), vines burn away (0.5..1.3 s), the door rises (from 1.4 s).
        if (s.fire == 3 && fireLitAt < -50) fireLitAt = snap ? -40 : Time.time;
        if (s.fire != 3) fireLitAt = -100;
        float burn = fireLitAt < -50 ? 0 : Time.time - fireLitAt;
        for (int k = 0; k < 2; k++)
        {
            float f = Mathf.Clamp01(burn / .8f);
            fireTrails[k].gameObject.SetActive(f > 0);
            if (f > 0)
            {
                var (from,to) = trailEnds[k];
                Vector3 end = Vector3.Lerp(from,to,f) + Vector3.up * .01f, start = from + Vector3.up * .01f;
                fireTrails[k].localPosition = (start + end) * .5f; fireTrails[k].localRotation = Quaternion.LookRotation(to - from);
                fireTrails[k].localScale = new Vector3(.2f,.2f,Mathf.Max(.01f,Vector3.Distance(start,end)));
            }
        }
        float scorch = Mathf.Clamp01((burn - .5f) / .8f);
        vines.gameObject.SetActive(scorch < 1);
        vines.localScale = new Vector3(4.4f,4.6f * (1 - scorch),.3f);
        var vp = vines.localPosition; vp.y = 2.3f + 2.3f * scorch; vines.localPosition = vp;
        MoveY(greatDoor,burn > 1.4f ? 7.2f : 2.3f,snap || burn > 30);
        MoveY(seal,s.exitOpen != 0 ? 7.4f : 2.4f,snap);
        MoveY(trapdoor,TempleTowerState.Has(s.solved,0) ? -.4f : .08f,snap);
        DrawWater(s);
        if (lastFocus != s.focus)
        {
            lastFocus = s.focus; halo.gameObject.SetActive(bodies.ContainsKey(s.focus));
            if (halo.gameObject.activeSelf) halo.position = bodies[s.focus].parent.position + Vector3.up * (s.focus / 10 == (int)TempleDevice.Statue ? 3.2f : 2.45f);
        }
        ShowElephantView(s);
        halo.Rotate(0,Time.deltaTime * 75,0);
        torchInHand.gameObject.SetActive(TempleTowerState.Has(s.bag,0));
        if (runner != null && torchInHand.gameObject.activeSelf)
        {   // Held out in the right hand, tipped forward a little.
            torchInHand.position = runner.position + runner.right * .38f + runner.forward * .22f + Vector3.up * .78f;
            torchInHand.rotation = runner.rotation * Quaternion.Euler(18,0,-8);
        }
        var visitor = ShownCharacter.Current;
        float runnerZ = visitor != null ? transform.InverseTransformPoint(visitor.position).z : 0;
        for (int i = 0; i < galleryFlames.Count; i++)
            galleryFlames[i].Lit = s.exitOpen != 0 && runnerZ + 16f >= 40 + i * 7;
    }

    private void DrawLight(TempleTowerState s)
    {
        Vector2Int exit = s.Trace(route);
        // Render each straight run as one shaft, without overlapping caps at cell boundaries.
        for (int i=route.Count-2; i>0; i--)
        {
            Vector2Int a=route[i]-route[i-1], b=route[i+1]-route[i];
            if (a.x*b.y == a.y*b.x && a.x*b.x + a.y*b.y > 0) route.RemoveAt(i);
        }
        eagle.localPosition = WallPoint(s.Eagle,.6f) + Vector3.up * 1.2f;
        eagle.localRotation = Quaternion.LookRotation(WallNormal(s.Eagle));
        bool lit = s.LightDone();   // every mirror tile crossed, then the eagle
        wallGlow.gameObject.SetActive(!lit && exit != TempleTowerState.Source);
        if (wallGlow.gameObject.activeSelf)
        {
            wallGlow.localPosition = WallPoint(exit,.2f) + Vector3.up * 3.1f;
            wallGlow.localRotation = Quaternion.LookRotation(WallNormal(exit));
        }
        int bounce = 0;
        for (int i = 1; i < route.Count; i++)
        {
            if (rays.Count < i)
            {
                var ray = Shape("Sunbeam",transform,Vector3.zero,Vector3.one,beamTint,PrimitiveType.Cylinder);
                ray.GetComponent<Renderer>().sharedMaterial = SunbeamMaterial(true);
                rays.Add(ray);
                floorRays.Add(Shape("Light path on the floor",transform,Vector3.zero,Vector3.one,beamTint,PrimitiveType.Cylinder));
                floorRays[i - 1].GetComponent<Renderer>().sharedMaterial = Haze(beamTint,.35f,1.6f);
            }
            bool last = i == route.Count - 1;
            Vector3 a = GridPoint(route[i - 1]), b = last ? WallPoint(route[i],lit ? .6f : .25f) + Vector3.up * 1.5f : GridPoint(route[i]);
            // The first ray begins at the centre of the bronze collector.
            PlaceBeam(rays[i - 1],a,b,.28f);
            Vector3 fa = a, fb = b; fa.y = fb.y = .04f;
            PlaceBeam(floorRays[i - 1],fa,fb,.09f);
            // A glowing knot where a mirror turns the beam.
            if (!last)
            {
                if (bounces.Count <= bounce)
                {
                    bounces.Add(Shape("Light bounce",transform,Vector3.zero,Vector3.one * .23f,beamTint,PrimitiveType.Sphere));
                    bounces[bounce].GetComponent<Renderer>().sharedMaterial = Glow(beamTint,3f);
                }
                bounces[bounce].gameObject.SetActive(true);
                bounces[bounce++].localPosition = b;
            }
        }
        for (int i = route.Count - 1; i < rays.Count; i++) { rays[i].gameObject.SetActive(false); floorRays[i].gameObject.SetActive(false); }
        for (int i = bounce; i < bounces.Count; i++) bounces[i].gameObject.SetActive(false);
        bool ends = exit != TempleTowerState.Source;
        hitSpot.gameObject.SetActive(ends);
        hitLight.gameObject.SetActive(ends);
        if (ends)
        {
            Vector3 n = WallNormal(exit), spot = lit ? WallPoint(exit,.66f) + Vector3.up * 1.7f : WallPoint(exit,.24f) + Vector3.up * 1.5f;
            hitSpot.localPosition = spot;
            hitSpot.localRotation = Quaternion.FromToRotation(Vector3.up,-n);
            hitSpot.localScale = lit ? new Vector3(.65f,.025f,.65f) : new Vector3(.48f,.025f,.48f);
            hitLight.transform.localPosition = spot - n * 1.2f;
            hitLight.intensity = lit ? 7 : 4;
        }
    }
    // A cylinder lying from a to b (its axis is local y).
    private static void PlaceBeam(Transform t, Vector3 a, Vector3 b, float width)
    {
        t.gameObject.SetActive(true);
        t.localPosition = (a + b) * .5f;
        t.localRotation = Quaternion.FromToRotation(Vector3.up,b - a);
        t.localScale = new Vector3(width,Vector3.Distance(a,b) * .5f + width * .25f,width);
    }
    // A border cell (|x| or |y| == 3), moved onto the chamber wall it faces (margin inside it).
    private static Vector3 WallPoint(Vector2Int c, float margin)
    {
        Vector3 p = GridPoint(c) - Vector3.up * 1.5f;
        if (Mathf.Abs(c.x) > 2) p.x = LightCentre.x + Mathf.Sign(c.x) * (8 - margin);
        else p.z = LightCentre.z + Mathf.Sign(c.y) * (8 - margin);
        return p;
    }
    private static Vector3 WallNormal(Vector2Int c) =>
        Mathf.Abs(c.x) > 2 ? Vector3.right * Mathf.Sign(c.x) : Vector3.forward * Mathf.Sign(c.y);

    private static void MoveY(Transform t, float y, bool snap)
    {
        Vector3 p = t.localPosition; p.y = snap ? y : Mathf.MoveTowards(p.y,y,Time.deltaTime * 3.8f); t.localPosition = p;
    }
    public void Render() => DrawState(false);

    // ---------- reactions: turning devices, a pop and a flash on each use ----------
    private readonly Dictionary<Transform,(Quaternion rotation, Vector3 position)> aims = new Dictionary<Transform,(Quaternion, Vector3)>();
    private Transform pulsed, burst;
    private float pulseAt = -10;
    private void Aim(Transform body, Quaternion rotation, Vector3 position, bool snap)
    {
        aims[body] = (rotation,position);
        if (snap) { body.localRotation = rotation; body.localPosition = position; }
    }
    private void Pulse(int netId)
    {
        if (!bodies.TryGetValue(netId,out var body)) return;
        if (pulsed != null) pulsed.localScale = Vector3.one;
        pulsed = body; pulseAt = Time.time;
        if (burst == null) burst = Shape("Use flash",transform,Vector3.zero,Vector3.one,gold,PrimitiveType.Cylinder);
        burst.position = body.parent.position + Vector3.up * .08f;
    }
    private void Update()
    {
        float dt = Time.deltaTime;
        foreach (var pair in aims)
        {
            pair.Key.localRotation = Quaternion.RotateTowards(pair.Key.localRotation,pair.Value.rotation,240 * dt);
            pair.Key.localPosition = Vector3.MoveTowards(pair.Key.localPosition,pair.Value.position,2.5f * dt);
        }
        float t = (Time.time - pulseAt) / .5f;
        if (pulsed != null) pulsed.localScale = Vector3.one * (t < 1 ? 1 + .28f * Mathf.Sin(t * Mathf.PI) : 1);
        if (burst != null)
        {
            burst.gameObject.SetActive(t < 1);
            if (t < 1) burst.localScale = new Vector3(.4f + 2.6f * t,.015f,.4f + 2.6f * t);
        }
        if (GameSession.IsGamePlayer)
        {
            DrawState(false);
            ClientStage?.TickClientJet();
        }
        // Dust turning slowly in the sun shaft.
        if (motes.Count > 0)
        {
            Vector3 top = GridPoint(TempleTowerState.Source);
            for (int i = 0; i < motes.Count; i++)
            {
                float h = Mathf.Repeat(i * .37f + Time.time * .035f,1), a = i * 2.39f + Time.time * .2f, r = .2f + .8f * Mathf.Repeat(i * .61f,1);
                motes[i].localPosition = top + new Vector3(Mathf.Cos(a) * r,h * 9,Mathf.Sin(a) * r);
            }
        }
    }

    private TempleTowerStage clientStage;
    private TempleTowerStage ClientStage => clientStage != null ? clientStage : clientStage = GetComponent<TempleTowerStage>();
    public void OnLocalJump() { }
    public void OnLocalInteract() => ClientStage?.PredictPressSound();

    public TempleTowerDevice Select(Transform actor)
    {
        TempleTowerDevice best = null; float score = float.PositiveInfinity;
        foreach (var d in Devices)
        {
            if (!d.CanInteract(State)) continue;
            Vector3 delta = d.transform.position - actor.position;
            if (Mathf.Abs(delta.y) > 2.2f) continue;
            delta.y = 0;
            if (delta.magnitude > d.Range) continue;
            float cost = delta.magnitude - .8f * Vector3.Dot(actor.forward,delta.normalized);
            if (cost < score) { score = cost; best = d; }
        }
        return best;
    }
    public int RoomAt(Vector3 world)
    {
        var p = transform.InverseTransformPoint(world);
        for (int i = 0; i < 4; i++)
        {
            var h = layout.rooms[i];
            if (Mathf.Abs(p.x - h.center.x) <= h.size.x * .5f && Mathf.Abs(p.z - h.center.y) <= h.size.y * .5f) return i;
        }
        return 4;
    }

    // ---------- text (current language; the web page never receives it) ----------
    private static string B(int i) => Loc.T(Beast[i]);
    public static string BeastName(int i) => B(i);
    public static string WallName(int dir) => Loc.T(Walls[dir]);
    // The wall a beam leaves the light grid by: north 0, east 1, south 2, west 3.
    public static int ExitWall(Vector2Int c) => c.x > 2 ? 1 : c.x < -2 ? 3 : c.y > 2 ? 0 : 2;
    public string Observation(int page)
    {
        var s = State;
        switch (page)
        {
            case 0:
            {
                string t = "";
                for (int i = 0; i < 4; i++) t += (i == 0 ? "" : " · ") + B(i) + " → " + Loc.T(Walls[s.facing[i]]);
                return Loc.F("ROOF: {0}",t);
            }
            case 1: return Loc.F("ROOF: ELEPHANT 1·2·3 → JAR {0} · {1} · {2}",JarNames(s.wanted[0]),JarNames(s.wanted[1]),JarNames(s.wanted[2]));
            case 2: return Loc.F("THE EAGLE PASSED THROUGH EVERYTHING AND REACHED THE {0}",Loc.T(Walls[s.Eagle.x > 2 ? 1 : s.Eagle.x < -2 ? 3 : 0]));
            default: return "";
        }
    }

    private static string JarNames(int mask)
    {
        string t = "";
        for (int j = 0; j < 3; j++) if (TempleTowerState.Has(mask,j)) t += (t == "" ? "" : "+") + (j + 1);
        return t;
    }

    // Bottom HUD stack, from the control hint (NaWaBaGUI.Hint, top at H - 128) upward:
    // the carried relics. The stage's message is under the top bar.
    public const float HintTop = 128f, StackGap = 8f;
    public void DrawClientHud() => DrawHud();
    public void DrawHud()
    {
        float top = NaWaBaGUI.H - HintTop;
        if (State == null || StageSceneLoader.ResultShowing) return;
        NaWaBaGUI.Begin();
        top = NaWaBaGUI.H - HintTop;
        var s = State;
        // Carried relics: one inset tray, icons side by side.
        int carried = 0;
        for (int i = 0; i < 4; i++) if (TempleTowerState.Has(s.bag,i)) carried++;
        if (carried > 0 && s.pumping < 0)
        {
            var tray = new Rect((NaWaBaGUI.W - (carried * 42f + 14f)) * .5f,top - StackGap - 48f,carried * 42f + 14f,48f);
            NaWaBaGUI.Panel(tray,UITone.Inset);
            float x = tray.x + 11f;
            for (int i = 0; i < 4; i++) if (TempleTowerState.Has(s.bag,i))
            {
                GUI.DrawTexture(new Rect(x,tray.y + 5f,34,34),TempleGlyphs.Texture(i == 0 ? 8 : i - 1));
                x += 42f;
            }
        }
        if (s.pumping >= 0)
        {   // The three jars of this lane, near to far: water level and the line it has to pass.
            // At the top: the bottom of the picture is the elephant.
            var gauge = new Rect(NaWaBaGUI.W * .5f - 102,NaWaBaGUI.H * .1f + StackGap,204,46);
            NaWaBaGUI.Panel(gauge);
            for (int j = 0; j < 3; j++)
            {
                var band = new Rect(gauge.x + 6 + j * 65,gauge.y + 6,62,27);
                NaWaBaGUI.Fill(band,new Color(.08f,.17f,.2f));
                NaWaBaGUI.Fill(new Rect(band.x,band.y,band.width * s.water[s.pumping * 3 + j],band.height),new Color(.16f,.56f,.7f));
                NaWaBaGUI.Fill(new Rect(band.x + band.width * TempleTowerState.FullLine - 1,band.y,2,band.height),gold);
                NaWaBaGUI.Label(band,(j + 1).ToString(),16,Color.white);
            }
        }
        if (s.journal == 0) return;
        float leftEdge = (NaWaBaGUI.W - 550f) * .5f;
        float y = (NaWaBaGUI.H - 320f) * .5f;
        NaWaBaGUI.Panel(new Rect(leftEdge,y,550,320));
        NaWaBaGUI.Label(new Rect(leftEdge,y+8,550,32),Loc.T("신전 탐사 일지"),22,Color.white);
        y += 48;
        for (int page = 0; page < 3; page++)
            if (TempleTowerState.Has(s.pages,page)) DrawNote(Observation(page));
        for (int room = 0; room < s.usedHints.Length; room++)
            if (s.usedHints[room] > 0) DrawNote(TempleTowerStage.HintText(this,room,s.usedHints[room]));
        void DrawNote(string note)
        {
            NaWaBaGUI.Label(new Rect(leftEdge+12,y,526,31),note,15,Color.white,TextAnchor.MiddleLeft);
            y += 32;
        }
    }
}
