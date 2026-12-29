using System.Collections.Generic;
using UnityEngine;

// Rotating station chambers. The host resolves pushes, gravity, core docking and hatch travel.
[DefaultExecutionOrder(-100)]
public class SpaceGravityStageController : ForestStageBase
{
    [Header("Map (set by the builder)")]
    [Tooltip("+Z runs along the rooms.")]
    [SerializeField] private Transform frame;
    [SerializeField] private GravityRoom[] rooms = new GravityRoom[0];
    [Tooltip("Along the frame's +Z: past this the airlock is reached (clear).")]
    [SerializeField] private float clearAlong = 50f;

    [SerializeField] private StationHatch dockOuter, dockInner;
    private float dockTime;
    private bool[] powered;
    private const float DockCycle = 2.8f;
    private Transform evaDoor, observationDeck;
    private Vector3 evaClosed, departureStart;
    private float departureTime;
    internal float EvaOpen { get; private set; }

    [Header("Feel")]
    [SerializeField, Min(0.2f)] private float turnTime = 1.1f;
    [SerializeField, Min(1f)] private float fallSpeed = 7f;
    [SerializeField, Min(0.5f)] private float pushSpeed = 3.5f;
    [SerializeField, Min(0.05f)] private float pushHold = 0.2f;

    private enum Mode { Free, Turning, Aligning, Settling, Resetting }

    private Mode mode = Mode.Free;
    private int cur;
    private bool[] entered;
    private Vector3Int[][] crateCells;
    private Vector3[][] crateShown;     // local positions shown (moving towards their cell)
    private LandingPress[][] presses;
    private Quaternion turnFrom, turnTo;
    private float turnT;
    private Vector3 carryLocal;
    private Transform carryFrame;
    private Vector3Int carryCell;
    private Vector3 playerTarget;
    private int turnsMade, pushesMade;
    private int pushCrate = -1;
    private Vector3Int pushDir;
    private float pushTimer;

    protected override string StageId => "spacegravity";
    protected override string StageTitle => "우주 2 · 중력 전환실";
    protected override string ChapterSubtitle => "우주 정거장 · 도킹 구획";
    protected override string ChapterStory => "탐사선 뒤로 도킹 해치가 닫힌다. 정면의 어두운 격벽 너머에서 관측창의 푸른빛이 새어 나온다.";
    protected override string ContinueCaption => "관측 갑판에 전원이 들어왔다 · 내측 격벽 개방";
    protected override string Hint => "ARROW: ROTATE  ·  PUSH CORES INTO SOCKETS  ·  LAND ON RESET TO RESTART THIS ROOM";
    protected override bool HoldActor => mode != Mode.Free || dockTime < DockCycle;
    protected override string PlayingStatus =>
        dockTime < DockCycle ? Loc.T("DOCK SEALED · EQUALISING PRESSURE") :
        Loc.F("ROOM {0}/{1}", Mathf.Min(cur + 1, rooms.Length), rooms.Length) + "  ·  " +
        Loc.F("CORES {0}/{1}", PressedCount(cur), rooms.Length > 0 ? rooms[cur].Buttons.Length : 0);

    private GravityRoom Room => rooms[cur];

    internal void ShowEvaDoor(float open, bool audible = true)
    {
        if (evaDoor == null)
        {
            evaDoor = frame != null ? frame.Find("Airlock") : null;
            if (evaDoor == null) return;
            evaClosed = evaDoor.localPosition;
            observationDeck = frame.Find("Observation Deck Interior");
        }
        if (audible && EvaOpen == 0f && open > 0f) NaWaBaAudio.PlaySpaceDoor(true, evaDoor.position);
        EvaOpen = Mathf.Clamp01(open);
        if (observationDeck != null && observationDeck.gameObject.activeSelf != (EvaOpen > 0f))
            observationDeck.gameObject.SetActive(EvaOpen > 0f);
        evaDoor.localPosition = evaClosed + Vector3.up * (4.5f * EvaOpen);
    }

