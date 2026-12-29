namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 실시간 3D 주인공이 자세를 갈아탈 때의 규칙. 스프라이트는 사이 그림(<see cref="HeroResponse"/>의 거두기·일어서기)을 따로 두었지만,
/// 3D 몸은 지금 자세에서 다음 자세로 뼈를 이어 가므로(<see cref="HeroMesh.Follow"/>) 그 대신 걷기·달리기의 시계를 그대로 보인다. 그래야 이어진 뒤에 발이 바뀌지 않는다.
/// 여기서는 보일 자세와 이어 가는 시간만 고른다. 판의 시계와 판정은 바꾸지 않는다.
/// </summary>
public static class HeroBlend
{
    /// <summary>쏘는 자세로 먼저 넘어가는 시간(초). 주문이 나가는 순간에는 지팡이가 이미 다 나가 있다.</summary>
    public const float Lead = .08f;
    /// <summary>서 있다가 걷거나 달리기 시작하는 장(0부터). 앞에 둔 왼발이 이미 그 자리를 디디고 있고 뒤의 오른발이 막 떠 있는 때다.</summary>
    public const float WalkFrom = 1.4f, RunFrom = 1.06f;

    /// <summary>위치와 같은 순간의 걷기 자세. 한 틱 전이 반복 경계 너머면 마지막 장과 첫 장을 잇는다.</summary>
    public static (int Cell, int Next, float Part) Walk(HeroMesh.Motion motion, float time)
    {
        float at = time / motion.Step;
        int whole = (int)MathF.Floor(at);
        int i = (whole % motion.Frames + motion.Frames) % motion.Frames;
        return (motion.First + i, motion.First + (i + 1) % motion.Frames, at - whole);
    }

    /// <summary>화면에서 한 걸음 갈 때 원본의 전진 한 걸음보다 더 가야 하는 거리(몸 좌표). 방향은 화면 단위 벡터다.</summary>
    public static Vector2 WalkExtra(Vector2 direction)
    {
        // 급회전 중 잠깐 보이는 중간 방향으로 보폭까지 늘리지 않는다.
        float yaw = HeroMesh.Yaw(FacingMath.ToColumn(direction, 8));
        var (sin, cos) = MathF.SinCos(yaw);
        float y = direction.Y * FacingMath.IsoYScale;
        var extra = new Vector2(direction.X * cos + y * sin, direction.X * sin - y * cos - 1f);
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
        var step = extra * (speed * motion.Step * motion.Frames / 16f);
        // 다리를 뻗을 때 골반을 낮추고, 발을 거두면서 지팡이 밑동이 바닥에 닿기 전에 다시 일어선다.
        float reach = extra.Length();
        float dip = 3f + MathF.Cos((phase - 2.5f) * MathF.PI / 4f);
        return new(Offset(phase + 8f), Offset(phase), dip * reach);

        Vector3 Offset(float t)
        {
            t = (t + 4f) % 16f - 4f;
            // 앞꿈치가 바닥을 끌지 않도록 뒤로 뻗은 발은 먼저 들어 세 배의 시간에 걸쳐 거둔다.
            float along = Ramp(t + .55f) - 2f * Ramp(t - 1.15f) + (4f * Ramp(t - 4f) - Ramp(t - 7.45f)) / 3f;
            float lift = .65f * Ease((t + 1.5f) / 1.5f) * Ease((1.4f - t) / 1.25f)
                       + 1.45f * Ease((t - 3.8f) / 1.35f) * Ease((8.7f - t) / 3f);
            return new(step * along, lift * reach);
        }

        // 꺾이는 자리 앞뒤 1/4장에 걸쳐 속도를 잇는다.
        static float Ramp(float t) => t < -.25f ? 0f : t > .25f ? t : (t + .25f) * (t + .25f);
    }

