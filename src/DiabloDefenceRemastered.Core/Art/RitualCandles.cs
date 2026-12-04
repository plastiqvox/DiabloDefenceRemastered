namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 촛불 주술진(방 등불 그림 — 2026-12-04 사용자 "주술진 안에 있으면 불이 켜지고"): 바닥 무늬(<c>own/objects/ritual_sigil.png</c>) 꼭짓점 촛불 다섯이
/// 켜는 진행(<c>Lamp.Kindle ÷ kindle_time</c>)에 맞춰 하나씩 붙고, 진 밖에서 진행이 줄면 하나씩 꺼진다. 규칙(켜는 시간·반경·감소)은 그대로 — 그림만.
/// 그래픽 없는 값만 둔다. 그리기는 게임 <c>WorldRenderer</c>.
/// </summary>
public static class RitualCandles
{
    /// <summary>촛불 수.</summary>
    public const int Count = 5;

    /// <summary>
    /// 촛대 자리(무늬 그림 안 — 가운데 0, 가장자리 ±1, 위가 −y). 그림 1024² 의 촛대 동그라미 중심을 잼(2026-12-04) — 위에서 시계 방향, 켜지는 순서와 같다.
    /// 바닥에 그릴 때는 세로를 반으로 눕힌다(등각 바닥).
    /// </summary>
    public static readonly Vector2[] Seats =
    [
        new(0.000f, -0.805f),
        new(0.762f, -0.242f),
        new(0.492f, 0.645f),
        new(-0.508f, 0.645f),
        new(-0.777f, -0.242f),
    ];

    /// <summary>켜는 진행 <paramref name="ratio"/>(0..1)에서 붙어 있는 촛불 수 — 진행 ⅕ 마다 하나. 1 이면 모두(켜짐 순간).</summary>
    public static int Lit(float ratio) => Math.Clamp((int)(Math.Clamp(ratio, 0f, 1f) * Count), 0, Count);

    /// <summary>다음에 붙을 촛불의 심지 달아오름(0..1 — 그 촛불 몫 ⅕ 안에서 얼마나 왔나). 모두 붙었으면 0.</summary>
    public static float Ember(float ratio)
    {
        var r = Math.Clamp(ratio, 0f, 1f) * Count;
        return Lit(ratio) >= Count ? 0f : r - MathF.Floor(r);
    }
}
