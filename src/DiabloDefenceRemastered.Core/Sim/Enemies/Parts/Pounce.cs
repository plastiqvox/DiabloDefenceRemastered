using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Nav;

namespace DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

public sealed record PounceParams
{
    public required float Damage { get; init; }
    public float Knockback { get; init; }
    /// <summary>두 주먹이 찍은 자리에서 터지는 반경.</summary>
    public float Radius { get; init; } = 60f;
    /// <summary>한 번에 뛰어 닿는 거리(px). 이보다 멀면 못 미친다.</summary>
    public float Reach { get; init; } = 340f;
    public float Recovery { get; init; } = .933f;
    /// <summary>이어 뛰는 횟수. 찍고 나서도 표적이 <see cref="ChainFrom"/> 보다 멀면 주먹을 뽑자마자 다시 웅크려 뛴다.</summary>
    public int Chain { get; init; } = 1;
    public float ChainFrom { get; init; } = 150f;
    /// <summary>표적이 이보다 가까우면 자세를 다 되찾기 전에(<see cref="MordenBody.Regain"/>) 다음 공격으로 넘어간다. 0 이면 늘 다 되찾는다.</summary>
    public float FollowRange { get; init; }
    public EffectRef? Impact { get; init; }
    public ShakeDef? Shake { get; init; }
}

/// <summary>
/// 모르덴이 멀어진 거리를 한 번에 좁히는 도약(2026-12-24 사용자 "뛰어서 점프해서 덮치는 건?", "거리 좁히는 수단이 필요할 듯").
/// 웅크리는 동안에는 표적을 따라 돌고, 발이 떨어지는 순간 표적이 선 자리로 뛴다. 뜬 뒤에는 따라가지 않으므로 그 자리를 벗어나면 맞지 않는다.
/// 한 번에 못 미치면 붙을 때까지 이어 뛴다(2026-12-26 "거리 좁히는 패턴을 너무 안 씀"). 뛸 때마다 다시 웅크리는 몸이 예고다.
/// 바닥에 떨어질 자리를 긋지 않는다. 뜬 몸과 그 아래를 따라가는 그림자가 예고다. 마지막으로 착지한 뒤에는 돌진보다 빨리 일어나 붙어서 싸운다.
/// </summary>
public sealed class Pounce(PounceParams p) : IEnemyAction, IDamageInfo
{
    public const byte Airborne = 1, Landed = 2, Crouching = 3;
    private const float TurnSpeed = 4f;   // 라디안/초

    public PounceParams Params => p;
    public float? BaseDamage => p.Damage;
    public float? AreaRadius => p.Radius;
    public bool MultiTick => true;
    public bool OwnsState => true;

    /// <summary>웅크린 채 표적을 따라 돈다.</summary>
    public static void Aim(in EnemyCtx ctx, ref ActionState action) =>
        action.Dir = RoyalCombo.Turn(action.Dir, ctx.DirToHero, TurnSpeed * ctx.Dt);

    /// <summary>다음 한 번에 뛰어 넘을 길이 벽에 막히지 않았는지.</summary>
    public bool Clear(in EnemyCtx ctx) => ctx.World.Nav.HasClearLine(ctx.Self.Pos,
        ctx.Self.Pos + ctx.DirToHero * Math.Clamp(ctx.DistToHero - ctx.Contact, 1f, MathF.Max(1f, p.Reach)), ctx.Self.Radius);

    // 주먹은 발보다 앞을 찍는다. DashLength 는 발이 나아갈 거리다.
    private static float Speed(in ActionState action) => action.DashLength / MordenBody.Air;

    /// <summary>두 주먹이 찍을 자리.</summary>
    public static Vector2 LandingPoint(in EnemyCtx ctx, in ActionState action)
    {
        float left = action.Sub == Airborne ? Speed(action) * MathF.Max(0f, MordenBody.Air - action.T) : 0f;
        return MordenBody.Crash(Dash.Reach(ctx, ctx.Self.Pos, action.Dir, left), ctx.Self.Def.Scale, action.Dir, drawn: false);
    }

    // Count 는 몇 번째 도약인지(1부터).
    public void Begin(in EnemyCtx ctx, ref ActionState action)
    {
        action.Count = 0;
        Jump(ctx, ref action);
    }

