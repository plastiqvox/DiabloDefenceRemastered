using DiabloDefenceRemastered.Core.Sim.Heroes;

namespace DiabloDefenceRemastered.Core.Sim.Weapons;

/// <summary>
/// 단계 9 Weapons (WP3, 설계서 5.3): 칸마다 패턴 <c>Tick</c>(간격 발사·궤도) → 쿨다운 줄이기(궤도·포탑은 켜진 동안 멈춤) → 키를 누르면 <c>Fire</c>.
/// 발동 한 번에 신호 <c>WeaponFired</c> 하나(여러 발이어도), 서 있으면 무기 <c>cast_clip</c> 재생(재생 중이면 그대로).
/// 주인공이 죽었거나 판이 끝나 가면 쏘지 않는다.
/// <para>2026-11-15 키 주문·마나(기력 방식): 맨 앞에서 마나 회복(마지막으로 쓴 뒤 <c>mana_delay</c> 초 지나면 초당 <c>mana_regen</c>).
/// 칸은 쿨이 차도 저절로 쏘지 않고, 그 칸의 주문 키(<see cref="SpellIndex"/>)가 눌렸고 쿨이 끝났고 마나가 비용 이상일 때만 쏜다 — 쏘면 마나를 내고 회복 대기를 0 으로.
/// 2026-11-29 사용자 "자동스킬 없애고": 저절로 쏘던 자동 무기를 없애 모든 무기가 이 길로 쏜다.</para>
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
        if (hero.Stats[StatKey.ManaReserve] > 0f && hero.ChannelSlot < 0 && hero.SpellCastSlot < 0)
            hero.ReserveTicks = Math.Min(WeaponStats.ReserveDelay, hero.ReserveTicks + 1);
        else hero.ReserveTicks = 0;
        RegenMana(world, hero);
        var surge = state.SurgeTicks > 0 ? state.SurgePct : 0f;
        for (var i = 0; i < WeaponSlots.SlotCount; i++)
        {
            ref var slot = ref hero.Weapons[i];
            if (slot.Def is not { } def) continue;
            var pattern = FirePatterns.Of(def);
            var stats = WeaponStats.Resolve(def, slot.Level, hero.Stats, pattern, surge);
            pattern.Tick(world, i, ref slot, stats);
            if (def.Guard) HeroGuard.Press(world, hero, i, ref slot, def, pattern, stats);
            else if (def.Strike) HeroStrike.Press(world, hero, i, ref slot, def, pattern, stats);
            else CastActive(world, hero, i, ref slot, def, pattern, stats);
        }
    }

    /// <summary>
    /// HUD 쿨 덮개(2026-11-15): 칸 <paramref name="i"/> 의 남은 쿨 / 지금 쿨(0..1).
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
        var duration = stats.Channel && slot.Pattern.Timer > 0f ? slot.Pattern.Timer : stats.Cooldown;
        return duration > 0f ? Math.Clamp(slot.Cooldown / duration, 0f, 1f) : 0f;
    }

    /// <summary>
    /// HUD 지속 테(2026-12-24 사용자 "시전하면 지속되는 스킬은 테두리에 노란색이 생기면서 사라지게"): 칸 <paramref name="i"/> 의 주문이 지금 이어지고 있으면 남은 시간 / 전체 시간(1 → 0), 아니면 0.
    /// </summary>
    public static float ActiveRatio(World world, int i)
    {
        var hero = world.Hero;
        ref readonly var slot = ref hero.Weapons[i];
        if (slot.Def is not { } def || hero.Dead) return 0f;
        var pattern = FirePatterns.Of(def);
        return Math.Clamp(pattern.ActiveRatio(world, i, slot, WeaponStats.Resolve(def, slot.Level, hero.Stats, pattern)), 0f, 1f);
    }

    private static void Fired(World world, Hero hero, WeaponDef def, int level)
    {
        world.RunStats.Cast(def, level);
        world.Presentation.Cue(new CueEvent(world.Tick, CueKind.WeaponFired, hero.Pos, def));
        if (hero.Intent.Kind == MoveKind.Hold && !(hero.Anim.Clip == def.CastClip && !hero.Anim.Done)) hero.Anim.Play(def.CastClip, loop: false);
        hero.CastAnimSpell = def;   // 같은 동작이 이어 재생 중이어도 원소는 방금 쏜 주문(그리기 — Particles.CastElement)
        hero.CastReleaseTick = world.Tick;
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
    /// </summary>
    public static int SpellIndex(Hero hero, int slot)
    {
        var n = 0;
        for (var i = 0; i < slot; i++) if (!hero.Weapons[i].IsEmpty) n++;
        return n < SpellButtons.Length ? n : -1;
    }

    /// <summary>지금 쓸 수 있나(쿨 끝·마나 충분·얼음 검에 잠기지 않음) — 자동 조작 판단.</summary>
    public static bool CanCast(Hero hero, in WeaponSlot slot) =>
        slot.Def is { } def && slot.Cooldown <= 1e-5f && !HeroStrike.Locks(hero, slot) && (HeroStrike.Left(slot) > 0 || hero.Mana + 1e-4f >= WeaponStats.NextManaCost(def, hero));   // 검을 든 동안 휘두르기는 공짜

    private static void CastActive(World world, Hero hero, int i, ref WeaponSlot slot, WeaponDef def, IFirePattern pattern, in WeaponStats stats)
    {
        // 궤도·포탑은 켜진 동안 쿨을 멈춘다(꺼진 뒤부터 셈 — 예전 자동 무기와 같은 수치 뜻)
        if (slot.Cooldown > 0f && !float.IsPositiveInfinity(slot.Cooldown) && !(pattern.HoldsCooldownWhileActive && slot.Pattern.Active))
            slot.Cooldown = MathF.Max(0f, slot.Cooldown - World.Dt);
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
        if (stats.Channel && hero.ChannelSlot == i)
        {
            Channeling(world, hero, i, ref slot, key, stats);
            return;
        }
        // 마나 집계(2026-11-21 — ROOM mana_short): 키를 누르든 말든, 쿨이 끝났고 다른 시전이 없는 칸 틱 중 마나가 모자란 틱
        // 궤도·포탑이 켜져 있는 동안은 다시 쓰지 않는다(2026-11-29 키 주문이 되며 — 상시 궤도를 다시 누르면 구체가 새로 생겨 적별 맞음 간격이 풀렸다)
        var idle = hero.SpellCastSlot < 0 && hero.ChannelSlot < 0 && hero.DashTime <= 0f && !HeroStrike.Locks(hero, slot) && !HeroStrike.Swinging(hero) && slot.Cooldown <= 1e-5f && !(pattern.HoldsCooldownWhileActive && slot.Pattern.Active);
        if (idle && key >= 0)
        {
            world.Combat.KeyReadyTicks++;
            if (!CanCast(hero, slot)) world.Combat.KeyManaShortTicks++;
        }
        if (key < 0 || (world.Command.Buttons & SpellButtons[key]) == 0) return;
        // 다른 주문 시전·회피 중이거나 얼음 검을 들었으면 새로 시작하지 않는다
        if (!idle) return;
        if (!CanCast(hero, slot))
        {
            world.Presentation.Cue(new CueEvent(world.Tick, CueKind.ManaShort, hero.Pos, def));
            return;
        }
        if (pattern is TeleportPattern && !TeleportPattern.CanStart(world, world.Command.Move)) return;
        HeroStrike.End(hero);   // 휘두른 뒤 마무리 자세는 다음 주문이 끊는다
        world.Combat.KeyCasts++;
        // 누른 틱에 마나·스태미나와 쿨을 낸다(시전 중 다시 누르기·다른 칸과 겹치기 방지)
        var mana = WeaponStats.NextManaCost(def, hero);
        hero.Mana -= mana;
        hero.SpellManaPaid = stats.Channel ? 0f : mana;
        hero.ReserveTicks = 0;
        hero.SpellStaminaPaid = HeroBlink.SpendForCast(world, def.ManaCost);
        hero.ManaIdle = 0f;
        if (stats.Channel)
        {
            hero.SpellStaminaPaid = 0f;   // 채널은 즉시 시작하며 유지 중에는 마나만 소모한다.
            // 채널 시작: 쿨은 멈출 때(떼거나 마나 부족) 돈다. 첫 조준 = 무기 조준(가까운 적, 없으면 바라보는 쪽)
            hero.ChannelSlot = i;
            hero.ChannelMoveMul = stats.ChannelMoveMul;
            slot.Cooldown = 0f;
            slot.Pattern.Counter = 0;
            slot.Pattern.BurstTimer = 0f;
            var point = Targetings.FacingPoint(world, hero.Pos, 1f);
            FirePatterns.TargetingOf(def)?.Aim(world, hero.Pos, 0, out point, out _);
            var dir = FirePatterns.Dir(hero.Pos, point, hero.Facing);
            slot.Pattern.Angle = MathF.Atan2(dir.Y, dir.X);
            slot.Pattern.Active = true;
            hero.SpellCastTotal = 0f;   // 단계 시전 그림의 발사 시각(채널은 곧바로)
            Fired(world, hero, def, slot.Level);
            return;
        }
        slot.Cooldown = stats.HasCooldown ? stats.Cooldown : 0f;
        if (def.CastTime <= 0f)
        {
            hero.SpellCastTotal = 0f;   // 단계 시전 그림은 발사 프레임부터(2026-12-03)
            Release(world, hero, i, ref slot, def, pattern, stats);
            return;
        }
        var duration = WeaponStats.CastTime(def, hero.Stats);
        if (duration < def.CastTime)
        {
            var exact = MathF.Max(1f, duration * World.TicksPerSecond) - slot.CastTickCredit;
            var ticks = MathF.Max(1f, MathF.Ceiling(exact - 1e-5f));
            slot.CastTickCredit = MathF.Max(0f, ticks - exact);
            duration = ticks * World.Dt;
        }
        hero.SpellCast = hero.SpellCastTotal = duration;
        hero.SpellCastSlot = i;
        hero.Anim.Play(def.CastClip, loop: false);
        hero.CastAnimSpell = def;
    }

    /// <summary>시전이 끝나 쏜다. 쏠 대상이 없어 못 쏘면(유도형 등) 낸 마나·스태미나와 쿨을 돌려준다.</summary>
    private static void Release(World world, Hero hero, int i, ref WeaponSlot slot, WeaponDef def, IFirePattern pattern, in WeaponStats stats)
    {
        slot.Pattern.Counter = 0;
        var paid = hero.SpellStaminaPaid;
        var mana = hero.SpellManaPaid;
        hero.SpellManaPaid = 0f;
        hero.SpellStaminaPaid = 0f;
        if (!pattern.Fire(world, i, ref slot, stats))
        {
            if (paid > 0f) hero.Stamina = MathF.Min(HeroBlink.MaxStamina(world), hero.Stamina + paid);
            hero.Mana = MathF.Min(MathF.Max(0f, hero.Stats[StatKey.MaxMana]), hero.Mana + mana);
            slot.Cooldown = 0f;
            return;
        }
        Fired(world, hero, def, slot.Level);
    }

    /// <summary>
    /// 채널 유지(2026-12-02): 키를 누르고 있고 마나가 초당 비용만큼 있으면 마나를 내고 계속(쏘기는 패턴 Tick), 아니면 멈추고 쿨을 돌린다.
    /// 회피가 시작되면 끊는다.
    /// </summary>
    private static void Channeling(World world, Hero hero, int i, ref WeaponSlot slot, int key, in WeaponStats stats)
    {
        var held = key >= 0 && (world.Command.Buttons & SpellButtons[key]) != 0;
        var drain = stats.ManaPerSec * World.Dt;
        if (!held || hero.DashTime > 0f || hero.Mana + 1e-4f < drain)
        {
            StopChannel(hero, ref slot, stats);
            // 마나가 바닥나면 한두 발만 쏘고 다시 끊기는 일을 막는다. 직접 떼면 기존의 짧은 쿨을 쓴다.
            if (held && hero.DashTime <= 0f && slot.Def!.Base.TryGetValue("depleted_cooldown", out var delay))
                slot.Cooldown = MathF.Max(slot.Cooldown, delay);
            slot.Pattern.Timer = slot.Cooldown;
            return;
        }
        hero.Mana -= drain;
        hero.ManaIdle = 0f;
    }

    private static void StopChannel(Hero hero, ref WeaponSlot slot, in WeaponStats stats)
    {
        hero.ChannelSlot = -1;
        hero.ChannelMoveMul = 1f;
        slot.Pattern.Active = false;
        slot.Cooldown = stats.HasCooldown ? stats.Cooldown : 0f;
    }

    /// <summary>시전을 끊는다(회피 대시). 쏘지 않았으니 쿨은 되돌리고(2026-12-25 사용자), 낸 마나·스태미나는 돌려주지 않는다.</summary>
    public static void CancelCast(Hero hero)
    {
        if (hero.SpellCastSlot >= 0) hero.Weapons[hero.SpellCastSlot].Cooldown = 0f;
        hero.SpellCast = hero.SpellStaminaPaid = hero.SpellManaPaid = 0f;
        hero.SpellCastSlot = -1;
        HeroStrike.Cancel(hero);
    }
}