    /// <summary>제자리에서 크게 돌 때의 남은 각, 가슴이 앞서는 각, 양발을 번갈아 드는 높이와 몸을 낮추는 깊이.</summary>
    public readonly record struct Pivot(float Remaining, float Lead, float Right, float Left, float Dip)
    {
        private const float Depth = 1.8f;
        public float Weight => Dip / Depth;

        public static Pivot Sample(float angle, float elapsed)
        {
            // 반 바퀴도 짧은 화염탄을 쏘기 전에 돌아선다. 회전 안쪽 발을 먼저 옮기고 나머지 발을 모은다.
            float t = Math.Clamp(elapsed / (.06f + .11f * MathF.Abs(angle) / MathF.PI), 0f, 1f);
            if (t >= 1f) return default;
            float arc = 4f * t * (1f - t);
            float progress = t * t * (3f - 2f * t);
            // 머리도 목표 방향을 지나치지 않도록 도착 직전에 먼저 감속한다.
            float lead = -angle * MathF.Min(.10f * arc, .6f * (1f - progress));
            float lift = 3.6f * MathF.Abs(MathF.Sin(MathF.Tau * t));
            bool right = (angle < 0f) == (t < .5f);
            return new(angle * (1f - progress), lead, right ? lift : 0f, right ? 0f : lift, Depth * arc);
        }
    }

    /// <summary>파이어 볼트의 조준각과 반동(라디안), 등을 보일 때 따로 잡는 전환 시간(초).</summary>
    public readonly record struct Thrust(float Aim, float Kick, float RearTime = 0f);

    /// <summary>이전 자세가 남은 몫. 등 뒤에서 보면 늦게 따라오는 팔과 상체 회전이 겹쳐 지팡이 끝이 튀므로 초반부터 더 움직인다.</summary>
    public static float Ease(float x, bool rear = false, float turn = 0f)
    {
        x = Math.Clamp(x, 0f, 1f);
        if (!rear) return x * x * (3f - 2f * x);
        // 크게 도는 중에는 몸 가까이에 지팡이를 두고, 목표를 향할수록 팔을 편다.
        float across = MathF.Min(1f, MathF.Abs(turn) / (MathF.PI / 2f));
        return float.Lerp(x * MathF.Sqrt(x), 1f, across * x);
    }

    private const float RearLead = 10f * World.Dt, RearReturn = 8f * World.Dt;

    /// <param name="Extra">동작 대신 보일 자세. 없으면 동작의 시계대로 보인다.</param>
    /// <param name="Action"><paramref name="Extra"/>가 <see cref="HeroAction"/>의 자세인가. 아니면 <see cref="HeroResponse"/>의 자세다.</param>
    /// <param name="Hit">움직이거나 주문을 쏘다 맞았을 때 상체에만 겹칠 <see cref="HeroResponse"/>의 장. 없으면 0.</param>
    /// <param name="Share">그 장을 겹치는 몫.</param>
    /// <param name="Thrust">지팡이를 내지르는 방향과 반동.</param>
    public readonly record struct Pick(HeroResponse? Extra, bool Action, Vector2 Facing, int Hit, float Share = 0f, Thrust Thrust = default);

    /// <summary>주문을 쏘는 동안 크게 맞았을 때 겹치는 몫의 배율. 지팡이 끝이 겨눈 쪽에서 벗어나지 않을 만큼만 젖힌다.</summary>
    public const float CastShare = .5f;

    /// <summary>구르기에서 일어선 뒤 상체가 구르던 쪽으로 남아 있는 시간(틱)과 그 몫.</summary>
    public const float Carry = 14f, CarryShare = .6f;

    public static Pick Choose(Hero hero, ClipKind clip, int frame, Vector2 facing, float tick, Vector2 castFacing)
    {
        var pick = Pose(hero, clip, frame, facing, tick, castFacing);
        // 발은 이미 다음 동작을 딛고, 상체만 구르던 쪽으로 쏠렸다가 돌아온다. 주문을 쏘는 자세와 맞은 자세가 먼저다.
        float landed = hero.LandingTick < 0 ? Carry : tick - hero.LandingTick;
        if (pick.Hit == 0 && pick.Extra is null && clip is ClipKind.Idle or ClipKind.Walk or ClipKind.Run && !hero.Dead && landed is >= 0f and < Carry
            && hero.SpellCast <= 0 && hero.ChannelSlot < 0 && hero.CastReleaseTick < hero.LandingTick)
            pick = pick with { Hit = HeroResponse.Recoil + FacingMath.ToColumn(hero.BlinkDir, 4, 1) * HeroResponse.Steps + 1, Share = CarryShare * (1f - landed / Carry) };
        // 큰 한 방은 시전과 발사 자세에 가려지지 않는다. 쏘던 자세는 그대로 두고 상체만 젖힌다.
        if (pick.Hit != 0 || !hero.RecoilHeavy || clip == ClipKind.Dash || pick.Extra is not null && !pick.Action) return pick;
        int struck = HeroResponse.RecoilFrame(hero, tick);
        return struck == 0 ? pick : pick with { Hit = struck, Share = CastShare * HitShare(struck, true) };
    }

