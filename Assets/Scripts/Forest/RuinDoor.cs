using UnityEngine;

// A stone slab of the jungle ruin that sinks into the floor to open (section gates of the
// water channels, the great stone door, the vault doors, the wall before the treasure).
// Close() puts it back (a wrong answer in the vault). Freeze stops it mid-way (handoff pause).
public class RuinDoor : MonoBehaviour
{
    [SerializeField] private float sink = 6f;
    [SerializeField, Min(0.05f)] private float openTime = 1.6f;
    [Tooltip("Opening speed the second time (an opening already seen once is shorter).")]
    [SerializeField, Min(0.05f)] private float repeatOpenTime = 0.5f;
    [SerializeField] private bool startOpen;

    private Vector3 home;
    private float t;           // 0 closed .. 1 open
    private bool opening, seen, homeKnown;

    public bool IsOpen => t >= 1f;
    public bool IsOpening => opening;
    public bool Frozen { get; set; }

    // WorldSync positions the slab. Its visibility and collision also change at the bottom.
    public bool ShownOpen { get; private set; }

    public void ShowOpen(bool open)
    {
        ShownOpen = open;
        foreach (Collider part in GetComponentsInChildren<Collider>(true)) part.enabled = !open;
        foreach (Renderer part in GetComponentsInChildren<Renderer>(true)) part.enabled = !open;
    }

    public void Configure(float sinkDepth, float seconds, bool open)
    {
        sink = sinkDepth;
        openTime = seconds;
        startOpen = open;
    }

    private void Awake()
    {
        EnsureHome();
        if (startOpen) Open(true);
    }

    private void EnsureHome()
    {
        if (homeKnown) return;
        home = transform.localPosition;
        homeKnown = true;
    }

    public void Open(bool instant = false)
    {
        EnsureHome();
        if (instant)
        {
            t = 1f;
            opening = false;
            Apply();
            return;
        }
        if (t >= 1f || opening) return;
        opening = true;
        if (NaWaBaStageList.Instance?.RegionOf(gameObject.scene.name) == 4)
            NaWaBaAudio.PlaySpaceDoor(true, transform.position);
        else StageSound.PlayAt(NaWaBaSfx.DoorStone, transform.position);
    }

    public void Close()
    {
        EnsureHome();
        if (t > 0f || opening)
        {
            seen = true;
            StageSound.PlayAt(NaWaBaSfx.DoorClose, transform.position);
        }
        t = 0f;
        opening = false;
        gameObject.SetActive(true);
        Apply();
    }

    private void Update()
    {
        if (!opening || Frozen) return;
        t = Mathf.Min(1f, t + Time.deltaTime / (seen ? repeatOpenTime : openTime));
        Apply();
        if (t >= 1f) { opening = false; seen = true; }
    }

    private void Apply()
    {
        float e = t * t * (3f - 2f * t);
        transform.localPosition = home + Vector3.down * (sink * e);
        // Fully down: the slab is out of the way (its collider too).
        foreach (Collider c in GetComponentsInChildren<Collider>(true)) c.enabled = t < 1f;
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true)) r.enabled = t < 1f;
    }
}
