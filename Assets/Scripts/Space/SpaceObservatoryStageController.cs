using System.Collections.Generic;
using UnityEngine;

// Three telescope fixes locate the cargo dome and release the exterior airlock.
[DefaultExecutionOrder(-100)]
public class SpaceObservatoryStageController : ForestStageBase
{
    [Header("Map (set by the builder)")]
    [SerializeField] private SpaceTelescope telescope;
    [SerializeField] private Renderer[] lockLamps = new Renderer[0];
    [SerializeField] private Material lampOn;
    [SerializeField] private RuinDoor vaultDoor;
    [SerializeField] private Transform exitPoint;
    [SerializeField] private GameObject[] bearings;
    [SerializeField] private GameObject cargoContact;

    [Header("Scope")]
    [SerializeField] private float seatReach = 1.1f;
    [SerializeField, Min(1f)] private float slewDegreesPerSecond = 22f;
    [SerializeField] private float holdToLock = 1f;

    [Header("Rules")]
    [SerializeField, Range(0.3f, 4f)] private float tolerance = 1.1f;
    private Transform entryLeaf;
    private Vector3 entryClosed;
    private bool arriving;
    private float entryTime;
    internal float EntryOpen { get; private set; }

    internal void ShowEntry(float open, bool audible)
    {
        if (entryLeaf == null)
        {
            entryLeaf = telescope.transform.parent.Find("Room/Hatch");
            if (entryLeaf == null) return;
            entryClosed = entryLeaf.localPosition;
        }
        if (audible && EntryOpen == 1f && open < 1f)
            NaWaBaAudio.PlaySpaceDoor(false, entryLeaf.position);
        EntryOpen = open;
        entryLeaf.localPosition = entryClosed + Vector3.up * (2.3f * open);
    }

    private bool inScope, mustStepAway;
    private int solved;
    private SceneSound aimSound;
    private int aimedPattern = -1, aimedStar = -1;
    private float alignedFor, leaveScopeIn = -1f;

    internal float Exposure
    {
        get => Mathf.Clamp01(alignedFor / Mathf.Max(0.01f, holdToLock));
        set => alignedFor = value * holdToLock;
    }

    protected override string StageId => "spaceobservatory";
    protected override string StageTitle => "우주 3 · 궤도 관측소";
    protected override string ChapterSubtitle => "중력 구획 너머의 관측 갑판";
    protected override string ChapterStory => "격벽 너머로 긴 관측창이 펼쳐진다. 별빛이 흐르는 유리 아래, 성도에는 아직 빈 좌표 하나가 남아 있다.";
    protected override string ContinueCaption => "쌍등 신호 포착 · 외벽 에어록 개방";
    protected override string Hint => solved == Patterns.Length ? "ENTER THE AIRLOCK: GO OUTSIDE" : inScope ? "WASD: AIM  ·  HOLD A STAR IN THE CROSSHAIR: RECORD  ·  JUMP: STEP OFF" : "WALK ONTO THE TELESCOPE: LOOK THROUGH IT";
    protected override bool CountingPlay => !arriving;
    protected override bool HoldActor => inScope || arriving;

    private StarPattern[] Patterns => telescope.Patterns;

    protected override string PlayingStatus
    {
        get
        {
            if (arriving) return Loc.T("OBSERVATION DECK");
            if (solved >= Patterns.Length) return "CARGO DOME LOCATED · EVA AIRLOCK OPEN";
            return Loc.F("CONSTELLATIONS {0}/{1}", solved, Patterns.Length);
        }
    }

    protected override void ApplyDifficulty(NaWaBaDifficulty difficulty)
    {
        tolerance = difficulty.SpaceStarTolerance;
    }

