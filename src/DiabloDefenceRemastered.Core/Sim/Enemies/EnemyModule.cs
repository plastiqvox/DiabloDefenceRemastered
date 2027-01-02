using DiabloDefenceRemastered.Core.Sim.Director;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

namespace DiabloDefenceRemastered.Core.Sim.Enemies;

/// <summary>
/// 적·감독 모듈 (소유 WP4, 설계서 11.1): 부품 등록(일반 12 + 동작 9 — <c>ground_hazard</c> 는 동작으로 한 번, 행동 안에서는 trigger 로 감쌈. 보스 묶음 A 가 <c>barrage</c>·<c>teleport</c> 를 더함),
/// 이벤트 9종(<see cref="PartKind.StageEvent"/>), <c>Director</c>·<c>EnemyThink</c>·<c>DeathHooks</c> 시스템, 검사기(13.5-13·14·15·17·18·23 ⑥), 개발 옵션(<c>--stress</c>).
/// </summary>
public sealed class EnemyModule : IGameModule
{
    public void Register(ModuleContext ctx)
    {
        RegisterParts(ctx.Parts);
        ctx.AddWorldInstaller(static (world, builder) =>
        {
            builder.Add(SimPhase.Director, new DirectorSystem());
            builder.Add(SimPhase.EnemyThink, new EnemyThinkSystem());
            builder.Add(SimPhase.DeathHooks, new DeathHooksSystem());
        });
        ctx.AddValidator(new EnemyDataValidator());
        ctx.AddRunSetup(new EnemyRunSetup());
    }

