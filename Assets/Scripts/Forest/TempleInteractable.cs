using UnityEngine;

public abstract class Interactable : MonoBehaviour
{
    public abstract string Prompt { get; }
    public float Range = 2.2f;
    public abstract bool CanInteract(TemplePuzzleState state);
    public abstract bool Interact(TemplePuzzleState state);
}

public sealed class TempleInteractable : Interactable
{
    public JungleTempleLayout.Station station;
    public int NetId => station.NetId;
    private static readonly string[] Actions = {"횃불 줍기","화로 점화","석상 돌리기","수문 전환","거울 돌리기","석판 줍기","석판 끼우기","다이얼 돌리기","그림 기록","힌트 석상 살펴보기"};
    public override string Prompt => Actions[(int)station.kind];
    public override bool CanInteract(TemplePuzzleState state) => state.Can(station.kind,station.index);
    public override bool Interact(TemplePuzzleState state) => state.Use(station.kind,station.index,station.room);
}
