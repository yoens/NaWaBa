using TMPro;
using UnityEngine;

// Blue floor button next to a water puzzle: landing on it (from a jump) turns the section's pieces back to how
// they started (never needed, but a way back from a muddle).
// Look (2026-12-12, user request "better reset button, no flickering overlap"): the builder's flat
// "Reset Plate" box is replaced when play starts by a round button - a stone base, a gold rim, a
// blue cap with a white "turn back" arrow that goes down when pressed - and the floating label by a
// small stone sign behind it. No two surfaces share a plane (the cap's lowest top stays above the rim).
[RequireComponent(typeof(Collider))]
public class AqueductResetPlate : MonoBehaviour
{
    [SerializeField] private AqueductGrid grid;

    private const float BaseRadius = 0.8f, RimRadius = 0.66f, CapRadius = 0.55f;
    private const float BaseTop = 0.07f, RimTop = 0.1f, CapHeight = 0.12f, CapLift = 0.1f, Depth = 0.08f;
    private static readonly Color StoneColor = new Color(0.5f, 0.48f, 0.42f);
    private static readonly Color RimColor = new Color(0.86f, 0.66f, 0.24f);
    private static readonly Color CapColor = new Color(0.22f, 0.5f, 0.98f);
    private static readonly Color IconColor = new Color(0.95f, 0.98f, 1f);

    private AqueductStageController stage;
    private PressButton button;

    public void Configure(AqueductGrid target) => grid = target;

    private void Awake()
    {
        GetComponent<Collider>().isTrigger = true;
        stage = FindFirstObjectByType<AqueductStageController>();
        Transform plate = transform.parent != null ? transform.parent.Find("Reset Plate") : null;
        if (plate == null) return;
        BuildButton(plate);
        Transform label = transform.parent.Find("Reset Label");
        if (label != null) BuildSign(plate.position - transform.up * (plate.lossyScale.y * 0.5f), label);
    }

    private void BuildButton(Transform plate)
    {
        // The floor point under the old plate (its box stood on the floor).
        Vector3 floor = plate.position - transform.up * (plate.lossyScale.y * 0.5f);
        plate.gameObject.SetActive(false);

        var root = new GameObject("Reset Button").transform;
        root.SetParent(transform, false);
        root.SetPositionAndRotation(floor, transform.rotation);
        // Base slightly sunk into the floor so its bottom never meets the floor's top.
        Disc("Base", root, BaseRadius, -0.02f, BaseTop, StoneColor);
        Disc("Rim", root, RimRadius, BaseTop - 0.01f, RimTop, RimColor);
        Disc("Well", root, CapRadius + 0.04f, RimTop - 0.03f, RimTop + 0.015f, new Color(0.12f, 0.16f, 0.24f));

        var cap = new GameObject("Reset key").transform;
        cap.SetParent(root, false);
        cap.localPosition = Vector3.up * CapLift;
        // Cap top: CapLift + CapHeight at rest, RimTop + 0.04 when fully down.
        Transform body = Disc("Cap", cap, CapRadius, 0f, CapHeight, CapColor);
        Disc("Cap Face", cap, CapRadius - 0.07f, CapHeight - 0.02f, CapHeight + 0.012f, new Color(0.34f, 0.62f, 1f));
        BuildIcon(cap, CapHeight + 0.024f);

        // The walkable surface and the "on the face" check follow the cap's body.
        if (TryGetComponent(out BoxCollider trigger))
        {
            trigger.center = transform.InverseTransformPoint(floor + transform.up * 0.8f);
            trigger.size = new Vector3(CapRadius * 2.2f, 1.6f, CapRadius * 2.2f);
        }
        button = gameObject.AddComponent<PressButton>();
        button.Configure(cap, Depth, body.GetComponent<MeshFilter>());
    }

