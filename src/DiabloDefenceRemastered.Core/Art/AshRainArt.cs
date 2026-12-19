namespace DiabloDefenceRemastered.Core.Art;

/// <summary>블랙애시 불비 한 발. 폭발까지 남은 시간에서 역산해 표식과 광원이 같은 지점에 닿는다.</summary>
public readonly record struct AshRainArt(Vector2 Foot, Vector2 Direction, float Lift, float Age, float Seed)
{
    public const string Burst = "ash_rain_burst";
    public const float Flight = 0.44f;

    public static bool TryGet(Telegraph t, float interpolation, out AshRainArt arrow)
    {
        arrow = default;
        if (t.Removed || t.Blast.Effect?.Effect.Def.Procedural != Burst) return false;
        var left = MathF.Max(0f, t.TimeLeft - interpolation * World.Dt);
        // 지연 폭발 화살은 먼저 꽂힌 뒤 폭발 시각까지 땅에 남는다.
        if (t.Duration > 1f) left = MathF.Max(0f, left - (t.Duration - Flight - .14f));
        if (left > Flight) return false;

        // 가로 속도와 기울기는 발마다 조금씩 다르다. 화살촉은 낙하 궤적의 접선을 따른다.
        var seed = StableHash.ToUnit(StableHash.Of(t.Id.Key));
        var vx = 55f + 72f * seed;
        var lift = left * (790f - 390f * left);
        var direction = Vector2.Normalize(new Vector2(vx, 790f - 780f * left));
        arrow = new(t.Pos - Vector2.UnitX * (vx * left), direction, lift, Flight - left, seed);
        return true;
    }
}
