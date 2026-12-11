using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Builds three rotating power-core chambers connected by pressurised station corridors.
public static class SpaceGravityBuilder
{
    private const string StageTitle = "우주 2 · 중력 전환실";
    private const string RootName = "SpaceGravity (built)";
    private const string DialogTitle = "NaWaBa · 우주 중력 전환실";
    private const int N = 5;
    private const float S = 1.95f;          // cell
    private const float H = N * S * 0.5f;  // half size
    private const float W = 0.3f;          // wall
    private const float Tunnel = 1.9f;
    private const float Spacing = 23f;
    private const float FirstRoom = 15f;
    private static readonly Vector3Int Entry = new Vector3Int(2, 0, 0), Exit = new Vector3Int(2, 0, 4);

    private sealed class RoomSpec
    {
        public Vector3Int[] blocks, crates, buttons;
        public (Vector3Int cell, Vector3Int normal, Vector3Int arrow)[] pads;
    }

    private static Vector3Int V(int x, int y, int z) => new Vector3Int(x, y, z);

    // Cells are (x, y, z), y up at the start; the entry door is at (2, 0, 0), the exit at (2, 0, 4).
    private static readonly RoomSpec[] Rooms =
    {
        new RoomSpec
        {
            blocks = new[] { V(0, 3, 3), V(1, 0, 2), V(2, 0, 3) },
            crates = new[] { V(3, 0, 1) },
            buttons = new[] { V(1, 0, 3) },
            pads = new[] { (V(4, 3, -1), V(0, 0, 1), V(0, -1, 0)), (V(3, -1, 4), V(0, 1, 0), V(0, 0, -1)) },
        },
        new RoomSpec
        {
            blocks = new[] { V(1, 0, 3), V(2, 0, 2), V(3, 0, 3), V(3, 1, 1), V(3, 4, 1) },
            crates = new[] { V(3, 0, 2) },
            buttons = new[] { V(1, 0, 0) },
            pads = new[] { (V(4, 4, -1), V(0, 0, 1), V(0, -1, 0)), (V(0, -1, 0), V(0, 1, 0), V(0, 0, -1)), (V(-1, 0, 3), V(1, 0, 0), V(0, -1, 0)) },
        },
        new RoomSpec
        {
            blocks = new[] { V(1, 0, 1), V(1, 2, 1), V(2, 1, 3), V(2, 2, 0), V(3, 1, 1), V(4, 2, 4) },
            crates = new[] { V(0, 0, 1), V(0, 0, 2) },
            buttons = new[] { V(4, 0, 2), V(2, 0, 1) },
            pads = new[] { (V(4, -1, 4), V(0, 1, 0), V(0, 0, 1)), (V(5, 1, 0), V(-1, 0, 0), V(0, -1, 0)), (V(1, -1, 4), V(0, 1, 0), V(1, 0, 0)) },
        },
    };

    private sealed class Mats
    {
        public Material[] faces;
        public Material block, stripe, padOn, padOff, arrow, buttonOn, buttonOff, ring, field, floor, wall, dark, lamp, edge;
    }

