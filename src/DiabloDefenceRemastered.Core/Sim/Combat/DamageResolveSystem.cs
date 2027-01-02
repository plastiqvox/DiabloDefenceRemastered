using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Heroes;

namespace DiabloDefenceRemastered.Core.Sim.Combat;

/// <summary>
/// 단계 12 DamageResolve (WP3, 설계서 5.1): 피해 요청을 넣은 순서대로 한 곳에서 적용하고 큐를 비운다.
/// 적: 대상 없음·죽음·조준 불가(입장·등장 중)면 버림 → 치명(무기 난수, 확률 &gt; 0 일 때만 뽑음) → <see cref="DamageMath.HeroToEnemy"/> → HP·번쩍임·넉백 →
/// <c>HitLanded</c>·피해 숫자·신호 <c>EnemyHit</c>·<c>RunStats.DamageByWeapon[칸]</c> → HP ≤ 0 이면 <c>Dead</c>(<c>KillCause.Damage</c>).
/// 주인공: 판이 끝나 가면 모두 무시, 피격 무적 중이면 무시(신호 없음), <c>--god</c> 면 피해만 0(넉백은 받음) → <c>HeroDamaged</c>·<c>HeroHurt</c>·허리띠 → 0 이하면 <c>Dead</c>·<c>HeroDied</c>.
/// </summary>
public sealed class DamageResolveSystem : ISimSystem
{
    /// <summary>넉백이 걸리는 시간(초). 거리 / 이 값 = 넉백 속도(WP2 가 적분).</summary>
    public const float KnockbackDuration = 0.15f;
    /// <summary>번쩍임 시간(초).</summary>
    public const float HitFlash = 0.1f;
    private const int HeavyHitStop = 2;   // 앱 틱
    /// <summary>죽음 거부로 되살아날 때 체력(최대 × 값)·무적(초) — 2026-11-15 영구 해금.</summary>
    public const float DefianceHeal = 0.4f, DefianceInvuln = 2f;
    /// <summary>받는 넉백 % 하한(기획 4.1).</summary>
    public const float KnockbackTakenFloor = -0.8f;

    public void Tick(World world)
    {
        var requests = world.Damage.Requests;
        var ownFrom = world.Combat.OwnEnemyRequestsFrom;
        for (var i = 0; i < requests.Count; i++)
        {
            ref readonly var r = ref requests[i];
            if (r.Target == EntityId.Hero) ToHero(world, r, bodyHit: i < ownFrom && (r.Flags & DamageFlags.FromHazard) == 0);
            else ToEnemy(world, r);
        }
        world.Damage.Clear();
        world.Combat.OwnEnemyRequestsFrom = int.MaxValue;
    }

