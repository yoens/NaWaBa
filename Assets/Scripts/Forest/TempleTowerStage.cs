using UnityEngine;

// Prototype B of NAWABA_SPEC_JungleTemple.md (scene Proto_JungleTemple_B_Tower, outside the
// region list): the clues are painted on the chamber roofs and read from the watchtower in
// the hub, the devices are under those roofs. Same keys, journal, hints and state rules as A.
public sealed class TempleTowerStage : ForestStageBase
{
    public const string PrototypeScene = "Proto_JungleTemple_B_Tower";
    private TempleTowerView view;
    private TempleTowerState State => view.State;
    private TempleTowerDevice target;
    private float seconds, ceremony;
    // The tower rope: one E climbs all the way up, one E on top slides down.
    private int rope;                      // 0 none, +1 near the foot, -1 near the top
    private readonly System.Collections.Generic.List<Vector3> ropePath = new System.Collections.Generic.List<Vector3>();
    private float ropeAt;
    private bool Riding => ropePath.Count > 0;
    // In the region (Stage_Vault) the gallery ends at the forest's treasure: it opens, then the
    // carry-home shot and the region result. The prototype scene has no chest and ends at once.
    [SerializeField] private TreasureChestFx treasure;
    [SerializeField, Min(0f)] private float treasureDelay = 2.5f;
    private float treasureLeft = -1;
    protected override TreasureChestFx ReturnTreasure => treasure;
    private bool Aiming => view != null && State != null && State.pumping >= 0;
    protected override bool HoldActor => Riding || Aiming || treasureLeft > 0;
    protected override bool CountingPlay => Aiming || !HoldActor;
    private int activeRoom;
    protected override string StageId => "jungle_temple_tower";
    protected override string StageTitle => "숲 4 · 전망탑 신전";
    protected override string ChapterSubtitle => "지붕 위에 그려진 길";
    protected override string ChapterStory => treasure != null ? "석문을 지난 물줄기가 두 화로 사이로 흐른다. 그 너머에 전망탑이 서 있다." : "덩굴 너머로 낡은 전망탑이 네 지붕을 내려다본다.";
    protected override string ContinueCaption => "";
    protected override string RegionClearText => treasure != null ? base.RegionClearText : "전망탑 신전을 빠져나왔다!";
    protected override string Controls => "move,jump,look,interact,journal";
    // Top line: where you are and the journal key (always there); the bottom hint is only what the
    // device / rope in front of you does.
    protected override string PlayingStatus =>
        Loc.T(State.exitOpen != 0 ? "열린 회랑" : TempleTowerView.Rooms[activeRoom]) + "   ·   " + (WebRunner ? "J" : "Tab") + ": " + Loc.T("일지");
    private bool WebRunner => inputRouter.IsRemoteControl && gateway != null && !gateway.IsPlayerTurn;
    protected override bool ApprovalAllowedNow => ceremony <= 0 && treasureLeft <= 0;
    private string AimHint => Loc.T("WASD: AIM") + "  ·  " + (WebRunner ? "G" : "E") + ": " + Loc.T("LET GO");
    protected override string Hint
    {
        get
        {
            string use = rope != 0 ? Loc.T(rope > 0 ? "로프 타고 오르기" : "로프 타고 내려가기") : target != null ? Loc.T(target.station.kind == TempleDevice.Lever ? "코끼리 부리기" : target.Prompt) : null;
            if (Riding) return "";
            if (Aiming) return State.Jetting ? AimHint : "";
            return use != null ? (WebRunner ? "G" : "E") + ": " + use : "";
        }
    }
    protected override bool Setup()
    {
        view = FindInScene<TempleTowerView>();
        if (view == null) return false;
        view.Ensure(); return true;
    }
    protected override void OnStageDisabled() => NaWaBaAudio.SetTempleEscapeTempo(false);
    // The top line keeps the room name; what a device says goes right under it (and under the
    // toast and the jar levels there), clear of the runner in the middle of the picture.
    protected override bool MessagesOnStatus => false;
    protected override void DrawGameGUI()
    {
        view.DrawHud();
        string said = ShownMessage;
        if (string.IsNullOrEmpty(said)) return;
        NaWaBaGUI.Banner(said,UITone.Panel,NaWaBaGUI.H * .1f + 54f + TempleTowerView.StackGap,42f,18);
    }
    private SceneSound jetSound;
    private int heardJar = -1;
    private float nextJarSound;

