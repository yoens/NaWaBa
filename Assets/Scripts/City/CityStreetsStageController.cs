using System.Collections.Generic;
using UnityEngine;

// Region 4 (도시, code region 3), game 1: the repeating streets (사용자 기획 2026-12-03).
// One crossroads, four streets. Every street ends in a thick mist; there the player is moved
// unseen to the mist at the far end of the opposite street, walking back into the same crossroads.
// 2026-12-07 (user: "군중들이 아무도 가지 않는 길 찾기", replaces the 2026-12-04 courier to follow):
// a crowd walks about the crossroads, comes out of any street (the right one too) and leaves by the
// other three, never by the right one. The street nobody walks into is the way:
//   - Down the right street: the "next" crossroads (the same place, lamps dark again, the tower
//     nearer, a fresh and bigger crowd; from the second one some stop at the right street's mouth
//     and turn away to another street).
//   - Any other street brings the player back to the same crossroads, its lamp lit ("tried here").
//     The way does not change within a crossroads.
// Every wrong street gets walkers in turn (the least used first), so the empty one shows up soon.
// No failing; control can change hands at any time (everything stops meanwhile).
// Difficulty: crossroads to pass (cityStreetCrossings 4/5/6).
[DefaultExecutionOrder(-100)]
public class CityStreetsStageController : ForestStageBase
{
    [Header("Map (set by the builder)")]
    [SerializeField] private CityStreetsLook look;

    [Header("Rules")]
    [SerializeField, Range(2, 10)] private int crossings = 5;
    [SerializeField, Min(0.5f)] private float walkSpeedMin = 1.9f;       // 2026-12-07: a little faster (was 1.3-2.1)
    [SerializeField, Min(0.5f)] private float walkSpeedMax = 2.7f;
    [SerializeField, Min(1)] private int crowdAtFirst = 5;               // passers-by at the first crossroads (+1 each)
    [SerializeField, Range(0f, 1f)] private float mouthFeint = 0.3f;     // from the 2nd crossroads: stop at the right mouth, turn away

    private const float Mouth = 4.6f;      // where a street meets the crossroads
    private const float Doorway = 33f;     // where people disappear down a street (past the loop line)
    private const float EnterAt = 24f;     // where they come back from, in the mist

    private int crossing;
    private int arrivedFrom = -1;       // the street the player came in by (never the right one)
    private int right = -1;
    private int tried;
    private int wrongTurns;
    private float loopCooldown;     // a game player's PC may still report the old spot for a moment
    private readonly int[] leftBy = new int[4];   // walkers sent down each street at this crossroads
    private readonly CitySymbol.Look[] looks = new CitySymbol.Look[4];
    private readonly List<CityWalker> passersBy = new List<CityWalker>();
    private Transform crowd;
    private System.Random random;
    private bool prepared;

    protected override string StageId => "citystreets";
    protected override string StageTitle => "도시 1 · 반복되는 거리";
    protected override string ChapterSubtitle => "밤의 교차로";
    protected override string ChapterStory => "어느 골목으로 가도 다시 같은 교차로. 사람들만 바쁘게 오간다.";
    protected override string ContinueCaption => "드디어 빌딩 앞 — 유리문 안쪽에 엘리베이터가 열려 있다";
    protected override string RegionClearText => "도시의 보물을 찾았다! 지역 클리어";
    protected override string Hint => "";   // 2026-12-07 user: no explanation for this game

    protected override string PlayingStatus => Loc.F("CROSSROADS {0}/{1}", Mathf.Min(crossing + 1, crossings), crossings);

    protected override void ApplyDifficulty(NaWaBaDifficulty difficulty) => crossings = difficulty.CityStreetCrossings;

    protected override bool Setup()
    {
        if (look == null) look = FindInScene<CityStreetsLook>();
        if (look == null)
        {
            Debug.LogError("CityStreetsStageController: 거리가 없습니다. 'NaWaBa > 도시 반복되는 거리 만들기 (Stage_CityStreets)'를 실행하세요.", this);
            return false;
        }
        passersBy.AddRange(AllInScene<CityWalker>());
        if (passersBy.Count == 0)
            Debug.LogError("CityStreetsStageController: 행인(CityWalker)이 없습니다. 'NaWaBa > 도시 거리 행인 만들기 (Stage_CityStreets)'를 실행하세요.", this);
        else crowd = passersBy[0].transform.parent;
        random = new System.Random(System.Environment.TickCount);
        return true;
    }

