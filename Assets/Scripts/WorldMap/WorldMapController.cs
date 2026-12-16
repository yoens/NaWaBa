using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// World map (scene "WorldMap"): a small diorama of the regions. Single and multi player both
// come here from the lobby. The host picks an unlocked region (mouse click or arrows + Enter)
// and the run starts at that region's first stage. After a region's result screen the map
// opens again and plays the unlock of the next region once.
// Multiplayer: only the host chooses; web participants see the "map" status. Remote approval
// is blocked here (no stage, no video sender); the request list stays for the next stage.
public class WorldMapController : MonoBehaviour
{
    [SerializeField] private Camera mapCamera;
    [SerializeField] private Transform selectMarker;
    [SerializeField, Min(0.1f)] private float unlockDuration = 2.5f;
    [SerializeField] private string lobbySceneName = "Lobby";

    private const string MapStageId = "map";
    private const string MapStageName = "지도 · 지역 선택";

    private readonly List<WorldMapRegion> regions = new List<WorldMapRegion>();
    private NaWaBaStageList list;
    private RemoteInputGateway gateway;
    private int selected;
    private int unlockingRegion = -1;
    private float unlockWait;
    private bool loading, confirmReset;
    private Rect panelRect;
    private Camera islandCamera;
    private RenderTexture islandView;
    private RenderTexture islandEtching;
    private Material etchingMaterial;
    private Material islandMotion;
    private RenderTexture movingIsland;
    private float selectedAt;

    private bool Busy => loading || unlockingRegion >= 0;

    private void Start()
    {
        if (mapCamera == null) mapCamera = Camera.main;
        list = NaWaBaStageList.Instance;
        foreach (WorldMapRegion region in FindObjectsByType<WorldMapRegion>(FindObjectsSortMode.None))
            if (region.gameObject.scene == gameObject.scene) regions.Add(region);
        regions.Sort((a, b) => a.RegionIndex.CompareTo(b.RegionIndex));
        if (regions.Count == 0)
            Debug.LogError("WorldMapController: no WorldMapRegion. Run 'NaWaBa > 지도 만들기 (WorldMap)'.", this);
        if (list == null)
            Debug.LogError("WorldMapController: Resources/NaWaBaStages not found.", this);

        if (GameSession.Mode == GameMode.Multiplayer && MultiplayerHostSession.Instance != null)
            gateway = MultiplayerHostSession.Instance.Gateway;
        if (gateway != null)
        {
            gateway.AllowRemoteApproval = false;
            // A remote turn ends with the region (result screen); make sure nobody keeps it here.
            if (gateway.HasAuthority) gateway.ReclaimControl();
            gateway.ReportStage(MapStageId, MapStageName, "");
        }

        int justUnlocked = WorldProgress.ConsumeJustUnlocked();
        foreach (WorldMapRegion region in regions)
            region.ShowLocked(!WorldProgress.IsUnlocked(region.RegionIndex) || region.RegionIndex == justUnlocked);

        int focus = justUnlocked >= 0 ? justUnlocked
            : WorldProgress.LastRegion >= 0 ? WorldProgress.LastRegion : HighestPlayable();
        selected = Mathf.Max(0, regions.FindIndex(r => r.RegionIndex == focus));
        islandMotion = new Material(Resources.Load<Shader>("ChartIslandMotion"));
        movingIsland = new RenderTexture(320, 224, 0, RenderTextureFormat.ARGB32);
        selectedAt = Time.unscaledTime;
        if (justUnlocked >= 0 && selected < regions.Count && regions[selected].RegionIndex == justUnlocked)
        {
            unlockingRegion = justUnlocked;
            unlockWait = 0.8f;   // let the camera arrive first
        }

        if (mapCamera != null)
        {
            islandView = new RenderTexture(320, 256, 24) { name = "Chart island" };
            islandEtching = new RenderTexture(320, 256, 0, RenderTextureFormat.ARGB32);
            etchingMaterial = new Material(Resources.Load<Shader>("ChartEtching"));
            islandCamera = new GameObject("Chart island camera").AddComponent<Camera>();
            islandCamera.transform.SetParent(transform, false);
            islandCamera.CopyFrom(mapCamera);
            islandCamera.targetTexture = islandView;
            islandCamera.orthographic = true;
            islandCamera.orthographicSize = 5.8f;
            islandCamera.farClipPlane = 26f;
            islandCamera.clearFlags = CameraClearFlags.SolidColor;
            islandCamera.backgroundColor = VoyageChart.Paper;
            AimIslandCamera();
            mapCamera.cullingMask = 0;
            mapCamera.clearFlags = CameraClearFlags.SolidColor;
            mapCamera.backgroundColor = new Color(.85f,.79f,.66f);
        }
        if (selectMarker != null) selectMarker.gameObject.SetActive(false);
    }

