using UnityEngine;

// One difficulty preset. The host picks it in the lobby; it is fixed for the whole run
// (retries and handoffs never change it; NEW GAME uses the one currently selected).
// Assets live in Resources/Difficulty, so a new preset is just a new asset there
// (Create > NaWaBa > Difficulty) - no code change. The lobby button lists them easiest first.
[CreateAssetMenu(fileName = "Difficulty_", menuName = "NaWaBa/Difficulty")]
public class NaWaBaDifficulty : ScriptableObject
{
    public enum RespawnPolicy
    {
        Checkpoint,   // a fall returns to the last checkpoint flag reached
        StageStart    // a fall returns to the start of stage 2
    }

    [Header("Shown to players")]
    [SerializeField] private string displayName = "NORMAL";   // Unity UI (ASCII-safe)
    [SerializeField] private string webLabel = "보통";          // web page
    [Tooltip("Lobby order: lower first.")]
    [SerializeField] private int order = 1;

    [Header("Stage 1 · 눈덩이 피하며 오르기")]
    [Tooltip("Seconds between snowball spawns.")]
    [SerializeField, Min(0.1f)] private float spawnInterval = 1f;
    [Tooltip("Snowballs appear within this many metres of the lane centre (clamped to the lane).")]
    [SerializeField, Min(0f)] private float spawnHalfWidth = 7.5f;
    [Tooltip("Rolling speed (m/s).")]
    [SerializeField, Min(0.1f)] private float snowballSpeed = 7f;
    [Header("Stage 1 · patterns (chance per spawn, 0~1)")]
    [Tooltip("A second snowball at the same time.")]
    [SerializeField, Range(0f, 1f)] private float doubleChance = 0.3f;
    [Tooltip("A snowball aimed at the player's lane position.")]
    [SerializeField, Range(0f, 1f)] private float aimedChance;
    [Tooltip("Seconds between an avalanche passing the player and the next rumble (upper part: x 0.75).")]
    [SerializeField, Range(1f, 12f)] private float avalancheQuiet = 4f;
    [Tooltip("Seconds of rumble before it starts at the summit.")]
    [SerializeField, Range(0.5f, 6f)] private float avalancheWarning = 2.4f;
    [Tooltip("Avalanches a rock stops for someone before it breaks.")]
    [SerializeField, Range(1, 5)] private int avalancheRockHits = 2;
    [Tooltip("Altitude shown at the summit of stage 1 (ALT ...m on screen).")]
    [SerializeField, Min(10f)] private float summitMeters = 300f;

    [Header("Stage 2 · 성문 앞으로")]
    [Tooltip("Where a fall returns the player.")]
    [SerializeField] private RespawnPolicy respawn = RespawnPolicy.Checkpoint;
    [Tooltip("Course built in Stage_Climb to use (ClimbCourse asset name, e.g. ClimbCourse_Long). " +
             "Empty or not built = the course that is there.")]
    [SerializeField] private string courseName = "";
    [Tooltip("Moving platform speed (1 = as built).")]
    [SerializeField, Range(0.3f, 3f)] private float moverSpeed = 1f;

    [Header("Stage 3 · 성문 열기 (memory puzzle)")]
    [Tooltip("Rounds to clear; each round the sequence is one longer.")]
    [SerializeField, Range(1, 8)] private int memoryRounds = 4;
    [Tooltip("Sequence length in the first round.")]
    [SerializeField, Range(1, 8)] private int memoryStartLength = 3;
    [Tooltip("Seconds each lamp of the sequence is shown.")]
    [SerializeField, Range(0.2f, 2f)] private float memoryShowStep = 0.7f;
    [Tooltip("After a mistake: on = a new random sequence, off = the same one again.")]
    [SerializeField] private bool memoryNewSequenceOnMistake;

    [Header("Stage 4 · 성 안 함정 복도")]
    [Tooltip("Trap speed (1 = as built). Respawn after a hit follows the stage 2 Respawn setting.")]
    [SerializeField, Range(0.3f, 3f)] private float trapSpeed = 1f;
    [Tooltip("Seconds to reach the treasure at the exit. Running out = back to the entrance with the whole time " +
             "(checkpoints reset). Stops during handoffs.")]
    [SerializeField, Range(30f, 300f)] private float keepTimeLimit = 120f;

    [Header("무덤 1 · 유령 순찰 길")]
    [Tooltip("Ghost patrol speed (1 = as built). A hit always returns to the last checkpoint.")]
    [SerializeField, Range(0.3f, 3f)] private float ghostSpeed = 1f;

    [Header("무덤 2 · 지하 갈림길")]
    [Tooltip("Seconds the left/right sequence is shown before each try (start and every retry).")]
    [SerializeField, Range(2f, 8f)] private float cryptShowTime = 4f;
    [Tooltip("Running speed at the first fork in m/s (it rises a little at every fork).")]
    [SerializeField, Range(4f, 20f)] private float cryptRunSpeed = 10f;

    [Header("무덤 3 · 거울 동굴")]
    [Tooltip("Every room is played. The mirrors start this far back along each room's shortest solution " +
             "(1 = the built layout, 0.35 = about a third of its pushes left). Never starts solved.")]
    [SerializeField, Range(0.2f, 1f)] private float mirrorPushShare = 0.65f;

    [Header("숲 1 · 급류 타기")]
    [Tooltip("Seconds to reach the finish gate (a fail restarts from the top with the whole time).")]
    [SerializeField, Range(20f, 180f)] private float riverTimeLimit = 80f;
    [Tooltip("Hits the boat can take; the last one breaks it (fail).")]
    [SerializeField, Range(1, 10)] private int riverHull = 4;