    private void Start()
    {
        if (!Initialized || prepared) return;
        prepared = true;
        NewCrossing();
    }

    protected override List<Vector3> IntroRoute()
    {
        Transform t = look.transform;
        return new List<Vector3>
        {
            t.TransformPoint(new Vector3(0f, 22f, 60f)),
            t.TransformPoint(new Vector3(0f, 9f, 8f)),
            actor.transform.position,
        };
    }

    // The crowd also walks while the opening shot plays.
    protected override void Update()
    {
        base.Update();
        if (prepared && phase == Phase.Intro && !handoff.Paused) StepCrowd(Time.deltaTime);
    }

    private void NewCrossing()
    {
        tried = 0;
        do right = random.Next(4); while (right == arrivedFrom);
        Debug.Log($"[CityStreets] crossroads {crossing + 1}/{crossings}: street {right} is the way (nobody walks into it)", this);
        for (int i = 0; i < 4; i++)
        {
            looks[i] = CitySymbol.Look.Whole;
            leftBy[i] = 0;
        }
        ShowLook();
        ResetCrowd();
    }

    // A fresh crowd for a new crossroads (the player is in the mist meanwhile): some already about
    // in the middle, the rest coming out of the streets a little later.
    private void ResetCrowd()
    {
        for (int i = 0; i < passersBy.Count; i++)
        {
            CityWalker w = passersBy[i];
            w.Hide(R(0.5f, 4f));
            if (i >= ActivePassersBy || i >= 3 + crossing) continue;
            w.Appear(Crowd(InCrossroads()), Quaternion.Euler(0f, R(0f, 360f), 0f) * Vector3.forward);
            PasserByRoute(w);
        }
    }

    private void ShowLook() => look.Show(crossing, crossings, looks, tried);

    private int ActivePassersBy => crowdAtFirst + crossing;

    protected override void Tick(float dt)
    {
        StepCrowd(dt);
        if (loopCooldown > 0f)
        {
            loopCooldown -= dt;
            return;
        }
        Vector3 p = look.transform.InverseTransformPoint(actor.transform.position);
        for (int street = 0; street < 4; street++)
        {
            Vector3 d = CityStreetsLook.StreetDirection(street);
            float along = Vector3.Dot(p, d);
            float side = Mathf.Abs(Vector3.Dot(p, new Vector3(d.z, 0f, -d.x)));
            if (along > look.LoopAt && side < look.HalfStreet + 1.5f)
            {
                LeaveBy(street, p, along);
                return;
            }
        }
    }

    // ---------- the crowd ----------

    private void StepCrowd(float dt)
    {
        for (int i = 0; i < passersBy.Count; i++)
        {
            CityWalker w = passersBy[i];
            w.Step(dt);
            if (w.Visible && !w.Busy) w.Hide(R(1f, 4f));
            else if (!w.Visible)
            {
                w.HiddenFor -= dt;
                if (w.HiddenFor > 0f || i >= ActivePassersBy) continue;
                int from = GameSession.Difficulty != null && GameSession.Difficulty.DisplayName.Equals("Hard", System.StringComparison.OrdinalIgnoreCase)
                    ? random.Next(4) : OtherStreet(right);
                w.Appear(Crowd(InStreet(from, EnterAt, R(-2f, 2f))), -CityStreetsLook.StreetDirection(from));
                PasserByRoute(w, from);
            }
        }
    }