    protected override bool Setup()
    {
        if (telescope == null || Patterns.Length == 0 || vaultDoor == null || exitPoint == null)
        {
            Debug.LogError("SpaceObservatoryStageController: 관측실이 없습니다. 'NaWaBa > 우주 궤도 관측소 만들기 (Stage_Observatory)'를 실행하세요.", this);
            return false;
        }
        TrapClock.Time = 0f;
        TrapClock.Delta = 0f;
        arriving = StageSceneLoader.ContinuingFrom == "Stage_Gravity";
        // A direct start needs clearance behind the actor for the follow camera.
        // Keep the threshold position for the continuous walk from the gravity room.
        if (!arriving && !GameSession.IsGamePlayer)
        {
            Transform deck = telescope.transform.parent;
            Vector3 start = deck.InverseTransformPoint(actor.transform.position);
            if (start.z < 4f)
            {
                start.z = 4f;
                actor.transform.position = deck.TransformPoint(start);
            }
        }
        ShowEntry(arriving ? 1f : 0f, false);
        foreach (StarPattern pattern in Patterns) pattern.Prepare(telescope.Eye);
        UpdateSurvey();
        return true;
    }

    protected override List<Vector3> IntroRoute() => arriving ? null : new List<Vector3>
    {
        Patterns[0].Centre,
        telescope.Eye + Vector3.up * 2f - telescope.transform.forward * 3f,
        actor.transform.position,
    };

    protected override void OnPausedChanged(bool paused)
    {
        TrapClock.Delta = 0f;
        if (vaultDoor != null) vaultDoor.Frozen = paused;
    }

    protected override void OnIntroDone()
    {
        if (arriving && entryLeaf != null && followCamera != null)
        {
            Vector3 door = entryLeaf.parent.TransformPoint(entryClosed);
            Vector3 eye = door + entryLeaf.forward * 3.5f + entryLeaf.right * 1.4f + Vector3.up * 0.8f;
            StageOutroShot.For(followCamera).Play(eye, door, 0.25f, 0.85f, followCamera, true, false, null);
        }
    }

    protected override void OnClearOutro()
    {
        Transform exit = exitPoint;
        Vector3 eye = exit.position - exit.forward * 3.6f + Vector3.up * 1.7f;
        StageOutroShot.For(followCamera)?.Play(eye, exit.position, 0.5f, nextStageDelay, followCamera, false, false, null);
    }

    protected override void OnStageDisabled()
    {
        TrapClock.Delta = 0f;
        if (telescope != null) telescope.InUse = false;
        if (actor != null)
        {
            actor.ScriptedVelocity = null;
            actor.ScriptedGrounded = true;
            actor.JumpInputTakenByStage = false;
        }
    }

