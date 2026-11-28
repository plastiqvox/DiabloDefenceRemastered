using System.Numerics;
using DiabloDefenceRemastered.Core.Sim.Heroes;

namespace DiabloDefenceRemastered.Core.Sim.Weapons;

/// <summary>
/// 발동 패시브·CC(2026-11-15 사용자 결정 "롤 같은 패시브", "스택이 쌓이면 데미지가 올라간다던지", "슬로우나 스턴이 걸린다던지, CC기도").
/// 수치는 주인공 능력치(<c>StatKey.SpellbladePct</c> … — 패시브 <c>per_level</c>)이고, 규칙(창·쿨·상한)은 여기 상수다.
/// <list type="bullet">
/// <item><see cref="DamageMul"/>: <c>DamageResolve</c> 가 주인공 → 적 피해를 계산하기 전 — 마무리 일격·정복자 중첩·낙인 중첩·주문 칼날(창을 연 것과 다른 키 주문의 첫 명중이 씀).</item>
/// <item><see cref="OnHit"/>: 피해가 들어간 뒤 — 중첩 쌓기, 무기 CC(무기 정의 <c>slow_pct</c>·<c>slow_time</c>·<c>stun</c>), 충격, 비전 혜성·감전 예약, 신속.</item>
/// <item><see cref="OnKill"/>·<see cref="AbsorbShield"/>·<see cref="OnHeroHurt"/>: 마나 흡수·수호자 보호막.</item>
/// <item><see cref="Tick"/>: 무기 단계 맨 앞(<c>WeaponsSystem</c>) — 시간 줄이기, 예약 피해 내보내기(같은 틱 DamageResolve 가 처리).</item>
/// </list>
/// 보스·중간 보스는 기절 면역·둔화 절반, 정예·우두머리는 기절 절반. 기절이 끝나면 2초 동안 같은 적에게 다시 안 걸린다.
/// </summary>
public static class Procs
{
    public const int ConquerorMax = 10, MarkMax = 5;
    /// <summary>정복자 유지 6초(2026-11-21 — 키 주문 시전당 한 칸이 되며 3 → 6: 마나 50 주문도 이어 쌓을 수 있게).</summary>
    public const float ConquerorWindow = 6f, MarkWindow = 4f, SpellbladeWindow = 2f;
    /// <summary>주문 칼날 쿨(2026-11-24 사용자 "주문 칼날이 너무 좋다, 쿨타임이 있어야" — 감전과 같은 4초). 강화 한 발을 쓴 때부터 센다.</summary>
    public const float SpellbladeCooldown = 4f;
    public const float ElectrocuteWindow = 3f, ElectrocuteCooldown = 4f;
    public const float CometDelay = 0.8f, CometRadius = 64f, CometCooldown = 6f;
    public const float PhaseRushWindow = 3f, HasteDuration = 2f;
    public const float GuardBelow = 0.3f, ShieldDuration = 3f, GuardCooldown = 60f;
    public const float ExecuteBelow = 0.4f, SlowCap = 0.6f, StunImmune = 2f;

    private static float S(World w, StatKey k) => w.Hero.Stats[k];

    /// <summary>
    /// 패시브 칸 발동 표시(2026-11-18 사용자 결정 "패시브가 활성화되면 롤처럼 표시") — HUD 가 칸 위에 그린다.
    /// <paramref name="Cooldown"/>/<paramref name="CooldownMax"/> = 남은 쿨(덮개), <paramref name="Stacks"/>/<paramref name="StacksMax"/> = 중첩(숫자),
    /// <paramref name="Active"/>/<paramref name="ActiveMax"/> = 켜진 남은 시간(빛나는 테·막대 — 주문 칼날 준비·신속·보호막·정복자 유지).
    /// </summary>
    public readonly record struct ProcView(float Cooldown, float CooldownMax, int Stacks, int StacksMax, float Active, float ActiveMax)
    {
        public bool Glow => Active > 0f && (StacksMax == 0 || Stacks >= StacksMax);
    }

