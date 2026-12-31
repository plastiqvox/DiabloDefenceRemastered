using DiabloDefenceRemastered.Core.Art;

namespace DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

/// <summary>
/// 훅 어댑터 (설계서 6.6): <c>behaviors</c> 원소에 <c>trigger</c> 가 있으면 그 동작을 감싼다.
/// <c>on_death</c> → <see cref="IDeathHookPart"/>, <c>on_spawn</c> → <see cref="ISpawnHookPart"/>, <c>cooldown</c> → 클립 없는 <see cref="IAbilityPart"/>(그 틱에 끝나는 즉시 동작 — 독점 행동을 남기지 않음, v0.5.3).
/// </summary>
public abstract class TriggeredAction(IEnemyAction action) : IEnemyBehavior
{
    public const string TriggerOnDeath = "on_death", TriggerOnSpawn = "on_spawn", TriggerCooldown = "cooldown";
    public static IReadOnlyList<string> Triggers { get; } = [TriggerOnDeath, TriggerOnSpawn, TriggerCooldown];

    public IEnemyAction Action => action;

    public static TriggeredAction Create(string trigger, IEnemyAction action) => trigger switch
    {
        TriggerOnDeath => new DeathTrigger(action),
        TriggerOnSpawn => new SpawnTrigger(action),
        TriggerCooldown => new CooldownTrigger(action),
        _ => throw new InvalidOperationException($"모르는 trigger '{trigger}'(on_death·on_spawn·cooldown)"),
    };

    protected void Run(in EnemyCtx ctx)
    {
        var state = ActionState.None;
        action.Begin(ctx, ref state);
    }

    private sealed class DeathTrigger(IEnemyAction a) : TriggeredAction(a), IDeathHookPart
    {
        public void OnDeath(in EnemyCtx ctx) => Run(ctx);
    }

    private sealed class SpawnTrigger(IEnemyAction a) : TriggeredAction(a), ISpawnHookPart
    {
        public void OnSpawn(in EnemyCtx ctx, in SpawnContext spawn) => Run(ctx);
    }

    private sealed class CooldownTrigger(IEnemyAction a) : TriggeredAction(a), IAbilityPart
    {
        private readonly float _cooldown = (a as ITriggerCooldown)?.Cooldown ?? 0f;

        public bool TryBegin(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action)
        {
            if (slot.Cooldown > 0f || _cooldown <= 0f) return false;
            slot.Cooldown = ctx.Cooldown(_cooldown);
            Run(ctx);
            return false;   // 즉시 끝남 — 같은 틱의 다음 능력·이동 의도가 그대로 돈다
        }

        public ActionStatus Tick(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action) => ActionStatus.Done;
    }
}

/// <summary>
/// 패턴 데코레이터 (설계서 6.6·6.20 ②): 조건(<c>range_band</c>·<c>cooldown</c>·<c>hp_once</c>·<c>clear_sight</c>) → 클립 → 예고가 있으면 예고 시간 동안 클립을 이벤트 프레임 앞에서 멈춤
/// → 이벤트 프레임에서 <c>ActionState.BeginTick</c>·<c>Dir</c>(그 틱 주인공 쪽 — 돌진 패턴은 줄 예고를 그린 방향 그대로)를 쓰고 <c>actions</c> 를 순서대로 Begin
/// (<c>ActionState.SightGated</c>면 그 프레임에 다시 보고 거짓이면 하나도 안 함) → 여러 틱 동작이 있으면 모두 Done 까지 함께 Tick(<c>barrage</c> 는 몇 개든, <c>dash</c>·<c>teleport</c> 는 마지막 하나) → 클립 끝.
/// 이벤트 프레임 = 패턴 <c>event_frame</c> → 그림 묶음 클립 값 → 없으면 클립 끝.
/// 시뮬레이션의 원·줄 예고와 별개로 화면의 보스 탄막·돌진은 현재 동작에서 방향과 폭을 구한다.
/// </summary>
public sealed class PatternAbility : IAbilityPart
{
    /// <summary>줄 예고 기본 길이(px).</summary>
    public const float DefaultLineLength = 160f;

    private readonly IEnemyAction[] _actions;
    private readonly int[] _multi;
    private readonly bool _owns;
    private readonly bool _committedShots;
    private readonly bool _shoots;

