using System.Collections.Generic;
using UnityEngine;
using static SpacewalkLook;

// Positions relative to the last airlock on module B. Both peers build the same flight targets.
internal static class SpacewalkExterior
{
    private static readonly Vector3[] HullStops =
    {
        new(-6, 1, 36), new(-10, -4, 45), new(-8, 0, 54),
        new(0, 3, 61), new(8, 0, 67), new(10, -3, 76),
    };

    private static readonly Vector3[] BeltStops =
    {
        new(18, 0, 80), new(28, 2, 84), new(39, 4, 84),
        new(44, 9, 92), new(55, 13, 94), new(64, 17, 90), new(68, 18, 81),
        new(68, 15, 71), new(63, 11, 62), new(54, 7, 58),
        new(46, 5, 52), new(39, 4, 45), new(33, 3, 37), new(28, 4, 28),
        new(24, 5, 19), new(22, 6, 9), new(24, 7, 0), new(32, 7, -6),
    };

    // From asteroid 3 these three anchors descend through the debris stream and rejoin at 11.
    private static readonly Vector3[] InnerStops = { new(36, 1, 74), new(38, -2, 64), new(43, 0, 55) };

    private static readonly Color Hull = new(0.72f, 0.76f, 0.8f);
    private static readonly Color Frame = new(0.23f, 0.29f, 0.36f);
    private static readonly Color Copper = new(0.81f, 0.5f, 0.19f);

    internal static void Build(List<SpaceHandhold> route, SpaceHandhold[] saved, Transform exterior)
    {
        var module = new GameObject("Survey Habitat").transform;
        module.SetParent(exterior, false);
        module.localPosition = saved[10].transform.localPosition;
        BuildHabitat(module);
        int insert = route.IndexOf(saved[11]);
        for (int i = 0; i < HullStops.Length; i++)
        {
            Vector3 stop = HullStops[i];
            SpaceHandhold grip = Object.Instantiate(i == 3 ? saved[10] : saved[6], exterior);
            grip.name = "Hull Service Rail " + (i + 1);
            grip.transform.localPosition = module.localPosition + stop;
            Vector3 foot = stop + Vector3.down * 1.36f;
            Vector3 axis = new(0f, -7f, stop.z);
            Vector3 skin = axis + (foot - axis).normalized * 7.2f;
            Vector3 support = foot - skin;
            Transform bracket = Part(module, "Rail Bracket", PrimitiveType.Cube, (foot + skin) * 0.5f,
                new Vector3(0.5f, support.magnitude, 0.65f), Copper);
            bracket.localRotation = Quaternion.FromToRotation(Vector3.up, support);
            route.Insert(insert++, grip);
        }

        // Share only the visible meteor mesh. The drifting hazard keeps its own movement and contacts.
        Transform hazard = saved[10].transform.parent.parent.Find("Drifting Rock");
        MeshFilter stone = hazard != null ? hazard.GetComponentInChildren<MeshFilter>() : null;
        Renderer lamp = saved[10].transform.Find("Airlock Light")?.GetComponent<Renderer>();
        for (int i = 0; i < BeltStops.Length + InnerStops.Length; i++)
        {
            bool inner = i >= BeltStops.Length;
            Vector3 stop = inner ? InnerStops[i - BeltStops.Length] : BeltStops[i];
            bool depot = i == 2 || i == 8;
            string name = inner ? "Debris Lane " + (i - BeltStops.Length + 1) : "Survey Asteroid " + (i + 1);
            var site = new GameObject(name).transform;
            site.SetParent(exterior, false);
            site.localPosition = module.localPosition + stop;
            float width = depot ? 6.4f : 3.7f + i % 3 * 0.75f;
            Rock(site, stone, Vector3.down * 0.18f, new Vector3(width, width * 0.65f, width * 0.82f), i * 137f);
            // A survey anchor caps the rough crown and marks the exact surface where the boots settle.
            Part(site, "Survey Anchor", PrimitiveType.Cylinder, Vector3.down * 0.21f,
                new Vector3(1.45f, 0.21f, 1.45f), depot ? Copper : Frame);
            Transform stripe = Part(site, "Landing Marker", PrimitiveType.Cube, new Vector3(0.51f, 0.01f, 0f),
                new Vector3(0.12f, 0.03f, 0.58f), inner ? Copper : Hull);
            if (lamp != null && depot)
            {
                stripe.GetComponent<Renderer>().sharedMaterial = lamp.sharedMaterial;
                Part(site, "Oxygen Cylinder", PrimitiveType.Capsule, new Vector3(-0.85f, -0.3f, 0f),
                    new Vector3(0.45f, 0.62f, 0.45f), new Color(0.25f, 0.8f, 0.55f));
            }
            if (i == 2)
            {
                RouteArrow(site, BeltStops[3] - stop, new Color(0.25f, 0.8f, 0.55f));
                RouteArrow(site, InnerStops[0] - stop, Copper);
            }
            SpaceHandhold landing = site.gameObject.AddComponent<SpaceHandhold>();
            landing.Configure(Vector3.zero, depot, false);
            route.Insert(insert++, landing);

            float side = i % 2 == 0 ? -1f : 1f;
            Vector3 backdrop = stop + new Vector3(side * (18 + i % 4 * 4), -20 - i % 3 * 3, 2);
            Transform fragment = Rock(module, stone, backdrop, Vector3.one * (2.4f + i % 4), 81f * i);
            fragment.gameObject.AddComponent<SpaceDrifter>().Configure(SpaceDrifter.Mode.Spin,
                Vector3.zero, new Vector3(1f, 2f, 0f).normalized, 3f + i % 3, 4f, 0f);
        }
        // The short lane trades the outer oxygen stop for a timed crossing. Its motion and hit
        // sphere share the same parent and trap clock, including during a control handoff.
        var crossing = new GameObject("Crossing Debris").transform;
        crossing.SetParent(module, false);
        crossing.localPosition = (InnerStops[0] + InnerStops[1]) * 0.5f + Vector3.up * 0.9f;
        Rock(crossing, stone, Vector3.up * 1.1f, new Vector3(2.6f, 2.2f, 2.4f), 32f);
        crossing.gameObject.AddComponent<SpaceHazard>().Configure(new[] { new Vector4(0f, 0f, 0f, 1.25f) });
        crossing.gameObject.AddComponent<SpaceDrifter>().Configure(SpaceDrifter.Mode.Slide,
            Vector3.right * 5f, Vector3.up, 0f, 5f, 0f);
    }

