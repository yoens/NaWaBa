using System.Collections.Generic;
using UnityEngine;

public sealed partial class TempleTowerView
{
    internal static Material PassageSun => Inlay("Sun");
    private static readonly Color jade = new Color(.07f,.46f,.41f), ivory = new Color(.97f,.87f,.62f);
    private static readonly string[] compassArt = { "Sun","Moon","River","Mountain" };
    private static readonly Dictionary<string,Material> inlays = new Dictionary<string,Material>();
    private static readonly Dictionary<string,Mesh> carvings = new Dictionary<string,Mesh>();

    private static Material Inlay(string motif)
    {
        if (inlays.TryGetValue(motif,out var cached) && cached != null) return cached;
        var tex = Resources.Load<Texture2D>("TempleGlyphs/Tower" + motif);
        var mat = new Material(RuntimeMaterials.Template) { name = "Temple " + motif, mainTexture = tex };
        mat.SetFloat("_Smoothness",motif == "Mirror" ? .94f : .46f);
        mat.SetFloat("_Metallic",motif == "Mirror" ? .52f : .24f);
        mat.EnableKeyword("_EMISSION");
        mat.SetTexture("_EmissionMap",tex);
        mat.SetColor("_EmissionColor",Color.white * (motif == "Mirror" ? .36f : .55f));
        return inlays[motif] = mat;
    }

    private static Material Patina(string pattern)
    {
        if (inlays.TryGetValue(pattern,out var cached) && cached != null) return cached;
        var map = Resources.Load<Texture2D>("TempleGlyphs/Tower"+pattern);
        var mat = new Material(RuntimeMaterials.Template) { name = "Carved "+pattern, mainTexture = map };
        mat.SetFloat("_Metallic",.22f); mat.SetFloat("_Smoothness",.39f);
        mat.EnableKeyword("_EMISSION"); mat.SetTexture("_EmissionMap",map);
        mat.SetColor("_EmissionColor",Color.white*.22f);
        return inlays[pattern]=mat;
    }

    private static Material SunbeamMaterial(bool reflected)
    {
        string key=reflected ? "Reflected sunlight" : "Skylight";
        if (inlays.TryGetValue(key,out var cached) && cached != null) return cached;
        var shader=Resources.Load<Shader>("TempleGlyphs/TowerSunbeam");
        if (shader==null || !shader.isSupported) return Haze(new Color(1,.82f,.44f),.20f,1.3f);
        var material=new Material(shader) { name=key };
        material.SetColor("_Tint",reflected ? new Color(2.1f,1.38f,.55f) : new Color(.36f,.26f,.12f));
        return inlays[key]=material;
    }

