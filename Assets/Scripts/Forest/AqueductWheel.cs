using UnityEngine;

// A water wheel of the ruin. It stands at one side of a cell of an AqueductGrid (cell / side,
// set by the builder) and turns while water comes out of that side. A wheel outside any grid
// (the vine canyon's view of the ruin) just stands still.
public class AqueductWheel : MonoBehaviour
{
    [SerializeField] private Vector2Int cell;
    [SerializeField, Range(0, 3)] private int side;
    [SerializeField] private Transform wheel;          // turned around its local X
    [SerializeField] private GameObject stream;        // falling water, shown while powered
    [SerializeField] private float spinSpeed = 90f;
    [Tooltip("Turns from the start without any grid (the opened ruin seen from the vault).")]
    [SerializeField] private bool startPowered;

    private float speed;
    private AqueductStream flowing;

    public Vector2Int Cell => cell;
    public int Side => side;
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

    private void Awake()
    {
        if (startPowered) Powered = true;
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

    private void Update()
    {
        if (stream != null && stream.activeSelf != Powered) stream.SetActive(Powered);
        if (flowing != null) flowing.Paused = Frozen;
        if (Frozen || wheel == null) return;
        speed = Mathf.MoveTowards(speed, Powered ? spinSpeed : 0f, spinSpeed * Time.deltaTime);
        // Undershot wheel: the water runs along +Z under it, so the bottom paddles go with it.
        wheel.Rotate(-speed * Time.deltaTime, 0f, 0f, Space.Self);
    }
}
