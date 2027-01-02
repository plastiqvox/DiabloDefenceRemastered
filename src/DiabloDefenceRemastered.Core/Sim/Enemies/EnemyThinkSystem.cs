using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

namespace DiabloDefenceRemastered.Core.Sim.Enemies;

/// <summary>
/// 5단계 <c>EnemyThink</c> (설계서 3.5·6.6 "매 틱 EnemyThink 순서"). 적 하나마다:
/// 1 생애 상태(입장·등장·분열 대기) → 2 지난 틱 HitLanded → 3 페이즈·광폭화·지속 효과 → 4 공포 → 5 진행 중 행동·호위·장판 이탈 → 6 능력 TryBegin(슬롯 순서)
/// → 7 이동 의도(지시 → 위치 잡기 → SeekHero, 줄 장판 우회) → 8 이동 속도·바라보는 방향·애니메이션·표시 상태.
/// 생긴 틱에는 행동하지 않는다(<c>SpawnTick &lt; Tick</c> 부터, 3.5). <c>--freeze-ai</c> 면 모두 멈춤.
/// v0.8 사냥 모드: 방이 정리 단계면 일반 적은 공포·위치 잡기(<c>kite</c>)를 끄고 주인공에게 간다(중간 보스·보스 본체는 해당 없음).
/// </summary>
public sealed class EnemyThinkSystem : ISimSystem
{
    /// <summary>입장이 끝났다고 보는 진입점까지 거리(px).</summary>
    public const float EntryReach = 8f;
    /// <summary>행진 목표 진입점에서 풀리는 거리(px, 6.6).</summary>
    public const float MarchRelease = 48f;
    /// <summary>호위가 대형 자리에 닿았다고 보는 거리(px) — 그 안이면 선다(wp4 단계 2).</summary>
    public const float FollowArrive = 12f;

    private readonly PackTactics _pack = new();

    public void Tick(World world)
    {
        var enemies = world.Enemies;
        var count = enemies.Count;
        var freeze = world.Options.FreezeAi;
        // 이번 틱에 기절이 풀리는 적도 공격 순서에 포함한다.
        for (var i = 0; i < count; i++)
        {
            var e = enemies[i];
            if (e.IsAlive && e.SpawnTick < world.Tick) TickStatus(e);
        }
        if (!freeze) _pack.Prepare(world);
        for (var i = 0; i < count; i++)
        {
            var e = enemies[i];
            if (!e.IsAlive || e.SpawnTick >= world.Tick) continue;
            // CC·중첩 시간(2026-11-15 — Weapons.Procs): 기절 중이면 생각·행동을 멈추고 제자리(진행 중 행동은 그대로 멈춰 있다가 이어짐)
            if (e.Stunned || freeze)
            {
                e.Intent = MoveIntent.Hold;
                if (e.InEgg)
                {
                    e.Egg = e.Egg.Delayed();
                    e.WakeTick++;
                }
                else if (e.Crawling)
                {
                    e.Crawl = e.Crawl.Delayed();
                    e.WakeTick++;
                }
                else if (e.FrozenTime > 0f && Gravedigger.Is(e)) Gravedigger.Freeze(e);
                else if (e.FrozenTime > 0f && Captain.Is(e)) Captain.Freeze(e);
                continue;
            }
            Think(world, e, _pack);
        }
    }

    /// <summary>둔화·기절·기절 면역·낙인·감전 창 시간 줄이기(적 단계 — 판 틱마다 한 번).</summary>
    internal static void TickStatus(Enemy e)
    {
        var dt = World.Dt;
        if (e.SlowTime > 0f && (e.SlowTime -= dt) <= 0f) e.SlowPct = 0f;
        if (e.StunTime > 0f) e.StunTime -= dt;
        if (e.StunImmuneTime > 0f) e.StunImmuneTime -= dt;
    }

    public static void Think(World world, Enemy e) => Think(world, e, null);

