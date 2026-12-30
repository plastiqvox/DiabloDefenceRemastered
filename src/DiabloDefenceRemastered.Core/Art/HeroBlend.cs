namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 실시간 3D 주인공이 자세를 갈아탈 때의 규칙. 스프라이트는 사이 그림(<see cref="HeroResponse"/>의 거두기·일어서기)을 따로 두었지만,
/// 3D 몸은 서고 걷고 뛰고 쏘는 사이에 만들어 둔 장을 끼우고(<see cref="HeroSteps"/>), 나머지는 지금 자세에서 다음 자세로 뼈를 이어 간다(<see cref="HeroMesh.Follow"/>).
/// 여기서는 보일 자세와 이어 가는 시간, 걷는 발의 방향별 보정만 정한다. 판의 시계와 판정은 바꾸지 않는다.
/// </summary>
public static class HeroBlend
{
    /// <summary>서 있다가 걷거나 달리기 시작하는 장(0부터). 앞에 둔 왼발이 이미 그 자리를 디디고 있고 뒤의 오른발이 막 떠 있는 때다.</summary>
    public const float WalkFrom = 1.4f, RunFrom = 1.06f;

    /// <summary>달리기 장의 시간을 잰 빠르기(<c>moves.py</c> 의 <c>STEP</c>)가 기준 속도의 몇 배인가.</summary>
    private const float RunPace = 148f / 95f;

    /// <summary>땅을 두 배 갈 때(화면 위아래) 걸음을 얼마나 더 빨리 옮기나. 디딘 발이 미끄러지지 않는 가장 느린 값이다.</summary>
    private const float WalkHurry = .4f, RunHurry = .3f;

    /// <summary>보이는 걸음을 빨리 하는 배율. 화면은 위아래로 땅을 반만 보여 주므로 같은 빠르기로 걸어도 그쪽으로는 땅을 두 배 간다.
    /// 보폭만 늘리면 다리가 모자라 발이 끌린다(2026-12-30 사용자 "총총걸음 피하지않아도되"). 이동 속도와 판의 시계는 그대로다.</summary>
    public static float Cadence(string motion, Vector2 direction) =>
        1f + (motion == "run" ? RunHurry : WalkHurry) * (new Vector2(direction.X, direction.Y * FacingMath.IsoYScale).Length() - 1f);

    /// <summary>화면에서 한 걸음(<see cref="Cadence"/>로 앞당긴) 갈 때 원본의 전진 한 걸음보다 더 가야 하는 거리(몸 좌표). 방향은 화면 단위 벡터다.</summary>
    public static Vector2 WalkExtra(string motion, Vector2 direction)
    {
        // 급회전 중 잠깐 보이는 중간 방향으로 보폭까지 늘리지 않는다.
        float yaw = HeroMesh.Yaw(FacingMath.ToColumn(direction, 8));
        var (sin, cos) = MathF.SinCos(yaw);
        float y = direction.Y * FacingMath.IsoYScale;
        var extra = new Vector2(direction.X * cos + y * sin, direction.X * sin - y * cos) / Cadence(motion, direction) - Vector2.UnitY;
        return extra.LengthSquared() < 1e-8f ? default : extra;
    }

    /// <summary>양발을 옮길 거리와 긴 보폭만큼 무릎에 여유를 줄 깊이(몸 좌표).</summary>
    public readonly record struct Stride(Vector3 Right, Vector3 Left, float Dip);

