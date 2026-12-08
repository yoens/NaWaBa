using System.Collections.Generic;
using UnityEngine;

// Region 5 (우주, code region 4), game 4 - the last space game: the constellation vault (사용자 기획
// 2026-12-08, "흩어진 별이 하나의 문양이 되는 순간"). In the observatory, glowing things float
// outside the window; the vault in the middle has three marks carved on its door. Seen from one
// point only, scattered stars line up into a mark.
// Decided with the user (2026-12-08): the view point is the telescope, not the character (the free
// follow camera would solve it by turning): walking onto it looks through it, A / D slide it along
// the rail by the window, W / S raise and lower the eyepiece, jump steps off. Held in line for a
// moment = that mark lights on the vault. Three marks in turn; the last one slowly swings round the
// line of sight (it fits only for a moment, wait for it). No fail. All three = the vault sinks open,
// the treasure chest inside = region clear.
// Game players' PCs see the scope view and the marks (SpaceObservatoryVisualSync).
// Difficulty (proposal): how close is close enough (spaceStarTolerance Easy 1.6 / Normal 1.1 /
// Hard 0.8 degrees) and the last mark's swing speed (spaceOrbitSpeed 0.7 / 0.85 / 1).
[DefaultExecutionOrder(-100)]
public class SpaceObservatoryStageController : ForestStageBase
{
    [Header("Map (set by the builder)")]
    [SerializeField] private SpaceTelescope telescope;
    [SerializeField] private Renderer[] lockLamps = new Renderer[0];
    [SerializeField] private Material lampOn;
    [SerializeField] private RuinDoor vaultDoor;
    [SerializeField] private TreasureChestFx treasure;

    [Header("Scope")]
    [SerializeField] private float seatReach = 1.1f;
    [Tooltip("Rail metres per second (A / D).")]
    [SerializeField] private float slideSpeed = 1.1f;
    [Tooltip("Eyepiece metres per second (W / S).")]
    [SerializeField] private float riseSpeed = 0.7f;
    [SerializeField] private float holdToLock = 0.35f;

    [Header("Rules")]
    [SerializeField, Range(0.3f, 4f)] private float tolerance = 1.1f;
    [SerializeField, Range(0.2f, 2f)] private float orbitSpeed = 0.85f;
    [SerializeField, Min(0.5f)] private float treasureReach = 1.8f;
    [SerializeField, Min(0f)] private float treasureDelay = 2.5f;

    private bool inScope, mustStepAway;
    private int solved;
    private float alignedFor, error = 180f, leaveScopeIn = -1f;
    private bool opening;
    private float openLeft;

    protected override string StageId => "spaceobservatory";
    protected override string StageTitle => "우주 4 · 별자리 금고";
    protected override string ChapterSubtitle => "정거장 관측실";
    protected override string ChapterStory => "창밖에 빛나는 것들이 흩어져 떠 있다. 가운데 금고 문에는 별자리 같은 문양 세 개가 새겨져 있다.";
    protected override string ContinueCaption => "";
    protected override string RegionClearText => "우주의 보물을 찾았다! 지역 클리어";
    protected override string Hint => inScope ? "A / D: SLIDE  ·  W / S: UP / DOWN  ·  JUMP: STEP OFF" : "WALK ONTO THE TELESCOPE: LOOK THROUGH IT";
    protected override bool HoldActor => inScope || opening;

    private StarPattern[] Patterns => telescope.Patterns;

    protected override string PlayingStatus
    {
        get
        {
            if (opening) return "THE TREASURE!";
            if (solved >= Patterns.Length) return "THE VAULT IS OPEN";
            string text = Loc.F("MARK {0}/{1}", solved + 1, Patterns.Length);
            if (!inScope) return text;
            // How close the stars are (full at the tolerance).
            const int Cells = 12;
            int fill = Mathf.Clamp(Mathf.RoundToInt(Cells * (1f - Mathf.Clamp01((error - tolerance) / (tolerance * 9f)))), 0, Cells);
            return text + "  ·  [" + new string('#', fill) + new string('-', Cells - fill) + "]";
        }
    }

    protected override void ApplyDifficulty(NaWaBaDifficulty difficulty)
    {
        tolerance = difficulty.SpaceStarTolerance;
        orbitSpeed = difficulty.SpaceOrbitSpeed;
    }

    protected override bool Setup()
    {
        if (telescope == null || Patterns.Length == 0 || vaultDoor == null || treasure == null)
        {
            Debug.LogError("SpaceObservatoryStageController: 관측실이 없습니다. 'NaWaBa > 우주 별자리 금고 만들기 (Stage_Observatory)'를 실행하세요.", this);
            return false;
        }
        TrapClock.Time = 0f;
        TrapClock.Delta = 0f;
        ShowPatterns();
        return true;
    }

    protected override List<Vector3> IntroRoute() => new List<Vector3>
    {
        Patterns[0].Centre,
        telescope.Eye + Vector3.up * 2f - telescope.transform.forward * 3f,
        actor.transform.position,
    };

    protected override void OnPausedChanged(bool paused) => TrapClock.Delta = 0f;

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
        TrapClock.Delta = dt * orbitSpeed;
        TrapClock.Time += TrapClock.Delta;

