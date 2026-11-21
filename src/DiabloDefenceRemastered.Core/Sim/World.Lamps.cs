namespace DiabloDefenceRemastered.Core.Sim;

/// <summary>
/// 방 안 등불 하나(2026-11-21 빛과 어둠 — <c>Lantern</c>). <see cref="Burn"/> &gt; 0 = 켜짐(남은 초), <see cref="Cooldown"/> &gt; 0 = 꺼진 뒤 다시 켜기까지,
/// <see cref="Kindle"/> = 켜는 중 진행(초 — 주인공이 둘레에 머문 시간), <see cref="Douse"/> = 적이 끄는 중 진행(적·초).
/// </summary>
public sealed class Lamp
{
    public Vector2 Pos;
    public float Burn;
    public float Cooldown;
    public float Kindle;
    public float Douse;
    public bool Lit => Burn > 0f;
    public bool Ready => Burn <= 0f && Cooldown <= 0f;
}

/// <summary>월드 — 방 안 등불 조각. 방(월드) 수명이라 방이 바뀌면 새로 놓는다(<c>Lantern.Tick</c> 의 첫 틱).</summary>
public sealed partial class World
{
    public List<Lamp> Lamps { get; } = [];
}
