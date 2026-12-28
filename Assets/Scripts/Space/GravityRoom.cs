using UnityEngine;

// One 3D gravity room of 우주 2 (중력 전환실), made by SpaceGravityBuilder. This object is the cube's
// centre; the cube is N x N x N cells of "cell" metres in its own frame (GravityCube). Blocks, walls,
// pads, buttons, crates, the two doors and their tunnels are children, so they roll with it.
// Orientation = the room's turn from home in its parent's frame (whole quarter turns at rest).
// The stage (host) decides turns, falls, pushes and doors; game players' PCs get the orientation,
// the crates and the doors from SpaceGravityVisualSync. Pads (lit when their face is the floor) and
// buttons (lit with a crate on them) light themselves from what this room shows, on every PC.
public class GravityRoom : MonoBehaviour
{
    [System.Serializable]
    public struct PadSpec
    {
        public Vector3Int cell, normal, arrow;
        public Renderer[] parts;
        public bool IsReset => arrow == Vector3Int.zero;
    }

    [SerializeField] private int size = 5;
    [SerializeField] private float cell = 1.6f;
    [SerializeField] private Vector3Int[] blocks = new Vector3Int[0];
    [SerializeField] private Vector3Int[] buttons = new Vector3Int[0];
    [SerializeField] private Renderer[] buttonLights = new Renderer[0];
    [SerializeField] private PadSpec[] pads = new PadSpec[0];
    [SerializeField] private Transform[] crates = new Transform[0];
    [SerializeField] private Vector3Int[] crateStart = new Vector3Int[0];
    [SerializeField] private Vector3Int entry = new Vector3Int(2, 0, 0), exit = new Vector3Int(2, 0, 4);
    [SerializeField] private GameObject entryField, exitField;
    [SerializeField] private Renderer[] exitLights = new Renderer[0];
    [SerializeField] private Material padOn, padOff, buttonOn, buttonOff;

    private GravityCube rules;
    private Quaternion baseRotation;
    private Quaternion orientation = Quaternion.identity;
    private StationHatch entryHatch, exitHatch;
    private ClimbCameraController follow;
    private Renderer[] resetLabels;
    private bool labelsVisible = true;
    private bool started;
    private bool entryOpen = true, exitOpen;

    public GravityCube Rules => rules ??= MakeRules();
    public int N => size;
    public float Cell => cell;
    public float Half => size * cell * 0.5f;
    public PadSpec[] Pads => pads;
    private PressButton[] floorSwitches;
    public PressButton FloorSwitch(int i) => floorSwitches[i];
    public Vector3Int[] Buttons => buttons;
    public Transform[] Crates => crates;
    public Vector3Int[] CrateStart => crateStart;
    public Vector3Int Entry => entry;
    public Vector3Int Exit => exit;
    public bool EntryOpen => entryOpen;
    public bool ExitOpen => exitOpen;
    public Quaternion Orientation => orientation;
    public bool Home => GravityCube.IsHome(orientation);

    // The gravity in the room's frame (from its orientation; mid-turn: the nearest).
    public Vector3Int Gravity => GravityCube.GravityAt(orientation);

    public void Configure(int cells, float cellSize, Vector3Int[] solid, Vector3Int[] buttonCells, Renderer[] buttonRenderers,
        PadSpec[] padSpecs, Transform[] crateObjects, Vector3Int[] crateCells, GameObject entryDoor, GameObject exitDoor,
        Renderer[] exitLamps, Material lit, Material dark, Material pressed, Material unpressed)
    {
        size = cells;
        cell = cellSize;
        blocks = solid;
        buttons = buttonCells;
        buttonLights = buttonRenderers;
        pads = padSpecs;
        crates = crateObjects;
        crateStart = crateCells;
        entryField = entryDoor;
        exitField = exitDoor;
        exitLights = exitLamps;
        padOn = lit; padOff = dark; buttonOn = pressed; buttonOff = unpressed;
    }

    private GravityCube MakeRules()
    {
        var g = new GravityCube(size, blocks, buttons, entry, exit);
        foreach (PadSpec p in pads)
            if (!p.IsReset) g.Pads.Add(new GravityCube.Pad { cell = p.cell, normal = p.normal, arrow = p.arrow });
        return g;
    }