    private void Jump(in EnemyCtx ctx, ref ActionState action)
    {
        var self = ctx.Self;
        action.Count++;
        action.T = 0f;
        action.Sub = Airborne;
        action.Dir = ctx.DirToHero;
        float ahead = Vector2.Dot(MordenBody.Crash(Vector2.Zero, self.Def.Scale, action.Dir, drawn: false), action.Dir);
        action.DashLength = MathF.Max(1f, MathF.Min(p.Reach, ctx.DistToHero) - ahead);
        Fly(self, action);
        var w = ctx.World;
        w.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.EnemyAttack, self.Pos, self.Def, self.Id));
        var at = LandingPoint(ctx, action);
        w.Spawner.SpawnTelegraph(new TelegraphSpawn(null, TelegraphShape.Circle, at, at, p.Radius, MordenBody.Air, Faction.Enemy, self.Id));
    }

    private static void Fly(Enemy self, in ActionState action) =>
        self.Intent = MoveIntent.Straight(action.Dir, Speed(action) / MathF.Max(1f, self.MoveSpeed));

    public ActionStatus Tick(in EnemyCtx ctx, ref ActionState action)
    {
        var self = ctx.Self;
        float before = action.T;
        action.T += ctx.Dt;
        self.Intent = MoveIntent.Hold;
        if (action.Sub == Landed)
        {
            // 박힌 주먹을 뽑는 순간 한 번만 정한다. 되찾은 자세로 서 있는 동안에는 뛰지 않는다.
            if (before < MordenBody.Pry && action.T >= MordenBody.Pry && action.Count < p.Chain && ctx.DistToHero > p.ChainFrom && Clear(ctx))
                action.Sub = Crouching;
            bool follow = action.T + 1e-4f >= MordenBody.Regain && ctx.DistToHero <= p.FollowRange;
            return follow || action.T >= p.Recovery ? ActionStatus.Done : ActionStatus.Running;
        }
        if (action.Sub == Crouching)
        {
            action.Dir = RoyalCombo.Turn(action.Dir, ctx.DirToHero, 2f * TurnSpeed * ctx.Dt);
            if (action.T + 1e-4f >= MordenBody.Rebound) Jump(ctx, ref action);
            return ActionStatus.Running;
        }
        if (action.T + 1e-4f < MordenBody.Air)
        {
            Fly(self, action);
            return ActionStatus.Running;
        }
        self.Vel = Vector2.Zero;
        action.Sub = Landed;
        action.T = 0f;
        Land(ctx, action, p.Radius, p.Damage, p.Knockback, p.Impact, p.Shake);
        return ActionStatus.Running;
    }

    /// <summary>두 주먹으로 바닥을 찍는다. 맞았으면 참.</summary>
    internal static bool Land(in EnemyCtx ctx, in ActionState action, float radius, float damage, float knockback, EffectRef? impact, ShakeDef? shake)
    {
        var self = ctx.Self;
        var w = ctx.World;
        EnemyFx.Effect(w, impact, MordenBody.Crash(self.Pos, self.Def.Scale, action.Dir, drawn: true), radius, action.Dir);
        if (shake is { } s) w.Presentation.Shake(new ShakeEvent(ctx.Tick, s.Px, s.Duration));
        return damage > 0f && Strike(ctx, MordenBody.Crash(self.Pos, self.Def.Scale, action.Dir, drawn: false), radius, damage, knockback);
    }

    internal static bool Strike(in EnemyCtx ctx, Vector2 center, float radius, float damage, float knockback)
    {
        float body = ctx.Decoy is { } decoy ? decoy.Radius * .5f : ctx.World.Hero.Radius;
        if (!MordenBody.Within(center, radius, ctx.HeroPos, body) || !ctx.World.Nav.ProjectileLineClear(ctx.Self.Pos, ctx.HeroPos)) return false;
        FistBlow.Hurt(ctx, ctx.FinalDamage(damage), ctx.DirToHero, knockback);
        return true;
    }
}

public sealed record SubmergeParams
{
    public required float Damage { get; init; }
    public float Knockback { get; init; }
    /// <summary>솟구치는 물기둥과 두 주먹이 찍은 자리에 맞는 반경.</summary>
    public float Radius { get; init; } = 58f;
    /// <summary>날아가는 몸에 스쳐 맞는 반경.</summary>
    public float Body { get; init; } = 32f;
    /// <summary>솟구친 기세로 날아가는 가장 먼 거리(px).</summary>
    public float Reach { get; init; } = 330f;
    /// <summary>표적 둘레에 늪이 차오르는 시간(초). 다 차면 몸이 솟는다.</summary>
    public float Rise { get; init; } = 1f;
    /// <summary>표적 둘레에 차오르는 늪.</summary>
    public required GroundHazardParams Swamp { get; init; }
    /// <summary>제 발밑에 고여 몸을 삼키는 독물의 반경.</summary>
    public float Puddle { get; init; } = 46f;
    /// <summary>수면을 뚫을 때 사방으로 튀는, 맞으면 다치는 독물.</summary>
    public DashSplashParams? Splash { get; init; }
    public float Recovery { get; init; } = 1.4f;
    public EffectRef? Impact { get; init; }
    public ShakeDef? Shake { get; init; }
}

