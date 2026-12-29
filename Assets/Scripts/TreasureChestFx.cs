using UnityEngine;

// "Treasure found" effect on a chest: the chest hops, gold coins burst out of it and float
// around it spinning, a warm light comes up. Used by the last game of a region (stage 4's exit
// chest, the mirror cave's treasure). The coins are children placed by the builder (their
// placed position is where they float); they stay hidden until Open().
// In an island's last game the island's relic (RelicModel) stands in the chest's place (2026-12-29);
// the chest stays only as the thing to bump into. "Chest" is then the relic.
public class TreasureChestFx : MonoBehaviour
{
    [SerializeField] private Transform chest;
    [SerializeField] private Transform[] coins = new Transform[0];
    [SerializeField] private Light glow;
    [SerializeField, Min(0.1f)] private float burstTime = 0.7f;
    [SerializeField] private float glowIntensity = 4f;
    [SerializeField] private float coinSpin = 240f;

    private Transform bump;   // the replaced chest model: invisible, still solid
    private Vector3 chestScale;
    private Vector3[] coinHome, coinScale, coinFrom;
    private float t = -1f;
    private float collectAt = -1f;
    private const float GatherTime = 0.6f;

    public bool IsOpen => t >= 0f;
    public Transform Chest => chest;
    // The coins have gone back into the chest and the chest is no longer animated here: someone
    // carries it (TreasureReturnShot).
    public bool Collected => collectAt >= 0f;

    public void Configure(Transform chestModel, Transform[] coinModels, Light light)
    {
        chest = chestModel;
        coins = coinModels;
        glow = light;
    }

    private void Awake()
    {
        ShowRelic();
        if (chest != null) chestScale = chest.localScale;
        coinHome = new Vector3[coins.Length];
        coinScale = new Vector3[coins.Length];
        for (int i = 0; i < coins.Length; i++)
        {
            if (coins[i] == null) continue;
            coinHome[i] = coins[i].localPosition;
            coinScale[i] = coins[i].localScale;
            coins[i].gameObject.SetActive(false);
        }
        if (glow != null)
        {
            glow.intensity = 0f;
            glow.enabled = false;
        }
    }

    private void ShowRelic()
    {
        int region = NaWaBaStageList.Instance != null ? NaWaBaStageList.Instance.RegionOf(gameObject.scene.name) : -1;
        if (chest == null || region < 0 || region >= RelicModel.Count) return;
        bump = chest;
        foreach (Renderer r in bump.GetComponentsInChildren<Renderer>()) r.enabled = false;
        Transform relic = RelicModel.Build(null, region, DeckTreasures.FoundTier(region)).transform;
        relic.SetPositionAndRotation(bump.position, Quaternion.Euler(0f, transform.eulerAngles.y, 0f));
        relic.SetParent(bump.parent, true);
        chest = relic;
    }

    // The relic's front looks to where people come from. In the castle's corner that is not the
    // side the chest's marker says: take the most open one.
    private void Start()
    {
        if (bump == null || IsOpen) return;
        float Clear(Vector3 way) => Physics.Raycast(chest.position + way * 1.1f + Vector3.up * 0.7f, way, out RaycastHit hit, 30f,
            LayerMask.GetMask("Default", "Ground"), QueryTriggerInteraction.Ignore) ? hit.distance : 30f;
        Quaternion best = chest.rotation;
        float room = Clear(best * Vector3.back);
        if (room >= 4f) return;
        for (int i = 1; i < 4; i++)
        {
            Quaternion turn = chest.rotation * Quaternion.Euler(0f, i * 90f, 0f);
            float here = Clear(turn * Vector3.back);
            if (here > room + 0.5f) { room = here; best = turn; }
        }
        chest.rotation = best;
    }

    public void Open()
    {
        if (IsOpen) return;
        t = 0f;
        NaWaBaAudio.Play(NaWaBaSfx.Treasure);
        foreach (Transform coin in coins) if (coin != null) coin.gameObject.SetActive(true);
        if (glow != null) glow.enabled = true;
        Place(0f);
    }

    // The coins fly back into the chest and vanish, the light fades; the chest itself is left
    // to whoever carries it (its scale is no longer touched here).
    public void Collect()
    {
        if (!IsOpen) Open();
        if (Collected) return;
        collectAt = t;
        if (bump != null) foreach (Collider c in bump.GetComponentsInChildren<Collider>()) c.enabled = false;
        if (chest != null) chest.localScale = chestScale;
        coinFrom = new Vector3[coins.Length];
        for (int i = 0; i < coins.Length; i++)
            if (coins[i] != null) coinFrom[i] = coins[i].localPosition;
    }

    private void Update()
    {
        if (t < 0f) return;
        t += Time.deltaTime;
        Place(t);
    }

    private void Place(float time)
    {
        if (collectAt >= 0f)
        {
            Gather(time - collectAt);
            return;
        }
        float k = Mathf.Clamp01(time / burstTime);
        // The chest hops twice and settles.
        if (chest != null)
        {
            float hop = time < 1.2f ? Mathf.Abs(Mathf.Sin(time * Mathf.PI / 0.6f)) * (1f - time / 1.2f) : 0f;
            chest.localScale = chestScale * (1f + hop * 0.22f);
        }
        if (glow != null) glow.intensity = glowIntensity * (k + 0.15f * Mathf.Sin(time * 4f) * k);

        // Coins fly from the chest lid to their place on an arc, then bob and spin.
        Vector3 lid = Vector3.up * 0.8f;
        for (int i = 0; i < coins.Length; i++)
        {
            if (coins[i] == null) continue;
            Vector3 home = coinHome[i];
            float delay = (i % 5) * 0.06f;
            float c = Mathf.Clamp01((time - delay) / burstTime);
            float e = 1f - (1f - c) * (1f - c);
            Vector3 p = Vector3.Lerp(lid, home, e) + Vector3.up * (Mathf.Sin(c * Mathf.PI) * 1.2f);
            if (c >= 1f) p = home + Vector3.up * (Mathf.Sin(time * 2.2f + i) * 0.15f);
            coins[i].localPosition = p;
            coins[i].Rotate(0f, coinSpin * Time.deltaTime, 0f, Space.World);
        }
    }

    private void Gather(float time)
    {
        float k = Mathf.Clamp01(time / GatherTime);
        float e = k * k;
        Vector3 lid = Vector3.up * 0.8f;
        for (int i = 0; i < coins.Length; i++)
        {
            if (coins[i] == null || !coins[i].gameObject.activeSelf) continue;
            coins[i].localPosition = Vector3.Lerp(coinFrom[i], lid, e);
            coins[i].localScale = coinScale[i] * (1f - 0.8f * e);
            coins[i].Rotate(0f, coinSpin * 2f * Time.deltaTime, 0f, Space.World);
            if (k >= 1f) coins[i].gameObject.SetActive(false);
        }
        if (glow != null)
        {
            glow.intensity = glowIntensity * (1f - k);
            if (k >= 1f) glow.enabled = false;
        }
    }
}
