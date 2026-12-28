using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// Fixed-width unsigned fields in SceneIndex order. Validate the whole snapshot before displaying it.
internal abstract class StageVisualSnapshot : IStageVisualSync
{
    private const string Digits = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz-_";
    private readonly List<(Func<int> read, Action<int> show, int max, int width, bool refresh)> fields = new();
    private readonly char tag;
    private int length = 1;
    private char[] buffer;
    private string previous;
    protected bool HasPrevious => previous != null;

    protected StageVisualSnapshot(char tag) => this.tag = tag;

    protected static void Register(Func<Scene, IStageVisualSync> factory)
    {
        StageVisualSync.Factories.Remove(factory);
        StageVisualSync.Factories.Add(factory);
    }

    // Stop autonomous puzzle updates before Start, even while waiting for the first world message.
    protected static void UseHostRules<T>() where T : MonoBehaviour
    {
        SceneManager.sceneLoaded -= DisableClientRules<T>;
        SceneManager.sceneLoaded += DisableClientRules<T>;
    }

    private static void DisableClientRules<T>(Scene scene, LoadSceneMode mode) where T : MonoBehaviour
    {
        if (!GameSession.IsGamePlayer) return;
        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (T rule in root.GetComponentsInChildren<T>(true)) rule.enabled = false;
    }

    protected void Field(int max, Func<int> read, Action<int> show, bool refresh = false)
    {
        int width = 1;
        for (int n = max; n >= 64; n >>= 6) width++;
        fields.Add((read, show, max, width, refresh));
        length += width;
    }

    protected void Flag(Func<bool> read, Action<bool> show) =>
        Field(1, () => read() ? 1 : 0, n => show(n != 0));

    protected void AddStoneDoors()
    {
        foreach (RuinDoor door in SceneIndex.All<RuinDoor>())
            Flag(() => door.IsOpen, door.ShowOpen);
    }

    protected void AddTreasureReturn(ForestStageBase stage)
    {
        TreasureChestFx chest = stage.ReturnChest;
        if (chest == null) return;
        TreasureReturnShot shot = null;
        Flag(() => chest.IsOpen, open => { if (open) chest.Open(); });
        Field(TreasureReturnShot.LastFrame, () => stage.ReturnFrame, frame =>
        {
            if (frame == 0) return;
            if (shot == null)
                shot = TreasureReturnShot.Begin(SceneIndex.Get<ClimbCameraController>(0),
                    SceneIndex.Get<ClimbActorController>(0), chest, false);
            if (shot != null) shot.ShowFrame(frame);
        });
    }

    public string Capture()
    {
        buffer ??= new char[length];
        buffer[0] = tag;
        int offset = 1;
        foreach (var field in fields)
        {
            int value = field.read();
            for (int i = 0; i < field.width; i++, value >>= 6)
                buffer[offset++] = Digits[value & 63];
        }
        return new string(buffer);
    }

    // true = show every field this time, also unchanged ones (e.g. after this PC drew some itself).
    protected virtual bool ShowEverything => false;

    public void Apply(string state)
    {
        if (state == null || state.Length != length || state[0] != tag) return;
        bool all = ShowEverything;
        if (state == previous && !all) return;
        int offset = 1;
        foreach (var field in fields)
        {
            int value = Decode(state, offset, field.width);
            if (value < 0 || value > field.max) return;
            offset += field.width;
        }
        offset = 1;
        foreach (var field in fields)
        {
            if (all || previous == null || field.refresh ||
                string.CompareOrdinal(previous, offset, state, offset, field.width) != 0)
                field.show(Decode(state, offset, field.width));
            offset += field.width;
        }
        previous = state;
    }

    private static int Decode(string state, int offset, int width)
    {
        int result = 0;
        for (int i = 0; i < width; i++)
        {
            int digit = Digits.IndexOf(state[offset + i]);
            if (digit < 0) return -1;
            result |= digit << (6 * i);
        }
        return result;
    }
}
