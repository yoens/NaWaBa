using UnityEngine;

// One device of the watchtower temple prototype (B). Same kinds and anchors as the first
// prototype (JungleTempleLayout.Station), rules in TempleTowerState.
public sealed class TempleTowerDevice : MonoBehaviour
{
    public JungleTempleLayout.Station station;
    public float Range = 2.2f;
    public int NetId => station.NetId;
    private static readonly string[] Actions = {"횃불 줍기","화로 점화","석상 돌리기","코끼리 코 들기","거울 바꾸기",
        "보물 돌 줍기","보물 돌 끼우기","다이얼 돌리기","내려다보고 기록","힌트 석상 살펴보기"};
    public string Prompt => Actions[(int)station.kind];
    public bool CanInteract(TempleTowerState state) => state.Can(station.kind,station.index);
    public bool Interact(TempleTowerState state) => state.Use(station.kind,station.index,station.room);
}
