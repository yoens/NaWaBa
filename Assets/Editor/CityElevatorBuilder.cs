using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Menu: NaWaBa > 도시 끝없는 엘리베이터 만들기 (Stage_Elevator)
// Region 4 (도시, code region 3), game 2. First run copies a forest stage to
// Assets/Scenes/Stage4/Stage_Elevator, swaps the controller for CityElevatorStageController and
// registers it second among the city games. Every run (re)builds "CityElevator (built)":
// four identical elevator cars (the player starts in the first) side by side 40 m apart, each
// opening onto its floor (2026-12-07: dark until the power is back, furnished, stranger upwards):
//   Floor 1 - a dark office of partitions (a winding way), desks with screens, five chargers the
//             core may wait on (one picked at run time; it beeps);
//   Floor 2 - file cabinets with warning lamps (CityMover + TrapHazard): one, a closing pair, a low
//             one to jump, two rows close together; the same desk three times, a door up the wall;
//   Floor 3 - four pedestals, wires across the floor from the back wall, the power box at one
//             wire start (moved at run time), an office on the ceiling, a door in the ceiling;
//   last stop - a short hall of mirrors (the next game).
// A ride moves the player from one car to the next while the doors are shut.
public static class CityElevatorBuilder
{
    private const string StageTitle = "도시 2 · 끝없는 엘리베이터";
    private const string RootName = "CityElevator (built)";
    private const string DialogTitle = "NaWaBa · 도시 끝없는 엘리베이터";
    private const float FloorGap = 40f;      // x between the floors
    private const float Front = 1.6f;        // the car's door line (local z)
    private const float HalfRoom = 8f;

    private sealed class Mats
    {
        public Material steel, carFloor, door, gold, dark, panel, carpet, ceiling, partition, wire, box, stripe, plug, glass, frame,
            beacon, led, oddDoor;
        public Material[] walls;
    }

    [MenuItem("NaWaBa/도시 끝없는 엘리베이터 만들기 (Stage_Elevator)")]
    private static void Build()
    {
        ClimbActorController actor = CityBuildKit.Begin<CityElevatorStageController>("Stage_Elevator", StageTitle, RootName, DialogTitle);
        if (actor == null) return;
        CityElevatorStageController stage = Object.FindFirstObjectByType<CityElevatorStageController>();
        var m = new Mats
        {
            steel = CityBuildKit.Mat("ElevatorSteel", new Color(0.62f, 0.64f, 0.66f)),
            carFloor = CityBuildKit.Mat("ElevatorFloor", new Color(0.24f, 0.22f, 0.2f)),
            door = CityBuildKit.Mat("ElevatorDoor", new Color(0.72f, 0.74f, 0.76f)),
            gold = CityBuildKit.Mat("RuinGold", new Color(1f, 0.8f, 0.25f)),
            dark = CityBuildKit.Mat("MirrorShaftDark", new Color(0.02f, 0.02f, 0.03f)),
            panel = CityBuildKit.Mat("ElevatorPanel", new Color(0.12f, 0.12f, 0.14f)),
            carpet = CityBuildKit.Mat("OfficeCarpet", new Color(0.36f, 0.4f, 0.46f)),
            ceiling = CityBuildKit.Mat("OfficeCeiling", new Color(0.92f, 0.92f, 0.9f)),
            partition = CityBuildKit.Mat("OfficePartition", new Color(0.55f, 0.6f, 0.66f)),
            wire = CityBuildKit.Mat("OfficeWire", new Color(0.95f, 0.45f, 0.1f)),
            box = CityBuildKit.Mat("PowerBox", new Color(0.3f, 0.32f, 0.36f)),
            stripe = CityBuildKit.Mat("PowerStripe", new Color(1f, 0.85f, 0.1f)),
            plug = CityBuildKit.Mat("WirePlug", new Color(0.3f, 0.3f, 0.3f)),
            glass = CityBuildKit.Mat("MirrorGlass", new Color(0.75f, 0.85f, 0.95f, 0.1f)),
            frame = CityBuildKit.Mat("MirrorFrameGold", new Color(0.78f, 0.62f, 0.28f)),
            beacon = CityBuildKit.Mat("CabinetBeacon", new Color(1f, 0.62f, 0.15f)),
            led = CityBuildKit.Mat("ChargerLed", new Color(1f, 0.15f, 0.1f)),
            oddDoor = CityBuildKit.Mat("OddDoor", new Color(0.45f, 0.3f, 0.2f)),
            walls = new[]
            {
                CityBuildKit.Mat("OfficeWall", new Color(0.86f, 0.84f, 0.78f)),
                CityBuildKit.Mat("OfficeWallGreen", new Color(0.7f, 0.78f, 0.7f)),
                CityBuildKit.Mat("OfficeWallOdd", new Color(0.78f, 0.7f, 0.86f)),
            },
        };

        GameObject root = ForestBuildKit.New(RootName, null);
        root.transform.SetPositionAndRotation(actor.transform.position, Quaternion.Euler(0f, actor.transform.eulerAngles.y, 0f));
        Transform t = root.transform;

        var floors = new CityElevatorFloor[3];
        floors[0] = OfficeFloor(t, m);
        floors[1] = CabinetFloor(t, m);
        floors[2] = WireFloor(t, m);
        CityElevatorCar last = Car(t, "Car (last stop)", new Vector3(3 * FloorGap, 0f, 0f), m);
        MirrorHall(t, 3 * FloorGap, m);

        Undo.AddComponent<CityElevatorAmbience>(root);
        var so = new SerializedObject(stage);
        CityBuildKit.SetArray(so.FindProperty("floors"), floors);
        so.FindProperty("lastCar").objectReferenceValue = last;
        so.ApplyModifiedProperties();
        CityBuildKit.Look(new Color(0.42f, 0.42f, 0.45f), Color.white, 0.15f, new Vector3(90f, 0f, 0f), Color.black, 0f);

        ForestBuildKit.Finish(root,
            "끝없는 엘리베이터를 만들고 씬을 저장했습니다.\n" + CityBuildKit.SceneFolder + "/Stage_Elevator.unity\n\n" +
            "· 엘리베이터 4대(층 표시 = 점 1·2·3개, 마지막 = 보물 문양). 문이 닫힌 동안 다음 엘리베이터로 옮겨짐\n" +
            "· 전원이 없는 층은 어두움(전원을 되살리면 조명이 차례로 켜짐)\n" +
            "· 1층 어두운 칸막이 사무실, 코어는 충전기 5곳 중 한 곳(삐- 소리) · 2층 서류장 5개(한 개·닫히는 한 쌍·점프로 넘는 낮은 것·두 줄)\n" +
            "· 3층 전선과 받침대 4개(틀리면 엘리베이터로), 천장에 붙은 사무실\n" +
            "· 든 코어는 방전됨(난이도 City Core Seconds), 들고 있으면 서류장이 빨라짐\n" +
            "· 코어는 닿으면 듦, 받침대에 점프해 착지하면 꽂힘 → 불이 켜지고 엘리베이터 버튼 점등\n" +
            "· 난이도: 서류장 속도 City Cabinet Speed (쉬움 0.75 · 보통 1 · 어려움 1.3)", DialogTitle);
    }

