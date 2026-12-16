using UnityEngine;

// Permanent cargo on the foredeck. The cutscene ship uses the same deck coordinates at its own scale.
public sealed class DeckTreasures : MonoBehaviour
{
    private static readonly Color[] Enamels = {
        new Color(0.28f, 0.49f, 0.75f), new Color(0.32f, 0.21f, 0.47f),
        new Color(0.13f, 0.4f, 0.29f), new Color(0.52f, 0.22f, 0.14f), new Color(0.13f, 0.29f, 0.43f)
    };
    private static readonly Color Brass = new Color(0.86f, 0.61f, 0.28f);
    private static readonly string[] Names = { "Cloud Keep", "Mirror Cave", "Forest Vault", "City Vault", "Space Cargo" };
    private int shown = -1;
    private Transform cargo;

    internal static int VisibleMask => GameSession.IsGamePlayer
        ? (GameClientSession.Instance != null ? GameClientSession.Instance.TreasureMask : 0)
        : WorldProgress.TreasureMask;

    internal static Vector3 Slot(int region)
    {
        int i = Mathf.Clamp(region, 0, 4);
        return new Vector3(-4.4f + (i % 3) * 2.25f, 5.6f, 26f + (i / 3) * 1.65f);
    }

    private void Update()
    {
        int mask = VisibleMask;
        if (mask == shown) return;
        shown = mask;
        if (cargo != null) Destroy(cargo.gameObject);
        cargo = new GameObject("Foredeck Cargo").transform;
        cargo.SetParent(transform, false);
        Display(cargo, mask, -1);
    }

    internal static void Display(Transform parent, int mask, int exclude)
    {
        for (int i = 0; i < Names.Length; i++)
        {
            if (i == exclude || (mask & (1 << i)) == 0) continue;
            Transform box = new GameObject(Names[i]).transform;
            box.SetParent(parent, false);
            box.localPosition = Slot(i);
            Color enamel = Enamels[i];
            Part(box, "Coffer", PrimitiveType.Cube, new Vector3(0, 0.47f, 0), new Vector3(1.8f, 0.9f, 1.15f), enamel);
            Part(box, "Domed lid", PrimitiveType.Sphere, new Vector3(0, 0.92f, 0), new Vector3(1.82f, 0.56f, 1.16f), enamel);
            foreach (float x in new[] { -0.61f, 0.61f })
            {
                Part(box, "Binding", PrimitiveType.Cube, new Vector3(x, 0.47f, 0), new Vector3(0.12f, 0.91f, 1.18f), Brass);
                Part(box, "Lid band", PrimitiveType.Sphere, new Vector3(x, 0.92f, 0), new Vector3(0.19f, 0.6f, 1.2f), Brass);
            }
            Part(box, "Lock", PrimitiveType.Cube, new Vector3(0, 0.76f, -0.59f), new Vector3(0.25f, 0.3f, 0.08f), Brass);
            Crest(box, i);
            if (exclude < 0)
            {
                BoxCollider solid = box.gameObject.AddComponent<BoxCollider>();
                solid.center = Vector3.up * 0.56f;
                solid.size = new Vector3(1.8f, 1.12f, 1.15f);
            }
        }
    }

    private static void Crest(Transform box, int region)
    {
        Vector3 top = Vector3.up * 1.23f;
        switch (region)
        {
            case 0:
                for (int i = -1; i <= 1; i++)
                    Part(box, "Crown point", PrimitiveType.Cube, top + new Vector3(i * 0.22f, 0.11f, 0),
                        new Vector3(0.17f, i == 0 ? 0.43f : 0.32f, 0.16f), Brass);
                break;
            case 1:
                Part(box, "Mirror crystal", PrimitiveType.Cube, top + Vector3.up * 0.14f,
                    Vector3.one * 0.37f, new Color(0.54f, 0.94f, 1f)).localRotation = Quaternion.Euler(30, 10, 45);
                break;
            case 2:
                for (int i = -1; i <= 1; i += 2)
                    Part(box, "Jade leaf", PrimitiveType.Sphere, top + new Vector3(i * 0.17f, 0.12f, 0),
                        new Vector3(0.24f, 0.52f, 0.14f), new Color(0.32f, 0.74f, 0.37f)).localRotation = Quaternion.Euler(0, 0, -i * 42);
                break;
            case 3:
                Part(box, "Vault dial", PrimitiveType.Cylinder, top, new Vector3(0.6f, 0.09f, 0.6f), Brass);
                Part(box, "Dial handle", PrimitiveType.Cube, top + Vector3.up * 0.15f, new Vector3(0.42f, 0.13f, 0.1f), Enamels[region]);
                break;
            case 4:
                Part(box, "Planet", PrimitiveType.Sphere, top + Vector3.up * 0.15f, Vector3.one * 0.44f, new Color(0.58f, 0.74f, 0.96f));
                Part(box, "Planet ring", PrimitiveType.Cylinder, top + Vector3.up * 0.15f,
                    new Vector3(0.72f, 0.025f, 0.72f), Brass).localRotation = Quaternion.Euler(0, 0, 16);
                break;
        }
    }

    private static Transform Part(Transform parent, string name, PrimitiveType shape, Vector3 at, Vector3 size, Color color)
    {
        GameObject part = GameObject.CreatePrimitive(shape);
        part.name = name;
        part.transform.SetParent(parent, false);
        part.transform.localPosition = at;
        part.transform.localScale = size;
        var collider = part.GetComponent<Collider>();
        collider.enabled = false;
        Destroy(collider);
        RuntimeMaterials.Paint(part.GetComponent<Renderer>(), color);
        return part.transform;
    }
}