    protected override void Tick(float dt)
    {
        var s = State; activeRoom = view.RoomAt(actor.transform.position);
        seconds += dt;
        if (seconds >= 1)
        {
            int elapsed = (int)seconds; seconds -= elapsed;
            s.idle[activeRoom] += elapsed;
        }
        ceremony = Mathf.Max(0,ceremony - dt);
        if (treasureLeft > 0)
        {
            treasureLeft -= dt; view.Render();
            if (treasureLeft <= 0) Clear();
            return;
        }
        if (Riding) { Ride(dt); view.Render(); return; }
        target = view.Select(actor.transform); s.focus = target != null ? target.NetId : -1;
        rope = RopeNear();
        if (rope != 0) { target = null; s.focus = -1; }
        if (activeRoom == 2 && !TempleTowerState.Has(s.solved,1) || Aiming) Elephants(s,dt);
        Water(s);
        if (inputRouter.ConsumeJournal()) s.journal ^= 1;
        if (Aiming)
        {
            target = null; rope = 0; s.focus = -1;
            if (inputRouter.ConsumeInteract() && s.Jetting) Use(Handle(s.pumping));
            view.Render(); return;
        }
        if (inputRouter.ConsumeInteract())
        {
            if (rope != 0) StartRope(rope > 0);
            else if (target != null) Use(target);
        }
        view.Render();
        Vector3 p = view.transform.InverseTransformPoint(actor.transform.position);
        if (s.exitOpen != 0 && p.z > TempleTowerView.EscapeZ && Mathf.Abs(p.x - 8) < 3)
        {
            s.escaped = 1; NaWaBaAudio.SetTempleEscapeTempo(false);
            if (treasure != null && !treasure.IsOpen)
            {
                treasure.Open(); treasureLeft = Mathf.Max(.01f,treasureDelay); s.focus = -1;
                Show("TREASURE!",treasureDelay);
            }
            else Clear();
        }
    }
    private void Use(TempleTowerDevice device)
    {
        var s = State; int solved = s.solved, fire = s.fire, open = s.exitOpen;
        if (!device.Interact(s)) return;
        var d = device.station; var who = RunRecord.Current(gateway);
        switch (d.kind)
        {
            case TempleDevice.Readable:
                Show(view.Observation(s.PageOf(d.index)) + "  ·  " + Loc.T("일지에 기록됨 (Tab)"),6); break;
            case TempleDevice.Hint:
                int level = Mathf.Min(3,s.idle[d.room] / 240);
                if (level > 0) who.TempleHints++;
                Show(HintText(view,d.room,level),6); break;
            default:
                // What the press changed, so the room's reaction is never silent.
                string said = Result(d);
                if (said != "") Show(said,4); break;
        }
        if (d.kind == TempleDevice.Lever)
        {
            StageSound.Cue(LeverCue(s.pumping == d.index), device.transform.position);
        }
        else StageSound.PlayAt(SoundOf(d.kind),device.transform.position);
        Solved(solved);
        if (fire != 3 && s.fire == 3) Ceremony();
        if (open != s.exitOpen)
        {
            Report("puzzle_solved",who.Name + " · 봉인 문 해결!");
            NaWaBaAudio.SetTempleEscapeTempo(true); Ceremony();
        }
    }
    private static NaWaBaSfx SoundOf(TempleDevice kind) => kind switch {
        TempleDevice.Statue or TempleDevice.Mirror or TempleDevice.Dial => NaWaBaSfx.Rotate,
        TempleDevice.Socket => NaWaBaSfx.Correct,
        TempleDevice.Readable or TempleDevice.Hint => NaWaBaSfx.Discover, _ => NaWaBaSfx.Grab };
    private static string LeverCue(bool pumping) => pumping ? "Temple_WaterJet_Fire" : "Temple_Pump_Stroke";

    // ---------- a game player's PC (this controller is off there) ----------

