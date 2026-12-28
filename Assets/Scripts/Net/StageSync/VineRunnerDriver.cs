using UnityEngine;

// A game player's PC in the vine canyon (made by VineVisualSync; the stage controller itself is off
// here): during this PC's turn it hands the local keys to VineStageController.ClientUpdate, which
// catches, swings, lets go and flies on this PC (no round trip on the keys, 2026-12-18 guest play
// "slow on the vines"); the vine state goes to the host with the keys and the pose
// (GameStageClient.Vine). Runs after GameStageClient (which may show / hide the local character).
[DefaultExecutionOrder(100)]
public sealed class VineRunnerDriver : MonoBehaviour
{
    public VineStageController Stage { get; set; }

    private InputRouter input;
    private GameStageClient listening;

    private void Start()
    {
        input = FindFirstObjectByType<InputRouter>(FindObjectsInactive.Include);
        if (Stage != null) Stage.ClientBegin();
    }

    private void Update()
    {
        if (Stage == null) return;
        GameStageClient client = GameStageClient.Instance;
        if (client != listening)
        {
            if (listening != null) listening.LocalTeleporting -= Stage.ClientTeleporting;
            listening = client;
            if (listening != null) listening.LocalTeleporting += Stage.ClientTeleporting;
        }
        bool myTurn = client != null && client.State == GameStageClient.Turn.Playing;
        bool active = myTurn && input != null && input.isActiveAndEnabled;
        Vector2 move = active ? Vector2.ClampMagnitude(input.ReadMove(), 1f) : Vector2.zero;
        bool jump = active && input.ConsumeJump();
        Stage.ClientUpdate(Time.deltaTime, myTurn, client != null && client.HostMoves, move, jump);
        if (client != null) client.Vine = Stage.RunnerVine;
    }

    private void OnDestroy()
    {
        if (listening != null && Stage != null) listening.LocalTeleporting -= Stage.ClientTeleporting;
        if (Stage != null) Stage.ClientEnd();
        GameStageClient client = GameStageClient.Instance;
        if (client != null) client.Vine = null;
    }
}