    private static void ToEnemy(World world, in DamageRequest r)
    {
        if (!world.Enemies.TryGet(r.Target, out var e) || !e.IsTargetable || e.Faction == r.From) return;
        // 페이즈 전환 무적(WP4 Enemy.InvulnUntilTick — 통합 때 이음): 주인공 피격 무적처럼 요청 전체를 버린다(신호 없음)
        if (world.Tick < e.InvulnUntilTick) return;
        var dir = r.KnockbackDir.LengthSquared() > 1e-6f ? Vector2.Normalize(r.KnockbackDir) : Vector2.Zero;
        if ((r.Flags & DamageFlags.NoDamage) == 0)
        {
            var crit = r.CritChance > 0f && world.Rng.Weapon.Chance(r.CritChance);
            // 버프 방어(우두머리 저항의 오라 armor — 2026-11-14)는 맞는 순간 더한다
            var armor = world.Defs.Buffs.Count == 0 ? e.Armor : e.Armor + e.Buffs.Sum(EnemyStatKey.Armor, world.Defs.Buffs);
            // 발동 패시브 배율(2026-11-15 — 마무리 일격·정복자·낙인·주문 칼날, Procs)
            // 원소(2026-11-18 — 저항·얼음 추가·번개 흔들림, Elements)
            var element = Weapons.Elements.Of(world, r);
            var damage = r.Amount * Weapons.Procs.DamageMul(world, e, r) * Weapons.Elements.DamageMul(world, e, r, element)
                * Enemies.Parts.Captain.Taken(world, e, r);
            // 투사체의 실제 입사 방향을 우선한다. 휘두르거나 기절했을 때는 방패가 열린다.
            var guardBreak = false;
            var critBonus = crit ? world.Hero.Stats[StatKey.CritDamage] : 0f;
            var direct = r.From == Faction.Hero &&
                (r.Flags & (DamageFlags.FromHazard | DamageFlags.Burn | DamageFlags.Poison | DamageFlags.Splash)) == 0;
            var weak = WeakPoint.None;
            if (direct && e.Def.FrontGuard > 0 && !e.GuardBroken && !e.Action.Active && !e.Stunned)
            {
                var source = dir == Vector2.Zero ? MathX.NormalizeOr(world.Hero.Pos - e.Pos, Vector2.Zero) : -dir;
                if (Vector2.Dot(source, e.Facing) >= .5f)
                {
                    // 마지막 한 방까지 막는다. 분사 주문도 작은 타격을 반올림하지 않고 누적한다.
                    if (e.Def.BrokenGuardSprites is not null)
                    {
                        var force = damage * (1f + r.DamagePct) * (crit ? DamageMath.CritBase + MathF.Max(0f, critBonus) : 1f);
                        e.GuardDamage += MathF.Max(0f, force);
                        if (e.GuardDamage >= e.MaxHp * 1.25f)
                        {
                            guardBreak = e.GuardBroken = true;
                            e.React(BodyCue.Break, world.Tick);
                            world.Presentation.Cue(new CueEvent(world.Tick, CueKind.GuardBreak, e.Pos, e.Def, e.Id));
                            e.StunTime = .65f;
                            e.StunFromShock = false;
                            e.Anim.Play(ClipKind.Idle, loop: true);
                        }
                    }
                    if (!guardBreak && damage > 0f)
                    {
                        e.React(BodyCue.Block, world.Tick);
                        world.Presentation.Cue(new CueEvent(world.Tick, CueKind.GuardBlock, e.Pos, e.Def, e.Id));
                    }
                    damage *= 1f - e.Def.FrontGuard;
                }
            }
            var stream = r.From == Faction.Hero && r.Flags == DamageFlags.None && (uint)r.WeaponSlot < WeaponSlots.SlotCount
                         && world.Hero.Weapons[r.WeaponSlot].Def?.Pattern == "stream";
            var applied = stream
                ? DamageMath.StreamToEnemy(damage, r.DamagePct, crit, DamageMath.Round(armor), critBonus, ref e.StreamRemainder)
                : DamageMath.HeroToEnemy(damage, r.DamagePct, crit, DamageMath.Round(armor), critBonus);
            applied = Enemies.Parts.Captain.Hold(world, e, applied);
            e.Hp -= applied;
            bool shatters = r.From == Faction.Hero && r.WeaponSlot >= 0 && r.WeaponSlot < WeaponSlots.SlotCount
                            && world.Hero.Weapons[r.WeaponSlot].Def?.Base.GetValueOrDefault("shatter_kill", 0f) > 0f;   // 블리자드(2026-12-01)
            // 좀비는 처음 쓰러질 때 죽지 않는다. 깨뜨리는 주문은 엎드릴 몸을 남기지 않는다.
            bool toppled = e.Hp <= 0f && !shatters && Enemies.Parts.ZombieMaul.TryTopple(world, e);
            if (applied > 0 && e.Hp > 0 && !toppled)
            {
                if (direct && !stream && applied >= .22f * e.MaxHp && (e.GuardBroken || e.Def.FrontGuard <= 0))
                    e.React(BodyCue.Stagger, world.Tick);
                int stage = e.Hp <= e.MaxHp * .28f ? 2 : e.Hp <= e.MaxHp * .6f ? 1 : 0;
                if (stage > e.DamageStage)
                {
                    e.DamageStage = stage;
                    e.DamageTick = world.Tick;
                }
            }
            if (applied <= 0) weak = WeakPoint.None;
            if (direct && applied > 0 && e.TendrilExposed)
            {
                weak = WeakPoint.Tendril;
                e.TendrilDamage += applied;
                if (e.TendrilDamage >= e.MaxHp * .04f)
                {
                    e.SeverTick = world.Tick;
                    e.SeverPos = e.Pos;
                    e.SeverFacing = e.Facing;
                }
            }
            if (r.From == Faction.Hero) world.RunStats.Hit(world.Hero, r.WeaponSlot, applied, crit, e.Hp <= 0f);
            e.HitFlashTime = HitFlash;
            world.Events.Current.HitLanded.Add(new HitLanded(r.Attacker, e.Id, applied));
            var incoming = dir;
            if (incoming == Vector2.Zero && r.From == Faction.Hero && Vector2.DistanceSquared(e.Pos, world.Hero.Pos) > 1e-6f)
                incoming = Vector2.Normalize(e.Pos - world.Hero.Pos);
            if (direct && applied > 0)
            {
                float share = applied / MathF.Max(1f, e.MaxHp);
                bool blow = (r.Flags & DamageFlags.Heavy) != 0;
                e.Flinch(incoming, stream ? 0f : share, world.Tick, blow);
                // 버티고 선 적에게 꽂힌 큰 한 방에만 아주 짧게 멈춘다. 한 방에 쓰러지는 무리에서는 멈추지 않는다.
                float heavy = e.Def.HeavyHit ?? (e.Def.Rank != DefRank.Normal ? .04f : e.Rank != EnemyRank.Normal ? .15f : float.MaxValue);
                if ((guardBreak || !stream && (share >= heavy || blow && heavy < float.MaxValue)) && world.Tick >= world.Combat.HeavyHitReadyTick)
                {
                    world.Freeze(HeavyHitStop);
                    world.Combat.HeavyHitReadyTick = world.Tick + MathX.SecondsToTicks(.5f, World.Dt);
                }
            }
            world.Presentation.Damage(new DamageNumber(world.Tick, e.Id, e.Pos, applied, crit, false)
            {
                Impact = HitImpact.Direct(r, incoming, e.BodyTop, e.Radius, element, e.Def.Bleeds),
                GuardBreak = guardBreak,
                WeakPoint = weak,
                WeakOffset = weak == WeakPoint.Tendril ? new Vector2(13, -96) : default,
                FissureHitRadius = applied > 0 && (r.Flags & DamageFlags.FromHazard) != 0 &&
                    (uint)r.WeaponSlot < WeaponSlots.SlotCount && world.Hero.Weapons[r.WeaponSlot].Def?.Pattern == "meteor"
                    ? e.Radius : 0f
            });
            var cue = weak switch
            {
                WeakPoint.Tendril => e.TendrilBroken ? CueKind.TendrilSever : CueKind.TendrilHit,
                _ => e.InEgg ? CueKind.EggHit : CueKind.EnemyHit
            };
            // 불장판 첫 접촉은 들려주고, 불이 붙은 동안 장판과 연소 틱이 피격음을 번갈아 내지 않게 한다.
            // BurnTime은 아래 Elements.OnHit에서 갱신된다.
            bool fireTick = (r.Flags & DamageFlags.Burn) != 0 ||
                (element == Element.Fire && (r.Flags & DamageFlags.FromHazard) != 0 && e.BurnTime > 0f);
            // 이 타격으로 알이 터지면 DeathHooks의 EggBurst가 소리를 낸다.
            if (applied > 0 && !fireTick && !(e.InEgg && e.Hp <= 0f))
            {
                // 인페르노는 0.02초마다 직격한다. 마지막 접촉부터 0.45초가 지나야 다시 울린다.
                // 약점 타격·절단과 다른 주문의 직격은 따로 들려준다.
                if (!stream || cue is not (CueKind.EnemyHit or CueKind.EggHit) || world.Tick >= e.StreamHitSoundReadyTick)
                    world.Presentation.Cue(new CueEvent(world.Tick, cue, e.Pos, e.Def, e.Id));
                if (stream) e.StreamHitSoundReadyTick = world.Tick + MathX.SecondsToTicks(.45f, World.Dt);
            }
            if (r.WeaponSlot >= 0 && r.WeaponSlot < world.RunStats.DamageByWeapon.Length) world.RunStats.DamageByWeapon[r.WeaponSlot] += applied;
            if ((r.Flags & DamageFlags.Splash) == 0)
            {
                Weapons.Procs.OnHit(world, e, r);   // 무기 CC·원소 교차(2026-12-03 재편)
                Weapons.Elements.OnHit(world, e, r, element);   // 탐·감전 기절·냉기 얼음(2026-11-18)
            }
            if (e.Hp <= 0f)
            {
                e.Hp = 0f;
                e.Dead = true;
                e.KillCause = KillCause.Damage;
                e.KilledBy = r.Attacker;
                e.KillingElement = element;
                if (shatters) e.ShatterKill = true;
                // 시체(2026-11-18 네크로맨서 시체 폭발): 죽은 자리·최대 체력. 얼어 깨지거나 타 죽은 몸은 남지 않는다
                // (2026-11-30 사용자 "얼음 깨짐과 탄 시체는 시체 폭발·포이즌 익스플로전이 안 되게" — 그림에 시체가 없거나 숯인데 터지면 어색)
                if (e.DeathMark == Contracts.DeathMark.None)
                {
                    var corpses = world.Combat.Corpses;
                    if (corpses.Count >= Progression.CombatState.CorpseCap) corpses.RemoveAt(0);
                    corpses.Add((e.Pos, e.MaxHp));
                }
                if (r.From == Faction.Hero) Weapons.Procs.OnKill(world, e);   // 마나 흡수·불씨 터짐·산산조각(2026-12-03)
            }
        }
        if (r.KnockbackDist > 0f && dir != Vector2.Zero && (e.Immunities & Immunity.Knockback) == 0)
        {
            var dist = r.KnockbackDist * MathF.Max(0f, 1f - e.KnockbackResist);
            if (dist > 0f)
            {
                e.KnockbackVel = dir * (dist / KnockbackDuration);
                e.KnockbackTime = KnockbackDuration;
            }
        }
    }

