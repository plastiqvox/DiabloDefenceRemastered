using DiabloDefenceRemastered.Core.Nav;

namespace DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

/// <summary>
/// 돌진 몸통(v0.9.4, 6.20 ⑦ — 기획 8.3 V19·9.5): <c>charge</c>(일반 적)·<c>dash</c>(패턴 동작) 공용.
/// 달리는 단계에 들어갈 때 공격 클립을 처음부터 반복(<c>anim_speed</c>)하고, 틱마다 클립을 돌린다(행동 중에는 EnemyThink 8번이 클립을 돌리지 않음).
/// 닿음은 지나간 길: 지난 틱 자리(<c>ActionState.From</c>) → 지금 자리 선분과 주인공 발의 거리 ≤ 두 반경 + 4 이면 한 번(<c>ActionState.Hit</c>, 돌진 하나에 한 번) —
/// 빠른 돌진(440px/s = 틱 7.3px)이 주인공을 한 틱에 건너뛰어도 맞는다. 원인은 <c>DamageCause.Charge</c>(<see cref="EnemyCtx.HitHero"/>).
/// </summary>
public static class DashBody
{
    /// <summary>닿는 거리 여유(px, 두 반경 위).</summary>
    public const float Slack = 4f;

    // 예고한 거리보다 짧아지지 않는다. 거리 제한 없이 고르는 왕의 돌진도 먼 표적을 맵 끝까지 쫓지는 않는다.
    public static float Length(float baseline, float distance, float overrun) =>
        overrun > 0f ? MathF.Max(baseline, MathF.Min(distance, 450f) + overrun) : baseline;

    /// <summary>다음 걸음에도 표적을 따라 꺾을 수 있는지. 남은 각을 다 썼거나 마지막 1/4이거나 표적을 스쳤으면 그대로 곧게 간다.</summary>
    public static bool Turning(in EnemyCtx ctx, in ActionState action, float speed) =>
        action.DashTurnLeft > 0f && !action.Hit && action.T < action.DashLength * .75f / speed &&
        Vector2.Dot(action.Dir, ctx.HeroPos - ctx.Self.Pos) > ctx.Contact + Slack;

    // 초반에 꺾지 않은 만큼 중반에도 선회할 수 있다. 마지막 1/4과 접촉 뒤에는 남은 각도를 쓰지 않는다.
    private static void Steer(in EnemyCtx ctx, ref ActionState action, float speed, float degreesPerSecond)
    {
        float window = action.DashLength * .75f / speed;
        float dt = Math.Min(ctx.Dt, window - (action.T - ctx.Dt));
        if (action.DashTurnLeft <= 0 || dt <= 0 || action.Hit) return;
        var target = ctx.HeroPos - ctx.Self.Pos;
        var forward = Vector2.Dot(action.Dir, target);
        if (forward <= ctx.Contact + Slack)
        {
            action.DashTurnLeft = 0f;
            return;
        }
        if (!ctx.SeenClearly || !ctx.World.Nav.HasClearLine(ctx.Self.Pos, ctx.HeroPos, ctx.Self.Radius)) return;
        var cross = action.Dir.X * target.Y - action.Dir.Y * target.X;
        float limit = MathF.Min(action.DashTurnLeft, degreesPerSecond * dt) * MathX.DegToRad;
        float turn = Math.Clamp(MathF.Atan2(cross, forward), -limit, limit);
        if (MathF.Abs(turn) > 1e-6f)
        {
            action.Dir = MathX.FromAngle(MathF.Atan2(action.Dir.Y, action.Dir.X) + turn);
            action.DashTurnLeft -= MathF.Abs(turn) / MathX.DegToRad;
        }
    }

