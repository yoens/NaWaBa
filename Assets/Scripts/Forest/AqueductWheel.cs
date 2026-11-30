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
    }

    private void Update()
    {
        if (stream != null && stream.activeSelf != Powered) stream.SetActive(Powered);
        if (Frozen || wheel == null) return;
        speed = Mathf.MoveTowards(speed, Powered ? spinSpeed : 0f, spinSpeed * Time.deltaTime);
        wheel.Rotate(speed * Time.deltaTime, 0f, 0f, Space.Self);
    }
}