    // A few stops in the crossroads, maybe a stop at the right street's mouth (never in it), then
    // out by one of the other three streets.
    private void PasserByRoute(CityWalker w, int from = -1)
    {
        w.Route(R(walkSpeedMin, Mathf.Max(walkSpeedMin, walkSpeedMax)));
        if (from >= 0) w.Add(Crowd(InStreet(from, Mouth + 0.5f, R(-1.5f, 1.5f))));
        int stops = 1 + random.Next(2);
        for (int i = 0; i < stops; i++) w.Add(Crowd(InCrossroads()), random.NextDouble() < 0.4 ? R(0.3f, 1.4f) : 0f);
        if (crossing >= 1 && random.NextDouble() < mouthFeint)
            w.Add(Crowd(InStreet(right, Mouth - 0.8f, R(-1.5f, 1.5f))), R(0.4f, 1.2f));
        int to = ExitStreet();
        leftBy[to]++;
        float lane = R(-1.8f, 1.8f);
        w.Add(Crowd(InStreet(to, Mouth + 0.5f, lane)));
        w.Add(Crowd(InStreet(to, Doorway, lane)));
    }

    // Never the right street; mostly the wrong street with the fewest walkers so far, so all three
    // are seen in use soon.
    private int ExitStreet()
    {
        if (random.NextDouble() < 0.25) return OtherStreet(right);
        int best = -1;
        int ties = 0;
        for (int s = 0; s < 4; s++)
        {
            if (s == right) continue;
            if (best < 0 || leftBy[s] < leftBy[best]) { best = s; ties = 1; }
            else if (leftBy[s] == leftBy[best] && random.Next(++ties) == 0) best = s;
        }
        return best;
    }

    private int OtherStreet(int not)
    {
        int s;
        do s = random.Next(4); while (s == not);
        return s;
    }

    // Points in the look's frame (the crossroads), then in the crowd root's frame for the walkers.
    private Vector3 InCrossroads() => new Vector3(R(-3.6f, 3.6f), 0f, R(-3.6f, 3.6f));

    private static Vector3 InStreet(int street, float along, float lane)
    {
        Vector3 d = CityStreetsLook.StreetDirection(street);
        return d * along + new Vector3(d.z, 0f, -d.x) * lane;
    }

    private Vector3 Crowd(Vector3 lookLocal) =>
        crowd != null ? crowd.InverseTransformPoint(look.transform.TransformPoint(lookLocal)) : lookLocal;

    private float R(float a, float b) => a + (float)random.NextDouble() * (b - a);

    private void LeaveBy(int street, Vector3 local, float along)
    {
        RunRecord.Player player = RunRecord.Current(gateway);
        if (street == right)
        {
            crossing++;
            if (crossing >= crossings)
            {
                Report("checkpoint", $"{player.Name} 마지막 교차로를 빠져나왔다!");
                Clear(wrongTurns > 0 ? $" (헤맨 길 {wrongTurns}번)" : "");
                return;
            }
            NaWaBaAudio.Play(NaWaBaSfx.Correct);
            Show(Loc.F("THE TOWER IS NEARER... CROSSROADS {0}/{1}", crossing + 1, crossings), 2.6f);
            Report("checkpoint", $"{player.Name} 아무도 안 가는 길이 맞았다! 교차로 {crossing + 1}/{crossings}");
            arrivedFrom = (street + 2) % 4;
            LoopTo(street, local, along);
            NewCrossing();
            return;
        }
        wrongTurns++;
        tried |= 1 << street;
        NaWaBaAudio.Play(NaWaBaSfx.UiDeny);
        Show("THIS PLACE AGAIN...?", 2.4f);
        LoopTo(street, local, along);
        ShowLook();
    }

    // Into the mist of the opposite street, a little short of its loop line, still walking on.
    private void LoopTo(int street, Vector3 local, float along)
    {
        loopCooldown = 1f;
        Vector3 d = CityStreetsLook.StreetDirection(street);
        Vector3 next = local - d * (along + look.LoopAt - 1.5f);
        Vector3 world = look.transform.TransformPoint(next);
        Quaternion rotation = actor.transform.rotation;
        Vector3 velocity = actorBody != null ? actorBody.linearVelocity : Vector3.zero;
        if (actor.Mirrored)
        {
            // Following a game player's PC: a respawn there moves their character too.
            actor.SetRespawnPoint(world, rotation);
            actor.Respawn();
        }
        else
        {
            actor.TeleportTo(world, rotation);
            if (actorBody != null && !actorBody.isKinematic) actorBody.linearVelocity = velocity;
        }
    }
}
