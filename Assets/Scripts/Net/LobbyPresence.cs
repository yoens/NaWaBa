using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// The lobby with everyone in the room walking around (decided 2026-12-01, step 1e).
// Created in the Lobby scene on the host (GameHostNet) and on a game player's PC (GameClientSession).
// - Samples this PC's own walking character ~12 times a second (RemoteAvatar.Sample): a player
//   sends it to the host (lobby_state), the host puts its own into the roster.
// - Shows everyone else from the host's roster (lobby_roster) with RemoteAvatar, names above heads.
// Gone with the scene; the host keeps relaying the players' roster while it is on the world map.
public sealed class LobbyPresence : MonoBehaviour
{
    public const float SendInterval = 1f / 12f;
    public static LobbyPresence Instance { get; private set; }

    private bool isHost;
    private string ownId = "";
    private ClimbActorController actor;
    private readonly Dictionary<string, RemoteAvatar> avatars = new Dictionary<string, RemoteAvatar>();
    private float nextSendAt;
    private long seq;

    // Host: ownId "host". Player: their playerId (their own entry in the roster is skipped).
    public static void Ensure(bool host, string localId)
    {
        if (SceneManager.GetActiveScene().name != GameHostNet.LobbyScene) return;
        if (Instance == null)
        {
            var go = new GameObject("Lobby Presence (runtime)");
            Instance = go.AddComponent<LobbyPresence>();
        }
        Instance.isHost = host;
        Instance.ownId = localId ?? "";
    }

    private void Start()
    {
        foreach (ClimbActorController candidate in FindObjectsByType<ClimbActorController>(FindObjectsSortMode.None))
            if (candidate.isActiveAndEnabled) { actor = candidate; break; }
        LobbyCharacterSelector selector = FindFirstObjectByType<LobbyCharacterSelector>();
        if (selector != null) GameCharacters.Remember(selector.Characters);
    }

    private void Update()
    {
        if (Time.unscaledTime >= nextSendAt && actor != null && actor.isActiveAndEnabled)
        {
            nextSendAt = Time.unscaledTime + SendInterval;
            if (isHost)
            {
                if (GameHostNet.Instance != null)
                    GameHostNet.Instance.SetHostAvatar(RemoteAvatar.Sample(actor, "host", Loc.T("HOST")));
            }
            else if (GameClientSession.Instance != null && GameClientSession.Instance.Transport != null)
            {
                GameAvatar me = RemoteAvatar.Sample(actor, ownId, GameClientSession.Instance.Nickname);
                GameClientSession.Instance.Transport.Send("host",
                    new GameLobbyState { me = me, seq = ++seq }.ToJson(), MessageClass.State, "lobby");
            }
        }
        if (isHost && GameHostNet.Instance != null) Show(GameHostNet.Instance.LobbyAvatars());
        foreach (RemoteAvatar avatar in avatars.Values) avatar.Follow(Time.deltaTime);
    }

    // Player side: the roster from the host.
    public void ApplyRoster(GameAvatar[] roster)
    {
        if (!isHost) Show(roster);
    }

    private void Show(IEnumerable<GameAvatar> roster)
    {
        if (roster == null) return;
        float now = Time.unscaledTime;
        foreach (GameAvatar entry in roster)
        {
            if (entry == null || string.IsNullOrEmpty(entry.id) || entry.id == ownId) continue;
            if (!avatars.TryGetValue(entry.id, out RemoteAvatar avatar)) avatars[entry.id] = avatar = new RemoteAvatar();
            avatar.Apply(entry, now);
        }
        // Someone not in the roster for a while has left the lobby.
        var gone = new List<string>();
        foreach (var pair in avatars) if (now - pair.Value.SeenAt > 1.5f) gone.Add(pair.Key);
        foreach (string id in gone)
        {
            avatars[id].Destroy();
            avatars.Remove(id);
        }
    }

    // Names above the heads.
    private void OnGUI()
    {
        Camera view = Camera.main;
        if (view == null || avatars.Count == 0 || NaWaBaSettings.IsOpen) return;
        NaWaBaGUI.Begin();
        foreach (RemoteAvatar avatar in avatars.Values)
        {
            if (avatar.Root == null) continue;
            Vector3 screen = view.WorldToScreenPoint(avatar.Root.transform.position + Vector3.up * 2.2f);
            if (screen.z <= 0f || screen.z > 40f) continue;
            Vector2 at = NaWaBaGUI.FromScreen(screen);
            NaWaBaGUI.Label(new Rect(at.x - 110f, at.y - 16f, 220f, 32f), avatar.Nickname, 18, NaWaBaUIArt.Text);
        }
    }

    private void OnDestroy()
    {
        foreach (RemoteAvatar avatar in avatars.Values) avatar.Destroy();
        avatars.Clear();
        if (Instance == this) Instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => Instance = null;
}