    // ---------- the car ----------

    private static CityElevatorCar Car(Transform parent, string name, Vector3 at, Mats m)
    {
        Transform c = ForestBuildKit.New(name, parent).transform;
        c.localPosition = at;
        ForestBuildKit.Slab("Car Floor", c, -1.6f, 1.6f, -1.6f, Front, -0.2f, 0f, m.carFloor);
        CityBuildKit.NoShadow(ForestBuildKit.Slab("Car Ceiling", c, -1.7f, 1.7f, -1.7f, Front, 2.8f, 2.95f, m.steel));
        ForestBuildKit.Slab("Car Wall (back)", c, -1.7f, 1.7f, -1.7f, -1.6f, 0f, 2.8f, m.steel);
        ForestBuildKit.Slab("Car Wall (left)", c, -1.7f, -1.6f, -1.6f, Front, 0f, 2.8f, m.steel);
        ForestBuildKit.Slab("Car Wall (right)", c, 1.6f, 1.7f, -1.6f, Front, 0f, 2.8f, m.steel);
        ForestBuildKit.Slab("Car Front (left)", c, -1.6f, -0.8f, Front - 0.1f, Front, 0f, 2.8f, m.steel);
        ForestBuildKit.Slab("Car Front (right)", c, 0.8f, 1.6f, Front - 0.1f, Front, 0f, 2.8f, m.steel);
        ForestBuildKit.Slab("Car Front (top)", c, -0.8f, 0.8f, Front - 0.1f, Front, 2.4f, 2.8f, m.steel);
        // Doors inside the front wall: they slide behind its sides.
        GameObject left = ForestBuildKit.Slab("Door (left)", c, -0.8f, 0f, Front - 0.2f, Front - 0.13f, 0f, 2.4f, m.door);
        GameObject right = ForestBuildKit.Slab("Door (right)", c, 0f, 0.8f, Front - 0.2f, Front - 0.13f, 0f, 2.4f, m.door);
        ForestBuildKit.Slab("Handrail", c, -1.2f, 1.2f, -1.6f, -1.52f, 0.95f, 1.0f, m.gold, false);

        // Floor signs (inside over the door and outside over the door): 1, 2, 3 dots, then the treasure gem.
        var signs = new GameObject[4];
        for (int k = 0; k < 4; k++)
        {
            GameObject sign = ForestBuildKit.New("Floor Sign " + k, c);
            signs[k] = sign;
            for (int side = 0; side < 2; side++)
            {
                Transform face = ForestBuildKit.New(side == 0 ? "Inside" : "Outside", sign.transform).transform;
                face.localPosition = side == 0 ? new Vector3(0f, 2.6f, Front - 0.11f) : new Vector3(0f, 2.65f, Front + 0.23f);
                face.localRotation = Quaternion.Euler(0f, side == 0 ? 180f : 0f, 0f);
                CityBuildKit.NoShadow(ForestBuildKit.Box("Sign Plate", face, Vector3.zero, new Vector3(0.9f, 0.3f, 0.02f), m.panel, false));
                if (k < 3)
                    for (int d = 0; d <= k; d++)
                        CityBuildKit.NoShadow(ForestBuildKit.Primitive(PrimitiveType.Sphere, "Dot", face,
                            new Vector3((d - k * 0.5f) * 0.22f, 0f, 0.02f), new Vector3(0.14f, 0.14f, 0.03f), Quaternion.identity, m.gold));
                else
                    CityBuildKit.Symbol(face, "Gem", new Vector3(0f, 0f, -0.04f), Quaternion.identity, 0.28f, m.panel, m.gold, false);
            }
            sign.SetActive(k == 0);
        }

        // The button: lights up once the floor has power.
        ForestBuildKit.Box("Button Panel", c, new Vector3(1.58f, 1.25f, 0.9f), new Vector3(0.03f, 0.5f, 0.3f), m.panel, false);
        GameObject bulb = ForestBuildKit.Primitive(PrimitiveType.Sphere, "Button", c, new Vector3(1.56f, 1.3f, 0.9f),
            new Vector3(0.05f, 0.12f, 0.12f), Quaternion.identity, m.panel);
        CityLamp button = Undo.AddComponent<CityLamp>(bulb);
        button.Configure(bulb.GetComponent<Renderer>(), null, new Color(0.3f, 1f, 0.4f), new Color(0.15f, 0.15f, 0.17f), false);

        Transform inside = ForestBuildKit.New("Inside", c).transform;
        CityBuildKit.Point(c, new Vector3(0f, 2.5f, 0f), new Color(1f, 0.95f, 0.85f), 4.5f, 1.4f);

        CityElevatorCar car = Undo.AddComponent<CityElevatorCar>(c.gameObject);
        var so = new SerializedObject(car);
        so.FindProperty("doorLeft").objectReferenceValue = left.transform;
        so.FindProperty("doorRight").objectReferenceValue = right.transform;
        so.FindProperty("doorTravel").floatValue = 0.8f;
        CityBuildKit.SetArray(so.FindProperty("floorSigns"), signs);
        so.FindProperty("nextButton").objectReferenceValue = button;
        so.FindProperty("inside").objectReferenceValue = inside;
        so.ApplyModifiedPropertiesWithoutUndo();
        return car;
    }