    private static void RouteArrow(Transform site, Vector3 heading, Color color)
    {
        heading.y = 0f;
        var arrow = new GameObject("Route Marker").transform;
        arrow.SetParent(site, false);
        arrow.localPosition = heading.normalized * 0.63f + Vector3.up * 0.06f;
        arrow.localRotation = Quaternion.LookRotation(heading);
        for (int side = -1; side <= 1; side += 2)
        {
            Transform stroke = Part(arrow, "Chevron", PrimitiveType.Cube, new Vector3(side * 0.12f, 0f, 0f),
                new Vector3(0.1f, 0.06f, 0.42f), color);
            stroke.localRotation = Quaternion.Euler(0f, -side * 37f, 0f);
        }
    }

    private static void BuildHabitat(Transform module)
    {
        Quaternion alongHull = Quaternion.Euler(90f, 0f, 0f);
        Part(module, "Pressure Hull", PrimitiveType.Cylinder, new Vector3(0f, -7f, 56f),
            new Vector3(14.5f, 22f, 14.5f), Hull).localRotation = alongHull;
        for (int z = 35; z <= 77; z += 6)
        {
            Part(module, "Pressure Collar", PrimitiveType.Cylinder, new Vector3(0f, -7f, z),
                new Vector3(14.9f, 0.22f, 14.9f), Frame).localRotation = alongHull;
            for (int side = -1; side <= 1; side += 2)
            {
                Transform port = Part(module, "Cabin Window", PrimitiveType.Cube, new Vector3(side * 7.17f, -6.3f, z + 1f),
                    new Vector3(0.22f, 0.64f, 1.2f), new Color(0.25f, 0.75f, 0.86f));
                port.localRotation = Quaternion.Euler(0f, 0f, side * 5f);
            }
        }
        for (int side = -1; side <= 1; side += 2)
        {
            Part(module, "Radiator Boom", PrimitiveType.Cube, new Vector3(side * 12f, -10f, 57f),
                new Vector3(12f, 0.38f, 0.5f), Copper);
            for (int fin = 0; fin < 5; fin++)
                Part(module, "Radiator Fin", PrimitiveType.Cube, new Vector3(side * (9f + fin * 1.9f), -10.3f, 57f),
                    new Vector3(1.65f, 0.16f, 11f), Frame);
        }
    }

    // Align the top of the mesh bounds with the requested crown, independently of the FBX pivot.
    private static Transform Rock(Transform parent, MeshFilter source, Vector3 crown, Vector3 size, float yaw)
    {
        Vector3 centre = crown - Vector3.up * size.y * 0.5f;
        if (source == null || source.sharedMesh == null)
            return Part(parent, "Rock", PrimitiveType.Sphere, centre, size, Frame);
        var rock = new GameObject("Meteor Fragment").transform;
        rock.SetParent(parent, false);
        Mesh mesh = source.sharedMesh;
        Bounds bounds = mesh.bounds;
        rock.localRotation = Quaternion.Euler(0f, yaw, 0f);
        rock.localScale = new Vector3(size.x / bounds.size.x, size.y / bounds.size.y, size.z / bounds.size.z);
        rock.localPosition = centre - rock.localRotation * Vector3.Scale(bounds.center, rock.localScale);
        rock.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        rock.gameObject.AddComponent<MeshRenderer>().sharedMaterials = source.GetComponent<MeshRenderer>().sharedMaterials;
        return rock;
    }
}
