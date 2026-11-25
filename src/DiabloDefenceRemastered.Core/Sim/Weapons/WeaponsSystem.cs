using DiabloDefenceRemastered.Core.Sim.Heroes;

namespace DiabloDefenceRemastered.Core.Sim.Weapons;

/// <summary>
/// 단계 9 Weapons (WP3, 설계서 5.3): 칸마다 패턴 <c>Tick</c>(간격 발사·궤도) → 쿨다운 줄이기(궤도는 켜진 동안 멈춤) → 0 이 되면 <c>Fire</c>.
/// 쏘면 쿨다운 += 최종 쿨다운(레벨 표 null 이면 다시 쏘지 않음), 쏘지 못하면(유도형 대상 없음) 0 에서 기다린다.
/// 발동 한 번에 신호 <c>WeaponFired</c> 하나(여러 발이어도), 서 있으면 무기 <c>cast_clip</c> 재생(재생 중이면 그대로).
/// 주인공이 죽었거나 판이 끝나 가면 쏘지 않는다.
/// <para>2026-11-15 키로 쓰는 주문(<see cref="WeaponDef.Active"/>)·마나(기력 방식): 맨 앞에서 마나 회복(마지막으로 쓴 뒤 <c>mana_delay</c> 초 지나면 초당 <c>mana_regen</c>).
/// active 칸은 쿨이 차도 저절로 쏘지 않고, 그 칸의 주문 키(<see cref="SpellIndex"/>)가 눌렸고 쿨이 끝났고 마나가 비용 이상일 때만 쏜다 — 쏘면 마나를 내고 회복 대기를 0 으로.</para>
/// </summary>
public sealed class WeaponsSystem : ISimSystem
{
    private readonly TargetLockSystem _target = new();   // 대상 잡기(2026-11-15) — 한 단계 = 시스템 하나라 무기 단계 안에서 먼저

    public static readonly CommandButtons[] SpellButtons = [CommandButtons.Spell1, CommandButtons.Spell2, CommandButtons.Spell3, CommandButtons.Spell4];

    public void Tick(World world)
    {
        _target.Tick(world);
        var hero = world.Hero;
        if (hero.Dead || world.Outcome != RunOutcome.Running) return;
        Lantern.Tick(world);   // 방 등불 — 켜기·끄기·버프 영역(2026-11-21, 버프가 바뀌면 바로 아래 능력치 다시 계산)
        Procs.Tick(world);   // 발동 패시브 시간·예약 피해(2026-11-15) — 무기 단계 맨 앞, 같은 틱 DamageResolve 가 처리
        var state = world.Combat;
        if (state.StatsDirty) HeroStats.Recompute(world);
        RegenMana(world, hero);
        var surge = state.SurgeTicks > 0 ? state.SurgePct : 0f;
        for (var i = 0; i < WeaponSlots.SlotCount; i++)
        {
            ref var slot = ref hero.Weapons[i];
            if (slot.Def is not { } def) continue;
            var pattern = FirePatterns.Of(def);
            var stats = WeaponStats.Resolve(def, slot.Level, hero.Stats, pattern, surge, WeaponStats.AutoMul(world, def, slot.Level));
            pattern.Tick(world, i, ref slot, stats);
            if (def.Active)
            {
                CastActive(world, hero, i, ref slot, def, pattern, stats);
                continue;
            }
            if (pattern.HoldsCooldownWhileActive && slot.Pattern.Active) continue;
            if (float.IsPositiveInfinity(slot.Cooldown)) continue;
            slot.Cooldown -= World.Dt;
            if (slot.Cooldown > 1e-5f) continue;
            slot.Pattern.Counter = 0;
            if (!pattern.Fire(world, i, ref slot, stats))
            {
                slot.Cooldown = 0f;
                continue;
            }
            slot.Cooldown = stats.HasCooldown ? MathF.Max(0f, slot.Cooldown) + stats.Cooldown : float.PositiveInfinity;
            Fired(world, hero, def);
        }
    }

    /// <summary>
    /// HUD 쿨 덮개(2026-11-15 사용자 결정 "자동 스킬들도 쿨타임 도는 거 보여줘"): 칸 <paramref name="i"/> 의 남은 쿨 / 지금 쿨(0..1).
    /// 빈 칸·쿨 없음(상시)·켜져 있는 동안 쿨을 멈추는 패턴(회전 구체·가디언)이 켜져 있으면 0. 저장 모양을 늘리지 않으려 칸에 전체 쿨을 두지 않고 그때 계산한다.
    /// </summary>
    public static float CooldownRatio(World world, int i)
    {
        var hero = world.Hero;
        ref readonly var slot = ref hero.Weapons[i];
        if (slot.Def is not { } def || slot.Cooldown <= 1e-5f || float.IsPositiveInfinity(slot.Cooldown)) return 0f;
        var pattern = FirePatterns.Of(def);
        if (pattern.HoldsCooldownWhileActive && slot.Pattern.Active) return 0f;
        var state = world.Combat;
        var stats = WeaponStats.Resolve(def, slot.Level, hero.Stats, pattern, state.SurgeTicks > 0 ? state.SurgePct : 0f);
        return stats.HasCooldown && stats.Cooldown > 0f ? Math.Clamp(slot.Cooldown / stats.Cooldown, 0f, 1f) : 0f;
    }