    public PatternAbility(PatternDef def)
    {
        Def = def;
        _actions = new IEnemyAction[def.Actions.Count];
        var multi = new List<int>();
        for (var i = 0; i < _actions.Length; i++)
        {
            _actions[i] = def.Actions[i].Instance as IEnemyAction
                ?? throw new InvalidOperationException($"패턴 '{def.Id}' 의 동작 '{def.Actions[i].Type}' 이 EnemyAction 이 아니다");
            if (_actions[i].MultiTick) multi.Add(i);
        }
        _multi = [.. multi];
        _committedShots = Def.Telegraph is { Time: > 0f } && _actions.Length > 0 &&
            _actions[0] is Barrage or Vomit && _actions.All(a => a is Barrage { Params.CommitOnWarning: true } or Vomit or Linger or CinderSnipe or TelegraphedBlast { Params.Points.Line: > 0 });
        _owns = _actions.Length > 0 && _actions[^1].OwnsState;
        _shoots = _actions.Any(a => a is Barrage or Vomit or RetreatShot);
    }

    public PatternDef Def { get; }
    public IReadOnlyList<IEnemyAction> Actions => _actions;
    public ClipKind Clip => Def.Clip ?? ClipKind.Attack;
    /// <summary>조건 키(<c>cooldown</c>·<c>hp_once</c>·<c>range_band</c>·<c>clear_sight</c>)가 하나도 없음 — 순서(<c>sequence</c>)에만 둘 수 있다(6.20 ③).</summary>
    public static bool Unconditioned(PatternDef def) => def.Cooldown is null && def.HpOnce is null && def.RangeBand is null && !def.ClearSight;

    /// <summary>겨누는 공격(<c>clear_sight</c>)이 지금 통하는지. 보스는 방 어디에 있는 주인공이든 노리지만, 곧게 쏘는 공격은 벽 너머나 화면 밖에서 시작하지 않는다.</summary>
    internal bool Sighted(in EnemyCtx ctx) => _shoots ? ctx.ShotOpen : ctx.SeenClearly;

    internal bool CanBegin(in EnemyCtx ctx, in PartSlot slot)
    {
        var self = ctx.Self;
        if (Def.HpOnce is { } once)
        {
            if (slot.Fired || self.MaxHp <= 0f || self.Hp / self.MaxHp > once) return false;
        }
        else if (slot.Cooldown > 0f) return false;
        if (Def.RangeBand is { Length: > 0 } band)
        {
            var d = ctx.DistToHero;
            if (d < band[0] || (band.Length > 1 && d > band[1])) return false;
            if (_actions is [MeleeSlam { Params.Radius: null }] && !ctx.World.Nav.ProjectileLineClear(self.Pos, ctx.HeroPos))
                return false;
            if (_actions is [FistBlow fist] && (d > fist.StartRange(ctx) || !ctx.World.Nav.ProjectileLineClear(self.Pos, ctx.HeroPos)))
                return false;
        }
        return !Def.ClearSight || Sighted(ctx);
    }

