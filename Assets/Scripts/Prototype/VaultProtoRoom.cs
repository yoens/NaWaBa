using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Test-scene prototype for raising the quality of 숲 4 · 보물방 (2026-12-12). Not part of the stage
// flow: menu "NaWaBa/보물방 개선 시안 테스트 씬 만들기" builds four scenes (room shell + player rig),
// and this component builds the devices of one idea when play starts.
//   Hands    (A) a different hands-on control per device: push picture slabs into slots,
//                jump next to a statue to turn it (its shadow on the wall follows), jump next to a
//                drum to turn it (the guardian's eyes light when it is right).
//   Feedback (B) today's growth room (landing buttons turn slabs, a lever confirms) with each right
//                slab answering at once (F toggles), and the two fail rules side by side (G toggles).
//   Show     (C) presentation: a camera look at the clue wall on entering, light colour per room
//                (T), and a big opening (the wall splits, a beam, dust and sand).
//   Finale   (D) a last room that uses all three devices at once, then one long opening.
// Keys: 1-4 = the other test scenes (editor play mode), R = start this one again.
public enum VaultProtoMode { Hands, Feedback, Show, Finale, SeedRelay }

public partial class VaultProtoRoom : MonoBehaviour
{
    [SerializeField] private VaultProtoMode mode;
    [SerializeField] private string title = "";

    public void Configure(VaultProtoMode roomMode, string roomTitle) { mode = roomMode; title = roomTitle; }

    // Room shell made by the menu (local space): floor y 0, x -6..6, z -1..14; back wall face at
    // z 13.75 with a door gap x -1.5..1.5 up to 3.2 (not in Hands); alcove behind it; entrance at z -1.
    public const float WallZ = 13.75f, DoorHalf = 1.5f, DoorHeight = 3.2f;
    public static readonly Vector3 Spawn = new Vector3(0f, 0f, -3f);

    private enum Pic { Seed, Sprout, Sapling, Bloom, Sun, Wave, Leaf, Bird, Snake, Moon }

    private static readonly Color Stone = new Color(0.55f, 0.52f, 0.45f);
    private static readonly Color StoneDark = new Color(0.33f, 0.31f, 0.28f);
    private static readonly Color Gold = new Color(1f, 0.8f, 0.28f);
    private static readonly Color WaterColor = new Color(0.25f, 0.62f, 0.95f);
    private static readonly Color Flame = new Color(1f, 0.55f, 0.15f);
    private static readonly Color Unlit = new Color(0.16f, 0.15f, 0.14f);
    private static readonly Color Root = new Color(0.36f, 0.24f, 0.13f);

    // Something turned 90° by a jump next to it (statues, drums, channel pieces) or a lever.
    private class Turner
    {
        public Transform pivot;
        public int turns;
        public float shown;
        public Action changed;
        public bool lever, locked;
        public float pull;
        public Action pulled;
    }

    // A floor button pressed by landing on it.
    private class Pad
    {
        public Vector3 at;
        public Transform cap;
        public float down;
        public Action pressed;
    }

    private class Slab { public Transform t; public Vector2Int cell; public Pic pic; public Vector3 from, to; public float move = 1f; }

    private readonly List<Turner> turners = new List<Turner>();
    private readonly List<Pad> pads = new List<Pad>();
    private readonly List<Action> resets = new List<Action>();
    private ClimbActorController actor;
    private ClimbCameraController follow;
    private InputRouter input;
    private Transform marker;
    private float lastLanding = -10f, bannerUntil;
    private string banner = "";
    private UITone bannerTone = UITone.Success;

    // ---------- build ----------

    private void Start()
    {
        actor = FindFirstObjectByType<ClimbActorController>();
        follow = FindFirstObjectByType<ClimbCameraController>();
        input = FindFirstObjectByType<InputRouter>();
        if (actor != null)
        {
            actor.JumpPressed += OnJump;
            lastLanding = actor.LandedAt;
        }
        marker = Prim(PrimitiveType.Cube, "Aim Marker", transform, Vector3.zero, Vector3.one * 0.3f, Gold).transform;
        marker.gameObject.SetActive(false);
        Torches();
        switch (mode)
        {
            case VaultProtoMode.Hands: BuildHands(); break;
            case VaultProtoMode.Feedback: BuildFeedback(); break;
            case VaultProtoMode.Show: BuildShow(); break;
            case VaultProtoMode.Finale: BuildFinale(); break;
            case VaultProtoMode.SeedRelay: BuildSeedRelay(); break;
        }
    }

    private void OnDestroy()
    {
        if (actor != null) actor.JumpPressed -= OnJump;
    }

    private readonly List<Light> torchLights = new List<Light>();

    private void Torches()
    {
        foreach (float side in new[] { -1f, 1f })
            foreach (float z in new[] { 3f, 9f })
            {
                Vector3 at = new Vector3(side * 5.85f, 2.6f, z);
                Box("Torch", transform, at, new Vector3(0.2f, 0.5f, 0.2f), new Color(0.4f, 0.27f, 0.14f));
                Prim(PrimitiveType.Sphere, "Torch Flame", transform, at + Vector3.up * 0.35f, Vector3.one * 0.22f, Flame);
                torchLights.Add(PointLight(at + new Vector3(-side * 0.5f, 0.4f, 0f), new Color(1f, 0.65f, 0.35f), 9f, 1.6f));
            }
        PointLight(new Vector3(0f, 4.8f, 11f), new Color(1f, 0.85f, 0.65f), 12f, 1.2f);
    }

    // ---------- A: hands-on controls ----------

    private readonly List<Slab> slabs = new List<Slab>();
    private readonly Dictionary<Vector2Int, Slab> slabAt = new Dictionary<Vector2Int, Slab>();
    private bool slabsDone, statuesDone, drumsDone, handsDone;
    private Slab pushing;
    private float pushTimer;
    private Transform[] slotWater = new Transform[4];
    private Transform muralBloom;

    private static Vector3 SlabCenter(Vector2Int c) => new Vector3(-5.1f + 1.2f * c.x, 0f, 12.5f - 1.2f * c.y);

