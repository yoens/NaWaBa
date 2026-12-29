using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Everyone can chart a route. Only the host starts it or changes saved data.
public partial class WorldMapController : MonoBehaviour
{
    [SerializeField] private Camera mapCamera;
    [SerializeField] private Transform selectMarker;
    [SerializeField, Min(0.1f)] private float unlockDuration = 2.5f;
    [SerializeField] private string lobbySceneName = "Lobby";

    // Table view (the map since 2026-12-16, set by "NaWaBa/지도 탁자 적용 (WorldMap)"): the 3D islands float
    // over a parchment chart on the sky ship's chart table and a miniature of the ship flies to the chosen one.
    // Off = the old painted voyage chart (Resources/VoyageChart).
    [Header("Table view")]
    [SerializeField] private bool tableView;
    [SerializeField] private Transform tableShip;
    [SerializeField] private Vector3 tableCameraOffset = new Vector3(0f, 19f, -25f);
    [SerializeField] private Vector3 tableShipOffset = new Vector3(-6.4f, 1.2f, -2.6f);
    [SerializeField, Min(0f)] private float tableLift = 0.7f;
    [Tooltip("The parchment on the table (found by the name \"Parchment\" when empty). Opening: table -> map unfolds -> islands.")]
    [SerializeField] private Renderer tablePaper;

    private const string MapStageId = "map";
    private const string MapStageName = "지도 · 지역 선택";

    private readonly List<WorldMapRegion> regions = new List<WorldMapRegion>();
    private NaWaBaStageList list;
    private RemoteInputGateway gateway;
    private int selected;
    private string navigator = "";
    private string[] hostRecords;   // game player's PC: the host's island records
    private GameChart pending;

    // Every island is played from its first game (2026-12-29: no choosing a game).
    private int Index => list == null || selected >= regions.Count ? -1 :
        list.stages.FindIndex(x => x.region == regions[selected].RegionIndex);

    public void Publish(string peer = null)
    {
        var host = GameHostNet.Instance;
        if (host == null || Index < 0 || !host.AnyoneInStage) return;
        var chart = host.Stamp(new GameChart { index = Index, navigator = navigator,
            records = string.Join("|", regions.ConvertAll(r => IslandRecords.Raw(r.RegionIndex))) });
        if (atSea) WriteVoyage(chart);
        if (peer == null) host.Transport.Broadcast(chart.ToJson(), MessageClass.Reliable);
        else host.Transport.Send(peer, chart.ToJson(), MessageClass.Reliable);
    }

    public void Receive(GameChart chart)
    {
        if (atSea) ReadVoyage(chart);
        if (!string.IsNullOrEmpty(chart.records)) pending = chart;
    }

    public void Propose(int index, string name)
    {
        if (Busy || list == null || index < 0 || index >= list.stages.Count) return;
        var stage = list.stages[index];
        int island = regions.FindIndex(r => r.RegionIndex == stage.region);
        if (island < 0 || (atSea && !Known(island)) || !StageSceneLoader.CanLoad(stage.sceneName)) return;
        Select(island, false);
        navigator = name;
        if (!GameSession.IsGamePlayer) Publish();
    }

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
    private Vector3[] islandBase;
    private float[] islandLift;
    private Vector3 shipFrom;
    private float shipTravel = 1f;
    private readonly List<Rect> labelHits = new List<Rect>();
    private const float ShipFlight = 1.1f;

    private bool Busy => loading || unlockingRegion >= 0 || Introducing;

    // Opening of the table map (seconds): the table fades in from the lobby's dark, the folded map drops
    // on it and opens out, then the islands rise left to right, the ship flies in and the UI fades in.
    private const float PaperDrop = 0.35f, PaperOpen = 0.8f, PaperTime = 1.0f;
    private const float IslandsStart = 1.75f, IslandStep = 0.12f, IslandGrow = 0.45f;
    private const float ShipStart = 2.2f, CameraHandoff = 1.85f, IntroEnd = 3.0f, UiFade = 0.4f;
    private const int PaperPanels = 8;
    private const float PaperFoldAngle = 70f;
    private float intro = -1f;
    private bool introSound;
    private Transform paperFold;
    private Transform[] paperStrips;
    private Mesh[] stripMeshes;
    private Vector3 paperCenter, overviewEye;
    private float paperWidth;
    private GameObject routesRoot;
    private readonly List<GameObject> paperProps = new List<GameObject>();
    private Vector3[] islandScale;
    private bool Introducing => intro >= 0f && intro < IntroEnd;
    private float UiAlpha => intro < 0f ? 1f : Mathf.Clamp01((intro - (IntroEnd - UiFade)) / UiFade);

