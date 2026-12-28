using UnityEngine;
using UnityEngine.SceneManagement;

// 도시 3 거짓 거울: which mirror is true and how the other three are wrong, the falling floor panel and the mirror glow,
// so a game player's PC (its FalseMirrorRoom reflects the runner it shows) sees the same room.
// The room component is not switched off there: it only draws, the rules are the host's.
internal sealed class FalseMirrorVisualSync : StageVisualSnapshot
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Install() => Register(Create);

    private static IStageVisualSync Create(Scene scene) =>
        SceneIndex.Get<FalseMirrorRoom>(0)?.gameObject.scene == scene ? new FalseMirrorVisualSync() : null;

    private FalseMirrorVisualSync() : base('F')
    {
        FalseMirrorRoom room = SceneIndex.Get<FalseMirrorRoom>(0);
        if (room == null) return;
        Field(3, () => room.TrueWall, n => room.SetTrueWall(n));
        for (int i = 0; i < 4; i++)
        {
            int wall = i;
            Field(FalseMirrorRoom.AnomalyCount - 1, () => (int)room.KindOf(wall), n => room.SetKind(wall, (FalseMirrorRoom.Anomaly)n));
        }
        Field(40, () => Mathf.Clamp(Mathf.RoundToInt(room.DelaySeconds * 10f), 0, 40), n => room.DelaySeconds = n / 10f);
        Field(4, () => room.TrapWall + 1, n => room.TrapWall = n - 1);
        Field(255, () => Mathf.RoundToInt(Mathf.Clamp01(room.TrapOpen) * 255f), n => room.TrapOpen = n / 255f);
        Field(4, () => room.GlowWall + 1, n =>
        {
            room.GlowWall = n - 1;
            // The host opens the true mirror's glass while the runner walks through: open here too,
            // or the following camera is pushed to the dark side of the glass.
            for (int i = 0; i < 4; i++) room.SetGlassSolid(i, i != room.GlowWall || i != room.TrueWall);
        });
        Field(255, () => Mathf.RoundToInt(Mathf.Clamp01(room.Glow) * 255f), n => room.Glow = n / 255f);
    }
}
