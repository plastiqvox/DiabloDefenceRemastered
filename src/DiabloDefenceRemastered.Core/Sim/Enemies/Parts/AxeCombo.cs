using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Director;

namespace DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

public sealed record AxeComboParams
{
    /// <summary>한 타의 피해(기본 피해에 곱한다). 앞의 두 번은 약하고 마지막은 세다.</summary>
    public float Light { get; init; } = .6f;
    public float Heavy { get; init; } = 1.4f;
    /// <summary>마지막 타가 바닥을 찍은 자리의 이펙트와 그 반경.</summary>
    public EffectRef? Impact { get; init; }
    public float ImpactRadius { get; init; } = 22f;
}

/// <summary>
/// 도끼 해골의 원투쓰리. 거리를 좁혀 가며 약하게 두 번 긋고 크게 감아 내려찍는다.
/// 부채꼴이나 거리로 재지 않고, 그림과 같은 표(<see cref="BoneAxe"/>)로 움직이는 도끼가 실제로 몸을 지나간 타만 맞는다. 한 타는 한 번만 맞는다.
/// 화면의 궤적은 날 끝보다 조금 길게 그리므로 그 끝자락에 스치는 것은 맞지 않는다(2026-12-25 사용자 "궤적은 실제 사거리보다 좀 더 길게").
/// </summary>
public sealed class AxeCombo(AxeComboParams p, float? damage)
{
    private const float TurnSpeed = 3f;   // 라디안/초
    private const int Last = BoneAxe.Strikes - 1;

    public bool InReach(in EnemyCtx ctx) =>
        ctx.DistToHero <= MathF.Max(ctx.Contact + 2f, BoneAxe.Approach(ctx.DirToHero, ctx.Self.Def.Scale)) &&
        ctx.World.Nav.ProjectileLineClear(ctx.Self.Pos, ctx.HeroPos);

    // Count 는 지금 타(0부터), Hit 은 그 타에 이미 맞았는지, Point 는 그 타를 휘두르기 시작한 자리(궤적이 지나온 길에 남는다), From 은 막타에 뛰어들 만큼.
    // Sub 이 Lowering 이면 연타를 그만두고 도끼를 내리는 중이다. 이때 T 는 그림의 시각이고, 남은 궤적이 마저 사그라들도록 연타의 시각은 DashLength 가 잇는다.
    public const byte Lowering = 1;

    public void Begin(in EnemyCtx ctx, ref ActionState action)
    {
        action.T = 0f;
        action.Count = 0;
        action.Hit = false;
        action.Sub = 0;
        action.Point = ctx.Self.Pos;
        // 몸은 연타 시트가 그리지만, 공격 클립을 같은 길이로 흘려 클립을 읽는 쪽에서도 공격 중으로 보이게 한다.
        var length = ctx.ClipLength(ClipKind.Attack);
        ctx.Self.Anim.Play(ClipKind.Attack, loop: false, length > 0f ? length / BoneAxe.End : 1f);
    }

    public ActionStatus Tick(in EnemyCtx ctx, ref ActionState action)
    {
        var self = ctx.Self;
        var scale = self.Def.Scale;
        if (action.Sub == Lowering)
        {
            ctx.AdvanceClip();
            self.Intent = MoveIntent.Hold;
            action.DashLength += ctx.Dt;
            return BoneAxe.Lowering(ref action.T, ctx.Dt) ? ActionStatus.Running : ActionStatus.Done;
        }
        float before = action.T, now = action.T = before + ctx.Dt;
        ctx.AdvanceClip();
        int strike = BoneAxe.Strike(now);
        if (strike != action.Count)
        {
            action.Count = strike;
            action.Hit = false;
        }
        float body = ctx.Decoy is { } decoy ? decoy.Radius * .5f : ctx.World.Hero.Radius;
        // 너무 멀어진 상대에게는 다음 타를 휘두르지 않고 도끼를 내린다. 휘두르는 도중에는 멈추지 않는다.
        if (BoneAxe.Aiming(now) && ctx.DistToHero > BoneAxe.Lost(now, ctx.DirToHero, scale, body))
        {
            action.Sub = Lowering;
            action.DashLength = now;
            action.T = BoneAxe.Lower(now);
            self.Intent = MoveIntent.Hold;
            return ActionStatus.Running;
        }
        var blow = BoneAxe.Of(strike);
        // 등 뒤로 돌아간 상대는 쫓아 돌지 않는다.
        if (BoneAxe.Aiming(now) && Vector2.Dot(action.Dir, ctx.DirToHero) > 0f)
            action.Dir = RoyalCombo.Turn(action.Dir, ctx.DirToHero, TurnSpeed * ctx.Dt);
        if (before < blow.Swing && now >= blow.Swing)
        {
            action.Point = self.Pos;
            // 헛쳐도 휘두르는 소리는 난다.
            ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.EnemyAttack, self.Pos, self.Def, self.Id));
        }

        // 도끼가 얹힐 자리까지만 다가선다. 둔화되면 걸음도 그만큼 짧다.
        float step = BoneAxe.Advance(before, now, scale, action.Dir);
        float ahead = Vector2.Dot(ctx.HeroPos - self.Pos, action.Dir);
        bool room = ahead <= 0f || ctx.DistToHero - step > MathF.Max(ctx.Contact, BoneAxe.Stand(action.Dir, scale));
        var stride = step > 0f && room ? action.Dir * step : Vector2.Zero;
        if (now >= BoneAxe.Leap)
        {
            // 도끼가 상대 위에 떨어지도록 뛰어들 자리를 한 번 정한다. 그 뒤에 비키면 빈 바닥을 찍는다.
            if (before < BoneAxe.Leap) action.From = BoneAxe.LeapTo(self.Pos, scale, action.Dir, ctx.HeroPos);
            stride = action.From * BoneAxe.LeapShare(before, now);
            // 몸이 닿으면 옆으로 미끄러질 뿐 겹치지 않는다.
            float closing = Vector2.Dot(stride, ctx.DirToHero);
            if (closing > 0f && ctx.DistToHero - closing < ctx.Contact)
                stride -= ctx.DirToHero * (closing - MathF.Max(0f, ctx.DistToHero - ctx.Contact));
        }
        float length = stride.Length();
        self.Intent = length > 1e-3f ? MoveIntent.Straight(stride / length, length / ctx.Dt / MathF.Max(1f, self.BaseMoveSpeed)) : MoveIntent.Hold;

        if (strike == Last && before < blow.Peak && now >= blow.Peak)
        {
            BoneAxe.Pose(blow.Peak, action.Dir, scale, out _, out var tip, out var heel);
            var at = self.Pos + BoneAxe.Spot.Lerp(tip, heel, .5f).Floor;
            if (ctx.World.Nav.ProjectileLineClear(self.Pos, at)) EnemyFx.Effect(ctx.World, p.Impact, at, p.ImpactRadius * scale, action.Dir);
        }

        if (!action.Hit && BoneAxe.Touches(self.Pos, scale, action.Dir, strike, before, now, ctx.HeroPos, body) &&
            ctx.World.Nav.ProjectileLineClear(self.Pos, ctx.HeroPos))
        {
            action.Hit = true;
            ctx.HitHero(ctx.FinalDamage((damage ?? self.Def.Damage) * (strike == Last ? p.Heavy : p.Light)), action.Dir);
        }
        return now >= BoneAxe.End ? ActionStatus.Done : ActionStatus.Running;
    }
}