    /// <summary>부품·동작·이벤트 등록(시험이 레지스트리만 쓸 때도 부른다).</summary>
    public static void RegisterParts(PartRegistry parts)
    {
        const PartKind B = PartKind.EnemyBehavior, A = PartKind.EnemyAction, E = PartKind.StageEvent;

        parts.Register<CounterParams>(B, "veil_step", p => new VeilStep(p), (p, c) => Positive(c, "cooldown", p.Cooldown));
        parts.Register<CounterParams>(B, "knife", p => new Knife(p), (p, c) => Positive(c, "cooldown", p.Cooldown));
        parts.Register<CounterParams>(B, "rally", p => new Rally(p), (p, c) => Positive(c, "cooldown", p.Cooldown));
        parts.Register<GravediggerParams>(B, "gravedigger", p => new Gravedigger(p), (p, c) =>
        {
            Positive(c, "slam_damage", p.SlamDamage);
            Positive(c, "dirt_damage", p.DirtDamage);
            Positive(c, "throw_damage", p.ThrowDamage);
            Positive(c, "hook_damage", p.HookDamage);
            Positive(c, "fissure_damage", p.FissureDamage);
            Positive(c, "hook_cooldown", p.HookCooldown);
            Positive(c, "rest", p.Rest);
            Positive(c, "late_rest", p.LateRest);
            if (p.ThrowRange <= Gravedigger.Middle) c.Error("throw_range", "흙을 끼얹는 거리보다 커야 한다");
            if (p.HookRange <= Gravedigger.HookMin) c.Error("hook_range", "갈고리를 쓰기 시작하는 거리보다 커야 한다");
            if (p.DigBreak is <= 0f or >= 1f) c.Error("dig_break", "0 초과 1 미만이어야 한다");
        });
        parts.Register<CaptainParams>(B, "captain", p => new Captain(p), (p, c) =>
        {
            Positive(c, "cut_damage", p.CutDamage);
            Positive(c, "last_cut_damage", p.LastCutDamage);
            Positive(c, "slam_damage", p.SlamDamage);
            Positive(c, "axe_damage", p.AxeDamage);
            Positive(c, "nail_damage", p.NailDamage);
            Positive(c, "flail_damage", p.FlailDamage);
            Positive(c, "bell_damage", p.BellDamage);
            Positive(c, "sweep_damage", p.SweepDamage);
            Positive(c, "rubble_damage", p.RubbleDamage);
            Positive(c, "lunge_damage", p.LungeDamage);
            Positive(c, "spring_damage", p.SpringDamage);
            Positive(c, "rest", p.Rest);
            Positive(c, "late_rest", p.LateRest);
            Positive(c, "late_speed", p.LateSpeed);
        });
        parts.Register<CaptainThrallParams>(B, "captain_thrall", p => new CaptainThrall(p));
        parts.Register<PilgrimParams>(B, "pilgrim", p => new Pilgrim(p), (p, c) =>
        {
            Positive(c, "swing", p.Swing);
            Positive(c, "lash", p.Lash);
            Positive(c, "bolt", p.Bolt);
            Positive(c, "swing_cooldown", p.SwingCooldown);
            Positive(c, "bolt_cooldown", p.BoltCooldown);
            if (p.Rest < .8f) c.Error("rest", "숨을 고르는 .8초보다 짧을 수 없다");
        });
        parts.Register<GateKnightParams>(B, "gate_knight", p => new GateKnight(p), (p, c) =>
        {
            if (p.Unhelm is <= 0f or >= 1f) c.Error("unhelm", "0 초과 1 미만이어야 한다");
            Positive(c, "rest", p.Rest);
            Positive(c, "later_rest", p.LaterRest);
            Positive(c, "walk", p.Walk);
            Positive(c, "circle", p.Circle);
        });
        parts.Register<ArkenKingParams>(B, "arken_king", p => new ArkenKing(p), (p, c) =>
        {
            if (p.Wake is < 0f or >= 1f) c.Error("wake", "0 이상 1 미만이어야 한다");
            if (p.Open is < 0f or >= 1f) c.Error("open", "0 이상 1 미만이어야 한다");
            Positive(c, "rest", p.Rest);
            Positive(c, "walk", p.Walk);
            Positive(c, "slam", p.Slam);
        });
        parts.Register<ChaseMeleeParams>(B, "chase_melee", p => new ChaseMelee(p), (p, c) =>
        {
            Positive(c, "cooldown", p.Cooldown);
            if (p.SweepDegrees is < 0 or > 360) c.Error("sweep_degrees", "0~360도 범위여야 한다");
            if (p.GrabEvery < 0) c.Error("grab_every", "0 이상이어야 한다");
            if (p.Combo is { } combo)
            {
                Positive(c, "combo.light", combo.Light);
                Positive(c, "combo.heavy", combo.Heavy);
            }
            if (p.Maul is { } maul)
            {
                Positive(c, "maul.crawl_speed", maul.CrawlSpeed);
                if (maul.CrawlHp is <= 0f or > 1f) c.Error("maul.crawl_hp", "0 초과 1 이하여야 한다");
            }
        });
        parts.Register<ShootProjectileParams>(B, "shoot_projectile", p => new ShootProjectile(p), (p, c) =>
        {
            Positive(c, "range", p.Range);
            if (p.MinRange < 0 || p.MinRange >= p.Range) c.Error("min_range", "0 이상 range 미만이어야 한다");
            Positive(c, "cooldown", p.Cooldown);
            if (p.CooldownJitter < 0f || p.CooldownJitter >= p.Cooldown) c.Error("cooldown_jitter", "0 이상 cooldown 미만이어야 한다");
        });
        parts.Register<KiteParams>(B, "kite", p => new Kite(p), (p, c) =>
        {
            Band(c, p.RangeBand);
            if (p.LaterBand is { } later) Band(c, later);
        });
        parts.Register<SelfDestructParams>(B, "self_destruct", p => new SelfDestruct(p), (p, c) => Positive(c, "radius", p.Radius));
        parts.Register<ChargeParams>(B, "charge", p => new Charge(p), (p, c) =>
        {
            Band(c, p.RangeBand);
            Positive(c, "speed", p.Speed);
            Positive(c, "time", p.Time);
            if (p.Overrun < 0f) c.Error("overrun", "0 이상이어야 한다");
        });
        parts.Register<CommandAuraParams>(B, "command_aura", p => new CommandAura(p), (p, c) => Positive(c, "radius", p.Radius));
        parts.Register<EscortParams>(B, "escort", p => new Escort(p), (p, c) => { if (p.DefaultCount < 0) c.Error("default_count", "0 이상이어야 한다"); });
        parts.Register<SplitOnDeathParams>(B, "split_on_death", p => new SplitOnDeath(p), (p, c) => { if (p.Count < 1) c.Error("count", "1 이상이어야 한다"); });
        parts.Register<PanicOnAllyDeathParams>(B, "panic_on_ally_death", p => new PanicOnAllyDeath(p), (p, c) => Positive(c, "radius", p.Radius));
        parts.Register<PhaseThroughParams>(B, "phase_through", p => new PhaseThrough(p), (p, c) =>
        {
            if (p.AlphaOver is < 0f or > 1f) c.Error("alpha_over", "0~1 이어야 한다");
        });
        parts.Register<HeavyStrikeParams>(B, "heavy_strike", p => new HeavyStrike(p));
        parts.Register<WarCryParams>(B, "war_cry", p => new WarCry(p), (p, c) => { Positive(c, "radius", p.Radius); Positive(c, "cooldown", p.Cooldown); });
        // 우두머리 접두사 부품(2026-11-14 디아2식, 기획 9.3)
        parts.Register<SparkOnHurtParams>(B, "spark_on_hurt", p => new SparkOnHurt(p), (p, c) =>
        {
            if (p.Count < 1) c.Error("count", "1 이상이어야 한다");
            Positive(c, "cooldown", p.Cooldown);
        });
        parts.Register<LifeStealParams>(B, "life_steal", p => new LifeSteal(p), (p, c) => Positive(c, "pct", p.Pct));
        // 주인공을 해치는 우두머리 오라·가시(2026-11-18 디아2 성기사 오라)
        parts.Register<HostileAuraParams>(B, "hostile_aura", p => new HostileAura(p), (p, c) => { Positive(c, "radius", p.Radius); Positive(c, "interval", p.Interval); });
        parts.Register<TeleportAbilityParams>(B, "teleport_ability", p => new TeleportAbility(p), (p, c) =>
        {
            Positive(c, "cooldown", p.Cooldown);
            Band(c, p.RangeBand);
            Positive(c, "teleport.min", p.Teleport.Min);
            if (p.Teleport.Max < p.Teleport.Min) c.Error("teleport.max", "min 보다 작을 수 없다");
            if (p.Teleport.Tries < 1) c.Error("teleport.tries", "1 이상이어야 한다");
        });

        parts.Register<MeleeSlamParams>(A, "melee_slam", p => new MeleeSlam(p));
        parts.Register<TendrilParams>(A, "tendril", p => new Tendril(p), (p, c) =>
        {
            Positive(c, "damage", p.Damage);
            Positive(c, "radius", p.Radius);
            Positive(c, "reach", p.Reach);
        });
        parts.Register<RoyalComboParams>(A, "royal_combo", p => new RoyalCombo(p), (p, c) =>
        {
            Positive(c, "damage", p.Damage);
            Positive(c, "wave_damage", p.WaveDamage);
            if (p.ArcReach < 0f) c.Error("arc_reach", "0 이상이어야 한다");
            if (p.Brood is not { } brood) return;
            if (p.Rift is null) c.Error("brood", "rift 가 있어야 틈이 생긴다");
            if (brood.Count < 1 || brood.AliveCap < 1) c.Error("brood", "count·alive_cap 은 1 이상이어야 한다");
            Positive(c, "brood.damage_mul", brood.DamageMul);
            Positive(c, "brood.climb", brood.Climb);
            if (brood.Wait < 0f || brood.Jitter < 0f) c.Error("brood", "wait·jitter 는 0 이상이어야 한다");
        });
        parts.Register<FistBlowParams>(A, "fist_blow", p => new FistBlow(p), (p, c) =>
        {
            Positive(c, "damage", p.Damage);
            if (p.Radius is { } r) Positive(c, "radius", r);
            if (p.Radius is null && p.Motion == Art.FistMotion.Crush) c.Error("radius", "crush 는 터지는 반경이 있어야 한다");
            if (p.Lunge < 0f) c.Error("lunge", "0 이상이어야 한다");
        });
        parts.Register<PounceParams>(A, "pounce", p => new Pounce(p), (p, c) =>
        {
            Positive(c, "damage", p.Damage);
            Positive(c, "radius", p.Radius);
            Positive(c, "reach", p.Reach);
            Positive(c, "recovery", p.Recovery);
            Positive(c, "chain_from", p.ChainFrom);
            if (p.Chain < 1) c.Error("chain", "1 이상이어야 한다");
        });
        parts.Register<SubmergeParams>(A, "submerge", p => new Submerge(p), (p, c) =>
        {
            Positive(c, "damage", p.Damage);
            Positive(c, "radius", p.Radius);
            Positive(c, "rise", p.Rise);
            Positive(c, "puddle", p.Puddle);
            Positive(c, "body", p.Body);
            Positive(c, "reach", p.Reach);
            Positive(c, "recovery", p.Recovery);
            Positive(c, "swamp.radius", p.Swamp.Radius);
            Positive(c, "swamp.duration", p.Swamp.Duration);
            if (p.Splash is { Range: not { Length: 2 } }) c.Error("splash.range", "[최소, 최대] 거리여야 한다");
        });
        parts.Register<CinderDropParams>(A, "cinder_drop", p => new CinderDrop(p), (p, c) =>
        {
            Positive(c, "damage", p.Damage);
            Positive(c, "radius", p.Radius);
            Positive(c, "stand", p.Stand);
            Positive(c, "hide", p.Hide);
            Positive(c, "chain_hide", p.ChainHide);
            Positive(c, "pace", p.Pace);
            if (p.Chain < 1) c.Error("chain", "1 이상이어야 한다");
            if (p.Finish is null) return;
            Positive(c, "finish_damage", p.FinishDamage);
            if (p.FinishCount < 1) c.Error("finish_count", "1 이상이어야 한다");
        });
        parts.Register<CinderSnipeParams>(A, "cinder_snipe", p => new CinderSnipe(p), (p, c) =>
        {
            if (p.Shots < 1) c.Error("shots", "1 이상이어야 한다");
            Positive(c, "hide", p.Hide);
            Positive(c, "draw", p.Draw);
            Positive(c, "recovery", p.Recovery);
            if (p.Distance is not [> 0f, _] || p.Distance[1] < p.Distance[0]) c.Error("distance", "[최소, 최대] 거리여야 한다");
        });
        parts.Register<VomitParams>(A, "vomit", p => new Vomit(p), (p, c) =>
        {
            Positive(c, "damage", p.Damage);
            Positive(c, "width", p.Width);
            Positive(c, "spread", p.Spread);
            if (p.Follow < 0f) c.Error("follow", "0 이상이어야 한다");
            if (p.Reach is not [> 0f, _] || p.Reach[1] < p.Reach[0]) c.Error("reach", "[최소, 최대] 거리여야 한다");
            Positive(c, "pool.radius", p.Pool.Radius);
            Positive(c, "pool.duration", p.Pool.Duration);
            Positive(c, "pool.cap", p.Pool.Cap);
            if (string.IsNullOrWhiteSpace(p.Pool.CapGroup)) c.Error("pool.cap_group", "장판 상한 묶음이 필요하다");
            if (p.Eggs is not { } eggs) return;
            if (eggs.Count < 1 || eggs.AliveCap < 1) c.Error("eggs", "count·alive_cap 은 1 이상이어야 한다");
            Positive(c, "eggs.rest", eggs.Rest);
            Positive(c, "eggs.hatch", eggs.Hatch);
            if (eggs.RestJitter < 0f) c.Error("eggs.rest_jitter", "0 이상이어야 한다");
        });
        parts.Register<LingerParams>(A, "linger", p => new Linger(p), (p, c) => Positive(c, "time", p.Time));
        parts.Register<ProjectileSpreadParams>(A, "projectile_spread", p => new ProjectileSpread(p), (p, c) => { if (p.Count < 1) c.Error("count", "1 이상이어야 한다"); });
        parts.Register<TelegraphedBlastParams>(A, "telegraphed_blast", p => new TelegraphedBlast(p), (p, c) => Positive(c, "radius", p.Radius));
        parts.Register<DevourParams>(B, "devour", p => new Devour(p), (p, c) =>
        {
            Positive(c, "heal", p.Heal);
            Positive(c, "radius", p.Radius);
            Positive(c, "cooldown", p.Cooldown);
        });
        parts.Register<RetreatShotParams>(A, "retreat_shot", p => new RetreatShot(p), (p, c) => Positive(c, "damage", p.Damage));
        parts.Register<DashParams>(A, "dash", p => new Dash(p), (p, c) =>
        {
            Positive(c, "speed", p.Speed);
            Positive(c, "time", p.Time);
            if (p.Overrun < 0f) c.Error("overrun", "0 이상이어야 한다");
            if (p.Recovery < 0f) c.Error("recovery", "0 이상이어야 한다");
            if (p.Chain < 1) c.Error("chain", "1 이상이어야 한다");
            if (p.Chain > 1 && !(p.ChainPause > 0f)) c.Error("chain_pause", "0 보다 커야 한다");
            if (p.Tail is { } t) Positive(c, "tail.every", t.Every);
            if (p.Trail is not null && p.Tail is not null) c.Error("trail", "tail과 함께 사용할 수 없다");
            foreach (var (key, pool) in new[] { ("trail", p.Trail), ("swamp", p.Swamp) })
            {
                if (pool is null) continue;
                Positive(c, key + ".radius", pool.Radius);
                Positive(c, key + ".duration", pool.Duration);
                Positive(c, key + ".tick", pool.Tick);
                Positive(c, key + ".cap", pool.Cap);
                if (string.IsNullOrWhiteSpace(pool.CapGroup)) c.Error(key + ".cap_group", "장판 상한 묶음이 필요하다");
            }
            if (p.Splash is { } spray)
            {
                Positive(c, "splash.count", spray.Count);
                if (spray.Range is not [> 0f, _] || spray.Range[1] < spray.Range[0]) c.Error("splash.range", "[최소, 최대] 거리여야 한다");
                if (p.Swamp is null) c.Error("splash", "swamp가 있어야 튄다");
            }
            if (p.EndSlam is { } s) Positive(c, "end_slam.radius", s.Radius);
            if (p.FollowUp is { } next)
            {
                Positive(c, "follow_up.radius", next.Radius ?? 0f);
                Positive(c, "follow_up_time", p.FollowUpTime);
                Positive(c, "leap", p.Leap);
                if (p.EndSlam is not null) c.Error("follow_up", "end_slam과 함께 사용할 수 없다");
            }
            if (p.Spill is { } spill)
            {
                Positive(c, "spill.damage", spill.Damage);
                if (p.FollowUp is not { Radius: { } under } || spill.Radius <= under) c.Error("spill.radius", "follow_up.radius 보다 넓어야 한다");
            }
        });
        parts.Register<BarrageParams>(A, "barrage", p => new Barrage(p), (p, c) =>
        {
            if (p.Count < 1) c.Error("count", "1 이상이어야 한다");
            if (p.Waves < 1) c.Error("waves", "1 이상이어야 한다");
            if (p.Waves > 1 && !(p.Interval > 0f)) c.Error("interval", "waves > 1 이면 0 보다 커야 한다");
            if (p.Shape == BarrageShape.Wall)
            {
                if (p.Wall is not { } wall) c.Error("wall", "shape: wall 이면 wall 이 있어야 한다");
                else
                {
                    Positive(c, "wall.spacing", wall.Spacing);
                    Positive(c, "wall.width", wall.Width);
                    if (wall.Gap < 1) c.Error("wall.gap", "1 이상이어야 한다");
                    if (wall.GapRange < 0f || wall.GapShift < 0f) c.Error("wall.gap_range", "gap_range·gap_shift 는 0 이상이어야 한다");
                }
            }
            else if (p.Wall is not null) c.Error("wall", "shape: wall 일 때만 쓴다");
            if (p.Delay < 0f) c.Error("delay", "0 이상이어야 한다");
            if (p.CommitOnWarning && (p.Reaim || p.KeepDistance || p.Shape == BarrageShape.Wall))
                c.Error("commit_on_warning", "재조준·후퇴 없는 부채나 고리에만 쓴다");
            if (p.RangeToHero is { } rh && (p.Shape == BarrageShape.Wall || rh.Length != 2 || rh[0] <= 0f || rh[0] > rh[1]))
                c.Error("range_to_hero", "fan·ring 의 [a, b](0 < a ≤ b)여야 한다");
        });
        parts.Register<TeleportParams>(A, "teleport", p => new Teleport(p), (p, c) =>
        {
            Positive(c, "min", p.Min);
            if (p.Max < p.Min) c.Error("max", "min 보다 작을 수 없다");
            if (p.Vanish < 0f) c.Error("vanish", "0 이상이어야 한다");
            if (p.Tries < 1) c.Error("tries", "1 이상이어야 한다");
        });
        parts.Register<SummonParams>(A, "summon", p => new Summon(p), (p, c) =>
        {
            if (p.Spawns.Count == 0) c.Error("spawns", "비었다");
            Positive(c, "damage_mul", p.DamageMul);
            if (p.Egg is not { } egg) return;
            Positive(c, "egg.flight", egg.Flight);
            Positive(c, "egg.rest", egg.Rest);
            Positive(c, "egg.hatch", egg.Hatch);
            if (egg.Stagger < 0f || egg.RestJitter < 0f) c.Error("egg", "stagger·rest_jitter 는 0 이상이어야 한다");
        });
        parts.Register<GroundHazardParams>(A, "ground_hazard", p => new GroundHazard(p), (p, c) => { Positive(c, "radius", p.Radius); Positive(c, "duration", p.Duration); });
        parts.Register<BuffAreaParams>(A, "buff_area", p => new BuffArea(p), (p, c) => Positive(c, "radius", p.Radius));

        parts.Register<BannerParams>(E, "banner", p => new BannerEvent(p));
        parts.Register<MarchParams>(E, "march", p => new MarchEvent(p), (p, c) =>
        {
            if (p.Count < 1) c.Error("count", "1 이상이어야 한다");
            if (p.Toward is not null && p.TowardEntry is not null) c.Error("toward", "toward 와 toward_entry 중 하나만 쓴다");
        });
        parts.Register<RingParams>(E, "ring", p => new RingEvent(p), (p, c) =>
        {
            if (p.MinRadius > p.Radius) c.Error("min_radius", "radius 보다 클 수 없다");
        });
        parts.Register<EscortEventParams>(E, "escort", p => new EscortEvent(p), (p, c) => Positive(c, "hp_scale", p.HpScale));
        parts.Register<BossEventParams>(E, "miniboss", p => new BossEvent(p, final: false));
        parts.Register<BossEventParams>(E, "boss", p => new BossEvent(p, final: true));
        parts.Register<LightChangeParams>(E, RoomEvents.LightChange, p => new LightChangeEvent(p));
        parts.Register<RoomSupplyParams>(E, "room_supply", p => new RoomSupplyEvent(p));
    }

