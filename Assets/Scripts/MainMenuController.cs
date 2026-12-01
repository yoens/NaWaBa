using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class MainMenuController : MonoBehaviour
{
    private const string LobbyScene = "Lobby";
    private bool loading;

    // Menu (user decision 2026-12-01): SINGLE PLAY / CREATE ROOM / JOIN ROOM. The editor menu
    // "NaWaBa/메인 메뉴 방 만들기·참가 버튼 (MainMenu)" puts them in the scene (CREATE ROOM -> OpenCreateRoom,
    // JOIN ROOM -> OpenJoinRoom). A scene without them is fixed at run time the same way.
    public const string JoinButtonName = "JoinRoomButton";
    private const float ButtonStep = 130f;

    // CREATE ROOM: the host's nickname first, then the lobby as the host.
    public void OpenCreateRoom() => GameJoinPanel.OpenCreate(SelectMultiplayer);

    // JOIN ROOM: room code + nickname.
    public void OpenJoinRoom() => GameJoinPanel.OpenJoin();

    private void Start()
    {
        if (FindButton(JoinButtonName) != null) return;   // the scene already has the buttons
        Button single = FindButton("SinglePlayButton");
        Button create = FindButton("MultiPlayButton");
        if (create == null) return;

        // CREATE ROOM: the nickname first (GameJoinPanel), then the lobby as the host.
        for (int i = 0; i < create.onClick.GetPersistentEventCount(); i++)
            create.onClick.SetPersistentListenerState(i, UnityEventCallState.Off);
        create.onClick.AddListener(OpenCreateRoom);
        SetLabel(create, "CREATE ROOM");

        GameObject copy = Instantiate(create.gameObject, create.transform.parent);
        copy.name = JoinButtonName;
        Button join = copy.GetComponent<Button>();
        join.onClick = new Button.ButtonClickedEvent();
        join.onClick.AddListener(OpenJoinRoom);
        SetLabel(join, "JOIN ROOM");

        // Spread the three from the single-play button down.
        if (single != null && single.transform is RectTransform top &&
            create.transform is RectTransform middle && copy.transform is RectTransform bottom)
        {
            Vector2 start = top.anchoredPosition + new Vector2(0f, 70f);
            top.anchoredPosition = start;
            middle.anchoredPosition = start - new Vector2(0f, ButtonStep);
            bottom.anchoredPosition = start - new Vector2(0f, ButtonStep * 2f);
        }
    }

    private static Button FindButton(string name)
    {
        foreach (Button button in FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (button.name == name) return button;
        return null;
    }

    private static void SetLabel(Button button, string key)
    {
        TMP_Text label = button.GetComponentInChildren<TMP_Text>(true);
        if (label == null) return;
        LocalizedText localized = label.GetComponent<LocalizedText>();
        if (localized == null) localized = label.gameObject.AddComponent<LocalizedText>();
        localized.Key = key;
    }

    public void SelectSinglePlayer()
    {
        OpenLobby(GameMode.SinglePlayer);
    }

    public void SelectMultiplayer()
    {
        OpenLobby(GameMode.Multiplayer);
    }

    private void OpenLobby(GameMode mode)
    {
        if (loading)
            return;

        if (!Application.CanStreamedLevelBeLoaded(LobbyScene))
        {
            Debug.LogError(
                "Build Profiles의 Scene List에 Lobby를 추가해주세요.",
                this);
            return;
        }

        loading = true;
        GameSession.SelectMode(mode);
        SceneManager.LoadScene(LobbyScene);
    }
}