    public bool TryBegin(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action)
    {
        if (!CanBegin(ctx, slot)) return false;
        var self = ctx.Self;
        self.Tactics?.Remember(Def.Id, ctx.Tick);
        if (Def.HpOnce is not null) slot.Fired = true;
        if (Def.Cooldown is { } cd) slot.Cooldown = ctx.Cooldown(cd);
        action.Stage = 0;
        action.T = 0f;
        action.ActionIndex = -1;
        action.Dir = ctx.DirToHero;
        // 몸통 돌진은 횟수와 관계없이 시야 안에서 예고한 방향으로 출발한다.
        var committed = Def.Telegraph is { Shape: TelegraphShape.Line, Time: > 0f } &&
                        _actions is [Dash { Params: { Tail: null, EndSlam: null } }];
        if (_committedShots)
        {
            AimShot(ctx, ref action);
            committed = true;
        }
        action.SightGated = Def.ClearSight && !committed;
        action.BeginTick = ctx.Tick;
        // 지팡이 연타는 휘두를 때마다 소리를 따로 낸다.
        ctx.PlayClip(Clip, Def.Cooldown is { } c ? ctx.Cooldown(c) : 0f, Def.Id, deferAttackCue: _actions is [RoyalCombo or FistBlow or Pounce or Submerge or CinderDrop]);
        if (_actions is [.., Dash rush])
        {
            // 달려오던 관성으로 줄 예고의 출발점에서 미끄러지지 않게 한다.
            self.Vel = Vector2.Zero;
            action.DashLength = rush.LengthFor(ctx.DistToHero);
        }
        if (Def.Telegraph is { Time: > 0f } tel) Telegraph(ctx, tel, action);
        if (_actions is [.., Dash { Params.Swamp: not null } wade])
            wade.Flood(ctx, action.Dir, action.DashLength, MathF.Max(Def.Telegraph?.Time ?? 0f,
                ctx.EventTime(Clip, Def.EventFrame ?? 0) / MathF.Max(1e-3f, self.Anim.Rate)));
        if (_actions is [Submerge sink]) sink.Pool(ctx, Def.Telegraph?.Time ?? .5f);
        if (self.Def.Id == "skeleton_king" && self.PhaseIdx > 0 && !self.TendrilBroken && Def.Id is "lash" or "venom")
            ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.ArkenEye, self.Pos, self.Def, self.Id));
        if (_committedShots && Def.Id == "piercing_shot")
            ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.IsellaDraw, self.Pos, self.Def, self.Id));
        if (Def.Id is "judgment" or "last_judgment")
            ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.JudgmentDraw, self.Pos, self.Def, self.Id));
        // 끝 내려찍기(돌진 하나): 줄 예고가 시작되는 지금 끝 자리 원 예고(6.20 ⑦) — 남은 줄 = 예고와 이벤트 프레임 중 늦은 쪽
        if (_actions.Length > 0 && _actions[^1] is Dash { Params: { Chain: <= 1, EndSlam: not null } } dash)
        {
            var eventT = ctx.EventTime(Clip, Def.EventFrame ?? 0) / MathF.Max(1e-3f, self.Anim.Rate);
            dash.SpawnEndSlam(ctx, self.Pos, action.Dir, MathF.Max(Def.Telegraph?.Time ?? 0f, eventT));
        }
        return true;
    }

    private void Telegraph(in EnemyCtx ctx, TelegraphDef tel, in ActionState action)
    {
        var self = ctx.Self;
        var effect = new EffectRef { Effect = tel.Effect };
        if (tel.Shape == TelegraphShape.Line)
        {
            var length = tel.Length ?? (_actions.LastOrDefault() switch
            {
                Dash => action.DashLength, Tendril t => t.Reach, RoyalCombo => RoyalStaff.Reach(action.Dir), _ => DefaultLineLength,
            });
            ctx.World.Spawner.SpawnTelegraph(new TelegraphSpawn(effect, TelegraphShape.Line, self.Pos, self.Pos + action.Dir * length, self.Radius, tel.Time,
                                                                Faction.Enemy, self.Id));
            return;
        }
        var radius = 0f;
        foreach (var a in _actions)
            if (a is IDamageInfo { AreaRadius: { } r }) { radius = r; break; }
        if (radius <= 0f) radius = self.Radius * 2f;
        ctx.World.Spawner.SpawnTelegraph(new TelegraphSpawn(effect, TelegraphShape.Circle, self.Pos, self.Pos, radius, tel.Time, Faction.Enemy, self.Id));
    }

    private void AimShot(in EnemyCtx ctx, ref ActionState action)
    {
        action.Point = Def.Id switch
        {
            "piercing_shot" when _actions[0] is Barrage shot =>
                BossTactics.LanceTarget(ctx, shot.Params, Def.AimLockLead, ref action.From),
            _ => ctx.HeroPos,
        };
        action.Dir = MathX.NormalizeOr(action.Point - ctx.Self.Pos, ctx.DirToHero);
    }

    public ActionStatus Tick(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action)
    {
        var self = ctx.Self;
        // 연사 도중에도 첫 발과 같은 거리를 확보한다. 후퇴한 틱만큼 파도 시계를 늦춰 빠진 탄을 몰아 쏘지 않는다.
        if (_actions is [Barrage { Params: { KeepDistance: true } shot } fan] && Def.RangeBand is [var min, ..] &&
            action.Stage != 2 && !fan.Recovering(action, ctx.Tick))
        {
            if (action.Stage == RetreatShot.EscapeStage)
            {
                ctx.AdvanceClip();
                return RetreatShot.FireWhileMoving(ctx, ref action, shot.Projectile.Def, shot.Damage);
            }
            if (Vector2.DistanceSquared(self.Pos, ctx.World.Hero.Pos) < min * min)
            {
                action.Dir = ctx.DirToHero;
                if (action.Stage == 1) action.BeginTick++;
                else if (Def.Telegraph is { } warning)
                    action.T = MathF.Min(action.T, MathF.Max(0f, warning.Time - MathF.Max(.15f, Def.AimLockLead)));
                return RetreatShot.MakeSpace(ctx, ref action) == ActionStatus.Running
                    ? ActionStatus.Running : RetreatShot.BreakAway(ctx, ref action);
            }
            var release = MathF.Max(Def.Telegraph?.Time ?? 0f,
                ctx.EventTime(Clip, Def.EventFrame ?? 0) / MathF.Max(.001f, self.Anim.Rate));
            if (!fan.LockBeforeRelease || action.Point != default || action.T < release - Def.AimLockLead)
                action.Dir = ctx.DirToHero;
            action.Point = Vector2.Zero;
        }
        switch (action.Stage)
        {
            case 0:
            {
                var previous = action.T;
                action.T += ctx.Dt;   // 예고 시간(이벤트 뒤의 T 는 상태를 쓰는 여러 틱 동작 — dash·teleport — 의 것)
                if (_actions is [RoyalCombo] && Def.Telegraph is { } raise)
                    RoyalCombo.Lead(ctx, action.Dir, RoyalStaff.Clock(action, raise.Time, ctx.Dt), RoyalStaff.Clock(action, raise.Time));
                if (_actions is [FistBlow fist] && Def.Telegraph is { } lift) fist.Aim(ctx, ref action, previous - lift.Time, action.T - lift.Time);
                if (_actions is [Pounce]) Pounce.Aim(ctx, ref action);
                // 확정된 탄막은 고정 시점까지만 추적한다. 시야를 잃어도 마지막으로 보인 사선에 발사한다.
                if (_committedShots && Def.Telegraph is { } aim && action.T < aim.Time - Def.AimLockLead &&
                    (!Def.ClearSight || Sighted(ctx)) &&
                    (Def.Id != "piercing_shot" || ctx.World.Nav.ProjectileLineClear(self.Pos, ctx.HeroPos)))
                {
                    AimShot(ctx, ref action);
                }
                if (_committedShots && Def.Id == "piercing_shot" && Def.Telegraph is { } warningLine)
                {
                    float lockedAt = warningLine.Time - Def.AimLockLead;
                    if (previous < lockedAt && action.T >= lockedAt)
                        ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.IsellaLock, self.Pos, self.Def, self.Id));
                }
                var eventT = ctx.EventTime(Clip, Def.EventFrame ?? 0);
                var hasEvent = (Def.EventFrame ?? ctx.ClipInfo(Clip).EventFrame) > 0;
                // 예고 동안 이벤트 프레임 앞에서 멈춤
                if (Def.Telegraph is { Time: > 0f } tel && action.T < tel.Time && hasEvent)
                {
                    var before = MathF.Max(0f, eventT - 1e-4f);
                    if (self.Anim.Time + World.Dt * self.Anim.Rate >= before)
                    {
                        self.Anim.Time = MathF.Min(self.Anim.Time, before);
                        return ActionStatus.Running;
                    }
                }
                var step = ctx.AdvanceClip(Def.EventFrame ?? 0);
                var fire = hasEvent ? (step & AnimStep.EventFrame) != 0 : (step & AnimStep.Finished) != 0;
                if (fire)
                {
                    if (action.SightGated && !Sighted(ctx))
                    {
                        action.Stage = 2;
                    }
                    else
                    {
                        // 내려찍기·돌진·연격·촉수와 조준 고정 사격은 준비 동작에서 보인 방향을 유지한다.
                        action.BeginTick = ctx.Tick;
                        if (_actions.Length == 0 || _actions[^1] is not (Dash or RoyalCombo or FistBlow or Submerge or CinderDrop or CinderSnipe or Linger or Tendril or MeleeSlam { Params.Radius: not null }
                            or TelegraphedBlast { Params.Points.Line: > 0 } or Barrage { Params.LockAim: true } or Barrage { Params.CommitOnWarning: true } or Barrage { LockBeforeRelease: true }))
                            action.Dir = ctx.DirToHero;
                        if (self.Def.Id == "blackash" && Def.Id == "fire_rain")
                            ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.IsellaIncoming, ctx.HeroPos, self.Def, self.Id));
                        for (var i = 0; i < _actions.Length; i++)
                        {
                            action.ActionIndex = (sbyte)i;
                            _actions[i].Begin(ctx, ref action);
                        }
                        action.Stage = _multi.Length > 0 ? (byte)1 : (byte)2;
                    }
                }
                if (action.Stage != 1 && (step & AnimStep.Finished) != 0) return ActionStatus.Done;
                return ActionStatus.Running;
            }
            case 1:
            {
                // 반복 클립(돌진 몸통)은 동작이 돌린다
                if (self.Anim.Clip == Clip && !self.Anim.Done && !self.Anim.Loop) ctx.AdvanceClip(Def.EventFrame ?? 0);
                var running = false;
                foreach (var i in _multi)
                {
                    action.ActionIndex = (sbyte)i;
                    if (_actions[i].Tick(ctx, ref action) == ActionStatus.Running) running = true;
                }
                if (running) return ActionStatus.Running;
                action.Stage = 2;
                return self.Anim.Done || self.Anim.Loop || _owns ? ActionStatus.Done : ActionStatus.Running;
            }
            default:
            {
                // 쏠 순간에 가려 그만둔 이셀라는 시위를 풀고 활을 내린다. 그림만 이 시계를 본다(IsellaBody.Faltered).
                if (action.ActionIndex < 0 && self.Def.Id == "blackash") action.T += ctx.Dt;
                var step = ctx.AdvanceClip(Def.EventFrame ?? 0);
                return (step & AnimStep.Finished) != 0 || self.Anim.Done ? ActionStatus.Done : ActionStatus.Running;
            }
        }
    }

    public void Interrupt(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action, InterruptReason why)
    {
        // 체력 문턱 두 개를 연달아 넘을 때 첫 소환이 발동 전에 끊겼으면 다음 단계에서 다시 시도한다.
        if (why == InterruptReason.Phase && action.Stage == 0 && Def.HpOnce is not null) slot.Fired = false;
        if (_actions is [.., Dash rush]) rush.Drain(ctx);
        if (action.Stage != 1) return;
        foreach (var i in _multi) _actions[i].Interrupt(ctx, ref action);
    }
}

