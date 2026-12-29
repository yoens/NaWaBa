using TMPro;
using UnityEngine;

// The difficulty choice of the lobby (2026-12-29, replaces the three flag pads): a brass lever beside
// the set-sail pad with three positions - calm, wind, storm. E next to it pulls it on to the next one
// and the sky around the ship follows (LobbyWeather). Made at run time next to the "Set Sail" station;
// the old pads and flags of the built lobby are switched off and their labels move onto the lever.
// On a game player's PC the lever only shows what the host chose.
public sealed class VoyageLever : MonoBehaviour
{
    public static readonly string[] Levels = { "Easy", "Normal", "Hard" };
    private static readonly string[] Names = { "CALM VOYAGE", "RIDING THE WIND", "INTO THE STORM" };
    private const float Reach = 2.4f, Throw = 48f, NoticeTime = 2.4f;

    private readonly TMP_Text[] labels = new TMP_Text[3];
    private Transform handle;
    private ClimbActorController player;
    private float angle, swing;
    private int shown = -1;
    private float noticeUntil = -1f;

    public static int Level => IslandRecords.CurrentLevel;

    private bool Near
    {
        get
        {
            if (player == null) player = FindFirstObjectByType<ClimbActorController>();
            return player != null && (player.transform.position - transform.position).sqrMagnitude < Reach * Reach;
        }
    }

    internal static void Create()
    {
        GameObject sail = GameObject.Find("LobbyShip (built)/Stations/Set Sail");
        if (sail == null) return;
        var lever = new GameObject("Voyage Lever").AddComponent<VoyageLever>();
        lever.transform.SetPositionAndRotation(sail.transform.position + new Vector3(2.1f, 0f, -3.2f), Quaternion.Euler(0f, 14f, 0f));
        lever.transform.localScale = Vector3.one * 1.25f;
        lever.Setup(sail.transform.parent);
    }

