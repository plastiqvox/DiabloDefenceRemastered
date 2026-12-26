namespace DiabloDefenceRemastered.Core.Art;

/// <summary>이동 입력과 분리한 짧은 디딤 동작. 시작할 때의 방향만 기록하며 보행 시계를 다시 시작하지 않는다.</summary>
public readonly record struct HeroFootwork(int Tick, int Start, int Turn, ClipKind Target)
{
    public static HeroFootwork Next(Hero hero, ClipKind next, Vector2 direction, int tick)
    {
        var prev = hero.Anim.Clip;
        bool moving = next is ClipKind.Walk or ClipKind.Run;
        if (prev is not (ClipKind.Idle or ClipKind.Walk or ClipKind.Run) || hero.KnockbackTime > 0f)
            return default;
        if (moving && prev is ClipKind.Walk or ClipKind.Run && Vector2.Dot(hero.Facing, direction) < -.5f)
        {
            int from = FacingMath.ToColumn(hero.Facing, 8);
            int turn = (FacingMath.ToColumn(direction, 8) - from + 12) % 8 - 4;
            if (Math.Abs(turn) >= 2) return new(tick, from, turn, next);
        }
        if (next == prev) return hero.Footwork;
        if (next == ClipKind.Run || prev == ClipKind.Run && next == ClipKind.Idle)
            return new(tick, 0, 0, next);
        return default;
    }

    public HeroResponse? Sample(ClipKind clip, Vector2 facing, float tick)
    {
        float age = tick - Tick;
        if (this == default || clip != Target || age < 0) return null;
        if (Turn != 0)
        {
            // 45도씩 두 틱. 정반대 입력이면 최대 8틱에 걸쳐 발을 딛고 새 방향으로 밀어낸다.
            int step = (int)age / 2 + 1;
            if (step > Math.Abs(Turn)) return null;
            int end = FacingMath.ToColumn(facing, 8);
            if (end != (Start + Turn + 8) % 8) return null;
            int dir = (Start + Math.Sign(Turn) * step + 8) % 8;
            return new(dir == end ? HeroAction.Launch : HeroAction.Pivot, FacingMath.FromColumn(dir, 8));
        }
        if (clip == ClipKind.Run && age < 5) return new(HeroAction.Launch, facing);
        if (clip == ClipKind.Idle && age < 7) return new(age < 4 ? HeroAction.Brake : HeroAction.Settle, facing);
        return null;
    }
}

/// <summary>전용 원화 한 줄은 준비·모으기·발사·회수 순서. 발사 시점은 기존 단계 시계를 따른다.</summary>
public static class HeroAction
{
    public const string Sprite = "staff_action";
    public const int Settle = 1, Launch = 2, Pivot = 3, Brake = 4;
    public const int Fire = 5, Cold = 9, Lightning = 13, Count = 16;

    /// <param name="lead">쏘기 이만큼 전(초)부터 쏘는 자세를 고른다. 자세를 이어 가는 3D 주인공만 쓴다(<see cref="HeroBlend.Lead"/>).</param>
    public static HeroResponse? Sample(Hero hero, ClipKind clip, int frame, Vector2 facing, float tick, HeroResponse? response, float lead = 0f)
    {
        if (hero.Dead || hero.ChannelSlot >= 0 || clip is ClipKind.Dash or ClipKind.Die) return null;
        if (response is { } transition)
        {
            // 피격과 착지는 기존 묶음 우선. 발사 후 첫 두 자세만 해당 원소의 지팡이 회수로 잇는다.
            if (transition.Frame >= HeroResponse.Touchdown || (transition.Frame - 1) % HeroResponse.Steps >= 2)
                return null;
            frame = (transition.Frame - 1) % HeroResponse.Steps == 0 ? 12 : 14;
            facing = transition.Facing;
        }
        else if (clip is ClipKind.Idle or ClipKind.Walk or ClipKind.Run)
            return hero.Footwork.Sample(clip, facing, tick);
        else if (clip is not (ClipKind.CastFire or ClipKind.CastLightning or ClipKind.CastMagic)) return null;

        // 블리자드도 cast_lightning을 쓴다. 그림 묶음 이름으로 원소를 추측하지 않는다.
        int first = hero.CastAnimSpell?.Element switch
        {
            Element.Fire => Fire, Element.Cold => Cold, Element.Lightning => Lightning, _ => 0
        };
        if (first == 0 || frame <= 0) return null;
        // 긴 주문은 기존 모으기 루프를 유지하고 발사 직전에 원소별 자세를 잡는다.
        if (hero.SpellCast > .25f) return null;
        if (hero.SpellCast > 0f)
        {
            if (hero.SpellCast <= lead) return new(first + 2, facing);
            // 짧은 주문에서도 준비가 한 틱만 번쩍이지 않게 남은 시간 비율로 두 자세를 나눈다.
            float windup = MathF.Min(hero.SpellCastTotal, .25f);
            return new(first + (hero.SpellCast > windup * .56f ? 0 : 1), facing);
        }
        int key = frame switch { <= 2 => 0, < 10 => 1, <= 11 => 2, <= 13 => 3, <= 15 => 0, _ => -1 };
        return new(key < 0 ? Settle : first + key, facing);
    }
}