/// <summary>
/// 정해진 순서(v0.9.4, 6.20 ③ — 기획 9.5): 페이즈마다 하나, 순서가 있는 페이즈의 능력 목록 맨 뒤에 붙고 모든 페이즈의 시퀀서가 슬롯 하나를 나눠 쓴다
/// (순서 패턴은 능력 목록·슬롯에 들지 않는다). 슬롯 <c>Counter</c> = 다음 칸, <c>Cooldown</c> = 남은 쉼(쿨 배율 없음 — 정해진 박자).
/// <see cref="TryBegin"/>은 접근 거리와 사선을 확인하고, 걸어서 닿지 못하면 돌진으로 한 번 따라붙은 뒤(<c>pursuit</c>) 같은 칸을 다시 시도한다. 그래도 멀면 원거리 공격으로 바꾸거나 다음 칸으로 넘어간다.
/// 완료 시 <c>wait</c> 동안 대기하며 <c>rest</c>가 켜진 칸은 이동도 멈춘다.
/// </summary>
public sealed class PatternSequence(SequenceDef def, PatternAbility[] steps, PatternAbility? ranged = null, PatternAbility? pursuit = null) : IAbilityPart
{
    public const float ChaseLimit = 2.4f;
    private const float RangedDelay = .85f;
    public SequenceDef Def => def;
    public IReadOnlyList<PatternAbility> Steps => steps;
    // 공격 도중에 거리가 바뀌어도 예고·실행·중단은 시작할 때 고른 동작을 따른다.
    internal PatternAbility Current(in PartSlot slot) => slot.Stead switch
    {
        SequenceStead.Pursuit when pursuit is not null => pursuit,
        SequenceStead.Ranged when ranged is not null => ranged,
        _ => steps[Index(slot)]
    };