    private static Pick Pose(Hero hero, ClipKind clip, int frame, Vector2 facing, float tick, Vector2 castFacing)
    {
        if (HeroResponse.Sample(hero, tick, castFacing) is { } response)
            return response.Frame switch
            {
                HeroResponse.Touchdown => new(response, false, response.Facing, 0),
                >= HeroResponse.Recoil when clip is ClipKind.Walk or ClipKind.Run => new(null, false, facing, response.Frame, HitShare(response.Frame, hero.RecoilHeavy)),
                // 서서 크게 맞으면 상체에도 겹친다. 화면이 멈춘 첫 순간부터 이미 젖혀져 있다.
                >= HeroResponse.Recoil => new(response, false, response.Facing, hero.RecoilHeavy ? response.Frame : 0, hero.RecoilHeavy ? 1f : 0f),
                _ => new(null, false, response.Facing, 0),
            };
        bool bolt = clip == ClipKind.CastFire && hero.CastAnimSpell?.Id == "firebolt";
        bool rear = bolt && FacingMath.ToColumn(facing, 8) == 4;
        if (HeroAction.Sample(hero, clip, frame, facing, tick, null, rear ? RearLead : Lead) is not { } action) return new(null, false, facing, 0);
        if (bolt)
        {
            // 발사 전부터 겨눈다. 발사 후에는 어깨가 먼저 튕기고 팔을 거두기까지 천천히 가라앉는다.
            const float peak = 3f, hold = 10f;
            float age = hero.SpellCast <= 0f && hero.CastReleaseTick >= 0 ? tick - hero.CastReleaseTick : -1f;
            if (age is >= 0f and < hold || age < 0f && action.Frame == HeroAction.Fire + 2)
            {
                // 등을 보일 때는 오른손이 몸 중심에서 벗어난 각까지 빼야 지팡이가 탄이 나가는 쪽을 가리킨다.
                float aim = rear ? .14f - HeroMesh.Column(HeroMesh.Yaw(facing)).Turn : 0f;
                float t = age < peak ? MathF.Max(0f, age) / peak : (hold - age) / (hold - peak);
                float kick = .105f * t * t * (3f - 2f * t);
                // 시전 속도가 빨라져도 발사보다 늦게 겨누지 않는다.
                float reach = hero.SpellCastTotal is > 0f and < RearLead ? hero.SpellCastTotal : RearLead;
                return new(new(HeroAction.Fire + 2, facing), true, facing, 0, Thrust: new(aim, kick, rear ? reach : 0f));
            }
            if (age >= hold && frame is >= 12 and <= 15)
                return new(new(HeroAction.Fire + 3, facing), true, facing, 0, Thrust: new(0f, 0f, rear ? RearReturn : 0f));
        }
        return action.Frame == HeroAction.Launch ? new(null, false, action.Facing, 0) : new(action, true, action.Facing, 0);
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
    /// <param name="motion">옮겨 갈 동작의 이름과 장(1부터).</param>
    public static float Time(string motion, int frame) => motion switch
    {
        "dash" => .05f,
        "strike1" or "strike2" or "strike3" or "strike1b" or "strike2b" or "strike3b" or "carry" or "carryb" => .08f,
        "forge" => .09f,
        "response" => .04f,
        "action" => frame switch
        {
            HeroAction.Fire + 2 or HeroAction.Cold + 2 or HeroAction.Lightning + 2 => Lead,
            HeroAction.Pivot => .06f,
            HeroAction.Settle => .14f,
            _ => .09f,
        },
        "cast" or "channel" => .09f,
        "die" => .10f,
        _ => .15f,
    };
}
