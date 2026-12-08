using UnityEngine;
using UnityEngine.SceneManagement;

// 구름성 3 성문 시험 on game players' PCs: the lamps and the colour buttons. The host's tones and
// button clicks are played here too (multiplayer test 2026-12-09: a guest heard no button sounds):
// a button lighting up = its tone (the sequence shown and every press), going down = the click.
internal sealed class GateVisualSync : StageVisualSnapshot
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Install() => Register(Create);

    private static IStageVisualSync Create(Scene scene) =>
        SceneIndex.Get<GateStageController>(0)?.gameObject.scene == scene ? new GateVisualSync() : null;

    private bool applied;

    private GateVisualSync() : base('G')
    {
        foreach (MemoryLamp lamp in SceneIndex.All<MemoryLamp>())
            Flag(() => lamp.IsLit, lamp.SetOn);
        foreach (MemoryPlate plate in SceneIndex.All<MemoryPlate>())
        {
            MemoryPlate p = plate;
            Flag(() => p.IsLit, on =>
            {
                // Not for the state found on joining, only for changes after it.
                if (on && applied) NaWaBaAudio.PlayTone(p.Index);
                p.ShowLight(on);
            });
            Flag(() => p.ButtonDown, down => p.ShowPressed(down && applied));
        }
        // Last field: everything above has been shown once.
        Field(1, () => 0, _ => applied = true, refresh: true);
    }
}