    [MenuItem("NaWaBa/우주 중력 전환실 만들기 (Stage_Gravity)")]
    private static void Build()
    {
        ClimbActorController actor = SpaceBuildKit.Begin<SpaceGravityStageController>("Stage_Gravity", StageTitle, RootName, DialogTitle);
        if (actor == null) return;
        SpaceGravityStageController stage = Object.FindFirstObjectByType<SpaceGravityStageController>();
        var m = new Mats
        {
            // +X, -X, +Y, -Y, +Z, -Z (GravityCube.Dirs order)
            faces = new[]
            {
                SpaceBuildKit.Mat("GravityFaceTeal", new Color(0.45f, 0.75f, 0.78f)),
                SpaceBuildKit.Mat("GravityFaceOrange", new Color(0.86f, 0.6f, 0.4f)),
                SpaceBuildKit.Mat("GravityFaceNavy", new Color(0.36f, 0.4f, 0.6f)),
                SpaceBuildKit.Mat("GravityFaceGrey", new Color(0.72f, 0.74f, 0.78f)),
                SpaceBuildKit.Mat("GravityFaceGreen", new Color(0.55f, 0.76f, 0.5f)),
                SpaceBuildKit.Mat("GravityFacePurple", new Color(0.66f, 0.55f, 0.8f)),
            },
            block = SpaceBuildKit.Mat("GravityBlock", new Color(0.46f, 0.5f, 0.58f)),
            stripe = SpaceBuildKit.Mat("PowerStripe", new Color(1f, 0.85f, 0.1f)),
            padOn = SpaceBuildKit.Glow("PadRightOn", new Color(1f, 0.55f, 0.15f), 3f),
            padOff = SpaceBuildKit.Mat("PadRightOff", new Color(0.35f, 0.22f, 0.12f)),
            arrow = SpaceBuildKit.Glow("PadArrow", new Color(1f, 1f, 0.9f), 2f),
            buttonOn = SpaceBuildKit.Glow("GravityButtonOn", new Color(0.3f, 1f, 0.45f), 3f),
            buttonOff = SpaceBuildKit.Glow("GravityButtonOff", new Color(0.9f, 0.2f, 0.15f), 1.2f),
            ring = SpaceBuildKit.Mat("StationHullDark", new Color(0.3f, 0.32f, 0.38f)),
            field = SpaceBuildKit.Glow("DoorField", new Color(0.3f, 0.8f, 1f), 1.4f),
            floor = SpaceBuildKit.Mat("StationFloor", new Color(0.42f, 0.44f, 0.5f)),
            wall = SpaceBuildKit.Mat("StationHull", new Color(0.82f, 0.84f, 0.88f)),
            dark = SpaceBuildKit.Mat("StationHullDark", new Color(0.3f, 0.32f, 0.38f)),
            lamp = SpaceBuildKit.Glow("StationLamp", new Color(0.85f, 0.92f, 1f), 2f),
            edge = SpaceBuildKit.Mat("SpaceGoldFoil", new Color(0.85f, 0.66f, 0.25f)),
        };

        GameObject root = ForestBuildKit.New(RootName, null);
        root.transform.SetPositionAndRotation(actor.transform.position, Quaternion.Euler(0f, actor.transform.eulerAngles.y, 0f));
        Transform frame = root.transform;

        var rooms = new List<GravityRoom>();
        for (int i = 0; i < Rooms.Length; i++)
            rooms.Add(Room(frame, i, Rooms[i], new Vector3(0f, H, FirstRoom + i * Spacing), m));

        // Corridors (static): start -> room 1, between rooms, last room -> airlock.
        float reach = H + W + Tunnel + 0.05f;
        Corridor(frame, "Corridor (start)", -3f, FirstRoom - reach, m);
        for (int i = 0; i + 1 < Rooms.Length; i++)
            Corridor(frame, "Corridor " + (i + 1), FirstRoom + i * Spacing + reach, FirstRoom + (i + 1) * Spacing - reach, m);
        float last = FirstRoom + (Rooms.Length - 1) * Spacing + reach;
        Corridor(frame, "Corridor (airlock)", last, last + 7f, m);
        Airlock(frame, last + 7f, m);
        SpaceObservatoryBuilder.BuildEntranceView(frame, Vector3.forward * (last + 7f));

        StationHatch outer = Hatch(frame, "Dock Outer Hatch", new Vector3(0f, 0f, -3f), 3.8f, m, true);
        StationHatch inner = Hatch(frame, "Dock Inner Hatch", new Vector3(0f, 0f, FirstRoom - reach - 1f), 3.8f, m, false);
        var so = new SerializedObject(stage);
        so.FindProperty("dockOuter").objectReferenceValue = outer;
        so.FindProperty("dockInner").objectReferenceValue = inner;
        so.FindProperty("frame").objectReferenceValue = frame;
        CityBuildKit.SetArray(so.FindProperty("rooms"), rooms.ToArray());
        so.FindProperty("clearAlong").floatValue = last + 5f;
        so.ApplyModifiedProperties();
        var actorSo = new SerializedObject(actor);
        SerializedProperty jump = actorSo.FindProperty("jumpHeight");
        if (jump != null) { jump.floatValue = 3.1f; actorSo.ApplyModifiedProperties(); }
        SpaceBuildKit.SetFallBelow(actor, 20f);
        SpaceBuildKit.Sky(actor.gameObject.scene, actor.transform.position, 11);

        ForestBuildKit.Finish(root,
            "중력 전환실(3D)을 만들고 씬을 저장했습니다.\n" + SpaceBuildKit.SceneFolder + "/Stage_Gravity.unity\n\n" +
            "도킹 에어록과 코어 전환실 세 곳을 생성했습니다. 방 크기 9.75 m, 점프 높이 3.1 m.", DialogTitle);
    }