    private static void Positive(ValidationContext c, string key, float value)
    {
        if (!(value > 0f)) c.Error(key, "0 보다 커야 한다");
    }

    private static void Band(ValidationContext c, float[] band)
    {
        if (band is not { Length: 2 } || band[0] < 0f || band[0] > band[1]) c.Error("range_band", "[최소, 최대](0 ≤ 최소 ≤ 최대)여야 한다");
    }
}

/// <summary>
/// <c>--stress &lt;적 수&gt;</c>(9절): 스테이지 구성 가중치대로 생성 띠·맵 전체에 즉시 채운다(출처 <see cref="SpawnSource.Stress"/> — 상한 검사 없음).
/// <c>--freeze-ai</c> 는 <c>EnemyThinkSystem</c> 이 <c>World.Options</c> 로 읽는다. 투사체 수 유지는 WP3 무기 쪽이 없어 하지 않는다(WP4 구현 기록).
/// </summary>
public sealed class EnemyRunSetup : IRunSetup
{
    public void Apply(World world, RunOptions options)
    {
        if (options.StressEnemies is not { } n || n <= 0 || world.Stage is null) return;
        var interval = DirectorSystem.CurrentInterval(world) ?? (world.Stage.SpawnIntervals.Count > 0 ? world.Stage.SpawnIntervals[0] : null);
        if (interval is null || interval.Weights.Count == 0) return;
        var rng = world.Rng.Spawn;
        var sum = 0f;
        foreach (var w in interval.Weights) sum += w.Weight;
        var size = world.MapSize;
        for (var i = 0; i < n; i++)
        {
            var x = rng.NextFloat() * sum;
            var def = interval.Weights[^1].Ref.Def;
            foreach (var w in interval.Weights)
            {
                x -= w.Weight;
                if (x < 0f) { def = w.Ref.Def; break; }
            }
            for (var t = 0; t < 16; t++)
            {
                var p = new Vector2(rng.Range(0f, size.X), rng.Range(0f, size.Y));
                if (!world.Nav.IsInsideMap(p) || world.Nav.Clearance(p) < 16f) continue;
                EnemyFactory.Create(world, def, EnemyRank.Normal, [], p, new SpawnContext(SpawnSource.Stress, EntityId.None));
                break;
            }
        }
    }
}
