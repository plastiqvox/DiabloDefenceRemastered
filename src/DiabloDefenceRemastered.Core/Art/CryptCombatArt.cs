using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

namespace DiabloDefenceRemastered.Core.Art;

public readonly record struct CryptPose(CryptSheet? Sheet, int Index, Vector2 Direction);

// 시뮬레이션의 준비·타격·발사 시각을 읽는다. 렌더 프레임이나 효과 재생 횟수로 시간을 누적하지 않는다.
public static class CryptCombatArt
{
    public static CryptPose Sample(Enemy e, PatternAbility? pattern, int tick, int phaseTick = -1)
    {
        if (!e.IsAlive) return default;
        ref readonly var a = ref e.Action;
        var beat = e.Beat;
        int age = tick - beat.Tick;
        float duration = pattern?.Def.Telegraph?.Time ?? 0f;
        switch (e.Def.Id)
        {
            case "skeleton_king":
                if (phaseTick >= 0 && e.PhaseIdx > 0 && tick >= phaseTick && tick < e.InvulnUntilTick)
                {
                    float u = (tick - phaseTick) / (float)(e.InvulnUntilTick - phaseTick);
                    return new(CryptSheet.King, Transformation(u), e.Facing);
                }
                if (pattern?.Actions is [RoyalCombo])
                    return new(CryptSheet.Combo, RoyalStaff.Frame(RoyalStaff.Clock(a, duration)), a.Dir);
                if (pattern?.Actions is [.., Dash dash])
                {
                    if (a.Stage > 0 && a.Sub == 0 && a.Count > 0 && beat.Kind == BodyCue.Brake && age is >= 0 and < 13)
                        return Brake(beat, age, a.Dir, chain: true);
                    return new(CryptSheet.King, Rush(a, duration, dash.Params.ChainPause), a.Dir);
                }
                if (!a.Active && beat.Kind == BodyCue.Brake && age is >= 0 and < 19)
                    return Brake(beat, age, e.Facing, chain: false);
                return default;

            case "rotfeast":
                return new(CryptSheet.Morden, MordenBody.Frame(e, pattern, tick), e.Facing);

            case "blackash":
                return new(CryptSheet.Isella, IsellaBody.Frame(e, pattern, tick), e.Facing);

            case Gravedigger.Id:
                // 방향은 공격마다 한 번만 굳는다. 끌어오는 동안에는 상대를 따라 돈다.
                return new(CryptSheet.Grave, GraveBody.Frame(e), a.Active ? a.Dir : e.Facing);

            case Captain.Id:
                return new(CryptSheet.Captain, CaptainBody.Frame(e, tick), a.Active ? a.Dir : e.Facing);
        }

        if (a.Active && e.Kit.Part(e.PhaseIdx, a.PartIndex) is ChaseMelee { Combo: true })
            return new(CryptSheet.BoneCombo, BoneAxe.Frame(a.T), a.Dir);
        if (e.Downed || (a.Active && e.Kit.Part(e.PhaseIdx, a.PartIndex) is ChaseMelee { Maul: not null }))
            return new(CryptSheet.Zombie, ZombieBody.Frame(e), a.Active ? a.Dir : e.Facing);
        if (a.Active || e.FrozenTime > 0 || e.InEgg) return default;
        var body = e.Def.Id switch
        {
            "skeleton" => CryptSheet.Bone,
            "skeleton_guard" when e.GuardBroken => CryptSheet.Bone,
            "zombie" => CryptSheet.Flesh,
            _ => null
        };
        if (body != null && e.Life == LifeState.Emerging && e.WakeTick > tick)
        {
            float u = (tick - e.SpawnTick) / (float)Math.Max(1, e.WakeTick - e.SpawnTick);
            int index = u < .38f ? body.Between(0, 1, u / .38f)
                                    : body.Between(1, 2, (u - .38f) / .48f);
            return new(body, index, e.Facing);
        }
        if (e.Def.Id == "skeleton_guard")
        {
            if (!e.GuardBroken && beat.Kind == BodyCue.Block && age is >= 0 and < 12)
                return new(CryptSheet.Guard, CryptSheet.Guard.Between(1, 0, (age - 2) / 8f), beat.Direction);
            if (e.GuardBroken && beat.Kind == BodyCue.Break && age is >= 0 and < 39)
                return age switch
                {
                    < 16 => new(CryptSheet.Guard, CryptSheet.Guard.Between(2, 3, (age - 2) / 13f), beat.Direction),
                    < 29 => new(CryptSheet.Guard, CryptSheet.Guard.Between(3, 4, (age - 16) / 12f), beat.Direction),
                    _ => new(CryptSheet.Bone, 2, beat.Direction)
                };
        }
        if (body == null || age < 0) return default;
        return beat.Kind switch
        {
            BodyCue.Stagger when age < 10 => new(body, body.Between(3, 2, (age - 1) / 7f), beat.Direction),
            BodyCue.Thaw when age < 14 => new(body, age < 6 ? body.Between(4, 3, age / 6f)
                                                      : body.Between(3, 2, (age - 6) / 6f), beat.Direction),
            _ => default
        };
    }

    // 전용 반응 자세가 없는 일반 적은 짧게 밀렸다 중심을 잡는다. 월드 좌표와 충돌은 그대로 둔다.
    public static Vector2 Recoil(Enemy e, int tick)
    {
        if (e.Action.Active || e.FrozenTime > 0 || !e.IsAlive || e.InEgg) return default;
        int age = tick - e.Beat.Tick;
        if (age is < 0 or >= 13) return default;
        float move = e.Beat.Kind switch
        {
            BodyCue.Stagger => age < 3 ? age + 1 : 3f * MathF.Pow((13 - age) * .1f, 2),
            BodyCue.Thaw => 2f * MathF.Sin(age * MathF.PI / 13f),
            _ => 0
        };
        return -e.Beat.Direction * move;
    }

