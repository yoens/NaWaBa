using UnityEngine;

// One constellation of the observatory vault (우주 4 별자리 금고): glowing stars outside the window at
// very different distances that line up into the vault's mark only when seen from one point
// (viewMark). The stars hang under "pivot" (at viewMark); a swinging pattern turns round the line
// of sight (SpaceDrifter on the pivot), so even from the right point it only fits for a moment.
// Error(eye) = the largest angle between where a star is seen from the eye and where it belongs.
// Lines between the stars (the mark's strokes) show once solved.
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

    private Vector3[] restDirs;
    private bool shown = true, solved;

    public Vector2[] Shape => shape;
    public Vector2Int[] Strokes => strokes;
    public bool Solved => solved;
    public Vector3 ViewPoint => viewMark != null ? viewMark.position : transform.position;

    public void Configure(Transform mark, Transform turn, Transform[] starObjects, Renderer[] renderers, GameObject strokeObjects,
        Vector2[] picture, Vector2Int[] pictureStrokes, Material dimMat, Material brightMat)
    {
        viewMark = mark;
        pivot = turn;
        stars = starObjects;
        starRenderers = renderers;
        lines = strokeObjects;
        shape = picture;
        strokes = pictureStrokes;
        dim = dimMat;
        bright = brightMat;
    }

    private void Awake() => Rest();

    private void Rest()
    {
        if (restDirs != null) return;
        restDirs = new Vector3[stars.Length];
        Vector3 eye = ViewPoint;
        for (int i = 0; i < stars.Length; i++) restDirs[i] = (stars[i].position - eye).normalized;
        if (lines != null) lines.SetActive(false);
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

    public float Error(Vector3 eye)
    {
        Rest();
        float worst = 0f;
        for (int i = 0; i < stars.Length; i++)
            worst = Mathf.Max(worst, Vector3.Angle(stars[i].position - eye, restDirs[i]));
        return worst;
    }

    // Current (dim, waiting), solved (bright with its strokes) or hidden (not yet).
    public void Show(bool visible, bool done)
    {
        Rest();
        if (shown != visible)
        {
            shown = visible;
            if (pivot != null) pivot.gameObject.SetActive(visible);
        }
        solved = done;
        if (lines != null && lines.activeSelf != done) lines.SetActive(done);
        foreach (Renderer r in starRenderers)
        {
            Material want = done ? bright : dim;
            if (r != null && want != null && r.sharedMaterial != want) r.sharedMaterial = want;
        }
    }
}
