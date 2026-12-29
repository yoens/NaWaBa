using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public partial class WorldMapController
{
    // A separate altitude keeps the original tabletop and its authored layout intact.
    const float Sea = 500f;
    const float MapScale = 6.75f;
    const float DockRadius = 45f;
    const float ChartHeight = 225f;
    Vector2 chartCentre;
    const float Cell = 4f * MapScale;
    const int Columns = 56, Rows = 36;
    static readonly Vector2[] Ports = {
        new(-535.5f,-213.75f), new(-380.25f,319.5f), new(189,195.75f), new(567,-258.75f), new(-58.5f,-144)
    };
    static Vector3 World(Vector2 p, float y = 0) => new(p.x, Sea+y, p.y);
    static Vector2 Forward(float a) => new(Mathf.Sin(a*Mathf.Deg2Rad), Mathf.Cos(a*Mathf.Deg2Rad));
    readonly byte[] visited = new byte[Columns*Rows/8];
    readonly Color32[] pixels = new Color32[Columns*Rows];
    const float TrailRadius = 8f * MapScale;
    static readonly string[] IslandSounds = {
        "Snowball_PassBy", "Ghost_Wind_Loop", "Water_Flow_Loop", "Pedestrian_Footsteps_Loop", "Lens_Resonance"
    };
    static readonly Color[] CloudLight = {
        new(1f,.82f,.42f), new(.38f,.88f,.80f), new(.55f,1f,.45f), new(1f,.47f,.16f), new(.52f,.44f,1f)
    };
    float nextIslandSound;
    int audibleIsland=-1;
    bool atSea, overview, docked, dirty, ready;
    int known, trophies, nearest, helmEpoch, found = -1;
    Vector2 boat, destination;
    float bearing, course, speed, nextPacket, nextSave, reveal, spyYaw, spyPitch;
    string pilot = "", request = "", requester = "", packed;
    float expires, lastInput, pauseUntil;
    int remoteDrive, remoteTurn;
    long sequence, received;
    Texture2D mask;
    Material sky;
    LobbyWeather weather;
    Mesh cloudMesh;
    bool Guest => GameSession.IsGamePlayer;
    string LocalId => Guest ? GameClientSession.Instance.Transport.LocalPeerId : "host";
    bool Steering => Guest ? pilot == LocalId : string.IsNullOrEmpty(pilot);
    bool Known(int i) => i >= 0 && i < 5 && (known & (1<<i)) != 0;
    static string L(string ko, string en) => Loc.Korean ? ko : en;

    void BeginVoyage()
    {
        atSea = true;
        ready = !Guest;
        known = Guest ? 1 : WorldProgress.Ports;
        trophies = Guest ? 0 : WorldProgress.VoyageClears;
        if (!Known(selected)) selected = 0;
        mapCamera.orthographic = false;
        mapCamera.farClipPlane = 480;
        mapCamera.clearFlags = CameraClearFlags.SolidColor;
        mapCamera.backgroundColor = new Color(.40f,.72f,.96f);
        tableShip.localScale = Vector3.one*.072f;
        // Keep the aft deck visible from the chase camera.
        foreach(var part in tableShip.GetComponentsInChildren<MeshRenderer>())
            if(part.name=="sail-b") part.enabled=false;
        DeckTreasures.Attach(tableShip);
        foreach (var r in regions)
        {
            int i = r.RegionIndex;
            r.ShowLocked(false);
            if (i >= 5) { r.gameObject.SetActive(false); continue; }
            r.transform.localScale *= 1.65f;
            r.transform.position = World(Ports[i],4.6f);
        }
        BuildClouds();
        // The weather chosen at the lobby lever stays with the ship.
        weather = LobbyWeather.OverTheMap(mapCamera, sky);
        if (!Guest)
        {
            Unpack(PlayerPrefs.GetString(WorldProgress.FogKey,""));
            for (int i=0;i<5;i++) if (Known(i)) ClearFog(Ports[i],10*MapScale);
        }
        RefreshFog();
        Moor(selected);
        if(!Guest && selected==0 && known==1)
        {
            boat=Ports[0] + Vector2.down * 23f;
            nearest=0;
        }
        if(!Guest) ClearFog(boat,TrailRadius);
        Pose(2);
    }

    void BuildClouds()
    {
        mask = new Texture2D(Columns,Rows,TextureFormat.RGBA32,false,true) { wrapMode=TextureWrapMode.Clamp };
        sky = new Material(Resources.Load<Shader>("VoyageSea"));
        sky.SetTexture("_Chart",mask);
        sky.SetVector("_ChartSize",new Vector4(Columns*Cell,Rows*Cell,0,0));
        var layer = new GameObject("Sky islands - cloud layers",typeof(MeshFilter),typeof(MeshRenderer));
        layer.transform.position=World(Vector2.zero);
        var renderer=layer.GetComponent<MeshRenderer>();
        renderer.sharedMaterial=sky;
        renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows=false;

        // Each puff shares a centre in UV0. Sampling the chart at that centre keeps the
        // silhouette round when an explored cell clears, even along diagonal paths.
        var vertices=new List<Vector3>();
        var centres=new List<Vector3>();
        var normals=new List<Vector3>();
        var triangles=new List<int>();
        var random=new System.Random(293);
        float Range(float a,float b) => Mathf.Lerp(a,b,(float)random.NextDouble());
        void Puff(Vector3 centre,Vector3 radius)
        {
            centre.x*=MapScale;
            centre.z*=MapScale;
            radius.x*=MapScale;
            radius.z*=MapScale;
            const int slices=10, rings=6;
            int first=vertices.Count;
            for(int y=0;y<=rings;y++)
            {
                float angle=Mathf.PI*y/rings;
                for(int x=0;x<slices;x++)
                {
                    float a=Mathf.PI*2*x/slices;
                    var normal=new Vector3(Mathf.Cos(a)*Mathf.Sin(angle),Mathf.Cos(angle),Mathf.Sin(a)*Mathf.Sin(angle));
                    vertices.Add(centre+Vector3.Scale(normal,radius));
                    centres.Add(centre);
                    normals.Add(normal);
                    if(y==rings) continue;
                    int left=first+y*slices+x, right=first+y*slices+(x+1)%slices;
                    triangles.Add(left); triangles.Add(right); triangles.Add(left+slices);
                    triangles.Add(right); triangles.Add(right+slices); triangles.Add(left+slices);
                }
            }
        }
        for(int row=-20;row<=20;row++)
        for(int col=-34;col<=34;col++)
        {
            float x=col*5.5f+(row&1)*2.75f+Range(-1.65f,1.65f);
            float z=row*5.5f+Range(-1.6f,1.6f);
            float ridge=Mathf.PerlinNoise(30+x*.04f,30+z*.04f);
            Puff(new Vector3(x,Range(-3,-1)+ridge*3,z),new Vector3(Range(5.4f,8),Range(8f,14f)+ridge*6,Range(5.4f,8)));
        }
        // Distant cumulus below the flight path provide parallax and a sense of height.
        for(int j=0;j<360;j++)
            Puff(new Vector3(Range(-190,190),Range(-72,-38),Range(-160,160)),
                new Vector3(Range(5,17),Range(3,9),Range(5,14)));
        cloudMesh=new Mesh { name="Flight clouds",indexFormat=UnityEngine.Rendering.IndexFormat.UInt32 };
        cloudMesh.SetVertices(vertices);
        cloudMesh.SetNormals(normals);
        cloudMesh.SetUVs(0,centres);
        cloudMesh.SetTriangles(triangles,0);
        cloudMesh.UploadMeshData(true);
        layer.GetComponent<MeshFilter>().sharedMesh=cloudMesh;
    }

    void ClearFog(Vector2 p, float radius)
    {
        bool changed=false;
        int cx = Mathf.FloorToInt(p.x/Cell+Columns/2), cy = Mathf.FloorToInt(p.y/Cell+Rows/2);
        int n = Mathf.CeilToInt(radius/Cell);
        for(int y=Mathf.Max(0,cy-n);y<=Mathf.Min(Rows-1,cy+n);y++)
        for(int x=Mathf.Max(0,cx-n);x<=Mathf.Min(Columns-1,cx+n);x++)
        {
            int k=y*Columns+x;
            byte bit=(byte)(1<<(k%8));
            if((visited[k/8]&bit)!=0 || (new Vector2(x+.5f-Columns/2,y+.5f-Rows/2)*Cell-p).sqrMagnitude>radius*radius) continue;
            visited[k/8]|=bit;
            changed=dirty=true;
        }
        if (changed) RefreshFog();
    }

    bool clearingClouds;
    void RefreshFog()
    {
        // Save and relay exploration immediately; only the visual transition is delayed.
        packed=System.Convert.ToBase64String(visited);
        clearingClouds=true;
    }

    void FadeClouds(float dt)
    {
        if(!clearingClouds) return;
        clearingClouds=false;
        int step=Mathf.Max(1,Mathf.RoundToInt(dt*320));
        for(int k=0;k<pixels.Length;k++)
        {
            bool seen=(visited[k/8]&(1<<(k%8)))!=0;
            byte value=seen?(byte)Mathf.Min(255,pixels[k].r+step):(byte)0;
            if(seen && value<255) clearingClouds=true;
            pixels[k]=new Color32(value,value,value,255);
        }
        mask.SetPixels32(pixels);
        mask.Apply(false);
    }

    void Unpack(string data)
    {
        if(string.IsNullOrEmpty(data) || data==packed) return;
        try
        {
            var bytes=System.Convert.FromBase64String(data);
            if(bytes.Length!=visited.Length) return;
            bytes.CopyTo(visited,0);
            RefreshFog();
        }
        catch(System.FormatException) { }
    }

    void SaveSea()
    {
        if(!dirty || Guest) return;
        PlayerPrefs.SetString(WorldProgress.FogKey,packed);
        PlayerPrefs.Save();
        dirty=false;
        nextSave=Time.unscaledTime+4;
    }

    void OnApplicationPause(bool paused)
    {
        if(atSea && paused) SaveSea();
    }

    void OnApplicationQuit()
    {
        if(atSea) SaveSea();
    }

    void EndVoyage()
    {
        SaveSea();
        Destroy(mask);
        Destroy(sky);
        Destroy(cloudMesh);
    }

    void ResetVoyage()
    {
        System.Array.Clear(visited,0,visited.Length);
        known=1; trophies=0; found=-1; reveal=0;
        RefreshFog();
        ClearFog(Ports[0],10*MapScale);
        Moor(0);
        ClearFog(boat,TrailRadius);
        ChangePilot("");
        docked=false;
        confirmReset=false;
        Publish();
    }

    void Moor(int i)
    {
        selected=i; navigator="";
        boat=destination=Ports[i]+Vector2.down*14;
        bearing=course=0;
        speed=0;
        nearest=i;

    }

    void MoveShip(float dt,int drive,int turn)
    {
        bearing=Mathf.Repeat(bearing+turn*78f*dt,360);
        speed=Mathf.MoveTowards(speed,drive*(drive<0?18.6f:27f),dt*72);
        boat+=Forward(bearing)*speed*dt;
        nearest=-1;
        for(int i=0;i<5;i++)
        {
            Vector2 offset=boat-Ports[i];
            float distance=offset.magnitude;
            if(!Known(i) && distance<=DockRadius)
            {
                WorldProgress.Discover(i);
                known=WorldProgress.Ports;
                Reveal(i);
                ClearFog(Ports[i],10*MapScale);
                Publish();
            }
            const float limit=11;
            if(distance<limit) boat=Ports[i]+offset.normalized*limit;
            if(distance<=DockRadius && Known(i)) nearest=i;
        }
        boat.x=Mathf.Clamp(boat.x,-104*MapScale,104*MapScale);
        boat.y=Mathf.Clamp(boat.y,-64*MapScale,64*MapScale);
        ClearFog(boat,TrailRadius);
        if(Time.unscaledTime>nextSave) SaveSea();
    }

    void Reveal(int i)
    {
        found=i; reveal=1.6f;
        speed=0;
        NaWaBaAudio.Play(NaWaBaSfx.MapUnlock);
    }

    // The island exists throughout the flight. Only the surrounding mist responds to approach.
    void UpdateCloudLight(float now)
    {
        int closest=0;
        float distance=Vector2.Distance(boat,Ports[0]);
        for(int i=1;i<Ports.Length;i++)
        {
            float d=Vector2.Distance(boat,Ports[i]);
            if(d<distance) { closest=i; distance=d; }
        }
        float approach=overview ? 0 : 1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(48,159,distance));
        Vector2 port=Ports[closest];
        sky.SetVector("_Beacon",new Vector4(port.x,port.y,approach,Mathf.Sin(now*2+closest)*.12f+.88f));
        sky.SetColor("_Glow",CloudLight[closest]*weather.Glow);
        weather.Hush=docked ? 0 : approach;
        if(overview || docked || !ready || NaWaBaSettings.IsOpen || distance<50 || distance>148) return;
        if(closest==audibleIsland && now<nextIslandSound) return;
        audibleIsland=closest;
        nextIslandSound=now+8;
        NaWaBaAudio.PlayFile("NaWaBa_SFX_"+IslandSounds[closest], World(port,8), .6f, 235f);
    }

    void Pose(float dt)
    {
        FadeClouds(dt);
        float t=Time.unscaledTime;
        float ease=1-Mathf.Exp(-5*dt);
        for(int i=0;i<5;i++)
        {
            var island=regions[i].transform;
            island.position=World(Ports[i],4.6f+Mathf.Sin(.85f*t+i)*.15f);
        }
        UpdateCloudLight(t);
        var yaw=Quaternion.Euler(0,bearing,0);
        var anchor=World(boat,4.2f);
        tableShip.localScale=Vector3.one*(overview ? .15f : .072f);
        if(overview) anchor.y+=30f;
        float sway=.8f+weather.Rock*.3f;
        tableShip.SetPositionAndRotation(anchor+Vector3.up*(.12f*Mathf.Sin(t*1.8f)),
            yaw*Quaternion.Euler(Mathf.Sin(t)*2*sway,0,Mathf.Sin(t*1.6f)*3*sway));
        weather.Centre=World(boat);
        weather.ShowChart=overview;
        sky.SetVector("_Flight",new Vector4(boat.x,boat.y,overview?1:0,0));
        Vector3 eye, aim;
        float fov=53;
        mapCamera.orthographic=overview;
        if(overview) mapCamera.orthographicSize=ChartHeight;
        if(overview)
        {
            eye=World(chartCentre,ChartHeight);
            aim=World(chartCentre);
            fov=53;
        }
        else if(docked)
        {
            aim=World(Ports[selected],1.7f);
            eye=aim+new Vector3(0,23,-31);
        }
        else
        {
            var view=Quaternion.Euler(spyPitch,bearing+spyYaw,0);
            eye=anchor+view*new Vector3(0,5.6f,-15);
            aim=anchor+view*new Vector3(0,2.25f,6);
            for(int i=0;i<Ports.Length;i++)
            {
                var behind=new Vector2(eye.x,eye.z)-Ports[i];
                if(behind.sqrMagnitude<110) eye.y+=10*(1-Mathf.Clamp01((behind.magnitude-3)/7));
            }
            if(Keyboard.current?.fKey.isPressed==true && !NaWaBaSettings.IsOpen)
            {
                eye=anchor+Vector3.up*4.6f+view*Vector3.forward*4;
                aim=eye+view*Vector3.forward;
                fov=25;
            }
        }
        mapCamera.farClipPlane=Mathf.Max(700f,Mathf.Max(eye.y,mapCamera.transform.position.y)-Sea+120f);
        var cam=mapCamera.transform;
        var rot=overview?Quaternion.Euler(90,0,0):Quaternion.LookRotation(aim-eye);
        cam.SetPositionAndRotation(Vector3.Lerp(cam.position,eye,ease),Quaternion.Slerp(cam.rotation,rot,ease));
        mapCamera.fieldOfView=Mathf.Lerp(mapCamera.fieldOfView,fov,ease);
    }

    sealed class Sailor
    {
        public readonly RemoteAvatar model=new(20);
        public GameAvatar avatar;
        public Vector2 input;
        public float stamp;
        public long last;
    }
    readonly Dictionary<string,Sailor> sailors=new();
    readonly List<string> gone=new();

    Sailor Member(string id,string nickname,string character)
    {
        if(!sailors.TryGetValue(id,out var s))
        {
            s=new Sailor {avatar=new GameAvatar { id=id, nickname=nickname, character=character,
                px=.62f, pz=-1.48f, grounded=true }};
            sailors.Add(id,s);
        }
        if(string.IsNullOrEmpty(s.avatar.character)) s.avatar.character=character;
        s.stamp=Time.unscaledTime;
        return s;
    }

    void Deck(float dt)
    {
        gone.Clear();
        foreach(var pair in sailors)
        {
            var s=pair.Value;
            if(Time.unscaledTime-s.stamp>2) { gone.Add(pair.Key); continue; }
            var a=s.avatar;
            bool captain=pair.Key==(string.IsNullOrEmpty(pilot)?"host":pilot);
            if(!Guest)
            {
                Vector2 walk=Time.unscaledTime-s.stamp<.4f?s.input.normalized:Vector2.zero;
                if(captain)
                {
                    a.px=-.56f; a.pz=-2.44f; a.py=0; a.vy=0; a.rotY=0; a.grounded=true; a.speed=0;
                }
                else if(Time.unscaledTime>=pauseUntil)
                {
                    a.px=Mathf.Clamp(a.px+walk.x*dt,-.93f,.93f);
                    a.pz=Mathf.Clamp(a.pz+walk.y*dt,-2.45f,-.65f);
                    if(walk!=Vector2.zero) a.rotY=Mathf.Atan2(walk.x,walk.y)*Mathf.Rad2Deg;
                    a.speed=walk.magnitude*4;
                    a.vy-=dt*4;
                    a.py=Mathf.Max(0,a.py+dt*a.vy);
                    a.grounded=a.py<=0;
                    if(a.grounded) a.vy=0;
                }
            }
            // The stern rises by 0.81 m over the last three quarters of a metre.
            float deck=Mathf.Clamp((-a.pz-1.75f)*1.35f,0,.81f);
            var p=tableShip.position+tableShip.rotation*new Vector3(a.px,a.py+deck+.02f,a.pz);
            s.model.Apply(new GameAvatar {id=a.id,nickname=a.nickname,character=a.character,px=p.x,py=p.y,pz=p.z,
                rotY=a.rotY+bearing,grounded=a.grounded,vy=a.vy,speed=a.speed},Time.unscaledTime);
            s.model.Follow(dt);
            s.model.Root.transform.position=p;
            s.model.Root.transform.localScale=Vector3.one*.68f;
            s.model.Root.SetActive(!overview);
        }
        foreach(string id in gone) { sailors[id].model.Destroy(); sailors.Remove(id); }
    }

    void WriteVoyage(GameChart c)
    {
        c.seq=++sequence;
        c.known=known; c.trophies=trophies; c.fog=packed;
        c.seaX=boat.x; c.seaZ=boat.y; c.bearing=bearing;
        c.pilot=pilot; c.docked=docked; c.helmEpoch=helmEpoch;
        c.crew=new GameAvatar[sailors.Count];
        int n=0;
        foreach(var s in sailors.Values) c.crew[n++]=s.avatar;
    }

    void ReadVoyage(GameChart c)
    {
        if(c.seq<=received || c.known==0) return;
        received=c.seq;
        int fresh=c.known & ~known;
        if(ready && fresh!=0) for(int i=1;i<5;i++) if((fresh&(1<<i))!=0) Reveal(i);
        known=c.known; trophies=c.trophies;
        if(!Known(selected)) { selected=0; reveal=0; }
        Unpack(c.fog);
        destination=new Vector2(c.seaX,c.seaZ);
        course=c.bearing;
        if(c.docked && list!=null && c.index>=0 && c.index<list.stages.Count)
        {
            int port=list.stages[c.index].region;
            if(Known(port)) selected=port;
        }
        if(!ready || Vector2.Distance(boat,destination)>10) { boat=destination; bearing=course; }
        bool wasBrowsing=overview;
        if(helmEpoch!=c.helmEpoch)
        {
            pauseUntil=Time.unscaledTime+.55f;
            expires=0;
            overview=false;
        }
        pilot=c.pilot??""; helmEpoch=c.helmEpoch;
        if(c.docked!=docked) overview=false;
        docked=c.docked;
        if(wasBrowsing && !overview) Pose(2f);
        ready=true;
        if(c.crew!=null) foreach(var a in c.crew) Member(a.id,a.nickname,a.character).avatar=a;
    }

    void ChangePilot(string id)
    {
        pilot=id; request=""; requester="";
        helmEpoch++;
        remoteDrive=remoteTurn=0; speed=0;
        pauseUntil=Time.unscaledTime+.65f;
        bool wasBrowsing=overview;
        overview=false;
        if(wasBrowsing) Pose(2f);
        Publish();
    }

    public void ReceiveOrder(GameChart c,GamePeerRegistry.Peer peer)
    {
        if(!atSea) { Propose(c.index,peer.nickname); return; }
        if(Guest || loading || c.helmEpoch!=helmEpoch) return;
        if(string.IsNullOrEmpty(c.command))
        {
            if(list==null || c.index<0 || c.index>=list.stages.Count || !Known(list.stages[c.index].region)) return;
            if(!docked || regions[selected].RegionIndex!=list.stages[c.index].region) return;
            Propose(c.index,peer.nickname);
            return;
        }
        if(c.command=="ask" && !docked && pilot=="" && request=="")
        {
            request=peer.id; requester=peer.nickname; expires=Time.unscaledTime+8;
        }
        if(c.command=="return" && pilot==peer.id) { ChangePilot(""); return; }
        if(c.command=="dock" && pilot==peer.id && nearest>=0 && !docked && Time.unscaledTime>=pauseUntil) Dock(nearest);
        if(c.command!="move" && c.command!="jump") return;
        var s=Member(peer.id,peer.nickname,c.navigator?.Length<=64?c.navigator:"");
        if(c.seq<=s.last) return;
        s.last=c.seq;
        s.input=new Vector2(Mathf.Clamp(c.rudder,-1,1),Mathf.Clamp(c.thrust,-1,1));
        if(c.command=="jump" && s.avatar.grounded && pilot!=peer.id) s.avatar.vy=1.6f;
        if(pilot!=peer.id) return;
        lastInput=Time.unscaledTime;
        remoteDrive=(int)s.input.y; remoteTurn=(int)s.input.x;
    }

    void Order(string command,int drive=0,int turn=0)
    {
        var client=GameClientSession.Instance;
        client.Transport.Send("host",new GameChart {command=command, seq=++sequence, helmEpoch=helmEpoch,
            navigator=GameSession.SelectedCharacter?.CharacterId, thrust=drive,rudder=turn,
            stageEpoch=client.Gate.StageEpoch,runId=client.Gate.RunId}.ToJson(),
            command=="move"?MessageClass.State:MessageClass.Reliable,"voyage");
    }

    void Dock(int i)
    {
        if(Guest || docked || !Known(i) || Vector2.Distance(boat,Ports[i])>DockRadius) return;
        reveal=0;
        Moor(i);
        ClearFog(boat,TrailRadius);
        docked=true; confirmReset=false;
        ChangePilot("");
        SaveSea();
    }

    void TickVoyage(float dt)
    {
        float now=Time.unscaledTime;
        reveal=Mathf.Max(0,reveal-dt);
        var k=Keyboard.current;
        bool input=ready && k!=null && !NaWaBaSettings.IsOpen && now>=pauseUntil;
        bool sailing=input && !overview && !docked;
        int drive=sailing?(k.wKey.isPressed?1:0)-(k.sKey.isPressed?1:0):0;
        int turn=sailing?(k.dKey.isPressed?1:0)-(k.aKey.isPressed?1:0):0;
        bool jump=sailing && !Steering && k.spaceKey.wasPressedThisFrame;
        if(input && k.mKey.wasPressedThisFrame)
        {
            overview=!overview;
            if(overview)
            {
                chartCentre=boat;
                PanChart(Vector2.zero,0);
                if(Steering) speed=0;
            }
            Pose(2f);
            confirmReset=false;
        }
        else if(input && overview)
        {
            var pan=new Vector2((k.rightArrowKey.isPressed?1:0)-(k.leftArrowKey.isPressed?1:0),
                (k.upArrowKey.isPressed?1:0)-(k.downArrowKey.isPressed?1:0));
            PanChart(pan,dt);
        }
        else if(input && docked)
        {
            if(k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame) StartSelected();
            if(k.spaceKey.wasPressedThisFrame) Depart();
        }
        else if(sailing)
        {
            if(Guest && k.tKey.wasPressedThisFrame)
            {
                Order(Steering?"return":"ask");
                expires=Steering?0:now+8;
            }
            if(!Guest && k.tKey.wasPressedThisFrame && !Steering) ChangePilot("");
            if(Steering && k.eKey.wasPressedThisFrame && nearest>=0)
            {
                if(Guest) Order("dock"); else Dock(nearest);
            }
            if(k.fKey.isPressed && Mouse.current!=null)
            {
                Vector2 delta=Mouse.current.delta.ReadValue();
                spyYaw+=delta.x*.18f;
                spyPitch=Mathf.Clamp(spyPitch-delta.y*.12f,-18,14);
            }
            else { spyYaw=0; spyPitch=0; }
        }
        if(!sailing) { spyYaw=0; spyPitch=0; }
        bool scope=sailing && k.fKey.isPressed;
        if(!NaWaBaSettings.IsOpen)
        {
            Cursor.lockState=scope?CursorLockMode.Locked:CursorLockMode.None;
            Cursor.visible=!scope;
        }
        if(Guest)
        {
            if(ready && (now>=nextPacket || jump))
            {
                Order(jump?"jump":"move",drive,turn);
                nextPacket=now+.08f;
            }
            boat=Vector2.Lerp(boat,destination,1-Mathf.Exp(-14*dt));
            bearing=Mathf.LerpAngle(bearing,course,1-Mathf.Exp(-14*dt));
            nearest=-1;
            for(int i=0;i<5;i++) if(Known(i) && Vector2.Distance(boat,Ports[i])<=DockRadius) nearest=i;
        }
        else
        {
            var host=GameHostNet.Instance;
            if(now>expires || host?.Peers.Get(request)==null) request="";
            if(pilot!="" && host?.Peers.Get(pilot)==null) ChangePilot("");
            if(input && !docked && request!="" && k.yKey.wasPressedThisFrame) ChangePilot(request);
            var me=Member("host",GameSession.HostDisplayName,GameSession.SelectedCharacter?.CharacterId);
            me.input=new Vector2(turn,drive);
            if(jump && me.avatar.grounded) me.avatar.vy=1.6f;
            // The host's own chart or settings window only holds the ship while the host steers.
            bool held=Steering && (overview || NaWaBaSettings.IsOpen);
            if(!docked && !held && now>=pauseUntil && reveal<=0)
            {
                if(!Steering && now-lastInput>.35f) { remoteDrive=remoteTurn=0; speed=0; }
                MoveShip(Mathf.Min(dt,.1f),Steering?drive:remoteDrive,Steering?turn:remoteTurn);
            }
            if(host!=null && host.AnyoneInStage && now>=nextPacket)
            {
                nextPacket=now+.08f;
                var c=host.Stamp(new GameChart {index=Index});
                WriteVoyage(c);
                host.Transport.Broadcast(c.ToJson(),MessageClass.State,"voyage");
            }
        }
        Pose(dt);
        Deck(dt);
    }

    void PanChart(Vector2 direction,float dt)
    {
        chartCentre+=direction.normalized*(270f*dt);
        float limitX=Mathf.Max(0,Columns*Cell*.5f-ChartHeight*mapCamera.aspect);
        float limitZ=Mathf.Max(0,Rows*Cell*.5f-ChartHeight);
        chartCentre.x=Mathf.Clamp(chartCentre.x,-limitX,limitX);
        chartCentre.y=Mathf.Clamp(chartCentre.y,-limitZ,limitZ);
    }

    void Depart()
    {
        if(Guest || !docked) return;
        docked=false;
        bearing=180;
        Publish();
    }

    void DrawVoyage()
    {
        float w=VoyageChart.W,h=VoyageChart.H;
        void Ribbon(float y,string text,float size=19)
        {
            float width=Mathf.Min(w-24,NaWaBaGUI.Measure(text,(int)size).x+44);
            var r=new Rect((w-width)/2,y,width,40);
            VoyageChart.Frame(r);
            NaWaBaGUI.Label(r,text,(int)size,VoyageChart.Ink,shadow:false);
        }
        if(!ready) { Ribbon(h*.5f,L("항해 준비 중","Connecting")); return; }
        GUI.enabled=!NaWaBaSettings.IsOpen && reveal<=0;
        if(!Guest && !overview && !docked && VoyageChart.Button(new Rect(16,14,110,42),Loc.T("LOBBY"),UITone.Neutral,17)) ReturnToLobby();
        if(overview)
        {
            Ribbon(14,L("탐험 지도","Exploration Map"),24);
            for(int i=0;i<5;i++)
            {
                if(!Known(i)) continue;
                Vector3 p=mapCamera.WorldToViewportPoint(World(Ports[i],3));
                if(p.z<=0) continue;
                string name=Title(i)+((trophies&(1<<i))!=0?L("  ·  완료","  ·  Clear"):"");
                if(p.x<0 || p.x>1 || p.y<0 || p.y>1) continue;
                var tag=new Rect(w*p.x-82,h*(1-p.y)+46,164,38);
                VoyageChart.Frame(tag);
                NaWaBaGUI.Label(tag,name,17,VoyageChart.Ink,shadow:false);
            }
            Vector3 marker=mapCamera.WorldToViewportPoint(tableShip.position);
            if(marker.z>0)
                NaWaBaGUI.Fill(new Rect(w*marker.x-7,h*(1-marker.y)+12,14,4),VoyageChart.Red);
            Ribbon(h-56,L("↑ ↓ ← →: 지도 이동   ·   M: 닫기","Arrow keys: Pan   ·   M: Close"));
        }
        else if(docked)
        {
            Ribbon(14,Guest?L("M: 지도","M: Chart"):L("SPACE: 출항   ·   M: 지도","SPACE: Fly   ·   M: Chart"));
            DrawPanel();
        }
        else
        {
            string head=Steering?L("항해 중","Sailing"):L("승선 중","On deck");
            if(nearest>=0) head=Title(nearest)+(Steering?L("   E: 입항","   E: Dock"):"");
            if(reveal>0) head=L("새로운 섬 발견  ·  ","Discovered  ·  ")+Title(found)+(Steering?L("   E: 입항","   E: Dock"):"");
            else if(Time.unscaledTime<pauseUntil) head=L("조타 교대 중","Changing helm");
            Ribbon(14,head,22);
            if(reveal<=0)
            {
                string hint=Steering?L("W/S: 전진·후진   A/D: 회전","W/S: Fly   A/D: Turn"):
                    L("WASD: 이동   SPACE: 점프","WASD: Walk   SPACE: Jump");
                hint+=L("   F + 마우스: 망원경   M: 지도","   F + Mouse: Scope   M: Chart");
                if(Guest) hint+=Steering?L("   T: 반납","   T: Return"):L("   T: 조타 요청","   T: Request");
                else if(!Steering) hint+=L("   T: 회수","   T: Reclaim");
                Ribbon(h-58,hint,17);
            }
        }
        if(Guest && !Steering && Time.unscaledTime<expires) Ribbon(110,L("조타 승인 대기 중","Waiting for helm"));
        else if(request!="") Ribbon(110,requester+L("   Y: 조타 승인","   Y: Approve helm"));
        GUI.enabled=true;
    }
}