    public bool TryBegin(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action)
    {
        if (slot.Cooldown > 0f || steps.Length == 0) return false;
        var k = Index(slot);
        var approach = def.Steps[k].Approach;
        if (approach > 0f && steps[k].Actions is [RoyalCombo staff]) approach = staff.StartRange(approach, ctx.DirToHero);
        var inner = new PartSlot();
        var tactics = ctx.Self.Tactics;
        var blocked = tactics is not null && steps[k].Actions is [.., Dash dash] && BossTactics.Blocked(ctx, dash);
        if (blocked || approach > 0f && (ctx.DistToHero > approach || !ctx.World.Nav.ProjectileLineClear(ctx.Self.Pos, ctx.HeroPos)))
        {
            slot.Timer += ctx.Dt;
            // 회복·시전 중이거나 호위가 붙었으면 추격을 일찍 접는다. 이미 시작한 예고·반격 시간은 줄이지 않는다.
            var delay = tactics switch
            {
                _ when k > 0 && steps[k - 1].Actions is [.., Dash] => RangedDelay,
                { Opening: true } or { Supported: true } => .35f,
                { Kiting: true } or { Wounded: true } => .55f,
                _ => RangedDelay,
            };
            // 걸어서 못 따라붙으면 몸부터 던진다. 칸마다 한 번이고, 그래도 닿지 않으면 원거리 공격으로 대신한다.
            if (approach > 0f && !slot.Pursued && pursuit is { Actions: [.., Dash lunge] } && slot.Timer >= delay * .5f && !BossTactics.Blocked(ctx, lunge))
            {
                slot.Pursued = true;
                slot.Stead = SequenceStead.Pursuit;
                return pursuit.TryBegin(ctx, ref inner, ref action);
            }
            if (ranged is not null && slot.Timer >= delay)
            {
                if (slot.LastRanged)
                {
                    slot.Timer = 0f;
                    Next(ref slot, k, ctx);
                    return false;
                }
                slot.Stead = SequenceStead.Ranged;
                return ranged.TryBegin(ctx, ref inner, ref action);
            }
            if (slot.Timer >= ChaseLimit)
            {
                Next(ref slot, k, ctx);
                slot.Timer = 0f;
            }
            return false;
        }
        slot.Timer = 0f;
        slot.Stead = SequenceStead.None;
        return steps[k].TryBegin(ctx, ref inner, ref action);
    }

