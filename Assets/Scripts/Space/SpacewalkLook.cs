using UnityEngine;

// What the space walk shows on every PC (the host's stage sets it; on a game player's PC
// SpacewalkVisualSync does): the aim line of dots from the character to the chosen handhold, a
// ring on that handhold, the push power on the line (dots light up to it), and the safety line
// from the last handhold to the character while it flies.
public class SpacewalkLook : MonoBehaviour
{
    [SerializeField] private SpaceHandhold[] holds = new SpaceHandhold[0];
    [SerializeField] private Material dotMaterial, litMaterial, lineMaterial, ringMaterial;
    [SerializeField, Range(4, 30)] private int aimDots = 12;
    [SerializeField, Range(4, 40)] private int lineDots = 24;

    private Transform[] aim, line;
    private Renderer[] aimRenderers;
    private Transform ring;
    private bool built;

    public SpaceHandhold[] Holds => holds;
    public int Origin { get; set; }
    public int Target { get; set; } = -1;
    public float Charge { get; set; } = -1f;     // 0..1 while charging, -1 = not
    public bool Flying { get; set; }

    public void Configure(SpaceHandhold[] handholds, Material dot, Material lit, Material lineMat, Material ringMat)
    {
        holds = handholds;
        dotMaterial = dot;
        litMaterial = lit;
        lineMaterial = lineMat;
        ringMaterial = ringMat;
    }

    private void Build()
    {
        if (built) return;
        built = true;
        aim = new Transform[aimDots];
        aimRenderers = new Renderer[aimDots];
        for (int i = 0; i < aimDots; i++)
        {
            aim[i] = Dot("Aim Dot", 0.09f, dotMaterial).transform;
            aimRenderers[i] = aim[i].GetComponent<Renderer>();
        }
        line = new Transform[lineDots];
        for (int i = 0; i < lineDots; i++) line[i] = Dot("Safety Line", 0.05f, lineMaterial).transform;
        GameObject r = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Destroy(r.GetComponent<Collider>());
        r.name = "Target Ring";
        r.transform.SetParent(transform, false);
        r.transform.localScale = new Vector3(0.9f, 0.02f, 0.9f);
        Paint(r.GetComponent<Renderer>(), ringMaterial);
        ring = r.transform;
    }

    private GameObject Dot(string name, float size, Material m)
    {
        GameObject d = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(d.GetComponent<Collider>());
        d.name = name;
        d.transform.SetParent(transform, false);
        d.transform.localScale = Vector3.one * size;
        Paint(d.GetComponent<Renderer>(), m);
        d.SetActive(false);
        return d;
    }

    private static void Paint(Renderer r, Material m)
    {
        if (m != null) r.sharedMaterial = m;
        else RuntimeMaterials.Paint(r, Color.white);
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    private void LateUpdate()
    {
        Build();
        Transform who = ShownCharacter.Current;
        Vector3 body = who != null ? who.position + Vector3.up * 0.9f : transform.position;
        bool aiming = !Flying && Target >= 0 && Target < holds.Length && holds[Target] != null;

        ring.gameObject.SetActive(aiming);
        if (aiming)
        {
            Transform t = holds[Target].transform;
            ring.SetPositionAndRotation(t.position, t.rotation);
            float pulse = 1f + 0.12f * Mathf.Sin(Time.time * 6f);
            ring.localScale = new Vector3(0.9f * pulse, 0.02f, 0.9f * pulse);
        }
        for (int i = 0; i < aim.Length; i++)
        {
            aim[i].gameObject.SetActive(aiming);
            if (!aiming) continue;
            float k = (i + 1f) / (aim.Length + 1f);
            aim[i].position = Vector3.Lerp(body, holds[Target].transform.position, k);
            bool lit = Charge >= 0f && k <= Charge;
            Material want = lit ? litMaterial : dotMaterial;
            if (want != null && aimRenderers[i].sharedMaterial != want) aimRenderers[i].sharedMaterial = want;
        }

        bool tether = Flying && Origin >= 0 && Origin < holds.Length && holds[Origin] != null;
        for (int i = 0; i < line.Length; i++)
        {
            line[i].gameObject.SetActive(tether);
            if (tether) line[i].position = Vector3.Lerp(holds[Origin].transform.position, body, (i + 0.5f) / line.Length);
        }
    }
}
