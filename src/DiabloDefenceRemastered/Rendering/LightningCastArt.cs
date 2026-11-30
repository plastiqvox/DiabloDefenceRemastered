namespace DiabloDefenceRemastered.Rendering;

/// <summary>발 주변 바닥의 전류가 발로 모인 뒤 위로 솟아 흩어진다. 방향과 무관하게 같은 바닥 기준점을 쓴다.</summary>
public static class LightningCastArt
{
    public const float MaxHeight = 30f;
    private const float GatherEnd = 0.38f, OuterRadius = 28f, FootRadius = 5f;
    public readonly record struct Cast(float Strength, float Flash, uint Seed, float Progress);

    public static bool Active(Hero hero) => !hero.Dead && Particles.CastElement(hero) == Element.Lightning
        && (hero.SpellCast > 0f || !hero.Anim.Done && hero.Anim.Clip is ClipKind.CastFire or ClipKind.CastLightning or ClipKind.CastMagic);

    public static bool Sample(WorldFrame frame, SpriteSetDef? set, float time, out Cast cast)
    {
        cast = default;
        var hero = frame.World.Hero;
        if (!Active(hero) || set?.Clips.Get(hero.Anim.Clip) is not { } clip) return false;
        var length = clip.Sprite.Def.Frames * (clip.FrameTime ?? set.FrameTime);
        var progress = Math.Clamp(hero.Anim.Time / Math.Max(World.Dt, length), 0f, 1f);
        var charge = Math.Clamp(hero.SpellCast > 0f && hero.SpellCastTotal > 0f ? 1f - hero.SpellCast / hero.SpellCastTotal : progress, 0f, 1f);
        var strength = (0.2f + 0.8f * MathF.Sin(charge * MathF.PI)) * Math.Clamp(charge / 0.05f, 0f, 1f) * Math.Clamp((1f - charge) / 0.12f, 0f, 1f);
        if (strength <= 0.02f) return false;
        var phase = time * 20f;
        var seed = StableHash.Of((uint)MathF.Floor(phase), 0xCA57u);
        var flash = (0.45f + 0.55f * MathF.Pow(1f - (phase - MathF.Floor(phase)), 0.45f)) * strength;
        cast = new Cast(strength, flash, seed, charge);
        return true;
    }

    /// <summary>처음에는 바닥을 따라 발로 모이고, 발에 닿은 뒤 짧은 구간만 위로 이동한다.</summary>
    public static bool Strand(Cast cast, Vector2 foot, int index, out Vector2 start, out Vector2 end, out float alpha, out bool rising)
    {
        start = end = default; alpha = 0f; rising = false;
        var age = cast.Progress * 1.25f - index * 0.055f;
        if (age <= 0f || age >= 1f) return false;
        var angle = index * MathF.Tau / 4f + 0.35f;
        var radial = new Vector2(MathF.Cos(angle), MathF.Sin(angle) * 0.5f);
        if (age < GatherEnd)
        {
            var distance = OuterRadius + (FootRadius - OuterRadius) * (age / GatherEnd);
            start = foot + radial * Math.Min(OuterRadius, distance + 9f);
            end = foot + radial * distance;
        }
        else
        {
            rising = true;
            var root = foot + radial * FootRadius;
            var tipHeight = (age - GatherEnd) / (1f - GatherEnd) * MaxHeight;
            var tailHeight = Math.Max(0f, tipHeight - 11f);
            var side = StableHash.ToSigned(StableHash.Of(cast.Seed, (uint)index, 1u));
            start = root + new Vector2(side * tailHeight * 0.10f, -tailHeight);
            end = root + new Vector2(side * tipHeight * 0.16f, -tipHeight);
        }
        alpha = cast.Flash * MathF.Sin(age * MathF.PI) * 0.95f;
        return alpha > 0.01f;
    }

    /// <summary>바닥 위로 떠오르는 전류 높이에 청백색 점 빛을 둔다.</summary>
    public static void AddLight(WorldFrame frame, SpriteSetDef? set, float time)
    {
        if (!Sample(frame, set, time, out var cast)) return;
        var age = Math.Clamp(cast.Progress * 1.25f - 0.08f, 0f, 1f);
        var height = 4f + MaxHeight * Math.Clamp((age - GatherEnd) / (1f - GatherEnd), 0f, 1f);
        frame.ShortLights.Add(new PointLight(frame.HeroDraw, 38f + 18f * cast.Strength,
            new Rgb(145, 190, 255), 0.30f + 0.4f * cast.Flash, height));
    }
}