    // Its own E: the device or rope in front answers at once; the host's copy is skipped then.
    internal void PredictPressSound()
    {
        if (view == null || State == null || actor == null || treasureLeft > 0) return;
        if (RopeNear() != 0) { StageSound.Predict(NaWaBaSfx.Grab,actor.transform.position); return; }
        TempleTowerDevice device = view.Select(actor.transform);
        if (device == null) return;
        var d = device.station;
        if (d.kind == TempleDevice.Lever) StageSound.PredictCue(LeverCue(State.pumping != d.index),device.transform.position);
        else StageSound.Predict(SoundOf(d.kind),device.transform.position);
    }

    private float heardWaterTime = -1, waterMovedAt = -10;
    // The jet's sound while the host's elephant is spraying (silent while it stands still in a pause).
    internal void TickClientJet()
    {
        if (view == null || State == null || !State.Jetting) { heardWaterTime = -1; return; }
        if (State.waterTime != heardWaterTime) { heardWaterTime = State.waterTime; waterMovedAt = Time.unscaledTime; }
        if (Time.unscaledTime - waterMovedAt < .3f) SustainJet();
    }
    private void SustainJet() => SceneSound.Sustain(ref jetSound,view.transform,"Water_Flow_Loop",.4f,false);

    private int RopeNear()
    {
        if (State.fire != 3) return 0;
        Vector3 p = view.transform.InverseTransformPoint(actor.transform.position);
        Vector2 flat = new Vector2(p.x,p.z);
        if (p.y < 1.5f && Vector2.Distance(flat,new Vector2(TempleTowerView.RopeFoot.x,TempleTowerView.RopeFoot.z)) < 1.4f) return 1;
        if (p.y > TempleTowerView.TowerTop - .8f && Vector2.Distance(flat,new Vector2(TempleTowerView.RopeTop.x,TempleTowerView.RopeTop.z)) < 1.1f) return -1;
        return 0;
    }
    private void StartRope(bool up)
    {
        float top = TempleTowerView.TowerTop;
        Vector3 foot = TempleTowerView.RopeFoot, hang = new Vector3(foot.x,0,foot.z-.55f);
        ropePath.Clear();
        ropePath.Add(view.transform.InverseTransformPoint(actor.transform.position));
        if (up)
        {
            ropePath.Add(hang); ropePath.Add(hang + Vector3.up * (top - .7f));
            ropePath.Add(new Vector3(0,top + .45f,TempleTowerView.RopeTop.z)); ropePath.Add(TempleTowerView.RopeArrive);
        }
        else
        {
            ropePath.Add(TempleTowerView.RopeTop + Vector3.up * .4f); ropePath.Add(hang + Vector3.up * (top - .7f));
            ropePath.Add(hang); ropePath.Add(TempleTowerView.RopeLeave);
        }
        ropeAt = 0;
        StageSound.PlayAt(NaWaBaSfx.Grab,actor.transform.position);
        // A game player's PC moves the character itself: the host just puts it at the end.
        if (actor.Mirrored) { Vector3 end = ropePath[ropePath.Count - 1]; ropePath.Clear(); Place(end,up); }
    }
    // Climbing is slower than sliding; the corner pieces are short hops.
    private void Ride(float dt)
    {
        bool up = ropePath[ropePath.Count - 1].y > ropePath[0].y;
        Vector3 from = ropePath[0], to = ropePath[1];
        float speed = Mathf.Abs(to.y - from.y) > 2 ? (up ? 6.5f : 10f) : 3.5f;
        float len = Vector3.Distance(from,to);
        ropeAt += dt * speed;
        Vector3 local = len < .01f ? to : Vector3.Lerp(from,to,Mathf.Clamp01(ropeAt / len));
        Vector3 v = len < .01f ? Vector3.zero : (to - from) / len * speed;
        Vector3 world = view.transform.TransformPoint(local);
        // On the rope the character faces the tower (north); walking off it faces the way it goes.
        Vector3 flat = Mathf.Abs(to.y - from.y) > .5f ? Vector3.forward : new Vector3(to.x - from.x,0,to.z - from.z);
        Quaternion face = flat.sqrMagnitude > .001f ? view.transform.rotation * Quaternion.LookRotation(flat) : actor.transform.rotation;
        actor.transform.SetPositionAndRotation(world,face);
        var body = actor.GetComponent<Rigidbody>();
        if (body != null) { body.position = world; body.rotation = face; }
        actor.ScriptedVelocity = view.transform.TransformDirection(v);
        actor.ScriptedGrounded = Mathf.Abs(to.y - from.y) < .5f;
        if (ropeAt >= len)
        {
            ropeAt = 0; ropePath.RemoveAt(0);
            if (ropePath.Count < 2)
            {
                Vector3 end = ropePath[0]; ropePath.Clear();
                actor.ScriptedVelocity = null;
                Place(end,up);
            }
        }
    }
    // Ends a ride through the respawn path, so every PC (and the runner's) gets the position.
    private void Place(Vector3 local, bool up)
    {
        Vector3 keepPos = actor.RespawnPosition; Quaternion keepRot = actor.RespawnRotation; bool had = actor.HasCheckpoint;
        actor.SetRespawnPoint(view.transform.TransformPoint(local + Vector3.up * .05f),view.transform.rotation * Quaternion.Euler(0,up ? 0 : 180,0));
        actor.Respawn();
        if (had) actor.SetRespawnPoint(keepPos,keepRot); else actor.ClearRespawnPoint();
        StageSound.PlayAt(NaWaBaSfx.Land,actor.transform.position);
    }

