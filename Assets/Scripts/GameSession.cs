using UnityEngine;

public enum GameMode
{
    SinglePlayer,
    Multiplayer,          // this PC hosts the room (web guests and game players join it)
    MultiplayerClient     // this PC joined someone's room with a room code (GameClientSession)
}

public static class GameSession
{
    public static GameMode Mode { get; private set; }
        = GameMode.SinglePlayer;

    public static CharacterDefinition SelectedCharacter { get; private set; }

    public static void SelectMode(GameMode mode)
    {
        Mode = mode;
    }

    public static bool IsGamePlayer => Mode == GameMode.MultiplayerClient;

    // This PC's nickname (create room / join room), kept on this PC.
    public const string NicknameKey = "NaWaBa.Nickname";
    public static string Nickname
    {
        get => PlayerPrefs.GetString(NicknameKey, "").Trim();
        set
        {
            PlayerPrefs.SetString(NicknameKey, (value ?? "").Trim());
            PlayerPrefs.Save();
        }
    }

    // The host's name for others: the nickname given when creating the room, else "HOST".
    public static string HostDisplayName =>
        Mode == GameMode.Multiplayer && Nickname.Length > 0 ? Nickname : Loc.T("HOST");

    // Character or difficulty changed (lobby buttons and the deck stations show the same choice).
    public static event System.Action Changed;

    public static void SelectCharacter(CharacterDefinition character)
    {
        if (SelectedCharacter == character) return;
        SelectedCharacter = character;
        Changed?.Invoke();
    }

    // Chosen in the lobby; read by each stage when it loads, so it never changes mid-run.
    private static NaWaBaDifficulty difficulty;
    public static NaWaBaDifficulty Difficulty
    {
        get
        {
            if (difficulty == null)
                difficulty = Resources.Load<NaWaBaDifficulty>(
                    NaWaBaDifficulty.ResourceFolder + "/" + NaWaBaDifficulty.DefaultName);
            return difficulty;
        }
    }

    public static void SelectDifficulty(NaWaBaDifficulty value)
    {
        if (value == null || value == difficulty) return;
        difficulty = value;
        Changed?.Invoke();
    }

    [RuntimeInitializeOnLoadMethod(
        RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSession()
    {
        Mode = GameMode.SinglePlayer;
        SelectedCharacter = null;
        difficulty = null;
        Changed = null;
    }
}