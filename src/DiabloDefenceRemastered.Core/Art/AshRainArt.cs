namespace DiabloDefenceRemastered.Core.Art;

/// <summary>이셀라의 불비 한 발. 폭발까지 남은 시간에서 역산해 표식과 광원이 같은 지점에 닿는다. 화살은 먼저 꽂혀 바닥을 달군 뒤에 터진다.</summary>
public readonly record struct AshRainArt(Vector2 Foot, Vector2 Direction, float Lift, float Age, float Seed)
{
    public const string Burst = "ash_rain_burst";
    /// <summary>하늘에서 바닥까지, 꽂혀서 터지기까지(초).</summary>
    public const float Flight = .34f, Rest = .24f;
    private const float Speed = 1250f, Drop = 600f;

    /// <summary>꽂힌 채 머무는 시간. 덫처럼 예고가 긴 화살은 일찍 꽂혀 폭발 시각까지 남는다.</summary>
    public static float Planted(float duration) => duration > 1.4f ? duration - Flight - .14f : Rest;
    public static float SeedOf(Telegraph t) => StableHash.ToUnit(StableHash.Of(t.Id.Key));

    /// <summary>바닥에 닿기 <paramref name="left"/>초 전의 바닥 자리와 높이. 가로 속도와 기울기는 발마다 조금씩 다르다.</summary>
    public static Vector2 Path(Vector2 at, float seed, float left, out float lift)
    {
        lift = left * (Speed - Drop * left);
        return at - Vector2.UnitX * ((55f + 110f * seed) * left);
    }

    public static bool TryGet(Telegraph t, float interpolation, out AshRainArt arrow)
    {
        arrow = default;
        if (t.Removed || t.Blast.Effect?.Effect.Def.Procedural != Burst) return false;
        var left = MathF.Max(0f, t.TimeLeft - interpolation * World.Dt - Planted(t.Duration));
        if (left > Flight) return false;

        // 화살촉은 낙하 궤적의 접선을 따른다.
        var seed = SeedOf(t);
        var foot = Path(t.Pos, seed, left, out var lift);
        var direction = Vector2.Normalize(new Vector2(55f + 110f * seed, Speed - 2f * Drop * left));
        arrow = new(foot, direction, lift, Flight - left, seed);
        return true;
    }
}
