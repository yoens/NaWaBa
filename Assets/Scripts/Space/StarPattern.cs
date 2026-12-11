using UnityEngine;

// A surveyed star stays lit; a stroke appears when both endpoints are recorded.
public class StarPattern : MonoBehaviour
{
    [SerializeField] private Transform viewMark;
    [SerializeField] private Transform pivot;
    [SerializeField] private Transform[] stars = new Transform[0];
    [SerializeField] private GameObject lines;
    [Tooltip("The mark as drawn on the vault (x right, y up, -1..1): for the scope's picture.")]
    [SerializeField] private Vector2[] shape = new Vector2[0];
    [SerializeField] private Vector2Int[] strokes = new Vector2Int[0];
    [SerializeField] private Renderer[] starRenderers = new Renderer[0];
    [SerializeField] private Material dim, bright;

    [SerializeField] private float[] magnitudes;
    public float Magnitude(int index) => magnitudes != null && index < magnitudes.Length ? magnitudes[index] : 2.5f;

    private Vector3[] sizes;
    private float[] foundAt;
    public int FoundMask { get; private set; }
    public int FoundCount { get; private set; }
    public bool Complete => StarCount > 0 && FoundCount == StarCount;
    public Vector2Int[] Strokes => strokes;
    public bool Found(int index) => (FoundMask & (1 << index)) != 0;
    public Vector3 StarPosition(int index) => stars[index].position;
    public float Flash(int index) => Found(index) ? Mathf.Clamp01(1f - (TrapClock.Time - foundAt[index]) / 0.95f) : 0f;
    public int StarCount => stars.Length;
    public Vector3 ViewPoint => viewMark != null ? viewMark.position : transform.position;

    public void Configure(Transform mark, Transform turn, Transform[] starObjects, Renderer[] renderers, GameObject strokeObjects,
        Vector2[] picture, Vector2Int[] pictureStrokes, float[] visualMagnitudes, Material dimMat, Material brightMat)
    {
        viewMark = mark;
        pivot = turn;
        stars = starObjects;
        starRenderers = renderers;
        lines = strokeObjects;
        magnitudes = visualMagnitudes;
        shape = picture;
        strokes = pictureStrokes;
        dim = dimMat;
        bright = brightMat;
    }

    public void Prepare(Vector3 eye)
    {
        if (sizes != null) return;
        // Legacy scenes carry a rotating mount. Survey coordinates are fixed on the sky.
        var drift = pivot.GetComponent<SpaceDrifter>();
        if (drift != null) drift.enabled = false;
        pivot.position = eye;
        sizes = new Vector3[StarCount];
        foundAt = new float[StarCount];
        for (int i = 0; i < StarCount; i++) sizes[i] = stars[i].localScale;
        lines.SetActive(true);
        SetMask(0, false);
    }

    public void SetLensView(bool active)
    {
        foreach (Renderer star in starRenderers) star.forceRenderingOff = active;
    }

    public void SetMask(int mask, bool flash)
    {
        int previous = FoundMask;
        FoundMask = mask;
        FoundCount = 0;
        for (int i = 0; i < StarCount; i++)
        {
            bool found = Found(i);
            if (found) FoundCount++;
            if (found && (previous & (1 << i)) == 0)
                foundAt[i] = flash ? TrapClock.Time : float.NegativeInfinity;
            starRenderers[i].sharedMaterial = found ? bright : dim;
        }
        for (int i = 0; i < strokes.Length; i++)
            lines.transform.GetChild(i).gameObject.SetActive(Found(strokes[i].x) && Found(strokes[i].y));
    }

    private void LateUpdate()
    {
        if (sizes == null || FoundMask == 0) return;
        for (int i = 0; i < StarCount; i++)
            if (Found(i)) stars[i].localScale = sizes[i] * (1.15f + 0.12f * Mathf.Sin(TrapClock.Time * 4f + i) + 1.4f * Flash(i));
    }

    public Vector3 Centre
    {
        get
        {
            if (stars.Length == 0) return transform.position;
            Vector3 sum = Vector3.zero;
            foreach (Transform s in stars) sum += s.position;
            return sum / stars.Length;
        }
    }

}
