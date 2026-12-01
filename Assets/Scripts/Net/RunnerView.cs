using UnityEngine;

// A game player's view of a stage (spec step 2, runner display): the runner's character from the
// host's runner_state (~30 Hz), drawn with RemoteAvatar, and the scene's follow camera on it
// (each player can still turn the camera, D5). Created per stage scene by GameClientSession.
// Hazards, doors and puzzles are not synced yet: they show as on this PC (later steps).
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

    public void Apply(GameAvatar sample) => runner.Apply(sample, Time.unscaledTime);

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
        Camera view = Camera.main;
        if (view == null || runner.Root == null || Hidden || NaWaBaSettings.IsOpen) return;
        NaWaBaGUI.Begin();
        Vector3 screen = view.WorldToScreenPoint(runner.Root.transform.position + Vector3.up * 2.2f);
        if (screen.z <= 0f || screen.z > 60f) return;
        Vector2 at = NaWaBaGUI.FromScreen(screen);
        string name = string.IsNullOrEmpty(runner.Nickname) ? Loc.T("HOST") : runner.Nickname;
        NaWaBaGUI.Label(new Rect(at.x - 110f, at.y - 16f, 220f, 32f), name, 18, NaWaBaUIArt.Gold);
    }

    private void OnDestroy()
    {
        runner.Destroy();
        if (Instance == this) Instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => Instance = null;
}
