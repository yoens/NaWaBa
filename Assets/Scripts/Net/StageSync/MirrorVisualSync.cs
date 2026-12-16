using UnityEngine;
using UnityEngine.SceneManagement;

internal sealed class MirrorVisualSync : StageVisualSnapshot, IClientHud
{
    private readonly MirrorStageController stage;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Install()
    {
        Register(Create);
        UseHostRules<MirrorRoom>();
    }

    private static IStageVisualSync Create(Scene scene) =>
        SceneIndex.Get<MirrorStageController>(0)?.gameObject.scene == scene ? new MirrorVisualSync() : null;

    private MirrorVisualSync() : base('M')
    {
        stage = SceneIndex.Get<MirrorStageController>(0);
        foreach (MirrorRoom room in SceneIndex.All<MirrorRoom>())
        {
            int size = room.Size;
            foreach (MirrorPiece piece in room.Pieces)
            {
                Field(size * size * 2 - 1,
                    () => (piece.Cell.y * size + piece.Cell.x) * 2 + (piece.Slash ? 1 : 0),
                    n =>
                    {
                        int cell = n / 2;
                        piece.MoveTo(new Vector2Int(cell % size, cell / size), false);
                        piece.SetSlash((n & 1) != 0, false);
                    });
            }
            // Re-trace after any piece changes, even if the door hasn't moved.
            Field(511, () => Mathf.RoundToInt(room.DoorProgress * 255f) * 2 + (room.Solved ? 1 : 0),
                n => room.ShowRoom((n & 1) != 0, (n / 2) / 255f), refresh: true);
        }
        foreach (MirrorResetPlate plate in SceneIndex.All<MirrorResetPlate>())
            Flag(() => plate.Pressed, plate.ShowPressed);
        // "LIGHT HERE" over the crystal of the room being played (drawn with this PC's camera).
        if (stage != null) Flag(() => stage.TargetMarkerShown, shown => stage.ClientTargetMarker = shown);
        var treasure = SceneIndex.Get<MirrorTreasure>(0);
        TreasureReturnShot shot = null;
        Flag(() => treasure != null && treasure.IsOpen, open => { if (open && treasure != null) treasure.Open(); });
        Field(TreasureReturnShot.LastFrame, () => stage.ReturnFrame, frame =>
        {
            if (frame == 0 || treasure == null) return;
            if (shot == null)
                shot = TreasureReturnShot.Begin(SceneIndex.Get<ClimbCameraController>(0),
                    SceneIndex.Get<ClimbActorController>(0), treasure.GetComponent<TreasureChestFx>(), false, leaveCave: true);
            if (shot != null) shot.ShowFrame(frame);
        });
    }

    public void DrawClientHud()
    {
        if (stage != null) stage.DrawClientTargetMarker();
    }

    public bool ReplacesRelayedHud => false;
}
