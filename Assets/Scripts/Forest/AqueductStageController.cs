using System.Collections.Generic;
using UnityEngine;

// Region 3 (숲, code region 2), game 3: the ruin's water channels. The great stone door is moved
// by water, but the channels are out of line and no water reaches it. Jump next to a channel
// piece to turn it 90°; the water runs at once as far as the pieces connect. The first section
// teaches it with one water wheel; the last one must split the water to both wheels beside the
// door, which then sinks. Wrong connections never fail; the blue plate resets a section.
// 3D channels (2026-12-12, user choice of the terrace + layers mock-ups): the pieces stand on
// terraces and on a deck over ground channels; water only runs level or downhill and falls onto
// the wheels from chutes (AqueductGrid). A jump turns the nearest piece about the player's level.
// Control can change hands at any time (everything stops meanwhile).
// Difficulty (2026-11-30, user choice): every section is played on every difficulty; fewer of
// the turnable pieces start wrong on the easier ones (aqueductTurnShare Easy 0.35 / Normal 0.65 /
// Hard 1 = as built, AqueductGrid.StartPartWay). No section ever starts solved.
[DefaultExecutionOrder(-100)]
public class AqueductStageController : ForestStageBase
{
    [Header("Course (set by the builder)")]
    [SerializeField] private RuinDoor greatDoor;

    [Header("Rules")]
    [Tooltip("Share of the wrongly turned pieces that start wrong (1 = as built). Difficulty overrides it.")]
    [SerializeField, Range(0.2f, 1f)] private float turnShare = 0.65f;
    [SerializeField, Min(0.5f)] private float turnReach = 1.7f;

    private readonly List<AqueductGrid> grids = new List<AqueductGrid>();
    private bool prepared, doorOpened;
    private AqueductPipe aimed;
    private Transform marker;

    protected override string StageId => "aqueduct";
    protected override string StageTitle => "숲 3 · 유적 수로";
    protected override string ChapterSubtitle => "물이 끊긴 유적";
    protected override string ChapterStory => "유적 마당의 멈춘 물레와 굳게 닫힌 석문. 마른 수로가 사방으로 뻗어 있다.";
    protected override string ContinueCaption => "석문 너머, 두 줄기 물길이 금빛 아치 아래로 흐른다.";
    protected override string Hint => "JUMP NEXT TO A CHANNEL: TURN IT  ·  JUMP ON THE BLUE PLATE: RESET";

    protected override string PlayingStatus
    {
        get
        {
            if (doorOpened) return "THE STONE DOOR IS OPEN!";
            int solved = 0, played = 0;
            foreach (AqueductGrid g in grids) if (Played(g)) { played++; if (g.Solved) solved++; }
            AqueductGrid current = Current;
            string wheels = current != null && current.WheelCount > 1 ? Loc.F("  WHEELS {0}/{1}", current.PoweredCount, current.WheelCount) : "";
            return Loc.F("WATER WAY {0}/{1}{2}", Mathf.Min(solved + 1, played), played, wheels);
        }
    }

    private static bool Played(AqueductGrid g) => g != null;   // every section, every difficulty

    private AqueductGrid Current
    {
        get
        {
            foreach (AqueductGrid g in grids) if (Played(g) && !g.Solved) return g;
            return null;
        }
    }

    protected override void ApplyDifficulty(NaWaBaDifficulty difficulty) => turnShare = difficulty.AqueductTurnShare;

    protected override bool Setup()
    {
        grids.AddRange(AllInScene<AqueductGrid>());
        if (grids.Count == 0)
        {
            Debug.LogError("AqueductStageController: 수로 퍼즐이 없습니다. 'NaWaBa > 숲 유적 수로 만들기 (Stage_Aqueduct)'를 실행하세요.", this);
            return false;
        }
        return true;
    }

    protected override void OnStageEnabled()
    {
        actor.JumpPressed += OnJump;
        foreach (AqueductGrid g in grids) g.SolvedNow += OnSolved;
        if (marker == null) marker = BuildMarker();
    }

    protected override void OnStageDisabled()
    {
        if (actor != null) actor.JumpPressed -= OnJump;
        foreach (AqueductGrid g in grids) if (g != null) g.SolvedNow -= OnSolved;
        if (marker != null) marker.gameObject.SetActive(false);
    }

    private void Start()
    {
        if (!Initialized || prepared) return;
        prepared = true;
        foreach (AqueductGrid g in grids) g.StartPartWay(turnShare);
        Debug.Log($"[Aqueduct] {grids.Count} sections, turn share {turnShare:0.##}: wrong pieces " +
                  string.Join("/", grids.ConvertAll(g => g.WrongAtStart.ToString())), this);
    }

    // The great door -> the sections (last first) -> the player.
    protected override List<Vector3> IntroRoute()
    {
        var route = new List<Vector3>();
        if (greatDoor != null) route.Add(greatDoor.transform.position);
        for (int i = grids.Count - 1; i >= 0; i--) route.Add(grids[i].transform.position);
        route.Add(actor.transform.position);
        return route;
    }

    protected override void OnPausedChanged(bool paused)
    {
        foreach (AqueductGrid g in grids) g.Frozen = paused;
        if (greatDoor != null) greatDoor.Frozen = paused;
    }

    protected override void Tick(float dt)
    {
        aimed = Nearest();
        if (marker == null) return;
        marker.gameObject.SetActive(aimed != null);
        if (aimed != null)
        {
            // A small spinning gem over the piece a jump would turn.
            marker.position = aimed.transform.position + Vector3.up * (1.5f + Mathf.Sin(Time.time * 5f) * 0.12f);
            marker.rotation = Quaternion.Euler(45f, Time.time * 120f, 45f);
        }
    }

