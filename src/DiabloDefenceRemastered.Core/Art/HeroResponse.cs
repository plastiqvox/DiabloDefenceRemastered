namespace DiabloDefenceRemastered.Core.Art;

/// <summary>지팡이 주인공의 연결 자세. 한 칸은 두 틱이며 판의 동작 시계와 판정을 바꾸지 않는다.</summary>
public readonly record struct HeroResponse(int Frame, Vector2 Facing)
{
    public const string Sprite = "staff_response";
    // 각 시작 번호는 1부터다. 패커와 공유한다.
    public const int Retract = 1, Touchdown = 9, Rise = 10, Recoil = 22, Count = 37;
    public const int Steps = 4;
    public const float ReleaseHold = .08f;

    /// <summary>젖힌 자세 한 칸의 틱. 크게 맞으면 두 배로 오래 남는다.</summary>
    private static int RecoilPace(Hero hero) => hero.RecoilHeavy ? 4 : 2;

    /// <summary>지금 보일 젖힌 자세의 장. 주문을 내보내는 자세에 가려질 때(<see cref="Sample"/>)에도 센다. 없으면 0.</summary>
    public static int RecoilFrame(Hero hero, float tick)
    {
        float age = tick - hero.RecoilTick;
        int pace = RecoilPace(hero);
        if (hero.Dead || hero.RecoilTick < 0 || age < 0 || age >= Steps * pace) return 0;
        return Recoil + FacingMath.ToColumn(hero.RecoilDir, 4, 1) * Steps + (int)age / pace;
    }

    public static HeroResponse? Sample(Hero hero, float tick, Vector2 castFacing)
    {
        if (hero.Dead || hero.SpellCast > 0 || hero.ChannelSlot >= 0) return null;
        var clip = hero.Anim.Clip;
        if (clip == ClipKind.Dash)
            return hero.DashTime is > 0 and <= 2 * World.Dt + 1e-5f ? new(Touchdown, hero.Facing) : null;

        float fired = hero.CastAnimSpell is not null && hero.CastReleaseTick >= 0
            ? tick - hero.CastReleaseTick : float.PositiveInfinity;
        if (fired < ReleaseHold * World.TicksPerSecond) return null; // 기존 발사 자세 우선
        // 시전과 발사를 보호하되, 주문을 쏜 뒤 남은 마무리 동작 중에도 피격은 보인다.
        if (hero.RecoilTick >= hero.CastReleaseTick && hero.RecoilTick >= hero.LandingTick && RecoilFrame(hero, tick) is > 0 and var struck)
            return new(struck, hero.RecoilFacing);
        if (clip is not (ClipKind.Idle or ClipKind.Walk or ClipKind.Run)) return null;
        int gait = clip switch { ClipKind.Walk => 1, ClipKind.Run => 2, _ => 0 };
        if (hero.LandingTick >= 0 && hero.LandingTick > hero.CastReleaseTick
            && tick - hero.LandingTick is >= 0 and < Steps * 2)
        {
            int i = (int)(tick - hero.LandingTick) / 2;
            return new(Rise + gait * Steps + i, Turn(hero.BlinkDir, hero.Facing, i));
        }
        float recovery = fired - ReleaseHold * World.TicksPerSecond;
        if (gait > 0 && recovery is >= 0 and < Steps * 2)
        {
            int i = (int)recovery / 2;
            return new(Retract + (gait - 1) * Steps + i, Turn(castFacing, hero.Facing, i));
        }
        return null;
    }

    /// <summary>
    /// 맞는 자세의 장을 제 몸에서 본 쪽으로 바꾼다. 판은 화면에서 밀리는 쪽(남·서·북·동)으로 고르고 스프라이트도 그렇게 그렸지만,
    /// 3D 주인공의 장은 제 몸 기준(앞·오른쪽·뒤·왼쪽)이라 보는 방향마다 어느 장인지가 달라진다.
    /// </summary>
    public static int OnBody(int frame, int dir)
    {
        if (frame is < Recoil or > Count) return frame;
        int side = Math.DivRem(frame - Recoil, Steps, out int step);
        int body = ((2 * side - dir + 8) % 8) switch { 7 or 0 or 1 => 0, 2 => 1, 6 => 3, _ => 2 };
        return Recoil + body * Steps + step;
    }

    // 원래 방향으로 힘을 받은 뒤 두 자세에 걸쳐 다음 걸음 쪽으로 몸을 돌린다.
    private static Vector2 Turn(Vector2 from, Vector2 to, int i)
    {
        if (i == 0) return from;
        if (i >= 2) return to;
        int a = FacingMath.ToColumn(from, 8);
        int delta = (FacingMath.ToColumn(to, 8) - a + 12) % 8 - 4;
        return FacingMath.FromColumn((a + delta / 2 + 8) % 8, 8);
    }
}