/// <summary>
/// 제 독물 속으로 가라앉았다가 표적 둘레에 차오른 독늪에서 솟구치며 표적에게 몸을 날린다
/// (2026-12-24 사용자 "캐릭터 주변에 독늪 생기면서 독늪에서 튀어나오는 패턴도", 2026-12-25 "솟구치면서 캐릭터에게 돌진").
/// 늪의 가운데는 늪이 생긴 순간 표적이 선 자리이고 그 뒤로 옮기지 않는다. 다 차기 전에 빠져나가야 솟구치는 물기둥을 피한다.
/// 수면을 뚫는 순간 방향을 정하고 그 뒤로 꺾지 않는다. 표적을 지나쳐 떨어지므로 물러나면 따라잡히고, 옆으로 비키면 벗어난다.
/// 한 번 맞았으면 뒤이은 몸과 주먹에는 또 맞지 않는다.
/// 잠긴 동안은 순간이동과 같은 <c>LifeState.Emerging</c> 이라 겨눌 수도 맞힐 수도 없다.
/// </summary>
public sealed class Submerge(SubmergeParams p) : IEnemyAction, IDamageInfo
{
    public const byte Sinking = 1, Breaching = 2, Landed = 3;
    private const float Past = 40f, Shortest = 200f;   // 표적을 지나치는 거리와, 코앞이어도 날아가는 거리
    private const float Skid = .2f;                    // 찍은 뒤 기세로 미끄러지는 시간
    /// <summary>이 묶음의 늪은 차오르는 동안 가운데가 끓어오르고 솟는다.</summary>
    public const string Breach = "rot_breach";

    public SubmergeParams Params => p;
    public float? BaseDamage => p.Damage;
    public float? AreaRadius => p.Radius;
    public bool MultiTick => true;
    public bool OwnsState => true;

    /// <summary>몸을 날리는 빠르기(px/초).</summary>
    public static float Speed(in ActionState action) => action.DashLength / (MordenBody.Breach - MordenBody.Surface);

    /// <summary>날아가는 발이 닿을 자리.</summary>
    public static Vector2 EndPoint(in EnemyCtx ctx, in ActionState action) =>
        Dash.Reach(ctx, ctx.Self.Pos, action.Dir, Speed(action) * Math.Clamp(MordenBody.Breach - action.T, 0f, MordenBody.Breach - MordenBody.Surface));

    /// <summary>표적이 선 자리에 이 몸이 솟을 틈이 있는지.</summary>
    public static bool Clear(in EnemyCtx ctx) => TryPlace(ctx, out _);

    private static bool TryPlace(in EnemyCtx ctx, out Vector2 at) =>
        PlacementResolver.TryPlace(ctx.World.Nav, ctx.Self.Pos, ctx.HeroPos, ctx.Self.Radius, out at) && Vector2.DistanceSquared(at, ctx.HeroPos) <= 45f * 45f;

    /// <summary>준비하는 동안 발밑에 독물이 고인다.</summary>
    public void Pool(in EnemyCtx ctx, float rise) => Flood(ctx, ctx.Self.Pos, p.Puddle, rise, rise + MordenBody.Sunk + .7f, p.Swamp.CapGroup);