    // A circular arrow ("back to the start") lying on the cap.
    private static void BuildIcon(Transform cap, float y)
    {
        var icon = new GameObject("Reset icon").transform;
        icon.SetParent(cap, false);
        icon.localPosition = Vector3.up * y;
        icon.localRotation = Quaternion.Euler(90f, 0f, 0f);   // local XY = the cap's top
        Material white = RuntimeMaterials.Lit(IconColor);
        const float radius = 0.27f, width = 0.07f, from = 60f, to = 330f;
        var arc = new Vector3[33];
        for (int i = 0; i < arc.Length; i++)
        {
            float a = Mathf.Lerp(from, to, i / (arc.Length - 1f)) * Mathf.Deg2Rad;
            arc[i] = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * radius;
        }
        Flat(MirrorEngraving.Stroke(icon, "Arrow arc", white, width, arc));
        // Arrowhead at the arc's start, pointing along the turn back (counter-clockwise -> clockwise).
        float s = from * Mathf.Deg2Rad;
        Vector3 tip = new Vector3(Mathf.Cos(s), Mathf.Sin(s), 0f) * radius;
        Vector3 back = new Vector3(Mathf.Cos(s + 0.5f), Mathf.Sin(s + 0.5f), 0f) * radius;
        Vector3 along = (tip - back).normalized, outward = tip.normalized;
        Vector3 head = tip + along * 0.06f;
        Flat(MirrorEngraving.Stroke(icon, "Arrow head", white, width,
            new[] { head - along * 0.14f + outward * 0.11f, head, head - along * 0.14f - outward * 0.11f }));
    }

    private static void Flat(Transform stroke)
    {
        var line = stroke.GetComponent<LineRenderer>();
        line.alignment = LineAlignment.TransformZ;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    // A small stone sign behind the button carries the builder's label (its Korean font).
    private void BuildSign(Vector3 floor, Transform label)
    {
        Vector3 front = label.forward;   // the label is read from its -Z side
        Vector3 toward = Vector3.ProjectOnPlane(label.position - floor, Vector3.up);
        if (toward.sqrMagnitude < 0.01f) toward = front;
        Vector3 at = floor + toward.normalized * 1.15f;
        var sign = GameObject.CreatePrimitive(PrimitiveType.Cube);
        sign.name = "Reset Sign";
        sign.transform.SetParent(transform, true);
        sign.transform.SetPositionAndRotation(at + Vector3.up * 0.3f, label.rotation);   // 1 cm into the floor
        sign.transform.localScale = new Vector3(1.0f, 0.62f, 0.14f);
        RuntimeMaterials.Paint(sign.GetComponent<Renderer>(), StoneColor);
        var plaque = GameObject.CreatePrimitive(PrimitiveType.Cube);
        plaque.name = "Reset Sign Plaque";
        Destroy(plaque.GetComponent<Collider>());
        plaque.transform.SetParent(sign.transform, false);
        plaque.transform.localPosition = new Vector3(0f, 0.02f, -0.56f);
        plaque.transform.localScale = new Vector3(0.84f, 0.72f, 0.12f);
        RuntimeMaterials.Paint(plaque.GetComponent<Renderer>(), CapColor);

        label.SetPositionAndRotation(sign.transform.position + Vector3.up * 0.02f - front * 0.1f, label.rotation);   // 1.4 cm in front of the plaque
        if (label.TryGetComponent(out TextMeshPro text))
        {
            text.enableAutoSizing = true;
            text.fontSizeMax = 2.4f;
            text.fontSizeMin = 1f;
            text.rectTransform.sizeDelta = new Vector2(0.8f, 0.4f);
            text.color = Color.white;
            text.fontStyle = FontStyles.Bold;
        }
    }

    // A flat cylinder from y0 to y1 (parent space).
    private static Transform Disc(string name, Transform parent, float radius, float y0, float y1, Color color)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = name;
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = Vector3.up * ((y0 + y1) * 0.5f);
        go.transform.localScale = new Vector3(radius * 2f, (y1 - y0) * 0.5f, radius * 2f);
        RuntimeMaterials.Paint(go.GetComponent<Renderer>(), color);
        return go.transform;
    }

    // Landing on it from a jump resets (walking over it does nothing, user request 2026-12-02).
    private readonly LandingPress landing = new LandingPress();

    private void OnTriggerStay(Collider other)
    {
        if (GameSession.IsGamePlayer) return;   // a game player's PC: the host confirms this
        ClimbActorController actor = other.GetComponentInParent<ClimbActorController>();
        if (actor == null || actor.Frozen || grid == null || grid.Frozen) return;
        bool pressed = landing.Stay(actor, button);
        if (button != null) button.SetHeld(landing.Held);
        if (!pressed) return;
        if (grid.ResetPieces() && stage != null) stage.OnGridReset(grid);
    }

    private void OnTriggerExit(Collider other)
    {
        if (GameSession.IsGamePlayer) return;
        if (other.GetComponentInParent<ClimbActorController>() == null) return;
        landing.Exit();
        if (button != null) button.SetHeld(false);
    }
}
