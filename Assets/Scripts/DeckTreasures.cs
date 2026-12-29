using UnityEngine;

// The islands' relics (RelicModel) as parts of the sky ship: the lobby ship, the ship flown over the
// map, the arrival shot and the return shot use the same deck coordinates (lobby metres) at their own
// scale. The grade of each relic is the hardest difficulty its island was cleared on.
public sealed class DeckTreasures : MonoBehaviour
{
    public struct Berth
    {
        public Vector3 at;      // on the ship, lobby metres
        public float size;
        public Vector3 view;    // where to look at it from, in heights of the relic
        public Vector3 box;     // solid part on the lobby deck (relic space), zero = none
    }

    private static readonly Berth[] Berths =
    {
        // The king's banner on the foremast, over the set-sail pad.
        new Berth { at = new Vector3(0f, 15.5f, 32.4f), size = 8f, view = new Vector3(0.45f, 0.05f, -1.45f) },
        // The lantern on the rail between the main deck and the fore deck.
        new Berth { at = new Vector3(5f, 9.6f, 12f), size = 4f, view = new Vector3(0.6f, 0.3f, 1.35f), box = new Vector3(0.75f, 1.35f, 0.75f) },
        // The jaguar on the fore deck, in front of the foremast.
        new Berth { at = new Vector3(0f, 5.6f, 28.4f), size = 2.9f, view = new Vector3(-0.6f, 0.25f, -1.4f), box = new Vector3(0.92f, 1.5f, 1.08f) },
        // The vault dial takes the helm's place on the stern deck.
        new Berth { at = new Vector3(4.6f, 11.2f, -47.2f), size = 2.1f, view = new Vector3(0.6f, 0.35f, 1.4f), box = new Vector3(1.1f, 1.45f, 0.46f) },
        // The star sphere on the stern rail.
        new Berth { at = new Vector3(0f, 15.2f, -50.5f), size = 3.4f, view = new Vector3(-0.7f, 0.2f, -1.4f), box = new Vector3(0.9f, 1.5f, 0.9f) },
    };

    private int shown = -1;
    private Transform relics;
    private GameObject helm;

    // Two bits per island (WorldProgress.Relics). On a game player's PC: the host's.
    internal static int VisibleRelics => GameSession.IsGamePlayer
        ? (GameClientSession.Instance != null ? GameClientSession.Instance.Relics : 0)
        : WorldProgress.Relics;

    internal static Berth Of(int region) => Berths[Mathf.Clamp(region, 0, Berths.Length - 1)];

    // The grade found in the island's last game: this difficulty's, or the better one already owned.
    internal static int FoundTier(int region) =>
        Mathf.Max(WorldProgress.TierIn(VisibleRelics, region), IslandRecords.CurrentLevel + 1);

    internal static void Attach(Transform ship)
    {
        var go = new GameObject("Island Relics");
        go.transform.SetParent(ship, false);
        go.AddComponent<DeckTreasures>();
    }

    private void Update()
    {
        int now = VisibleRelics;
        if (now == shown) return;
        shown = now;
        if (relics != null) Destroy(relics.gameObject);
        relics = new GameObject("Relics").transform;
        relics.SetParent(transform, false);
        Display(relics, now, transform.parent == null);
        // The lobby's plain wooden wheel makes room for the dial.
        if (transform.parent != null) return;
        if (helm == null) helm = GameObject.Find("LobbyShip (built)/Stations/Helm");
        if (helm != null) helm.SetActive(WorldProgress.TierIn(now, 3) == 0);
    }

    internal static Transform[] Display(Transform parent, int relics, bool solid)
    {
        var made = new Transform[Berths.Length];
        for (int i = 0; i < Berths.Length; i++)
        {
            int tier = WorldProgress.TierIn(relics, i);
            if (tier == 0) continue;
            Transform relic = RelicModel.Build(parent, i, tier).transform;
            relic.localPosition = Berths[i].at;
            relic.localScale = Vector3.one * Berths[i].size;
            made[i] = relic;
            if (!solid || Berths[i].box == Vector3.zero) continue;
            BoxCollider box = relic.gameObject.AddComponent<BoxCollider>();
            box.size = Berths[i].box;
            box.center = Vector3.up * box.size.y * 0.5f;
        }
        return made;
    }
}