    private void Start()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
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
            : WorldProgress.LastRegion >= 0 ? WorldProgress.LastRegion : 0;
        selected = Mathf.Max(0, regions.FindIndex(r => r.RegionIndex == focus));
        selectedAt = Time.unscaledTime;
        if (tableView && tableShip != null && mapCamera != null && regions.Count >= 5)
        {
            BeginVoyage();
            Publish();
            return;
        }
        Publish();
        if (justUnlocked >= 0 && selected < regions.Count && regions[selected].RegionIndex == justUnlocked)
        {
            unlockingRegion = justUnlocked;
            unlockWait = 0.8f;   // let the camera arrive first
        }

        if (tableView) SetUpTable();
        else if (mapCamera != null)
        {
            islandMotion = new Material(Resources.Load<Shader>("ChartIslandMotion"));
            movingIsland = new RenderTexture(320, 224, 0, RenderTextureFormat.ARGB32);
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
        if (atSea) EndVoyage();
        if (islandCamera != null) islandCamera.targetTexture = null;
        if (islandView != null) Destroy(islandView);
        if (islandEtching != null) Destroy(islandEtching);
        if (etchingMaterial != null) Destroy(etchingMaterial);
        if (islandMotion != null) Destroy(islandMotion);
        if (movingIsland != null) Destroy(movingIsland);
        if (stripMeshes != null) foreach (Mesh mesh in stripMeshes) if (mesh != null) Destroy(mesh);
    }

    private void Update()
    {
        if (gateway != null) gateway.AllowRemoteApproval = false;
        float dt = Time.unscaledDeltaTime;
        // A key or click that skips the opening must not also choose or start a region.
        if (atSea)
        {
            if (pending != null)
            {
                hostRecords = pending.records.Split('|');
                Propose(pending.index, pending.navigator);
                pending = null;
            }
            if (!loading) TickVoyage(dt);
            return;
        }
        bool opening = Introducing;
        if (tableView)
        {
            if (opening) UpdateIntro(dt);
            UpdateTable(dt);
        }
        if (loading || opening) return;

        if (unlockingRegion >= 0)
        {
            UpdateUnlock(dt);
            return;
        }
        if (pending != null)
        {
            hostRecords = pending.records.Split('|');
            Propose(pending.index, pending.navigator);
            pending = null;
        }
        HandleInput();
    }

    // ---------- table view ----------

    private void SetUpTable()
    {
        islandBase = new Vector3[regions.Count];
        islandLift = new float[regions.Count];
        for (int i = 0; i < regions.Count; i++) islandBase[i] = regions[i].transform.position;
        if (mapCamera != null && selected < regions.Count)
        {
            TablePose(out Vector3 eye, out Quaternion look);
            mapCamera.transform.SetPositionAndRotation(eye, look);
        }
        if (tableShip != null && selected < regions.Count)
            tableShip.SetPositionAndRotation(ShipSpot(selected), Quaternion.Euler(0f, 90f, 0f));
        BeginIntro();
    }

    private Vector3 TableFocus => islandBase[selected] + Vector3.up * 1.2f;

    private void TablePose(out Vector3 eye, out Quaternion look)
    {
        eye = TableFocus + tableCameraOffset;
        // Aim below the island so it sits above the bottom panel.
        look = Quaternion.LookRotation(TableFocus + Vector3.down * 3f - eye);
    }

    private Vector3 ShipSpot(int index) =>
        islandBase[index] + tableShipOffset + Vector3.up * (islandLift != null ? islandLift[index] : 0f);

