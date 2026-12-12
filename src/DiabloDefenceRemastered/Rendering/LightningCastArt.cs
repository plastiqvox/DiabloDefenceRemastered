namespace DiabloDefenceRemastered.Rendering;

/// <summary>번개 주문은 바닥에서 모인 전류가 위로 솟는다. 차지드 볼트는 쏘는 손까지 이어진다.</summary>
public static class LightningCastArt
{
    public const float MaxHeight = 30f;
    private const float GatherEnd = 0.38f, OuterRadius = 28f, FootRadius = 5f;
    private const float ChargedTail = 16f;
    public readonly record struct Cast(float Strength, float Flash, uint Seed, float Progress, Vector2? Hand);

    public static bool Active(Hero hero) => !hero.Dead && Particles.CastElement(hero) == Element.Lightning
        && (hero.SpellCast > 0f || !hero.Anim.Done && hero.Anim.Clip is ClipKind.CastFire or ClipKind.CastLightning or ClipKind.CastMagic);

    public static bool Sample(WorldFrame frame, SpriteSetDef? set, float time, out Cast cast)
    {
        cast = default;
        var hero = frame.World.Hero;
        if (!Active(hero) || set?.Clips.Get(hero.Anim.Clip) is not { } clip) return false;
        var spell = hero.SpellCastSlot is >= 0 and < WeaponSlots.SlotCount ? hero.Weapons[hero.SpellCastSlot].Def : hero.CastAnimSpell;
        var charged = spell?.Id == "charged_bolt";
        if (charged && hero.SpellCast <= 0f) return false;   // 발사 뒤 남은 몸 동작에서 다시 모으지 않는다.
        var length = clip.Sprite.Def.Frames * (clip.FrameTime ?? set.FrameTime);
        var progress = Math.Clamp(hero.Anim.Time / Math.Max(World.Dt, length), 0f, 1f);
        var charge = Math.Clamp(hero.SpellCast > 0f && hero.SpellCastTotal > 0f ? 1f - hero.SpellCast / hero.SpellCastTotal : progress, 0f, 1f);
        var strength = (0.2f + 0.8f * MathF.Sin(charge * MathF.PI)) * Math.Clamp(charge / 0.05f, 0f, 1f) * Math.Clamp((1f - charge) / 0.12f, 0f, 1f);
        if (strength <= 0.02f) return false;
        var phase = time * 20f;
        var seed = StableHash.Of((uint)MathF.Floor(phase), 0xCA57u);
        var flash = (0.45f + 0.55f * MathF.Pow(1f - (phase - MathF.Floor(phase)), 0.45f)) * strength;
        cast = new Cast(strength, flash, seed, charge, charged ? ChargedBoltArt.Hand(hero.Facing) : null);
        return true;
    }

    // 0.15초 안에 네 가닥이 차례로 손에 닿도록 시작을 앞당긴다. 점광원은 가운데 두 가닥을 따라간다.
    private static float ChargedAge(float progress, float index) => progress * 1.2f + 0.12f - index * 0.05f;

    /// <summary>바닥에서 발로 모인 뒤 위로 이동한다. 차지드 볼트는 한 번에 더 긴 구간을 보여 준다.</summary>
    public static bool Strand(Cast cast, Vector2 foot, int index, out Vector2 start, out Vector2 end, out float alpha, out bool rising)
    {
        start = end = default; alpha = 0f; rising = false;
        var charged = cast.Hand.HasValue;
        var age = charged ? ChargedAge(cast.Progress, index) : cast.Progress * 1.25f - index * 0.055f;
        if (age <= 0f || (!charged && age >= 1f)) return false;
        var angle = index * MathF.Tau / 4f + 0.35f;
        var radial = new Vector2(MathF.Cos(angle), MathF.Sin(angle) * 0.5f);
        if (age < GatherEnd)
        {
            var distance = OuterRadius + (FootRadius - OuterRadius) * (age / GatherEnd);
            start = foot + radial * (charged ? distance + ChargedTail : Math.Min(OuterRadius, distance + 9f));
            end = foot + radial * distance;
        }
        else if (cast.Hand is { } hand)
        {
            rising = true;
            var t = Math.Clamp((age - GatherEnd) / (1f - GatherEnd), 0f, 1f);
            var root = radial * FootRadius;
            // 앞쪽이 솟을 때도 꼬리는 바닥에서 이어져야 전류가 한 점으로 사라지지 않는다.
            start = foot + Vector2.Lerp(root, hand, Math.Max(0f, t - 0.55f)) + radial * (ChargedTail * Math.Max(0f, 1f - 2f * t));
            end = foot + Vector2.Lerp(root, hand, t);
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
        alpha = cast.Flash * (charged ? 1.25f : MathF.Sin(age * MathF.PI) * 0.95f);
        return alpha > 0.01f;
    }

    /// <summary>시전 전류 높이에 청백색 점 빛을 둔다.</summary>
    public static void AddLight(WorldFrame frame, SpriteSetDef? set, float time)
    {
        if (!Sample(frame, set, time, out var cast)) return;
        var age = cast.Hand.HasValue ? ChargedAge(cast.Progress, 1.5f) : cast.Progress * 1.25f - 0.08f;
        var rise = Math.Clamp((age - GatherEnd) / (1f - GatherEnd), 0f, 1f);
        var height = 4f + MaxHeight * rise;
        var pos = frame.HeroDraw;
        if (cast.Hand is { } hand)
        {
            pos.X += hand.X * rise;
            height = MathX.Lerp(4f, -hand.Y, rise);
        }
        frame.ShortLights.Add(new PointLight(pos, 38f + 18f * cast.Strength,
            new Rgb(145, 190, 255), 0.30f + 0.4f * cast.Flash, height));
    }
}