    private void Setup(Transform stations)
    {
        foreach (Transform child in stations)
        {
            string n = child.name;
            if (n.StartsWith("Difficulty ") || n == "Flag Pole" || n == "Flag Cloth") child.gameObject.SetActive(false);
        }
        Label(stations, "Label DIFFICULTY", new Vector3(0f, 2.36f, 0f));
        string[] keys = { "Label EASY", "Label NORMAL", "Label HARD" };
        for (int i = 0; i < 3; i++)
        {
            float a = (i - 1) * Throw * Mathf.Deg2Rad;
            labels[i] = Label(stations, keys[i], new Vector3(Mathf.Sin(a) * 1.24f, 0.82f + Mathf.Cos(a) * 1.18f, -0.06f));
        }
        Transform model = RelicModel.FromMesh(transform, "Lever", Shape());
        handle = model.Find("Handle");
        BoxCollider box = gameObject.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, 0.6f, 0f);
        box.size = new Vector3(0.7f, 1.2f, 0.45f);
        angle = Angle(Level);
    }

    private TMP_Text Label(Transform stations, string name, Vector3 at)
    {
        Transform label = stations.Find(name);
        if (label == null) return null;
        label.SetParent(transform, true);
        label.localPosition = at;
        label.localRotation = Quaternion.identity;
        label.localScale *= 0.72f;
        return label.GetComponentInChildren<TMP_Text>();
    }

    private static float Angle(int level) => (1 - level) * Throw;

    private void Update()
    {
        if (Near && !GameSession.IsGamePlayer && !NaWaBaSettings.IsOpen && InputRouter.TakeLocalInteract()) Pull();
        int level = Level;
        if (level != shown)
        {
            if (shown >= 0)
            {
                noticeUntil = Time.time + NoticeTime;
                NaWaBaAudio.Cue("Gate_Clank_Stop", transform.position, 0.6f);
            }
            shown = level;
            for (int i = 0; i < 3; i++)
                if (labels[i] != null) labels[i].color = i == level ? new Color(1f, 0.84f, 0.32f) : new Color(1f, 1f, 1f, 0.45f);
        }
        // A heavy handle: runs past its notch a little and settles.
        float dt = Mathf.Min(Time.deltaTime, 0.03f);
        swing += ((Angle(level) - angle) * 130f - swing * 13f) * dt;
        angle += swing * dt;
        if (handle != null) handle.localRotation = Quaternion.Euler(0f, 0f, angle);
    }

    private static void Pull()
    {
        var next = Resources.Load<NaWaBaDifficulty>(NaWaBaDifficulty.ResourceFolder + "/" + Levels[(Level + 1) % Levels.Length]);
        if (next != null) GameSession.SelectDifficulty(next);
    }

    private void OnGUI()
    {
        bool notice = Time.time < noticeUntil;
        if (!notice && (GameSession.IsGamePlayer || !Near)) return;
        NaWaBaGUI.Begin();
        if (notice) NaWaBaGUI.Banner(Names[Level], Level == 0 ? UITone.Primary : Level == 1 ? UITone.Accent : UITone.Danger, NaWaBaGUI.H * 0.16f);
        if (!GameSession.IsGamePlayer && Near) NaWaBaGUI.Hint("E: PULL THE LEVER");
    }

    // ---------- the lever ----------

    private static Vector2 At(float degrees, float r) => new Vector2(Mathf.Sin(degrees * Mathf.Deg2Rad), Mathf.Cos(degrees * Mathf.Deg2Rad)) * r;

    private static RelicMesh Shape()
    {
        const float y = 0.82f;
        var m = new RelicMesh();
        // Foot and column.
        m.Turn("ebony", 8, 0f, 0f, 0.34f, 0f, 0.34f, 0.06f, 0.26f, 0.1f, 0f, 0.1f);
        m.Turn("brass", 28, 0.22f, 0.1f, 0.2f, 0.14f, 0.1f, 0.2f, 0.075f, 0.32f, 0.095f, 0.36f, 0.075f, 0.4f, 0.085f, 0.62f, 0.14f, 0.7f, 0f, 0.7f);
        for (int i = 0; i < 8; i++)
        {
            float a = (i * 45f + 22.5f) * Mathf.Deg2Rad;
            m.At(Mathf.Cos(a) * 0.29f, 0.08f, Mathf.Sin(a) * 0.29f).Ball("brass", 0f, 0f, 0f, 0.02f, 8);
        }
        // The dial: a fan of three enamel fields in a brass rim.
        var fan = new Vector2[23];
        for (int i = 0; i < 21; i++) fan[i] = At(-86f + i * 8.6f, 0.68f);
        fan[21] = new Vector2(0.3f, -0.16f);
        fan[22] = new Vector2(-0.3f, -0.16f);
        m.At(0f, y, 0.03f).Plate("brass", 0.1f, 0f, fan);
        string[] fields = { "blue enamel", "jade", "violet" };
        for (int i = 0; i < 3; i++)
        {
            var field = new Vector2[14];
            float middle = (i - 1) * Throw;
            for (int k = 0; k < 7; k++)
            {
                field[k] = At(middle - 21f + k * 7f, 0.62f);
                field[13 - k] = At(middle - 21f + k * 7f, 0.3f);
            }
            m.At(0f, y, -0.018f).Plate(fields[i], 0.02f, 0f, field);
            Vector2 notch = At(middle, 0.665f);
            m.At(notch.x, y + notch.y, -0.02f).Ball("gold", 0f, 0f, 0f, 0.024f, 10);
        }
        for (int i = 0; i < 20; i++)
        {
            Vector2 a = At(-86f + i * 8.6f, 0.68f), b = At(-86f + (i + 1) * 8.6f, 0.68f);
            m.At(0f, y, -0.02f).Tube("gold", 0.018f, 0.018f, 1, a, b);
        }
        // Calm: the sun. Wind: three curling lines. Storm: a cloud and its bolt.
        Vector2 sun = At(-Throw, 0.47f), storm = At(Throw, 0.47f);
        m.At(sun.x, y + sun.y, -0.04f).Plate("gold", 0.02f, 0.012f, RelicMesh.Star(8, 0.105f, 0.06f)).Ball("sun", Vector3.zero, new Vector3(0.05f, 0.05f, 0.03f));
        for (int i = 0; i < 3; i++)
        {
            float h = y + 0.4f + i * 0.055f, s = i == 1 ? 1f : 0.8f;
            m.At(0f, h, -0.035f).Tube("silver", 0.011f, 0.007f, 18, new Vector3(-0.12f * s, 0f, 0f), new Vector3(0f, 0f, 0f), new Vector3(0.08f * s, 0f, 0f),
                new Vector3(0.12f * s, 0.024f, 0f), new Vector3(0.09f * s, 0.045f, 0f), new Vector3(0.065f * s, 0.028f, 0f));
        }
        m.At(storm.x, y + storm.y + 0.035f, -0.035f);
        foreach (Vector3 p in new[] { new Vector3(-0.055f, 0f, 0.045f), new Vector3(0f, 0.022f, 0.06f), new Vector3(0.058f, 0f, 0.045f) })
            m.Ball("silver", new Vector3(p.x, p.y, 0f), new Vector3(p.z, p.z * 0.85f, 0.02f), 0f, 0f, 14);
        m.At(storm.x, y + storm.y - 0.03f, -0.05f).Plate("star", 0.014f, 0.003f, new Vector2(0.015f, 0.05f), new Vector2(-0.035f, -0.02f), new Vector2(-0.005f, -0.02f),
            new Vector2(-0.02f, -0.085f), new Vector2(0.04f, 0f), new Vector2(0.01f, 0f), new Vector2(0.04f, 0.05f));
        // The handle.
        m.Begin("Handle", new Vector3(0f, y, -0.1f));
        m.At(0f, 0f, 0f, 90f).Turn("brass", 24, 0f, -0.06f, 0.07f, -0.05f, 0.11f, -0.01f, 0.11f, 0.05f, 0f, 0.05f);
        m.At(0f, 0f, -0.05f).Ball("ruby", Vector3.zero, new Vector3(0.035f, 0.035f, 0.02f));
        m.At(0f, 0f, 0f).Tube("steel", 0.026f, 0.02f, 6, new Vector3(0f, 0.05f, 0f), new Vector3(0f, 0.35f, -0.05f), new Vector3(0f, 0.72f, -0.1f));
        m.At(0f, 0.7f, -0.1f, -8f).Turn("red enamel", 18, 0f, 0f, 0.035f, 0.01f, 0.05f, 0.08f, 0.04f, 0.17f, 0.055f, 0.2f, 0.03f, 0.25f, 0f, 0.255f);
        m.At(0f, 0.7f, -0.1f, -8f).Ring("gold", 0.04f, 0.012f, 0.01f, 1f, 18);
        return m;
    }
}