    private void AimIslandCamera()
    {
        if (islandCamera == null || selected >= regions.Count) return;
        Vector3 focus = regions[selected].FocusPoint;
        islandCamera.transform.position = focus + new Vector3(4f, 9f, -15f);
        islandCamera.transform.LookAt(focus);
    }

    private void OnDestroy()
    {
        if (islandCamera != null) islandCamera.targetTexture = null;
        if (islandView != null) Destroy(islandView);
        if (islandEtching != null) Destroy(islandEtching);
        if (etchingMaterial != null) Destroy(etchingMaterial);
        if (islandMotion != null) Destroy(islandMotion);
        if (movingIsland != null) Destroy(movingIsland);
    }

    private void Update()
    {
        if (gateway != null) gateway.AllowRemoteApproval = false;
        float dt = Time.unscaledDeltaTime;
        if (loading) return;

        if (unlockingRegion >= 0)
        {
            UpdateUnlock(dt);
            return;
        }
        HandleInput();
    }

    // ---------- unlock ----------

    private void UpdateUnlock(float dt)
    {
        WorldMapRegion region = regions.Find(r => r.RegionIndex == unlockingRegion);
        bool skip = Keyboard.current != null &&
            (Keyboard.current.spaceKey.wasPressedThisFrame || Keyboard.current.escapeKey.wasPressedThisFrame);
        if (region == null)
        {
            unlockingRegion = -1;
            return;
        }
        if (unlockWait > 0f)
        {
            unlockWait -= dt;
            if (unlockWait <= 0f && !skip)
            {
                region.PlayUnlock(unlockDuration);
                NaWaBaAudio.Play(NaWaBaSfx.MapUnlock);
            }
            if (!skip) return;
        }
        if (skip) region.FinishUnlock();
        if (!region.IsAnimating)
        {
            region.ShowLocked(false);
            unlockingRegion = -1;
        }
    }

    // ---------- input ----------