    /// <summary>달리기 시작: 공격 클립 반복, 지난 자리 = 지금 자리, 닿음 지움.</summary>
    public static void Start(in EnemyCtx ctx, ref ActionState action, float turnDegrees)
    {
        var self = ctx.Self;
        self.Anim.Play(ClipKind.Attack, loop: true, self.Def.AnimSpeed > 0f ? self.Def.AnimSpeed : 1f);
        action.From = self.Pos;
        action.Hit = false;
        action.DashTurnLeft = turnDegrees;
    }

    /// <summary>직전 이동의 닿음부터 확인한다. 마지막 짧은 걸음도 판정한 뒤 실제 정지 위치에서 후속타를 고른다.</summary>
    public static bool Step(in EnemyCtx ctx, ref ActionState action, int damage, float speed, float turnRate, out bool wall)
    {
        var self = ctx.Self;
        ctx.AdvanceClip();
        var reach = ctx.Contact + Slack;
        if (!action.Hit && !ctx.World.Hero.Dead && MathX.DistanceSqToSegment(ctx.HeroPos, action.From, self.Pos) <= reach * reach &&
            ctx.World.Nav.ProjectileLineClear(self.Pos, ctx.HeroPos))
        {
            action.Hit = true;
            ctx.HitHero(damage, action.Dir, 0f, DamageCause.Charge);
        }
        action.From = self.Pos;

        float left = action.DashLength - speed * (action.T - ctx.Dt);
        wall = false;
        if (left > .001f && !(action.T > .1f && self.MoveBlockedTime > .05f))
        {
            Steer(ctx, ref action, speed, turnRate);
            float step = MathF.Min(speed * ctx.Dt, left);
            wall = self.Def.Id == "ghoul" && ctx.World.Nav.Clearance(self.Pos + action.Dir * (step + 1f)) < self.Radius;
            if (!wall)
            {
                self.Intent = MoveIntent.Straight(action.Dir, step / ctx.Dt / MathF.Max(1f, self.MoveSpeed));
                return true;
            }
        }
        self.Intent = MoveIntent.Hold;
        self.Vel = Vector2.Zero;
        return false;
    }
}

// ── dash ───────────────────────────────────────────────────────────

/// <summary>꼬리 탄 <c>{ "projectile", "every", "speed", "damage", "range" }</c> — 지난 꼬리 자리에서 <c>every</c> 이상 움직였으면 양옆(±90°) 한 발씩.</summary>
public sealed record DashTailParams
{
    public required DefRef<ProjectileDef> Projectile { get; init; }
    public float Every { get; init; } = 48f;
    public float Speed { get; init; }
    public float? Damage { get; init; }
    /// <summary>0 = 정의 사거리.</summary>
    public float Range { get; init; }
}

/// <summary>튀는 독물 <c>{ "projectile", "count", "speed", "damage", "range" }</c> — 독늪을 디딘 걸음마다 발 양옆으로 나눠 튄다.</summary>
public sealed record DashSplashParams
{
    public required DefRef<ProjectileDef> Projectile { get; init; }
    public int Count { get; init; } = 8;
    public float Speed { get; init; }
    public float? Damage { get; init; }
    /// <summary>[최소, 최대] 날아가는 거리(px).</summary>
    public float[] Range { get; init; } = [60f, 185f];
}

/// <summary>배로 덮친 자리에서 밀려 나오는 독물 <c>{ "radius", "damage", "knockback" }</c> — 몸에 깔리지 않았어도 번지는 독물에 따라잡히면 한 번 다친다(2026-12-25 사용자 "배치기할 때 독 퍼짐을 좀 더 넓혀줘").</summary>
public sealed record DashSpillParams
{
    /// <summary><see cref="Art.RotAcidMotion.SpillTime"/> 뒤에 닿는 가장 먼 반경(px).</summary>
    public required float Radius { get; init; }
    public required float Damage { get; init; }
    public float Knockback { get; init; }
}