    // A room just solved (by a device or by crossing the water): record, respawn point, ceremony.
    private void Solved(int before)
    {
        var s = State;
        if (s.solved == before) return;
        var who = RunRecord.Current(gateway);
        int room = 0; while (TempleTowerState.Has(before,room) || !TempleTowerState.Has(s.solved,room)) room++;
        who.TempleDevices++; if (s.usedHints[room + 1] == 0) who.TempleRoomsWithoutHint++;
        actor.SetRespawnPoint(view.transform.TransformPoint(new Vector3(0,.12f,14)),view.transform.rotation);
        string name = TempleTowerView.Rooms[room + 1];
        Show(Loc.F("{0} SOLVED!",Loc.T(name)),4);
        Report("puzzle_solved",who.Name + " · " + name + " 해결!"); Ceremony();
    }

    private TempleTowerDevice Handle(int lane)
    {
        foreach (var device in view.Devices)
            if (device.station.kind == TempleDevice.Lever && device.station.index == lane) return device;
        return null;
    }
    // The jars drift and leak; the elephant whose handle is held follows the runner's keys.
    private void Elephants(TempleTowerState s, float dt)
    {
        Vector2 steer = Aiming && inputRouter.isActiveAndEnabled ? Vector2.ClampMagnitude(inputRouter.ReadMove(),1f) : Vector2.zero;
        int lane = s.pumping;
        if (s.AdvanceWater(dt,steer))
        {
            StageSound.Cue("Temple_Stepstone_Lock",view.StoneSoundPoint(lane));
            Show(Loc.F("STEPPING STONE {0}/3",lane + 1),3);
            LearnHint(AimHint);
        }
        if (s.Jetting) SustainJet();
        int jar = s.JarUnderJet();
        if (jar >= 0 && jar != heardJar && Time.time >= nextJarSound)
        {
            nextJarSound = Time.time + .5f;
            StageSound.Cue("Temple_Jar_Hit",view.JarSoundPoint(lane,jar));
        }
        heardJar = jar;
    }