    public static Stride Plant(HeroMesh.Motion motion, float frame, Vector2 extra, float speed)
    {
        if (extra == default) return default;
        // body.py의 16장 걸음. 왼발이 먼저 닿고 반 주기 뒤 오른발이 닿는다.
        // 발바닥에 체중이 실리는 동안 기울기는 -1이다. 뒤꿈치로 닿고 앞꿈치로 밀 때는 보폭을 부드럽게 회수한다.
        float phase = frame * 16f / motion.Frames;
        var step = extra * (speed * (motion.Name == "run" ? RunPace : 1f) * motion.Step * motion.Frames / 16f);
        // 두 발이 멀리 벌어지는 때(디딜 때와 뗄 때) 골반을 더 낮추고, 디딘 발 위로 올라서는 동안 편다. 만든 걸음(body.py 의 SINK)과 같은 박자라야 몸무게가 실려 보인다.
        float reach = extra.Length();
        if (motion.Name == "run") return new(Sprint(phase + 8f), Sprint(phase), 1.5f * reach);
        float dip = 3.1f + .5f * MathF.Cos(phase * MathF.PI / 4f);
        return new(Offset(phase + 8f), Offset(phase), dip * reach);

        Vector3 Offset(float t)
        {
            t = ((t + 4f) % 16f + 16f) % 16f - 4f;          // 돌아선 뒤에는 걸음의 시계가 0보다 작을 수 있다
            // 떠 있는 동안 미리 앞으로 더 내밀고, 디딘 동안 땅과 함께 물러나고, 떼면서 거둔다.
            float along = Along(t, -3.4f, .8f, 6.2f, 10.6f);
            // 앞으로 나가는 발은 더 들어 바닥을 끄는 것처럼 보이지 않게 한다. 뒤에 남은 발은 앞발이 닿을 무렵에야 든다. 먼저 들면 두 발이 함께 뜬다.
            float lift = 1.4f * Ease((t + 3.9f) / 1.6f) * Ease((-1f - t) / 1.2f)
                       + 2f * Ease((t - 7.6f) / 1.2f) * Ease((10.6f - t) / 3f);
            return new(step * along, lift * reach);
        }

        // 달리는 발은 땅에 짧게 닿았다 뜬다. 닿기 전과 뗀 뒤에 더 들어, 뻗고 거두는 동안 바닥을 스치지 않는다
        Vector3 Sprint(float t)
        {
            t = ((t + 4f) % 16f + 16f) % 16f - 4f;
            const float Down = 0f, Up = 4.6f, Back = 9f;
            float lift = 1.4f * Ease((t + 1.5f) / 1.2f) * Ease((Down - t) / .7f)
                       + 2f * Ease((t - Up + .2f) / .8f) * Ease((Back - t) / 3f);
            return new(step * Along(t, -3f, Down, Up, Back), lift * MathF.Min(1f, 2f * reach));
        }

        // from 부터 앞으로 내밀어 down 에 딛고, up 까지 땅과 함께 물러나고, back 까지 거둔다
        static float Along(float t, float from, float down, float up, float back)
        {
            float ahead = .5f * (up - down), reach = ahead / (down - from), draw = ahead / (back - up);
            return reach * Ramp(t - from) - (1f + reach) * Ramp(t - down) + (1f + draw) * Ramp(t - up) - draw * Ramp(t - back);
        }

        // 꺾이는 자리 앞뒤 1/4장에 걸쳐 속도를 잇는다.
        static float Ramp(float t) => t < -.25f ? 0f : t > .25f ? t : (t + .25f) * (t + .25f);
    }

    /// <summary>자세를 장마다 끊어 보일 때의 걸음 보정. 땅을 디딘 발만 시계를 따라 계속 물러나고, 뜬 발과 골반은 그 장에 머문다.</summary>
    /// <param name="at">걸음의 시계(장, 0부터 센 소수).</param>
    /// <param name="cell">보일 장.</param>
    public static Stride Plant(HeroMesh mesh, HeroMesh.Motion motion, float at, int cell, Vector2 extra, float speed)
    {
        var held = Plant(motion, MathF.Floor(at), extra, speed);
        var moved = Plant(motion, at, extra, speed);
        return new(Reach(0, held.Right, moved.Right), Reach(1, held.Left, moved.Left), held.Dip);

        // 위아래로는 땅을 두 배 가야 해서 다리가 모자란다. 발목이 장화 목에서 빠져 보이지 않을 만큼만 뻗고, 나머지는 발이 끌려간다
        Vector3 Reach(int side, Vector3 still, Vector3 going)
        {
            var to = mesh.Rests(cell, side) ? going : still;
            var stay = mesh.Stay(cell, new(-to.X, -to.Y), side, held.Dip, 3f);
            var at = side == 0 ? stay.Right : stay.Left;
            return at with { Z = to.Z };          // 들고 끌려가면 두 발이 함께 뜬다
        }
    }

    /// <summary>이전 자세가 남은 몫.</summary>
    public static float Ease(float x)
    {
        x = Math.Clamp(x, 0f, 1f);
        return x * x * (3f - 2f * x);
    }

    /// <param name="Extra">동작 대신 보일 <see cref="HeroResponse"/>의 자세. 없으면 동작의 시계대로 보인다.</param>
    /// <param name="Hit">움직이거나 주문을 쏘다 맞았을 때 상체에만 겹칠 <see cref="HeroResponse"/>의 장. 없으면 0.</param>
    /// <param name="Share">그 장을 겹치는 몫.</param>
    /// <param name="Cast">주문을 쏘기 앞뒤의 자세. 걷는 중이면 상체에만 얹는다.</param>
    public readonly record struct Pick(HeroResponse? Extra, Vector2 Facing, int Hit = 0, float Share = 0f, HeroCast.Shot? Cast = null);