    // A closed, ridged leaf section. The broad ear has a lobed trailing edge and the
    // flight feathers have a pointed tip and a swept rachis. The back carries the same gilding.
    private Transform ReliefLeaf(Transform owner, bool ear, Vector3 at, Vector3 scale, Vector3 angles)
    {
        string key = ear ? "Fan ear" : "Flight feather";
        if (!carvings.TryGetValue(key,out var mesh) || mesh == null)
        {
            const int rows=20, sides=12;
            var vertices=new Vector3[(rows+1)*sides];
            var uv=new Vector2[vertices.Length];
            var tris=new List<int>();
            for (int i=0;i<=rows;i++)
            {
                float t=i/(float)rows;
                float span=Mathf.Pow(Mathf.Max(.001f,Mathf.Sin(Mathf.PI*t)),ear ? .68f : .8f);
                for (int j=0;j<sides;j++)
                {
                    float a=2*Mathf.PI*j/sides, x=Mathf.Cos(a);
                    float edge=ear && x>0 ? 1+.12f*Mathf.Sin(t*13) : 1;
                    vertices[i*sides+j]=new Vector3((ear ? .25f : .13f)*t*t+x*span*edge*.5f,
                        t,Mathf.Sin(a)*span*.12f-.14f*t*t);
                    uv[i*sides+j]=new Vector2(.5f+.5f*x,t);
                    if(i==rows) continue;
                    int n=i*sides+j, next=i*sides+(j+1)%sides;
                    tris.Add(n); tris.Add(n+sides); tris.Add(next);
                    tris.Add(next); tris.Add(n+sides); tris.Add(next+sides);
                }
            }
            mesh=new Mesh { name=key,vertices=vertices,uv=uv };
            mesh.SetTriangles(tris,0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            carvings[key]=mesh;
        }
        var piece=new GameObject(key);
        piece.transform.SetParent(owner,false); piece.transform.localPosition=at;
        piece.transform.localRotation=Quaternion.Euler(angles); piece.transform.localScale=scale;
        piece.AddComponent<MeshFilter>().sharedMesh=mesh;
        piece.AddComponent<MeshRenderer>().sharedMaterial=Patina(ear ? "Basalt" : "Plume");
        return piece.transform;
    }

    private void SerpentCoil(Transform parent)
    {
        const string key="Spiral coils";
        if (!carvings.TryGetValue(key,out var mesh) || mesh==null)
        {
            const int rings=112, sides=14;
            var verts=new Vector3[(rings+1)*(sides+1)];
            var uv=new Vector2[verts.Length];
            var triangles=new List<int>();
            for (int i=0;i<=rings;i++)
            {
                float t=i/(float)rings, angle=t*2*Mathf.PI*2.38f, radius=Mathf.Lerp(.50f,.11f,t);
                var outward=new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
                var centre=outward*radius + Vector3.up*(.115f+t*.48f);
                float width=Mathf.Lerp(.027f,.159f,Mathf.Clamp01(t*8));
                for (int j=0;j<=sides;j++)
                {
                    int n=i*(sides+1)+j;
                    float a=2*Mathf.PI*j/sides;
                    verts[n]=centre+width*(outward*Mathf.Cos(a)+Vector3.up*Mathf.Sin(a));
                    uv[n]=new Vector2(t*2.5f,j/(float)sides);
                    if(i==rings || j==sides) continue;
                    triangles.Add(n); triangles.Add(n+1); triangles.Add(n+sides+1);
                    triangles.Add(n+1); triangles.Add(n+sides+2); triangles.Add(n+sides+1);
                }
            }
            mesh=new Mesh { name=key,vertices=verts,uv=uv };
            mesh.SetTriangles(triangles,0); mesh.RecalculateNormals(); mesh.RecalculateBounds(); carvings[key]=mesh;
        }
        var coil=new GameObject(key);
        coil.transform.SetParent(parent,false);
        coil.AddComponent<MeshFilter>().sharedMesh=mesh;
        coil.AddComponent<MeshRenderer>().sharedMaterial=Patina("Scales");
    }

    private Transform ArtTile(string motif, Transform parent, Vector3 at, float size, Quaternion turn)
    {
        var tile = Shape(motif + " inlay",parent,at,Vector3.one * size,Color.white,PrimitiveType.Quad);
        tile.localRotation = turn;
        tile.GetComponent<Renderer>().sharedMaterial = Inlay(motif);
        return tile;
    }

    // A tapered carving following a cubic Bezier. Opposite sides share the same casting.
    private void Casting(string label, Transform parent, Vector3 origin, float side, Color tint,
        Vector3 p1, Vector3 p2, Vector3 end, float radius, float tip, float depth = 1)
    {
        if (!carvings.TryGetValue(label,out Mesh mesh) || mesh == null)
        {
            const int rings = 20, sides = 12;
            var vertices = new Vector3[(rings + 1) * sides + 2];
            var indices = new List<int>((rings + 1) * sides * 6);
            for (int i = 0; i <= rings; i++)
            {
                float t = i / (float)rings, u = 1 - t;
                Vector3 centre = 3*u*u*t*p1 + 3*u*t*t*p2 + t*t*t*end;
                Vector3 along = (u*u*p1 + 2*u*t*(p2-p1) + t*t*(end-p2)).normalized;
                Vector3 across = Vector3.ProjectOnPlane(Vector3.right,along).normalized;
                Vector3 up = Vector3.Cross(along,across);
                float r = Mathf.Lerp(radius,tip,t);
                for (int j = 0; j < sides; j++)
                {
                    float angle = j * 2 * Mathf.PI / sides;
                    int index = i*sides+j, next = i*sides+(j+1)%sides;
                    vertices[index] = centre + r*(across*Mathf.Cos(angle) + up*(depth*Mathf.Sin(angle)));
                    if (i == rings) continue;
                    indices.Add(index); indices.Add(next); indices.Add(index+sides);
                    indices.Add(next); indices.Add(next+sides); indices.Add(index+sides);
                }
            }
            int cap = vertices.Length - 2;
            vertices[cap+1] = end;
            for (int j = 0; j < sides; j++)
            {
                int next = (j+1)%sides;
                indices.Add(cap); indices.Add(next); indices.Add(j);
                indices.Add(cap+1); indices.Add(rings*sides+j); indices.Add(rings*sides+next);
            }
            mesh = new Mesh { name = label, vertices = vertices };
            mesh.SetTriangles(indices,0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            carvings[label] = mesh;
        }
        var piece = new GameObject(label);
        piece.transform.SetParent(parent,false);
        piece.transform.localPosition = origin;
        piece.transform.localScale = new Vector3(side,1,1);
        piece.AddComponent<MeshFilter>().sharedMesh = mesh;
        piece.AddComponent<MeshRenderer>().sharedMaterial = skins.TryGetValue(tint,out var skin) && skin != null
            ? skin : RuntimeMaterials.Lit(tint);
    }

    private void ElephantRegalia(Transform e, int side)
    {
        Casting("Curved ivory",e,new Vector3(side*.32f,1.86f,1.22f),side,ivory,
            new Vector3(.10f,-.36f,.26f),new Vector3(.32f,-.27f,.74f),new Vector3(.31f,.13f,.88f),.115f,.008f);
        Part(e,"Ivory socket",new Vector3(side*.34f,1.82f,1.27f),new Vector3(.27f,.30f,.24f),
            new Vector3(35,0,side*12),PrimitiveType.Sphere,gold);
        Part(e,"Temple cloth",new Vector3(side*.78f,1.68f,-.36f),new Vector3(.09f,.88f,1.15f),
            Vector3.zero,PrimitiveType.Sphere,jade).GetComponent<Renderer>().sharedMaterial=Patina("Brocade");
        for (int i = 0; i < 5; i++)
            Part(e,"Hammered fringe",new Vector3(side*.81f,1.31f,-.79f+.21f*i),new Vector3(.07f,.22f,.13f),
                new Vector3(0,0,side*8),PrimitiveType.Sphere,gold);
        for (int i = 0; i < 2; i++)
            Shape("Anklet",e,new Vector3(side*.5f,.23f,i == 0 ? .35f : -.95f),
                new Vector3(.54f,.048f,.54f),gold,PrimitiveType.Cylinder);
        Part(e,"Brow ridge",new Vector3(side*.36f,2.42f,1.21f),new Vector3(.31f,.09f,.14f),
            new Vector3(0,side*20,side*16),PrimitiveType.Sphere,hide);
        Part(e,"Forehead chain",new Vector3(side*.18f,2.51f,1.20f),new Vector3(.06f,.42f,.07f),
            new Vector3(-25,0,-side*42),PrimitiveType.Sphere,gold);
        if (side == 1)
        {
            Part(e,"Brow jewel",new Vector3(0,2.36f,1.34f),new Vector3(.20f,.31f,.10f),
                Vector3.zero,PrimitiveType.Sphere,jade);
            Casting("Elephant tail",e,new Vector3(.09f,1.74f,-1.30f),1,hide,
                new Vector3(.38f,-.28f,-.19f),new Vector3(.32f,-.80f,-.15f),new Vector3(.12f,-1.18f,-.05f),.075f,.038f);
        }
    }

    private void OracleCarving(Transform t)
    {
        Shape("Oracle collar",t,Vector3.up*1.24f,new Vector3(.69f,.09f,.54f),gold,PrimitiveType.Cylinder);
        for (int side = -1; side <= 1; side += 2)
        {
            Part(t,"Oracle cheek",new Vector3(side*.20f,1.53f,-.18f),new Vector3(.13f,.32f,.11f),
                new Vector3(0,0,-side*22),PrimitiveType.Sphere,gold);
            Part(t,"Oracle eye",new Vector3(side*.10f,1.59f,-.218f),new Vector3(.12f,.046f,.04f),
                new Vector3(0,0,side*14),PrimitiveType.Sphere,ivory);
            Part(t,"Oracle ear spool",new Vector3(side*.29f,1.51f,0),new Vector3(.18f,.20f,.12f),
                Vector3.zero,PrimitiveType.Sphere,gold);
        }
        Part(t,"Oracle diadem",new Vector3(0,1.78f,0),new Vector3(.49f,.10f,.44f),
            Vector3.zero,PrimitiveType.Cylinder,gold);
    }

    private void ObservatoryMirror(Transform t)
    {
        var centre = Vector3.up * 1.45f;
        Shape("Bronze mirror back",t,centre,new Vector3(.14f,1.20f,1.67f),gold,solid:true);
        for (int side = -1; side <= 1; side += 2)
        {
            var face = ArtTile("Mirror",t,centre + Vector3.right*(side*.073f),1,Quaternion.Euler(0,-side*90,0));
            face.localScale = new Vector3(1.57f,1.10f,1);
            Part(t,"Mirror hinge",
                centre + Vector3.forward*(side*.86f),new Vector3(.23f,.23f,.22f),Vector3.zero,PrimitiveType.Sphere,jade);
        }
        Shape("Mirror pivot",t,Vector3.up*.75f,new Vector3(.26f,.18f,.26f),gold,PrimitiveType.Cylinder);
    }

    private void SolarCrown(Transform disc)
    {
        for (int i = 0; i < 12; i++)
        {
            Quaternion turn = Quaternion.Euler(0,i*30,0);
            var ray = Shape("Sun corona",disc,turn*(Vector3.forward*.67f),new Vector3(.11f,.055f,i%2==0 ? .41f : .26f),gold,
                PrimitiveType.Sphere);
            ray.localRotation = turn;
        }
        ArtTile("Sun",disc,Vector3.up*.063f,.72f,FaceUp);
    }

    private static Mesh vessel;
    private void OfferingJar(Transform jar)
    {
        // The profile turns back into the mouth so the water level can be seen from above.
        if (vessel == null)
        {
            var profile = new Vector2[] { new(.22f,-.13f),new(.27f,-.08f),new(.27f,-.04f),
                new(.44f,.12f),new(.51f,.36f),new(.49f,.48f),new(.38f,.60f),new(.28f,.68f),
                new(.28f,.77f),new(.37f,.81f),new(.39f,.87f),new(.35f,.90f),new(.30f,.85f),
                new(.24f,.76f),new(.24f,.67f),new(.43f,.47f),new(.45f,.34f),new(.24f,.03f),new(.002f,.02f) };
            const int sides = 36;
            var vertices = new Vector3[profile.Length*sides];
            var faces = new[] { new List<int>(),new List<int>(),new List<int>() };
            for (int i=0; i<profile.Length; i++)
                for (int j=0; j<sides; j++)
                {
                    float a = j*2*Mathf.PI/sides;
                    int n = i*sides+j, next = i*sides+(j+1)%sides;
                    vertices[n] = new Vector3(Mathf.Cos(a)*profile[i].x,profile[i].y,Mathf.Sin(a)*profile[i].x);
                    if (i+1 == profile.Length) continue;
                    var tris = faces[i>=12 ? 2 : i>=8 || i==1 ? 1 : 0];
                    tris.Add(n); tris.Add(n+sides); tris.Add(next);
                    tris.Add(next); tris.Add(n+sides); tris.Add(next+sides);
                }
            vessel = new Mesh { name = "Open offering jar",vertices = vertices,subMeshCount = 3 };
            for (int i=0; i<faces.Length; i++) vessel.SetTriangles(faces[i],i);
            vessel.RecalculateNormals(); vessel.RecalculateBounds();
        }
        jar.gameObject.AddComponent<MeshFilter>().sharedMesh = vessel;
        jar.gameObject.AddComponent<MeshRenderer>().sharedMaterials = new[] {
            RuntimeMaterials.Lit(jarTint),looks?.gold ?? RuntimeMaterials.Lit(gold),RuntimeMaterials.Lit(dark) };
    }

    private readonly List<Mesh> masonry = new List<Mesh>();
    private Material masonryMaterial;
    private Material poolMaterial;

    private void DressSanctuary()
    {
        // Give each existing wall metre-scale stone courses, including walls baked in older scenes.
        masonryMaterial = new Material(looks != null && looks.stoneDark != null ? looks.stoneDark : RuntimeMaterials.Template);
        masonryMaterial.mainTexture = Resources.Load<Texture2D>("TempleGlyphs/TowerAshlar");
        var blocks = new Dictionary<Vector3,Mesh>();
        foreach (var filter in GetComponentsInChildren<MeshFilter>(true))
        {
            if (filter.name != "Moss stone wall" && filter.name != "Great wall" && filter.name != "Tower course") continue;
            var size = filter.transform.localScale;
            if (!blocks.TryGetValue(size,out var block))
            {
                block = Instantiate(filter.sharedMesh);
                Vector3[] verts = block.vertices, normals = block.normals;
                var uv = new Vector2[verts.Length];
                for (int i = 0; i < uv.Length; i++)
                {
                    var p = Vector3.Scale(verts[i],size);
                    uv[i] = new Vector2(Mathf.Abs(normals[i].x) > .5f ? p.z : p.x,
                        Mathf.Abs(normals[i].y) > .5f ? p.z : p.y) / 3.4f;
                }
                block.uv = uv;
                blocks[size] = block; masonry.Add(block);
            }
            filter.sharedMesh = block;
            filter.GetComponent<MeshRenderer>().sharedMaterial = masonryMaterial;
        }
        // Ceremonial door jambs leave the clear opening and every interaction point free.
        Portal(new Vector3(0,0,11.62f),0);
        Portal(new Vector3(-11.64f,0,24),-90);
        Portal(new Vector3(11.64f,0,24),90);
        Portal(new Vector3(8,0,35.52f),0);
        for (int face=0; face<4; face++)
        {
            var turn=Quaternion.Euler(0,90*face,0);
            for (int side=-1; side<=1; side+=2)
            {
                Vector3 at=TowerCentre + turn*new Vector3(side*1.85f,5.8f,-3.16f);
                var banner=Shape("Woven tower standard",transform,at,new Vector3(1.15f,4.4f,1),Color.white,PrimitiveType.Quad);
                banner.localRotation=turn; banner.GetComponent<Renderer>().sharedMaterial=Patina("Brocade");
                var hanger=Shape("Standard rail",transform,at+Vector3.up*2.2f,new Vector3(1.42f,.13f,.16f),gold);
                hanger.localRotation=turn;
                var pendant=Shape("Standard pendant",transform,at-Vector3.up*2.29f,new Vector3(.27f,.27f,.09f),gold);
                pendant.localRotation=turn*Quaternion.Euler(0,0,45);
            }
        }
        // Gilded feather headdress above the great entrance face, seen from the lookout.
        for (int side = -1; side <= 1; side += 2)
        {
            Part(transform,"Mask eye inlay",new Vector3(side*2.1f,16.2f,-2.25f),new Vector3(1.24f,.54f,.24f),
                Vector3.zero,PrimitiveType.Sphere,jade);
            for (int i=0; i<6; i++)
                Part(transform,"Crest feather",new Vector3(side*(.65f+i*.88f),19.12f-i*.28f,-2.65f),
                    new Vector3(.74f,3.6f-i*.28f,.43f),new Vector3(0,0,-side*(10+i*7)),
                    PrimitiveType.Sphere,i%2==0 ? gold : jade);
        }
        for (int side = -1; side <= 1; side += 2)
            for (int bay = 0; bay < 7; bay++)
                ArtTile("Wind",transform,new Vector3(side*33.79f,13,6+8*bay),3.05f,Quaternion.Euler(0,side*90,0));
    }

    private void Portal(Vector3 at, float yaw)
    {
        Transform portal = new GameObject("Gilded portal").transform;
        portal.SetParent(transform,false); portal.localPosition = at; portal.localRotation = Quaternion.Euler(0,yaw,0);
        for (int side = -1; side <= 1; side += 2)
        {
            float x = side*2.6f;
            Shape("Fluted jamb",portal,new Vector3(x,2.58f,0),new Vector3(.70f,5.16f,.35f),jade);
            for (int flute = -1; flute <= 1; flute++)
                Shape("Vertical fillet",portal,new Vector3(x+flute*.22f,2.56f,-.18f),new Vector3(.085f,4.68f,.10f),gold);
            Shape("Stepped capital",portal,new Vector3(x,4.97f,-.03f),new Vector3(1.02f,.27f,.48f),gold);
        }
        Shape("Lintel",portal,new Vector3(0,5.28f,0),new Vector3(6.25f,.46f,.46f),jade);
        Shape("Cornice",portal,new Vector3(0,5.60f,0),new Vector3(6.56f,.18f,.55f),gold);
        for (int i = -3; i <= 3; i++)
            Part(portal,"Lozenge inlay",new Vector3(i*.79f,5.29f,-.24f),new Vector3(.25f,.25f,.045f),
                new Vector3(0,0,45),PrimitiveType.Cube,gold);
    }

    private void OnDestroy()
    {
        foreach (var block in masonry) Destroy(block);
        if (masonryMaterial != null) Destroy(masonryMaterial);
        if (poolMaterial != null) Destroy(poolMaterial);
    }
}