    // Water chamber: reaching the landing solves it; falling into the stream (or a stone sinking
    // under the runner) puts the runner back on the entrance ledge, nothing else is lost.
    private void Water(TempleTowerState s)
    {
        Vector3 p = view.transform.InverseTransformPoint(actor.transform.position);
        if (!TempleTowerState.Has(s.solved,1))
        {
            int before = s.solved;
            if (s.CrossWater())
            {
                Solved(before); StageSound.Play(NaWaBaSfx.Correct);
                Show(Loc.T("코끼리들이 코를 높이 든다. 징검돌이 그대로 남았다."),5);
            }
        }
        if (TempleTowerView.InStream(p) && p.y < TempleTowerView.Surface + .1f)
            Swept(Loc.T("물에 빠졌다 · 입구 턱으로 돌아왔다."));
    }
    private void Swept(string text)
    {
        Vector3 keepPos = actor.RespawnPosition; Quaternion keepRot = actor.RespawnRotation; bool had = actor.HasCheckpoint;
        actor.SetRespawnPoint(view.transform.TransformPoint(new Vector3(13,.12f,24)),view.transform.rotation * Quaternion.Euler(0,90,0));
        actor.Respawn();
        if (had) actor.SetRespawnPoint(keepPos,keepRot); else actor.ClearRespawnPoint();
        StageSound.PlayAt(NaWaBaSfx.Bounce,actor.transform.position);
        Show(text,3);
    }
    private string Result(JungleTempleLayout.Station d)
    {
        var s = State; int n = d.index;
        switch (d.kind)
        {
            case TempleDevice.Torch: return Loc.T("횃불을 들었다.");
            case TempleDevice.Brazier:
                return s.fire == 3 ? Loc.T("두 화로가 타오르고 덩굴이 불타 사라졌다.") : Loc.F("BRAZIER LIT {0}/2",1);
            case TempleDevice.Statue:
                return Loc.F("{0} STATUE NOW FACES {1}",TempleTowerView.BeastName(n),TempleTowerView.WallName(s.statues[n]));
            case TempleDevice.Lever:
                return "";   // the jet itself answers
            case TempleDevice.Mirror:
            {
                string shape = s.mirrors[n] == TempleTowerState.MirrorSlash ? "/" : s.mirrors[n] == TempleTowerState.MirrorBackslash ? "\\" : Loc.T("내림");
                Vector2Int exit = s.Trace(null);
                if (s.LightDone()) return Loc.F("MIRROR {0}: {1} · LIGHT REACHES THE EAGLE",n + 1,shape);
                int tiles = s.MirrorTilesLit();
                return exit == s.Eagle ? Loc.F("MIRROR {0}: {1} · LIGHT REACHES THE EAGLE · MIRROR TILES {2}/6",n + 1,shape,tiles)
                    : Loc.F("MIRROR {0}: {1} · LIGHT ENDS AT THE {2} WALL · MIRROR TILES {3}/6",n + 1,shape,
                        TempleTowerView.WallName(TempleTowerView.ExitWall(exit)),tiles);
            }
            case TempleDevice.Tablet: return Loc.F("STONE TAKEN: {0}",TempleTowerView.StoneName(n));
            case TempleDevice.Socket:
            {
                int set = 0; for (int i = 0; i < 3; i++) if (TempleTowerState.Has(s.sockets,i)) set++;
                return set == 3 ? Loc.F("STONES SET {0}/3",3) + "  ·  " + Loc.T("봉인 문의 다이얼이 풀렸다.") : Loc.F("STONES SET {0}/3",set);
            }
            case TempleDevice.Dial:
                return s.exitOpen != 0 ? Loc.T("다이얼이 맞물리고 봉인 문이 올라간다!")
                    : Loc.F("DIAL {0}: {1}",TempleTowerView.StoneName(n),s.dials[n] + 1);
        }
        return "";
    }
    private void Ceremony()
    {
        ceremony = 1.6f;
        if (gateway != null) gateway.AllowRemoteApproval = false;
        StageSound.Play(NaWaBaSfx.Checkpoint);
    }
    public static string HintText(TempleTowerView view, int room, int level)
    {
        var s = view.State;
        if (level == 0) return Loc.F("THE STATUE'S EYES ARE CLOSED · {0}s",240 - s.idle[room]);
        string[][] hints = {
            new[]{"바닥에 그을음이 남았다.","두 화로의 홈이 덩굴로 이어진다.","횃불을 들고 두 화로에 불을 옮긴다."},
            new[]{"탑 위에서 이 방의 지붕을 내려다본다.","지붕의 화살표는 그 바로 아래 석상이 볼 쪽이다.",view.Observation(0)},
            new[]{"탑 위에서 이 방의 지붕을 내려다본다.","지붕의 금빛 물방울은 그 바로 아래 항아리다.",
                "다른 항아리에 고인 물은 징검돌을 누른다."},
            new[]{"탑 위에서 보면 빛의 길이 한눈에 보인다.","내려간 거울은 빛을 그대로 통과시킨다.","석상이 거울 하나를 바로잡았다."},
            new[]{"각 방의 보물 곁에 수가 새겨져 있다.","봉인 문 앞에는 세 돌의 자리가 있다.","각 돌의 다이얼을 그 방에서 본 수에 맞춘다."}
        };
        return Loc.T(hints[room][level - 1]);
    }
}