    /// <summary>패시브 <paramref name="def"/> 의 지금 발동 상태(발동 패시브가 아니면 default). 어느 발동인지는 패시브가 주는 능력치 키로 안다.</summary>
    public static ProcView View(Hero hero, PassiveDef def)
    {
        if (Gives(def, StatKey.SpellbladePct)) return new(MathF.Max(0f, hero.SpellbladeCooldown), SpellbladeCooldown, 0, 0, MathF.Max(0f, hero.SpellbladeTime), SpellbladeWindow);
        if (Gives(def, StatKey.ConquerorPct))
            return hero.ConquerorStacks > 0 ? new(0f, 0f, hero.ConquerorStacks, ConquerorMax, MathF.Max(0f, hero.ConquerorTime), ConquerorWindow) : default;
        if (Gives(def, StatKey.ElectrocuteDamage)) return new(MathF.Max(0f, hero.ElectrocuteCooldown), ElectrocuteCooldown, 0, 0, 0f, 0f);
        if (Gives(def, StatKey.CometDamage)) return new(MathF.Max(0f, hero.CometCooldown), CometCooldown, 0, 0, 0f, 0f);
        if (Gives(def, StatKey.GuardShieldPct))
            return new(MathF.Max(0f, hero.GuardCooldown), GuardCooldown, 0, 0, hero.Shield > 0f ? MathF.Max(0f, hero.ShieldTime) : 0f, ShieldDuration);
        if (Gives(def, StatKey.PhaseRushPct))
        {
            var hits = hero.PhaseRushTime > 0f ? BitOperations.PopCount((uint)hero.PhaseRushSlots) : 0;
            return hero.HasteTime > 0f ? new(0f, 0f, 0, 0, hero.HasteTime, HasteDuration) : new(0f, 0f, hits, 2, 0f, 0f);
        }
        return default;
    }

    private static bool Gives(PassiveDef def, StatKey key)
    {
        if (def.PerLevel.ContainsKey(key)) return true;
        if (def.Levels is { } levels)
            foreach (var l in levels)
                if (l.ContainsKey(key)) return true;
        return false;
    }

    private static WeaponDef? SlotDef(World w, int slot) => slot >= 0 && slot < WeaponSlots.SlotCount ? w.Hero.Weapons[slot].Def : null;

    /// <summary>주인공 → 적 피해 배율(1 + 합). 주문 칼날은 여기서 쓴다(창을 연 칸이 아닌 키 주문의 첫 명중).</summary>
    public static float DamageMul(World w, Enemy e, in DamageRequest r)
    {
        if (r.From != Faction.Hero || (r.Flags & (DamageFlags.Burn | DamageFlags.Poison)) != 0) return 1f;   // 탐·독 틱은 발동 배율·주문 칼날을 쓰지 않는다
        var hero = w.Hero;
        var m = 1f;
        var exe = S(w, StatKey.ExecutePct);
        if (exe > 0f && e.MaxHp > 0f && e.Hp <= e.MaxHp * ExecuteBelow) m += exe;
        var conq = S(w, StatKey.ConquerorPct);
        if (conq > 0f) m += hero.ConquerorStacks * conq;
        var mark = S(w, StatKey.MarkPct);
        if (mark > 0f) m += e.MarkStacks * mark;
        var blade = S(w, StatKey.SpellbladePct);
        if (blade > 0f && hero.SpellbladeTime > 0f && r.WeaponSlot != hero.SpellbladeFrom && SlotDef(w, r.WeaponSlot) is not null)
        {
            m += blade;
            hero.SpellbladeTime = 0f;
            hero.SpellbladeCooldown = SpellbladeCooldown;
        }
        return m;
    }