    private static void Think(World world, Enemy e, PackTactics? pack)
    {
        var ctx = new EnemyCtx(world, e);
        var kit = e.Kit;

        // 1 생애 상태
        switch (e.Life)
        {
            case LifeState.Entering:
            {
                var to = e.EntryTarget - e.Pos;
                if (to.LengthSquared() <= EntryReach * EntryReach)
                {
                    e.Life = LifeState.Active;
                    if (e.SpawnHooksPending) EnemyFactory.RunSpawnHooks(world, e, e.PendingSpawn);
                    break;
                }
                e.Intent = MoveIntent.Straight(Vector2.Normalize(to));
                Finish(ctx, moving: true);
                return;
            }
            case LifeState.Emerging when e.InEgg && world.Tick >= e.Egg.LandTick:
                // 떨어진 알은 맞는다. 바닥에 들러붙어 밀리지 않는다.
                e.Life = LifeState.Active;
                e.KnockbackResist = 1f;
                world.Presentation.Cue(new CueEvent(world.Tick, CueKind.EggLanded, e.Pos, e.Def, e.Id));
                break;
            case LifeState.Emerging when e.Crawling && world.Tick >= e.Crawl.StartTick:
                // 머리가 나오면 맞는다. 틈에 걸쳐 있어 밀리지 않는다.
                e.Life = LifeState.Active;
                e.KnockbackResist = 1f;
                world.Presentation.Cue(new CueEvent(world.Tick, CueKind.LarvaSpawn, e.Pos, e.Def, e.Id));
                break;
            case LifeState.Emerging:
                if (world.Tick < e.WakeTick)
                {
                    e.Intent = MoveIntent.Hold;
                    Finish(ctx, moving: false);
                    return;
                }
                e.Life = LifeState.Active;
                if (e.SpawnHooksPending) EnemyFactory.RunSpawnHooks(world, e, e.PendingSpawn);
                break;
        }
        if (world.Tick < e.WakeTick)
        {
            if (e.InEgg && world.Tick == e.Egg.HatchTick)
                world.Presentation.Cue(new CueEvent(world.Tick, CueKind.EggHatched, e.Pos, e.Def, e.Id));
            e.Intent = MoveIntent.Hold;
            Finish(ctx, moving: false);
            return;
        }
        if (e.InEgg || e.Crawling)
        {
            e.Egg = default;
            e.Crawl = default;
            e.KnockbackResist = e.Def.KnockbackResist;
            if (e.SpawnHooksPending) EnemyFactory.RunSpawnHooks(world, e, e.PendingSpawn);
        }

        // 2 지난 틱 자기가 때린 것
        if (kit.HitModifiers.Length > 0)
            foreach (ref readonly var hit in world.Events.Previous.HitLanded.AsSpan())
            {
                if (hit.Attacker != e.Id) continue;
                foreach (var s in kit.HitModifiers)
                    if (kit.Part(e.PhaseIdx, s) is IHitModifierPart m) m.OnHitLanded(ctx, hit);
            }
        // 2b 지난 틱 자기가 맞은 것(번개 강화 튐 — 2026-11-14)
        if (kit.HurtHooks.Length > 0)
            foreach (ref readonly var hit in world.Events.Previous.HitLanded.AsSpan())
            {
                if (hit.Target != e.Id) continue;
                foreach (var s in kit.HurtHooks)
                    if (kit.Part(e.PhaseIdx, s) is IHurtHookPart h) h.OnHurt(ctx, ref e.Parts[s], hit);
            }

        // 3 페이즈·광폭화·지속 효과·쿨다운
        PhaseController.Step(ctx);
        if (e.Def.Id is "rotfeast" or "blackash" or "skeleton_king")
            (e.Tactics ??= new BossTactics(world.RunStats.PotionsDrunk)).Observe(ctx);
        if (e.EnrageAt >= 0 && world.Tick >= e.EnrageAt && e.Def.Enrage is { } enrage)
        {
            e.EnrageDamageMul = enrage.DamageMul;
            e.EnrageSpeedMul = enrage.SpeedMul;
        }
        for (var s = 0; s < kit.Count; s++)
        {
            ref var slot = ref e.Parts[s];
            if (slot.Cooldown <= 0f) continue;
            // 포식은 공격의 재사용만 앞당긴다. 기생체·포식·발밑 독늪의 주기는 유지한다.
            bool faster = world.Tick < e.DevourHasteUntil && kit.Part(e.PhaseIdx, s) is PatternAbility { Clip: ClipKind.Attack };
            slot.Cooldown = MathF.Max(0f, slot.Cooldown - World.Dt * (faster ? Devour.Haste : 1f));
        }
        foreach (var s in kit.Auras)
            if (kit.Part(e.PhaseIdx, s) is IAuraPart aura) aura.Tick(ctx, ref e.Parts[s]);

        var hunting = world.Room is { Phase: RoomPhase.Cleanup } && e.Def.Rank == DefRank.Normal;

        // 4 공포. 죽은 척하는 몸은 달아나지 않는다.
        if (e.Order.Kind == OrderKind.Flee && !ZombieMaul.Feigning(e))
        {
            if (hunting || world.Tick >= e.Order.UntilTick) e.Order = default;
            else
            {
                Interrupt(ctx, InterruptReason.Fear);
                e.Intent = MoveIntent.Away(world.Hero.Pos);
                Finish(ctx, moving: true);
                return;
            }
        }

        // 집결 지점은 호령할 때 고정한다. 근접한 뒤에는 기존 포위·공격 순서를 따른다.
        // 이번 틱에 죽은 대장의 호령은 사망 처리에서 공포로 바꿀 때까지 보존한다.
        if (e.Order.Kind == OrderKind.Rush && world.Enemies.Get(e.Order.Leader) is { Dead: true, KillCause: KillCause.Damage })
        {
            e.Intent = MoveIntent.Hold;
            return;
        }
        if (e.Order.Kind == OrderKind.Rush &&
            (world.Tick >= e.Order.UntilTick || ctx.DistToHero <= ctx.Contact + e.Kit.MeleeReachOver + 5f ||
             e.Order.Target is not { } goal || Vector2.Dot(goal - e.Pos, e.Order.Dir) <= 0f || e.MoveBlockedTime > .12f ||
             world.Enemies.Get(e.Order.Leader) is not { IsAlive: true }))
            e.Order = default;

        // 5 진행 중 행동
        if (e.Action.Active)
        {
            e.Intent = MoveIntent.Hold;
            if (kit.Part(e.PhaseIdx, e.Action.PartIndex) is IAbilityPart running)
            {
                if (running.Tick(ctx, ref e.Parts[e.Action.PartIndex], ref e.Action) == ActionStatus.Done)
                {
                    e.Action = ActionState.None;
                    float rest = e.PhaseIdx == 0 ? e.Def.Rest : e.Def.Phases[e.PhaseIdx - 1].Rest;
                    if (rest > 0f) e.RestUntil = world.Tick + MathX.SecondsToTicks(rest, World.Dt);
                    if (e.Life == LifeState.Stunned) e.Life = LifeState.Active;
                }
            }
            else e.Action = ActionState.None;
        }
        else if (TryGuardMove(ctx, out var guardMove))
        {
            e.Intent = guardMove;
            Finish(ctx, moving: guardMove.Kind != MoveKind.Hold);
            return;
        }
        else if (pack != null && pack.Walls.TryEscape(ctx, out var escape))
        {
            e.Intent = escape;
            Finish(ctx, moving: true);
            return;
        }
        else
        {
            // 6 능력(슬롯 순서 — 처음 시작한 것이 독점)
            var abilities = kit.Abilities[Math.Min(e.PhaseIdx, kit.Abilities.Length - 1)];
            var pattern = e.Def.Rank == DefRank.Miniboss ? MinibossTactics.PickPattern(ctx, abilities) : -1;
            foreach (var s in abilities)
            {
                if (kit.Part(e.PhaseIdx, s) is not IAbilityPart ability) continue;
                if (e.Def.Rank == DefRank.Miniboss && ability is PatternAbility && s != pattern) continue;
                if (pack != null && pack.Wait(ctx, ability)) continue;
                var state = ActionState.None;
                if (!ability.TryBegin(ctx, ref e.Parts[s], ref state)) continue;
                pack?.Started(ctx, ability, ref state);
                state.PartIndex = (sbyte)s;
                e.Action = state;
                e.Intent = MoveIntent.Hold;
                break;
            }
        }
        if (e.Dead) return;   // 자폭 등이 이번 틱에 끝냄
        if (e.Life == LifeState.Emerging)
        {
            // 보스 순간이동(6.20 ⑧)이 이번 틱에 숨김 — 나타날 때까지 1번이 세워 둔다
            e.Intent = MoveIntent.Hold;
            Finish(ctx, moving: false);
            return;
        }

        // 7 이동 의도
        if (!e.Action.Active)
        {
            var move = Movement(ctx, hunting);
            e.Intent = pack?.Reposition(ctx, move) ?? move;
            if (pack != null) e.Intent = pack.Walls.Detour(ctx, e.Intent);
            Finish(ctx, moving: e.Intent.Kind != MoveKind.Hold);
        }
        else Finish(ctx, moving: e.Intent.Kind is MoveKind.Straight);
    }

