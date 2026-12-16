using UnityEngine;

// Behind the great stone door of the ruin: walking in clears the water channel game.
[RequireComponent(typeof(Collider))]
public class AqueductExit : MonoBehaviour
{
    private AqueductStageController stage;

    private void Awake()
    {
        GetComponent<Collider>().isTrigger = true;
        stage = FindFirstObjectByType<AqueductStageController>();
        if (gameObject.scene.name == "Stage_Aqueduct")
        {
            var lintel = transform.parent.Find("Temple Passage/Inner Door Lintel");
            if (lintel != null)
            {
                Vector3 at = transform.parent.InverseTransformPoint(lintel.position);
                BuildThreshold(transform.parent,new Vector3(at.x,0,at.z-6),16);
            }
        }
    }

    // The same sun gate and twin runnels meet the runner on either side of the scene cut.
    public static void BuildThreshold(Transform parent, Vector3 at, float channelLength)
    {
        var gate = new GameObject("Twin stream gate").transform;
        gate.SetParent(parent,false); gate.localPosition = at;
        Color gold = new Color(.93f,.65f,.24f), jade = new Color(.10f,.38f,.34f);
        Transform Part(string name,Vector3 pos,Vector3 size,Color tint,PrimitiveType type=PrimitiveType.Cube)
        {
            var part = GameObject.CreatePrimitive(type);
            part.name=name; part.transform.SetParent(gate,false);
            part.transform.localPosition=pos; part.transform.localScale=size;
            var collider=part.GetComponent<Collider>(); collider.enabled=false; Destroy(collider);
            RuntimeMaterials.Paint(part.GetComponent<Renderer>(),tint);
            return part.transform;
        }
        for (int side=-1;side<=1;side+=2)
        {
            float x=side*1.65f;
            Part("Jade jamb",new Vector3(x,1.94f,0),new Vector3(.36f,3.88f,.40f),jade);
            Part("Gold jamb inlay",new Vector3(x,1.94f,-.21f),new Vector3(.09f,3.86f,.035f),gold);
            var channel=Part("Water channel",new Vector3(side*1.15f,.035f,2-channelLength*.5f),
                new Vector3(.31f,.034f,channelLength),jade);
            var water=Part("Flowing water",channel.localPosition+Vector3.up*.021f,
                new Vector3(.22f,.024f,channelLength),Color.white);
            var renderer=water.GetComponent<Renderer>();
            renderer.sharedMaterial=ChannelMaterial();
            for(int n=0;n<3;n++)
            {
                var ripple=Part("Ripple",new Vector3(side*1.15f,.073f,0),new Vector3(.17f,.009f,.065f),new Color(.55f,.84f,.77f));
                var animation=ripple.gameObject.AddComponent<Animation>();
                var clip=new AnimationClip { legacy=true,wrapMode=WrapMode.Loop };
                clip.SetCurve("",typeof(Transform),"localPosition.z",AnimationCurve.Linear(0,2-channelLength,5,2));
                animation.AddClip(clip,"Flow"); animation.Play("Flow"); animation["Flow"].time=n*5f/3f;
            }
        }
        Part("Lintel",new Vector3(0,4.03f,0),new Vector3(3.7f,.36f,.5f),jade);
        var sun=Part("Sun seal",new Vector3(0,4.04f,-.27f),new Vector3(.78f,.78f,.04f),Color.white,PrimitiveType.Quad);
        sun.GetComponent<Renderer>().sharedMaterial=TempleTowerView.PassageSun;
    }

    private static Material channelMaterial;
    private static Material ChannelMaterial()
    {
        if (channelMaterial == null)
        {
            channelMaterial = new Material(RuntimeMaterials.Template) { mainTexture=Resources.Load<Texture2D>("TempleGlyphs/TowerWater"),
                mainTextureScale=new Vector2(1,6) };
        }
        return channelMaterial;
    }

    private void OnTriggerStay(Collider other)
    {
        if (GameSession.IsGamePlayer) return;   // a game player's PC: the host confirms this
        ClimbActorController actor = other.GetComponentInParent<ClimbActorController>();
        if (actor != null && !actor.Frozen && stage != null) stage.OnExitReached();
    }
}