        if (opening)
        {
            openLeft -= dt;
            if (openLeft <= 0f) Clear();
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

        if (solved >= Patterns.Length && vaultDoor.IsOpen && !opening)
        {
            Vector3 t = treasure.transform.position - actor.transform.position;
            t.y = 0f;
            if (t.magnitude < treasureReach)
            {
                opening = true;
                openLeft = treasureDelay;
                treasure.Open();
                RunRecord.Player player = RunRecord.Current(gateway);
                Report("checkpoint", $"{player.Name} 우주의 보물상자를 열었다!");
            }
        }
    }

    private void EnterScope()
    {
        inScope = true;
        alignedFor = 0f;
        telescope.InUse = true;
        actor.JumpInputTakenByStage = true;
        NaWaBaAudio.Play(NaWaBaSfx.Select);
        PlaceAtSeat();
    }

    private void ExitScope()
    {
        inScope = false;
        mustStepAway = true;
        telescope.InUse = false;
        actor.JumpInputTakenByStage = false;
        actor.ScriptedVelocity = null;
        actor.ScriptedGrounded = true;
        if (followCamera != null)
        {
            Vector3 toWindow = telescope.Base - actor.transform.position;
            toWindow.y = 0f;
            if (toWindow.sqrMagnitude > 0.01f) followCamera.Yaw = Quaternion.LookRotation(toWindow).eulerAngles.y;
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
        telescope.Along = Mathf.Clamp01(telescope.Along + move.x * slideSpeed * dt / Mathf.Max(0.1f, telescope.RailLength));
        telescope.Height = Mathf.Clamp01(telescope.Height + move.y * riseSpeed * dt / Mathf.Max(0.1f, telescope.Rise));
        PlaceAtSeat();
        if (PlayerCanAct && inputRouter.ConsumeJump())
        {
            ExitScope();
            return;
        }

        error = Patterns[solved].Error(telescope.Eye);
        if (error > tolerance)
        {
            alignedFor = 0f;
            return;
        }
        alignedFor += dt;
        if (alignedFor >= holdToLock) Solve();
    }

    private void Solve()
    {
        if (solved < lockLamps.Length && lockLamps[solved] != null && lampOn != null) lockLamps[solved].sharedMaterial = lampOn;
        solved++;
        alignedFor = 0f;
        NaWaBaAudio.Play(NaWaBaSfx.Discover);
        RunRecord.Player player = RunRecord.Current(gateway);
        Report("checkpoint", $"{player.Name} 별자리 문양 {solved}/{Patterns.Length} 완성");
        ShowPatterns();
        if (solved < Patterns.Length)
        {
            Show(Loc.F("MARK {0}/{1} LIT!", solved, Patterns.Length), 2.4f);
            return;
        }
        Show("ALL THREE MARKS! THE VAULT OPENS", 3f);
        vaultDoor.Open();
        NaWaBaAudio.Play(NaWaBaSfx.DoorStone);
        leaveScopeIn = 1.8f;
    }

    private void ShowPatterns()
    {
        for (int i = 0; i < Patterns.Length; i++) Patterns[i].Show(i <= solved, i < solved);
        telescope.Pattern = Mathf.Min(solved, Patterns.Length - 1);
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

    // The mark being looked for, drawn small in the corner of the scope view (as on the vault).
    protected override void DrawGameGUI()
    {
        if (!inScope || solved >= Patterns.Length) return;
        StarPattern p = Patterns[solved];
        float size = 150f, x = NaWaBaGUI.W - size - 24f, y = 90f;
        NaWaBaGUI.Panel(new Rect(x - 10f, y - 10f, size + 20f, size + 20f));
        var c = new Color(1f, 0.82f, 0.35f, 0.9f);
        foreach (Vector2Int s in p.Strokes)
        {
            if (s.x < 0 || s.y < 0 || s.x >= p.Shape.Length || s.y >= p.Shape.Length) continue;
            Vector2 a = Pic(p.Shape[s.x], x, y, size), b = Pic(p.Shape[s.y], x, y, size);
            for (int k = 0; k <= 12; k++)
            {
                Vector2 q = Vector2.Lerp(a, b, k / 12f);
                NaWaBaGUI.Fill(new Rect(q.x - 1.5f, q.y - 1.5f, 3f, 3f), new Color(c.r, c.g, c.b, 0.45f));
            }
        }
        foreach (Vector2 s in p.Shape)
        {
            Vector2 q = Pic(s, x, y, size);
            NaWaBaGUI.Fill(new Rect(q.x - 5f, q.y - 5f, 10f, 10f), c);
        }
    }

    private static Vector2 Pic(Vector2 s, float x, float y, float size) =>
        new Vector2(x + (s.x * 0.45f + 0.5f) * size, y + (0.5f - s.y * 0.45f) * size);

    // ---------- for SpaceObservatoryVisualSync ----------

    public int SolvedCount => solved;
    public SpaceTelescope Telescope => telescope;

    // A game player's PC: the marks found so far.
    public static void ShowSolved(SpaceTelescope scope, int count, Renderer[] lamps, Material on)
    {
        if (scope == null) return;
        for (int i = 0; i < scope.Patterns.Length; i++) scope.Patterns[i].Show(i <= count, i < count);
        scope.Pattern = Mathf.Min(count, scope.Patterns.Length - 1);
        if (lamps == null || on == null) return;
        for (int i = 0; i < lamps.Length && i < count; i++)
            if (lamps[i] != null) lamps[i].sharedMaterial = on;
    }

    public Renderer[] LockLamps => lockLamps;
    public Material LampOn => lampOn;
}