    // 아르켄의 큰 공격을 준비하는 동안 양옆으로 갈라지고 반격 시간에는 한 발 물러난다.
    // 이미 시작한 공격은 끝까지 실행한다.
    private static bool TryGuardMove(in EnemyCtx ctx, out MoveIntent move)
    {
        var w = ctx.World;
        var e = ctx.Self;
        move = MoveIntent.Hold;
        if (e.Summoner == EntityId.None || !w.Enemies.TryGet(e.Summoner, out var owner) || !owner.IsAlive) return false;
        var seq = owner.Kit.SequencerSlot;
        if (seq < 0) return false;
        if (owner.Parts[seq] is { Fired: true, Cooldown: > 0f })
        {
            if (ctx.DistToHero < 100f && w.Nav.HasClearLine(e.Pos, e.Pos - ctx.DirToHero * 18f, e.Radius))
                move = MoveIntent.Away(ctx.HeroPos, .6f);
            return true;
        }
        if (!owner.Action.Active || owner.Action.PartIndex != seq || ctx.Decoy != null || ctx.DistToHero > 185f ||
            owner.Action.Stage != 0 || owner.Kit.Part(owner.PhaseIdx, seq) is not PatternSequence sequence ||
            sequence.Current(owner.Parts[seq]).Actions is not [.., MeleeSlam or RoyalCombo or Tendril or Dash] ||
            !w.Nav.ProjectileLineClear(e.Pos, ctx.HeroPos)) return false;
        var axis = owner.Action.Dir;
        var side = new Vector2(-axis.Y, axis.X);
        float flank = Vector2.Dot(e.Pos - ctx.HeroPos, side);
        if (flank < 0f || (flank == 0f && (e.Id.Slot & 1) == 0)) side = -side;
        var at = ctx.HeroPos + side * 100f;
        if (Vector2.DistanceSquared(e.Pos, at) > 12f * 12f && w.Nav.HasClearLine(e.Pos, at, e.Radius) &&
            w.Nav.HasClearLine(at, ctx.HeroPos, e.Radius))
            move = MoveIntent.SeekPoint(at);
        return true;
    }