    private void UpdateTable(float dt)
    {
        if (islandBase == null || regions.Count == 0) return;
        float time = Time.unscaledTime;
        float ease = 1f - Mathf.Exp(-5f * dt);
        for (int i = 0; i < regions.Count; i++)
        {
            islandLift[i] = Mathf.Lerp(islandLift[i], i == selected ? tableLift : 0f, ease);
            float bob = Mathf.Sin(time * 0.9f + i * 1.7f) * 0.12f;
            regions[i].transform.position = islandBase[i] + Vector3.up * (islandLift[i] + bob);
        }
        if (mapCamera != null && Introducing && intro < CameraHandoff)
        {
            // Looking over the whole table, coming down a little while it fades in.
            float down = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(intro / 1.3f));
            Vector3 eye = overviewEye + new Vector3(0f, 18f, -10f) * (1f - down);
            mapCamera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(paperCenter + Vector3.forward * 2f - eye));
        }
        else if (mapCamera != null)
        {
            TablePose(out Vector3 eye, out Quaternion look);
            float follow = 1f - Mathf.Exp(-3.2f * dt);
            mapCamera.transform.SetPositionAndRotation(Vector3.Lerp(mapCamera.transform.position, eye, follow),
                Quaternion.Slerp(mapCamera.transform.rotation, look, follow));
        }
        if (tableShip == null) return;

        Vector3 target = ShipSpot(selected);
        Vector3 heading = Vector3.right;
        Vector3 position;
        if (shipTravel < 1f)
        {
            shipTravel = Mathf.Min(1f, shipTravel + dt / ShipFlight);
            float k = Mathf.SmoothStep(0f, 1f, shipTravel);
            Vector3 mid = (shipFrom + target) * 0.5f + Vector3.up * (2.5f + Vector3.Distance(shipFrom, target) * 0.08f);
            position = Vector3.Lerp(Vector3.Lerp(shipFrom, mid, k), Vector3.Lerp(mid, target, k), k);
            Vector3 travel = Vector3.Lerp(mid - shipFrom, target - mid, k);
            travel.y = 0f;
            if (travel.sqrMagnitude > 0.001f) heading = travel.normalized;
        }
        else position = target + Vector3.up * Mathf.Sin(time * 1.3f) * 0.18f;

        float bank = shipTravel < 1f ? Mathf.Sin(shipTravel * Mathf.PI) * -8f * Mathf.Sign(heading.x) : Mathf.Sin(time * 0.8f) * 2f;
        Quaternion want = Quaternion.LookRotation(heading) * Quaternion.Euler(0f, 0f, bank);
        tableShip.SetPositionAndRotation(position, Quaternion.Slerp(tableShip.rotation, want, 1f - Mathf.Exp(-6f * dt)));
    }

    // ---------- opening ----------

    private void BeginIntro()
    {
        if (tablePaper == null)
        {
            GameObject found = GameObject.Find("Parchment");
            if (found != null) tablePaper = found.GetComponent<Renderer>();
        }
        if (tablePaper == null) return;
        Transform sheet = tablePaper.transform;
        paperCenter = sheet.position;
        paperWidth = sheet.lossyScale.x;
        float depth = sheet.lossyScale.y;
        float distance = paperWidth * 0.5f / Mathf.Tan(Mathf.Atan(Mathf.Tan(20f * Mathf.Deg2Rad) * 1.78f)) * 1.05f;
        overviewEye = paperCenter + new Vector3(0f, 0.82f, -0.57f) * distance;

        Transform table = sheet.parent;
        Transform routes = table != null ? table.Find("Routes") : null;
        routesRoot = routes != null ? routes.gameObject : null;
        Transform props = table != null ? table.Find("Props") : null;
        if (props != null)
            foreach (Transform prop in props)
                if (prop.name == "Paper weight" || prop.name == "Weight knob" || prop.name == "Compass") paperProps.Add(prop.gameObject);

        // The folded map: panels that open like an accordion, each showing its slice of the parchment.
        paperFold = new GameObject("Paper fold (opening)").transform;
        paperFold.SetParent(transform, false);
        paperStrips = new Transform[PaperPanels];
        stripMeshes = new Mesh[PaperPanels];
        float panel = paperWidth / PaperPanels;
        for (int i = 0; i < PaperPanels; i++)
        {
            var mesh = new Mesh { name = "Paper panel" };
            float u0 = i / (float)PaperPanels, u1 = (i + 1) / (float)PaperPanels;
            mesh.vertices = new[] { new Vector3(0f, 0f, -depth / 2f), new Vector3(panel, 0f, -depth / 2f),
                new Vector3(0f, 0f, depth / 2f), new Vector3(panel, 0f, depth / 2f) };
            mesh.uv = new[] { new Vector2(u0, 0f), new Vector2(u1, 0f), new Vector2(u0, 1f), new Vector2(u1, 1f) };
            mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            mesh.RecalculateBounds();
            stripMeshes[i] = mesh;
            var strip = new GameObject("Panel " + i);
            strip.transform.SetParent(paperFold, false);
            strip.AddComponent<MeshFilter>().sharedMesh = mesh;
            strip.AddComponent<MeshRenderer>().sharedMaterial = tablePaper.sharedMaterial;
            paperStrips[i] = strip.transform;
        }

        islandScale = new Vector3[regions.Count];
        for (int i = 0; i < regions.Count; i++) islandScale[i] = regions[i].transform.localScale;
        intro = 0f;
        introSound = false;
        ShowIntro();
    }

    private void UpdateIntro(float dt)
    {
        intro += dt;
        Keyboard keyboard = Keyboard.current;
        bool skip = (keyboard != null && (keyboard.spaceKey.wasPressedThisFrame || keyboard.enterKey.wasPressedThisFrame ||
                                         keyboard.escapeKey.wasPressedThisFrame)) ||
                    (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame);
        if (skip && intro > 0.1f) intro = IntroEnd;
        if (!introSound && intro >= PaperOpen && intro < IntroEnd)
        {
            introSound = true;
            NaWaBaAudio.Cue("Map_Unfold");
        }
        ShowIntro();
    }

    private void ShowIntro()
    {
        float open = Mathf.Clamp01((intro - PaperOpen) / PaperTime);
        bool opened = intro >= IntroEnd || open >= 1f;
        paperFold.gameObject.SetActive(!opened && intro >= PaperDrop);
        tablePaper.enabled = opened;
        if (routesRoot != null) routesRoot.SetActive(opened);
        foreach (GameObject prop in paperProps) prop.SetActive(opened);
        if (!opened)
        {
            float drop = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((intro - PaperDrop) / (PaperOpen - PaperDrop)));
            float angle = PaperFoldAngle * (1f - Mathf.SmoothStep(0f, 1f, open));
            float panel = paperWidth / PaperPanels;
            float c = Mathf.Cos(angle * Mathf.Deg2Rad), s = Mathf.Sin(angle * Mathf.Deg2Rad);
            paperFold.SetPositionAndRotation(paperCenter + Vector3.up * (0.01f + drop * 6f), Quaternion.identity);
            for (int i = 0; i < PaperPanels; i++)
            {
                bool rising = i % 2 == 0;
                paperStrips[i].localPosition = new Vector3((i - PaperPanels / 2f) * panel * c, rising ? 0f : panel * s, 0f);
                paperStrips[i].localRotation = Quaternion.Euler(0f, 0f, rising ? angle : -angle);
            }
        }

        for (int i = 0; i < regions.Count; i++)
        {
            float k = intro >= IntroEnd ? 1f : Mathf.Clamp01((intro - IslandsStart - i * IslandStep) / IslandGrow);
            // Back-out: a little overshoot as each island pops up.
            float grow = k >= 1f ? 1f : 1f + 2.70158f * Mathf.Pow(k - 1f, 3f) + 1.70158f * Mathf.Pow(k - 1f, 2f);
            regions[i].transform.localScale = islandScale[i] * Mathf.Max(0.001f, grow);
        }

        if (tableShip != null)
        {
            bool shown = intro >= ShipStart;
            if (shown && !tableShip.gameObject.activeSelf)
            {
                tableShip.position = ShipSpot(selected) + new Vector3(-28f, 9f, -12f);
                shipFrom = tableShip.position;
                shipTravel = intro >= IntroEnd ? 1f : 0f;
            }
            tableShip.gameObject.SetActive(shown);
        }
    }

    // Mouse on an island: first click chooses it, a click on the chosen one starts.
    private void ClickIsland()
    {
        Mouse mouse = Mouse.current;
        if (mapCamera == null || mouse == null || !mouse.leftButton.wasPressedThisFrame) return;
        Vector2 pixels = mouse.position.ReadValue();
        Vector2 gui = new Vector2(pixels.x, Screen.height - pixels.y) / VoyageChart.Scale;
        if (panelRect.Contains(gui)) return;
        foreach (Rect hit in labelHits) if (hit.Contains(gui)) return;   // the label button handles it
        foreach (RaycastHit hit in Physics.RaycastAll(mapCamera.ScreenPointToRay(pixels), 500f))
        {
            WorldMapRegion region = hit.collider.GetComponentInParent<WorldMapRegion>();
            int index = region != null ? regions.IndexOf(region) : -1;
            if (index < 0) continue;
            if (index == selected) StartSelected();
            else Select(index);
            return;
        }
    }

    // GUI position under an island (table view) or its port on the painted chart.
    private bool PortOf(int index, out Vector2 port)
    {
        if (!tableView || mapCamera == null || islandBase == null)
        {
            port = VoyageChart.Port(regions[index].RegionIndex);
            return true;
        }
        Vector3 screen = mapCamera.WorldToScreenPoint(regions[index].transform.position + Vector3.down * 2.2f);
        port = new Vector2(screen.x, Screen.height - screen.y) / VoyageChart.Scale;
        return screen.z > 0f;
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
        if (NaWaBaSettings.IsOpen || selected >= regions.Count) return;
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.leftArrowKey.wasPressedThisFrame || keyboard.aKey.wasPressedThisFrame) Select(selected - 1);
            if (keyboard.rightArrowKey.wasPressedThisFrame || keyboard.dKey.wasPressedThisFrame) Select(selected + 1);
            if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame ||
                keyboard.spaceKey.wasPressedThisFrame)
                StartSelected();
        }
        if (tableView) ClickIsland();
    }

    private void Select(int index, bool publish = true)
    {
        if (regions.Count == 0) return;
        if (atSea && !Known(index)) return;
        int before = selected;
        selected = Mathf.Clamp(index, 0, regions.Count - 1);
        if (selected != before)
        {
            navigator = "";
            if (publish && !GameSession.IsGamePlayer) Publish();
            selectedAt = Time.unscaledTime;
            AimIslandCamera();
            if (tableShip != null)
            {
                shipFrom = tableShip.position;
                shipTravel = 0f;
            }
            NaWaBaAudio.Play(NaWaBaSfx.UiMove);
        }
        confirmReset = false;
    }

    private void StartSelected()
    {
        if (Busy || selected >= regions.Count || (atSea && (!docked || overview))) return;
        int region = regions[selected].RegionIndex;
        string scene = PlayableScene(region);
        if (string.IsNullOrEmpty(scene))
        {
            NaWaBaAudio.Play(NaWaBaSfx.UiDeny);   // locked or coming soon
            return;
        }
        NaWaBaAudio.Play(NaWaBaSfx.UiClick);
        if (GameSession.IsGamePlayer)
        {
            var client = GameClientSession.Instance;
            client.Transport.Send("host", new GameChart { index = Index, helmEpoch = helmEpoch, runId = client.Gate.RunId,
                stageEpoch = client.Gate.StageEpoch }.ToJson(), MessageClass.Reliable);
            return;
        }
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
        if (list == null || !(atSea ? Known(region) : WorldProgress.IsUnlocked(region)) || region >= list.RegionCount) return "";
        int first = list.stages.FindIndex(x => x.region == region);
        if (first < 0) return "";
        string scene = list.stages[first].sceneName;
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
        if (!(atSea ? Known(region) : WorldProgress.IsUnlocked(region)) || region == unlockingRegion) return "LOCKED";
        if (string.IsNullOrEmpty(PlayableScene(region))) return "COMING SOON";
        return "OPEN";
    }

    private void OnGUI()
    {
        NaWaBaGUI.Begin();
        GUI.matrix = Matrix4x4.Scale(Vector3.one * VoyageChart.Scale);
        float alpha = UiAlpha;
        if (alpha > 0f)
        {
            GUI.color = new Color(1f, 1f, 1f, alpha);
            if (atSea) DrawVoyage();
            else DrawMapGUI();
            GUI.color = Color.white;
        }
        if (intro >= 0f && intro < IntroEnd)
        {
            float w = VoyageChart.W, h = VoyageChart.H;
            // Continues the lobby's fade to dark.
            float dark = 1f - Mathf.Clamp01(intro / 0.7f);
            if (dark > 0f) NaWaBaGUI.Fill(new Rect(0f, 0f, w, h), new Color(0f, 0f, 0f, dark));
            if (intro > 0.5f)
            {
                VoyageChart.Frame(new Rect(w * .5f - 110f, h - 66f, 220f, 36f));
                NaWaBaGUI.Label(new Rect(0, h - 68f, w, 40f), Loc.T("SPACE: SKIP"), 18, VoyageChart.Ink, shadow: false);
            }
        }
    }

    private void DrawMapGUI()
    {
        float w = VoyageChart.W, h = VoyageChart.H;
        if (!tableView) VoyageChart.Draw(1f);
        if (!tableView && islandMotion != null && selected < regions.Count)
            VoyageChart.DrawMovingIsland(regions[selected].RegionIndex, Time.unscaledTime - selectedAt, islandMotion, movingIsland);
        string mapTitle = Loc.T("NaWaBa · 탐험 지도");
        float titleWidth = Mathf.Min(w - 360f, Mathf.Max(360f, NaWaBaGUI.Measure(mapTitle, 30).x + 110f));
        var ribbon = new Rect((w - titleWidth) / 2f, 14f, titleWidth, 66f);
        if (tableView) VoyageChart.Frame(new Rect(ribbon.x, ribbon.y + 4f, ribbon.width, ribbon.height - 6f));
        NaWaBaGUI.Fill(new Rect(w * .5f - 84f, ribbon.yMax - 6f, 168f, 2f), VoyageChart.Red);
        NaWaBaGUI.Label(new Rect(ribbon.x, ribbon.y, ribbon.width, ribbon.height - NaWaBaUIArt.Depth), mapTitle, 30, VoyageChart.Ink, shadow: false);

        string difficulty = GameSession.Difficulty != null ? Loc.T(GameSession.Difficulty.DisplayName) : "-";
        string mode = Loc.T(GameSession.Mode != GameMode.SinglePlayer ? "MULTI" : "SINGLE");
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
            if (tableView) VoyageChart.Frame(new Rect(w * .5f - 110f, h - 66f, 220f, 36f));
            NaWaBaGUI.Label(new Rect(0, h - 68f, w, 40f), Loc.T("SPACE: SKIP"), 18, VoyageChart.Ink, shadow: false);
            panelRect = Rect.zero;
            return;
        }
        DrawPanel();
    }

    private void DrawRegionLabels()
    {
        bool interactive = !Busy && !NaWaBaSettings.IsOpen;
        if (Event.current.type == EventType.Repaint) labelHits.Clear();
        for (int i = 0; i < regions.Count; i++)
        {
            int region = regions[i].RegionIndex;
            if (!PortOf(i, out Vector2 port)) continue;
            float width = Mathf.Min(174f, VoyageChart.W * .133f);
            var label = new Rect(port.x-width/2f, port.y+VoyageChart.H*.048f, width, 48f);
            var hit = Rect.MinMaxRect(label.x, port.y-VoyageChart.H*.075f, label.xMax, label.yMax);
            if (Event.current.type == EventType.Repaint) labelHits.Add(hit);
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
        float width = Mathf.Min(780f, w - 32f), height = 216f;
        panelRect = new Rect((w - width) / 2f, h - height - 20f, width, height);
        string keys = Loc.Korean ? "← → 섬 선택   ·   ENTER " + (GameSession.IsGamePlayer ? "항로 제안" : "출발")
            : "← → Island   ·   ENTER " + (GameSession.IsGamePlayer ? "Suggest" : "Depart");
        if (atSea) keys = Loc.Korean ? "ENTER: " + (GameSession.IsGamePlayer ? "시작 제안" : "시작") + "   ·   M: 지도"
            : "ENTER: " + (GameSession.IsGamePlayer ? "Suggest starting" : "Start") + "   ·   M: Map";
        if (tableView)
        {
            float kw = NaWaBaGUI.Measure(keys, 16).x + 40f;
            VoyageChart.Frame(new Rect((w - kw) / 2f, panelRect.y - 38f, kw, 30f));
        }
        NaWaBaGUI.Label(new Rect(0, panelRect.y - 37f, w, 32f), keys, 16, VoyageChart.Ink, shadow: false);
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
        if (Index >= 0 && Index < list.stages.Count && list.stages[Index].region == region)
        {
            int count = list.StageCountOfRegion(region);
            string level = IslandRecords.LevelName(IslandRecords.CurrentLevel, true);
            string line = Loc.Korean ? $"게임 {count}개  ·  1게임부터 차례로  ·  {level} 난이도 기록" : $"{count} games  ·  in order from game 1  ·  {level} records";
            if (!string.IsNullOrEmpty(navigator)) line = (Loc.Korean ? navigator + "님의 제안" : navigator + "'s suggestion") + "  ·  " + line;
            NaWaBaGUI.Label(new Rect(textLeft, panelRect.y + 50, textWidth, 26), line, 18, VoyageChart.Ink, TextAnchor.MiddleLeft, false, false);
            DrawRecords(new Rect(panelRect.x + 26, panelRect.y + 88, width - 52f, 46), region);
        }

        float y = panelRect.yMax - 72f, bw = (width - 52f - 32f) / 3f;
        float x0 = panelRect.x + 26f;
        bool playable = !string.IsNullOrEmpty(PlayableScene(region));
        bool canChoose = !Busy && !NaWaBaSettings.IsOpen;
        GUI.enabled = playable && canChoose;
        if (VoyageChart.Button(new Rect(x0, y, bw, 52), GameSession.IsGamePlayer ? (Loc.Korean ? (atSea ? "시작 제안" : "항로 제안") : "SUGGEST") : Loc.T("START"), playable ? UITone.Success : UITone.Neutral, 22)) StartSelected();
        GUI.enabled = canChoose && !GameSession.IsGamePlayer;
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
                if (atSea) ResetVoyage();
                else
                {
                    foreach (WorldMapRegion r in regions) r.ShowLocked(!WorldProgress.IsUnlocked(r.RegionIndex));
                    Select(0);
                }
            }
            if (VoyageChart.Button(new Rect(x0 + (bw + 16f) * 2f + half + 8f, y, half, 52), Loc.T("NO"), UITone.Neutral, 18))
            {
                NaWaBaAudio.Play(NaWaBaSfx.UiBack);
                confirmReset = false;
            }
        }
        GUI.enabled = true;
    }

    // The island's three best total times on the current difficulty (on a game player's PC: the host's).
    private void DrawRecords(Rect row, int region)
    {
        int at = regions.FindIndex(r => r.RegionIndex == region);
        List<IslandRecords.Entry> best = !GameSession.IsGamePlayer ? IslandRecords.Of(region, IslandRecords.CurrentLevel)
            : IslandRecords.OfLevel(hostRecords != null && at >= 0 && at < hostRecords.Length ? hostRecords[at] : "", IslandRecords.CurrentLevel);
        const float gap = 12f;
        float cell = (row.width - gap * (IslandRecords.Places - 1)) / IslandRecords.Places;
        Color tint = VoyageChart.Ink;
        tint.a = 0.09f;
        for (int i = 0; i < IslandRecords.Places; i++)
        {
            var box = new Rect(row.x + (cell + gap) * i, row.y, cell, row.height);
            NaWaBaGUI.Fill(box, tint);
            string text = (Loc.Korean ? $"{i + 1}위   " : $"#{i + 1}   ") + (i < best.Count
                ? IslandRecords.Clock(best[i]) : "--:--.--");
            NaWaBaGUI.Label(box, text, 18, VoyageChart.Ink, TextAnchor.MiddleCenter, i == 0, false);
        }
    }
}
