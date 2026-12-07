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
    [Tooltip("Marker that floats above the selected region (optional).")]
    [SerializeField] private Transform selectMarker;
    [SerializeField] private Vector3 viewOffset = new Vector3(0f, 9f, -12f);
    [SerializeField, Min(0.1f)] private float cameraSharpness = 3f;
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
        if (justUnlocked >= 0 && selected < regions.Count && regions[selected].RegionIndex == justUnlocked)
        {
            unlockingRegion = justUnlocked;
            unlockWait = 0.8f;   // let the camera arrive first
        }

        // Start from an overview of the whole map, then glide to the selected region.
        if (mapCamera != null && regions.Count > 0)
        {
            Vector3 center = Vector3.zero;
            foreach (WorldMapRegion region in regions) center += region.FocusPoint;
            center /= regions.Count;
            mapCamera.transform.position = center + viewOffset * 1.8f;
            mapCamera.transform.LookAt(center);
        }
    }

    private void Update()
    {
        if (gateway != null) gateway.AllowRemoteApproval = false;
        float dt = Time.unscaledDeltaTime;
        UpdateCamera(dt);
        UpdateMarker();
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
        if (NaWaBaSettings.IsOpen) return;
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.leftArrowKey.wasPressedThisFrame || keyboard.aKey.wasPressedThisFrame) Select(selected - 1);
            if (keyboard.rightArrowKey.wasPressedThisFrame || keyboard.dKey.wasPressedThisFrame) Select(selected + 1);
            if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame ||
                keyboard.spaceKey.wasPressedThisFrame)
                StartSelected();
        }

        Mouse mouse = Mouse.current;
        if (mouse == null || mapCamera == null || !mouse.leftButton.wasPressedThisFrame) return;
        Vector2 position = mouse.position.ReadValue();
        // IMGUI rects are measured from the top of the screen.
        if (panelRect.Contains(NaWaBaGUI.FromScreen(position)) || NaWaBaSettings.BlocksPointer(position)) return;
        if (!Physics.Raycast(mapCamera.ScreenPointToRay(position), out RaycastHit hit, 500f)) return;
        WorldMapRegion clicked = hit.collider.GetComponentInParent<WorldMapRegion>();
        if (clicked == null) return;
        int index = regions.IndexOf(clicked);
        if (index == selected) StartSelected();
        else Select(index);
    }

    private void Select(int index)
    {
        if (regions.Count == 0) return;
        int before = selected;
        selected = Mathf.Clamp(index, 0, regions.Count - 1);
        if (selected != before) NaWaBaAudio.Play(NaWaBaSfx.UiMove);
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

    // ---------- camera ----------

    private void UpdateCamera(float dt)
    {
        if (mapCamera == null || selected >= regions.Count) return;
        Vector3 target = regions[selected].FocusPoint;
        float k = 1f - Mathf.Exp(-cameraSharpness * dt);
        Transform cam = mapCamera.transform;
        cam.position = Vector3.Lerp(cam.position, target + viewOffset, k);
        Quaternion look = Quaternion.LookRotation(target - cam.position, Vector3.up);
        cam.rotation = Quaternion.Slerp(cam.rotation, look, k);
    }

    private void UpdateMarker()
    {
        if (selectMarker == null || selected >= regions.Count) return;
        float bob = Mathf.Sin(Time.unscaledTime * 3f) * 0.25f;
        selectMarker.position = regions[selected].LabelPoint + Vector3.up * (0.6f + bob);
        selectMarker.rotation = Quaternion.Euler(0f, Time.unscaledTime * 90f, 45f);
    }

    // ---------- screen ----------

    private void OnGUI()
    {
        NaWaBaGUI.Begin();
        float w = NaWaBaGUI.W, h = NaWaBaGUI.H;

        // Title ribbon and session info.
        string mapTitle = Loc.T("NaWaBa · 탐험 지도");
        float titleWidth = Mathf.Min(w - 360f, Mathf.Max(360f, NaWaBaGUI.Measure(mapTitle, 30).x + 110f));
        var ribbon = new Rect((w - titleWidth) / 2f, 14f, titleWidth, 66f);
        NaWaBaGUI.Panel(ribbon, UITone.Accent);
        NaWaBaGUI.Label(new Rect(ribbon.x, ribbon.y, ribbon.width, ribbon.height - NaWaBaUIArt.Depth), mapTitle, 30, Color.white);

        string difficulty = GameSession.Difficulty != null ? Loc.T(GameSession.Difficulty.DisplayName) : "-";
        string mode = Loc.T(GameSession.Mode == GameMode.Multiplayer ? "MULTI" : "SINGLE");
        string info = $"{mode} · {difficulty}";
        string server = gateway == null ? "" :
            Loc.F("Server: {0} / Room: {1} / Guests: {2} / Waiting: {3}",
                Loc.T(gateway.IsConnected ? "CONNECTED" : "DISCONNECTED"), gateway.RoomLabel,
                gateway.ParticipantCount, gateway.QueueCount);
        float infoWidth = Mathf.Max(NaWaBaGUI.Measure(info, 17).x, string.IsNullOrEmpty(server) ? 0f : NaWaBaGUI.Measure(server, 15, false).x) + 36f;
        var infoRect = new Rect(16f, 14f, infoWidth, string.IsNullOrEmpty(server) ? 46f : 70f);
        NaWaBaGUI.Panel(infoRect);
        NaWaBaGUI.Label(new Rect(infoRect.x + 18f, infoRect.y + 8f, infoWidth - 36f, 26f), info, 17, NaWaBaUIArt.Gold, TextAnchor.MiddleLeft);
        if (!string.IsNullOrEmpty(server))
            NaWaBaGUI.Label(new Rect(infoRect.x + 18f, infoRect.y + 34f, infoWidth - 36f, 24f), server, 15,
                gateway.IsConnected ? NaWaBaUIArt.SubText : NaWaBaUIArt.Bad, TextAnchor.MiddleLeft, false);

        DrawRegionLabels();

        if (unlockingRegion >= 0)
        {
            NaWaBaGUI.Banner(Loc.F("NEW REGION · {0}", Title(unlockingRegion)), UITone.Accent, h * 0.18f, 84f, 40);
            NaWaBaGUI.Hint("SPACE: SKIP", h - 64f);
            panelRect = Rect.zero;
            return;
        }
        DrawPanel();
    }

    private void DrawRegionLabels()
    {
        if (mapCamera == null) return;
        for (int i = 0; i < regions.Count; i++)
        {
            Vector3 screen = mapCamera.WorldToScreenPoint(regions[i].LabelPoint);
            if (screen.z <= 0f) continue;
            int region = regions[i].RegionIndex;
            Vector2 at = NaWaBaGUI.FromScreen(screen);
            string title = Title(region), tag = StateTag(region), shownTag = Loc.T(tag);
            bool chosen = i == selected;
            float width = Mathf.Max(NaWaBaGUI.Measure(title, 20).x, NaWaBaGUI.Measure(shownTag, 13).x) + 44f;
            var rect = new Rect(at.x - width / 2f, at.y - 62f, width, 56f);
            UITone tone = chosen ? UITone.Primary : UITone.Panel;
            NaWaBaGUI.Panel(rect, tone);
            NaWaBaGUI.Label(new Rect(rect.x, rect.y + 5f, rect.width, 26f), title, 20, Color.white);
            Color tagColor = tag == "LOCKED" ? NaWaBaUIArt.Bad : tag == "COMING SOON" ? NaWaBaUIArt.SubText : NaWaBaUIArt.Gold;
            NaWaBaGUI.Label(new Rect(rect.x, rect.y + 29f, rect.width, 18f), shownTag, 13, chosen ? Color.white : tagColor);
        }
    }

    private void DrawPanel()
    {
        float w = NaWaBaGUI.W, h = NaWaBaGUI.H;
        float width = Mathf.Min(780f, w - 32f), height = 170f;
        panelRect = new Rect((w - width) / 2f, h - height - 20f, width, height);
        NaWaBaGUI.Hint("←/→ 선택 · ENTER 시작 · 클릭으로도 선택", panelRect.y - 50f);
        NaWaBaGUI.Panel(panelRect);
        if (selected >= regions.Count) return;

        int region = regions[selected].RegionIndex;
        string tag = StateTag(region);
        NaWaBaGUI.Label(new Rect(panelRect.x + 26, panelRect.y + 14, width - 52, 34), Title(region), 26, NaWaBaUIArt.Gold, TextAnchor.MiddleLeft);
        if (!string.IsNullOrEmpty(tag))
        {
            string shownTag = Loc.T(tag);
            float tw = NaWaBaGUI.Measure(shownTag, 14).x + 30f;
            var tagRect = new Rect(panelRect.xMax - 26f - tw, panelRect.y + 16f, tw, 32f);
            NaWaBaGUI.Panel(tagRect, tag == "LOCKED" ? UITone.Danger : tag == "COMING SOON" ? UITone.Neutral : UITone.Success);
            NaWaBaGUI.Label(new Rect(tagRect.x, tagRect.y, tagRect.width, tagRect.height - 5f), shownTag, 14, Color.white);
        }
        string line = list != null && region < list.RegionCount ? Loc.T(list.RegionDescription(region)) : "";
        if (tag == "LOCKED") line = Loc.T("앞 지역을 클리어하면 열립니다.");
        else if (tag == "COMING SOON") line = string.IsNullOrEmpty(line) ? Loc.T("준비 중인 지역입니다.") : Loc.F("{0} (coming soon)", line);
        else if (list != null) line = Loc.F("{0}  ·  {1} games", line, list.StageCountOfRegion(region));
        NaWaBaGUI.Label(new Rect(panelRect.x + 26, panelRect.y + 52, width - 52, 26), line, 18, NaWaBaUIArt.Text, TextAnchor.MiddleLeft, false);

        float y = panelRect.yMax - 72f, bw = (width - 52f - 32f) / 3f;
        float x0 = panelRect.x + 26f;
        bool playable = !string.IsNullOrEmpty(PlayableScene(region));
        GUI.enabled = playable && !Busy;
        if (NaWaBaGUI.Button(new Rect(x0, y, bw, 52), Loc.T("START"), playable ? UITone.Success : UITone.Neutral, 22)) StartSelected();
        GUI.enabled = !Busy;
        if (NaWaBaGUI.Button(new Rect(x0 + bw + 16f, y, bw, 52), Loc.T("LOBBY"), UITone.Neutral, 20)) ReturnToLobby();
        if (!confirmReset)
        {
            if (NaWaBaGUI.Button(new Rect(x0 + (bw + 16f) * 2f, y, bw, 52), Loc.T("RESET MAP"), UITone.Neutral, 18))
            {
                NaWaBaAudio.Play(NaWaBaSfx.UiClick);
                confirmReset = true;
            }
        }
        else
        {
            float half = (bw - 8f) / 2f;
            if (NaWaBaGUI.Button(new Rect(x0 + (bw + 16f) * 2f, y, half, 52), Loc.T("RESET!"), UITone.Danger, 18))
            {
                NaWaBaAudio.Play(NaWaBaSfx.Reset);
                WorldProgress.ResetAll();
                foreach (WorldMapRegion r in regions) r.ShowLocked(!WorldProgress.IsUnlocked(r.RegionIndex));
                Select(0);
            }
            if (NaWaBaGUI.Button(new Rect(x0 + (bw + 16f) * 2f + half + 8f, y, half, 52), Loc.T("NO"), UITone.Neutral, 18))
            {
                NaWaBaAudio.Play(NaWaBaSfx.UiBack);
                confirmReset = false;
            }
        }
        GUI.enabled = true;
    }
}
