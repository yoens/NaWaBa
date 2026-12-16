using UnityEngine;

public sealed class JungleTempleStage : ForestStageBase
{
    public const string PrototypeScene = "Proto_JungleTemple";
    // Every jungle temple prototype scene (A and Proto_JungleTemple_B_Tower) is a stage outside the region list.
    public static bool IsPrototype(string scene) => scene != null && scene.StartsWith(PrototypeScene);
    private JungleTempleView view;
    private TemplePuzzleState State=>view.State;
    private TempleInteractable target;
    private float seconds, ceremony;
    private int activeRoom;
    protected override string StageId=>"jungle_temple";
    protected override string StageTitle=>"정글 신전";
    protected override string ChapterSubtitle=>"덩굴에 묻힌 제단";
    protected override string ChapterStory=>"네 수호신의 얼굴에 나뭇잎 그림자가 어른거린다.";
    protected override string ContinueCaption=>"";
    protected override string RegionClearText=>"잊힌 정글 신전을 빠져나왔다!";
    protected override string Controls=>"move,jump,look,interact,journal";
    protected override string PlayingStatus=>State.exitOpen!=0?"열린 회랑":JungleTempleView.Rooms[activeRoom];
    protected override bool ApprovalAllowedNow=>ceremony<=0;
    protected override string Hint
    {
        get
        {
            bool web=inputRouter.IsRemoteControl && gateway!=null && !gateway.IsPlayerTurn;
            return (target!=null?(web?"G":"E")+": "+Loc.T(target.Prompt)+"   ·   ":"")+(web?"J":"Tab")+": "+Loc.T("일지");
        }
    }
    protected override bool Setup()
    {
        view=FindInScene<JungleTempleView>();
        if(view==null) return false;
        view.Ensure(); return true;
    }
    protected override void OnStageDisabled()=>NaWaBaAudio.SetTempleEscapeTempo(false);
    protected override void DrawGameGUI()=>view.DrawHud();
    protected override void Tick(float dt)
    {
        var s=State; activeRoom=view.RoomAt(actor.transform.position);
        seconds+=dt;
        if(seconds>=1)
        {
            int elapsed=(int)seconds; seconds-=elapsed;
            s.idle[activeRoom]+=elapsed; if(s.exitOpen!=0) s.ticks+=elapsed;
        }
        ceremony=Mathf.Max(0,ceremony-dt);
        target=view.Select(actor.transform);s.focus=target!=null?target.NetId:-1;
        if(inputRouter.ConsumeJournal()) s.journal^=1;
        if(inputRouter.ConsumeInteract() && target!=null) Use(target);
        view.Render();
        var exit=view.layout.rooms[5];
        Vector3 p=view.transform.InverseTransformPoint(actor.transform.position);
        if(s.exitOpen!=0 && Mathf.Abs(p.x-exit.center.x)<exit.size.x*.5f && p.z>exit.center.y+exit.size.y*.5f-3)
        {
            s.escaped=1;NaWaBaAudio.SetTempleEscapeTempo(false);Clear();
        }
    }
    private void Use(TempleInteractable device)
    {
        var s=State;int solved=s.solved,fire=s.fire,trick=s.trick,open=s.exitOpen;
        if(!device.Interact(s)) return;
        var d=device.station;var who=RunRecord.Current(gateway);
        switch(d.kind)
        {
            case TempleDevice.Readable: Show(view.Observation(d.index),5);break;
            case TempleDevice.Hint:
                int level=Mathf.Min(3,s.idle[d.room]/240);
                if(level>0) who.TempleHints++;
                Show(HintText(d.room,level),6);break;
        }
        NaWaBaSfx fx=d.kind switch {
            TempleDevice.Statue or TempleDevice.Mirror or TempleDevice.Dial=>NaWaBaSfx.Rotate,
            TempleDevice.Lever=>NaWaBaSfx.Lever,TempleDevice.Socket=>NaWaBaSfx.Correct,
            TempleDevice.Readable or TempleDevice.Hint=>NaWaBaSfx.Discover,_=>NaWaBaSfx.Grab };
        NaWaBaAudio.PlayAt(fx,device.transform.position);
        if(s.solved!=solved)
        {
            int room=d.room;
            who.TempleDevices++;if(s.usedHints[room]==0) who.TempleRoomsWithoutHint++;
            actor.SetRespawnPoint(view.transform.TransformPoint(new Vector3(0,.12f,10)),view.transform.rotation);
            Show(Loc.F("{0} SOLVED!",Loc.T(JungleTempleView.Rooms[room])));
            Report("puzzle_solved",who.Name+" · "+JungleTempleView.Rooms[room]+" 해결!");Ceremony();
        }
        if(fire!=3 && s.fire==3) Ceremony();
        if(trick!=s.trick)
        {
            Show(Loc.T("원숭이가 웃더니 다이얼 하나를 뒤집었다."),3);
            NaWaBaAudio.PlayAt(NaWaBaSfx.Bounce,device.transform.position,1,1.4f); Ceremony();
        }
        if(open!=s.exitOpen)
        {
            who.TempleTricks++; Report("puzzle_solved",who.Name+" · 봉인 문 해결!");
            NaWaBaAudio.SetTempleEscapeTempo(true);Ceremony();
        }
    }
    private void Ceremony()
    {
        ceremony=1.6f;
        if(gateway!=null) gateway.AllowRemoteApproval=false;
        NaWaBaAudio.Play(NaWaBaSfx.Checkpoint);
    }
    private string HintText(int room,int level)
    {
        if(level==0) return Loc.T("석상의 눈이 감겨 있다.");
        string[][] hints={
            new[]{"바닥에 그을음이 남았다.","두 화로의 홈이 덩굴로 이어진다.","횃불을 들고 두 화로에 불을 옮긴다."},
            new[]{"작은 수호신이 위를 보고 있다.","천장 속 얼굴마다 다른 벽 문양이 있다.",view.Observation(0)},
            new[]{"벽의 비늘 개수가 서로 다르다.","깊은 홈은 두 칸, 얕은 홈은 한 칸을 채운다.",Loc.F("FROM THE LEFT: {0} · {1} · {2}",Gate(1),Gate(2),Gate(4))},
            new[]{"먼지가 빛이 끊긴 자리에 모인다.","빛을 받은 거울부터 다음 받침대로 보낸다.","거울 네 개를 차례로 지나 마지막 빛을 독수리 눈으로 보낸다."},
            new[]{"세 방에 서로 다른 수의 홈이 있다.","홈의 개수가 다이얼 자리다.","원숭이의 손가락은 다이얼 자리, 손바닥은 마지막 얼굴이다."}
        };
        return Loc.T(hints[room][level-1]);
    }
    private string Gate(int bit)=>Loc.T((State.waterMask&bit)!=0?"열기":"닫기");
}
