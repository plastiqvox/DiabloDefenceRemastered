using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

namespace DiabloDefenceRemastered.Core.Art;

public readonly record struct CryptPose(CryptSheet? Sheet, int Index, Vector2 Direction, int AttackFrame = 0);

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
        float progress = duration > 0 ? Math.Clamp(a.T / duration, 0, 1) : 0;
        switch (e.Def.Id)
        {
            case "skeleton_king":
                if (phaseTick >= 0 && e.PhaseIdx > 0 && tick >= phaseTick && tick < e.InvulnUntilTick)
                {
                    float u = (tick - phaseTick) / (float)(e.InvulnUntilTick - phaseTick);
                    return new(CryptSheet.King, Transformation(u), e.Facing);
                }
                if (pattern?.Actions is [RoyalCombo])
                    return new(CryptSheet.King, Cut(a, duration), a.Dir);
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
                if (pattern?.Def.Id is "spit" or "belly_spray")
                {
                    if (a.Stage == 0)
                        return new(CryptSheet.Spray, Inhale(progress), e.Facing);
                    int elapsed = beat.Kind == BodyCue.Spray && beat.Tick >= a.BeginTick ? age : int.MaxValue;
                    return new(CryptSheet.Spray, Spit(elapsed, NextWave(pattern, tick - a.BeginTick)), e.Facing);
                }
                if (!a.Active && beat.Kind == BodyCue.Spray && age is >= 0 and < 12)
                    return new(CryptSheet.Spray, Spit(age, int.MaxValue), beat.Direction);
                return default;

            case "blackash":
                if (a.Active && a.Stage == RetreatShot.EscapeStage) return default;
                // 연사 마지막 발 다음 틱에 저격 준비가 시작되기도 한다. 활을 내리는 짧은 반동만 마친다.
                if (beat.Kind == BodyCue.Volley && age is >= 0 and < 7 && a.Stage == 0 && duration > .3f)
                    return new(null, 0, beat.Direction, BowFrame(age, int.MaxValue));
                if (pattern?.Def.Id == "piercing_shot")
                {
                    bool fired = beat.Kind == BodyCue.Snipe && beat.Tick >= a.BeginTick;
                    // 연사에서 바로 조준하는 경우 반동 마지막 장에서 활을 다시 세운 뒤 무릎을 굽힌다.
                    bool chained = beat.Kind == BodyCue.Volley && a.Stage == 0 && age >= 7 &&
                                   age - a.T / World.Dt <= 7 && duration > .6f;
                    int pose = chained && age < 17 ? CryptSheet.Bow.Between(4, 0, (age - 7) / 9f)
                        : a.Stage == 0 ? Aim(chained ? (age - 16) / (duration / World.Dt - 15) : progress)
                        : !fired ? 0 : LowerBow(age);
                    return new(CryptSheet.Bow, pose, a.Dir);
                }
                if (pattern?.Def.Id is "volley" or "blazing_volley")
                {
                    // 가까이 붙으면 물러나는 동안 탄막 시계도 멈춘다.
                    if (a.Stage == 0) return default;
                    if (a.Point != Vector2.Zero) return new(null, 0, a.Dir, 6);
                    int elapsed = beat.Kind == BodyCue.Volley && beat.Tick >= a.BeginTick ? age : int.MaxValue;
                    int next = NextWave(pattern, tick - a.BeginTick);
                    return new(null, 0, elapsed < 4 ? beat.Direction : a.Dir, BowFrame(elapsed, next));
                }
                if (!a.Active && beat.Kind == BodyCue.Volley && age is >= 0 and < 11)
                    return new(null, 0, beat.Direction, BowFrame(age, int.MaxValue));
                return default;
        }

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

    // 모르덴 2페이즈의 반대 회전 탄막도 독립된 발사다. 후퇴로 옮겨진 BeginTick을 기준으로 다시 센다.
    private static int NextWave(PatternAbility pattern, int since)
    {
        int next = int.MaxValue;
        for (int j = 0; j < pattern.Actions.Count; j++)
            if (pattern.Actions[j] is Barrage barrage)
                for (int i = 0; i < barrage.Params.Waves; i++)
                {
                    int left = barrage.WaveOffset(i) - since;
                    if (left <= 0) continue;
                    next = Math.Min(next, left);
                    break;
                }
        return next;
    }

    // 무릎을 굽힌 뒤부터 시위를 당긴다. 마지막 조준 자세는 발사할 때까지 고정한다.
    private static int Aim(float u) => u < .32f
        ? CryptSheet.Bow.Between(0, 1, u / .32f)
        : CryptSheet.Bow.Between(1, 2, (u - .32f) / .38f);

    private static int LowerBow(int age) => age < 7
        ? CryptSheet.Bow.Between(3, 1, (age - 2) / 5f)
        : CryptSheet.Bow.Between(1, 0, (age - 7) / 8f);

    private static int Inhale(float u) => u switch
    {
        < .4f => CryptSheet.Spray.Between(0, 1, u / .4f),
        < .8f => CryptSheet.Spray.Between(1, 2, (u - .4f) / .4f),
        _ => CryptSheet.Spray.Between(2, 3, (u - .88f) / .11f)
    };

    // 16장 중 11은 만작, 12가 놓는 순간. 마지막 발만 활을 끝까지 내린다.
    public static int BowFrame(int age, int next) =>
        age < 2 ? 12 : age < 4 ? 13 : next <= 2 ? 11 : next <= 4 ? 10 : next <= 6 ? 8 :
        next != int.MaxValue ? 6 : age < 7 ? 14 : 15;

    // 첫 발만 크게 들이마시고, 9틱 간격의 교차 분사도 양발을 고정한 채 작은 호흡으로 잇는다.
    public static int Spit(int age, int next)
    {
        if (age < 3) return 5;
        if (next == int.MaxValue) return age < 6 ? 6 : CryptSheet.Spray.Between(4, 0, (age - 7) / 4f);
        return age < 5 ? 6 : next <= 2 ? 8 : 7;
    }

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

    public static int Cut(in ActionState a, float firstWarning)
    {
        var t = RoyalCombo.SinceImpact(a, firstWarning);
        var king = CryptSheet.King;
        if (a.Stage > 0 && a.Count == 2)
            return t switch
            {
                < -.11f => king.Between(4, 3, (t + .25f) / .14f),
                < 0 => king.Between(3, 2, (t + .11f) / .11f),
                < .14f => king.Between(2, 1, t / .14f),
                _ => king.Between(1, 0, (t - .14f) / .08f)
            };
        if (a.Stage > 0 && a.Count == 3)
            return t switch
            {
                < -.48f => king.Between(0, 1, (t + .66f) / .18f),
                < -.12f => king.Between(1, 11, (t + .48f) / .30f),
                < 0 => king.Between(11, 12, (t + .09f) / .09f),
                < .20f => king.Between(12, 13, (t - .02f) / .18f),
                < .34f => king.Between(13, 4, (t - .20f) / .14f),
                _ => king.Between(4, 0, (t - .34f) / .18f)
            };
        return t switch
        {
            < -.24f => king.Between(0, 1, (t + .49f) / .25f),
            < -.07f => king.Between(1, 2, (t + .24f) / .17f),
            < .05f => king.Between(2, 3, (t + .07f) / .08f),
            _ => king.Between(3, 4, (t - .05f) / .12f)
        };
    }
}