    private const float ReachBelow = 1.3f, ReachAbove = 1.6f;

    private AqueductPipe Nearest()
    {
        AqueductPipe best = null;
        float bestSq = turnReach * turnReach;
        Vector3 p = actor.transform.position;
        foreach (AqueductGrid g in grids)
        {
            if (g.Solved || !Played(g) || (g.Gate != null && g.Gate.ShownOpen)) continue;
            foreach (AqueductPipe pipe in g.Pieces)
            {
                if (!pipe.Rotatable) continue;
                Vector3 d = pipe.transform.position - p;
                // 3D channels: only pieces about the player's level (a terrace step up or down;
                // not the deck overhead nor the ground under it).
                if (d.y < -ReachBelow || d.y > ReachAbove) continue;
                d.y = 0f;
                if (d.sqrMagnitude < bestSq) { bestSq = d.sqrMagnitude; best = pipe; }
            }
        }
        return best;
    }

    private void OnJump()
    {
        if (phase != Phase.Playing || handoff.Paused || IntroPlaying) return;
        AqueductPipe pipe = Nearest();
        if (pipe != null && pipe.Grid.TryTurn(pipe)) LearnHint(Hint);
    }

    // Game player's PC during its turn (this controller is off there; the host turns the piece).
    internal void PredictTurnSound()
    {
        AqueductPipe pipe = Nearest();
        // Every wheel turning: the section is done (or about to be); the host decides.
        if (pipe != null && !pipe.Grid.EveryWheelTurns) StageSound.Predict(NaWaBaSfx.Rotate, pipe.transform.position);
    }

    public void OnGridReset(AqueductGrid grid)
    {
        if (phase == Phase.Playing) Show("CHANNELS RESET");
    }

    private void OnSolved(AqueductGrid grid)
    {
        if (!isActiveAndEnabled) return;
        RunRecord.Player player = RunRecord.Current(gateway);
        actor.SetRespawnPoint(actor.transform.position, actor.transform.rotation);
        if (Current == null)
        {
            doorOpened = true;
            if (greatDoor != null) greatDoor.Open();
            Show("THE WHEELS TURN... THE STONE DOOR OPENS!", 3f);
            StageSound.Play(NaWaBaSfx.Checkpoint);
            Report("checkpoint", $"{player.Name} 마지막 물길을 이었다! 석문이 열립니다");
        }
        else
        {
            Show("THE WHEEL TURNS! A GATE OPENS", 2.5f);
            StageSound.Play(NaWaBaSfx.Checkpoint);
            Report("checkpoint", $"{player.Name} 물레 작동! ({grid.Label})");
        }
        Debug.Log($"[Aqueduct] {grid.name} solved by {player.Name}", this);
    }

    // Called by AqueductExit.
    public void OnExitReached()
    {
        if (phase != Phase.Playing || handoff.Paused || !doorOpened) return;
        Clear();
    }

    // The clear: the player walks on into the temple passage (user request 2026-11-30: it has to
    // feel like going into the temple), seen from the doorway behind them, until the fade.
    private const float WalkInSpeed = 2.6f;
    private const float WalkInDepth = 20f;   // m behind the door's line (the inner doorway is at 24)
    private bool walkingIn;
    private Vector3 walkFrom, walkAxis;

    protected override void OnClearOutro()
    {
        if (greatDoor == null) return;
        walkAxis = greatDoor.transform.forward;
        walkAxis.y = 0f;
        walkAxis = walkAxis.sqrMagnitude > 0.0001f ? walkAxis.normalized : actor.transform.forward;
        walkFrom = greatDoor.transform.position;   // x/z of the door (it has sunk into the floor)
        walkFrom.y = actor.transform.position.y;
        walkingIn = true;
        if (followCamera == null) return;
        Vector3 eye = walkFrom - walkAxis * 3.5f + Vector3.up * 2.6f;
        Vector3 deep = walkFrom + walkAxis * (WalkInDepth + 3f) + Vector3.up * 1.4f;
        StageOutroShot.For(followCamera).Play(eye, deep, 1.2f, nextStageDelay, followCamera, false, false, null);
    }

    protected override void TickOutro(float dt)
    {
        if (!walkingIn) return;
        Vector3 p = actor.transform.position;
        float along = Vector3.Dot(p - walkFrom, walkAxis);
        // Towards the middle of the passage while going in.
        Vector3 aim = walkFrom + walkAxis * Mathf.Min(along + 3f, WalkInDepth);
        aim.y = p.y;
        Vector3 to = aim - p;
        if (along >= WalkInDepth - 0.3f || to.sqrMagnitude < 0.04f)
        {
            actor.ScriptedVelocity = Vector3.zero;
            return;
        }
        Vector3 velocity = to.normalized * WalkInSpeed;
        Vector3 next = p + velocity * dt;
        Quaternion face = Quaternion.LookRotation(velocity, Vector3.up);
        actor.transform.SetPositionAndRotation(next, face);
        if (actor.TryGetComponent(out Rigidbody body))
        {
            body.position = next;
            body.rotation = face;
        }
        actor.ScriptedVelocity = velocity;
        actor.ScriptedGrounded = true;
    }

    private void OnDestroy()
    {
        if (walkingIn && actor != null) actor.ScriptedVelocity = null;
    }

    private Transform BuildMarker()
    {
        GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ring.name = "Channel Marker";
        ring.transform.localScale = Vector3.one * 0.35f;
        Destroy(ring.GetComponent<Collider>());
        RuntimeMaterials.Paint(ring.GetComponent<Renderer>(), new Color(1f, 0.9f, 0.35f));
        ring.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ring.SetActive(false);
        return ring.transform;
    }
}
