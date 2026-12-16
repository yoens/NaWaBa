using UnityEngine;
using System.Collections.Generic;

// A water wheel of the ruin. It stands at one side of a cell of an AqueductGrid (cell / side,
// set by the builder) and turns while water comes out of that side. A wheel outside any grid
// (the vine canyon's view of the ruin) just stands still.
// Overshot wheels (3D channels, 2026-12-12): the wheel hangs below a chute from the cell's edge;
// it turns only when the outlet piece is higher than the wheel's top ("top", grid space), and the
// water then falls from the chute's end onto its far buckets and runs off below. The "stream"
// object is then the chute water and the basin, shown while powered; the falls are made here.
public class AqueductWheel : MonoBehaviour
{
    public const float NoTop = -1000f;

    [SerializeField] private Vector2Int cell;
    [SerializeField, Range(0, 3)] private int side;
    [SerializeField] private Transform wheel;          // turned around its local X
    [SerializeField] private GameObject stream;        // falling water, shown while powered
    [SerializeField] private float spinSpeed = 90f;
    [Tooltip("Turns from the start without any grid (the opened ruin seen from the vault).")]
    [SerializeField] private bool startPowered;
    [Header("Overshot (3D channels)")]
    [SerializeField] private bool overshot;
    [Tooltip("Height of the wheel's top in the grid's space; the outlet must be higher.")]
    [SerializeField] private float top = NoTop;
    [Tooltip("Holder space: where the chute's water leaves (over the wheel's far half).")]
    [SerializeField] private Vector3 spout;
    [Tooltip("Holder space: the height the runoff lands at (basin under the wheel).")]
    [SerializeField] private float basin;
    [SerializeField] private float radius = 1f;

    private float speed;
    private float supplyDelay = -1f;
    private float bladePhase;
    private SceneSound flowSound;
    private Mesh frameMesh;
    private AqueductStream flowing;

    public Vector2Int Cell => cell;
    public int Side => side;
    public float Top => overshot ? top : NoTop;
    public bool Powered { get; set; }
    public bool Frozen { get; set; }

    public void Configure(Vector2Int atCell, int atSide, Transform wheelPart, GameObject waterStream)
    {
        cell = atCell;
        side = atSide;
        wheel = wheelPart;
        stream = waterStream;
    }

    public void SetStartPowered(bool value) => startPowered = value;

    public void ConfigureOvershot(float wheelTop, Vector3 spoutAt, float basinY, float wheelRadius)
    {
        overshot = true;
        top = wheelTop;
        spout = spoutAt;
        basin = basinY;
        radius = wheelRadius;
    }

    private AqueductFall pour, runoff;

    internal void Supply(bool connected, float delay)
    {
        if (!connected) { supplyDelay = -1f; Powered = false; }
        else if (!Powered && supplyDelay < 0f) supplyDelay = delay;
    }

    private void Awake()
    {
        if (startPowered) Powered = true;
        if (overshot)
        {
            BuildFalls();
            return;
        }
        if (wheel != null) FitPaddles();
        // The builder's "Stream" is a plain box of water in the air: keep it hidden and run
        // the water through the trench under the wheel instead (its material is reused).
        if (stream != null && stream.GetComponent<AqueductStream>() == null)
        {
            Renderer box = stream.GetComponent<Renderer>();
            if (box != null && box.sharedMaterial != null)
            {
                stream.SetActive(false);
                flowing = AqueductStream.Create(transform, box.sharedMaterial);
                stream = flowing.gameObject;
            }
        }
        else if (stream != null) flowing = stream.GetComponent<AqueductStream>();
    }

    // The chute's water falls onto the far buckets; the runoff drops from the wheel's bottom.
    private void BuildFalls()
    {
        Renderer water = stream != null ? stream.GetComponentInChildren<Renderer>(true) : null;
        if (water == null || wheel == null) return;
        Material material = water.sharedMaterial;
        float axle = wheel.localPosition.y;
        float bucket = axle + Mathf.Sqrt(Mathf.Max(0.01f, radius * radius - spout.z * spout.z)) - 0.1f;
        pour = AqueductFall.Create(stream.transform, "Chute pour", material, 0.42f);
        pour.Place(spout, spout.y - bucket, false);
        Vector3 off = new Vector3(0f, axle - radius * 0.35f, spout.z + 0.15f);
        runoff = AqueductFall.Create(stream.transform, "Runoff", material, 0.36f);
        runoff.Place(off, off.y - basin);
        pour.Show(true);
        runoff.Show(true);
    }