    protected override void Tick(float dt)
    {
        TrapClock.Delta = dt;
        TrapClock.Time += TrapClock.Delta;

        if (arriving)
        {
            entryTime += dt;
            ShowEntry(1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.25f, 1.15f, entryTime)), true);
            arriving = entryTime < 1.8f;
            return;
        }
        if (inScope) Scope(dt);
        else
        {
            Vector3 d = telescope.Seat - actor.transform.position;
            d.y = 0f;
            bool near = d.magnitude < seatReach && solved < Patterns.Length;
            if (!near) mustStepAway = false;
            else if (!mustStepAway && actor.IsGrounded) EnterScope();
        }

        if (!inScope && solved == Patterns.Length && vaultDoor.IsOpen &&
            Vector3.Distance(actor.transform.position, exitPoint.position) < 1.15f)
            Clear();
    }

    private void EnterScope()
    {
        LearnHint(Hint);   // walking onto it
        inScope = true;
        aimedPattern = aimedStar = -1;
        alignedFor = 0f;
        telescope.InUse = true;
        actor.JumpInputTakenByStage = true;
        StageSound.Play(NaWaBaSfx.Select);
        PlaceAtSeat();
    }

    private void ExitScope()
    {
        aimSound?.Silence();
        inScope = false;
        mustStepAway = true;
        telescope.InUse = false;
        actor.JumpInputTakenByStage = false;
        actor.ScriptedVelocity = null;
        actor.ScriptedGrounded = true;
        if (followCamera != null)
        {
            Vector3 focus = solved == Patterns.Length ? exitPoint.position : telescope.Base;
            Vector3 facing = Vector3.ProjectOnPlane(focus - actor.transform.position, Vector3.up);
            if (facing.sqrMagnitude > 0.01f) followCamera.Yaw = Quaternion.LookRotation(facing).eulerAngles.y;
        }
    }

    private void Scope(float dt)
    {
        if (leaveScopeIn >= 0f)
        {
            leaveScopeIn -= dt;
            if (leaveScopeIn < 0f) ExitScope();
            return;
        }
        Vector2 move = PlayerCanAct ? Vector2.ClampMagnitude(inputRouter.ReadMove(), 1f) : Vector2.zero;
        telescope.Along = Mathf.Clamp01(telescope.Along + move.x * slewDegreesPerSecond * dt / (SpaceTelescope.MaxAzimuth - SpaceTelescope.MinAzimuth));
        telescope.Height = Mathf.Clamp01(telescope.Height + move.y * slewDegreesPerSecond * dt / (SpaceTelescope.MaxElevation - SpaceTelescope.MinElevation));
        if (PlayerCanAct && inputRouter.ConsumeJump())
        {
            ExitScope();
            return;
        }

        int group = -1, star = -1;
        float nearest = tolerance * 0.6f;
        Vector3 aim = telescope.Aim * Vector3.forward;
        for (int i = 0; i < Patterns.Length; i++)
        {
            StarPattern p = Patterns[i];
            for (int j = 0; j < p.StarCount; j++)
            {
                if (p.Found(j)) continue;
                float angle = Vector3.Angle(aim, p.StarPosition(j) - telescope.Eye);
                if (angle > nearest) continue;
                nearest = angle;
                group = i;
                star = j;
            }
        }
        if (group != aimedPattern || star != aimedStar)
        {
            alignedFor = 0f;
            aimSound?.Silence();
        }
        aimedPattern = group;
        aimedStar = star;
        if (group < 0) return;
        SceneSound.Sustain(ref aimSound, transform, "Star_Aim_Charge", .45f, false);
        alignedFor += dt;
        if (alignedFor < holdToLock) return;
        alignedFor = 0f;
        aimSound?.Silence();
        StarPattern found = Patterns[group];
        found.SetMask(found.FoundMask | (1 << star), true);
        LearnHint(Hint);
        StageSound.PlayTone(star, 0.7f);
        if (!found.Complete) return;
        UpdateSurvey();
        StageSound.Play(NaWaBaSfx.Discover);
        Report("checkpoint", $"{RunRecord.Current(gateway).Name} 별자리 {solved}/{Patterns.Length} 관측");
        if (solved < Patterns.Length)
        {
            Show(Loc.F("BEARING {0}/{1} PLOTTED", solved, Patterns.Length), 2f);
            return;
        }
        Show("CARGO DOME LOCATED · EVA AIRLOCK OPEN", 3f);
        vaultDoor.Open();
        leaveScopeIn = 1.8f;
    }

    internal void UpdateSurvey()
    {
        int count = 0;
        for (int i = 0; i < Patterns.Length; i++)
        {
            bool complete = Patterns[i].Complete;
            if (complete) count++;
            if (i < lockLamps.Length && lockLamps[i] != null && complete) lockLamps[i].sharedMaterial = lampOn;
            if (bearings != null && i < bearings.Length && bearings[i] != null) bearings[i].SetActive(complete);
        }
        solved = count;
        if (cargoContact != null) cargoContact.SetActive(count >= Patterns.Length);
    }

    private void PlaceAtSeat()
    {
        Vector3 at = telescope.Seat;
        at.y = actor.transform.position.y;
        Vector3 look = telescope.Base - at;
        look.y = 0f;
        Quaternion facing = look.sqrMagnitude > 0.001f ? Quaternion.LookRotation(look) : actor.transform.rotation;
        actor.transform.SetPositionAndRotation(at, facing);
        if (actorBody != null)
        {
            actorBody.position = at;
            actorBody.rotation = facing;
        }
        actor.ScriptedVelocity = Vector3.zero;
        actor.ScriptedGrounded = true;
    }

    protected override void OnGUI()
    {
        base.OnGUI();
        if (telescope != null && telescope.InUse) DrawSight();
    }

    private static readonly Vector3[] ViewCorners = { new Vector3(0,0), new Vector3(1,0), new Vector3(1,1), new Vector3(0,1) };

    private Texture2D starlight;

    private void OnDestroy()
    {
        if (starlight != null) Destroy(starlight);
    }

    private void DrawStars(Camera lens)
    {
        if (Event.current.type != EventType.Repaint) return;
        if (starlight == null)
        {
            const int size = 64;
            starlight = new Texture2D(size, size, TextureFormat.RGBA32, false);
            starlight.wrapMode = TextureWrapMode.Clamp;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    Vector2 d = (new Vector2(x + 0.5f, y + 0.5f) * (2f / size)) - Vector2.one;
                    float radius = d.magnitude;
                    float core = Mathf.Exp(-radius * radius * 135f);
                    float rays = Mathf.Exp(-Mathf.Min(Mathf.Abs(d.x), Mathf.Abs(d.y)) * 42f) *
                        Mathf.Pow(Mathf.Clamp01(1f - radius), 2f);
                    float halo = Mathf.Exp(-radius * radius * 8f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(core + rays + 0.3f * halo));
                }
            starlight.SetPixels32(pixels);
            starlight.Apply(false, true);
        }
        Color original = GUI.color;
        foreach (StarPattern p in Patterns)
            for (int i = 0; i < p.StarCount; i++)
            {
                Vector3 v = lens.WorldToViewportPoint(p.StarPosition(i));
                if (v.z <= lens.nearClipPlane || v.x < -0.03f || v.x > 1.03f || v.y < -0.03f || v.y > 1.03f) continue;
                bool found = p.Found(i);
                float flash = p.Flash(i);
                float luminosity = Mathf.InverseLerp(4.5f, 0f, p.Magnitude(i));
                float radius = 8.5f + 10f * luminosity + (found ? 3f + 14f * flash : 0f);
                Vector2 pos = NaWaBaGUI.FromScreen(lens.ViewportToScreenPoint(v));
                GUI.color = found ? Color.Lerp(new Color(1f, 0.8f, 0.38f), Color.white, flash) : new Color(0.82f, 0.92f, 1f);
                GUI.DrawTexture(new Rect(pos.x-radius,pos.y-radius,2f*radius,2f*radius), starlight);
            }
        GUI.color = original;
    }

    internal void DrawSight()
    {
        if (!telescope.InUse) return;
        Camera lens = Camera.main;
        if (lens == null) return;
        DrawStars(lens);
        Color cyan = new Color(0.38f, 0.93f, 1f);
        Color gold = new Color(1f, 0.8f, 0.32f);
        Color faint = new Color(0.55f, 0.65f, 0.77f);
        float width = Mathf.Min(250f, NaWaBaGUI.W * 0.33f);
        Rect card = new Rect(NaWaBaGUI.W - width - 12f, 58f, width, width * 0.57f + 55f);
        NaWaBaGUI.Panel(card);
        NaWaBaGUI.Label(new Rect(card.x, card.y + 2f, width, 23f), Loc.T("STAR CHART · CURRENT VIEW"), 14, cyan);
        Rect map = new Rect(card.x + 12f, card.y + 27f, width - 24f, card.height - 61f);
        StarPattern field = null;
        float nearestField = float.MaxValue;
        Vector3 direction = telescope.Aim * Vector3.forward;
        foreach (StarPattern p in Patterns)
        {
            float angle = Vector3.Angle(direction, p.Centre - telescope.Eye);
            if (angle < nearestField) { nearestField = angle; field = p; }
            foreach (Vector2Int edge in p.Strokes)
            {
                Vector2 a = MapStar(p, edge.x, map), b = MapStar(p, edge.y, map);
                bool lit = p.Found(edge.x) && p.Found(edge.y);
                float gleam = lit ? Mathf.Max(p.Flash(edge.x), p.Flash(edge.y)) : 0f;
                Line(a, b, lit ? Color.Lerp(gold, Color.white, gleam) : new Color(0.32f, 0.4f, 0.5f), lit ? 2f + gleam : 1f);
                if (gleam > 0f)
                {
                    Vector3 start = lens.WorldToScreenPoint(p.StarPosition(edge.x));
                    Vector3 end = lens.WorldToScreenPoint(p.StarPosition(edge.y));
                    if (start.z > 0f && end.z > 0f)
                        Line(NaWaBaGUI.FromScreen(start), NaWaBaGUI.FromScreen(end), new Color(1f, 0.94f, 0.65f, gleam), 2f);
                }
            }
            for (int i = 0; i < p.StarCount; i++)
            {
                Vector2 at = MapStar(p, i, map);
                float flash = p.Flash(i);
                float radius = p.Found(i) ? 2.4f + 1.5f * flash : 2f;
                Color color = p.Found(i) ? Color.Lerp(gold, Color.white, flash) : faint;
                NaWaBaGUI.Fill(new Rect(at.x-radius, at.y-radius, radius*2f, radius*2f), color);
                if (flash <= 0f) continue;
                Vector3 pixel = lens.WorldToScreenPoint(p.StarPosition(i));
                if (pixel.z > 0f) Cross(NaWaBaGUI.FromScreen(pixel), 3f, 4f + flash * 12f, new Color(1f, 0.88f, 0.42f, flash));
            }
        }
        Vector2 view = MapPoint(telescope.Heading, map);
        Vector2 first = default, previous = default;
        for (int i = 0; i < ViewCorners.Length; i++)
        {
            Vector2 point = MapPoint(telescope.Coordinates(lens.ViewportPointToRay(ViewCorners[i]).direction), map);
            if (i == 0) first = point;
            else Line(previous, point, cyan, 1f);
            previous = point;
        }
        Line(previous, first, cyan, 1f);
        Cross(view, 1f, 4f, cyan);
        if (field != null)
            NaWaBaGUI.Label(new Rect(card.x + 6f, map.yMax + 4f, width - 12f, 23f),
                $"{Loc.T(field.name)}   {field.FoundCount}/{field.StarCount}", 15, field.Complete ? gold : faint);
        Vector2 centre = NaWaBaGUI.FromScreen(lens.WorldToScreenPoint(telescope.Eye + direction * 20f));
        float exposure = Exposure;
        Cross(centre, 4f, 11f, Color.Lerp(cyan, gold, exposure));
        if (exposure > 0f)
        {
            const int segments = 32;
            for (int i = 0; i < Mathf.CeilToInt(exposure * segments); i++)
            {
                float a = i * (2f * Mathf.PI / segments) - Mathf.PI / 2f;
                float b = a + 2f * Mathf.PI / segments;
                Line(centre + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 17f,
                    centre + new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * 17f, gold, 2f);
            }
        }
    }

    private Vector2 MapStar(StarPattern p, int star, Rect map) =>
        MapPoint(telescope.Coordinates(p.StarPosition(star) - telescope.Eye), map);

    private static Vector2 MapPoint(Vector2 angles, Rect map) => new Vector2(
        map.x + map.width * Mathf.InverseLerp(SpaceTelescope.MinAzimuth, SpaceTelescope.MaxAzimuth, angles.x),
        map.yMax - map.height * Mathf.InverseLerp(SpaceTelescope.MinElevation, SpaceTelescope.MaxElevation, angles.y));

    private static void Cross(Vector2 at, float gap, float radius, Color color)
    {
        NaWaBaGUI.Fill(new Rect(at.x-radius, at.y-1f, radius-gap, 2f), color);
        NaWaBaGUI.Fill(new Rect(at.x+gap, at.y-1f, radius-gap, 2f), color);
        NaWaBaGUI.Fill(new Rect(at.x-1f, at.y-radius, 2f, radius-gap), color);
        NaWaBaGUI.Fill(new Rect(at.x-1f, at.y+gap, 2f, radius-gap), color);
    }

    private static void Line(Vector2 a, Vector2 b, Color color, float thickness)
    {
        Matrix4x4 saved = GUI.matrix;
        Vector2 d = b-a;
        GUIUtility.RotateAroundPivot(Mathf.Atan2(d.y,d.x)*Mathf.Rad2Deg, a);
        NaWaBaGUI.Fill(new Rect(a.x,a.y-thickness*0.5f,d.magnitude,thickness), color);
        GUI.matrix = saved;
    }

    internal RuinDoor VaultDoor => vaultDoor;
    public int SolvedCount => solved;
    public SpaceTelescope Telescope => telescope;

}
