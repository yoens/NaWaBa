using UnityEngine;

// A game player's PC in the river rapids (made by RiverVisualSync; the stage controller itself is
// off here): every frame it hands the local keys to RiverStageController.ClientUpdate, which steers
// the boat on this PC during its turn (no round trip on the keys) and otherwise follows the host's
// boat; the boat state goes to the host with the keys (GameStageClient.Vehicle). Runs late so the
// river camera has the last word over the follow camera.
[DefaultExecutionOrder(1000)]
public sealed class RiverRunnerDriver : MonoBehaviour
{
    public RiverStageController Stage { get; set; }

    private InputRouter input;

    private void Start()
    {
        input = FindFirstObjectByType<InputRouter>(FindObjectsInactive.Include);
        if (Stage != null) Stage.ClientBegin();
    }

    private void Update()
    {
        if (Stage == null) return;
        GameStageClient client = GameStageClient.Instance;
        bool myTurn = client != null && client.State == GameStageClient.Turn.Playing;
        Vector2 move = myTurn && input != null && input.isActiveAndEnabled
            ? Vector2.ClampMagnitude(input.ReadMove(), 1f) : Vector2.zero;
        Stage.ClientUpdate(Time.deltaTime, myTurn, move, client != null ? client.HalfRoundTrip : 0.05f);
        if (client != null)
        {
            client.LocalVehicle = Stage.RunnerDriving;
            client.Vehicle = Stage.RunnerBoat;
        }
    }

    private void LateUpdate()
    {
        if (Stage != null) Stage.ClientLateUpdate();
    }

    private void OnDestroy()
    {
        if (Stage != null) Stage.ClientEnd();
        GameStageClient client = GameStageClient.Instance;
        if (client != null)
        {
            client.LocalVehicle = false;
            client.Vehicle = null;
        }
    }
}
