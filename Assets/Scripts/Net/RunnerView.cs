using UnityEngine;

// A game player's view of a stage (spec step 2, runner display): the runner's character from the
// host's runner_state (~30 Hz), drawn with RemoteAvatar, and the scene's follow camera on it
// (each player can still turn the camera, D5). Created per stage scene by GameClientSession.
// Hazards, doors and puzzles are not synced yet: they show as on this PC (later steps).
// Runs before the cameras (and the craft / rooms that read ShownCharacter) so they see this frame's pose.
[DefaultExecutionOrder(-50)]
public sealed class RunnerView : MonoBehaviour
{
    public static RunnerView Instance { get; private set; }

    private readonly RemoteAvatar runner = new RemoteAvatar(20f);
    private ClimbCameraController followCamera;
    private Transform followed;

    // While this PC is the runner and moves its own character, the drawn one is hidden and the
    // camera is GameStageClient's.
    public bool Hidden { get; set; }
    public Transform Avatar => runner.Root != null ? runner.Root.transform : null;
    public void ForgetCameraTarget() => followed = null;

    public static void Ensure()
    {
        if (Instance != null) return;
        var go = new GameObject("Runner View (runtime)");
        Instance = go.AddComponent<RunnerView>();
    }

    private void Start()
    {
        followCamera = FindFirstObjectByType<ClimbCameraController>(FindObjectsInactive.Include);
    }

    public void Apply(GameAvatar sample, float hostTime = 0f) => runner.Apply(sample, Time.unscaledTime, hostTime);

    private void LateUpdate()
    {
        runner.Follow(Time.deltaTime);
        runner.SetVisible(!Hidden);
        if (Hidden || runner.Root == null || followCamera == null) return;
        if (followed != runner.Root.transform)
        {
            followed = runner.Root.transform;
            followCamera.SetTarget(followed);
            // Some games drive their own camera and switch the follow camera off; here it watches.
            if (!followCamera.enabled) followCamera.enabled = true;
        }
    }

    // The player's name above the runner (the host when nobody from the web plays).
    private void OnGUI()
    {
        if (runner.Root == null || Hidden) return;
        // Not over the result screen.
        if (GameStageClient.Instance != null && GameStageClient.Instance.ResultShowing) return;
        // My turn, shown from the host's flight: I am the pilot.
        if (GameStageClient.Instance != null && GameStageClient.Instance.State != GameStageClient.Turn.None &&
            NameTag.HiddenForPilot) return;
        NaWaBaGUI.Begin();
        string name = string.IsNullOrEmpty(runner.Nickname) ? Loc.T("HOST") : runner.Nickname;
        NameTag.Draw(runner.Root.transform, name, NaWaBaUIArt.Gold);
    }

    private void OnDestroy()
    {
        runner.Destroy();
        if (Instance == this) Instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => Instance = null;
}