    /// <summary>
    /// 칸 <paramref name="slot"/> 의 키 주문을 쏨 — 주문 칼날 창을 열고(쿨이 돌면 안 엶), 정복자 한 칸을 받을 수 있게 한다(그 시전의 첫 명중이 씀).
    /// 주문 칼날(2026-11-29 사용자 "자동스킬 없애고" — 예전엔 키 주문 뒤 자동 무기 한 발): 다른 칸 주문이 연 창이 남아 있으면 그대로 둬 이 주문의 명중이 쓴다
    /// (번갈아 쓰기 연계). 같은 칸을 다시 쓰면 창을 새로 연다.
    /// </summary>
    public static void OnSpellCast(World w, int slot)
    {
        var hero = w.Hero;
        if (S(w, StatKey.SpellbladePct) > 0f && hero.SpellbladeCooldown <= 0f && !(hero.SpellbladeTime > 0f && hero.SpellbladeFrom != slot))
        {
            hero.SpellbladeTime = SpellbladeWindow;   // 쿨 중이면 창을 열지 않는다
            hero.SpellbladeFrom = slot;
        }
        if (S(w, StatKey.ConquerorPct) > 0f) w.Hero.ConquerorArmed = true;
    }

    /// <summary>주인공 피해가 적에게 들어감(죽었어도 — 중첩·감전은 산 적에게만 의미).</summary>
    public static void OnHit(World w, Enemy e, in DamageRequest r)
    {
        if (r.From != Faction.Hero || (r.Flags & (DamageFlags.Burn | DamageFlags.Poison)) != 0) return;   // 탐·독 틱은 중첩·CC·발동을 다시 하지 않는다
        var hero = w.Hero;
        // 정복자(2026-11-21 사용자 "차지드 볼트나 여러 발 나가는 스킬도 한 스택만"):
        // 무기 피해만, 시전 한 번에 한 칸(OnSpellCast 가 켠 ConquerorArmed 를 첫 명중이 씀). 유지 시간도 그때만 새로.
        if (hero.ConquerorArmed && S(w, StatKey.ConquerorPct) > 0f && SlotDef(w, r.WeaponSlot) is not null)
        {
            hero.ConquerorArmed = false;
            hero.ConquerorStacks = Math.Min(ConquerorMax, hero.ConquerorStacks + 1);
            hero.ConquerorTime = ConquerorWindow;
        }
        if (S(w, StatKey.MarkPct) > 0f)
        {
            e.MarkStacks = Math.Min(MarkMax, e.MarkStacks + 1);
            e.MarkTime = MarkWindow;
        }
        // 발동 피해(감전·혜성 — 무기 칸 없음)는 다시 발동하지 않는다
        if (SlotDef(w, r.WeaponSlot) is not { } def) return;
        WeaponCc(w, e, def, w.Hero.Weapons[r.WeaponSlot].Level);
        var stun = S(w, StatKey.ShockStun);
        if (stun > 0f) Stun(e, stun);
        var comet = S(w, StatKey.CometDamage);
        if (comet > 0f && hero.CometCooldown <= 0f)
        {
            hero.PendingProcs.Add(new PendingProc(EntityId.None, e.Pos, CometRadius, comet, CometDelay, "fx_fire_explosion"));
            hero.CometCooldown = CometCooldown;
        }
        if (S(w, StatKey.PhaseRushPct) > 0f)
        {
            if (hero.PhaseRushTime <= 0f) hero.PhaseRushSlots = 0;
            if (hero.PhaseRushSlots == 0) hero.PhaseRushTime = PhaseRushWindow;
            hero.PhaseRushSlots |= 1 << r.WeaponSlot;
            if (BitOperations.PopCount((uint)hero.PhaseRushSlots) >= 2)
            {
                hero.HasteTime = HasteDuration;
                hero.PhaseRushSlots = 0;
                hero.PhaseRushTime = 0f;
            }
        }
        var elec = S(w, StatKey.ElectrocuteDamage);
        if (elec > 0f && e.IsAlive)
        {
            if (e.ElectrocuteTime <= 0f)
            {
                e.ElectrocuteSlots = 0;
                e.ElectrocuteTime = ElectrocuteWindow;
            }
            e.ElectrocuteSlots |= 1 << r.WeaponSlot;
            if (BitOperations.PopCount((uint)e.ElectrocuteSlots) >= 3 && hero.ElectrocuteCooldown <= 0f)
            {
                hero.PendingProcs.Add(new PendingProc(e.Id, e.Pos, 0f, elec, 0f, "fx_electrocute"));   // 2026-11-19 전용 효과·소리(차지드 볼트 맞음과 같아 구분이 안 됐다)
                hero.ElectrocuteCooldown = ElectrocuteCooldown;
                e.ElectrocuteSlots = 0;
            }
        }
    }

