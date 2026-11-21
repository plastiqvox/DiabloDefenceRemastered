namespace DiabloDefenceRemastered.Core.Sim;

/// <summary>
/// 방 안 등불 하나(<c>Lantern</c> — 2026-11-21 버프 영역). <see cref="Burn"/> &gt; 0 = 켜짐(남은 초), <see cref="Cooldown"/> &gt; 0 = 꺼진 뒤 다시 켜기까지,
/// <see cref="Kindle"/> = 켜는 중 진행(초 — 주인공이 둘레에 머문 시간), <see cref="Douse"/> = 적이 끄는 중 진행(적·초),
/// <see cref="Buff"/> = 켤 때 고른 버프(<c>rules.lantern.lamps.buffs</c> 번호, 켜기 전 −1), <see cref="Kindles"/> = 켠 횟수(버프 고르기 해시에 씀).
/// </summary>
public sealed class Lamp
{
    public Vector2 Pos;
    public float Burn;
    public float Cooldown;
    public float Kindle;
    public float Douse;
    public int Buff = -1;
    public int Kindles;
    public bool Lit => Burn > 0f;
    public bool Ready => Burn <= 0f && Cooldown <= 0f;
}

/// <summary>월드 — 방 안 등불 조각. 방(월드) 수명이라 방이 바뀌면 새로 놓는다(<c>Lantern.Tick</c> 의 첫 틱 — <see cref="LampsPlaced"/>).</summary>
public sealed partial class World
{
    public List<Lamp> Lamps { get; } = [];
    public bool LampsPlaced;
}