    private void Awake() => Begin();

    private void Begin()
    {
        if (started) return;
        started = true;
        floorSwitches = new PressButton[pads.Length];
        for (int i = 0; i < pads.Length; i++)
        {
            PadSpec pad = pads[i];
            if (pad.parts == null || pad.parts.Length == 0 || pad.parts[0] == null) continue;
            Transform face = pad.parts[0].transform;
            Transform holder = face.parent;
            Transform cap = new GameObject("Moving cap").transform;
            cap.SetParent(holder, false);
            for (int k = holder.childCount - 1; k >= 0; k--)
            {
                Transform child = holder.GetChild(k);
                if (child != cap && child.name != "Reset Rim") child.SetParent(cap, false);
            }
            cap.localPosition = Vector3.up * 0.06f;
            floorSwitches[i] = holder.gameObject.AddComponent<PressButton>();
            floorSwitches[i].Configure(cap, 0.06f, face.GetComponent<MeshFilter>());
        }
        var labels = GetComponentsInChildren<TMPro.TextMeshPro>(true);
        var resets = System.Array.FindAll(labels, label => label.text == "RESET");
        resetLabels = System.Array.ConvertAll(resets, label => label.renderer);
        baseRotation = transform.localRotation;
        follow = FindFirstObjectByType<ClimbCameraController>(FindObjectsInactive.Include);
        if (follow != null)
        {
            follow.GravityCamera = true;
            GravitySeeThrough.Ensure(follow, this);
        }
        if (entryField != null) entryHatch = entryField.GetComponent<StationHatch>();
        if (exitField != null) exitHatch = exitField.GetComponent<StationHatch>();
    }

    public Vector3 LocalCentre(Vector3Int c) =>
        new Vector3((c.x + 0.5f) * cell - Half, (c.y + 0.5f) * cell - Half, (c.z + 0.5f) * cell - Half);

    public Vector3 WorldCentre(Vector3Int c) => transform.TransformPoint(LocalCentre(c));

    public Vector3Int CellAt(Vector3 world)
    {
        Vector3 l = transform.InverseTransformPoint(world);
        return new Vector3Int(Mathf.FloorToInt((l.x + Half) / cell), Mathf.FloorToInt((l.y + Half) / cell),
            Mathf.FloorToInt((l.z + Half) / cell));
    }

    public bool InsideCube(Vector3 world, float margin, float? verticalMargin = null)
    {
        Vector3 l = transform.InverseTransformPoint(world);
        float h = Half - margin;
        return Mathf.Abs(l.x) < h && Mathf.Abs(l.y) < Half - (verticalMargin ?? margin) && Mathf.Abs(l.z) < h;
    }

    // A room-frame direction in the world (rounded to an axis at rest).
    public Vector3 WorldDir(Vector3Int d) => transform.TransformDirection((Vector3)d);

    public void SetOrientation(Quaternion q)
    {
        Begin();
        remoteTurn = false;
        orientation = q;
        transform.localRotation = q * baseRotation;
    }

    // Game players' PCs (2026-12-18, guest play: the camera shook while a room turned and while a
    // core was pushed): the host's orientation and crate positions arrive ~20 times a second in
    // steps; the room turns and the crates slide to them smoothly here (Update, before the cameras).
    private const float RemoteEase = 16f;
    private bool remoteTurn;
    private Quaternion remoteOrientation = Quaternion.identity;
    private Vector3[] crateTargets;
    private bool[] crateRemote;

    public void ShowRemoteOrientation(Quaternion q)
    {
        Begin();
        if (!remoteTurn) { orientation = q; transform.localRotation = q * baseRotation; }
        remoteTurn = true;
        remoteOrientation = q;
    }

    // One axis (0 x, 1 y, 2 z) of a crate's room-space position.
    public void ShowRemoteCrate(int i, int axis, float value)
    {
        if (i < 0 || i >= crates.Length || crates[i] == null || axis < 0 || axis > 2) return;
        if (crateTargets == null || crateTargets.Length != crates.Length)
        {
            crateTargets = new Vector3[crates.Length];
            crateRemote = new bool[crates.Length];
        }
        if (!crateRemote[i]) { crateTargets[i] = crates[i].localPosition; crateRemote[i] = true; }
        crateTargets[i][axis] = value;
    }

