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
    private bool routeReady;
    [SerializeField, HideInInspector] private SpaceHandhold oxygenPod;
    internal int PodAnchor { get; private set; } = -1;
    internal bool IsPod(SpaceHandhold grip) => oxygenPod != null && grip == oxygenPod;

    internal void ShowPod(int anchor)
    {
        if (oxygenPod == null || anchor == PodAnchor) return;
        PodAnchor = anchor;
        bool visible = anchor >= 0 && anchor < holds.Length;
        if (visible)
        {
            Transform grip = holds[anchor].transform;
            float side = grip.localPosition.x >= 0f ? 1f : -1f;
            oxygenPod.transform.position = grip.position + grip.parent.TransformVector(new Vector3(side * 5f, 2f, 2f));
        }
        oxygenPod.gameObject.SetActive(visible);
    }

    public SpaceHandhold[] Holds => holds;
    public int Origin { get; set; }
    public int Target { get; set; } = -1;
    public float Charge { get; set; } = -1f;     // 0..1 while charging, -1 = not
    public bool Flying { get; set; }
    public float SafeLimit { get; set; }
    public bool TooFast { get; set; }
    internal enum ApproachMode { None, Ready, Divert, Braking, Coasting }
    internal ApproachMode Approach { get; set; }
    internal float MetresLeft, FlightSpeed, WindowStart, WindowEnd;

    public void DrawPushGauge()
    {
        if (Approach != ApproachMode.None)
        {
            DrawLandingGauge();
            return;
        }
        if (Charge < 0f) return;
        float width = Mathf.Min(310f, NaWaBaGUI.W * 0.72f);
        Rect card = new Rect((NaWaBaGUI.W - width) * 0.5f, 52f, width, 62f);
        NaWaBaGUI.Panel(card);
        Color safe = new Color(0.19f, 0.83f, 0.74f);
        Color fast = new Color(1f, 0.42f, 0.24f);
        string state = Loc.T(TooFast ? "FAST APPROACH" : "NORMAL APPROACH");
        NaWaBaGUI.Label(new Rect(card.x, card.y + 3f, width, 27f),
            Loc.T("PUSH FORCE") + "  " + Mathf.RoundToInt(Charge * 100f) + "%   ·   " + state,
            18, TooFast ? fast : Color.white);
        Rect bar = new Rect(card.x + 18f, card.y + 37f, width - 36f, 10f);
        float split = bar.width * SafeLimit;
        NaWaBaGUI.Fill(new Rect(bar.x, bar.y, split, bar.height), safe);
        NaWaBaGUI.Fill(new Rect(bar.x + split, bar.y, bar.width - split, bar.height), fast);
        NaWaBaGUI.Fill(new Rect(bar.x + split - 1f, bar.y - 2f, 2f, 14f), Color.black);
        NaWaBaGUI.Fill(new Rect(bar.x + bar.width * Charge - 2f, bar.y - 5f, 4f, 20f), Color.white);
    }

    private void DrawLandingGauge()
    {
        float eta = MetresLeft / Mathf.Max(0.01f, FlightSpeed);
        bool window = eta >= WindowStart && eta <= WindowEnd;
        string cue = Approach switch
        {
            ApproachMode.Braking => "BRAKING",
            ApproachMode.Coasting => "THRUSTER SPENT",
            ApproachMode.Divert => "JUMP: DIVERT",
            _ => window ? "BRAKE NOW" : eta < WindowStart ? "LATE BRAKE" : "APPROACH",
        };
        Color green = new Color(0.19f, 0.83f, 0.74f);
        float width = Mathf.Min(360f, NaWaBaGUI.W * 0.8f);
        Rect card = new Rect((NaWaBaGUI.W - width) * 0.5f, 52f, width, 60f);
        NaWaBaGUI.Panel(card);
        NaWaBaGUI.Label(new Rect(card.x, card.y + 3f, width, 27f),
            $"{Loc.T(cue)}   {MetresLeft:0.0} m   {FlightSpeed:0.0} m/s", 18,
            Approach == ApproachMode.Ready && window ? green : Color.white);
        if (Approach != ApproachMode.Ready && Approach != ApproachMode.Divert) return;
        Rect bar = new Rect(card.x + 18f, card.y + 38f, width - 36f, 9f);
        const float horizon = 1.5f;
        NaWaBaGUI.Fill(bar, new Color(0.28f, 0.31f, 0.37f));
        NaWaBaGUI.Fill(new Rect(bar.xMax - bar.width * WindowEnd / horizon, bar.y,
            bar.width * (WindowEnd - WindowStart) / horizon, bar.height), green);
        float marker = bar.xMax - bar.width * Mathf.Clamp01(eta / horizon);
        NaWaBaGUI.Fill(new Rect(marker - 2f, bar.y - 4f, 4f, 17f), Color.white);
    }

    private void Awake() => AddRelayRoute(holds);

    // Both peers extend the saved course before the first target is selected.
    internal SpaceHandhold[] AddRelayRoute(SpaceHandhold[] original)
    {
        if (routeReady || oxygenPod != null) return holds;
        if (original == null || original.Length < 11 || original[5] == null || original[10] == null ||
            original[6] == null || !original[5].Checkpoint || !original[10].Checkpoint) return original;
        routeReady = true;
        var route = new System.Collections.Generic.List<SpaceHandhold>(original);
        Transform parent = original[5].transform.parent;
        Vector3 start = original[5].transform.localPosition;
        Vector3 end = original[10].transform.localPosition;
        Vector3[] offsets = { new Vector3(5f, 4f, 0f), new Vector3(9f, 7f, 0f), new Vector3(6f, 4f, 0f) };
        for (int i = 0; i < offsets.Length; i++)
        {
            SpaceHandhold grip = Instantiate(original[6], parent);
            grip.name = "Relay Satellite " + (i + 1);
            grip.transform.localPosition = Vector3.Lerp(start, end, (i + 1f) / 4f) + offsets[i];
            Transform frame = grip.transform;
            Part(frame, "Instrument Bus", PrimitiveType.Cube, new Vector3(0f, -1.85f, 0f),
                new Vector3(1.45f, 1f, 1.3f), new Color(0.69f, 0.49f, 0.21f));
            for (int side = -1; side <= 1; side += 2)
            {
                for (int cell = 0; cell < 3; cell++)
                    Part(frame, "Solar Cells", PrimitiveType.Cube, new Vector3(side * (1.25f + cell * 1.07f), -1.85f, 0f),
                        new Vector3(1.02f, 0.08f, 1.75f), new Color(0.12f, 0.27f, 0.53f));
            }
            route.Insert(10 + i, grip);
        }
        if (original.Length == 14 && original[13].Final)
            ExtendDomeApproach(route, original);
        oxygenPod = Instantiate(original[6], parent);
        oxygenPod.name = "Emergency Oxygen Pod";
        for (int side = -1; side <= 1; side += 2)
            Part(oxygenPod.transform, "Oxygen Tank", PrimitiveType.Capsule, new Vector3(side * 0.48f, -1.65f, 0f),
                new Vector3(0.8f, 1.05f, 0.8f), new Color(0.2f, 0.88f, 0.62f));
        Transform beacon = Part(oxygenPod.transform, "Supply Beacon", PrimitiveType.Sphere, new Vector3(0f, 0.6f, 0f),
            Vector3.one * 0.48f, Color.white);
        if (ringMaterial != null) beacon.GetComponent<Renderer>().sharedMaterial = ringMaterial;
        oxygenPod.gameObject.SetActive(false);
        route.Insert(route.Count - 1, oxygenPod);
        holds = route.ToArray();
        Transform planet = Part(parent, "Ringed Planet", PrimitiveType.Sphere, end + new Vector3(-68f, 21f, 99f),
            Vector3.one * 35f, new Color(0.81f, 0.55f, 0.37f));
        for (int i = 0; i < 2; i++)
        {
            var band = new GameObject("Orbital Ring").AddComponent<LineRenderer>();
            band.transform.SetParent(parent, false);
            band.transform.localPosition = planet.localPosition;
            band.transform.localRotation = Quaternion.Euler(18f, 0f, -22f);
            band.useWorldSpace = false;
            band.loop = true;
            band.positionCount = 96;
            band.widthMultiplier = i == 0 ? 1.15f : 0.55f;
            band.sharedMaterial = RuntimeMaterials.Lit(new Color(0.85f, 0.73f, 0.56f));
            for (int k = 0; k < band.positionCount; k++)
            {
                float angle = k * (2f * Mathf.PI / band.positionCount);
                band.SetPosition(k, new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * (26f + i * 3f));
            }
        }
        return holds;
    }

    private static void ExtendDomeApproach(System.Collections.Generic.List<SpaceHandhold> route, SpaceHandhold[] original)
    {
        Transform parent = original[10].transform.parent;
        Transform root = parent.parent;
        Vector3 shift = new Vector3(41.5f, 3f, -9f);
        Transform station = root.Find("Station");
        if (station == null) return;
        Transform exterior = new GameObject("Survey Wing").transform;
        exterior.SetParent(parent, false);
        for (int i = station.childCount - 1; i >= 0; i--)
        {
            Transform part = station.GetChild(i);
            if (part.name == "Observatory Dome" || part.name == "Dome Ring" || part.name == "Dome Base" ||
                (part.GetComponent<Light>() != null && part.localPosition.z > original[10].transform.localPosition.z))
            {
                part.localPosition += shift;
                part.SetParent(exterior, true);
            }
        }
        Transform hatch = root.Find("Observatory Hatch");
        if (hatch != null)
        {
            hatch.localPosition += shift;
            hatch.SetParent(exterior, true);
        }
        for (int i = 11; i < original.Length; i++)
        {
            original[i].transform.localPosition += shift;
            original[i].transform.SetParent(exterior, true);
        }

        Vector3 start = original[10].transform.localPosition;
        Vector3[] offsets = { new Vector3(4f, 2f, 9f), new Vector3(0f, 5f, 18f), new Vector3(-4f, 3f, 27f) };
        int firstDome = route.IndexOf(original[11]);
        for (int i = 0; i < offsets.Length; i++)
        {
            SpaceHandhold grip = Instantiate(original[6], exterior);
            grip.name = "Tracking Array " + (i + 1);
            grip.transform.localPosition = start + offsets[i];
            Transform frame = grip.transform;
            Part(frame, "Receiver Housing", PrimitiveType.Cylinder, Vector3.down * 2f,
                new Vector3(3f, 0.65f, 3f), new Color(0.46f, 0.53f, 0.62f));
            Transform array = new GameObject("Scanning Antenna").transform;
            array.SetParent(frame, false);
            array.localPosition = new Vector3(2.3f, -1.8f, 0f);
            Transform dish = Part(array, "Reflector", PrimitiveType.Sphere, Vector3.zero,
                new Vector3(2.8f, 0.38f, 2.8f), new Color(0.79f, 0.83f, 0.85f));
            dish.localRotation = Quaternion.Euler(32f, 0f, 0f);
            Part(array, "Feed Horn", PrimitiveType.Cylinder, dish.up * 0.54f,
                new Vector3(0.12f, 0.52f, 0.12f), new Color(0.87f, 0.65f, 0.22f)).localRotation = dish.localRotation;
            array.gameObject.AddComponent<SpaceDrifter>().Configure(SpaceDrifter.Mode.Spin,
                Vector3.zero, Vector3.up, 12f, 6f, i / 3f);
            route.Insert(firstDome + i, grip);
        }
        SpacewalkExterior.Build(route, original, exterior);
        exterior.RotateAround(original[10].transform.position, parent.up, -85f);
    }

    internal static Transform Part(Transform parent, string name, PrimitiveType shape, Vector3 position, Vector3 size, Color color)
    {
        GameObject part = GameObject.CreatePrimitive(shape);
        Collider collider = part.GetComponent<Collider>();
        collider.enabled = false;
        if (Application.isPlaying) Destroy(collider);
        else DestroyImmediate(collider);
        part.name = name;
        part.transform.SetParent(parent, false);
        part.transform.localPosition = position;
        part.transform.localScale = size;
        RuntimeMaterials.Paint(part.GetComponent<Renderer>(), color);
        return part.transform;
    }

    public void Configure(SpaceHandhold[] handholds, Material dot, Material lit, Material lineMat, Material ringMat)
    {
        holds = handholds;
        dotMaterial = dot;
        litMaterial = lit;
        lineMaterial = lineMat;
        ringMaterial = ringMat;
    }

#if UNITY_EDITOR
    public void BakeRoute() => AddRelayRoute(holds);
#endif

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

        bool markTarget = aiming || (Approach != ApproachMode.None && Target >= 0 && Target < holds.Length && holds[Target] != null);
        ring.gameObject.SetActive(markTarget);
        if (markTarget)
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