/// <summary>끝 내려찍기 <c>{ "radius", "damage", "effect", "telegraph" }</c> — 마지막 돌진의 줄 예고가 시작될 때 끝 자리에 원 예고 + 폭발.</summary>
public sealed record DashEndSlamParams
{
    public float Radius { get; init; } = 70f;
    public float? Damage { get; init; }
    /// <summary>터질 때 그림.</summary>
    public EffectRef? Effect { get; init; }
    /// <summary>원 예고 그림(없으면 그리기 기본 붉은 원).</summary>
    public DefRef<EffectDef>? Telegraph { get; init; }
}

public sealed record DashParams
{
    public float Speed { get; init; } = 300f;
    public float Overrun { get; init; }
    public float TurnDegrees { get; init; }
    public float Time { get; init; } = 0.8f;
    public float Recovery { get; init; }
    public float? Damage { get; init; }
    public TelegraphDef? Telegraph { get; init; }
    /// <summary>돌진 수(v0.9.4).</summary>
    public int Chain { get; init; } = 1;
    /// <summary>둘째부터 돌진 앞에 서서 줄 예고하는 시간(초).</summary>
    public float ChainPause { get; init; } = 0.45f;
    /// <summary>둘째부터 그때 주인공 쪽으로 다시 노림.</summary>
    public bool Reaim { get; init; } = true;
    public bool StopChainOnBlock { get; init; }
    /// <summary>지나간 자리에 남기는 장판. 미리 깔린 늪(<see cref="Swamp"/>) 위에서는 새로 만들지 않는다.</summary>
    public GroundHazardParams? Trail { get; init; }
    /// <summary>예고하는 동안 돌진길 바닥에서 차오르는 긴 장판. 다 차오르기 전에는 피해가 없다.</summary>
    public GroundHazardParams? Swamp { get; init; }
    /// <summary>독늪을 첨벙일 때 튀는, 맞으면 다치는 독물(<see cref="Swamp"/>과 함께).</summary>
    public DashSplashParams? Splash { get; init; }
    public DashTailParams? Tail { get; init; }
    public DashEndSlamParams? EndSlam { get; init; }
    /// <summary>마지막 돌진의 끝에서 뛰어올라 배로 덮친다. 막히면 뛰지 못하고 그 자리에 엎어진다.</summary>
    public MeleeSlamParams? FollowUp { get; init; }
    /// <summary>발을 박고 웅크렸다가(<see cref="FollowUpBrace"/>) 뛰어올라 떨어지기까지(초)와 그동안 배의 한가운데가 나아가는 거리(px). 달리기는 표적의 이만큼 앞에서 끝난다.</summary>
    public float FollowUpTime { get; init; } = .7f;
    public float FollowUpBrace { get; init; }
    public float Leap { get; init; }
    /// <summary>배로 덮친 둘레로 번지는 독물.</summary>
    public DashSpillParams? Spill { get; init; }
}

/// <summary>
/// 보스 돌진(여러 틱 동작 — <c>actions</c> 의 마지막 하나, 다른 여러 틱 동작과 같이 못 둠, 6.20 ⑦): 지나간 길에 닿으면 돌진마다 한 번 피해(<see cref="DashBody"/>),
/// 예고 거리까지 또는 막힐 때까지 달린다. 벽에 막히면 <c>stop_chain_on_block</c>이 켜진 경우 남은 돌진도 취소한다.
/// <c>chain</c> 이면 사이에 <c>chain_pause</c> 동안 서서 줄 예고(<c>reaim</c> 이면 그때 주인공 쪽),
/// <c>swamp</c> 면 예고와 함께 길 전체에서 독늪이 차오르고 그 위를 달린다, <c>splash</c> 면 늪을 디딜 때마다 맞으면 다치는 독물이 튄다, <c>tail</c> 이면 양옆 꼬리 탄, <c>end_slam</c> 이면 마지막 돌진의 줄 예고가 시작되는 틱에 끝 자리(<c>PlacementResolver.Throw</c>)에 원 예고 + 폭발.
/// 예고 방향으로 출발한다. <c>TurnDegrees</c> 이내에서 점차 선회한다. 끝 내려찍기는 예약한 지점을 유지한다.
/// 상태: <c>Count</c> = 몇 번째, <c>Sub</c> = 0 줄 예고 / 1 달림 / 2 회복 / 3 후속타 준비, <c>T</c>, <c>Point</c> = 지난 꼬리 자리, <c>From</c> = 지난 틱 자리, <c>Hit</c>.
/// </summary>
public sealed class Dash(DashParams p) : IEnemyAction, IDamageInfo
{
    public const byte WindingUp = 3;
    private readonly GroundHazard? _trail = p.Trail is { } trail ? new GroundHazard(trail) : null;
    private const float ShortestRun = 48f;
    /// <summary>돌진 한 걸음(px). 그림의 착지와 첨벙이는 신호가 같은 박자를 쓴다.</summary>
    public const float Stride = 84f;
    /// <summary>끝 내려찍기 예고가 돌진 끝보다 더 남는 시간(초, 6.20 ⑦).</summary>
    public const float SlamAfter = 0.15f;

