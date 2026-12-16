using UnityEngine;
using UnityEngine.InputSystem;

public partial class VaultProtoRoom
{
    private const int SeedNiche = 5, FirstBed = 6, ChestSite = 9;
    private const int BalanceTarget = 5;
    private static readonly Vector3[] GardenSites =
    {
        new Vector3(-3, 0, 2), new Vector3(-0.7f, 0, 2), new Vector3(1.6f, 0, 2),
        new Vector3(0.4f, 0, 6), new Vector3(2, 0, 6), new Vector3(-3.7f, 0, 8),
        new Vector3(-3.4f, 0, 11.4f), new Vector3(0, 0, 11.4f), new Vector3(3.4f, 0, 11.4f),
        new Vector3(0, 0, WallZ + 2.3f)
    };
    private static readonly (Pic sky, Pic ground)[] GardenBeds =
        { (Pic.Moon, Pic.Leaf), (Pic.Sun, Pic.Wave), (Pic.Moon, Pic.Wave) };

    // The last two sockets sit one and two arm lengths from the fulcrum.
    private readonly int[] weights = { 1, 2, 3, 0, 0 };
    private readonly Transform[] stones = new Transform[4];
    private readonly Transform[] sockets = new Transform[5];
    private Transform scaleArm, nicheCover, gardenSeed, blossom;
    private int heldWeight, gardenFocus = -1;
    private bool balanced, carryingSeed, gardenOpen, treasureTaken;

    private Transform GardenNode(string label, Transform parent, Vector3 position)
    {
        var node = new GameObject(label).transform;
        node.SetParent(parent, false);
        node.localPosition = position;
        return node;
    }

    private Transform GardenWeight(int value)
    {
        var stone = GardenNode("Weight " + value, transform, Vector3.zero);
        Box("Carved weight", stone, Vector3.up * 0.28f, new Vector3(0.94f, 0.56f, 0.64f), StoneDark);
        for (int i = 0; i < value; i++)
            Prim(PrimitiveType.Sphere, "Brass stud", stone,
                new Vector3((i - (value - 1) * 0.5f) * 0.17f, 0.3f, -0.33f),
                new Vector3(0.12f, 0.12f, 0.05f), Gold);
        return stone;
    }