    /// <summary>프로스트 실드로 막은 공격의 넉백 비율.</summary>
    private const float HeldKnockback = 0.35f;

    /// <summary>주인공이 최대 체력의 이만큼을 한 번에 잃으면 큰 피격이다. 그때 멈추는 앱 틱.</summary>
    private const float HeroHeavyHit = .10f, HeroGraveHit = .20f;
    private const int HeroHeavyStop = 3, HeroGraveStop = 4;

    private static void ToHero(World world, in DamageRequest r, bool bodyHit)
    {
        var hero = world.Hero;
        if (world.Outcome != RunOutcome.Running || hero.Dead || r.From == Faction.Hero) return;
        // 보스 묶음 B(6.20 ⑱): 대시 무적 동안은 피해·넉백을 모두 버린다(장판·몸·폭발 — 탄은 HitHero 가 판정부터 하지 않음). IgnoreInvuln 만 지나간다
        if (hero.BlinkInvulnTime > 0f && (r.Flags & DamageFlags.IgnoreInvuln) == 0)
        {
            if (r.Amount > 0f && (r.Flags & DamageFlags.NoDamage) == 0) world.RunStats.Dodge(hero);
            return;
        }
        var dir = r.KnockbackDir.LengthSquared() > 1e-6f ? Vector2.Normalize(r.KnockbackDir) : Vector2.Zero;
        var held = false;
        if ((r.Flags & DamageFlags.NoDamage) == 0)
        {
            if (hero.InvulnTime > 0f && (r.Flags & DamageFlags.IgnoreInvuln) == 0) return;
            var incoming = dir;
            if (incoming == Vector2.Zero && world.Enemies.TryGet(r.Attacker, out var source) && Vector2.DistanceSquared(hero.Pos, source.Pos) > 1e-6f)
                incoming = Vector2.Normalize(hero.Pos - source.Pos);
            // 프로스트 실드(2026-12-24): 막은 공격은 피해만 조금 새고 붙잡기·냉기·저주·움찔·피격음은 없다
            held = Weapons.HeroGuard.TryHold(world, r, -incoming, out var leak);
            // 위큰·디크레피파이(저주 — 2026-11-18): 저주 걸린 적이 주는 피해 감소
            var incomingDamage = r.Amount * Weapons.Elements.EnemyDamageMul(world, r) * leak;
            var reduction = Math.Clamp(hero.Stats[StatKey.DamageReduction], 0f, 0.9f);
            if (!world.Options.God && reduction > 0f && incomingDamage > 0f)
            {
                // 감면량의 소수 부분만 이월한다. 방어력과 최소 피해 처리는 기존 순서대로 둔다.
                var saved = incomingDamage * reduction + hero.ReductionCarry;
                var whole = MathF.Floor(saved + 1e-5f);
                hero.ReductionCarry = MathF.Max(0f, saved - whole);
                incomingDamage -= whole;
            }
            var applied = world.Options.God ? 0 : DamageMath.ToHero(DamageMath.Round(incomingDamage), DamageMath.Round(hero.Stats[StatKey.Armor] - (hero.AuraArmorTime > 0f ? hero.AuraArmorDown : 0f)));   // 컨빅션 오라(2026-11-18)
            // 마나 실드(2026-11-15 패시브): 피해 중 mana_shield 비율(상한 0.8)을 남은 마나로 대신 받음 — 마나를 쓴 것이라 회복 대기도 처음부터
            var shield = MathF.Min(0.8f, hero.Stats[StatKey.ManaShield]);
            if (shield > 0f && applied > 0 && hero.Mana >= 1f)
            {
                var absorbed = (int)MathF.Min(MathF.Floor(applied * shield), MathF.Floor(hero.Mana));
                if (absorbed > 0)
                {
                    applied -= absorbed;
                    hero.Mana -= absorbed;
                    hero.ManaIdle = 0f;
                }
            }
            applied = Weapons.Procs.AbsorbShield(hero, applied);   // 수호자 보호막(2026-11-15)
            hero.Hp -= applied;
            // 방어·마나 실드·보호막을 모두 거친 피해만 점화 중인 한 곳에 귀속한다.
            if (hero.Hp > 0f && world.KindlingLamp is { } lamp && Lantern.LampRules(world) is { KindleHealPct: > 0f })
                lamp.KindleDamage += applied;
            if (applied > 0 && !held && (r.Flags & DamageFlags.Grab) != 0)
            {
                hero.GrabTime = 1.1f;
                world.Presentation.Cue(new CueEvent(world.Tick, CueKind.ZombieGrab, hero.Pos, null, r.Attacker, world.Enemies.Get(r.Attacker) is { } grip && Enemies.Parts.ArkenKing.Is(grip) ? "tendril" : null));
            }
            hero.InvulnTime = world.Defs.Rules.Hero?.InvulnAfterHit ?? 0.25f;
            if (!held) hero.HitFlashTime = HitFlash;
            // 냉기 강화(2026-11-14, 기획 9.3): 들어간 피해에만 — 피격 무적으로 버린 요청은 둔화도 없다
            if (!held && (r.Flags & DamageFlags.Chill) != 0 && world.Defs.Rules.Hero?.Chill is { } chill) hero.ChillTime = MathF.Max(hero.ChillTime, chill.Duration);
            // 저주받은(2026-11-18): 맞으면 앰플리파이 데미지 — 다시 맞으면 시간만 새로(그림은 처음부터)
            if (!held && (r.Flags & DamageFlags.Amplify) != 0 && applied > 0)
            {
                if (hero.AmplifyTime <= 0f) hero.AmplifyTick = world.Tick;
                hero.AmplifyTime = Weapons.Elements.HeroAmplifyTime;
            }
            world.RunStats.DamageTaken += applied;
            if (applied > 0) world.RunStats.SafeTicks = 0;
            world.Events.Current.HeroDamaged.Add(new HeroDamaged(r.Attacker, applied, (int)MathF.Ceiling(MathF.Max(0f, hero.Hp))));
            world.Events.Current.HitLanded.Add(new HitLanded(r.Attacker, EntityId.Hero, applied));
            if (applied > 0 && !held && hero.Hp > 0 && (r.Flags & (DamageFlags.Burn | DamageFlags.Poison)) == 0)
            {
                hero.RecoilTick = world.Tick;
                hero.RecoilDir = incoming == Vector2.Zero ? -hero.Facing : incoming;
                hero.RecoilFacing = hero.Facing;
                // 조작은 뺏지 않는다. 크게 맞은 순간만 아주 짧게 멈추고 상체를 크게 젖혀, 맞은 줄 모르고 지나가지 않게 한다.
                float share = applied / MathF.Max(1f, hero.MaxHp);
                hero.RecoilHeavy = share >= HeroHeavyHit && (r.Flags & DamageFlags.FromHazard) == 0;
                if (hero.RecoilHeavy && world.Tick >= world.Combat.HeroHitReadyTick)
                {
                    world.Freeze(share >= HeroGraveHit ? HeroGraveStop : HeroHeavyStop);
                    world.Combat.HeroHitReadyTick = world.Tick + MathX.SecondsToTicks(.6f, World.Dt);
                }
            }
            var element = (r.Flags & (DamageFlags.Chill | DamageFlags.Cold)) != 0 ? Element.Cold : Element.Magic;
            world.Presentation.Damage(new DamageNumber(world.Tick, EntityId.Hero, hero.Pos, applied, false, true)
            {
                Impact = HitImpact.Direct(r, incoming, world.HeroClass?.Sprites.Def?.BodyHeight ?? 0f, hero.Radius, element, true)
            });
            if (!held) world.Presentation.Cue(new CueEvent(world.Tick, CueKind.HeroHurt, hero.Pos, null));
            if (bodyHit) CountHiddenHit(world, r.Attacker);
            Weapons.Procs.OnHeroHurt(world);   // 수호자: 30% 아래로 내려오면 보호막
            // 사망 연출이나 죽음 거부 이후까지 점화 안내와 이전 생의 회복량이 남지 않는다.
            if (hero.Hp <= 0f)
            {
                world.KindlingLamp = null;
                foreach (var pending in world.Lamps) pending.KindleDamage = 0;
            }
            // 죽음 거부(2026-11-15 영구 해금): 하나 쓰고 최대 체력의 DefianceHeal 로 되살아나 잠시 무적
            if (hero.Hp <= 0f && world.RunStats.DeathDefiance > 0)
            {
                world.RunStats.DeathDefiance--;
                hero.Hp = 0f;
                world.ApplyHealing(MathF.Max(1f, hero.MaxHp * DefianceHeal));
                hero.InvulnTime = MathF.Max(hero.InvulnTime, DefianceInvuln);
                world.Presentation.Cue(new CueEvent(world.Tick, CueKind.DeathDefiance, hero.Pos, null));
                return;
            }
            if (hero.Hp <= 0f)
            {
                hero.Hp = 0f;
                hero.Dead = true;
                var killer = world.Enemies.TryGet(r.Attacker, out var by) ? by.Def : null;
                world.FatalEnemy = killer?.Name;
                world.FatalEnemyId = killer?.Id;
                world.FatalCause = r.Cause;
                hero.Intent = MoveIntent.Hold;
                hero.Anim.Play(ClipKind.Die, loop: false);
                world.Presentation.Cue(new CueEvent(world.Tick, CueKind.HeroDied, hero.Pos, null));
                return;
            }
        }
        if (r.KnockbackDist > 0f && dir != Vector2.Zero && hero.HaulTime <= 0f)
        {
            var dist = r.KnockbackDist * (1f + MathF.Max(KnockbackTakenFloor, hero.Stats[StatKey.KnockbackTakenPct])) * (held ? HeldKnockback : 1f);
            if (dist > 0f)
            {
                hero.KnockbackVel = dir * (dist / KnockbackDuration);
                hero.KnockbackTime = KnockbackDuration;
            }
        }
    }

    /// <summary>
    /// 공정성 <c>hidden_hits</c>(10.1): 적 본체(근접·자폭·돌진 — WP3 의 투사체·장판·예고가 넣은 요청이 아닌 것, 중간 보스·보스 제외)가 때린 순간
    /// <c>FogMath.EnemyAlpha</c> 가 0 이면 +1. 요청에 원인 칸이 없어 "이번 틱 Projectiles 단계 전에 들어온 요청" 으로 가른다(WP1g 요청 — 13장 WP3 기록).
    /// </summary>
    private static void CountHiddenHit(World world, EntityId attacker)
    {
        if (!world.Visibility.Enabled || !world.Enemies.TryGet(attacker, out var e) || e.Def.Rank != DefRank.Normal) return;
        if (FogMath.EnemyAlpha(world, e, world.Tick) <= 0f) world.Fairness.HiddenHits++;
    }
}