    /// <summary>독점 행동 없을 때의 이동 의도: 지시(행진·따르기) → 위치 잡기 부품 → SeekHero.</summary>
    private static MoveIntent Movement(in EnemyCtx ctx, bool hunting)
    {
        var e = ctx.Self;
        // 큰 동작 직후에는 대기 시간이 끝날 때까지 제자리에 남아 반격을 허용한다.
        var seq = e.Kit.SequencerSlot;
        if (seq >= 0 && e.Parts[seq] is { Fired: true, Cooldown: > 0f })
            return MoveIntent.Hold;
        var w = ctx.World;
        switch (e.Order.Kind)
        {
            case OrderKind.Rush:
                return MoveIntent.Heading(e.Order.Dir, 2.35f);
            case OrderKind.March:
            {
                var done = w.Tick >= e.Order.UntilTick;
                if (!done && e.Order.Target is { } target)
                {
                    var to = target - e.Pos;
                    if (to.LengthSquared() <= MarchRelease * MarchRelease || Vector2.Dot(e.Order.Dir, to) <= 0f) done = true;
                }
                if (!done) return MoveIntent.Heading(e.Order.Dir);
                e.Order = default;
                break;
            }
            case OrderKind.Follow:
            {
                var leader = w.Enemies.Get(e.Order.Leader);
                if (leader is null || !leader.IsAlive || ctx.DistToHero <= e.FollowBreak) e.Order = default;
                else
                {
                    // 대형 자리가 벽·맵 밖이면(작은 방 — 단계 2) 대장 자리로 모인다: 닿지 못할 자리를 향해 벽에 붙어 멈춰 있지 않게.
                    // 자리에 닿았으면(FollowArrive 안) 선다 — 대장이 서 있을 때 "쫓는데 안 움직임" 이 아니라 대형을 지키는 것이다
                    var slot = leader.Pos + e.Order.Offset;
                    if (w.Nav is { } nav && (!nav.IsInsideMap(slot) || nav.Clearance(slot) < e.Radius)) slot = leader.Pos;
                    if (Vector2.DistanceSquared(e.Pos, slot) <= FollowArrive * FollowArrive) return MoveIntent.Hold;
                    return MoveIntent.SeekPoint(slot);
                }
                break;
            }
        }
        // 사냥 모드에서 원거리 후퇴만 끈다. 장애물 통과와 근접 공격 사이의 거리 유지는 그대로 둔다.
        var kit = e.Kit;
        foreach (var s in kit.Positioning)
            if (kit.Part(e.PhaseIdx, s) is IPositioningPart pos && (!hunting || pos is not Kite) &&
                pos.TryPosition(ctx, ref e.Parts[s], out var intent)) return intent;
        return MoveIntent.SeekHero(ctx.Pace);
    }