    public DashParams Params => p;
    public float? BaseDamage => p.Damage;
    public float? AreaRadius => null;
    public bool MultiTick => true;
    public bool OwnsState => true;
    /// <summary>목표 뒤까지 달릴 길이(px). 고정 지점에 내려찍는 동작은 원래 거리를 쓴다.</summary>
    public float LengthFor(float distance) => LengthFor(distance, p.Chain <= 1);
    private float LengthFor(float distance, bool last) => last && p.FollowUp is not null ? MathF.Max(ShortestRun, distance - p.Leap)
        : DashBody.Length(p.Speed * p.Time, distance, p.EndSlam is null ? p.Overrun : 0f);

    /// <summary>배로 덮칠 자리.</summary>
    public Vector2 LandingPoint(in EnemyCtx ctx, in ActionState action)
    {
        var self = ctx.Self;
        float left = LeapSpeed(self, action) * MathF.Max(0f, p.FollowUpTime - MathF.Max(action.T, p.FollowUpBrace));
        return Art.MordenBody.Landing(Reach(ctx, self.Pos, action.Dir, left), self.Def.Scale, action.Dir, drawn: false);
    }

    // 배의 한가운데는 발보다 앞에 떨어진다. 뛰는 동안 DashLength 는 뛰는 거리다.
    private float LeapSpeed(Enemy self, in ActionState action) =>
        MathF.Max(0f, action.DashLength - Vector2.Dot(Art.MordenBody.Landing(Vector2.Zero, self.Def.Scale, action.Dir, drawn: false), action.Dir)) / (p.FollowUpTime - p.FollowUpBrace);

    public void Begin(in EnemyCtx ctx, ref ActionState action)
    {
        action.Count = 0;
        action.Sub = 1;
        action.T = 0f;
        action.Dir = MathX.NormalizeOr(action.Dir, ctx.DirToHero);
        action.Point = ctx.Self.Pos;
        StartRun(ctx, ref action);
    }