    // ---------- a room ----------

    private static Vector3 L(Vector3Int c) => new Vector3((c.x + 0.5f) * S - H, (c.y + 0.5f) * S - H, (c.z + 0.5f) * S - H);

    private static bool DoorCell(Vector3Int c, Vector3Int face) =>
        (face == V(0, 0, -1) && (c == Entry || c == Entry + V(0, 1, 0))) ||
        (face == V(0, 0, 1) && (c == Exit || c == Exit + V(0, 1, 0)));

    private static GravityRoom Room(Transform frame, int index, RoomSpec spec, Vector3 at, Mats m)
    {
        Transform room = ForestBuildKit.New("Gravity Room " + (index + 1), frame).transform;
        room.localPosition = at;

        // Faces, a cell at a time (door cells left open).
        for (int f = 0; f < 6; f++)
        {
            Vector3Int d = GravityCube.Dirs[f];
            Transform face = ForestBuildKit.New("Face " + d, room).transform;
            for (int a = 0; a < N; a++)
                for (int b = 0; b < N; b++)
                {
                    Vector3Int c = d.x != 0 ? V(d.x > 0 ? N - 1 : 0, a, b) : d.y != 0 ? V(a, d.y > 0 ? N - 1 : 0, b) : V(a, b, d.z > 0 ? N - 1 : 0);
                    if (DoorCell(c, d)) continue;
                    Vector3 size = d.x != 0 ? new Vector3(W, S, S) : d.y != 0 ? new Vector3(S, W, S) : new Vector3(S, S, W);
                    ForestBuildKit.Box("Panel", face, L(c) + (Vector3)d * (S * 0.5f + W * 0.5f), size, m.faces[f]);
                }
        }
        // The twelve edges (they close the seams between the faces).
        foreach (Vector3Int a in new[] { V(1, 0, 0), V(0, 1, 0), V(0, 0, 1) })
            for (int s1 = -1; s1 <= 1; s1 += 2)
                for (int s2 = -1; s2 <= 1; s2 += 2)
                {
                    Vector3 p, size;
                    float o = H + W * 0.5f, len = 2f * (H + W);
                    if (a.x != 0) { p = new Vector3(0f, s1 * o, s2 * o); size = new Vector3(len, W, W); }
                    else if (a.y != 0) { p = new Vector3(s1 * o, 0f, s2 * o); size = new Vector3(W, len, W); }
                    else { p = new Vector3(s1 * o, s2 * o, 0f); size = new Vector3(W, W, len); }
                    ForestBuildKit.Box("Edge", room, p, size, m.edge, false);
                }

        foreach (Vector3Int b in spec.blocks)
        {
            GameObject block = ForestBuildKit.Box("Block", room, L(b), Vector3.one * S, m.block);
            SpaceBuildKit.NoShadow(ForestBuildKit.Box("Block Band", block.transform, Vector3.zero, new Vector3(1.02f, 0.1f, 1.02f), m.dark, false));
        }

        foreach (float yaw in new[] { 0f, 90f, 180f, 270f })
        {
            Transform bay = ForestBuildKit.New("Service Bay", room).transform;
            bay.localRotation = Quaternion.Euler(0f, yaw, 0f);
            SpaceBuildKit.Fitted(bay, "wall-detail", new Vector3(-S, 0f, H - 0.025f), new Vector3(S, S, 0.05f));
            SpaceBuildKit.Fitted(bay, "display-wall-wide", new Vector3(S, 0.3f, H - 0.06f), new Vector3(S, 0.7f, 0.1f));
        }

        var crates = new List<Transform>();
        foreach (Vector3Int c in spec.crates)
        {
            Transform crate = ForestBuildKit.New("Reactor Core " + (crates.Count + 1), room).transform;
            crate.localPosition = L(c);
            CityBuildKit.Solid(crate, "Core Housing", Vector3.zero, Vector3.one * (S - 0.08f));
            SpaceBuildKit.Fitted(crate, "machine_generator", Vector3.down * (S * 0.5f - 0.04f),
                new Vector3(S - 0.12f, S - 0.1f, S - 0.12f));
            SpaceBuildKit.NoShadow(ForestBuildKit.Primitive(PrimitiveType.Sphere, "Energy Cell", crate,
                Vector3.zero, Vector3.one * (S - 0.16f), Quaternion.identity, m.field));
            crates.Add(crate);
        }

        // Buttons (on the start floor of their cell).
        var lights = new List<Renderer>();
        foreach (Vector3Int b in spec.buttons)
        {
            Vector3 p = L(b) + Vector3.down * (S * 0.5f - 0.02f);
            ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Core Socket Rim", room, p, new Vector3(S, 0.02f, S), Quaternion.identity, m.ring);
            GameObject disk = ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Core Socket", room, p + Vector3.up * 0.025f,
                new Vector3(1f, 0.025f, 1f), Quaternion.identity, m.buttonOff);
            SpaceBuildKit.NoShadow(disk);
            lights.Add(disk.GetComponent<Renderer>());
        }