    private void BuildSeedRelay()
    {
        BuildDoor();
        for (int i = 0; i < 3; i++)
        {
            sockets[i] = GardenNode("Weight stand", transform, GardenSites[i] + Vector3.up * 0.57f);
            Box("Pedestal", transform, GardenSites[i] + Vector3.up * 0.28f, new Vector3(1.15f, 0.56f, 1), Stone, true);
            stones[i + 1] = GardenWeight(i + 1);
        }
        var axle = new Vector3(-1.2f, 1.24f, 6);
        Box("Fulcrum", transform, new Vector3(axle.x, 0.58f, axle.z), new Vector3(0.5f, 1.16f, 0.7f), StoneDark, true);
        scaleArm = GardenNode("Balance arm", transform, axle);
        Box("Balance beam", scaleArm, Vector3.zero, new Vector3(6.1f, 0.18f, 0.34f), Root)
            .transform.localPosition = Vector3.right * 0.8f;
        for (int i = 3; i < 5; i++)
        {
            sockets[i] = GardenNode("Weighing pan", scaleArm, new Vector3(GardenSites[i].x - axle.x, 0.14f, 0));
            Box("Brass pan", sockets[i], Vector3.zero, new Vector3(1.2f, 0.12f, 0.94f), Gold);
        }
        var fixedWeight = GardenWeight(BalanceTarget);
        fixedWeight.SetParent(scaleArm, false);
        fixedWeight.localPosition = new Vector3(-1.6f, 0.1f, 0);
        for (int i = -1; i <= 2; i++)
            Box("Arm graduation", scaleArm, new Vector3(i * 1.6f, 0, -0.19f), new Vector3(0.1f, 0.17f, 0.04f), Gold);

        Vector3 niche = GardenSites[SeedNiche];
        Box("Seed cabinet", transform, niche + Vector3.up * 0.48f, new Vector3(2, 0.96f, 1), Stone, true);
        Panel(niche + new Vector3(0, 1.62f, 0.32f), 1.96f, 1.36f);
        Icon(transform, Pic.Moon, niche + new Vector3(-0.45f, 1.87f, 0.2f), 0.9f);
        Icon(transform, Pic.Bird, niche + new Vector3(0.45f, 1.58f, 0.2f), 0.9f);
        gardenSeed = Prim(PrimitiveType.Sphere, "Amber seed", transform, niche + Vector3.up * 1.19f,
            new Vector3(0.35f, 0.46f, 0.32f), Gold).transform;
        nicheCover = Box("Stone shutter", transform, niche + new Vector3(0, 1.65f, -0.38f),
            new Vector3(2.02f, 1.4f, 0.16f), StoneDark).transform;
        gardenSeed.gameObject.SetActive(false);

        // The field guide links the animal on the cabinet to its habitat.
        Vector3 relief = new Vector3(4, 1.35f, 8.5f);
        Box("Naturalist's stele", transform, relief, new Vector3(2.4f, 2.7f, 0.35f), Stone, true);
        for (int i = 0; i < 2; i++)
        {
            Vector3 column = relief + new Vector3(i - 0.5f, 0, -0.23f);
            Icon(transform, i == 0 ? Pic.Snake : Pic.Bird, column + Vector3.up * 0.46f, 1.1f);
            Icon(transform, i == 0 ? Pic.Leaf : Pic.Wave, column - Vector3.up * 0.45f, 1.1f);
        }
        for (int i = 0; i < GardenBeds.Length; i++)
        {
            Vector3 bed = GardenSites[FirstBed + i];
            Prim(PrimitiveType.Cylinder, "Planter", transform, bed + Vector3.up * 0.32f, new Vector3(1.66f, 0.32f, 1.66f), Stone, true).layer = 6;
            Prim(PrimitiveType.Cylinder, "Soil", transform, bed + Vector3.up * 0.64f, new Vector3(1.45f, 0.03f, 1.45f), Root);
            Panel(bed + new Vector3(0, 1.45f, 0.7f), 1.7f, 1.3f);
            Icon(transform, GardenBeds[i].sky, bed + new Vector3(-0.37f, 1.68f, 0.58f), 0.9f);
            Icon(transform, GardenBeds[i].ground, bed + new Vector3(0.37f, 1.36f, 0.58f), 0.9f);
        }
        PlaceGardenWeights();
    }

    private void PlaceGardenWeights()
    {
        for (int i = 0; i < weights.Length; i++)
        {
            if (weights[i] == 0) continue;
            Transform stone = stones[weights[i]];
            stone.SetParent(sockets[i], false);
            stone.localPosition = Vector3.up * 0.06f;
            stone.localRotation = Quaternion.identity;
        }
    }

    private int GardenTorque => weights[3] + 2 * weights[4];

    private int NearestGardenSite()
    {
        if (actor == null) return -1;
        Vector3 feet = transform.InverseTransformPoint(actor.transform.position);
        int nearest = -1;
        float distance = 1.65f;
        for (int i = 0; i < GardenSites.Length; i++)
        {
            if (i < SeedNiche && (balanced || (weights[i] == 0 && heldWeight == 0))) continue;
            if (i == SeedNiche && (!balanced || carryingSeed || gardenOpen)) continue;
            if (i >= FirstBed && i < ChestSite && !carryingSeed) continue;
            if (i == ChestSite && (!gardenOpen || treasureTaken)) continue;
            float d = Vector3.Distance(feet, GardenSites[i]);
            if (d < distance) { distance = d; nearest = i; }
        }
        return nearest;
    }