    private void BuildHands()
    {
        // 1 Push the growth slabs into the slots under the mural, in the mural's order.
        Pic[] growth = { Pic.Seed, Pic.Sprout, Pic.Sapling, Pic.Bloom };
        for (int i = 0; i < 4; i++)
        {
            Vector3 c = SlabCenter(new Vector2Int(i, 0));
            Panel(new Vector3(c.x, 2.7f, WallZ), 1.05f, 1.05f);
            Icon(transform, growth[i], new Vector3(c.x, 2.7f, WallZ - 0.09f), 0.95f);
            Box("Slot", transform, c + new Vector3(0f, 0.02f, 0f), new Vector3(1.12f, 0.04f, 1.12f), StoneDark);
            slotWater[i] = Box("Slot Water", transform, new Vector3(c.x, 1.25f, WallZ - 0.06f), new Vector3(0.18f, 1.7f, 0.04f), WaterColor).transform;
            slotWater[i].gameObject.SetActive(false);
        }
        muralBloom = new GameObject("Mural Bloom").transform;
        muralBloom.SetParent(transform, false);
        muralBloom.localPosition = new Vector3(SlabCenter(new Vector2Int(3, 0)).x, 3.15f, WallZ - 0.16f);
        for (int k = 0; k < 5; k++)
            Prim(PrimitiveType.Sphere, "Petal", muralBloom, new Vector3(Mathf.Cos(k * 1.256f) * 0.32f, Mathf.Sin(k * 1.256f) * 0.32f, 0f), Vector3.one * 0.2f, new Color(0.95f, 0.5f, 0.72f));
        muralBloom.localScale = Vector3.zero;
        // Solvable in 12 pushes (checked with a small search; nobody can stand west of column 0).
        var starts = new[] { (new Vector2Int(2, 1), Pic.Bloom), (new Vector2Int(1, 2), Pic.Seed), (new Vector2Int(2, 3), Pic.Sprout), (new Vector2Int(3, 2), Pic.Sapling) };
        foreach (var (cell, pic) in starts)
        {
            var go = Box($"Slab {pic}", transform, SlabCenter(cell) + Vector3.up * 0.5f, Vector3.one * 0.98f, new Color(0.78f, 0.68f, 0.5f), true);
            Transform t = go.transform;
            // Pictures on the front and the top (children of an unscaled holder).
            var pics = new GameObject("Pictures").transform;
            pics.SetParent(t, false);
            pics.localScale = new Vector3(1f / 0.98f, 1f / 0.98f, 1f / 0.98f);
            Icon(pics, pic, new Vector3(0f, 0f, -0.52f), 0.78f);
            Transform top = Icon(pics, pic, new Vector3(0f, 0.52f, 0f), 0.78f);
            top.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var slab = new Slab { t = t, cell = cell, pic = pic };
            slab.from = slab.to = t.localPosition;
            slabs.Add(slab);
            slabAt[cell] = slab;
        }

        // 2 Statues: jump next to one to turn it; its shadow on the wall must fill the gold outline.
        AddStatue(0.85f, 10.4f, 0, 0, 1);
        AddStatue(2.6f, 10.4f, 1, 1, 2);
        // 3 Guardian drums: jump next to one to turn it; the guardian's eyes light when it shows its sign.
        AddDrum(4.1f, 11.2f, Pic.Bird, Pic.Sun, 2);
        AddDrum(5.35f, 11.2f, Pic.Snake, Pic.Wave, 3);
    }

    private void TickHands(float dt)
    {
        UpdatePush(dt);
        foreach (Slab s in slabs)
        {
            if (s.move >= 1f) continue;
            s.move = Mathf.Min(1f, s.move + dt / 0.22f);
            s.t.localPosition = Vector3.Lerp(s.from, s.to, s.move * s.move * (3f - 2f * s.move));
        }
        Pic[] growth = { Pic.Seed, Pic.Sprout, Pic.Sapling, Pic.Bloom };
        int right = 0;
        for (int i = 0; i < 4; i++)
        {
            bool ok = slabAt.TryGetValue(new Vector2Int(i, 0), out Slab s) && s.pic == growth[i] && s.move >= 1f;
            if (ok != slotWater[i].gameObject.activeSelf)
            {
                slotWater[i].gameObject.SetActive(ok);
                if (ok) NaWaBaAudio.PlayAt(NaWaBaSfx.Select, slotWater[i].position);
            }
            if (ok) right++;
        }
        bool done = right == 4;
        muralBloom.localScale = Vector3.MoveTowards(muralBloom.localScale, done ? Vector3.one : Vector3.zero, dt * 2f);
        if (done && !slabsDone) Solve("성장 벽화: 꽃이 피었다", ref slabsDone);
        bool statues = statueOk.Count > 0 && statueOk.TrueForAll(f => f());
        if (statues && !statuesDone) Solve("그림자가 윤곽에 맞았다", ref statuesDone);
        bool drums = drumOk.Count > 0 && drumOk.TrueForAll(f => f());
        if (drums && !drumsDone) Solve("수호자의 눈이 모두 켜졌다", ref drumsDone);
        if (slabsDone && statuesDone && drumsDone && !handsDone)
        {
            handsDone = true;
            Show("세 장치 완료! 보물상자가 올라온다", UITone.Success, 4f);
            NaWaBaAudio.Play(NaWaBaSfx.Treasure);
            RiseChest(new Vector3(0f, 0f, 5.5f));
        }
        TickChest(dt);
    }

    private void Solve(string text, ref bool flag)
    {
        flag = true;
        Show(text, UITone.Accent, 2.5f);
        NaWaBaAudio.Play(NaWaBaSfx.Correct);
    }