    [Header("숲 2 · 덩굴 협곡")]
    [Tooltip("How close (m) the player must come to a vine for it to catch them.")]
    [SerializeField, Range(0.5f, 2.5f)] private float vineGrabReach = 1.15f;

    [Header("숲 3 · 유적 수로")]
    [Tooltip("Every section is played. Share of the wrongly turned channel pieces that start wrong " +
             "(1 = all as built; the others start in their solved turn). Never starts solved.")]
    [SerializeField, Range(0.2f, 1f)] private float aqueductTurnShare = 0.65f;

    [Header("도시 3 · 거짓 거울")]
    [Tooltip("True mirrors to walk through to clear the game (3 lives on every difficulty).")]
    [SerializeField, Range(1, 10)] private int falseMirrorPasses = 5;
    [Tooltip("Seconds the late reflection lags behind (kept well above video lag).")]
    [SerializeField, Range(0.3f, 2f)] private float falseMirrorDelay = 0.9f;

    [Header("도시 1 · 반복되는 거리")]
    [Tooltip("Crossroads to find the right street at.")]
    [SerializeField, Range(2, 10)] private int cityStreetCrossings = 5;

    [Header("도시 2 · 빛나는 바닥")]
    [Tooltip("How fast the red goes round the LED floor (1 = as built). Walking time to a zone is always kept.")]
    [SerializeField, Range(0.3f, 2f)] private float cityLedSpeed = 1f;

    [Header("끝없는 엘리베이터 (2026-12-28부터 진행 목록에서 뺌)")]
    [Tooltip("Speed of the sliding file cabinets (1 = as built).")]
    [SerializeField, Range(0.3f, 2f)] private float cityCabinetSpeed = 1f;
    [Tooltip("Seconds a carried power core lasts before it runs out (2026-12-07).")]
    [SerializeField, Range(10f, 90f)] private float cityCoreSeconds = 35f;

    [Header("도시 4 · 움직이는 보물고")]
    [Tooltip("Speed of the shelves, vault doors and vanishing tiles (1 = as built).")]
    [SerializeField, Range(0.3f, 2f)] private float cityVaultSpeed = 1f;

    [Header("우주 1 · 잔해 지대 돌파")]
    [Tooltip("Hits the craft can take; the last one breaks it (back to the last beacon).")]
    [SerializeField, Range(1, 10)] private int spaceHull = 4;
    [Tooltip("Speed of the drifting rocks, satellites and meteors (1 = as built).")]
    [SerializeField, Range(0.3f, 2f)] private float spaceDebrisSpeed = 1f;

    [Header("우주 4 · 우주 유영")]
    [Tooltip("Seconds of air between airlock lights (refilled at each).")]
    [SerializeField, Range(20f, 200f)] private float spaceOxygen = 63f;
    [Tooltip("The fastest push (m/s) the hands can still catch a handhold at.")]
    [SerializeField, Range(3f, 12f)] private float spaceCatchSpeed = 7.5f;

    [Header("우주 3 · 궤도 관측소")]
    [Tooltip("Degrees every star may be off its place in the mark (smaller = the telescope must be closer).")]
    [SerializeField, Range(0.3f, 4f)] private float spaceStarTolerance = 1.1f;
    [Tooltip("How fast the last mark swings round (1 = as built).")]
    [SerializeField, Range(0.2f, 2f)] private float spaceOrbitSpeed = 0.85f;

    public string DisplayName => displayName;
    public string WebLabel => webLabel;
    public int Order => order;
    public float SpawnInterval => spawnInterval;
    public float SpawnHalfWidth => spawnHalfWidth;
    public float SnowballSpeed => snowballSpeed;
    public float AvalancheQuiet => avalancheQuiet;
    public float AvalancheWarning => avalancheWarning;
    public int AvalancheRockHits => avalancheRockHits;
    public float DoubleChance => doubleChance;
    public float AimedChance => aimedChance;
    public float SummitMeters => summitMeters;
    public RespawnPolicy Respawn => respawn;
    public bool UseCheckpoints => respawn == RespawnPolicy.Checkpoint;
    public string CourseName => courseName;
    public float MoverSpeed => moverSpeed;
    public float TrapSpeed => trapSpeed;
    public float KeepTimeLimit => keepTimeLimit;
    public float GhostSpeed => ghostSpeed;
    public float CryptShowTime => cryptShowTime;
    public float CryptRunSpeed => cryptRunSpeed;
    public float MirrorPushShare => mirrorPushShare;
    public float RiverTimeLimit => riverTimeLimit;
    public int RiverHull => riverHull;
    public float VineGrabReach => vineGrabReach;
    public float AqueductTurnShare => aqueductTurnShare;
    public int FalseMirrorPasses => falseMirrorPasses;
    public float FalseMirrorDelay => falseMirrorDelay;
    public int CityStreetCrossings => cityStreetCrossings;
    public float CityLedSpeed => cityLedSpeed;
    public float CityCabinetSpeed => cityCabinetSpeed;
    public float CityCoreSeconds => cityCoreSeconds;
    public float CityVaultSpeed => cityVaultSpeed;
    public int SpaceHull => spaceHull;
    public float SpaceDebrisSpeed => spaceDebrisSpeed;
    public float SpaceOxygen => spaceOxygen;
    public float SpaceCatchSpeed => spaceCatchSpeed;
    public float SpaceStarTolerance => spaceStarTolerance;
    public float SpaceOrbitSpeed => spaceOrbitSpeed;
    public int MemoryRounds => memoryRounds;
    public int MemoryStartLength => memoryStartLength;
    public float MemoryShowStep => memoryShowStep;
    public bool MemoryNewSequenceOnMistake => memoryNewSequenceOnMistake;

    public const string ResourceFolder = "Difficulty";
    public const string DefaultName = "Normal";
}