    /// <summary>진행 중 행동을 끊는다(공포·죽음).</summary>
    public static void Interrupt(in EnemyCtx ctx, InterruptReason why)
    {
        var e = ctx.Self;
        if (!e.Action.Active) return;
        if (e.Kit.Part(e.PhaseIdx, e.Action.PartIndex) is IAbilityPart running)
            running.Interrupt(ctx, ref e.Parts[e.Action.PartIndex], ref e.Action, why);
        e.Action = ActionState.None;
        e.Igniting = false;
        e.ChargeWarn = false;
        if (e.Life == LifeState.Stunned) e.Life = LifeState.Active;
    }

    /// <summary>8 이동 속도·바라보는 방향·애니메이션·표시 상태.</summary>
    private static void Finish(in EnemyCtx ctx, bool moving)
    {
        var e = ctx.Self;
        var w = ctx.World;
        var speedPct = e.AffixSpeedPct + ctx.BuffPct(EnemyStatKey.SpeedPct);
        var baseSpeed = e.PhaseSpeed > 0f ? e.PhaseSpeed * (EnemyFactory.RankOf(w, e.Rank)?.Speed ?? 1f) : e.BaseMoveSpeed;
        e.MoveSpeed = MathF.Max(0f, baseSpeed * (1f + speedPct) * e.EnrageSpeedMul);
        if (e.Downed && !e.Action.Active) e.MoveSpeed *= ZombieMaul.Haul(e, moving);

        // 바라보는 방향
        var face = e.Action.Active ? e.Action.Dir : e.Intent.Kind switch
        {
            MoveKind.Heading or MoveKind.Straight => e.Intent.Dir,
            // 이셀라는 활을 겨눈 채 뒷걸음질한다.
            MoveKind.Away when e.Def.Id == "blackash" => w.Hero.Pos - e.Pos,
            MoveKind.Away => e.Pos - w.Hero.Pos,
            MoveKind.SeekPoint => e.Intent.Point - e.Pos,
            _ => w.Hero.Pos - e.Pos,
        };
        if (e.Action.Active && e.Action.Dir.LengthSquared() < 1e-6f) face = w.Hero.Pos - e.Pos;
        // 문지기 기사는 옆으로 돌 때도 상대를 보고, 무거운 몸을 천천히 돌린다.
        if (!e.Action.Active && e.Def.Id == GateKnight.Id) face = GateKnight.Watch(e, w.Hero.Pos);
        else if (!e.Action.Active && e.Def.Id == "skeleton_king" && ArkenKing.Is(e)) face = ArkenKing.Watch(e, w.Hero.Pos);
        else if (!e.Action.Active && Gravedigger.Is(e) && e.Life == LifeState.Active) face = Gravedigger.Watch(e, w.Hero.Pos);
        else if (!e.Action.Active && Captain.Is(e) && e.Life == LifeState.Active) face = Captain.Watch(e, w.Hero.Pos);
        e.Facing = MathX.NormalizeOr(face, e.Facing);
        if (e.Def.Id == "rotfeast") e.Turn.Follow(e.Facing, snap: w.Tick <= e.WakeTick, striding: e.Action.Active ? MordenBody.Running(e) : moving);

        // 행동 중이 아닐 때의 애니메이션(행동 클립은 부품이 진행)
        if (!e.Action.Active)
        {
            var set = ctx.Sprites;
            if (moving)
            {
                var rate = AnimClock.WalkRate(e.Vel.LengthSquared() > 1e-4f ? e.Vel : e.Facing * e.MoveSpeed, set.BaseSpeed);
                e.Anim.Continue(ClipKind.Walk, loop: true, MathF.Max(0.1f, rate) * (e.Def.AnimSpeed > 0f ? e.Def.AnimSpeed : 1f));
            }
            else e.Anim.Continue(ClipKind.Idle, loop: true, e.Def.AnimSpeed > 0f ? e.Def.AnimSpeed : 1f);
            var (frameTime, frames, _) = ctx.ClipInfo(e.Anim.Clip);
            if (frames > 0) e.Anim.Advance(World.Dt, frameTime, frames);
        }

        Visual(ctx);
    }