    /// <summary>
    /// 직격에 움찔한 만큼. 두 장 만에 밀렸다가 천천히 제자리로 돌아온다. 무거운 한 방에는 밀린 채 잠깐 버틴다.
    /// 다 돌아온 뒤에는 남은 비틀거림(<see cref="Recoil"/>)이 이어받는다.
    /// </summary>
    public static Vector2 Flinch(Enemy e, int tick)
    {
        const int hold = 7;
        int age = tick - e.FlinchTick, last = e.FlinchHeavy ? Enemy.HeavyFlinchTicks : Enemy.FlinchTicks, held = e.FlinchHeavy ? hold : 1;
        if (age < 0 || age >= last || e.FrozenTime > 0 || !e.IsAlive || e.InEgg) return default;
        float back = MathF.Max(0f, (age - held) / (float)(last - held));
        return e.FlinchPush * (age == 0 ? .6f : (1f - back) * (1f - back));
    }

    /// <summary>
    /// 실시간 3D 몸이 밀리는 만큼(머리 높이에서의 화면 px, 위가 +)과 눌리는 몫. 발은 제자리에 두고 가슴과 어깨부터 넘어간다. 머리에서 재므로 몸 전체를 미는 것보다 크게 준다.
    /// </summary>
    public static Vector3 Lean(Enemy e, int tick)
    {
        var push = Flinch(e, tick);
        return new Vector3(push.X, -push.Y, 0f) * 1.8f + new Vector3(0f, 0f, e.FlinchHeavy ? .006f * push.Length() : 0f);
    }

    /// <summary>밀린 몸이 덮는 자리. 머리는 <see cref="Lean"/> 에서 잰 높이보다 위에 있어 조금 더 멀리 간다(<c>Flesh.fx</c> 의 Leant).</summary>
    public static (Vector2 Low, Vector2 High) Reach(Vector3 lean, Vector2 low, Vector2 high)
    {
        var push = new Vector2(lean.X, lean.Y) * 1.6f;
        return (low + Vector2.Min(push, default), high + Vector2.Max(push, default));
    }

    /// <summary>그림 한 장짜리 보스가 밀리는 끝(px). 발까지 함께 옮겨 가므로 무거운 한 방에도 이보다 밀지 않는다.</summary>
    public const float FlatPush = 4.5f;

    /// <summary>움찔한 만큼 몸이 발 쪽으로 눌리는 몫. 그림 한 장짜리 몸은 기울일 수 없어 잠깐 움츠러드는 것으로 대신한다.</summary>
    public static float Crouch(Vector2 flinch) => MathF.Min(.05f, .01f * flinch.Length());

    public static int Transformation(float u) => u switch
    {
        < .17f => CryptSheet.King.Between(8, 9, u / .17f),
        < .32f => CryptSheet.King.Between(9, 8, (u - .17f) / .15f),
        < .43f => CryptSheet.King.Between(8, 9, (u - .32f) / .11f),
        < .56f => CryptSheet.King.Between(9, 10, (u - .43f) / .13f),
        < .88f => CryptSheet.King.Between(10, 9, (u - .72f) / .16f),
        _ => CryptSheet.King.Between(9, 8, (u - .88f) / .12f)
    };

    // 마지막 판정이 끝난 뒤에만 쓴다. 다음 돌진의 조준선은 즉시 고정하고 몸만 그쪽으로 돌아선다.
    private static CryptPose Brake(BodyBeat beat, int age, Vector2 target, bool chain)
    {
        var king = CryptSheet.King;
        int from = FacingMath.ToColumn(beat.Direction, 8);
        int to = FacingMath.ToColumn(target, 8);
        int delta = (to - from + 12) % 8 - 4;
        // 정반대면 앞을 보이며 돈다. 한 번에 45도씩만 돌려 왕홀이 반대편으로 튀지 않게 한다.
        if (delta == -4 && from >= 4) delta = 4;
        int turn = Math.Min(Math.Abs(delta), age / 3);
        Vector2 facing = FacingMath.FromColumn((from + Math.Sign(delta) * turn + 8) % 8, 8);

        int stride = Stride(beat.StrideTime);
        int pose;
        if (age < 3) pose = stride;
        else if (age < 5) pose = stride == 6 ? king.Between(6, 5, .5f)
            : stride == 7 ? king.Between(7, 5, .5f) : 5;
        else if (age < 11) pose = king.Between(5, 8, (age - 5) / 6f);
        else pose = chain ? 8 : king.Between(15, 14, (age - 11) / 7f);
        return new(king, pose, facing);
    }

    public static int Rush(in ActionState a, float warning, float pause)
    {
        if (a.Stage == 0 || a.Sub == 0)
        {
            float duration = a.Stage == 0 ? warning : pause;
            float start = a.Stage == 0 ? .13f : .38f;
            return CryptSheet.King.Between(8, 5, (a.T / Math.Max(duration, World.Dt) - start) / (.90f - start));
        }
        if (a.Sub != 1) return 5;
        return Stride(a.T);
    }

    // 기존 왕복 주기 4/14초. 발을 바꾸는 두 중간 자세를 역순으로도 쓴다.
    private static int Stride(float time)
    {
        int stride = (int)(time * 28) % 8;
        return stride switch
        {
            0 => 6, 1 or 7 => CryptSheet.King.Between(6, 7, .5f), 2 or 6 => 7,
            3 or 5 => CryptSheet.King.Between(7, 5, .5f), _ => 5
        };
    }
}
