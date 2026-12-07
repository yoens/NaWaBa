using UnityEngine;

// A piece of the moving vault that falls away behind the player (the host's stage tells every
// piece how far the player has come; game players' PCs get it from CityVaultVisualSync).
// "Along" = how far along the run this piece ends: it drops once the player is a few metres past.
public class CityCollapse : MonoBehaviour
{
    [SerializeField] private float along;

    private Vector3 rest;
    private Quaternion restRotation;
    private Collider[] colliders;
    private Renderer[] renderers;
    private float fallTime = -1f;
    private Vector3 spin;

    public float Along => along;
    public bool Fallen => fallTime >= 0f;

    public void Configure(float alongRun) => along = alongRun;

    private static float lastSound = -10f;
    private static readonly System.Collections.Generic.List<CityCollapse> all = new System.Collections.Generic.List<CityCollapse>();

    // Every piece that ends before "to" (m along the run) has fallen; the rest stands (-1 = all stand).
    public static void ShowUpTo(float to)
    {
        foreach (CityCollapse piece in all)
            if (piece != null) piece.Show(to >= 0f && piece.along < to);
    }

    private void OnEnable() { if (!all.Contains(this)) all.Add(this); }
    private void OnDestroy() => all.Remove(this);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => all.Clear();

    private void Awake()
    {
        rest = transform.localPosition;
        restRotation = transform.localRotation;
        colliders = GetComponentsInChildren<Collider>(true);
        renderers = GetComponentsInChildren<Renderer>(true);
        var random = new System.Random(name.GetHashCode() ^ Mathf.RoundToInt(along * 10f));
        spin = new Vector3((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f) * 120f;
    }

    public void Show(bool fallen)
    {
        if (fallen == Fallen) return;
        if (fallen)
        {
            fallTime = 0f;
            if (Time.time - lastSound > 0.35f)
            {
                lastSound = Time.time;
                NaWaBaAudio.PlayAt(NaWaBaSfx.DoorStone, transform.position, 0.6f, 0.8f, 30f);
            }
        }
        else
        {
            fallTime = -1f;
            transform.localPosition = rest;
            transform.localRotation = restRotation;
            foreach (Collider c in colliders) c.enabled = true;
            foreach (Renderer r in renderers) r.enabled = true;
        }
    }

    private void Update()
    {
        if (fallTime < 0f) return;
        fallTime += Time.deltaTime;
        if (fallTime > 0.25f)
            foreach (Collider c in colliders) if (c.enabled) c.enabled = false;
        if (fallTime > 3f)
        {
            foreach (Renderer r in renderers) if (r.enabled) r.enabled = false;
            return;
        }
        // A short shudder, then it folds away into the dark.
        float t = Mathf.Max(0f, fallTime - 0.2f);
        transform.localPosition = rest + Vector3.down * (6f * t * t) +
            (fallTime < 0.2f ? new Vector3(Mathf.Sin(fallTime * 90f), 0f, 0f) * 0.05f : Vector3.zero);
        transform.localRotation = restRotation * Quaternion.Euler(spin * t * 0.5f);
    }
}
