using System.Collections.Generic;
using UnityEngine;

// Region 4 (도시, code region 3), game 3: the false mirror (사용자 기획 2026-12-03).
// Four mirrors reflect the player; three are false, each subtly wrong in its own way
// (FalseMirrorRoom.Anomaly), and one is true (사용자 변경 2026-12-03, was "three true, one false").
// Walk into a mirror to go through it:
//   - the true mirror: through it into the next mirror room (the same room, a new layout);
//   - a false one: the floor in front of it drops and the player falls -> one life lost, the same
//     mirror room again with a new layout; no lives left -> back to the first mirror room.
// Rules decided by the user (2026-12-03): 3 lives, walk-through choice, a fall on the wrong one,
// a lost life restarts the current room, all lives lost restarts the game; control can change
// hands at any time (everything stops meanwhile). Each retry draws a new true wall and anomalies,
// so remembering a position does not help. The anomalies get subtler room by room.
// Difficulty (proposal, the user will adjust): rooms to pass (falseMirrorPasses Easy 4 / Normal 5
// / Hard 6) and the delay of the late reflection (falseMirrorDelay 1.2 / 0.9 / 0.7 s - large, so
// it is not mistaken for video lag).
[DefaultExecutionOrder(-100)]
public class FalseMirrorStageController : ForestStageBase
{
    [Header("Room (set by the builder)")]
    [SerializeField] private FalseMirrorRoom room;

    [Header("Rules")]
    [SerializeField, Range(1, 10)] private int passesNeeded = 5;
    [SerializeField, Range(1, 5)] private int maxLives = 3;
    [SerializeField, Range(0.3f, 2f)] private float delaySeconds = 0.9f;
    [Tooltip("How close (m) the player's centre must come to a mirror, walking into it, to go through.")]
    [SerializeField, Range(0.4f, 1.5f)] private float enterDistance = 0.75f;

    private enum Move { None, Passing, Falling }

    private int passed;
    private int lives;
    private int lastTrue = -1;
    private Move move;
    private int moveWall = -1;
    private float moveTime;
    private Vector3 moveVelocity;
    private float flash;
    private bool prepared;
    private readonly float[] pushing = new float[4];
    private System.Random random;

    private const float PassSeconds = 1.0f;
    private const float FallSeconds = 1.5f;

    protected override string StageId => "falsemirror";
    protected override string StageTitle => "도시 3 · 거짓 거울";
    protected override string ChapterSubtitle => "거울 방";
    protected override string ChapterStory => "엘리베이터 끝, 사방이 거울로 된 방.";
    protected override string ContinueCaption => "마지막 거울 너머 — 도시 꼭대기 옥상, 저 멀리 금고 빌딩";
    protected override string RegionClearText => "도시의 보물을 찾았다! 지역 클리어";
    protected override string Hint => "WALK INTO A MIRROR: GO THROUGH";
    protected override bool HoldActor => move != Move.None;

    protected override string PlayingStatus =>
        Loc.F("MIRROR {0}/{1}   LIVES {2}", Mathf.Min(passed + 1, passesNeeded), passesNeeded, lives);

    // For FalseMirrorVisualSync (none of it is needed to play; only shown).
    public FalseMirrorRoom Room => room;

    protected override void ApplyDifficulty(NaWaBaDifficulty difficulty)
    {
        passesNeeded = difficulty.FalseMirrorPasses;
        delaySeconds = difficulty.FalseMirrorDelay;
    }

    protected override bool Setup()
    {
        if (room == null) room = FindInScene<FalseMirrorRoom>();
        if (room == null)
        {
            Debug.LogError("FalseMirrorStageController: 거울 방이 없습니다. 'NaWaBa > 도시 거짓 거울 만들기 (Stage_FalseMirror)'를 실행하세요.", this);
            return false;
        }
        random = new System.Random(System.Environment.TickCount);
        lives = maxLives;
        return true;
    }

    private void Start()
    {
        if (!Initialized || prepared) return;
        prepared = true;
        room.DelaySeconds = delaySeconds;
        NewLayout();
        actor.SetRespawnPoint(StartPosition(), StartRotation());
    }

    protected override List<Vector3> IntroRoute()
    {
        // From high above one mirror, over the room, down to the player.
        Vector3 c = room.Center;
        return new List<Vector3>
        {
            c + room.WorldNormal(0) * (room.HalfSize * 0.7f) + Vector3.up * 3f,
            c + Vector3.up * 3.5f,
            actor.transform.position,
        };
    }

