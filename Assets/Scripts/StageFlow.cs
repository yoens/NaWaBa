using UnityEngine;
using UnityEngine.SceneManagement;

// Implemented by each stage controller so navigation can leave any stage safely.
public interface IStageFlow
{
    // Revoke remote control, unbind stage inputs and stop the simulation.
    void PrepareToLeave();
}

public static class StageSceneLoader
{
    private static bool loading;
    public static bool IsLoading => loading;
    public static string ContinuingFrom { get; private set; }

    // A result screen (REGION CLEAR: MAP / LOBBY buttons) is showing: the follow camera frees the
    // mouse and stops locking it on clicks, so the buttons can be clicked. Cleared by any load.
    public static bool ResultShowing { get; set; }

    // ---------- stage order (Resources/NaWaBaStages) ----------

    // First stage of a new run. Falls back to the given scene when there is no stage list.
    public static string FirstStage(string fallback)
    {
        NaWaBaStageList list = NaWaBaStageList.Instance;
        if (list != null && list.stages.Count > 0 && !string.IsNullOrEmpty(list.stages[0].sceneName))
            return list.stages[0].sceneName;
        return fallback;
    }

    // Stage after the current scene, or "" when the current scene is the last one of its
    // region (run ends: result screen, then the world map).
    // Without a stage list (or when the scene is not in it) the fallback is used.
    public static string NextStage(string currentScene, string fallback)
    {
        NaWaBaStageList list = NaWaBaStageList.Instance;
        int index = list != null ? list.IndexOf(currentScene) : -1;
        if (index < 0) return fallback;
        if (index + 1 >= list.stages.Count) return "";
        NaWaBaStageList.Stage next = list.stages[index + 1];
        return next != null && next.region == list.stages[index].region ? next.sceneName : "";
    }

    // ---------- world map (regions) ----------

    public const string MapScene = "WorldMap";

    // Call when the last stage of a region is cleared (nextScene = what NextStage returned).
    // Opens the next region on the world map. Does nothing when the run simply failed to load.
    public static void CompleteRegion(string currentScene, string nextScene)
    {
        if (!string.IsNullOrEmpty(nextScene)) return;
        NaWaBaStageList list = NaWaBaStageList.Instance;
        int region = list != null ? list.RegionOf(currentScene) : -1;
        if (region >= 0) WorldProgress.MarkCleared(region);
    }

    // Result screen "MAP" button. Falls back to the first stage when the map scene is missing.
    public static bool LoadMap(IStageFlow leaving, Object context, string fallbackFirstStage)
    {
        string target = CanLoad(MapScene) ? MapScene : FirstStage(fallbackFirstStage);
        return Load(target, leaving, context);
    }

    public static bool CanLoad(string sceneName) =>
        !string.IsNullOrWhiteSpace(sceneName) &&
        Application.CanStreamedLevelBeLoaded(sceneName);

    // carryControl: moving to the next stage of the same run. A participant who is playing
    // keeps their turn (new video + countdown in the next stage). Returning to the lobby or
    // starting a new game never carries control.
    public static bool Load(string sceneName, IStageFlow leaving, Object context, bool carryControl = false)
    {
        if (loading) return false;
        if (!CanLoad(sceneName))
        {
            Debug.LogError($"Build Profiles의 Scene List에 '{sceneName}' 씬을 추가해주세요.", context);
            return false;
        }

        loading = true;
        ContinuingFrom = carryControl ? SceneManager.GetActiveScene().name : null;
        // The result screen's IMGUI buttons (MAP / LOBBY) have no sound of their own.
        if (ResultShowing) NaWaBaAudio.Play(NaWaBaSfx.UiClick);
        ResultShowing = false;
        if (carryControl && GameSession.Mode == GameMode.Multiplayer)
        {
            RemoteInputGateway gateway = MultiplayerHostSession.Instance != null
                ? MultiplayerHostSession.Instance.Gateway : null;
            if (gateway != null) gateway.BeginStageCarry();
        }
        leaving?.PrepareToLeave();
        // The guests' video belongs to the session (NaWaBaRoomVideoHub) and keeps running.

        AsyncOperation operation = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
        if (operation == null)
        {
            loading = false;
            ContinuingFrom = null;
            return false;
        }
        operation.completed += _ => { loading = false; ContinuingFrom = null; };
        return true;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        loading = false;
        ContinuingFrom = null;
        ResultShowing = false;
    }
}