    private void FitPaddles()
    {
        // Keep the original tip radius. Narrow spokes carry the shorter outer buckets.
        var beams = new List<CombineInstance>();
        Material timber = null;
        foreach (Transform paddle in wheel)
        {
            if (paddle.name != "Paddle") continue;
            Vector3 radial = paddle.localPosition.normalized;
            float radius = paddle.localPosition.magnitude + paddle.localScale.y * 0.5f;
            float bladeLength = radius * 0.32f;
            Mesh timberMesh = paddle.GetComponent<MeshFilter>().sharedMesh;
            timber = paddle.GetComponent<Renderer>().sharedMaterial;
            Vector3 rim = radial * (radius * 0.76f);
            Vector3 next = Quaternion.AngleAxis(45f, Vector3.right) * rim;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 axleOffset = Vector3.right * (side * paddle.localScale.x * 0.36f);
                AddBeam(timberMesh, axleOffset, axleOffset + rim, 0.11f);
                AddBeam(timberMesh, axleOffset + rim, axleOffset + next, 0.14f);
            }
            paddle.localPosition = radial * (radius - bladeLength * 0.5f);
            paddle.localScale = new Vector3(paddle.localScale.x, bladeLength, paddle.localScale.z);
        }
        if (beams.Count == 0) return;
        frameMesh = new Mesh { name = "Twin timber rims and spokes" };
        frameMesh.CombineMeshes(beams.ToArray());
        var frame = new GameObject("Wheel frame");
        frame.transform.SetParent(wheel, false);
        frame.AddComponent<MeshFilter>().sharedMesh = frameMesh;
        frame.AddComponent<MeshRenderer>().sharedMaterial = timber;

        void AddBeam(Mesh source, Vector3 from, Vector3 to, float width)
        {
            Vector3 delta = to - from;
            beams.Add(new CombineInstance { mesh = source, transform = Matrix4x4.TRS((from + to) * 0.5f,
                Quaternion.FromToRotation(Vector3.up, delta), new Vector3(width, delta.magnitude + 0.04f, width)) });
        }
    }

    private void OnDestroy() { if (frameMesh != null) Destroy(frameMesh); }

    private void Update()
    {
        if (!Frozen && supplyDelay >= 0f)
        {
            supplyDelay -= Time.deltaTime;
            if (supplyDelay <= 0f) { Powered = true; supplyDelay = -1f; }
        }
        if (stream != null && stream.activeSelf != Powered) stream.SetActive(Powered);
        if (flowing != null) flowing.Paused = Frozen;
        if (pour != null) pour.Paused = runoff.Paused = Frozen;
        if (Frozen || wheel == null) return;
        bool driving = Powered && (flowing == null || flowing.AtPaddles);
        if (driving)
        {
            if (speed == 0f) NaWaBaAudio.Cue("Waterwheel_Start", transform.position, .6f);
            SceneSound.Sustain(ref flowSound, transform, "Water_Flow_Loop", .26f);
        }
        speed = Mathf.MoveTowards(speed, driving ? spinSpeed : 0f, spinSpeed * Time.deltaTime);
        if (overshot)
        {
            // The water lands on the far side (+Z), so the top goes away from the chute.
            wheel.Rotate(speed * Time.deltaTime, 0f, 0f, Space.Self);
            return;
        }
        // Undershot wheel: the water runs along +Z under it, so the bottom paddles go with it.
        wheel.Rotate(-speed * Time.deltaTime, 0f, 0f, Space.Self);
        float previous = bladePhase;
        bladePhase = Mathf.Repeat(bladePhase + speed * Time.deltaTime, 45f);
        // The next tip enters the upstream side before it reaches its lowest point.
        if (driving && flowing != null && (previous < 18f || bladePhase < previous) && bladePhase >= 18f)
            flowing.PaddleStrike();
    }
}