        // Pads: a plate on the face with an arrow along "arrow".
        var pads = new List<GravityRoom.PadSpec>();
        foreach (var (cell, normal, arrow) in spec.pads)
        {
            Transform pad = ForestBuildKit.New("Pad", room).transform;
            pad.localPosition = L(cell) + (Vector3)normal * (S * 0.5f + 0.03f);
            pad.localRotation = Quaternion.LookRotation((Vector3)arrow, (Vector3)normal);
            GameObject plate = ForestBuildKit.Box("Pad Plate", pad, Vector3.zero, new Vector3(S * 0.82f, 0.06f, S * 0.82f), m.padOff, false);
            SpaceBuildKit.NoShadow(plate);
            SpaceBuildKit.NoShadow(ForestBuildKit.Box("Pad Arrow", pad, new Vector3(0f, 0.045f, -0.12f), new Vector3(0.16f, 0.03f, 0.62f), m.arrow, false));
            foreach (float sgn in new[] { -1f, 1f })
            {
                GameObject head = ForestBuildKit.Box("Pad Arrow", pad, new Vector3(sgn * 0.13f, 0.045f, 0.22f), new Vector3(0.14f, 0.03f, 0.42f), m.arrow, false);
                head.transform.localRotation = Quaternion.Euler(0f, -sgn * 40f, 0f);
                SpaceBuildKit.NoShadow(head);
            }
            pads.Add(new GravityRoom.PadSpec { cell = cell, normal = normal, arrow = arrow, parts = new[] { plate.GetComponent<Renderer>() } });
        }
        foreach (Vector3Int normal in GravityCube.Dirs)
            AddResetPad(room, spec, normal, pads, m);

        // Doors: a glowing field in each opening (2 cells high), a tunnel out from each.
        GameObject entryField = Door(room, Entry, V(0, 0, -1), "Entry", m);
        GameObject exitField = Door(room, Exit, V(0, 0, 1), "Exit", m);
        var exitLamps = new List<Renderer>();
        for (int k = 0; k < spec.buttons.Length; k++)
        {
            float x = (k - (spec.buttons.Length - 1) * 0.5f) * 0.5f;
            GameObject lamp = ForestBuildKit.Primitive(PrimitiveType.Sphere, "Exit Lamp", room,
                L(Exit + V(0, 2, 0)) + new Vector3(x, -0.3f, S * 0.5f - 0.15f), Vector3.one * 0.3f, Quaternion.identity, m.buttonOff);
            SpaceBuildKit.NoShadow(lamp);
            exitLamps.Add(lamp.GetComponent<Renderer>());
        }

        SpaceBuildKit.Point(room, Vector3.zero, new Color(0.9f, 0.93f, 1f), 12f, 1.5f);