    private string GardenHint()
    {
        if (gardenFocus < 0) return treasureTaken ? "R: 다시 시작" : "WASD: 이동";
        if (gardenFocus < SeedNiche)
        {
            if (heldWeight == 0) return "E: 돌추 들기";
            return weights[gardenFocus] == 0 ? "E: 돌추 놓기" : "E: 돌추 맞바꾸기";
        }
        if (gardenFocus == SeedNiche) return "E: 호박빛 씨앗 꺼내기";
        return gardenFocus == ChestSite ? "E: 보물 회수" : "E: 씨앗 심기";
    }

    private void UseGardenSite(int site)
    {
        if (site < 0) return;
        if (site < SeedNiche)
        {
            (heldWeight, weights[site]) = (weights[site], heldWeight);
            PlaceGardenWeights();
            if (heldWeight != 0) stones[heldWeight].SetParent(transform, true);
            NaWaBaAudio.PlayAt(NaWaBaSfx.Lever, actor.transform.position);
            if (GardenTorque == BalanceTarget)
            {
                balanced = true;
                if (heldWeight != 0)
                {
                    weights[System.Array.IndexOf(weights, 0)] = heldWeight;
                    heldWeight = 0;
                    PlaceGardenWeights();
                }
                gardenSeed.gameObject.SetActive(true);
                NaWaBaAudio.PlayAt(NaWaBaSfx.Checkpoint, nicheCover.position);
                Show("저울이 수평에 멈추자 돌함이 열렸다", UITone.Success, 2.4f);
            }
            return;
        }
        if (site == SeedNiche) { carryingSeed = true; return; }
        if (site == ChestSite)
        {
            treasureTaken = true;
            chest.gameObject.SetActive(false);
            chestLight.enabled = false;
            NaWaBaAudio.PlayAt(NaWaBaSfx.Treasure, actor.transform.position);
            Show("숲의 보물을 회수했다", UITone.Success, 4f);
            return;
        }
        var bed = GardenBeds[site - FirstBed];
        if (bed.sky != Pic.Moon || bed.ground != Pic.Wave)
        {
            Show("씨앗의 껍질이 굳게 닫혀 있다", UITone.Neutral, 1.6f);
            return;
        }
        carryingSeed = false;
        gardenOpen = true;
        gardenSeed.gameObject.SetActive(false);
        blossom = Icon(transform, Pic.Bloom, GardenSites[site] + Vector3.up * 1.63f, 2.2f);
        blossom.localScale = Vector3.zero;
        OpenDoor(true);
        RiseChest(GardenSites[ChestSite]);
        NaWaBaAudio.PlayAt(NaWaBaSfx.Checkpoint, blossom.position);
    }

    private void TickSeedRelay(float dt)
    {
        if (actor == null || dt <= 0) return;
        float angle = Mathf.Clamp((BalanceTarget - GardenTorque) * 3, -15, 15);
        scaleArm.localRotation = Quaternion.RotateTowards(scaleArm.localRotation, Quaternion.Euler(0, 0, angle), dt * 42);
        if (balanced)
            nicheCover.localPosition = Vector3.MoveTowards(nicheCover.localPosition,
                GardenSites[SeedNiche] + new Vector3(0, 0.22f, -0.38f), dt * 1.6f);
        gardenFocus = NearestGardenSite();
        if (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
        {
            UseGardenSite(gardenFocus);
            gardenFocus = NearestGardenSite();
        }
        Vector3 hand = actor.transform.position + actor.transform.forward * 0.63f + Vector3.up * 0.96f;
        if (heldWeight != 0) stones[heldWeight].SetPositionAndRotation(hand, actor.transform.rotation);
        if (carryingSeed) gardenSeed.position = hand;
        if (blossom != null) blossom.localScale = Vector3.MoveTowards(blossom.localScale, Vector3.one * 2.2f, dt * 3);
    }
}