    private void StartRun(in EnemyCtx ctx, ref ActionState action)
    {
        DashBody.Start(ctx, ref action, p.EndSlam is null ? p.TurnDegrees : 0f);
        if (ctx.Self.Def.Id is "rotfeast" or "skeleton_king")
            ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, ctx.Self.Def.Id == "rotfeast" ? CueKind.MordenCharge : CueKind.ArkenLaunch, ctx.Self.Pos, ctx.Self.Def, ctx.Self.Id));
    }

    public ActionStatus Tick(in EnemyCtx ctx, ref ActionState action)
    {
        var self = ctx.Self;
        action.T += ctx.Dt;
        if (action.Sub == WindingUp)
        {
            if (action.T + 1e-4f < p.FollowUpTime)
            {
                self.Intent = action.T + 1e-4f < p.FollowUpBrace ? MoveIntent.Hold : MoveIntent.Straight(action.Dir, LeapSpeed(self, action) / MathF.Max(1f, self.MoveSpeed));
                return ActionStatus.Running;
            }
            self.Intent = MoveIntent.Hold;
            self.Vel = Vector2.Zero;
            bool struck = Flop(ctx, ref action);
            var status = Recover(self, ref action);
            action.Hit = struck;
            return status;
        }
        if (action.Sub == 2)
        {
            self.Intent = MoveIntent.Hold;
            if (!action.Hit) Spill(ctx, ref action);
            return action.T >= p.Recovery ? ActionStatus.Done : ActionStatus.Running;
        }
        if (action.Sub == 0)
        {
            self.Intent = MoveIntent.Hold;
            if (action.T + 1e-4f < p.ChainPause) return ActionStatus.Running;
            action.Sub = 1;
            action.T = 0f;
            action.Point = self.Pos;
            StartRun(ctx, ref action);
            return ActionStatus.Running;
        }

        var running = DashBody.Step(ctx, ref action, ctx.FinalDamage(p.Damage), p.Speed, p.TurnDegrees / (.5f * p.Time), out _);
        Tail(ctx, ref action);
        bool leaping = !running && p.FollowUp is not null && action.Count + 1 >= Math.Max(1, p.Chain) && self.MoveBlockedTime <= 0f;
        if (p.Swamp is not null && !leaping) Splash(ctx, action, running);
        if (running) return ActionStatus.Running;
        // 재조준이나 행동 종료로 방향이 덮이기 전에 직전 걸음을 연출용으로 남긴다.
        if (self.Def.Id == "skeleton_king")
            self.Beat = new(BodyCue.Brake, ctx.Tick, action.Dir, Math.Max(0, action.T - ctx.Dt));
        if (p.StopChainOnBlock && self.MoveBlockedTime > 0f) return Recover(self, ref action);

        if (action.Count + 1 >= Math.Max(1, p.Chain))
        {
            if (!leaping) return Recover(self, ref action);
            // 달리던 쪽으로 그대로 뛴다. 뛴 뒤에는 표적을 따라가지 않는다. 코앞에서 시작한 짧은 돌진은 표적을 뛰어넘지 않게 덜 뛴다.
            action.DashLength = action.DashLength > ShortestRun ? p.Leap : Math.Clamp(Vector2.Dot(ctx.HeroPos - self.Pos, action.Dir), 1f, MathF.Max(1f, p.Leap));
            action.Sub = WindingUp;
            action.T = 0f;
            self.Intent = p.FollowUpBrace > 0f ? MoveIntent.Hold : MoveIntent.Straight(action.Dir, LeapSpeed(self, action) / MathF.Max(1f, self.MoveSpeed));
            ctx.PlayClip(ClipKind.Attack, pattern: self.Def.Id == "rotfeast" ? "belly_flop" : null);
            var fall = LandingPoint(ctx, action);
            ctx.World.Spawner.SpawnTelegraph(new TelegraphSpawn(null, TelegraphShape.Circle, fall, fall,
                p.FollowUp!.Radius ?? 0f, p.FollowUpTime, Faction.Enemy, self.Id));
            return ActionStatus.Running;
        }
        // 다음 돌진: 서서 줄 예고(그때 주인공 쪽), 마지막이면 끝 자리 원 예고도
        action.Count++;
        action.Sub = 0;
        action.T = 0f;
        if (p.Reaim) action.Dir = ctx.DirToHero;
        action.DashLength = LengthFor(ctx.DistToHero, action.Count + 1 >= p.Chain);
        self.Intent = MoveIntent.Hold;
        self.Anim.Play(ClipKind.Idle, loop: true);
        LineTelegraph(ctx, self.Pos, action.Dir, action.DashLength, p.ChainPause);
        Flood(ctx, action.Dir, action.DashLength, p.ChainPause);
        if (action.Count == p.Chain - 1) SpawnEndSlam(ctx, self.Pos, action.Dir, p.ChainPause);
        return ActionStatus.Running;
    }

    /// <summary>배로 바닥을 덮친다. 몸에 깔렸으면 참.</summary>
    private bool Flop(in EnemyCtx ctx, ref ActionState action)
    {
        var self = ctx.Self;
        var w = ctx.World;
        var s = p.FollowUp!;
        EnemyFx.Effect(w, s.Impact, Art.MordenBody.Landing(self.Pos, self.Def.Scale, action.Dir, drawn: true), p.Spill?.Radius ?? s.Radius ?? 0f, action.Dir);
        if (s.Shake is { } shake) w.Presentation.Shake(new ShakeEvent(w.Tick, shake.Px, shake.Duration));
        if (p.Swamp is not null) Splash(ctx, action, running: false);
        action.Point = Art.MordenBody.Landing(self.Pos, self.Def.Scale, action.Dir, drawn: false);
        if (!Covers(ctx, action.Point, s.Radius ?? 0f)) return false;
        FistBlow.Hurt(ctx, ctx.FinalDamage(s.Damage), ctx.DirToHero, s.Knockback);
        return true;
    }

    /// <summary>덮친 자리에서 독물이 번진다. 보이는 만큼만 닿고 한 번만 다친다.</summary>
    private void Spill(in EnemyCtx ctx, ref ActionState action)
    {
        if (p.Spill is not { } s || action.T > Art.RotAcidMotion.SpillTime || !Covers(ctx, action.Point, s.Radius * Art.RotAcidMotion.Spilled(action.T))) return;
        action.Hit = true;
        FistBlow.Hurt(ctx, ctx.FinalDamage(s.Damage), MathX.NormalizeOr(ctx.HeroPos - action.Point, ctx.DirToHero), s.Knockback);
    }

    private static bool Covers(in EnemyCtx ctx, Vector2 center, float radius) =>
        Art.MordenBody.Within(center, radius, ctx.HeroPos, ctx.Decoy is { } decoy ? decoy.Radius * .5f : ctx.World.Hero.Radius) && ctx.World.Nav.ProjectileLineClear(ctx.Self.Pos, ctx.HeroPos);

    private ActionStatus Recover(Enemy self, ref ActionState action)
    {
        if (p.Recovery <= 0f) return ActionStatus.Done;
        self.Intent = MoveIntent.Hold;
        self.Anim.Play(ClipKind.Idle, loop: true);
        action.Sub = 2;
        action.T = 0f;
        action.Hit = true;   // 엎어지기만 했으면 번질 독물이 없다
        return ActionStatus.Running;
    }

    /// <summary>돌진 길 줄 예고(폭 = 몸 지름 — 예고 <c>Size</c> 는 반폭).</summary>
    private void LineTelegraph(in EnemyCtx ctx, Vector2 from, Vector2 dir, float length, float time)
    {
        var self = ctx.Self;
        var effect = p.Telegraph is { } t ? new EffectRef { Effect = t.Effect } : null;
        ctx.World.Spawner.SpawnTelegraph(new TelegraphSpawn(effect, TelegraphShape.Line, from, from + dir * length, self.Radius, time, Faction.Enemy, self.Id));
    }

    /// <summary>
    /// 끝 내려찍기(6.20 ⑦): 끝 자리 = <c>PlacementResolver.Throw(nav, from, dir, speed × time, 몸 반경)</c> 에 원 예고 + <c>BlastSpec</c>.
    /// 예고 시간 = 남은 줄 예고 + 돌진 시간 + 0.15 — 보스가 막혀 먼저 멈춰도 원 자리에서 터진다.
    /// </summary>
    public void SpawnEndSlam(in EnemyCtx ctx, Vector2 from, Vector2 dir, float lineLeft)
    {
        if (p.EndSlam is not { } s) return;
        var self = ctx.Self;
        var w = ctx.World;
        var at = EndPoint(ctx, from, dir);
        var effect = s.Telegraph is { IsBound: true } t ? new EffectRef { Effect = t } : null;
        w.Spawner.SpawnTelegraph(new TelegraphSpawn(effect, TelegraphShape.Circle, at, at, s.Radius, lineLeft + p.Time + SlamAfter, Faction.Enemy, self.Id,
                                                    new BlastSpec(s.Radius, ctx.FinalDamage(s.Damage), s.Effect)));
    }

    internal Vector2 EndPoint(in EnemyCtx ctx, Vector2 from, Vector2 dir, float elapsed = 0f)
    {
        // 첫 예고를 만드는 동안에는 아직 Self.Action에 이번 동작을 넣기 전이다.
        float total = p.EndSlam is null ? ctx.Self.Action.DashLength : p.Speed * p.Time;
        return Reach(ctx, from, dir, Math.Max(0, total - elapsed * p.Speed));
    }

    internal static Vector2 Reach(in EnemyCtx ctx, Vector2 from, Vector2 dir, float length) =>
        ctx.World.Nav is { } nav ? PlacementResolver.Throw(nav, from, dir, length, ctx.Self.Radius) : from + dir * length;

    /// <summary>
    /// 돌진길 바닥에서 독늪이 솟는다(2026-12-23 사용자 "바닥에서 독늪이 올라오면서", "첨벙첨벙 돌진하는"). 달리기 시작할 때 다 차고 그 뒤부터 피해를 준다.
    /// 겹친 원 대신 긴 장판 하나라 어디에 서 있어도 피해가 한 번씩이다. 앞서 깔린 늪은 새 길로 빠져나가 겹치지 않는다.
    /// </summary>
    public void Flood(in EnemyCtx ctx, Vector2 dir, float length, float rise)
    {
        if (p.Swamp is not { } s) return;
        var self = ctx.Self;
        // 배로 덮칠 자리까지 잠긴다.
        if (p.FollowUp is not null && self.Action.Active && self.Action.Count + 1 >= p.Chain) length += p.Leap;
        var span = Reach(ctx, self.Pos, dir, length) - self.Pos;
        if (span.LengthSquared() < s.Radius * s.Radius) return;
        foreach (var pool in ctx.World.Hazards.Items)
            if (!pool.Removed && pool.Owner == self.Id && pool.CapGroup == s.CapGroup) pool.TimeLeft = MathF.Min(pool.TimeLeft, rise);
        ctx.World.Spawner.SpawnHazard(new HazardSpawn(s.Effect, self.Pos, s.Radius, s.Duration, s.Tick, ctx.FinalDamage(s.Damage),
                                                      Faction.Enemy, self.Id, CapGroup: s.CapGroup, Cap: s.Cap, Span: span, Rise: rise));
        ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.SwampRise, self.Pos + span * .5f, self.Def, self.Id));
    }

    /// <summary>차오르는 도중에 돌진이 취소되면 늪도 피해 없이 도로 빠진다.</summary>
    public void Drain(in EnemyCtx ctx)
    {
        if (p.Swamp is null) return;
        foreach (var pool in ctx.World.Hazards.Items)
            if (!pool.Removed && pool.Owner == ctx.Self.Id && pool.Age < pool.Rise)
            {
                pool.TimeLeft = MathF.Min(pool.TimeLeft, .4f);
                pool.TickDamage = 0f;
            }
    }

    // 착지한 발이 독늪 안이면 첨벙인다. 두 발은 몸 중심에서 좌우로 조금 벌어진다.
    private static int Steps(float distance) => (int)MathF.Floor(distance / Stride + .75f);

    private void Splash(in EnemyCtx ctx, in ActionState action, bool running)
    {
        int step = Steps(p.Speed * action.T);
        if (running && step == Steps(p.Speed * (action.T - ctx.Dt))) return;   // 멈춰 고꾸라질 때는 박자와 상관없이 한 번
        var self = ctx.Self;
        var foot = self.Pos + new Vector2(-action.Dir.Y, action.Dir.X) * ((step & 1) == 0 ? 7f : -7f);
        foreach (var pool in ctx.World.Hazards.Items)
        {
            if (pool.Removed || pool.Effect?.Id != Art.RotAcidMotion.PoolId || Vector2.Distance(foot, pool.Nearest(foot)) > pool.Radius) continue;
            ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.SwampStep, foot, self.Def, self.Id));
            if (p.Splash is { Projectile.IsBound: true } spray) Spatter(ctx, action, spray, foot, running);
            return;
        }
    }

    /// <summary>
    /// 첨벙인 발에서 독물 덩어리가 양옆으로 갈라져 튄다(2026-12-23 사용자 "튀는 걸 맞아서 데미지 입게", "튀는 건 탄막 하지 말자"). 달리는 쪽으로 조금 쏠리고, 멈춰 고꾸라질 때는 앞까지 넓게 퍼진다.
    /// 주인공을 노리지 않는다. 방향과 거리는 걸음마다 다르지만 같은 판이면 늘 같다.
    /// </summary>
    private static void Spatter(in EnemyCtx ctx, in ActionState action, DashSplashParams spray, Vector2 foot, bool running)
    {
        var side = new Vector2(-action.Dir.Y, action.Dir.X);
        var damage = ctx.FinalDamage(spray.Damage);
        var arc = running ? 80f : 140f;
        var perSide = (spray.Count + 1) / 2;
        for (var i = 0; i < spray.Count; i++)
        {
            float u = StableHash.ToUnit(StableHash.Of(ctx.Self.Id.Key, (uint)ctx.Tick, (uint)i)), v = StableHash.ToUnit(StableHash.Of(ctx.Self.Id.Key, (uint)ctx.Tick, (uint)i, 1u));
            var turn = (20f + arc * ((i / 2 + u) / perSide - .5f)) * MathX.DegToRad;
            var dir = side * ((i & 1) == 0 ? MathF.Cos(turn) : -MathF.Cos(turn)) + action.Dir * MathF.Sin(turn);
            EnemyShots.FireClear(ctx, spray.Projectile.Def, foot, dir, damage, action.SightGated, spray.Speed, float.Lerp(spray.Range[0], spray.Range[1], v));
        }
    }

    /// <summary>이동 거리마다 장판을 남기거나 양옆으로 꼬리 탄을 쏜다.</summary>
    private void Tail(in EnemyCtx ctx, ref ActionState action)
    {
        var self = ctx.Self;
        if (_trail is { } trail)
        {
            float radius = trail.Params.Radius;
            if (Vector2.DistanceSquared(self.Pos, action.Point) < 4f * radius * radius) return;
            action.Point = self.Pos;
            // 돌아오는 길이 겹칠 때 아직 남은 독늪에 같은 피해를 또 쌓지 않는다.
            foreach (var pool in ctx.World.Hazards.Items)
                if (!pool.Removed && pool.Owner == self.Id && pool.CapGroup == trail.Params.CapGroup &&
                    pool.TimeLeft > trail.Params.Tick && Vector2.DistanceSquared(self.Pos, pool.Nearest(self.Pos)) < 2.25f * radius * radius)
                    return;
            trail.Begin(ctx, ref action);
            return;
        }
        if (p.Tail is not { } t || !t.Projectile.IsBound) return;
        if (Vector2.DistanceSquared(self.Pos, action.Point) < t.Every * t.Every) return;
        action.Point = self.Pos;
        var def = t.Projectile.Def;
        var side = new Vector2(-action.Dir.Y, action.Dir.X);
        var damage = ctx.FinalDamage(t.Damage);
        var a = EnemyShots.FireClear(ctx, def, self.Pos, side, damage, action.SightGated, t.Speed, t.Range);
        var b = EnemyShots.FireClear(ctx, def, self.Pos, -side, damage, action.SightGated, t.Speed, t.Range);
        if (a || b) EnemyShots.Cue(ctx, def);
    }

}