    private void HandleInput()
    {
        if (NaWaBaSettings.IsOpen || GameSession.IsGamePlayer) return;
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.leftArrowKey.wasPressedThisFrame || keyboard.aKey.wasPressedThisFrame) Select(selected - 1);
            if (keyboard.rightArrowKey.wasPressedThisFrame || keyboard.dKey.wasPressedThisFrame) Select(selected + 1);
            if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame ||
                keyboard.spaceKey.wasPressedThisFrame)
                StartSelected();
        }

    }

    private void Select(int index)
    {
        if (regions.Count == 0) return;
        int before = selected;
        selected = Mathf.Clamp(index, 0, regions.Count - 1);
        if (selected != before)
        {
            selectedAt = Time.unscaledTime;
            AimIslandCamera();
            NaWaBaAudio.Play(NaWaBaSfx.UiMove);
        }
        confirmReset = false;
    }

    private void StartSelected()
    {
        if (Busy || selected >= regions.Count) return;
        int region = regions[selected].RegionIndex;
        string scene = PlayableScene(region);
        if (string.IsNullOrEmpty(scene))
        {
            NaWaBaAudio.Play(NaWaBaSfx.UiDeny);   // locked or coming soon
            return;
        }
        NaWaBaAudio.Play(NaWaBaSfx.UiClick);
        loading = true;
        WorldProgress.LastRegion = region;
        RunRecord.BeginRun();
        Debug.Log($"[WorldMap] start region {region} ({Title(region)}) at {scene}", this);
        if (!StageSceneLoader.Load(scene, null, this)) loading = false;
        else GraveShipArrival.RequestFromMap(scene);
    }

    private void ReturnToLobby()
    {
        if (Busy || !StageSceneLoader.CanLoad(lobbySceneName)) return;
        NaWaBaAudio.Play(NaWaBaSfx.UiBack);
        loading = true;
        if (!StageSceneLoader.Load(lobbySceneName, null, this)) loading = false;
    }

    // ---------- region info ----------

    private string PlayableScene(int region)
    {
        if (list == null || !WorldProgress.IsUnlocked(region) || region >= list.RegionCount) return "";
        string scene = list.FirstSceneOfRegion(region);
        return StageSceneLoader.CanLoad(scene) ? scene : "";
    }

    private int HighestPlayable()
    {
        int best = 0;
        foreach (WorldMapRegion region in regions)
            if (!string.IsNullOrEmpty(PlayableScene(region.RegionIndex))) best = region.RegionIndex;
        return best;
    }

    private string Title(int region) => Loc.T(
        list != null && region < list.RegionCount ? list.RegionTitle(region)
            : regions.Find(r => r.RegionIndex == region)?.FallbackTitle ?? "???");

    private string StateTag(int region)
    {
        if (!WorldProgress.IsUnlocked(region) || region == unlockingRegion) return "LOCKED";
        if (string.IsNullOrEmpty(PlayableScene(region))) return "COMING SOON";
        return WorldProgress.IsCleared(region) ? "CLEAR" : "OPEN";
    }

    private void OnGUI()
    {
        NaWaBaGUI.Begin();
        float w = VoyageChart.W, h = VoyageChart.H;

        GUI.matrix = Matrix4x4.Scale(Vector3.one * VoyageChart.Scale);
        VoyageChart.Draw(1f);
        if (selected < regions.Count)
            VoyageChart.DrawMovingIsland(regions[selected].RegionIndex, Time.unscaledTime - selectedAt, islandMotion, movingIsland);
        string mapTitle = Loc.T("NaWaBa · 탐험 지도");
        float titleWidth = Mathf.Min(w - 360f, Mathf.Max(360f, NaWaBaGUI.Measure(mapTitle, 30).x + 110f));
        var ribbon = new Rect((w - titleWidth) / 2f, 14f, titleWidth, 66f);
        NaWaBaGUI.Fill(new Rect(w * .5f - 84f, ribbon.yMax - 6f, 168f, 2f), VoyageChart.Red);
        NaWaBaGUI.Label(new Rect(ribbon.x, ribbon.y, ribbon.width, ribbon.height - NaWaBaUIArt.Depth), mapTitle, 30, VoyageChart.Ink, shadow: false);

        string difficulty = GameSession.Difficulty != null ? Loc.T(GameSession.Difficulty.DisplayName) : "-";
        string mode = Loc.T(GameSession.Mode == GameMode.Multiplayer ? "MULTI" : "SINGLE");
        string info = $"{mode} · {difficulty}";
        string server = gateway == null ? "" :
            Loc.F("Server: {0} / Room: {1} / Guests: {2} / Waiting: {3}",
                Loc.T(gateway.IsConnected ? "CONNECTED" : "DISCONNECTED"), gateway.RoomLabel,
                gateway.ParticipantCount, gateway.QueueCount);
        float infoWidth = Mathf.Max(NaWaBaGUI.Measure(info, 17).x, string.IsNullOrEmpty(server) ? 0f : NaWaBaGUI.Measure(server, 15, false).x) + 36f;
        var infoRect = new Rect(16f, 14f, infoWidth, string.IsNullOrEmpty(server) ? 46f : 70f);
        VoyageChart.Frame(infoRect);
        NaWaBaGUI.Label(new Rect(infoRect.x + 18f, infoRect.y + 8f, infoWidth - 36f, 26f), info, 17, VoyageChart.Ink, TextAnchor.MiddleLeft, shadow: false);
        if (!string.IsNullOrEmpty(server))
            NaWaBaGUI.Label(new Rect(infoRect.x + 18f, infoRect.y + 34f, infoWidth - 36f, 24f), server, 15,
                gateway.IsConnected ? VoyageChart.Ink : VoyageChart.Red, TextAnchor.MiddleLeft, false, false);

        DrawRegionLabels();

        if (unlockingRegion >= 0)
        {
            NaWaBaGUI.Label(new Rect(0,h*.15f,w,66),Loc.F("NEW REGION · {0}",Title(unlockingRegion)),32,VoyageChart.Red,shadow:false);
            NaWaBaGUI.Label(new Rect(0, h - 68f, w, 40f), Loc.T("SPACE: SKIP"), 18, VoyageChart.Ink, shadow: false);
            panelRect = Rect.zero;
            return;
        }
        DrawPanel();
    }

    private void DrawRegionLabels()
    {
        bool interactive = !Busy && !GameSession.IsGamePlayer && !NaWaBaSettings.IsOpen;
        for (int i = 0; i < regions.Count; i++)
        {
            int region = regions[i].RegionIndex;
            Vector2 port = VoyageChart.Port(region);
            float width = Mathf.Min(174f, VoyageChart.W * .133f);
            var label = new Rect(port.x-width/2f, port.y+VoyageChart.H*.048f, width, 48f);
            var hit = Rect.MinMaxRect(label.x, port.y-VoyageChart.H*.075f, label.xMax, label.yMax);
            if (interactive && GUI.Button(hit, GUIContent.none, GUIStyle.none))
            {
                if (selected == i) StartSelected();
                else Select(i);
            }
            bool chosen = selected == i;
            Color paper = new Color(.99f,.87f,.66f,.85f);
            Color ink = chosen ? VoyageChart.Red : VoyageChart.Ink;
            NaWaBaGUI.Fill(label, paper);
            if (chosen) NaWaBaGUI.Fill(new Rect(label.center.x - width*.27f,label.yMax-2,width*.54f,2),ink);
            NaWaBaGUI.Label(new Rect(label.x,label.y+1,width,27),Title(region),21,ink,shadow:false);
            NaWaBaGUI.Label(new Rect(label.x,label.y+27,width,18),Loc.T(StateTag(region)),13,ink,shadow:false);
            if (region == unlockingRegion && unlockWait <= 0f)
            {
                float pulse = Mathf.PingPong(Time.unscaledTime, .65f) / .65f;
                NaWaBaGUI.Fill(new Rect(label.x,label.yMax,width,3),new Color(.71f,.45f,.16f,pulse));
            }
        }
    }

    private void DrawPanel()
    {
        float w = VoyageChart.W, h = VoyageChart.H;
        float width = Mathf.Min(780f, w - 32f), height = 170f;
        panelRect = new Rect((w - width) / 2f, h - height - 20f, width, height);
        NaWaBaGUI.Label(new Rect(0, panelRect.y - 37f, w, 32f), Loc.T("←/→ 선택 · ENTER 시작 · 클릭으로도 선택"), 16, VoyageChart.Ink, shadow: false);
        VoyageChart.Frame(panelRect);
        if (selected >= regions.Count) return;

        int region = regions[selected].RegionIndex;
        string tag = StateTag(region);
        float textLeft = panelRect.x + 26;
        if (islandView != null && islandView.IsCreated())
        {
            if (Event.current.type == EventType.Repaint)
            {
                var previous = RenderTexture.active;
                Graphics.Blit(islandView, islandEtching, etchingMaterial);
                RenderTexture.active = previous;
                GUI.DrawTexture(new Rect(textLeft - 10, panelRect.y + 5, 106, 85), islandEtching);
            }
            textLeft += 106;
        }
        float textWidth = panelRect.xMax - textLeft - 26;
        NaWaBaGUI.Label(new Rect(textLeft, panelRect.y + 14, textWidth, 34), Title(region), 26, VoyageChart.Ink, TextAnchor.MiddleLeft, shadow: false);
        if (!string.IsNullOrEmpty(tag))
        {
            string shownTag = Loc.T(tag);
            float tw = NaWaBaGUI.Measure(shownTag, 14).x + 30f;
            var tagRect = new Rect(panelRect.xMax - 26f - tw, panelRect.y + 16f, tw, 32f);
            NaWaBaGUI.Fill(tagRect, tag == "LOCKED" ? VoyageChart.Red : VoyageChart.Ink);
            NaWaBaGUI.Label(new Rect(tagRect.x, tagRect.y, tagRect.width, tagRect.height - 5f), shownTag, 14, Color.white);
        }
        string line = list != null && region < list.RegionCount ? Loc.T(list.RegionDescription(region)) : "";
        if (tag == "LOCKED") line = Loc.T("앞 지역을 클리어하면 열립니다.");
        else if (tag == "COMING SOON") line = string.IsNullOrEmpty(line) ? Loc.T("준비 중인 지역입니다.") : Loc.F("{0} (coming soon)", line);
        else if (list != null) line = Loc.F("{0}  ·  {1} games", line, list.StageCountOfRegion(region));
        NaWaBaGUI.Label(new Rect(textLeft, panelRect.y + 52, textWidth, 26), line, 18, VoyageChart.Ink, TextAnchor.MiddleLeft, false, false);

        float y = panelRect.yMax - 72f, bw = (width - 52f - 32f) / 3f;
        float x0 = panelRect.x + 26f;
        bool playable = !string.IsNullOrEmpty(PlayableScene(region));
        bool canChoose = !Busy && !GameSession.IsGamePlayer && !NaWaBaSettings.IsOpen;
        GUI.enabled = playable && canChoose;
        if (VoyageChart.Button(new Rect(x0, y, bw, 52), Loc.T("START"), playable ? UITone.Success : UITone.Neutral, 22)) StartSelected();
        GUI.enabled = canChoose;
        if (VoyageChart.Button(new Rect(x0 + bw + 16f, y, bw, 52), Loc.T("LOBBY"), UITone.Neutral, 20)) ReturnToLobby();
        if (!confirmReset)
        {
            if (VoyageChart.Button(new Rect(x0 + (bw + 16f) * 2f, y, bw, 52), Loc.T("RESET MAP"), UITone.Neutral, 18))
            {
                NaWaBaAudio.Play(NaWaBaSfx.UiClick);
                confirmReset = true;
            }
        }
        else
        {
            float half = (bw - 8f) / 2f;
            if (VoyageChart.Button(new Rect(x0 + (bw + 16f) * 2f, y, half, 52), Loc.T("RESET!"), UITone.Danger, 18))
            {
                NaWaBaAudio.Play(NaWaBaSfx.Reset);
                WorldProgress.ResetAll();
                foreach (WorldMapRegion r in regions) r.ShowLocked(!WorldProgress.IsUnlocked(r.RegionIndex));
                Select(0);
            }
            if (VoyageChart.Button(new Rect(x0 + (bw + 16f) * 2f + half + 8f, y, half, 52), Loc.T("NO"), UITone.Neutral, 18))
            {
                NaWaBaAudio.Play(NaWaBaSfx.UiBack);
                confirmReset = false;
            }
        }
        GUI.enabled = true;
    }
}