    public ActionStatus Tick(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action)
    {
        var k = Index(slot);
        var inner = new PartSlot();
        var active = Current(slot);
        if (active.Tick(ctx, ref inner, ref action) == ActionStatus.Running) return ActionStatus.Running;
        var stead = slot.Stead;
        var completed = stead switch { SequenceStead.Pursuit => def.Pursuit!, SequenceStead.Ranged => def.Ranged!, _ => def.Steps[k] };
        slot.Stead = SequenceStead.None;
        slot.Timer = 0f;
        slot.Cooldown = completed.Wait;
        slot.Fired = completed.Rest;
        if (stead == SequenceStead.Pursuit)
        {
            // 붙었으면 미뤄 둔 칸을 바로 잇고, 피했으면 오래 쫓지 않는다.
            slot.Timer = RangedDelay - .15f;
            return ActionStatus.Done;
        }
        slot.LastRanged = stead == SequenceStead.Ranged;
        Next(ref slot, k, ctx);
        // 돌진 직후 비어 있는 사거리를 오래 쫓지 않는다. 근접권에 돌아오면 원래 연격을 쓴다.
        if (active.Actions is [.., Dash] && ranged is not null && def.Steps[slot.Counter] is { Approach: > 0f, PairNext: false })
            slot.Timer = RangedDelay - .15f;
        return ActionStatus.Done;
    }

    // 짝지은 두 공격만 바꾼다. 미뤄 둔 칸도 반드시 소진해 연계기와 반격 시간을 보존한다.
    private void Next(ref PartSlot slot, int k, in EnemyCtx ctx)
    {
        slot.Pursued = false;
        if (slot.Pair == PairOrder.SecondFirst)
        {
            slot.Counter = k - 1;
            slot.Pair = PairOrder.DeferredFirst;
            return;
        }
        var next = (k + (slot.Pair == PairOrder.DeferredFirst ? 2 : 1)) % steps.Length;
        slot.Pair = PairOrder.Normal;
        slot.Counter = next;
        if (!def.Steps[next].PairNext || next + 1 >= steps.Length) return;
        var first = def.Steps[next];
        var second = def.Steps[next + 1];
        if (second.Pattern == def.Steps[k].Pattern) return;
        var meleeFirst = ctx.DistToHero <= MathF.Max(first.Approach, second.Approach);
        // 돌진 직후의 연계는 보존한다. 그 외에는 호위가 길을 막을 때 탄막을 먼저 쓴다.
        if (steps[k].Actions is not [.., Dash] && ctx.Self.Tactics is { Supported: true, Wounded: false })
            meleeFirst = false;
        if (meleeFirst != (first.Approach > 0f))
        {
            slot.Counter++;
            slot.Pair = PairOrder.SecondFirst;
        }
    }