        GravityRoom gr = Undo.AddComponent<GravityRoom>(room.gameObject);
        gr.Configure(N, S, spec.blocks, spec.buttons, lights.ToArray(), pads.ToArray(), crates.ToArray(), spec.crates,
            entryField, exitField, exitLamps.ToArray(), m.padOn, m.padOff, m.buttonOn, m.buttonOff);
        EditorUtility.SetDirty(gr);
        return gr;
    }

    // The opening (two cells high) with its field, and a tunnel out to the corridor.
    private static void AddResetPad(Transform room, RoomSpec spec, Vector3Int normal, List<GravityRoom.PadSpec> pads, Mats m)
    {
        Vector3Int across = normal.x == 0 ? Vector3Int.right : Vector3Int.forward;
        Vector3Int along = Vector3Int.RoundToInt(Vector3.Cross(normal, across));
        Vector3Int middle = Vector3Int.one * (N / 2) - normal * (N / 2);
        foreach (int x in new[] { -2, 2, -1, 1, 0 })
        foreach (int z in new[] { -1, 1, 0, -2, 2 })
        {
            Vector3Int at = middle + across * x + along * z;
            if (at == Entry || at == Exit || DoorCell(at, -normal) ||
                System.Array.IndexOf(spec.blocks, at) >= 0 || System.Array.IndexOf(spec.blocks, at + normal) >= 0 ||
                System.Array.IndexOf(spec.crates, at) >= 0 || System.Array.IndexOf(spec.buttons, at) >= 0 ||
                pads.Exists(p => p.normal == normal && p.cell + normal == at)) continue;

            Transform pad = ForestBuildKit.New("Reset Pad", room).transform;
            pad.localPosition = L(at) - (Vector3)normal * (S * 0.5f - 0.025f);
            pad.localRotation = Quaternion.LookRotation((Vector3)along, (Vector3)normal);
            ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Reset Rim", pad, Vector3.zero,
                new Vector3(S * 0.78f, 0.025f, S * 0.78f), Quaternion.identity, m.field);
            GameObject cap = ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Reset Button", pad, Vector3.up * 0.035f,
                new Vector3(S * 0.7f, 0.025f, S * 0.7f), Quaternion.identity, m.dark);
            ResetLabel(pad);
            pads.Add(new GravityRoom.PadSpec { cell = at - normal, normal = normal, parts = new[] { cap.GetComponent<Renderer>() } });
            return;
        }
        throw new System.InvalidOperationException("No free reset pad cell on face " + normal);
    }

    internal static void ResetLabel(Transform pad)
    {
        var label = ForestBuildKit.Text("Reset Label", pad, "RESET", Vector3.up * 0.08f, 0f, 3.2f, Color.white, 1.24f, 0.4f);
        label.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        label.isOverlay = false;
    }

    private static GameObject Door(Transform room, Vector3Int cell, Vector3Int face, string name, Mats m)
    {
        Vector3 o = face;
        Vector3 bottom = L(cell) + o * (S * 0.5f) + Vector3.down * (S * 0.5f);
        StationHatch hatch = Hatch(room, name + " Hatch", bottom + o * (W * 0.5f), S, m, face.z < 0);
        float len = W + Tunnel;
        Vector3 mid = bottom + o * (len * 0.5f);
        TunnelPanel(o, name + " Tunnel Floor", room, mid + Vector3.down * 0.1f, new Vector3(S + 0.4f, 0.2f, len), m.floor);
        TunnelPanel(o, name + " Tunnel Roof", room, mid + Vector3.up * (2f * S + 0.1f), new Vector3(S + 0.4f, 0.2f, len), m.wall);
        for (int s = -1; s <= 1; s += 2)
            TunnelPanel(o, name + " Tunnel Side", room, mid + new Vector3(s * (S * 0.5f + 0.1f), S, 0f), new Vector3(0.2f, 2f * S, len), m.wall);
        SpaceBuildKit.NoShadow(ForestBuildKit.Box(name + " Tunnel Lamp", room, mid + Vector3.up * (2f * S - 0.02f), new Vector3(0.4f, 0.03f, len * 0.7f), m.lamp, false));
        return hatch.gameObject;
    }

    private static void TunnelPanel(Vector3 outward, string name, Transform room, Vector3 mid, Vector3 size, Material material)
    {
        GameObject panel = ForestBuildKit.Box(name, room, mid, size, material);
        TrimTunnelSkin(panel.transform, outward);
    }

    // The chamber shell already covers the first wall-thickness of the tunnel.
    // Keep the original walking and collision surfaces across the threshold.
    internal static void TrimTunnelSkin(Transform panel, Vector3 outward)
    {
        Vector3 size = panel.localScale;
        float original = size.z;
        size.z -= W;
        panel.localScale = size;
        panel.localPosition += outward * (W * 0.5f);
        BoxCollider solid = panel.GetComponent<BoxCollider>();
        solid.size = new Vector3(1f, 1f, original / size.z);
        solid.center = -outward * (W * 0.5f / size.z);
    }

    // ---------- the station corridor ----------

    private static StationHatch Hatch(Transform parent, string name, Vector3 bottom, float width, Mats m, bool open)
    {
        Transform housing = ForestBuildKit.New(name, parent).transform;
        housing.localPosition = bottom;
        Transform shutter = CityBuildKit.Solid(housing, "Sliding Bulkhead", Vector3.up * S,
            new Vector3(width, 2f * S, 0.18f)).transform;
        SpaceBuildKit.Fitted(shutter, "door-double-closed", Vector3.down * S, new Vector3(width - 0.04f, 2f * S, 0.22f));
        GameObject light = ForestBuildKit.Box("Pressure Light", housing, new Vector3(0f, 2f * S - 0.09f, -0.16f),
            new Vector3(width * 0.7f, 0.12f, 0.08f), m.buttonOff, false);
        var hatch = Undo.AddComponent<StationHatch>(housing.gameObject);
        hatch.Configure(shutter, 2f * S + 0.15f, light.GetComponent<Renderer>(), m.buttonOff, m.buttonOn, open);
        EditorUtility.SetDirty(hatch);
        return hatch;
    }

    private static void Corridor(Transform frame, string name, float z0, float z1, Mats m)
    {
        if (z1 <= z0) return;
        Transform c = ForestBuildKit.New(name, frame).transform;
        float len = z1 - z0, mid = (z0 + z1) * 0.5f, w = 3.8f, h = 2f * S;
        ForestBuildKit.Box("Floor", c, new Vector3(0f, -0.15f, mid), new Vector3(w, 0.3f, len), m.floor);
        ForestBuildKit.Box("Roof", c, new Vector3(0f, h + 0.15f, mid), new Vector3(w, 0.3f, len), m.wall);
        // Close the shoulders where a wide transfer corridor meets a narrower rotating tunnel.
        foreach (float end in new[] { z0, z1 })
        {
            if (end < 0f || (name == "Corridor (airlock)" && end == z1)) continue;
            float shoulder = (w - S) * 0.5f;
            foreach (float side in new[] { -1f, 1f })
                ForestBuildKit.Box("Bulkhead Jamb", c, new Vector3(side * (S + shoulder) * 0.5f, h * 0.5f, end),
                    new Vector3(shoulder, h, 0.09f), m.dark);
        }
        for (int side = -1; side <= 1; side += 2)
        {
            float x = side * (w * 0.5f + 0.1f);
            CityBuildKit.Solid(c, "Pressure Hull", new Vector3(x, h * 0.5f, mid), new Vector3(0.2f, h, len));
            int bays = Mathf.Max(1, Mathf.RoundToInt(len / 2.5f));
            for (int i = 0; i < bays; i++)
                SpaceBuildKit.Fitted(c, i % 2 == 0 ? "wall-window" : "wall-detail",
                    new Vector3(x, 0f, z0 + len * (i + 0.5f) / bays),
                    new Vector3(0.24f, h, len / bays), side * 90f);
        }
        SpaceBuildKit.NoShadow(ForestBuildKit.Box("Floor Stripe", c, new Vector3(0f, 0.006f, mid), new Vector3(0.08f, 0.012f, len), m.stripe, false));
        SpaceBuildKit.NoShadow(ForestBuildKit.Box("Roof Lamp", c, new Vector3(0f, h - 0.01f, mid), new Vector3(0.4f, 0.02f, len * 0.8f), m.lamp, false));
        SpaceBuildKit.Point(c, new Vector3(0f, h - 0.4f, mid), new Color(0.85f, 0.9f, 1f), Mathf.Max(6f, len), 1.1f);
    }

    private static void Airlock(Transform frame, float z, Mats m)
    {
        Transform a = ForestBuildKit.New("Airlock", frame).transform;
        a.localPosition = new Vector3(0f, 0f, z);
        CityBuildKit.Solid(a, "EVA Hatch", new Vector3(0f, S, 0.2f), new Vector3(3.8f, 2f * S, 0.4f));
        SpaceBuildKit.Fitted(a, "door-double-closed", Vector3.zero, new Vector3(3.8f, 2f * S, 0.3f));
        SpaceBuildKit.NoShadow(ForestBuildKit.Box("Airlock Wheel", a, new Vector3(0f, S, 0.05f), new Vector3(0.8f, 0.8f, 0.06f), m.edge, false));
        SpaceBuildKit.NoShadow(ForestBuildKit.Box("Airlock Light", a, new Vector3(0f, 2f * S + 0.1f, 0.05f), new Vector3(0.6f, 0.2f, 0.1f), m.padOn, false));
        SpaceBuildKit.Point(a, new Vector3(0f, S * 1.5f, -1f), new Color(1f, 0.6f, 0.3f), 8f, 1.6f);
    }
}
