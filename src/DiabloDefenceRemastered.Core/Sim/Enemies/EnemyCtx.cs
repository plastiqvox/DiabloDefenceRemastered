
namespace DiabloDefenceRemastered.Core.Sim.Enemies;

/// <summary>
/// 부품이 받는 맥락 (설계서 6.6). 거리·길 트임·또렷이 보임·난수(Ai)·피해 계산·주인공 때리기·클립 도우미. 할당 없는 값 형식.
/// </summary>
public readonly struct EnemyCtx(World world, Enemy self)
{
    public World World => world;
    public Enemy Self => self;
    public EnemyKit Kit => self.Kit;
    public float Dt => World.Dt;
    public int Tick => world.Tick;
    /// <summary>
    /// 노리는 자리(2026-11-18 골렘 도발): 골렘(<c>CombatState.Decoy</c>)이 <see cref="TauntRadius"/> 안이고 주인공보다 가까우면 골렘, 아니면 주인공.
    /// 이동·방향·거리를 쓰는 부품은 이것을 노린다 — 원거리 적도 골렘 쪽으로 쏘고, 그 탄은 골렘을 맞힌다(<c>ProjectilesSystem.HitHero</c>).
    /// </summary>
    public Vector2 HeroPos => Decoy is { } d ? d.Pos : world.Hero.Pos;
    public float DistToHero => Vector2.Distance(self.Pos, HeroPos);
    public Vector2 DirToHero => MathX.NormalizeOr(HeroPos - self.Pos, self.Facing);
    /// <summary>두 몸 반경 합(골렘을 노리면 골렘 반경 × 0.5 — 투사체 판정 반경은 공격 닿음 거리라 크다).</summary>
    public float Contact => self.Radius + (Decoy is { } d ? d.Radius * 0.5f : world.Hero.Radius);

    /// <summary>골렘 도발 반경(px).</summary>
    public const float TauntRadius = 300f;

    /// <summary>이 적이 지금 노리는 골렘(없으면 null).</summary>
    public Projectile? Decoy
    {
        get
        {
            if (world.Combat.Decoy is not { Removed: false, Motion: MotionKind.Chase, SummonHp: > 0f } d) return null;
            var dd = Vector2.DistanceSquared(self.Pos, d.Pos);
            return dd <= TauntRadius * TauntRadius && dd < Vector2.DistanceSquared(self.Pos, world.Hero.Pos) ? d : null;
        }
    }
    /// <summary>
    /// 주인공을 겨눌 수 있음. 일반 적은 주인공에게 또렷이 보일 때만이다(6.6 — 몸 위 끝까지, 시야가 꺼진 월드면 늘 참).
    /// 중간 보스와 보스는 방 전체를 본다(2026-12-26 사용자 "보스는 전맵을 다 본다고 생각하고"). 등불 밖에서도 늘 그려지므로 몰래 시작하는 공격은 없다.
    /// </summary>
    public bool SeenClearly => self.Def.Rank != DefRank.Normal || world.Visibility.IsClearlyVisible(self.Pos, self.BodyTop);

    /// <summary>곧게 쏘는 공격이 통함. 방 전체를 보는 보스도 벽 너머나 화면 밖에서는 쏘지 않고 다가온다.</summary>
    public bool ShotOpen => self.Def.Rank == DefRank.Normal ? SeenClearly
        : world.Visibility.InView(self.Pos, self.BodyTop * .5f) && world.Nav.ProjectileLineClear(self.Pos, HeroPos);

    /// <summary>주인공을 쫓는 걸음의 배율. 보스(<c>hurry</c>)는 떨어져 있거나 벽을 돌아가야 하면 재촉한다.</summary>
    public float Pace
    {
        get
        {
            if (self.Def.Hurry is not { } hurry) return 1f;
            if (!world.Nav.ProjectileLineClear(self.Pos, HeroPos)) return hurry.SpeedMul;
            return float.Lerp(1f, hurry.SpeedMul, Math.Clamp((DistToHero - hurry.From) / MathF.Max(1f, hurry.Full - hurry.From), 0f, 1f));
        }
    }
    public RandomStream Rng => world.Rng.Ai;
    public SpriteSetDef Sprites => self.Def.Sprites.Def;

    /// <summary>붙은 버프의 그 키 합.</summary>
    public float BuffPct(EnemyStatKey key) => world.Defs.Buffs.Count == 0 ? 0f : self.Buffs.Sum(key, world.Defs.Buffs);

    /// <summary>이 적이 지금 내는 최종 피해(기본 null = 정의 damage).</summary>
    public int FinalDamage(float? baseDamage) =>
        EnemyMath.FinalDamage(baseDamage ?? self.Def.Damage, self.DamageMul, BuffPct(EnemyStatKey.DamagePct), self.EnrageDamageMul);

    /// <summary>능력·패턴 쿨에 <c>attack_cooldown_pct</c>(접두사 + 버프) 반영.</summary>
    public float Cooldown(float cooldown) => EnemyMath.Cooldown(cooldown, self.AffixCooldownPct + BuffPct(EnemyStatKey.AttackCooldownPct));

    /// <summary>주인공에게 피해 요청(나가는 피해 고치기 부품을 거친다). 원인은 기본적으로 적 본체이며 자폭과 돌진은 따로 기록한다.</summary>
    public void HitHero(int amount, Vector2 knockDir = default, float knockDist = 0f, DamageCause cause = DamageCause.Body,
                        DamageFlags extraFlags = DamageFlags.None)
    {
        // 골렘을 노리고 있고 닿을 만하면 골렘이 맞는다(2026-11-18 골렘 도발) — 주인공 피해 요청 대신 골렘 체력
        if (Decoy is { } golem && Vector2.Distance(self.Pos, golem.Pos) <= self.Radius + golem.Radius + 20f)
        {
            Weapons.SummonPattern.Hurt(world, golem, amount);
            return;
        }
        var request = new DamageRequest(EntityId.Hero, self.Id, Faction.Enemy, amount, 0f, 0f, -1, knockDir, knockDist, self.HitFlags | extraFlags, cause);
        var kit = self.Kit;
        foreach (var s in kit.HitModifiers)
            if (kit.Part(self.PhaseIdx, s) is IHitModifierPart m) m.ModifyOutgoing(this, ref request);
        world.Damage.Add(request);
    }

    /// <summary>
    /// 클립 시작. 쿨이 클립 길이보다 짧으면 그 클립만 쿨에 맞춰 빠르게 재생한다(기획 8.1). 신호 <c>EnemyAttack</c>/<c>EnemySpecial</c>.
    /// </summary>
    public void PlayClip(ClipKind clip, float cooldown = 0f, string? pattern = null, bool deferAttackCue = false)
    {
        var rate = self.Def.AnimSpeed > 0f ? self.Def.AnimSpeed : 1f;
        var len = ClipLength(clip) / rate;
        if (cooldown > 0f && len > cooldown) rate *= len / cooldown;
        self.Anim.Play(clip, loop: false, rate);
        if (clip == ClipKind.Attack && !deferAttackCue) world.Presentation.Cue(new CueEvent(world.Tick, CueKind.EnemyAttack, self.Pos, self.Def, self.Id, pattern));
        else if (clip == ClipKind.Attack && pattern is not null) world.Presentation.Cue(new CueEvent(world.Tick, CueKind.EnemyWindup, self.Pos, self.Def, self.Id, pattern));
        else if (clip == ClipKind.Special) world.Presentation.Cue(new CueEvent(world.Tick, CueKind.EnemySpecial, self.Pos, self.Def, self.Id, pattern));
    }

    /// <summary>지금 클립을 한 틱 진행(이벤트 프레임 1부터, 0 = 그림 묶음 값).</summary>
    public AnimStep AdvanceClip(int eventFrame = 0)
    {
        var (frameTime, frames, ev) = ClipInfo(self.Anim.Clip);
        if (frames <= 0 || frameTime <= 0f)
        {
            // 클립이 없는 그림 묶음(합성 정의): 첫 진행에서 이벤트와 끝을 함께 알린다 — 행동이 멈추지 않게
            if (self.Anim.Done) return AnimStep.Finished;
            self.Anim.Done = true;
            return AnimStep.EventFrame | AnimStep.Finished;
        }
        return self.Anim.Advance(World.Dt, frameTime, frames, eventFrame > 0 ? eventFrame : ev);
    }

    /// <summary>클립 길이(초, 배율 전). 클립이 없으면 0.</summary>
    public float ClipLength(ClipKind clip)
    {
        var (frameTime, frames, _) = ClipInfo(clip);
        return frameTime * frames;
    }

    /// <summary>클립의 이벤트 프레임 시각(초, 배율 전 — (event_frame − 1) × 프레임 시간). 없으면 0.</summary>
    public float EventTime(ClipKind clip, int eventFrame = 0)
    {
        var (frameTime, _, ev) = ClipInfo(clip);
        var f = eventFrame > 0 ? eventFrame : ev;
        return f >= 1 ? (f - 1) * frameTime : 0f;
    }

    /// <summary>(프레임 시간, 프레임 수, 이벤트 프레임). 클립이 없으면 (0, 0, 0).</summary>
    public (float FrameTime, int Frames, int EventFrame) ClipInfo(ClipKind clip)
    {
        var set = Sprites;
        var def = set.Clips.Get(clip);
        if (def is null || !def.Sprite.IsBound) return (0f, 0, 0);
        return (def.FrameTime ?? set.FrameTime, def.Sprite.Def.Frames, def.EventFrame ?? 0);
    }
}