    private void Update()
    {
        float k = 1f - Mathf.Exp(-RemoteEase * Time.deltaTime);
        if (remoteTurn)
        {
            orientation = Quaternion.Angle(orientation, remoteOrientation) < 0.05f
                ? remoteOrientation : Quaternion.Slerp(orientation, remoteOrientation, k);
            transform.localRotation = orientation * baseRotation;
        }
        if (crateTargets == null) return;
        for (int i = 0; i < crates.Length && i < crateTargets.Length; i++)
        {
            if (!crateRemote[i] || crates[i] == null) continue;
            Vector3 now = crates[i].localPosition, to = crateTargets[i];
            // A reset puts the crate far away at once; a push or a fall slides.
            crates[i].localPosition = (to - now).sqrMagnitude > 9f || (to - now).sqrMagnitude < 0.000001f
                ? to : Vector3.Lerp(now, to, k);
        }
    }

    public void SetDoors(bool entryIsOpen, bool exitIsOpen)
    {
        Begin();
        entryOpen = entryIsOpen;
        exitOpen = exitIsOpen;
        if (entryHatch == null && entryField != null && entryField.activeSelf == entryIsOpen) entryField.SetActive(!entryIsOpen);
        if (exitHatch == null && exitField != null && exitField.activeSelf == exitIsOpen) exitField.SetActive(!exitIsOpen);
    }

    public void AdvanceHatches(float dt)
    {
        if (entryHatch != null) entryHatch.Advance(entryOpen, dt);
        if (exitHatch != null) exitHatch.Advance(exitOpen, dt);
    }

    public void PlaceCrate(int i, Vector3 local)
    {
        if (i >= 0 && i < crates.Length && crates[i] != null) crates[i].localPosition = local;
    }

    private void LateUpdate()
    {
        Transform visitor = ShownCharacter.Current;
        bool inside = visitor != null && InsideCube(visitor.position + Vector3.up * 0.5f, -0.05f);
        if (inside != labelsVisible)
        {
            labelsVisible = inside;
            foreach (Renderer label in resetLabels) label.forceRenderingOff = !inside;
        }

        // Pads: lit when their face points up (only at rest).
        Vector3Int up = -Gravity;
        bool still = Quaternion.Angle(orientation, SnapNear(orientation)) < 1f;
        foreach (PadSpec p in pads)
        {
            Material m = still && p.normal == up ? padOn : padOff;
            if (p.parts == null) continue;
            foreach (Renderer r in p.parts)
                if (r != null && r.sharedMaterial != m) r.sharedMaterial = m;
        }
        // Buttons: a crate sitting in the button's cell.
        int pressed = 0;
        for (int b = 0; b < buttons.Length; b++)
        {
            bool on = false;
            Vector3 centre = LocalCentre(buttons[b]);
            foreach (Transform c in crates)
                if (c != null && (c.localPosition - centre).sqrMagnitude < cell * cell * 0.04f) on = true;
            if (on) pressed++;
            if (b < buttonLights.Length && buttonLights[b] != null)
            {
                Material m = on ? buttonOn : buttonOff;
                if (buttonLights[b].sharedMaterial != m) buttonLights[b].sharedMaterial = m;
            }
        }
        // The lamps over the exit: one per pressed button.
        for (int i = 0; i < exitLights.Length; i++)
            if (exitLights[i] != null)
            {
                Material m = i < pressed ? buttonOn : buttonOff;
                if (exitLights[i].sharedMaterial != m) exitLights[i].sharedMaterial = m;
            }
    }

    private static Quaternion SnapNear(Quaternion q)
    {
        Vector3 f = GravityCube.Round(q * Vector3.forward), u = GravityCube.Round(q * Vector3.up);
        if (f.sqrMagnitude < 0.5f || u.sqrMagnitude < 0.5f || Vector3.Dot(f, u) != 0f) return q;
        return Quaternion.LookRotation(f, u);
    }
}
