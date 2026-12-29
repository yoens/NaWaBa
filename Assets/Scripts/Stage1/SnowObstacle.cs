using UnityEngine;

// Marks a rock on the stage 1 slope: it stops snowballs (they shatter on its uphill side) and
// shelters from the avalanche, which cracks and finally breaks it (SnowAvalanche). It needs a
// collider. Duplicate a rock or add this to anything you place on the slope; all of them are read
// when the stage starts. Broken rocks are back for the next try.
public class SnowObstacle : MonoBehaviour
{
    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

    public bool Broken { get; private set; }
    public int Taken { get; private set; }      // avalanches it has stopped for someone

    private Quaternion straight;
    private bool ready;

    // True when something changed.
    public bool Show(int taken, bool broken)
    {
        if (!ready)
        {
            ready = true;
            straight = transform.localRotation;
        }
        if (taken == Taken && broken == Broken) return false;
        Taken = taken;
        Broken = broken;
        transform.localRotation = straight * Quaternion.Euler(0f, 0f, taken > 0 ? 7f : 0f);
        var block = new MaterialPropertyBlock();
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
        {
            r.enabled = !broken;
            Material own = r.sharedMaterial;
            if (own == null || !own.HasProperty(BaseColor)) continue;
            Color c = own.GetColor(BaseColor) * (taken > 0 ? 0.55f : 1f);
            c.a = 1f;
            block.SetColor(BaseColor, c);
            r.SetPropertyBlock(taken > 0 ? block : null);
        }
        foreach (Collider c in GetComponentsInChildren<Collider>(true)) c.enabled = !broken;
        return true;
    }
}
