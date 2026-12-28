using UnityEngine;
using UnityEngine.SceneManagement;

// 우주 2 중력 전환실 on game players' PCs: each room's orientation (so its walls, blocks, pads and
// buttons are where the host's are, also mid-turn - turned and slid smoothly between the ~20 Hz
// steps, GravityRoom.ShowRemote*), its crates and its two doors. Pads and buttons
// light themselves (GravityRoom). The runner's PC walks in the same room; while it turns the host
// moves the character (runner_state free = false).
internal sealed class SpaceGravityVisualSync : StageVisualSnapshot
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Install() => Register(Create);

    private static IStageVisualSync Create(Scene scene) =>
        SceneIndex.Get<SpaceGravityStageController>(0)?.gameObject.scene == scene ? new SpaceGravityVisualSync() : null;

    private SpaceGravityVisualSync() : base('G')
    {
        var stage = SceneIndex.Get<SpaceGravityStageController>(0);
        Field(100, () => Mathf.RoundToInt(stage.EvaOpen * 100f), n => stage.ShowEvaDoor(n / 100f, HasPrevious));
        foreach (StationHatch hatch in SceneIndex.All<StationHatch>())
            Field(100, () => Mathf.RoundToInt(hatch.Fraction * 100f), n => hatch.SetFraction(n / 100f, HasPrevious));
        foreach (GravityRoom room in SceneIndex.All<GravityRoom>())
        {
            GravityRoom r = room;
            // The orientation quaternion, each part in thousandths (-1 .. 1), shown every time (refresh)
            // and applied together at the last part.
            var parts = new float[4];
            for (int k = 0; k < 4; k++)
            {
                int part = k;
                Field(2000, () => Mathf.Clamp(Mathf.RoundToInt((Part(r.Orientation, part) + 1f) * 1000f), 0, 2000), n =>
                {
                    parts[part] = n / 1000f - 1f;
                    if (part == 3) r.ShowRemoteOrientation(Normalised(new Quaternion(parts[0], parts[1], parts[2], parts[3])));
                }, refresh: true);
            }
            Flag(() => r.EntryOpen, open => r.SetDoors(open, r.ExitOpen));
            Flag(() => r.ExitOpen, open => r.SetDoors(r.EntryOpen, open));
            for (int c = 0; c < r.Crates.Length; c++)
            {
                Transform crate = r.Crates[c];
                if (crate == null) continue;
                int index = c;
                // Room space, centimetres from -10 m; slid to here smoothly (GravityRoom).
                Field(2000, () => Cm(crate.localPosition.x), n => r.ShowRemoteCrate(index, 0, n / 100f - 10f));
                Field(2000, () => Cm(crate.localPosition.y), n => r.ShowRemoteCrate(index, 1, n / 100f - 10f));
                Field(2000, () => Cm(crate.localPosition.z), n => r.ShowRemoteCrate(index, 2, n / 100f - 10f));
            }
        }
    }

    private static float Part(Quaternion q, int i) => i == 0 ? q.x : i == 1 ? q.y : i == 2 ? q.z : q.w;

    private static Quaternion Normalised(Quaternion q)
    {
        float m = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
        return m < 0.001f ? Quaternion.identity : new Quaternion(q.x / m, q.y / m, q.z / m, q.w / m);
    }

    private static int Cm(float metres) => Mathf.Clamp(Mathf.RoundToInt((metres + 10f) * 100f), 0, 2000);
}