    private void Flood(in EnemyCtx ctx, Vector2 at, float radius, float rise, float duration, string? group)
    {
        // 동그라미로 보이지 않게 조금 길쭉하다.
        var span = new Vector2(radius * .42f, 0f);
        ctx.World.Spawner.SpawnHazard(new HazardSpawn(p.Swamp.Effect, at - span * .5f, radius, duration, p.Swamp.Tick, ctx.FinalDamage(p.Swamp.Damage),
                                                      Faction.Enemy, ctx.Self.Id, CapGroup: group, Cap: p.Swamp.Cap, Span: span, Rise: rise));
        ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.SwampRise, at, ctx.Self.Def, ctx.Self.Id));
    }

    public void Begin(in EnemyCtx ctx, ref ActionState action)
    {
        action.T = 0f;
        action.Sub = Sinking;
        action.Hit = false;
        ctx.Self.Intent = MoveIntent.Hold;
        ctx.Self.InvulnUntilTick = Math.Max(ctx.Self.InvulnUntilTick, ctx.Tick + MathX.SecondsToTicks(MordenBody.Sunk + p.Rise, World.Dt) + 1);
        ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.SwampStep, ctx.Self.Pos, ctx.Self.Def, ctx.Self.Id));
    }

    public ActionStatus Tick(in EnemyCtx ctx, ref ActionState action)
    {
        var self = ctx.Self;
        var w = ctx.World;
        float before = action.T;
        action.T += ctx.Dt;
        self.Intent = MoveIntent.Hold;
        switch (action.Sub)
        {
            case Sinking:
                if (action.T + 1e-4f < MordenBody.Sunk) return ActionStatus.Running;
                if (TryPlace(ctx, out var at)) self.Pos = self.PrevPos = at;
                self.Vel = Vector2.Zero;
                self.Life = LifeState.Emerging;
                self.WakeTick = self.HiddenUntilTick = ctx.Tick + MathX.SecondsToTicks(p.Rise, World.Dt);
                Flood(ctx, self.Pos, p.Swamp.Radius, p.Rise, p.Rise + p.Swamp.Duration, Breach);
                w.Spawner.SpawnTelegraph(new TelegraphSpawn(null, TelegraphShape.Circle, self.Pos, self.Pos, p.Radius, p.Rise, Faction.Enemy, self.Id));
                action.Sub = Breaching;
                action.T = -ctx.Dt;   // 깨어나는 틱이 0이다
                return ActionStatus.Running;
            case Breaching:
                if (before < 0f)
                {
                    action.Dir = ctx.DirToHero;
                    action.DashLength = Vector2.Distance(self.Pos, Dash.Reach(ctx, self.Pos, action.Dir, Math.Clamp(ctx.DistToHero + Past, MathF.Min(Shortest, p.Reach), p.Reach)));
                    Burst(ctx, ref action);
                }
                if (action.T + 1e-4f < MordenBody.Breach)
                {
                    if (action.T + 1e-4f < MordenBody.Surface) return ActionStatus.Running;
                    self.Intent = MoveIntent.Straight(action.Dir, Speed(action) / MathF.Max(1f, self.MoveSpeed));
                    if (!action.Hit) action.Hit = Pounce.Strike(ctx, self.Pos, p.Body, p.Damage, p.Knockback);
                    return ActionStatus.Running;
                }
                action.Sub = Landed;
                action.T = 0f;
                Pounce.Land(ctx, action, p.Radius, action.Hit ? 0f : p.Damage, p.Knockback, p.Impact, p.Shake);
                return ActionStatus.Running;
            default:
                if (action.T < Skid)
                {
                    float left = 1f - action.T / Skid;
                    self.Intent = MoveIntent.Straight(action.Dir, .6f * left * left * Speed(action) / MathF.Max(1f, self.MoveSpeed));
                }
                return action.T >= p.Recovery ? ActionStatus.Done : ActionStatus.Running;
        }
    }

    private void Burst(in EnemyCtx ctx, ref ActionState action)
    {
        var self = ctx.Self;
        var w = ctx.World;
        w.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.SwampStep, self.Pos, self.Def, self.Id));
        w.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.EnemyAttack, self.Pos, self.Def, self.Id));
        if (p.Shake is { } s) w.Presentation.Shake(new ShakeEvent(ctx.Tick, s.Px * .7f, s.Duration));
        action.Hit = Pounce.Strike(ctx, self.Pos, p.Radius, p.Damage, p.Knockback);
        if (p.Splash is not { Projectile.IsBound: true } spray) return;
        // 사방으로 튀되 고르게 늘어서지 않는다. 같은 판이면 늘 같다.
        for (int i = 0; i < spray.Count; i++)
        {
            float u = StableHash.ToUnit(StableHash.Of(self.Id.Key, (uint)ctx.Tick, (uint)i)), v = StableHash.ToUnit(StableHash.Of(self.Id.Key, (uint)ctx.Tick, (uint)i, 1u));
            EnemyShots.FireClear(ctx, spray.Projectile.Def, self.Pos, MathX.FromAngle((i + .7f * u) / spray.Count * MathF.Tau), ctx.FinalDamage(spray.Damage),
                action.SightGated, spray.Speed, float.Lerp(spray.Range[0], spray.Range[1], v));
        }
    }
}