    /// <summary>무기 정의의 CC(<c>base.slow_pct</c> 또는 레벨 표 <c>slow_pct</c>·<c>base.slow_time</c>(기본 1)·<c>base.stun</c>·<c>base.freeze</c>).</summary>
    private static void WeaponCc(World w, Enemy e, WeaponDef def, int level)
    {
        var slow = def.Levels.TryGetValue("slow_pct", out var col) && col.Length > 0
            ? col[Math.Clamp(level - 1, 0, col.Length - 1)] ?? 0f
            : def.Base.GetValueOrDefault("slow_pct", 0f);
        if (slow > 0f) Slow(e, MathF.Min(SlowCap, slow), def.Base.GetValueOrDefault("slow_time", 1f));
        var stun = def.Base.GetValueOrDefault("stun", 0f);
        if (stun > 0f) Stun(e, stun);
        var freeze = def.Base.GetValueOrDefault("freeze", 0f);   // 글레이셜 스파이크(2026-11-18 — 맞은 적을 바로 얼림)
        if (freeze > 0f) Elements.Freeze(w, e, freeze, burst: false);
    }

    private static bool IsBoss(Enemy e) => e.Def.Rank is DefRank.Miniboss or DefRank.Boss;

    /// <summary>둔화(더 센 쪽이 덮고, 같거나 약하면 시간만 늘림). 보스는 절반.</summary>
    public static void Slow(Enemy e, float pct, float time)
    {
        if (!e.IsAlive || pct <= 0f || time <= 0f) return;
        if (IsBoss(e)) pct *= 0.5f;
        if (e.SlowTime <= 0f || pct >= e.SlowPct) e.SlowPct = pct;
        e.SlowTime = MathF.Max(e.SlowTime, time);
    }

    /// <summary>기절(보스 면역, 정예·우두머리 절반, 끝난 뒤 2초 면역).</summary>
    public static void Stun(Enemy e, float time)
    {
        if (!e.IsAlive || time <= 0f || IsBoss(e) || e.StunImmuneTime > 0f) return;
        if (e.Rank != EnemyRank.Normal) time *= 0.5f;
        e.StunTime = MathF.Max(e.StunTime, time);
        e.StunImmuneTime = e.StunTime + StunImmune;
    }

    /// <summary>적 처치(주인공 피해로) — 마나 흡수.</summary>
    public static void OnKill(World w)
    {
        var gain = S(w, StatKey.ManaOnKill);
        if (gain <= 0f) return;
        var hero = w.Hero;
        hero.Mana = MathF.Min(MathF.Max(0f, S(w, StatKey.MaxMana)), hero.Mana + gain);
    }

    /// <summary>수호자 보호막으로 받는 피해 일부를 막는다. 남은 피해를 돌려준다.</summary>
    public static int AbsorbShield(Hero hero, int applied)
    {
        if (hero.Shield <= 0f || applied <= 0) return applied;
        var absorbed = (int)MathF.Min(applied, MathF.Floor(hero.Shield));
        hero.Shield -= absorbed;
        return applied - absorbed;
    }

    /// <summary>주인공이 맞은 뒤 — 체력이 30% 아래로 내려왔으면 수호자 보호막(쿨 60초).</summary>
    public static void OnHeroHurt(World w)
    {
        var hero = w.Hero;
        var pct = S(w, StatKey.GuardShieldPct);
        if (pct <= 0f || hero.GuardCooldown > 0f || hero.Hp <= 0f || hero.Hp > hero.MaxHp * GuardBelow) return;
        hero.Shield = hero.MaxHp * pct;
        hero.ShieldTime = ShieldDuration;
        hero.GuardCooldown = GuardCooldown;
        Fx(w, "fx_blink", hero.Pos, 0f);
    }

