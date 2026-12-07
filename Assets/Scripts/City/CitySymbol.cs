using UnityEngine;

// The treasure mark of the city (a gem with a dot above it and a bar below), built from simple
// parts by the builders. Shown whole, broken (the dot gone and the gem split) or upside down,
// so street signs can differ in small ways without any words.
public class CitySymbol : MonoBehaviour
{
    public enum Look { Whole = 0, Broken = 1, Flipped = 2 }

    [SerializeField] private Transform mark;        // the parts, turned for Flipped
    [SerializeField] private GameObject dot;
    [SerializeField] private Transform gemLeft, gemRight;

    private Look look = Look.Whole;
    private Vector3 leftRest, rightRest;
    private bool ready;

    public Look Shown => look;

    public void Configure(Transform markRoot, GameObject dotPart, Transform left, Transform right)
    {
        mark = markRoot;
        dot = dotPart;
        gemLeft = left;
        gemRight = right;
    }

    private void Ready()
    {
        if (ready) return;
        ready = true;
        if (gemLeft != null) leftRest = gemLeft.localPosition;
        if (gemRight != null) rightRest = gemRight.localPosition;
    }

    public void Show(Look value)
    {
        Ready();
        look = value;
        if (mark != null) mark.localRotation = value == Look.Flipped ? Quaternion.Euler(0f, 0f, 180f) : Quaternion.identity;
        if (dot != null) dot.SetActive(value != Look.Broken);
        // Broken: the right half of the gem slips down and apart.
        if (gemLeft != null) gemLeft.localPosition = leftRest;
        if (gemRight != null)
            gemRight.localPosition = value == Look.Broken ? rightRest + new Vector3(0.08f, -0.18f, 0f) : rightRest;
    }
}