    protected override void OnStageDisabled()
    {
        if (actor != null) actor.ScriptedVelocity = null;
    }

    // ---------- the layout of a mirror room ----------

    private void NewLayout()
    {
        int truth;
        do truth = random.Next(4); while (truth == lastTrue);
        lastTrue = truth;
        // Three different anomalies from the pool, shuffled onto the three false walls.
        var pool = new List<FalseMirrorRoom.Anomaly>(Pool(passed));
        for (int i = pool.Count - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            (pool[i], pool[j]) = (pool[j], pool[i]);
        }
        var kinds = new FalseMirrorRoom.Anomaly[4];
        int next = 0;
        for (int i = 0; i < 4; i++)
            if (i != truth) kinds[i] = pool[next++ % pool.Count];
        room.Configure(truth, kinds);
        for (int i = 0; i < 4; i++)
        {
            pushing[i] = 0f;
            room.SetGlassSolid(i, true);
        }
        room.TrapWall = -1;
        room.TrapOpen = 0f;
        room.GlowWall = -1;
        room.Glow = 0f;
        Debug.Log($"[FalseMirror] room {passed + 1}/{passesNeeded}, lives {lives}: wall {truth} is true " +
                  $"(others {kinds[(truth + 1) % 4]}, {kinds[(truth + 2) % 4]}, {kinds[(truth + 3) % 4]})", this);
    }

    // At least three kinds (one per false mirror). Early rooms may use the plain gold mark; later
    // rooms only the differences that need watching (jump, turn around, wait).
    private FalseMirrorRoom.Anomaly[] Pool(int index)
    {
        float f = passesNeeded <= 1 ? 1f : index / (float)(passesNeeded - 1);
        if (f < 0.5f)
            return new[] { FalseMirrorRoom.Anomaly.Mark, FalseMirrorRoom.Anomaly.NoJump, FalseMirrorRoom.Anomaly.Facing, FalseMirrorRoom.Anomaly.Delay };
        return new[] { FalseMirrorRoom.Anomaly.NoJump, FalseMirrorRoom.Anomaly.Facing, FalseMirrorRoom.Anomaly.Delay };
    }

    private Vector3 StartPosition() => room.transform.TransformPoint(new Vector3(0f, 0.05f, -1.2f));
    private Quaternion StartRotation() => Quaternion.LookRotation(room.WorldNormal(0), Vector3.up);

    // ---------- playing ----------

    protected override void Tick(float dt)
    {
        flash = Mathf.Max(0f, flash - dt * 2.5f);
        if (move != Move.None)
        {
            TickMove(dt);
            return;
        }

        Vector3 wish = WishDirection();
        Vector3 velocity = actor.MotionVelocity;
        velocity.y = 0f;
        for (int i = 0; i < 4; i++)
        {
            room.Measure(actor.transform.position, i, out float toPlane, out float along);
            Vector3 n = room.WorldNormal(i);
            bool inFront = toPlane < enterDistance && Mathf.Abs(along) < room.MirrorWidth * 0.5f - 0.15f;
            bool walkingIn = Vector3.Dot(wish, n) > 0.4f || Vector3.Dot(velocity, n) > 0.6f;
            pushing[i] = inFront && walkingIn ? pushing[i] + dt : 0f;
            if (pushing[i] >= 0.15f)
            {
                Choose(i);
                return;
            }
        }
    }

    private void Choose(int wall)
    {
        move = wall == room.TrueWall ? Move.Passing : Move.Falling;
        moveWall = wall;
        moveTime = 0f;
        Vector3 n = room.WorldNormal(wall);
        moveVelocity = n * 2.2f;
        room.GlowWall = wall;
        room.Glow = 0f;
        if (move == Move.Passing)
        {
            room.SetGlassSolid(wall, false);
            StageSound.Cue("Mirror_Pass_Shimmer");
        }
        else
        {
            room.TrapWall = wall;
            StageSound.Cue("Mirror_Glass_Crack");
        }
        actor.ScriptedGrounded = true;
        actor.ScriptedVelocity = moveVelocity;
    }