    /// <summary>이동 배율(신속).</summary>
    public static float MoveMul(Hero hero) => hero.HasteTime > 0f ? 1f + MathF.Max(0f, hero.Stats[StatKey.PhaseRushPct]) : 1f;

    /// <summary>무기 단계 맨 앞: 시간 줄이기 + 때가 된 예약 피해를 큐에(같은 틱 DamageResolve).</summary>
    public static void Tick(World w)
    {
        var hero = w.Hero;
        var dt = World.Dt;
        if (hero.ConquerorTime > 0f && (hero.ConquerorTime -= dt) <= 0f) hero.ConquerorStacks = 0;
        if (hero.SpellbladeTime > 0f) hero.SpellbladeTime -= dt;
        if (hero.SpellbladeCooldown > 0f) hero.SpellbladeCooldown -= dt;
        if (hero.HasteTime > 0f) hero.HasteTime -= dt;
        if (hero.PhaseRushTime > 0f && (hero.PhaseRushTime -= dt) <= 0f) hero.PhaseRushSlots = 0;
        if (hero.ShieldTime > 0f && (hero.ShieldTime -= dt) <= 0f) hero.Shield = 0f;
        if (hero.GuardCooldown > 0f) hero.GuardCooldown -= dt;
        if (hero.ElectrocuteCooldown > 0f) hero.ElectrocuteCooldown -= dt;
        if (hero.CometCooldown > 0f) hero.CometCooldown -= dt;
        if (hero.AuraArmorTime > 0f && (hero.AuraArmorTime -= dt) <= 0f) hero.AuraArmorDown = 0f;   // 컨빅션 오라(2026-11-18)
        if (hero.AmplifyTime > 0f) hero.AmplifyTime -= dt;   // 저주받은(2026-11-18)
        Elements.Tick(w);   // 원소 시간·탐 틱(2026-11-18)
        var list = hero.PendingProcs;
        for (var i = list.Count - 1; i >= 0; i--)
        {
            var p = list[i];
            p.Delay -= dt;
            if (p.Delay > 1e-5f)
            {
                list[i] = p;
                continue;
            }
            list.RemoveAt(i);
            Release(w, p);
        }
    }

    private static void Release(World w, in PendingProc p)
    {
        var pct = S(w, StatKey.DamagePct);
        if (p.Target != EntityId.None)
        {
            if (w.Enemies.Get(p.Target) is { IsTargetable: true } e)
            {
                w.Damage.Add(new DamageRequest(e.Id, EntityId.None, Faction.Hero, p.Damage, pct, 0f, -1, Vector2.Zero, 0f, DamageFlags.None));
                Fx(w, p.Effect, e.Pos, 0f);
            }
            return;
        }
        Fx(w, p.Effect, p.Pos, p.Radius);
        if (w.Spatial is not { } spatial) return;
        Span<int> buf = stackalloc int[128];
        var n = Math.Min(spatial.Query(p.Pos, p.Radius, buf), buf.Length);
        for (var i = 0; i < n; i++)
        {
            var e = w.Enemies[buf[i]];
            if (!e.IsTargetable) continue;
            w.Damage.Add(new DamageRequest(e.Id, EntityId.None, Faction.Hero, p.Damage, pct, 0f, -1, e.Pos - p.Pos, 20f, DamageFlags.None));
        }
    }

    private static void Fx(World w, string id, Vector2 pos, float radius)
    {
        if (!w.Presentation.Enabled || !w.Defs.Effects.TryGet(id, out var def)) return;
        w.Presentation.Effect(new FxEvent(w.Tick, def, pos, 1f, def.Tint, radius, Vector2.Zero));
    }
}
