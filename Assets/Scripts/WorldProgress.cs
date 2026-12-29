using UnityEngine;

// Which regions of the world map are open. Saved on this PC (PlayerPrefs) so it survives
// restarts; not tied to the difficulty. Region 0 is always open. Other islands open on approach, in any order.
public static class WorldProgress
{
    private const string ClearedKey = "NaWaBa.RegionsCleared";

    // Number of regions cleared in order (0 = none).
    public static int ClearedCount => Mathf.Max(0, PlayerPrefs.GetInt(ClearedKey, 0));

    private const string TreasuresKey = "NaWaBa.Treasures";
    public static int TreasureMask => PlayerPrefs.GetInt(TreasuresKey, (1 << Mathf.Min(ClearedCount, 5)) - 1) & 31;

    // Grade of each island's relic, two bits per island: 0 none, 1 easy, 2 normal, 3 hard. A harder
    // clear upgrades it, an easier one never lowers it. Treasures from before the grades count as easy.
    private const string RelicsKey = "NaWaBa.RelicTiers";
    public static int TierIn(int relics, int region) => region >= 0 && region < 5 ? (relics >> (region * 2)) & 3 : 0;
    public static int Relics
    {
        get
        {
            int relics = PlayerPrefs.GetInt(RelicsKey, 0) & 1023, mask = TreasureMask;
            for (int i = 0; i < 5; i++)
                if ((mask & (1 << i)) != 0 && TierIn(relics, i) == 0) relics |= 1 << (i * 2);
            return relics;
        }
    }

    // The last clear: its island and what the ship carried before it.
    public static int RelicRegion { get; private set; } = -1;
    public static int RelicsBefore { get; private set; }

    public static bool IsCleared(int region) => region >= 0 && region < 5 && (TreasureMask & (1 << region)) != 0;
    public const string FogKey = "NaWaBa.SeaFog.v3";
    private const string PortsKey = "NaWaBa.Ports.v2";
    // Start a fresh sky chart without discarding trophies or personal bests.
    private const string VoyageClearKey = "NaWaBa.VoyageClears.v2";
    public static int VoyageClears => PlayerPrefs.GetInt(VoyageClearKey, 0) & 31;
    public static int Ports => (PlayerPrefs.GetInt(PortsKey, 1) | 1) & 31;
    public static bool IsUnlocked(int region) => region >= 0 && region < 5 && (Ports & (1 << region)) != 0;

    public static void Discover(int region)
    {
        if (region < 1 || region > 4) return;
        PlayerPrefs.SetInt(PortsKey, Ports | (1 << region));
        PlayerPrefs.Save();
    }

    // Set when a clear opened a new region; the world map plays the unlock once and consumes it.
    public static int JustUnlocked { get; private set; } = -1;

    // Region the last run was played in (the map focuses it when it opens again).
    public static int LastRegion { get; set; } = -1;

    public static void MarkCleared(int region)
    {
        if (region < 0) return;
        LastRegion = region;
        if (region < 5 && IsUnlocked(region))
            PlayerPrefs.SetInt(VoyageClearKey, VoyageClears | (1 << region));
        int previous = TreasureMask;
        RelicsBefore = Relics;
        RelicRegion = region;
        int tier = IslandRecords.CurrentLevel + 1;
        if (region < 5 && tier > TierIn(RelicsBefore, region))
            PlayerPrefs.SetInt(RelicsKey, RelicsBefore & ~(3 << (region * 2)) | (tier << (region * 2)));
        bool collected = region < 5 && (previous & (1 << region)) == 0;
        if (collected) PlayerPrefs.SetInt(TreasuresKey, previous | (1 << region));
        if (region + 1 <= ClearedCount)
        {
            PlayerPrefs.Save();
            return;
        }
        PlayerPrefs.SetInt(ClearedKey, region + 1);
        PlayerPrefs.Save();
        JustUnlocked = -1;
    }

    public static int ConsumeJustUnlocked()
    {
        int value = JustUnlocked;
        JustUnlocked = -1;
        return value;
    }

    public static void ResetAll()
    {
        PlayerPrefs.DeleteKey(VoyageClearKey);
        PlayerPrefs.DeleteKey(PortsKey);
        PlayerPrefs.DeleteKey(FogKey);
        PlayerPrefs.DeleteKey(TreasuresKey);
        PlayerPrefs.DeleteKey(RelicsKey);
        PlayerPrefs.DeleteKey(ClearedKey);
        PlayerPrefs.Save();
        JustUnlocked = -1;
        LastRegion = -1;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        JustUnlocked = -1;
        LastRegion = -1;
        RelicRegion = -1;
        RelicsBefore = 0;
    }
}