    /// <summary>표시 상태(6.6): 정의 발광·알파 → 등급 발광(정예 맥동) → 접두사 발광 색 > 등급 색 → 페이즈 발광 → 부품(점화·돌진 예고·장애물 위 알파) → 발밑 원.</summary>
    public static void Visual(in EnemyCtx ctx)
    {
        var e = ctx.Self;
        var w = ctx.World;
        var def = e.Def;
        var v = new EnemyVisual { AlphaMul = def.Alpha > 0f ? def.Alpha : 1f };
        if (def.Glow is { } g) { v.GlowColor = g.Color; v.GlowAlpha = g.Alpha; }

        var rank = EnemyFactory.RankOf(w, e.Rank);
        if (rank is not null)
        {
            v.GlowColor = rank.Glow;
            if (rank.Pulse is { Period: > 0f, Alpha.Length: >= 2 } pulse)
            {
                var t = (w.Tick * World.Dt % pulse.Period) / pulse.Period;
                var k = 0.5f - 0.5f * MathF.Cos(t * MathF.Tau);
                v.GlowAlpha = MathX.Lerp(pulse.Alpha[0], pulse.Alpha[1], k);
            }
            else v.GlowAlpha = MathF.Max(v.GlowAlpha, 0.35f);
        }
        // 접두사: 등급 발광(정예 파랑·우두머리 금)을 덮지 않는다 — 덮어서 둘이 같아 보였다(2026-11-14 사용자 지적). 접두사 색은 등급이 없을 때만, 알파는 곱함(유령)
        for (var i = 0; i < AffixSlots.MaxAffixes; i++)
        {
            var ai = e.AffixIdx[i];
            if (ai < 0) continue;
            var a = w.Defs.Affixes[ai];
            if (rank is null && i == 0 && a.Glow is { } ag)
            {
                v.GlowColor = ag;
                if (v.GlowAlpha <= 0f) v.GlowAlpha = 0.35f;
            }
            if (a.Alpha is { } alpha) v.AlphaMul *= Math.Clamp(alpha, 0f, 1f);
        }
        if (e.PhaseGlow is { } pg) { v.GlowColor = pg.Color; v.GlowAlpha = pg.Alpha; }

        if (e.Igniting)
        {
            if (e.Action.Active && e.Kit.Part(e.PhaseIdx, e.Action.PartIndex) is SelfDestruct { Params.Fuse: > 0f } fuse)
                v.Ignition = Math.Clamp(e.Action.T / fuse.Params.Fuse, 0f, 1f);
            // 처음부터 온몸을 물들이면 자세가 붉게 뭉개진다. 웅크리는 동안 불빛을 거두고 터지기 직전에만 덮는다.
            var heat = Art.IgnitionPose.Heat(v.Ignition);
            v.GlowColor = new Rgb(255, (byte)(120 + 90 * heat), (byte)(40 + 110 * heat));
            v.GlowAlpha = MathX.Lerp(v.GlowAlpha * (1f - Art.IgnitionPose.Char(v.Ignition)), 0.82f, heat);
            v.ForceShown = true;
        }
        if (Gravedigger.Is(e)) v.Shown = Gravedigger.Shown(e, w.Tick);
        else if (Captain.Is(e)) v.Shown = Captain.Shown(e);
        if (e.ChargeWarn)
        {
            v.FlashColor = new Rgb(255, 40, 40);
            v.FlashAlpha = 0.6f;
        }
        // 보스 순간이동(6.20 ⑧): 사라짐(1 → 0) → 숨음(0) → 깨기 전 0.15s 밝아짐(0 → 1)
        if (e.FadeOutTicks > 0 && w.Tick >= e.FadeOutTick)
            v.AlphaMul *= 1f - Math.Clamp((w.Tick - e.FadeOutTick) / (float)e.FadeOutTicks, 0f, 1f);
        if (e.HiddenUntilTick > 0 && w.Tick < e.WakeTick)
            v.AlphaMul *= w.Tick < e.HiddenUntilTick ? 0f : Math.Clamp((w.Tick - e.HiddenUntilTick) / (float)Math.Max(1, e.WakeTick - e.HiddenUntilTick), 0f, 1f);
        if (e.PassThroughObstacles && w.Nav is not null && w.Nav.Clearance(e.Pos) < 0f)
            foreach (var s in e.Kit.Positioning)
                if (e.Kit.Part(0, s) is PhaseThrough pt) v.AlphaMul *= pt.Params.AlphaOver;

        if (w.Defs.Buffs.Count > 0)
            for (var i = 0; i < BuffSlots.SlotCount; i++)
            {
                var b = e.Buffs[i];
                if (!b.Active || b.EndTick <= w.Tick) continue;
                // 우두머리 오라는 수혜자에게만 약하게 표시한다. 오라 주인에게는 자기 오라만 남긴다.
                if (w.Defs.Buffs[b.BuffIndex].Overlay is not null)
                {
                    if (!HasAffixOverlay(w, e)) v.BuffOverlay = b.BuffIndex + 1;
                    break;
                }
                if (w.Defs.Buffs[b.BuffIndex].FootRing is { } ring)
                {
                    v.FootRingColor = ring;
                    v.FootRingAlpha = 0.6f;
                    break;
                }
            }
        e.Visual = v;
    }

    /// <summary>접두사의 오라를 직접 두르는 적인가.</summary>
    private static bool HasAffixOverlay(World w, Enemy e)
    {
        for (var i = 0; i < AffixSlots.MaxAffixes; i++)
            if (e.AffixIdx[i] >= 0 && w.Defs.Affixes[e.AffixIdx[i]].Overlay is not null) return true;
        return false;
    }
}