    public void Interrupt(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action, InterruptReason why)
    {
        if (steps.Length == 0) return;
        var inner = new PartSlot();
        Current(slot).Interrupt(ctx, ref inner, ref action, why);
        slot.Timer = 0f;
        slot.Stead = SequenceStead.None;
    }

    private int Index(in PartSlot slot) => steps.Length == 0 ? 0 : ((slot.Counter % steps.Length) + steps.Length) % steps.Length;
}

/// <summary>
/// 페이즈 전환 (설계서 6.6·6.20 ④): HP 비율이 다음 페이즈 <c>hp_below</c> 밑이면 지금 쓰는 목록 번호(<see cref="Enemy.PhaseIdx"/>)만 바꾸고
/// 전환 연출(무적·흔들림·발광·속도, <c>voice</c> 면 신호 <c>BossPhase</c>). 진행 중 행동은 끊는다. 페이즈가 있는 정의에만 저절로 붙는다(EnemyThink 3번).
/// 시퀀서 슬롯을 지우고 쉼 = 새 페이즈 <c>sequence.start</c>(처음부터), <c>clear_projectiles</c> 면 이 적이 쏜 적 투사체를 모두 지운다(지운 자리 앞 <c>clear_fx_max</c> 곳에 그 탄의 맞음 그림).
/// </summary>
public static class PhaseController
{
    public static void Step(in EnemyCtx ctx)
    {
        var self = ctx.Self;
        var phases = self.Def.Phases;
        if (phases.Count == 0 || self.MaxHp <= 0f) return;
        var w = ctx.World;
        while (self.PhaseIdx < phases.Count && self.Hp / self.MaxHp < phases[self.PhaseIdx].HpBelow)
        {
            var ph = phases[self.PhaseIdx];
            self.PhaseIdx++;
            if (self.Action.Active)
            {
                if (self.Kit.Part(self.PhaseIdx - 1, self.Action.PartIndex) is IAbilityPart running)
                    running.Interrupt(ctx, ref self.Parts[self.Action.PartIndex], ref self.Action, InterruptReason.Phase);
                self.Action = ActionState.None;
            }
            if (self.Kit.SequencerSlot >= 0)
                self.Parts[self.Kit.SequencerSlot] = new PartSlot { Cooldown = ph.Sequence?.Start ?? 0f };
            if (ph.ClearProjectiles)
            {
                ClearProjectiles(w, self);
                for (var i = 0; i < w.Telegraphs.Count; i++)
                {
                    var mark = w.Telegraphs[i];
                    if (!mark.Removed && mark.Faction == Faction.Enemy && mark.Owner == self.Id)
                        w.Telegraphs.RemoveAt(i);
                }
            }
            if (ph.ClearSummons) w.CollapseEnemies(self.Id);
            if (ph.Invulnerable > 0f) self.InvulnUntilTick = Math.Max(self.InvulnUntilTick, w.Tick + MathX.SecondsToTicks(ph.Invulnerable, World.Dt));
            if (ph.Shake is { } s) w.Presentation.Shake(new ShakeEvent(w.Tick, s.Px, s.Duration));
            if (ph.Glow is { } g) self.PhaseGlow = g;
            if (ph.Speed is { } sp) self.PhaseSpeed = sp;
            if (self.Def.Id == "blackash")
                w.Presentation.Cue(new CueEvent(w.Tick, CueKind.IsellaPhase, self.Pos, self.Def, self.Id));
            if (ph.Voice) w.Presentation.Cue(new CueEvent(w.Tick, CueKind.BossPhase, self.Pos, self.Def, self.Id));
        }
    }

    /// <summary>이 적이 쏜 적 투사체를 모두 지운다(<c>on_end</c> 장판 없이). 앞 <c>clear_fx_max</c> 곳에 맞음 그림.</summary>
    public static int ClearProjectiles(World w, Enemy self)
    {
        var max = w.Defs.Rules.Enemies?.Barrage.ClearFxMax ?? 24;
        var store = w.Projectiles;
        var n = 0;
        for (var i = 0; i < store.Count; i++)
        {
            var p = store[i];
            if (p.Removed || p.Faction != Faction.Enemy || p.Owner != self.Id) continue;
            if (n < max) EnemyFx.Effect(w, p.Def.HitEffect, p.Pos, 0f);
            store.RemoveAt(i);
            n++;
        }
        return n;
    }
}