    // ---------- a floor's room ----------

    private sealed class Room
    {
        public Transform frame;
        public CityElevatorCar car;
        public float depth, height;
        public CityLamp[] lamps;
        public readonly List<CityLamp> screens = new List<CityLamp>();
        public readonly List<Transform> fans = new List<Transform>();
    }

    // lampTilt: the ceiling lamps hang crooked (degrees, the strange floors).
    private static Room NewRoom(Transform parent, int index, float depth, float height, Mats m, float lampTilt = 0f)
    {
        var r = new Room { depth = depth, height = height };
        r.frame = ForestBuildKit.New("Floor " + (index + 1), parent).transform;
        r.frame.localPosition = new Vector3(index * FloorGap, 0f, 0f);
        r.car = Car(r.frame, "Car", Vector3.zero, m);
        Transform f = r.frame;
        Material wall = m.walls[Mathf.Clamp(index, 0, m.walls.Length - 1)];
        float z0 = Front, z1 = Front + depth, h = HalfRoom;
        ForestBuildKit.Slab("Room Floor", f, -h, h, z0, z1, -0.2f, 0f, m.carpet);
        CityBuildKit.NoShadow(ForestBuildKit.Slab("Room Ceiling", f, -h - 0.2f, h + 0.2f, z0, z1 + 0.2f, height, height + 0.15f, m.ceiling));
        ForestBuildKit.Slab("Wall (south, left)", f, -h - 0.2f, -0.8f, z0, z0 + 0.2f, 0f, height, wall);
        ForestBuildKit.Slab("Wall (south, right)", f, 0.8f, h + 0.2f, z0, z0 + 0.2f, 0f, height, wall);
        ForestBuildKit.Slab("Wall (south, over the door)", f, -0.8f, 0.8f, z0, z0 + 0.2f, 2.4f, height, wall);
        ForestBuildKit.Slab("Wall (north)", f, -h - 0.2f, h + 0.2f, z1, z1 + 0.2f, 0f, height, wall);
        ForestBuildKit.Slab("Wall (west)", f, -h - 0.2f, -h, z0, z1, 0f, height, wall);
        ForestBuildKit.Slab("Wall (east)", f, h, h + 0.2f, z0, z1, 0f, height, wall);
        // Power lamps, dark until the core is in; they come on from the door inwards (in this order).
        float[] along = { 0.14f, 0.38f, 0.62f, 0.86f };
        r.lamps = new CityLamp[along.Length];
        for (int i = 0; i < along.Length; i++)
        {
            Vector3 at = new Vector3(i % 2 == 0 ? -2.2f : 2.2f, height - 0.04f, z0 + depth * along[i]);
            GameObject panel = ForestBuildKit.Box("Ceiling Lamp", f, at, new Vector3(2f, 0.06f, 1f), m.panel, false);
            if (lampTilt != 0f)
            {
                float tilt = lampTilt * (i % 2 == 0 ? 1f : -0.7f);
                panel.transform.localRotation = Quaternion.Euler(0f, 0f, tilt);
                panel.transform.localPosition += Vector3.down * 0.1f;    // hanging loose, off the ceiling
            }
            CityBuildKit.NoShadow(panel);
            GameObject lightGo = ForestBuildKit.New("Lamp Light", f);
            lightGo.transform.localPosition = at + Vector3.down * 0.5f;
            Light light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.96f, 0.88f);
            light.range = Mathf.Max(8f, depth * 0.45f);
            light.intensity = 1.8f;
            light.shadows = LightShadows.None;
            CityLamp lamp = Undo.AddComponent<CityLamp>(panel);
            lamp.Configure(panel.GetComponent<Renderer>(), light, new Color(1f, 0.98f, 0.9f), new Color(0.15f, 0.15f, 0.17f), false);
            r.lamps[i] = lamp;
        }
        CityBuildKit.Point(f, new Vector3(-1.4f, height - 0.3f, z0 + 0.6f), new Color(1f, 0.25f, 0.2f), 6f, 1.2f);
        return r;
    }

    private static CityElevatorFloor FinishFloor(Room r, CityCore core, Transform[] pedestals, float darkness,
        Transform[] coreSpots = null, bool beeper = false)
    {
        CityElevatorFloor floor = Undo.AddComponent<CityElevatorFloor>(r.frame.gameObject);
        var so = new SerializedObject(floor);
        so.FindProperty("car").objectReferenceValue = r.car;
        so.FindProperty("core").objectReferenceValue = core;
        CityBuildKit.SetArray(so.FindProperty("pedestals"), pedestals);
        CityBuildKit.SetArray(so.FindProperty("powerLamps"), r.lamps);
        so.FindProperty("darkness").floatValue = darkness;
        CityBuildKit.SetArray(so.FindProperty("coreSpots"), coreSpots ?? new Transform[0]);
        so.FindProperty("beeper").boolValue = beeper;
        CityBuildKit.SetArray(so.FindProperty("screens"), r.screens.ToArray());
        CityBuildKit.SetArray(so.FindProperty("fans"), r.fans.ToArray());
        so.ApplyModifiedPropertiesWithoutUndo();
        return floor;
    }

    private static CityCore Core(Transform parent, Vector3 standAt, Mats m, bool stand = true)
    {
        if (stand) Charger(parent, "Core Stand", standAt, m, true);
        Transform core = ForestBuildKit.New("Power Core", parent).transform;
        core.localPosition = standAt + Vector3.up * (stand ? 1.15f : 0.45f);
        GameObject gem = ForestBuildKit.Primitive(PrimitiveType.Cube, "Core", core, Vector3.zero, Vector3.one * 0.42f,
            Quaternion.Euler(45f, 0f, 45f), m.stripe);
        CityBuildKit.NoShadow(gem);
        GameObject lightGo = ForestBuildKit.New("Core Glow", core);
        Light glow = lightGo.AddComponent<Light>();
        glow.type = LightType.Point;
        glow.color = new Color(1f, 0.85f, 0.3f);
        glow.range = 4.5f;
        glow.intensity = 1.8f;
        glow.shadows = LightShadows.None;
        CityCore c = Undo.AddComponent<CityCore>(core.gameObject);
        c.Configure(gem.transform);
        EditorUtility.SetDirty(c);
        return c;
    }

    // A charger the core can wait on: a floor stand (0.7 m) or a small dock (on a desk), with a red LED.
    // Returns where a waiting core floats.
    private static Transform Charger(Transform parent, string name, Vector3 bottom, Mats m, bool floorStand)
    {
        Transform c = ForestBuildKit.New(name, parent).transform;
        c.localPosition = bottom;
        float top = floorStand ? 0.7f : 0.08f;
        if (floorStand) ForestBuildKit.Box("Stand", c, new Vector3(0f, 0.35f, 0f), new Vector3(0.6f, 0.7f, 0.6f), m.box);
        else ForestBuildKit.Box("Dock", c, new Vector3(0f, 0.04f, 0f), new Vector3(0.36f, 0.08f, 0.36f), m.box, false);
        CityBuildKit.NoShadow(ForestBuildKit.Box("Dock Ring", c, new Vector3(0f, top + 0.006f, 0f),
            new Vector3(floorStand ? 0.4f : 0.26f, 0.012f, floorStand ? 0.4f : 0.26f), m.stripe, false));
        CityBuildKit.NoShadow(ForestBuildKit.Primitive(PrimitiveType.Sphere, "LED", c,
            new Vector3(0f, top * 0.6f, floorStand ? -0.305f : -0.185f), Vector3.one * 0.05f, Quaternion.identity, m.led));
        Transform spot = ForestBuildKit.New("Core Spot", c).transform;
        spot.localPosition = new Vector3(0f, top + 0.45f, 0f);
        return spot;
    }

    private static Transform Pedestal(Transform parent, string name, Vector3 bottom, Mats m)
    {
        GameObject p = ForestBuildKit.Box(name, parent, bottom + Vector3.up * 0.25f, new Vector3(1.2f, 0.5f, 1.2f), m.box);
        // A gold socket ring 1.2 cm above the top (no flicker).
        CityBuildKit.NoShadow(ForestBuildKit.Primitive(PrimitiveType.Cylinder, "Socket", parent, bottom + new Vector3(0f, 0.506f, 0f),
            new Vector3(0.7f, 0.006f, 0.7f), Quaternion.identity, m.gold));
        return p.transform;
    }

    // ---------- office pieces ----------

    // A desk with a screen (its glass lights up with the power), keyboard and chair. The desk's back
    // edge is at "back" (local z), the chair in front of it (towards -z of "facing").
    private static void Desk(Room r, Transform parent, Vector3 back, float yaw, Mats m, bool chairToWall = false)
    {
        Transform d = ForestBuildKit.New("Desk", parent).transform;
        d.localPosition = back;
        d.localRotation = Quaternion.Euler(0f, yaw, 0f);
        CityBuildKit.Fitted(d, CityBuildKit.FurnitureFolder, "desk", new Vector3(0f, 0f, -0.4f), new Vector3(1.6f, 0.78f, 0.8f), 180f, true);
        CityBuildKit.Fitted(d, CityBuildKit.FurnitureFolder, "computerScreen", new Vector3(0f, 0.78f, -0.2f), new Vector3(0.6f, 0.45f, 0.2f), 180f, false);
        CityBuildKit.Fitted(d, CityBuildKit.FurnitureFolder, "computerKeyboard", new Vector3(0f, 0.78f, -0.55f), new Vector3(0.45f, 0.03f, 0.15f), 180f, false);
        CityBuildKit.Fitted(d, CityBuildKit.FurnitureFolder, "computerMouse", new Vector3(0.36f, 0.78f, -0.55f), new Vector3(0.06f, 0.03f, 0.1f), 180f, false);
        CityBuildKit.Fitted(d, CityBuildKit.FurnitureFolder, "chairDesk", new Vector3(0f, 0f, -1.1f), new Vector3(0.6f, 1f, 0.6f),
            chairToWall ? 180f : 0f, false);
        // The screen's glass: a thin pane 6 mm in front of the model.
        GameObject glass = ForestBuildKit.Box("Screen Glass", d, new Vector3(0f, 0.78f + 0.25f, -0.306f), new Vector3(0.5f, 0.3f, 0.006f), m.panel, false);
        CityBuildKit.NoShadow(glass);
        CityLamp screen = Undo.AddComponent<CityLamp>(glass);
        screen.Configure(glass.GetComponent<Renderer>(), null, new Color(0.55f, 0.85f, 1f), new Color(0.05f, 0.06f, 0.08f), false);
        r.screens.Add(screen);
    }

    // A ceiling fan turning about its own centre once the power is back.
    private static void Fan(Room r, Vector3 at)
    {
        Transform pivot = ForestBuildKit.New("Ceiling Fan", r.frame).transform;
        pivot.localPosition = new Vector3(at.x, r.height, at.z);
        CityBuildKit.Fitted(pivot, CityBuildKit.FurnitureFolder, "ceilingFan", new Vector3(0f, -0.45f, 0f), new Vector3(1.4f, 0.45f, 1.4f), 0f, false);
        r.fans.Add(pivot);
    }

    // A door that leads nowhere (frame, panel, knob), flat on a wall or the ceiling.
    private static void OddDoor(Transform parent, string name, Vector3 center, Quaternion rotation, Mats m)
    {
        Transform d = ForestBuildKit.New(name, parent).transform;
        d.localPosition = center;
        d.localRotation = rotation;
        CityBuildKit.NoShadow(ForestBuildKit.Box("Door Frame", d, Vector3.zero, new Vector3(1.1f, 2.2f, 0.04f), m.steel, false));
        CityBuildKit.NoShadow(ForestBuildKit.Box("Door Panel", d, new Vector3(0f, 0f, 0.03f), new Vector3(0.9f, 2.05f, 0.03f), m.oddDoor, false));
        CityBuildKit.NoShadow(ForestBuildKit.Primitive(PrimitiveType.Sphere, "Knob", d, new Vector3(0.33f, -0.05f, 0.07f),
            Vector3.one * 0.07f, Quaternion.identity, m.gold));
    }

    // ---------- floor 1: a dark office of partitions ----------

    private static CityElevatorFloor OfficeFloor(Transform parent, Mats m)
    {
        Room r = NewRoom(parent, 0, 15.4f, 3.2f, m);
        Transform f = r.frame;
        var spots = new List<Transform>();
        // A winding way: four partition rows, each open at one end (alternating).
        for (int j = 0; j < 4; j++)
        {
            float z = Front + 3f * (j + 1) + 0.2f;
            bool gapEast = j % 2 == 0;
            float x0 = gapEast ? -HalfRoom : -HalfRoom + 3.4f, x1 = gapEast ? HalfRoom - 3.4f : HalfRoom;
            ForestBuildKit.Slab("Partition", f, x0, x1, z - 0.1f, z + 0.1f, 0f, 2.3f, m.partition);
            // Desks against the partitions (corridors stay 2 m wide).
            for (int d = 0; d < 2; d++)
            {
                float x = (gapEast ? -5.5f : -1.5f) + d * 3.4f;
                Desk(r, f, new Vector3(x, 0f, z - 0.15f), 0f, m);
                // Some desks carry a charger the core may wait on (beside the screen).
                if (j >= 1 && (j + d) % 2 == 1 || j == 3)
                    spots.Add(Charger(f, "Desk Charger", new Vector3(x - 0.5f, 0.78f, z - 0.5f), m, false));
            }
            CityBuildKit.Fitted(f, CityBuildKit.FurnitureFolder, "trashcan", new Vector3(gapEast ? 3.9f : -3.4f, 0f, z - 0.45f),
                new Vector3(0.4f, 0.5f, 0.4f), 0f, false);
        }
        CityBuildKit.Fitted(f, CityBuildKit.FurnitureFolder, "pottedPlant", new Vector3(-7.3f, 0f, Front + 0.7f), new Vector3(0.8f, 1.5f, 0.8f), 0f, true);
        CityBuildKit.Fitted(f, CityBuildKit.FurnitureFolder, "coatRackStanding", new Vector3(2.2f, 0f, Front + 0.6f), new Vector3(0.6f, 1.8f, 0.6f), 0f, true);
        CityBuildKit.Fitted(f, CityBuildKit.FurnitureFolder, "bookcaseClosedWide", new Vector3(7.3f, 0f, Front + 14.8f), new Vector3(1.2f, 2.2f, 0.5f), 270f, true);
        CityBuildKit.Fitted(f, CityBuildKit.FurnitureFolder, "bookcaseOpen", new Vector3(-7.4f, 0f, Front + 14.4f), new Vector3(1f, 2f, 0.45f), 90f, true);
        for (int k = 0; k < 3; k++)
            CityBuildKit.Fitted(f, CityBuildKit.FurnitureFolder, "cardboardBoxClosed", new Vector3(5.6f + (k % 2) * 0.1f, k * 0.45f, Front + 14.9f),
                new Vector3(0.6f, 0.45f, 0.5f), k * 12f, k == 0);
        Fan(r, new Vector3(0f, 0f, Front + 7.6f));
        // The back charger (the core's place when it was always here).
        Transform back = Charger(f, "Core Stand", new Vector3(0f, 0f, Front + 14.2f), m, true);
        spots.Insert(0, back);
        CityCore core = Core(f, new Vector3(0f, 0.7f, Front + 14.2f), m, false);
        Transform pedestal = Pedestal(f, "Pedestal", new Vector3(-4.6f, 0f, Front + 1.2f), m);
        return FinishFloor(r, core, new[] { pedestal }, 0.1f, spots.ToArray(), true);
    }

    // ---------- floor 2: file cabinets (a little strange already) ----------

    // A cabinet sliding on the shared clock with an amber warning lamp on top; touching it = hit.
    private static void Cabinet(Transform f, string name, Vector3 rest, Vector3 size, string model, Vector3 travel, float period, float phase, Mats m)
    {
        Transform cab = ForestBuildKit.New(name, f).transform;
        cab.localPosition = rest;
        Rigidbody body = Undo.AddComponent<Rigidbody>(cab.gameObject);
        body.isKinematic = true;
        body.useGravity = false;
        var solid = Undo.AddComponent<BoxCollider>(cab.gameObject);
        solid.center = new Vector3(0f, size.y * 0.5f, 0f);
        solid.size = size;
        CityBuildKit.Fitted(cab, CityBuildKit.FurnitureFolder, model, Vector3.zero, size, 0f, false);
        GameObject hit = ForestBuildKit.New("Hit Box", cab);
        hit.layer = ForestBuildKit.IgnoreRaycast;
        var box = hit.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.center = new Vector3(0f, size.y * 0.5f - 0.05f, 0f);
        box.size = new Vector3(size.x + 0.3f, size.y - 0.1f, size.z + 0.3f);
        Undo.AddComponent<TrapHazard>(hit);
        CityMover mover = Undo.AddComponent<CityMover>(cab.gameObject);
        mover.Configure(CityMover.Mode.Slide, travel, period, phase);
        EditorUtility.SetDirty(mover);
        // The warning lamp (seen in the dark).
        CityBuildKit.NoShadow(ForestBuildKit.Primitive(PrimitiveType.Sphere, "Warning Lamp", cab, new Vector3(0f, size.y + 0.08f, 0f),
            new Vector3(0.22f, 0.16f, 0.22f), Quaternion.identity, m.beacon));
        CityBuildKit.Point(cab, new Vector3(0f, size.y + 0.3f, 0f), new Color(1f, 0.6f, 0.15f), 3.2f, 1.3f);
    }

    private static CityElevatorFloor CabinetFloor(Transform parent, Mats m)
    {
        Room r = NewRoom(parent, 1, 20.4f, 2.9f, m, 4f);   // a little lower than the floor below
        Transform f = r.frame;
        var tall = new Vector3(3f, 2.4f, 1f);
        // 1: one cabinet.
        Cabinet(f, "Cabinet 1", new Vector3(0f, 0f, Front + 5f), tall, "bookcaseClosedDoors", new Vector3(6.3f, 0f, 0f), 4.4f, 0f, m);
        // 2: a pair closing in the middle (the sides stay open), opening again.
        Cabinet(f, "Cabinet 2 (left)", new Vector3(-4.25f, 0f, Front + 8.8f), tall, "bookcaseClosedDoors", new Vector3(2.75f, 0f, 0f), 3.6f, 0.25f, m);
        Cabinet(f, "Cabinet 2 (right)", new Vector3(4.25f, 0f, Front + 8.8f), tall, "bookcaseClosedDoors", new Vector3(-2.75f, 0f, 0f), 3.6f, 0.25f, m);
        // 3: a low one, fast: jump over it.
        Cabinet(f, "Cabinet 3 (low)", new Vector3(0f, 0f, Front + 12.4f), new Vector3(3.6f, 0.8f, 0.6f), "bookcaseOpenLow", new Vector3(6f, 0f, 0f), 2.4f, 0.4f, m);
        // 4, 5: two rows close together on different beats.
        Cabinet(f, "Cabinet 4", new Vector3(0f, 0f, Front + 15f), tall, "bookcaseClosedDoors", new Vector3(6.3f, 0f, 0f), 4.6f, 0.1f, m);
        Cabinet(f, "Cabinet 5", new Vector3(0f, 0f, Front + 17.6f), tall, "bookcaseClosedDoors", new Vector3(-6.3f, 0f, 0f), 3.1f, 0.6f, m);
        foreach (float z in new[] { 5f, 8.8f, 12.4f, 15f, 17.6f })
            // Rails on the floor (1.2 cm high: no flicker with the carpet).
            ForestBuildKit.Box("Rail", f, new Vector3(0f, 0.006f, Front + z), new Vector3(15.6f, 0.012f, 0.3f), m.steel, false);

        // Not quite right: the same desk three times, every chair turned to the wall; a door up the wall.
        for (int k = 0; k < 3; k++)
            Desk(r, f, new Vector3(1.9f + k * 1.9f, 0f, Front + 3.4f), 0f, m, true);
        OddDoor(f, "Door (up the wall)", new Vector3(-7.97f, 1.7f, Front + 3.2f), Quaternion.Euler(0f, 90f, 0f), m);
        CityBuildKit.Fitted(f, CityBuildKit.FurnitureFolder, "pottedPlant", new Vector3(7.2f, 0f, Front + 0.8f), new Vector3(1.2f, 2.2f, 1.2f), 0f, true);
        CityBuildKit.Fitted(f, CityBuildKit.FurnitureFolder, "pottedPlant", new Vector3(-7.2f, 0f, Front + 19.8f), new Vector3(1.2f, 2.2f, 1.2f), 0f, true);
        GameObject leaning = CityBuildKit.Fitted(f, CityBuildKit.FurnitureFolder, "bookcaseClosed", new Vector3(7.5f, 0f, Front + 19.6f),
            new Vector3(0.5f, 2f, 0.9f), 270f, false);
        if (leaning != null) leaning.transform.localRotation *= Quaternion.Euler(0f, 0f, 6f);
        Fan(r, new Vector3(-3f, 0f, Front + 2.6f));
        CityCore core = Core(f, new Vector3(0f, 0f, Front + 19.6f), m);
        Transform pedestal = Pedestal(f, "Pedestal", new Vector3(-5f, 0f, Front + 1.2f), m);
        return FinishFloor(r, core, new[] { pedestal }, 0.35f);
    }

    // ---------- floor 3: wires ----------

    private static readonly float[] WireStartX = { -5.4f, -2.6f, 0.4f, 3.2f };
    private static readonly float[] PedestalX = { -4.5f, -1.5f, 1.5f, 4.5f };
    private static readonly int[] PedestalOfStart = { 2, 0, 3, 1 };

    private static CityElevatorFloor WireFloor(Transform parent, Mats m)
    {
        const float depth = 14.4f;
        Room r = NewRoom(parent, 2, depth, 3.4f, m, 9f);
        Transform f = r.frame;
        float back = Front + depth - 0.25f;
        float pedestalZ = Front + 7.4f;
        var pedestals = new Transform[4];
        for (int i = 0; i < 4; i++)
            pedestals[i] = Pedestal(f, "Pedestal " + (i + 1), new Vector3(PedestalX[i], 0f, pedestalZ), m);
        var starts = new Transform[4];
        for (int k = 0; k < 4; k++)
        {
            float sx = WireStartX[k], px = PedestalX[PedestalOfStart[k]];
            float row = back - 0.9f - 0.9f * k;
            // Across the floor: verticals 3 cm high, the cross pieces 1.8 cm (they pass under).
            ForestBuildKit.Box("Wire", f, new Vector3(sx, 0.015f, (back + row) * 0.5f), new Vector3(0.12f, 0.03f, back - row + 0.06f), m.wire, false);
            ForestBuildKit.Box("Wire", f, new Vector3((sx + px) * 0.5f, 0.009f, row), new Vector3(Mathf.Abs(px - sx) + 0.12f, 0.018f, 0.12f), m.wire, false);
            float end = pedestalZ + 0.62f;
            ForestBuildKit.Box("Wire", f, new Vector3(px, 0.015f, (row + end) * 0.5f), new Vector3(0.12f, 0.03f, row - end + 0.06f), m.wire, false);
            ForestBuildKit.Box("Plug", f, new Vector3(sx, 0.15f, back), new Vector3(0.3f, 0.3f, 0.2f), m.plug, false);
            Transform start = ForestBuildKit.New("Wire Start " + (k + 1), f).transform;
            start.localPosition = new Vector3(sx, 0f, back);
            starts[k] = start;
        }
        Transform powerBox = ForestBuildKit.New("Power Box", f).transform;
        powerBox.localPosition = starts[0].localPosition;
        ForestBuildKit.Box("Box", powerBox, new Vector3(0f, 0.65f, 0.05f), new Vector3(0.9f, 1.3f, 0.36f), m.box, false);
        CityBuildKit.NoShadow(ForestBuildKit.Box("Bolt Stripe", powerBox, new Vector3(0f, 0.85f, -0.14f), new Vector3(0.6f, 0.18f, 0.02f), m.stripe, false));
        CityBuildKit.Point(powerBox, new Vector3(0f, 1.5f, -0.5f), new Color(1f, 0.85f, 0.3f), 3f, 1.4f);

        // Things are not quite right up here: a desk and chairs on the ceiling, a chair on its side.
        Transform upside = ForestBuildKit.New("Ceiling Office", f).transform;
        upside.localPosition = new Vector3(2.5f, r.height, Front + 4f);
        upside.localRotation = Quaternion.Euler(180f, 0f, 0f);
        CityBuildKit.Fitted(upside, CityBuildKit.FurnitureFolder, "desk", Vector3.zero, new Vector3(1.6f, 0.78f, 0.8f), 0f, false);
        CityBuildKit.Fitted(upside, CityBuildKit.FurnitureFolder, "chairDesk", new Vector3(0f, 0f, -0.9f), new Vector3(0.6f, 1f, 0.6f), 0f, false);
        GameObject tipped = CityBuildKit.Fitted(f, CityBuildKit.FurnitureFolder, "chairDesk", new Vector3(-6.5f, 0.3f, Front + 3f), new Vector3(0.6f, 1f, 0.6f), 0f, false);
        if (tipped != null) tipped.transform.localRotation *= Quaternion.Euler(0f, 0f, 80f);
        CityBuildKit.Fitted(upside, CityBuildKit.FurnitureFolder, "computerScreen", new Vector3(0f, 0.78f, 0.2f), new Vector3(0.6f, 0.45f, 0.2f), 180f, false);
        CityBuildKit.Fitted(upside, CityBuildKit.FurnitureFolder, "pottedPlant", new Vector3(-2.2f, 0f, 1.5f), new Vector3(0.8f, 1.4f, 0.8f), 0f, false);
        CityBuildKit.Fitted(upside, CityBuildKit.FurnitureFolder, "lampSquareFloor", new Vector3(1.6f, 0f, -1.4f), new Vector3(0.5f, 1.5f, 0.5f), 0f, false);
        // A door in the ceiling, chairs stacked to the ceiling, a desk going into the wall, stairs up to nothing.
        OddDoor(f, "Door (in the ceiling)", new Vector3(-3.2f, r.height - 0.03f, Front + 5f), Quaternion.Euler(90f, 0f, 0f), m);
        for (int k = 0; k < 3; k++)
        {
            GameObject chair = CityBuildKit.Fitted(f, CityBuildKit.FurnitureFolder, "chairDesk", new Vector3(-6.4f, k * 1.05f, Front + 5.6f),
                new Vector3(0.6f, 1f, 0.6f), k * 37f, k == 0);
            if (chair != null && k > 0) chair.transform.localRotation *= Quaternion.Euler(k * 6f, 0f, 0f);
        }
        CityBuildKit.Fitted(f, CityBuildKit.FurnitureFolder, "desk", new Vector3(7.75f, 0f, Front + 4.6f), new Vector3(1.6f, 0.78f, 0.8f), 90f, false);
        CityBuildKit.Fitted(f, CityBuildKit.FurnitureFolder, "stairs", new Vector3(6.9f, 0f, Front + 1.9f), new Vector3(1.2f, r.height, 2f), 0f, false);

        CityCore core = Core(f, new Vector3(4f, 0f, Front + 1.4f), m);
        CityElevatorFloor floor = FinishFloor(r, core, pedestals, 0.3f);
        var so = new SerializedObject(floor);
        so.FindProperty("powerBox").objectReferenceValue = powerBox;
        CityBuildKit.SetArray(so.FindProperty("wireStarts"), starts);
        CityBuildKit.SetInts(so.FindProperty("pedestalOfStart"), PedestalOfStart);
        so.ApplyModifiedPropertiesWithoutUndo();
        return floor;
    }

    // ---------- the last stop ----------

    private static void MirrorHall(Transform parent, float x, Mats m)
    {
        Transform f = ForestBuildKit.New("Hall of Mirrors", parent).transform;
        f.localPosition = new Vector3(x, 0f, 0f);
        const float h = 5f, depth = 9f, height = 3.6f;
        float z0 = Front, z1 = Front + depth;
        ForestBuildKit.Slab("Hall Floor", f, -h, h, z0, z1, -0.2f, 0f, m.carFloor);
        CityBuildKit.NoShadow(ForestBuildKit.Slab("Hall Ceiling", f, -h - 0.2f, h + 0.2f, z0, z1 + 0.2f, height, height + 0.15f, m.dark));
        ForestBuildKit.Slab("Wall (south, left)", f, -h - 0.2f, -0.8f, z0, z0 + 0.2f, 0f, height, m.dark);
        ForestBuildKit.Slab("Wall (south, right)", f, 0.8f, h + 0.2f, z0, z0 + 0.2f, 0f, height, m.dark);
        ForestBuildKit.Slab("Wall (south, over the door)", f, -0.8f, 0.8f, z0, z0 + 0.2f, 2.4f, height, m.dark);
        ForestBuildKit.Slab("Wall (north)", f, -h - 0.2f, h + 0.2f, z1, z1 + 0.2f, 0f, height, m.dark);
        ForestBuildKit.Slab("Wall (west)", f, -h - 0.2f, -h, z0, z1, 0f, height, m.dark);
        ForestBuildKit.Slab("Wall (east)", f, h, h + 0.2f, z0, z1, 0f, height, m.dark);
        // Tall mirrors in gold frames all round (glossy dark panes).
        for (int i = 0; i < 3; i++)
        {
            float z = z0 + 2f + i * 2.6f;
            for (int side = -1; side <= 1; side += 2)
            {
                float wx = side * (h - 0.03f);
                ForestBuildKit.Box("Mirror Frame", f, new Vector3(wx, 1.5f, z), new Vector3(0.04f, 2.8f, 1.8f), m.frame, false);
                ForestBuildKit.Box("Mirror", f, new Vector3(wx - side * 0.03f, 1.5f, z), new Vector3(0.02f, 2.6f, 1.6f), m.glass, false);
            }
        }
        ForestBuildKit.Box("Mirror Frame", f, new Vector3(0f, 1.6f, z1 - 0.03f), new Vector3(2.4f, 3f, 0.04f), m.frame, false);
        ForestBuildKit.Box("Mirror", f, new Vector3(0f, 1.6f, z1 - 0.06f), new Vector3(2.2f, 2.8f, 0.02f), m.glass, false);
        CityBuildKit.Point(f, new Vector3(0f, height - 0.5f, z0 + depth * 0.5f), new Color(0.85f, 0.9f, 1f), 9f, 1.6f);
    }
}