    private static void Fired(World world, Hero hero, WeaponDef def)
    {
        world.Presentation.Cue(new CueEvent(world.Tick, CueKind.WeaponFired, hero.Pos, def));
        // 시전 동작은 키 주문만(2026-11-17 사용자 결정): 자동 무기까지 틀면 쉬지 않고 쏘는 동안 몸이 늘 불·번개 시전 그림에 싸여 보였다(인페르노 — 원작도 직접 쓴 주문만)
        if (def.Active && hero.Intent.Kind == MoveKind.Hold && !(hero.Anim.Clip == def.CastClip && !hero.Anim.Done)) hero.Anim.Play(def.CastClip, loop: false);
    }

    private static void RegenMana(World world, Hero hero)
    {
        var max = hero.Stats[StatKey.MaxMana];
        if (max <= 0f) return;
        hero.ManaIdle += World.Dt;
        var delay = world.Defs.Rules.Hero?.ManaDelay ?? 0.6f;
        if (hero.ManaIdle >= delay && !world.CombatOver) hero.Mana = MathF.Min(max, hero.Mana + MathF.Max(0f, hero.Stats[StatKey.ManaRegen]) * World.Dt);
    }

    /// <summary>
    /// 칸 <paramref name="slot"/> 의 키 자리(0~3 = Q W E R — 무기 칸 순서에서 몇 번째 스킬인가). 4 번째 넘으면 −1(키 없음).
    /// 2026-11-25 사용자 "자동 스킬 슬롯 빼고 QWER 에 할당": 자동 무기도 자리를 하나 차지한다(그 키는 쓰지 않고 그 칸은 저절로 쏨).
    /// </summary>
    public static int SpellIndex(Hero hero, int slot)
    {
        var n = 0;
        for (var i = 0; i < slot; i++) if (!hero.Weapons[i].IsEmpty) n++;
        return n < SpellButtons.Length ? n : -1;
    }

    /// <summary>지금 쓸 수 있나(쿨 끝·마나 충분) — HUD 칸 흐리게·자동 조작 판단.</summary>
    public static bool CanCast(Hero hero, in WeaponSlot slot) =>
        slot.Def is { Active: true } def && slot.Cooldown <= 1e-5f && hero.Mana + 1e-4f >= def.ManaCost;

    private static void CastActive(World world, Hero hero, int i, ref WeaponSlot slot, WeaponDef def, IFirePattern pattern, in WeaponStats stats)
    {
        if (slot.Cooldown > 0f && !float.IsPositiveInfinity(slot.Cooldown)) slot.Cooldown = MathF.Max(0f, slot.Cooldown - World.Dt);
        // 시전 중인 칸(2026-11-15 CastTime): 끝나는 틱에 쏜다
        if (hero.SpellCastSlot == i)
        {
            hero.SpellCast -= World.Dt;
            if (hero.SpellCast > 1e-5f) return;
            hero.SpellCast = 0f;
            hero.SpellCastSlot = -1;
            Release(world, hero, i, ref slot, def, pattern, stats);
            return;
        }
        var key = SpellIndex(hero, i);
        // 마나 집계(2026-11-21 — ROOM mana_short): 키를 누르든 말든, 쿨이 끝났고 다른 시전이 없는 칸 틱 중 마나가 모자란 틱
        var idle = hero.SpellCastSlot < 0 && hero.BlinkCast <= 0f && slot.Cooldown <= 1e-5f;
        if (idle && key >= 0)
        {
            world.Combat.KeyReadyTicks++;
            if (!CanCast(hero, slot)) world.Combat.KeyManaShortTicks++;
        }
        if (key < 0 || (world.Command.Buttons & SpellButtons[key]) == 0) return;
        // 다른 주문 시전·순간이동 시전 중에는 새로 시작하지 않는다
        if (!idle || !CanCast(hero, slot)) return;
        world.Combat.KeyCasts++;
        // 누른 틱에 마나·쿨을 낸다(시전 중 다시 누르기·다른 칸과 겹치기 방지)
        hero.Mana -= def.ManaCost;
        hero.ManaIdle = 0f;
        slot.Cooldown = stats.HasCooldown ? stats.Cooldown : 0f;
        if (def.CastTime <= 0f)
        {
            Release(world, hero, i, ref slot, def, pattern, stats);
            return;
        }
        hero.SpellCast = hero.SpellCastTotal = def.CastTime;
        hero.SpellCastSlot = i;
        hero.Anim.Play(def.CastClip, loop: false);
    }

    /// <summary>시전이 끝나 쏜다. 쏠 대상이 없어 못 쏘면(유도형 등) 낸 마나·쿨을 돌려준다.</summary>
    private static void Release(World world, Hero hero, int i, ref WeaponSlot slot, WeaponDef def, IFirePattern pattern, in WeaponStats stats)
    {
        slot.Pattern.Counter = 0;
        if (!pattern.Fire(world, i, ref slot, stats))
        {
            hero.Mana = MathF.Min(MathF.Max(0f, hero.Stats[StatKey.MaxMana]), hero.Mana + def.ManaCost);
            slot.Cooldown = 0f;
            return;
        }
        Procs.OnSpellCast(world);   // 주문 칼날 창
        Fired(world, hero, def);
    }

    /// <summary>시전을 끊는다(순간이동 — 2026-11-15). 낸 마나·쿨은 돌려주지 않는다.</summary>
    public static void CancelCast(Hero hero)
    {
        hero.SpellCast = 0f;
        hero.SpellCastSlot = -1;
    }
}