    protected override void OnClearOutro()
    {
        ShowEvaDoor(0f);
        if (evaDoor == null) return;
        departureTime = 0f;
        departureStart = Feet;
        Vector3 door = frame.TransformPoint(evaClosed);
        StageOutroShot.For(followCamera)?.Play(door - frame.forward * 2.9f + frame.right * 0.85f + Vector3.up * 1.7f,
            door + frame.forward * 4f + Vector3.up * 1.3f, 0.65f, nextStageDelay, followCamera, false, false, null);
    }

    protected override void TickOutro(float dt)
    {
        if (evaDoor == null) return;
        departureTime += dt;
        float t = departureTime / Mathf.Max(0.1f, nextStageDelay);
        ShowEvaDoor(Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.08f, 0.5f, t)));
        Vector3 threshold = frame.TransformPoint(evaClosed + Vector3.forward * 1.2f);
        Vector3 point = Vector3.Lerp(departureStart, threshold, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.26f, 0.76f, t)));
        actor.ScriptedVelocity = (point - Feet) / Mathf.Max(0.001f, dt);
        actor.transform.rotation = Quaternion.LookRotation(frame.forward, Vector3.up);
        Put(point);
    }

    protected override bool Setup()
    {
        if (frame == null || rooms.Length == 0 || System.Array.IndexOf(rooms, null) >= 0)
        {
            Debug.LogError("SpaceGravityStageController: 중력 전환실이 없습니다. 'NaWaBa > 우주 중력 전환실 만들기 (Stage_Gravity)'를 실행하세요.", this);
            return false;
        }
        dockTime = dockOuter != null && dockInner != null ? 0f : DockCycle;
        if (dockTime == 0f)
        {
            dockOuter.SetFraction(1f);
            dockInner.SetFraction(0f);
        }
        powered = new bool[rooms.Length];
        entered = new bool[rooms.Length];
        crateCells = new Vector3Int[rooms.Length][];
        crateShown = new Vector3[rooms.Length][];
        presses = new LandingPress[rooms.Length][];
        for (int i = 0; i < rooms.Length; i++)
        {
            GravityRoom r = rooms[i];
            crateCells[i] = (Vector3Int[])r.CrateStart.Clone();
            crateShown[i] = new Vector3[crateCells[i].Length];
            for (int c = 0; c < crateCells[i].Length; c++)
            {
                crateShown[i][c] = r.LocalCentre(crateCells[i][c]);
                r.PlaceCrate(c, crateShown[i][c]);
            }
            presses[i] = new LandingPress[r.Pads.Length];
            for (int p = 0; p < presses[i].Length; p++) presses[i][p] = new LandingPress();
            r.SetOrientation(Quaternion.identity);
            r.SetDoors(true, false);
        }
        return true;
    }

    protected override void OnStageDisabled()
    {
        if (actor != null)
        {
            actor.ScriptedVelocity = null;
            actor.ScriptedGrounded = true;
        }
    }

    private Vector3 Feet => actor.transform.position;
    private Vector3 Body => actor.transform.position + Vector3.up * 0.5f;

    private int PressedCount(int i)
    {
        if (crateCells == null || i < 0 || i >= rooms.Length) return 0;
        int n = 0;
        foreach (Vector3Int b in rooms[i].Buttons)
            if (System.Array.IndexOf(crateCells[i], b) >= 0 && (crateShown[i][System.Array.IndexOf(crateCells[i], b)] - rooms[i].LocalCentre(b)).sqrMagnitude < 0.0001f) n++;
        return n;
    }

    protected override void Tick(float dt)
    {
        if (dockTime < DockCycle)
        {
            dockTime = Mathf.Min(DockCycle, dockTime + dt);
            dockOuter.Advance(false, dt);
            dockInner.Advance(dockTime >= 1.9f, dt);
            return;
        }
        for (int i = cur; i < rooms.Length; i++)
            if (!entered[i] && rooms[i].InsideCube(Body, 0.65f, 0f))
            {
                entered[i] = true;
                if (i != cur)
                {
                    RunRecord.Player player = RunRecord.Current(gateway);
                    Report("checkpoint", $"{player.Name} 중력 전환실 {i}/{rooms.Length} 통과");
                    LearnHint(Hint);
                    StageSound.Play(NaWaBaSfx.Checkpoint);
                    Show(Loc.F("ROOM {0}/{1}", i + 1, rooms.Length));
                }
                cur = i;
            }
        for (int i = 0; i < rooms.Length; i++)
        {
            GravityRoom r = rooms[i];
            if (i == cur && entered[i] && !powered[i] && mode == Mode.Free && PressedCount(i) == r.Buttons.Length)
            {
                powered[i] = true;
                if (!r.Home) StartTurn(Quaternion.identity, Mode.Aligning);
            }
            bool exitOpen = powered[i] && r.Home && (i != cur || mode == Mode.Free);
            r.SetDoors(!entered[i], exitOpen);
            r.AdvanceHatches(dt);
        }

        if (powered[rooms.Length - 1] && frame.InverseTransformPoint(Feet).z > clearAlong)
        {
            Clear(turnsMade > 0 ? $" (방을 {turnsMade}번 돌리고 코어를 {pushesMade}번 밂)" : "");
            return;
        }

        switch (mode)
        {
            case Mode.Free:
                CratesFall(dt);
                if (entered[cur] && !powered[cur])
                {
                    UpdatePush(dt);
                    CheckPads();
                }
                break;
            case Mode.Aligning:
            case Mode.Turning:
            case Mode.Resetting:
                TickTurn(dt);
                break;
            case Mode.Settling:
                TickSettle(dt);
                break;
        }
    }

    // ---------- pads and turns ----------

    private void CheckPads()
    {
        GravityRoom r = Room;
        Vector3Int up = -r.Gravity;
        Vector3Int at = r.CellAt(Feet + Vector3.up * 0.3f);
        for (int p = 0; p < r.Pads.Length; p++)
        {
            GravityRoom.PadSpec pad = r.Pads[p];
            Vector3Int standingCell = pad.cell + pad.normal;
            Vector3 offset = r.transform.InverseTransformPoint(Feet) - r.LocalCentre(standingCell);
            bool onResetCap = !pad.IsReset || Vector3.ProjectOnPlane(offset, (Vector3)up).sqrMagnitude <= r.Cell * r.Cell * 0.13f;
            if (pad.normal != up || standingCell != at || !onResetCap)
            {
                presses[cur][p].Exit();
                continue;
            }
            PressButton button = r.FloorSwitch(p);
            if (presses[cur][p].Stay(actor, button))
            {
                if (button != null) button.Pulse();
                if (pad.IsReset)
                {
                    StageSound.Play(NaWaBaSfx.Reset);
                    Show("ROOM RESET");
                    StartTurn(Quaternion.identity, Mode.Resetting, button);
                }
                else StartTurn(GravityCube.Tip(r.Orientation, pad.arrow), Mode.Turning, button);
                return;
            }
        }
    }

    private void StartTurn(Quaternion to, Mode how, PressButton button = null)
    {
        mode = how;
        turnFrom = Room.Orientation;
        turnTo = to;
        turnT = 0f;
        pushCrate = -1;
        carryFrame = button != null ? button.Cap : Room.transform;
        carryLocal = carryFrame.InverseTransformPoint(Feet);
        carryCell = Room.CellAt(Body);
        if (how == Mode.Turning) turnsMade++;
        StageSound.PlayAt(NaWaBaSfx.Rotate, Room.transform.position, 1f, 0.7f);
        actor.Frozen = true;
        actor.ScriptedVelocity = Vector3.zero;
        actor.ScriptedGrounded = false;
    }

    private void TickTurn(float dt)
    {
        GravityRoom r = Room;
        turnT = Mathf.Min(1f, turnT + dt / turnTime);
        r.SetOrientation(Quaternion.Slerp(turnFrom, turnTo, Mathf.SmoothStep(0f, 1f, turnT)));
        Put(carryFrame.TransformPoint(carryLocal));
        if (turnT < 1f) return;

        r.SetOrientation(turnTo);
        if (mode == Mode.Resetting)
        {
            for (int c = 0; c < crateCells[cur].Length; c++)
            {
                crateCells[cur][c] = r.CrateStart[c];
                crateShown[cur][c] = r.LocalCentre(r.CrateStart[c]);
                r.PlaceCrate(c, crateShown[cur][c]);
            }
            carryCell = r.Entry;
            Put(FeetAt(r, carryCell));
        }
        // Everything falls to the new floor.
        Vector3Int? player = r.Rules.Inside(carryCell) && !r.Rules.Solid(carryCell) ? carryCell : (Vector3Int?)null;
        if (mode == Mode.Aligning)
            r.Rules.Settle(ref player, System.Array.Empty<Vector3Int>(), r.Gravity, crateCells[cur]);
        else
            r.Rules.Settle(ref player, crateCells[cur], r.Gravity);
        playerTarget = player.HasValue ? FeetAt(r, player.Value) : Feet;
        mode = Mode.Settling;
    }

    private void TickSettle(float dt)
    {
        bool moving = MoveCrates(cur, dt);
        Vector3 at = Vector3.MoveTowards(Feet, playerTarget, fallSpeed * dt);
        Put(at);
        actor.ScriptedVelocity = Vector3.down * fallSpeed;
        if ((at - playerTarget).sqrMagnitude > 0.0001f || moving) return;
        if (crateThudFrame != Time.frameCount) StageSound.PlayAt(NaWaBaSfx.Land, at, 0.8f);   // the thud covers it
        actor.ScriptedVelocity = null;
        actor.ScriptedGrounded = true;
        mode = Mode.Free;
    }

    private Vector3 FeetAt(GravityRoom r, Vector3Int c) => r.WorldCentre(c) + Vector3.down * (r.Cell * 0.5f - 0.03f);

    private void Put(Vector3 at)
    {
        Quaternion facing = actor.transform.rotation;
        actor.transform.SetPositionAndRotation(at, facing);
        if (actorBody != null) actorBody.position = at;
    }

    // ---------- crates ----------

    // Cells the player's body covers (crates do not fall into them).
    private HashSet<Vector3Int> PlayerCells(GravityRoom r)
    {
        var cells = new HashSet<Vector3Int>();
        foreach (float up in new[] { 0.06f, 1.2f })
            foreach (Vector3 side in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
                cells.Add(r.CellAt(Feet + Vector3.up * up + side * 0.3f));
        return cells;
    }

    private void CratesFall(float dt)
    {
        for (int i = 0; i < rooms.Length; i++)
        {
            GravityRoom r = rooms[i];
            if (powered[i]) continue;
            Vector3Int g = r.Gravity;
            // A room not entered yet keeps its doorway free (the puzzle was checked with the player
            // standing in the doorway).
            HashSet<Vector3Int> body = i == cur && entered[i] ? PlayerCells(r)
                : !entered[i] ? new HashSet<Vector3Int> { r.Entry } : null;
            for (int c = 0; c < crateCells[i].Length; c++)
            {
                Vector3 target = r.LocalCentre(crateCells[i][c]);
                if ((crateShown[i][c] - target).sqrMagnitude > 0.0001f) continue;   // still moving
                Vector3Int below = crateCells[i][c] + g;
                if (r.Rules.Solid(below) || System.Array.IndexOf(crateCells[i], below) >= 0) continue;
                if (body != null && body.Contains(below)) continue;
                crateCells[i][c] = below;
            }
            MoveCrates(i, dt);
        }
    }

    private int crateThudFrame = -1;

    // Moves the shown crates towards their cells; true while any is moving.
    private bool MoveCrates(int i, float dt)
    {
        GravityRoom r = rooms[i];
        bool moving = false;
        int landed = 0;
        Vector3 landedAt = Vector3.zero;
        for (int c = 0; c < crateCells[i].Length; c++)
        {
            Vector3 target = r.LocalCentre(crateCells[i][c]);
            Vector3 shown = Vector3.MoveTowards(crateShown[i][c], target, (c == pushCrate && i == cur ? pushSpeed : fallSpeed) * dt);
            if (shown != crateShown[i][c])
            {
                moving = true;
                if ((shown - target).sqrMagnitude < 0.0001f && !(c == pushCrate && i == cur))
                {
                    landed++;
                    landedAt += r.transform.TransformPoint(target);
                }
            }
            crateShown[i][c] = shown;
            r.PlaceCrate(c, shown);
        }
        // Crates landing in the same frame make one, slightly louder thud.
        if (landed > 0)
        {
            StageSound.Cue("Crate_Land_Heavy", landedAt / landed, Mathf.Min(1f, .72f + .1f * (landed - 1)));
            crateThudFrame = Time.frameCount;
        }
        return moving;
    }

    // Walking into a crate (towards its centre, along a floor axis) for a moment pushes it a cell.
    private void UpdatePush(float dt)
    {
        GravityRoom r = Room;
        Vector3 wish = WishDirection();
        int candidate = -1;
        Vector3Int dir = Vector3Int.zero;
        if (wish.sqrMagnitude > 0.25f && actor.IsGrounded)
        {
            Vector3Int g = r.Gravity;
            Vector3Int at = r.CellAt(Feet + Vector3.up * 0.3f);
            Vector3 feetLocal = r.transform.InverseTransformPoint(Feet + Vector3.up * 0.3f);
            foreach (Vector3Int h in GravityCube.Dirs)
            {
                if (h == g || h == -g) continue;
                if (Vector3.Dot(wish.normalized, r.WorldDir(h)) < 0.7f) continue;
                int c = System.Array.IndexOf(crateCells[cur], at + h);
                if (c < 0 || (crateShown[cur][c] - r.LocalCentre(crateCells[cur][c])).sqrMagnitude > 0.0001f) continue;
                // Close to it (the body against its face), not off to a side.
                Vector3 delta = r.LocalCentre(at + h) - feetLocal;
                float along = Vector3.Dot(delta, (Vector3)h);
                float lateral = (delta - (Vector3)h * along - (Vector3)g * Vector3.Dot(delta, (Vector3)g)).magnitude;
                if (along > r.Cell * 0.95f || lateral > r.Cell * 0.35f) continue;
                candidate = c;
                dir = h;
            }
        }
        if (candidate < 0 || candidate != pushCrate || dir != pushDir)
        {
            pushCrate = candidate;
            pushDir = dir;
            pushTimer = 0f;
            return;
        }
        pushTimer += dt;
        if (pushTimer < pushHold) return;
        pushTimer = 0f;
        Vector3Int to = crateCells[cur][candidate] + dir;
        if (r.Rules.Solid(to) || System.Array.IndexOf(crateCells[cur], to) >= 0 || PlayerCells(r).Contains(to))
        {
            pushTimer = -0.4f;   // blocked: do not try again at once
            return;
        }
        crateCells[cur][candidate] = to;
        pushesMade++;
        StageSound.PlayAt(NaWaBaSfx.Push, Room.WorldCentre(to), 1f);
    }

    // ---------- for SpaceGravityVisualSync (host) ----------

    public IReadOnlyList<GravityRoom> Rooms => rooms;
}