    private void TickMove(float dt)
    {
        moveTime += dt;
        Vector3 p = actor.transform.position;
        if (move == Move.Passing)
        {
            room.Glow = Mathf.Clamp01(moveTime / (PassSeconds * 0.8f));
            flash = Mathf.Max(flash, Mathf.Clamp01((moveTime - PassSeconds * 0.5f) / (PassSeconds * 0.5f)));
            MoveActor(p + moveVelocity * dt, moveVelocity, true);
            if (moveTime >= PassSeconds) Passed();
            return;
        }

        // Falling: a step forward while the floor gives way, then down into the dark.
        room.TrapOpen = Mathf.Clamp01(moveTime / 0.35f);
        room.Glow = Mathf.Clamp01(moveTime / 0.25f) * (1f - Mathf.Clamp01((moveTime - 0.6f) / 0.6f));
        if (moveTime > 0.2f)
        {
            moveVelocity.x *= Mathf.Exp(-3f * dt);
            moveVelocity.z *= Mathf.Exp(-3f * dt);
            moveVelocity.y = Mathf.Max(moveVelocity.y - 22f * dt, -12f);
        }
        MoveActor(p + moveVelocity * dt, moveVelocity, moveTime <= 0.2f);
        if (moveTime >= FallSeconds) Fallen();
    }

    private void MoveActor(Vector3 next, Vector3 velocity, bool grounded)
    {
        Vector3 flat = new Vector3(velocity.x, 0f, velocity.z);
        Quaternion face = flat.sqrMagnitude > 0.01f ? Quaternion.LookRotation(flat, Vector3.up) : actor.transform.rotation;
        actor.transform.SetPositionAndRotation(next, face);
        if (actorBody != null)
        {
            actorBody.position = next;
            actorBody.rotation = face;
        }
        actor.ScriptedVelocity = velocity;
        actor.ScriptedGrounded = grounded;
    }

    private void Passed()
    {
        passed++;
        LearnHint(Hint);
        RunRecord.Player player = RunRecord.Current(gateway);
        if (passed >= passesNeeded)
        {
            Report("checkpoint", $"{player.Name} 마지막 거울을 통과!");
            Clear();
            return;
        }
        StageSound.Play(NaWaBaSfx.Checkpoint);
        Show(Loc.F("THE TRUE MIRROR! ROOM {0}/{1}", passed + 1, passesNeeded), 2.4f);
        Report("checkpoint", $"{player.Name} 진짜 거울 통과! ({passed}/{passesNeeded})");
        EndMove();
    }

    private void Fallen()
    {
        RunRecord.Player player = RunRecord.NoteFail(gateway);
        lives--;
        StageChapter.Blink(0.4f);
        if (lives <= 0)
        {
            passed = 0;
            lives = maxLives;
            lastTrue = -1;
            Show("NO LIVES LEFT - BACK TO THE FIRST MIRROR", 3f);
            Report("failed", $"{player.Name} 거짓 거울에 빠졌다! 목숨을 모두 잃어 처음 거울부터");
        }
        else
        {
            Show(Loc.F("A FALSE MIRROR! LIVES {0}", lives), 2.6f);
            Report("failed", $"{player.Name} 거짓 거울에 빠졌다! 남은 목숨 {lives}");
        }
        EndMove();
    }

    // Back to the middle of the room, a new layout; the actor is let go by HoldActor next frame
    // (unfreezing also moves a game player's PC here).
    private void EndMove()
    {
        move = Move.None;
        moveWall = -1;
        actor.ScriptedVelocity = null;
        actor.ScriptedGrounded = true;
        actor.TeleportTo(StartPosition(), StartRotation());
        if (followCamera != null) followCamera.ResetBehindTarget();
        NewLayout();
    }

    // The last true mirror: keep walking into it while the next game is announced.
    protected override void OnClearOutro()
    {
        if (moveWall < 0) return;
        room.Glow = 1f;
    }

    protected override void TickOutro(float dt)
    {
        if (moveWall < 0) return;
        moveTime += dt;
        flash = Mathf.Clamp01(flash + dt);
        if (moveTime < PassSeconds + 1.2f)
            MoveActor(actor.transform.position + moveVelocity * dt, moveVelocity, true);
        else actor.ScriptedVelocity = Vector3.zero;
    }

    private void OnDestroy()
    {
        if (actor != null) actor.ScriptedVelocity = null;
    }

    protected override void DrawGameGUI() => DrawFlash();

    protected override void OnGUI()
    {
        base.OnGUI();
        if (phase == Phase.Advancing) DrawFlash();
    }

    private void DrawFlash()
    {
        if (flash <= 0.01f) return;
        NaWaBaGUI.Fill(new Rect(0f, 0f, NaWaBaGUI.W, NaWaBaGUI.H), new Color(1f, 1f, 1f, flash * 0.85f));
    }
}