    /// <summary>주문을 쏘는 동안 크게 맞았을 때 겹치는 몫의 배율. 지팡이 끝이 겨눈 쪽에서 벗어나지 않을 만큼만 젖힌다.</summary>
    public const float CastShare = .5f;

    /// <summary>구르기에서 일어선 뒤 상체가 구르던 쪽으로 남아 있는 시간(틱)과 그 몫.</summary>
    public const float Carry = 14f, CarryShare = .6f;

    public static Pick Choose(Hero hero, ClipKind clip, Vector2 facing, float tick, Vector2 castFacing)
    {
        var pick = Pose(hero, clip, facing, tick, castFacing);
        // 발은 이미 다음 동작을 딛고, 상체만 구르던 쪽으로 쏠렸다가 돌아온다. 주문을 쏘는 자세와 맞은 자세가 먼저다.
        float landed = hero.LandingTick < 0 ? Carry : tick - hero.LandingTick;
        if (pick.Hit == 0 && pick.Extra is null && clip is ClipKind.Idle or ClipKind.Walk or ClipKind.Run && !hero.Dead && landed is >= 0f and < Carry
            && hero.SpellCast <= 0 && hero.ChannelSlot < 0 && hero.CastReleaseTick < hero.LandingTick)
            pick = pick with { Hit = HeroResponse.Recoil + FacingMath.ToColumn(hero.BlinkDir, 4, 1) * HeroResponse.Steps + 1, Share = CarryShare * (1f - landed / Carry) };
        // 큰 한 방은 시전과 발사 자세에 가려지지 않는다. 쏘던 자세는 그대로 두고 상체만 젖힌다.
        if (pick.Hit != 0 || !hero.RecoilHeavy || clip == ClipKind.Dash || pick.Extra is not null) return pick;
        int struck = HeroResponse.RecoilFrame(hero, tick);
        return struck == 0 ? pick : pick with { Hit = struck, Share = CastShare * HitShare(struck, true) };
    }

    private static Pick Pose(Hero hero, ClipKind clip, Vector2 facing, float tick, Vector2 castFacing)
    {
        if (HeroResponse.Sample(hero, tick, castFacing) is { } response)
        {
            if (response.Frame == HeroResponse.Touchdown) return new(response, response.Facing);
            if (response.Frame >= HeroResponse.Recoil)
                return clip is ClipKind.Walk or ClipKind.Run
                    ? new(null, facing, response.Frame, HitShare(response.Frame, hero.RecoilHeavy))
                    // 서서 크게 맞으면 상체에도 겹친다. 화면이 멈춘 첫 순간부터 이미 젖혀져 있다.
                    : new(response, response.Facing, hero.RecoilHeavy ? response.Frame : 0, hero.RecoilHeavy ? 1f : 0f);
        }
        // 나서고 멈추고 돌아서는 몸짓은 만들어 둔 장(HeroSteps)이 맡는다
        return new(null, facing, Cast: HeroCast.Sample(hero, clip, facing, tick));
    }

    /// <summary>맞은 자세를 상체에 겹치는 몫. 다리는 가던 걸음을 그대로 걷는다. 큰 한 방은 그린 자세보다 조금 더 젖힌다(1 을 넘는다).</summary>
    public static float HitShare(int frame, bool heavy) => ((frame - HeroResponse.Recoil) % HeroResponse.Steps) switch
    {
        0 => heavy ? 1.1f : .7f,
        1 => heavy ? 1.25f : .95f,
        2 => heavy ? .9f : .6f,
        _ => heavy ? .4f : .25f,
    };

    /// <summary>다음 자세로 이어 가는 시간(초). 치고 맞는 순간은 짧게, 발을 옮겨 딛는 자세는 길게.</summary>
    /// <param name="motion">옮겨 갈 동작의 이름.</param>
    public static float Time(string motion) => motion switch
    {
        "dash" => .05f,
        "strike1" or "strike2" or "strike3" or "strike1b" or "strike2b" or "strike3b" or "carry" or "carryb" => .08f,
        "forge" => .09f,
        "response" => .04f,
        "cast" or "channel" => .09f,
        "die" => .10f,
        _ => .15f,
    };
}