    // Walking into a slab (towards its centre, along a grid axis) for a moment pushes it a cell.
    private void UpdatePush(float dt)
    {
        Vector2 move = input != null && input.isActiveAndEnabled ? Vector2.ClampMagnitude(input.ReadMove(), 1f) : Vector2.zero;
        Slab candidate = null;
        Vector2Int dir = Vector2Int.zero;
        if (move.sqrMagnitude > 0.25f && follow != null && actor != null)
        {
            Vector3 wish = transform.InverseTransformDirection(follow.PlanarRotation * new Vector3(move.x, 0f, move.y));
            wish.y = 0f;
            wish.Normalize();
            Vector3 player = transform.InverseTransformPoint(actor.transform.position);
            float best = float.MaxValue;
            foreach (Slab s in slabs)
            {
                if (s.move < 1f) continue;
                Vector3 d = s.t.localPosition - player;
                d.y = 0f;
                bool alongX = Mathf.Abs(d.x) > Mathf.Abs(d.z);
                float along = alongX ? Mathf.Abs(d.x) : Mathf.Abs(d.z), lateral = alongX ? Mathf.Abs(d.z) : Mathf.Abs(d.x);
                if (along > 0.95f || lateral > 0.42f) continue;
                Vector3 axis = alongX ? new Vector3(Mathf.Sign(d.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(d.z));
                if (Vector3.Dot(wish, axis) < 0.7f) continue;
                if (along < best) { best = along; candidate = s; dir = new Vector2Int((int)axis.x, -(int)axis.z); }
            }
        }
        if (candidate == null || candidate != pushing) { pushing = candidate; pushTimer = 0f; return; }
        pushTimer += dt;
        if (pushTimer < 0.18f) return;
        pushTimer = 0f;
        Vector2Int to = candidate.cell + dir;
        if (to.x < 0 || to.x > 3 || to.y < 0 || to.y > 4 || slabAt.ContainsKey(to)) return;
        slabAt.Remove(candidate.cell);
        candidate.cell = to;
        slabAt[to] = candidate;
        candidate.from = candidate.t.localPosition;
        candidate.to = SlabCenter(to) + Vector3.up * 0.5f;
        candidate.move = 0f;
        NaWaBaAudio.PlayAt(NaWaBaSfx.Push, candidate.t.position);
    }

    // ---------- statues and their shadows ----------

    private static readonly (Vector3 c, Vector3 s)[][] Shapes =
    {
        new[] { (new Vector3(0f, 0.55f, 0f), new Vector3(0.36f, 1.1f, 0.36f)), (new Vector3(0.36f, 0.85f, 0f), new Vector3(0.5f, 0.16f, 0.16f)),
                (new Vector3(0f, 0.45f, 0.32f), new Vector3(0.16f, 0.16f, 0.44f)) },
        new[] { (new Vector3(0f, 0.4f, 0f), new Vector3(0.4f, 0.8f, 0.4f)), (new Vector3(0.2f, 1.0f, 0f), new Vector3(0.3f, 0.4f, 0.3f)),
                (new Vector3(0f, 0.3f, 0.3f), new Vector3(0.15f, 0.15f, 0.36f)) },
    };
    private const float ShadowScale = 1.25f, ShadowY = 1.55f;
    private readonly List<Func<bool>> statueOk = new List<Func<bool>>();

    private static (Vector3 c, Vector3 s) Turned((Vector3 c, Vector3 s) box, int k)
    {
        Vector3 c = box.c, s = box.s;
        for (int i = 0; i < (k % 4); i++) c = new Vector3(c.z, c.y, -c.x);
        if (k % 2 == 1) s = new Vector3(s.z, s.y, s.x);
        return (c, s);
    }

    private Turner AddStatue(float x, float z, int shape, int start, int target, Action<bool> onRight = null)
    {
        Box("Pedestal", transform, new Vector3(x, 0.25f, z), new Vector3(0.95f, 0.5f, 0.95f), StoneDark, true);
        var pivot = new GameObject("Statue").transform;
        pivot.SetParent(transform, false);
        pivot.localPosition = new Vector3(x, 0.5f, z);
        foreach (var b in Shapes[shape]) Box("Statue Part", pivot, b.c, b.s, new Color(0.7f, 0.66f, 0.58f));
        // Gold outline (target, a little larger) on the wall, the live shadow just in front of it.
        var outline = new GameObject("Outline").transform;
        outline.SetParent(transform, false);
        outline.localPosition = new Vector3(x, ShadowY, WallZ - 0.08f);
        var shadow = new GameObject("Shadow").transform;
        shadow.SetParent(transform, false);
        shadow.localPosition = new Vector3(x, ShadowY, WallZ - 0.11f);
        Panel(new Vector3(x, ShadowY + 0.75f, WallZ), 1.7f, 2.0f);
        var parts = new List<Transform>();
        foreach (var b in Shapes[shape])
        {
            var t = Turned(b, target);
            Box("Outline Part", outline, new Vector3(t.c.x, t.c.y, 0f) * ShadowScale, new Vector3(t.s.x * ShadowScale + 0.09f, t.s.y * ShadowScale + 0.09f, 0.02f), Gold);
            parts.Add(Box("Shadow Part", shadow, Vector3.zero, Vector3.one, new Color(0.05f, 0.05f, 0.06f)).transform);
        }
        Transform lamp = Prim(PrimitiveType.Sphere, "Statue Lamp", transform, new Vector3(x, ShadowY + 1.9f, WallZ - 0.15f), Vector3.one * 0.26f, Unlit).transform;
        var turner = new Turner { pivot = pivot, turns = start };
        turner.shown = start;
        bool wasRight = false;
        turner.changed = () =>
        {
            for (int i = 0; i < parts.Count; i++)
            {
                var t = Turned(Shapes[shape][i], turner.turns);
                parts[i].localPosition = new Vector3(t.c.x, t.c.y, 0f) * ShadowScale;
                parts[i].localScale = new Vector3(t.s.x * ShadowScale, t.s.y * ShadowScale, 0.02f);
            }
            bool right = turner.turns % 4 == target;
            Paint(lamp, right ? Gold : Unlit);
            if (right && !wasRight) NaWaBaAudio.PlayAt(NaWaBaSfx.Discover, lamp.position);
            wasRight = right;
            onRight?.Invoke(right);
        };
        turner.changed();
        turners.Add(turner);
        statueOk.Add(() => turner.turns % 4 == target);
        return turner;
    }

    // ---------- guardian drums ----------

    private readonly List<Func<bool>> drumOk = new List<Func<bool>>();
    private static readonly Pic[] DrumFaces = { Pic.Leaf, Pic.Moon, Pic.Wave, Pic.Sun };

    private Turner AddDrum(float x, float z, Pic guardian, Pic sign, int start, Action<bool> onRight = null)
    {
        // Relief: the guardian with its sign behind it, two eyes that light.
        Panel(new Vector3(x, 2.9f, WallZ), 1.25f, 1.7f);
        Icon(transform, sign, new Vector3(x + 0.18f, 3.3f, WallZ - 0.08f), 0.7f);
        Icon(transform, guardian, new Vector3(x - 0.08f, 2.7f, WallZ - 0.12f), 0.85f);
        Transform[] eyes =
        {
            Prim(PrimitiveType.Sphere, "Eye", transform, new Vector3(x - 0.2f, 3.55f, WallZ - 0.1f), Vector3.one * 0.13f, Unlit).transform,
            Prim(PrimitiveType.Sphere, "Eye", transform, new Vector3(x + 0.2f, 3.55f, WallZ - 0.1f), Vector3.one * 0.13f, Unlit).transform,
        };
        Box("Drum Stand", transform, new Vector3(x, 0.3f, z), new Vector3(0.9f, 0.6f, 0.9f), StoneDark, true);
        var pivot = new GameObject("Drum").transform;
        pivot.SetParent(transform, false);
        pivot.localPosition = new Vector3(x, 0.6f, z);
        Prim(PrimitiveType.Cylinder, "Drum Body", pivot, Vector3.up * 0.45f, new Vector3(0.82f, 0.45f, 0.82f), new Color(0.62f, 0.5f, 0.34f));
        for (int i = 0; i < 4; i++)
        {
            // Face i looks toward the player (-Z) after i turns.
            Vector3 d = Quaternion.Euler(0f, -90f * i, 0f) * Vector3.back;
            Transform face = Icon(pivot, DrumFaces[i], d * 0.43f + Vector3.up * 0.45f, 0.5f);
            face.localRotation = Quaternion.LookRotation(-d);
        }
        int want = Array.IndexOf(DrumFaces, sign);
        var turner = new Turner { pivot = pivot, turns = start };
        turner.shown = start;
        bool wasRight = false;
        turner.changed = () =>
        {
            bool right = turner.turns % 4 == want;
            foreach (Transform e in eyes) Paint(e, right ? Gold : Unlit);
            if (right && !wasRight) NaWaBaAudio.PlayAt(NaWaBaSfx.Discover, eyes[0].position);
            wasRight = right;
            onRight?.Invoke(right);
        };
        turner.changed();
        turners.Add(turner);
        drumOk.Add(() => turner.turns % 4 == want);
        return turner;
    }

    // ---------- B: instant feedback and the fail rule ----------

    private bool feedback = true, failToEntrance = true, doorOpen;
    private readonly List<Turner> rotors = new List<Turner>();
    private static readonly Pic[] GrowthFaces = { Pic.Seed, Pic.Sprout, Pic.Sapling, Pic.Bloom };
    private static readonly int[] RotorStart = { 2, 3, 1, 3 };

    private void BuildFeedback()
    {
        BuildDoor();
        float[] xs = { -3.3f, -1.1f, 1.1f, 3.3f };
        for (int i = 0; i < 4; i++)
        {
            int index = i;
            float x = xs[i];
            // Mural above the door: the order to copy.
            Panel(new Vector3(x, 4.3f, WallZ), 1.0f, 1.0f);
            Icon(transform, GrowthFaces[i], new Vector3(x, 4.3f, WallZ - 0.09f), 0.9f);
            // Rotor (four pictures) on a stand, turned by the landing button in front of it.
            Box("Rotor Stand", transform, new Vector3(x, 0.3f, 11.2f), new Vector3(1f, 0.6f, 1f), StoneDark, true);
            var pivot = new GameObject("Rotor").transform;
            pivot.SetParent(transform, false);
            pivot.localPosition = new Vector3(x, 0.6f, 11.2f);
            Box("Rotor Body", pivot, Vector3.up * 0.55f, new Vector3(0.9f, 1.1f, 0.9f), new Color(0.78f, 0.68f, 0.5f));
            for (int k = 0; k < 4; k++)
            {
                Vector3 d = Quaternion.Euler(0f, -90f * k, 0f) * Vector3.back;
                Transform face = Icon(pivot, GrowthFaces[k], d * 0.47f + Vector3.up * 0.55f, 0.7f);
                face.localRotation = Quaternion.LookRotation(-d);
            }
            // Feedback: a lamp ring on the floor and the water channel to the door.
            Transform ring = Box("Lamp Ring", transform, new Vector3(x, 0.025f, 10.25f), new Vector3(0.8f, 0.05f, 0.4f), Unlit).transform;
            Transform channel = Box("Channel Water", transform, new Vector3(x * 0.5f, 0.03f, 12.75f), new Vector3(0.22f, 0.04f, 1.9f), WaterColor).transform;
            channel.localRotation = Quaternion.Euler(0f, Mathf.Atan2(-x * 0.5f, 1.9f) * Mathf.Rad2Deg, 0f);
            channel.gameObject.SetActive(false);
            var rotor = new Turner { pivot = pivot, turns = RotorStart[i], shown = RotorStart[i], locked = true };
            bool wasRight = false;
            rotor.changed = () =>
            {
                bool right = rotor.turns % 4 == index;
                bool show = right && (feedback || doorOpen);
                Paint(ring, show ? Gold : Unlit);
                channel.gameObject.SetActive(show);
                if (show && !wasRight) NaWaBaAudio.PlayAt(NaWaBaSfx.Select, ring.position);
                wasRight = show;
            };
            rotor.changed();
            turners.Add(rotor);
            rotors.Add(rotor);
            AddPad(new Vector3(x, 0f, 9.3f), new Color(0.3f, 0.55f, 1f), () =>
            {
                if (doorOpen) return;
                rotor.turns = (rotor.turns + 1) % 4;
                NaWaBaAudio.PlayAt(NaWaBaSfx.Rotate, rotor.pivot.position);
                rotor.changed();
            });
        }
        AddLever(new Vector3(5.2f, 0f, 9.6f), () =>
        {
            if (doorOpen) return;
            bool all = rotors.TrueForAll(r => r.turns % 4 == rotors.IndexOf(r));
            if (all)
            {
                doorOpen = true;
                foreach (Turner r in rotors) r.changed();
                OpenDoor(false);
                Show("봉인이 풀렸다! 물이 문으로 흐른다", UITone.Success, 3.5f);
                NaWaBaAudio.Play(NaWaBaSfx.Correct);
                return;
            }
            NaWaBaAudio.Play(NaWaBaSfx.Fail);
            for (int i = 0; i < rotors.Count; i++) { rotors[i].turns = RotorStart[i]; rotors[i].changed(); }
            if (failToEntrance)
            {
                actor.TeleportTo(transform.TransformPoint(Spawn), transform.rotation);
                Show("틀렸다 → 보물방 입구로 (지금 규칙)", UITone.Danger, 3f);
            }
            else Show("틀렸다 → 이 방 장치만 처음으로 (제안)", UITone.Danger, 3f);
        });
    }

    private void TickFeedback()
    {
        Keyboard k = Keyboard.current;
        if (k == null) return;
        if (k.fKey.wasPressedThisFrame)
        {
            feedback = !feedback;
            foreach (Turner r in rotors) r.changed();
            Show(feedback ? "중간 반응 켬: 맞는 석판마다 불·물" : "중간 반응 끔: 손잡이를 당겨야 앎(지금 방식)", UITone.Primary, 2f);
        }
        if (k.gKey.wasPressedThisFrame)
        {
            failToEntrance = !failToEntrance;
            Show(failToEntrance ? "실패 규칙: 입구로 돌아감(지금)" : "실패 규칙: 이 방 장치만 초기화(제안)", UITone.Primary, 2f);
        }
    }

    // ---------- C: presentation ----------

    private static readonly (string name, Color torch, Color ambient)[] Moods =
    {
        ("횃불 주황", new Color(1f, 0.6f, 0.3f), new Color(0.28f, 0.2f, 0.14f)),
        ("이끼 초록", new Color(0.55f, 1f, 0.45f), new Color(0.14f, 0.24f, 0.13f)),
        ("달빛 파랑", new Color(0.5f, 0.7f, 1f), new Color(0.12f, 0.16f, 0.28f)),
        ("금빛", new Color(1f, 0.85f, 0.4f), new Color(0.3f, 0.26f, 0.14f)),
    };
    private int mood;
    private bool entered;
    private float openAt = -1f;
    private Transform beam;
    private readonly List<Transform> dust = new List<Transform>();
    private readonly List<Transform> sand = new List<Transform>();

    private void BuildShow()
    {
        BuildDoor();
        Pic[] growth = { Pic.Seed, Pic.Sprout, Pic.Sapling, Pic.Bloom };
        for (int i = 0; i < 4; i++)
        {
            float x = -3.3f + 2.2f * i;
            Panel(new Vector3(x, 4.3f, WallZ), 1.0f, 1.0f);
            Icon(transform, growth[i], new Vector3(x, 4.3f, WallZ - 0.09f), 0.9f);
        }
        AddPad(new Vector3(0f, 0f, 7f), Gold, () =>
        {
            if (openAt >= 0f) return;
            openAt = Time.time;
            NaWaBaAudio.Play(NaWaBaSfx.DoorStone);
            Show("봉인 해제 연출", UITone.Success, 4f);
            Shot(new Vector3(0f, 2.4f, 6.5f), new Vector3(0f, 2f, 15.5f), 1.0f, 4.5f);
        });
        beam = Box("Light Beam", transform, new Vector3(0f, 2.8f, 15.6f), new Vector3(1.6f, 5.6f, 1.6f), new Color(1f, 0.92f, 0.6f)).transform;
        beam.localScale = new Vector3(0f, 5.6f, 0f);
        for (int i = 0; i < 40; i++)
        {
            Transform d = Prim(PrimitiveType.Sphere, "Dust", transform, Vector3.zero, Vector3.one * UnityEngine.Random.Range(0.03f, 0.07f), new Color(0.95f, 0.88f, 0.7f)).transform;
            d.gameObject.SetActive(false);
            dust.Add(d);
        }
        for (int i = 0; i < 5; i++)
        {
            Transform s = Box("Falling Sand", transform, Vector3.zero, new Vector3(0.06f, 1f, 0.06f), new Color(0.85f, 0.74f, 0.52f)).transform;
            s.gameObject.SetActive(false);
            sand.Add(s);
        }
        ApplyMood();
    }

    private void ApplyMood()
    {
        foreach (Light l in torchLights) l.color = Moods[mood].torch;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = Moods[mood].ambient;
    }

    private void TickShow(float dt)
    {
        Keyboard k = Keyboard.current;
        if (k != null && k.tKey.wasPressedThisFrame)
        {
            mood = (mood + 1) % Moods.Length;
            ApplyMood();
            Show("방 조명: " + Moods[mood].name, UITone.Primary, 1.5f);
        }
        bool replay = k != null && k.eKey.wasPressedThisFrame;
        if (actor != null && (replay || !entered && transform.InverseTransformPoint(actor.transform.position).z > 0.5f))
        {
            entered = true;
            // Entering: a look at the clue wall, then back to the player.
            Shot(new Vector3(0f, 2.6f, 5f), new Vector3(0f, 3.6f, WallZ), 1.1f, 1.8f);
            Show("단서 벽 비추기", UITone.Primary, 2f);
        }
        if (openAt < 0f) return;
        float t = Time.time - openAt;
        // Wall splits after a rumble, the beam grows, dust rises, sand falls from the ceiling.
        SlideDoor(Mathf.Clamp01((t - 0.6f) / 2.5f), true);
        float b = Mathf.Clamp01((t - 1.2f) / 1.2f);
        beam.localScale = new Vector3(1.6f * b, 5.6f, 1.6f * b);
        if (t > 1.2f && chest == null) RiseChest(new Vector3(0f, 0f, 15.6f));
        TickChest(dt);
        bool active = t < 7f;
        foreach (Transform d in dust)
        {
            if (!d.gameObject.activeSelf)
            {
                if (!active || UnityEngine.Random.value > dt * 6f) continue;
                d.localPosition = new Vector3(UnityEngine.Random.Range(-3f, 3f), UnityEngine.Random.Range(0.1f, 1.5f), UnityEngine.Random.Range(11.5f, 13.6f));
                d.gameObject.SetActive(true);
            }
            d.localPosition += new Vector3(Mathf.Sin(Time.time * 2f + d.GetInstanceID()) * 0.2f, 0.45f, 0f) * dt;
            if (d.localPosition.y > 4.5f) d.gameObject.SetActive(false);
        }
        for (int i = 0; i < sand.Count; i++)
        {
            Transform s = sand[i];
            bool on = t > 0.3f + i * 0.35f && t < 6f;
            if (on && !s.gameObject.activeSelf)
            {
                // A thin stream from a crack in the ceiling (y 5.5) to the floor.
                s.localPosition = new Vector3(-3.5f + 1.7f * i, 2.75f, 13.2f - (i % 2) * 0.8f);
                s.localScale = new Vector3(0.06f, 5.5f, 0.06f);
            }
            s.gameObject.SetActive(on);
        }
    }

    // ---------- D: finale room ----------

    private bool waterRight, statueRight, drumRight;
    private float finaleAt = -1f;
    private readonly Transform[] braziers = new Transform[3];
    private readonly Transform[] beams = new Transform[3];
    private readonly List<Transform> roots = new List<Transform>();
    private Transform floorStream;
    private readonly bool[] beamSounded = new bool[3];
    private static readonly Vector3 StreamFrom = new Vector3(-3.6f, 0.03f, 11.65f), StreamTo = new Vector3(-0.5f, 0.03f, 13.6f);
    private const int ChanI = 5, ChanL = 3;

    private void BuildFinale()
    {
        BuildDoor();
        Transform seal = Prim(PrimitiveType.Cylinder, "Door Seal", transform, new Vector3(0f, 1.7f, WallZ - 0.03f), new Vector3(0.7f, 0.03f, 0.7f), Gold).transform;
        seal.localRotation = Quaternion.Euler(90f, 0f, 0f);
        seal.SetParent(doorLeft, true);   // sinks with the door
        for (int i = 0; i < 4; i++)
        {
            float a = (i % 2 == 0 ? 1f : -1f) * (35f + i * 6f);
            Transform r = Prim(PrimitiveType.Cylinder, "Root", transform, new Vector3((i - 1.5f) * 0.55f, 1.5f + (i % 2) * 0.6f, WallZ - 0.32f),
                new Vector3(0.18f, 1.9f, 0.18f), Root).transform;
            r.localRotation = Quaternion.Euler(0f, 0f, a);
            roots.Add(r);
        }

        // 1 Water: spring on the left wall -> three channel pieces -> basin.
        Vector3[] cells = { new Vector3(-4.8f, 0f, 8.6f), new Vector3(-3.6f, 0f, 8.6f), new Vector3(-3.6f, 0f, 9.8f) };
        int[] masks = { ChanI, ChanL, ChanI };
        int[] want = { 1, 3, 0 };   // E-W, W-N, N-S
        int[] start = { 0, 1, 1 };
        Box("Spring", transform, new Vector3(-5.85f, 0.6f, 8.6f), new Vector3(0.3f, 1.2f, 0.9f), Stone);
        Box("Spring Mouth", transform, new Vector3(-5.68f, 0.35f, 8.6f), new Vector3(0.1f, 0.2f, 0.4f), WaterColor);
        Box("Basin", transform, new Vector3(-3.6f, 0.25f, 11.1f), new Vector3(1.2f, 0.5f, 1.0f), StoneDark, true);
        Transform basinWater = Box("Basin Water", transform, new Vector3(-3.6f, 0.47f, 11.1f), new Vector3(1.0f, 0.06f, 0.8f), WaterColor).transform;
        basinWater.gameObject.SetActive(false);
        var pieces = new List<Turner>();
        var waters = new List<GameObject[]>();
        for (int i = 0; i < 3; i++)
        {
            var pivot = new GameObject("Channel").transform;
            pivot.SetParent(transform, false);
            pivot.localPosition = cells[i];
            Box("Channel Slab", pivot, new Vector3(0f, 0.03f, 0f), new Vector3(1.1f, 0.06f, 1.1f), new Color(0.82f, 0.71f, 0.5f));
            var wet = new List<GameObject>();
            for (int side = 0; side < 4; side++)
            {
                if ((masks[i] & (1 << side)) == 0) continue;
                Quaternion q = Quaternion.Euler(0f, side * 90f, 0f);
                GameObject rim = Box("Channel Arm", pivot, q * new Vector3(0f, 0.12f, 0.3f), Vector3.one, Stone);
                rim.transform.localRotation = q;
                rim.transform.localScale = new Vector3(0.42f, 0.12f, 0.6f);
                GameObject w = Box("Channel Water", pivot, q * new Vector3(0f, 0.19f, 0.3f), Vector3.one, WaterColor);
                w.transform.localRotation = q;
                w.transform.localScale = new Vector3(0.26f, 0.03f, 0.62f);
                wet.Add(w);
            }
            Box("Channel Hub", pivot, new Vector3(0f, 0.12f, 0f), new Vector3(0.42f, 0.12f, 0.42f), Stone);
            wet.Add(Box("Hub Water", pivot, new Vector3(0f, 0.19f, 0f), new Vector3(0.28f, 0.03f, 0.28f), WaterColor));
            var turner = new Turner { pivot = pivot, turns = start[i], shown = start[i] };
            pieces.Add(turner);
            waters.Add(wet.ToArray());
            turners.Add(turner);
        }
        bool Opens(int i, int side) => (masks[i] & (1 << ((side - pieces[i].turns % 4 + 4) % 4))) != 0;
        Action flow = () =>
        {
            // W of piece 0 -> 0 E -> 1 W ... 1 N -> 2 S ... 2 N -> basin.
            bool w0 = Opens(0, 3);
            bool w1 = w0 && Opens(0, 1) && Opens(1, 3);
            bool w2 = w1 && Opens(1, 0) && Opens(2, 2);
            bool basin = w2 && Opens(2, 0);
            bool[] wet = { w0, w1, w2 };
            for (int i = 0; i < 3; i++) foreach (GameObject g in waters[i]) g.SetActive(wet[i]);
            basinWater.gameObject.SetActive(basin);
            if (basin && !waterRight) NaWaBaAudio.PlayAt(NaWaBaSfx.Discover, basinWater.position);
            waterRight = basin;
            LightBrazier(0, basin);
        };
        foreach (Turner p in pieces) p.changed = flow;

        braziers[0] = Brazier(new Vector3(-2.3f, 0f, 11.4f));
        braziers[1] = Brazier(new Vector3(1.75f, 0f, 9.3f));
        braziers[2] = Brazier(new Vector3(4.0f, 0f, 9.6f));
        flow();
        // 2 Shadow (right of the door) and 3 drum (far right).
        AddStatue(2.7f, 10.6f, 0, 2, 1, right => { statueRight = right; LightBrazier(1, right); });
        AddDrum(4.95f, 11.2f, Pic.Bird, Pic.Sun, 1, right => { drumRight = right; LightBrazier(2, right); });

        floorStream = Box("Floor Stream", transform, StreamFrom, new Vector3(0.3f, 0.04f, 0.05f), WaterColor).transform;
        floorStream.localRotation = Quaternion.LookRotation(StreamTo - StreamFrom);
        floorStream.gameObject.SetActive(false);
        for (int i = 0; i < 3; i++)
        {
            beams[i] = Box("Seal Beam", transform, Vector3.zero, Vector3.one, new Color(1f, 0.9f, 0.5f)).transform;
            beams[i].gameObject.SetActive(false);
        }
    }

    private Transform Brazier(Vector3 at)
    {
        Box("Brazier Bowl", transform, at + Vector3.up * 0.45f, new Vector3(0.5f, 0.9f, 0.5f), StoneDark, true);
        Transform fire = Prim(PrimitiveType.Sphere, "Brazier Fire", transform, at + Vector3.up * 1.05f, Vector3.one * 0.38f, Unlit).transform;
        Light l = PointLight(at + Vector3.up * 1.3f, Flame, 5f, 0f);
        l.transform.SetParent(fire, true);
        return fire;
    }

    private void LightBrazier(int i, bool on)
    {
        Transform fire = braziers[i];
        if (fire == null) return;
        Paint(fire, on ? Flame : Unlit);
        fire.GetComponentInChildren<Light>().intensity = on ? 2.2f : 0f;
    }

    private void TickFinale(float dt)
    {
        if (finaleAt < 0f && waterRight && statueRight && drumRight)
        {
            finaleAt = Time.time;
            foreach (Turner turner in turners) turner.locked = true;
            Show("세 장치가 모두 켜졌다!", UITone.Accent, 2.5f);
            NaWaBaAudio.Play(NaWaBaSfx.Correct);
            Shot(new Vector3(0.5f, 3.2f, 5.5f), new Vector3(0f, 1.8f, WallZ), 1.0f, 6.5f);
        }
        if (finaleAt < 0f) return;
        float t = Time.time - finaleAt;
        // Beams from the three fires to the seal, roots pull back, the water reaches the door,
        // the door sinks and the treasure shines behind it.
        Vector3 sealAt = new Vector3(0f, 1.7f, WallZ - 0.3f);
        for (int i = 0; i < 3; i++)
        {
            float g = Mathf.Clamp01((t - 0.8f - i * 0.4f) / 0.6f);
            beams[i].gameObject.SetActive(g > 0f && t < 6.5f);
            Vector3 from = braziers[i].localPosition, to = Vector3.Lerp(from, sealAt, g);
            beams[i].localPosition = (from + to) * 0.5f;
            beams[i].localRotation = Quaternion.LookRotation((to - from).sqrMagnitude > 0.001f ? to - from : Vector3.forward);
            beams[i].localScale = new Vector3(0.09f, 0.09f, (to - from).magnitude);
            if (g > 0f && !beamSounded[i]) { beamSounded[i] = true; NaWaBaAudio.Play(NaWaBaSfx.Tone); }
        }
        float r = Mathf.Clamp01((t - 2.2f) / 1.4f);
        foreach (Transform root in roots) root.localScale = new Vector3(0.18f * (1f - r), 1.9f * (1f - r * 0.6f), 0.18f * (1f - r));
        float s = Mathf.Clamp01((t - 2.6f) / 1.2f);
        floorStream.gameObject.SetActive(s > 0f);
        Vector3 end = Vector3.Lerp(StreamFrom, StreamTo, s);
        floorStream.localScale = new Vector3(0.3f, 0.04f, Mathf.Max(0.05f, (end - StreamFrom).magnitude));
        floorStream.localPosition = (StreamFrom + end) * 0.5f;
        if (t >= 3.6f && !doorOpen)
        {
            doorOpen = true;
            OpenDoor(false);
            NaWaBaAudio.Play(NaWaBaSfx.DoorStone);
        }
        if (t > 4.4f && chest == null)
        {
            RiseChest(new Vector3(0f, 0f, 15.6f));
            Show("보물방이 열렸다!", UITone.Success, 4f);
            NaWaBaAudio.Play(NaWaBaSfx.Treasure);
        }
        TickChest(dt);
    }

    // ---------- door, chest, camera ----------

    private Transform doorLeft, doorRight;
    private float doorOpenAt = -1f;
    private bool doorSplits;

    private void BuildDoor()
    {
        doorLeft = Box("Door Left", transform, new Vector3(-DoorHalf * 0.5f, DoorHeight * 0.5f, WallZ + 0.25f), new Vector3(DoorHalf, DoorHeight, 0.5f), new Color(0.8f, 0.7f, 0.5f), true).transform;
        doorRight = Box("Door Right", transform, new Vector3(DoorHalf * 0.5f, DoorHeight * 0.5f, WallZ + 0.25f), new Vector3(DoorHalf, DoorHeight, 0.5f), new Color(0.8f, 0.7f, 0.5f), true).transform;
        Box("Door Seam", doorLeft, new Vector3(0.49f, 0f, -0.52f), new Vector3(0.02f, 0.96f, 0.02f), StoneDark);
    }

    private void OpenDoor(bool split)
    {
        doorSplits = split;
        doorOpenAt = Time.time;
    }

    private void SlideDoor(float k, bool split)
    {
        if (doorLeft == null) return;
        float e = k * k * (3f - 2f * k);
        if (split)
        {
            doorLeft.localPosition = new Vector3(-DoorHalf * 0.5f - DoorHalf * e, DoorHeight * 0.5f, WallZ + 0.25f);
            doorRight.localPosition = new Vector3(DoorHalf * 0.5f + DoorHalf * e, DoorHeight * 0.5f, WallZ + 0.25f);
        }
        else
        {
            float y = DoorHeight * 0.5f - (DoorHeight + 0.05f) * e;
            doorLeft.localPosition = new Vector3(-DoorHalf * 0.5f, y, WallZ + 0.25f);
            doorRight.localPosition = new Vector3(DoorHalf * 0.5f, y, WallZ + 0.25f);
        }
    }

    private Transform chest;
    private Light chestLight;
    private float chestRise;
    private Vector3 chestAt;

    private void RiseChest(Vector3 at)
    {
        chestAt = at;
        chest = new GameObject("Treasure").transform;
        chest.SetParent(transform, false);
        Box("Chest", chest, new Vector3(0f, 0.3f, 0f), new Vector3(1.0f, 0.6f, 0.65f), new Color(0.55f, 0.33f, 0.15f));
        Box("Chest Lid", chest, new Vector3(0f, 0.68f, 0f), new Vector3(1.04f, 0.18f, 0.69f), new Color(0.6f, 0.37f, 0.17f));
        Box("Chest Band", chest, new Vector3(0f, 0.4f, -0.34f), new Vector3(0.18f, 0.5f, 0.02f), Gold);
        for (int i = 0; i < 6; i++)
            Prim(PrimitiveType.Cylinder, "Coin", chest, new Vector3(UnityEngine.Random.Range(-0.35f, 0.35f), 0.8f + i * 0.02f, UnityEngine.Random.Range(-0.2f, 0.2f)),
                new Vector3(0.16f, 0.01f, 0.16f), Gold);
        chestLight = PointLight(at + Vector3.up * 1.6f, new Color(1f, 0.85f, 0.45f), 7f, 0f);
        chestRise = 0f;
        chest.localPosition = at + Vector3.down * 0.9f;
    }

    private void TickChest(float dt)
    {
        if (doorOpenAt >= 0f) SlideDoor(Mathf.Clamp01((Time.time - doorOpenAt) / 2.2f), doorSplits);
        if (chest == null) return;
        chestRise = Mathf.Min(1f, chestRise + dt / 1.6f);
        float e = chestRise * chestRise * (3f - 2f * chestRise);
        chest.localPosition = chestAt + Vector3.down * (0.9f * (1f - e));
        chest.localRotation = Quaternion.Euler(0f, 180f + Mathf.Sin(Time.time * 1.3f) * 4f, 0f);
        chestLight.intensity = 2.4f * e + Mathf.Sin(Time.time * 6f) * 0.15f * e;
    }

    private void Shot(Vector3 eye, Vector3 at, float glide, float hold)
    {
        StageOutroShot shot = StageOutroShot.For(follow);
        if (shot == null) return;
        shot.Play(transform.TransformPoint(eye), transform.TransformPoint(at), glide, hold, follow, true, true, null);
    }

    // ---------- shared play ----------

    private void AddPad(Vector3 at, Color color, Action pressed)
    {
        Box("Pad Base", transform, at + Vector3.up * 0.03f, new Vector3(1.2f, 0.06f, 1.2f), StoneDark);
        Transform cap = Box("Pad Cap", transform, at + Vector3.up * 0.1f, new Vector3(0.9f, 0.1f, 0.9f), color).transform;
        pads.Add(new Pad { at = at, cap = cap, pressed = pressed });
    }

    private void AddLever(Vector3 at, Action pulled)
    {
        Box("Lever Base", transform, at + Vector3.up * 0.25f, new Vector3(0.7f, 0.5f, 0.5f), StoneDark, true);
        var pivot = new GameObject("Lever").transform;
        pivot.SetParent(transform, false);
        pivot.localPosition = at + Vector3.up * 0.5f;
        Box("Lever Arm", pivot, new Vector3(0f, 0.55f, 0f), new Vector3(0.12f, 1.1f, 0.12f), new Color(0.45f, 0.3f, 0.16f));
        Prim(PrimitiveType.Sphere, "Lever Knob", pivot, new Vector3(0f, 1.15f, 0f), Vector3.one * 0.24f, Gold);
        turners.Add(new Turner { pivot = pivot, lever = true, pulled = pulled });
    }

    private void Update()
    {
        Keyboard k = Keyboard.current;
        if (k != null && k.rKey.wasPressedThisFrame) { SwitchTo((int)mode); return; }
        if (k != null)
        {
            int pick = k.digit1Key.wasPressedThisFrame ? 0 : k.digit2Key.wasPressedThisFrame ? 1 :
                k.digit3Key.wasPressedThisFrame ? 2 : k.digit4Key.wasPressedThisFrame ? 3 :
                k.digit5Key.wasPressedThisFrame ? 4 : -1;
            if (pick >= 0 && pick != (int)mode) { SwitchTo(pick); return; }
        }
        float dt = Time.deltaTime;

        foreach (Turner t in turners)
        {
            if (t.lever)
            {
                t.pull = Mathf.MoveTowards(t.pull, 0f, dt * 1.5f);
                t.pivot.localRotation = Quaternion.Euler(-55f * Mathf.Sin(Mathf.Clamp01(t.pull) * Mathf.PI), 0f, 0f);
                continue;
            }
            float target = t.turns;
            while (target < t.shown - 0.01f) target += 4f;
            t.shown = Mathf.MoveTowards(t.shown, target, dt / 0.2f);
            if (t.shown >= 4f && target >= 4f) { t.shown -= 4f; }
            t.pivot.localRotation = Quaternion.Euler(0f, t.shown * 90f, 0f);
        }

        if (actor != null && actor.LandedAt > lastLanding)
        {
            lastLanding = actor.LandedAt;
            Vector3 land = transform.InverseTransformPoint(actor.LandingPosition);
            foreach (Pad p in pads)
            {
                Vector3 d = land - p.at;
                if (Mathf.Abs(d.x) < 0.6f && Mathf.Abs(d.z) < 0.6f && Mathf.Abs(d.y) < 0.6f)
                {
                    p.down = 1f;
                    NaWaBaAudio.PlayAt(NaWaBaSfx.Button, p.cap.position);
                    p.pressed();
                }
            }
        }
        foreach (Pad p in pads)
        {
            p.down = Mathf.MoveTowards(p.down, 0f, dt * 2.5f);
            p.cap.localPosition = p.at + Vector3.up * (0.1f - 0.07f * Mathf.Clamp01(p.down * 2f));
        }

        switch (mode)
        {
            case VaultProtoMode.Hands: TickHands(dt); break;
            case VaultProtoMode.Feedback: TickFeedback(); TickChest(dt); break;
            case VaultProtoMode.Show: TickShow(dt); break;
            case VaultProtoMode.Finale: TickFinale(dt); break;
            case VaultProtoMode.SeedRelay: TickSeedRelay(dt); TickChest(dt); break;
        }

        if (mode == VaultProtoMode.SeedRelay)
        {
            marker.gameObject.SetActive(gardenFocus >= 0);
            if (gardenFocus >= 0)
                marker.localPosition = GardenSites[gardenFocus] + Vector3.up * (2.4f + 0.08f * Mathf.Sin(Time.time * 4));
            return;
        }
        Turner aim = Nearest();
        marker.gameObject.SetActive(aim != null);
        if (aim != null)
        {
            marker.localPosition = aim.pivot.localPosition + Vector3.up * (1.9f + Mathf.Sin(Time.time * 5f) * 0.1f);
            marker.localRotation = Quaternion.Euler(45f, Time.time * 120f, 45f);
        }
    }

    private Turner Nearest()
    {
        if (actor == null) return null;
        Vector3 feet = transform.InverseTransformPoint(actor.transform.position);
        Turner best = null;
        float bestSq = 1.8f * 1.8f;
        foreach (Turner t in turners)
        {
            if (t.locked) continue;
            Vector3 d = t.pivot.localPosition - feet;
            if (d.y < -1.3f || d.y > 1.6f) continue;
            float sq = d.x * d.x + d.z * d.z;
            if (sq < bestSq) { bestSq = sq; best = t; }
        }
        return best;
    }

    private void OnJump()
    {
        Turner t = Nearest();
        if (t == null) return;
        if (t.lever)
        {
            t.pull = 1f;
            NaWaBaAudio.PlayAt(NaWaBaSfx.Lever, t.pivot.position);
            t.pulled?.Invoke();
            return;
        }
        t.turns = (t.turns + 1) % 4;
        NaWaBaAudio.PlayAt(NaWaBaSfx.Rotate, t.pivot.position);
        t.changed?.Invoke();
    }

    private static readonly string[] Scenes =
    {
        "Assets/Scenes/Prototype/Proto_Vault_A_Hands.unity",
        "Assets/Scenes/Prototype/Proto_Vault_B_Feedback.unity",
        "Assets/Scenes/Prototype/Proto_Vault_C_Show.unity",
        "Assets/Scenes/Prototype/Proto_Vault_D_Finale.unity",
        "Assets/Scenes/Prototype/Proto_Vault_E_SeedRelay.unity",
    };

    private static void SwitchTo(int index)
    {
#if UNITY_EDITOR
        UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(Scenes[index],
            new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
#endif
    }

    // ---------- HUD ----------

    private void Show(string text, UITone tone, float seconds)
    {
        banner = text;
        bannerTone = tone;
        bannerUntil = Time.time + seconds;
    }

    private void OnGUI()
    {
        NaWaBaGUI.Begin();
        string extra = mode == VaultProtoMode.Feedback
            ? $"\n중간 반응 {(feedback ? "켬" : "끔")} (F)  ·  실패 규칙 {(failToEntrance ? "입구로" : "이 방만")} (G)"
            : mode == VaultProtoMode.Show ? $"\n조명 {Moods[mood].name} (T)  ·  단서 벽 다시 비추기 (E)" : "";
        string roomTitle = mode == VaultProtoMode.SeedRelay ? "숲 보물방 · 달빛 온실" : title;
        NaWaBaGUI.Status($"{roomTitle}{extra}\n1 조작  2 반응  3 연출  4 마지막 방  5 달빛 온실   ·   R 처음부터");
        string hint = mode switch
        {
            VaultProtoMode.Hands => "석판으로 걸어 들어가기: 밀기  ·  조각상·북 옆에서 점프: 돌리기",
            VaultProtoMode.Feedback => "버튼에 점프 착지: 석판 돌리기  ·  손잡이 옆에서 점프: 확정",
            VaultProtoMode.Show => "방에 들어가기: 단서 벽 비춤  ·  가운데 금색 버튼에 점프 착지: 열림 연출",
            VaultProtoMode.SeedRelay => GardenHint(),
            _ => "수로 조각·조각상·북 옆에서 점프: 돌리기",
        };
        NaWaBaGUI.Hint(hint);
        if (Time.time < bannerUntil) NaWaBaGUI.Banner(banner, bannerTone, NaWaBaGUI.H * 0.3f);
    }

    // ---------- pictures ----------

    private Transform Panel(Vector3 at, float w, float h) =>
        Box("Clue Panel", transform, at + new Vector3(0f, 0f, -0.03f), new Vector3(w, h, 0.06f), new Color(0.66f, 0.6f, 0.5f)).transform;

    // A picture built from primitives in a unit square, facing -Z (toward the room).
    private static Transform Icon(Transform parent, Pic pic, Vector3 at, float size)
    {
        var root = new GameObject($"Icon {pic}").transform;
        root.SetParent(parent, false);
        root.localPosition = at;
        root.localScale = Vector3.one * size;
        Color soil = new Color(0.33f, 0.22f, 0.13f), bark = new Color(0.45f, 0.3f, 0.15f), green = new Color(0.3f, 0.68f, 0.25f);
        Color pink = new Color(0.95f, 0.5f, 0.72f), yellow = new Color(1f, 0.8f, 0.2f), blue = new Color(0.3f, 0.6f, 0.95f);
        const float d = 0.06f;
        // z < 0 = nearer the viewer; overlapping parts get different z (no flicker).
        void B(Vector2 c, Vector2 s, Color col, float rot = 0f, float z = 0f) =>
            Box("Part", root, new Vector3(c.x, c.y, z), new Vector3(s.x, s.y, d), col).transform.localRotation = Quaternion.Euler(0f, 0f, rot);
        void S(Vector2 c, Vector2 s, Color col, float z = 0f) =>
            Prim(PrimitiveType.Sphere, "Part", root, new Vector3(c.x, c.y, z), new Vector3(s.x, s.y, d * 1.5f), col);
        switch (pic)
        {
            case Pic.Seed:
                B(new Vector2(0f, -0.36f), new Vector2(0.8f, 0.12f), soil);
                S(new Vector2(0f, -0.2f), new Vector2(0.24f, 0.17f), new Color(0.55f, 0.38f, 0.18f), -0.01f);
                break;
            case Pic.Sprout:
                B(new Vector2(0f, -0.36f), new Vector2(0.8f, 0.12f), soil);
                B(new Vector2(0f, -0.12f), new Vector2(0.05f, 0.38f), green, 0f, -0.015f);
                S(new Vector2(-0.11f, 0.06f), new Vector2(0.22f, 0.1f), green, -0.01f);
                S(new Vector2(0.11f, 0.1f), new Vector2(0.22f, 0.1f), green, -0.01f);
                break;
            case Pic.Sapling:
                B(new Vector2(0f, -0.36f), new Vector2(0.8f, 0.12f), soil);
                B(new Vector2(0f, -0.12f), new Vector2(0.09f, 0.42f), bark, 0f, -0.015f);
                S(new Vector2(0f, 0.16f), new Vector2(0.42f, 0.36f), green, -0.01f);
                break;
            case Pic.Bloom:
                B(new Vector2(0f, -0.36f), new Vector2(0.8f, 0.12f), soil);
                B(new Vector2(0f, -0.12f), new Vector2(0.1f, 0.42f), bark, 0f, -0.015f);
                S(new Vector2(0f, 0.16f), new Vector2(0.62f, 0.5f), green, -0.01f);
                foreach (Vector2 p in new[] { new Vector2(-0.18f, 0.22f), new Vector2(0.16f, 0.28f), new Vector2(0.02f, 0.06f), new Vector2(0.2f, 0.06f) })
                    S(p, new Vector2(0.13f, 0.13f), pink, -0.04f);
                break;
            case Pic.Sun:
                Prim(PrimitiveType.Cylinder, "Part", root, Vector3.zero, new Vector3(0.44f, d * 0.5f, 0.44f), yellow).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                for (int i = 0; i < 8; i++)
                {
                    float a = i * 45f * Mathf.Deg2Rad;
                    B(new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * 0.34f, new Vector2(0.06f, 0.15f), yellow, -i * 45f);
                }
                break;
            case Pic.Wave:
                for (int row = 0; row < 3; row++)
                    for (int i = 0; i < 4; i++)
                        B(new Vector2(-0.3f + i * 0.2f, 0.2f - row * 0.2f), new Vector2(0.22f, 0.06f), blue, i % 2 == 0 ? 25f : -25f, i % 2 * -0.015f);
                break;
            case Pic.Leaf:
                S(Vector2.zero, new Vector2(0.32f, 0.62f), green);
                B(Vector2.zero, new Vector2(0.03f, 0.55f), new Color(0.2f, 0.45f, 0.15f), 0f, -0.035f);
                root.localRotation = Quaternion.Euler(0f, 0f, -30f);
                break;
            case Pic.Bird:
                S(new Vector2(-0.05f, -0.05f), new Vector2(0.45f, 0.26f), new Color(0.85f, 0.32f, 0.25f));
                S(new Vector2(0.2f, 0.08f), new Vector2(0.2f, 0.2f), new Color(0.85f, 0.32f, 0.25f), -0.01f);
                B(new Vector2(0.33f, 0.08f), new Vector2(0.1f, 0.05f), yellow, 0f, -0.02f);
                B(new Vector2(-0.08f, 0.08f), new Vector2(0.3f, 0.08f), new Color(0.65f, 0.2f, 0.16f), 25f, -0.03f);
                break;
            case Pic.Snake:
                for (int i = 0; i < 5; i++)
                    S(new Vector2(-0.32f + i * 0.15f, Mathf.Sin(i * 1.4f) * 0.12f), new Vector2(0.16f, 0.16f), new Color(0.5f, 0.75f, 0.2f));
                S(new Vector2(0.36f, 0.1f), new Vector2(0.18f, 0.14f), new Color(0.4f, 0.62f, 0.15f), -0.01f);
                break;
            case Pic.Moon:
                Prim(PrimitiveType.Cylinder, "Part", root, Vector3.zero, new Vector3(0.5f, d * 0.5f, 0.5f), new Color(0.9f, 0.9f, 0.78f)).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                Prim(PrimitiveType.Cylinder, "Part", root, new Vector3(0.14f, 0.06f, -0.02f), new Vector3(0.42f, d * 0.5f, 0.42f), new Color(0.3f, 0.28f, 0.26f)).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                break;
        }
        return root;
    }

    // ---------- helpers ----------

    private static GameObject Box(string name, Transform parent, Vector3 local, Vector3 scale, Color color, bool solid = false)
    {
        GameObject go = Prim(PrimitiveType.Cube, name, parent, local, scale, color, solid);
        if (solid) go.layer = 6;   // Ground
        return go;
    }

    private static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 local, Vector3 scale, Color color, bool keepCollider = false)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        Collider c = go.GetComponent<Collider>();
        if (c != null && !keepCollider) Destroy(c);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = local;
        go.transform.localScale = scale;
        RuntimeMaterials.Paint(go.GetComponent<Renderer>(), color);
        return go;
    }

    private static void Paint(Transform t, Color color) => RuntimeMaterials.Paint(t.GetComponent<Renderer>(), color);

    private Light PointLight(Vector3 local, Color color, float range, float intensity)
    {
        var go = new GameObject("Light");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = local;
        Light l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = color;
        l.range = range;
        l.intensity = intensity;
        l.shadows = LightShadows.None;
        return l;
    }
}
