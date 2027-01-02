using DiabloDefenceRemastered.Core.Sim.Heroes;

namespace DiabloDefenceRemastered.Core.Sim.Weapons;

/// <summary>
/// 패시브 발동·CC. 수치는 주인공 능력치(패시브 <c>per_level</c>)이고, 규칙(창·쿨·상한)은 여기 상수다.
/// 2026-12-03 패시브 재편(gdd 74.3 — 사용자 "패시브 재편 진행"): 옛 롤식 발동(정복자·낙인·주문 칼날·감전·비전 혜성·신속·마무리 일격·충격·가시)을 없애고
/// 원소 숙련(<c>Elements</c>)과 원소 연계(불씨 터짐·산산조각 — 여기, 연쇄 감전 — <c>Elements</c>, 원소 교차 — 여기)로 바꿨다.
/// <list type="bullet">
/// <item><see cref="DamageMul"/>: <c>DamageResolve</c> 가 주인공 → 적 피해를 계산하기 전 — 원소 교차(직전 주문 맞힘과 다른 원소).</item>
/// <item><see cref="OnHit"/>: 피해가 들어간 뒤 — 무기 CC(무기 정의 <c>slow_pct</c>·<c>slow_time</c>·<c>stun</c>·<c>freeze</c>), 원소 교차의 직전 원소 기억.</item>
/// <item><see cref="OnKill"/>: 영혼 수확, 타던 적 → 불씨 터짐, 언 적 → 산산조각, 휘말린 적 → 돌개바람(2026-12-04)(예약 — 같은 틱 피해 목록을 건드리지 않게).</item>
/// <item><see cref="AbsorbShield"/>·<see cref="OnHeroHurt"/>: 수호자 보호막.</item>
/// <item><see cref="Tick"/>: 무기 단계 맨 앞(<c>WeaponsSystem</c>) — 시간 줄이기, 예약 피해 내보내기(같은 틱 DamageResolve 가 처리).</item>
/// </list>
/// 보스·중간 보스는 기절 면역·둔화 절반, 정예·우두머리는 기절 절반. 기절이 끝나면 2초 동안 같은 적에게 다시 안 걸린다.
/// </summary>
public static class Procs
{
    public const float GuardBelow = 0.3f, ShieldDuration = 3f, GuardCooldown = 60f;
    public const float SlowCap = 0.6f, StunImmune = 2f, CaptainStunImmune = 3f;
    /// <summary>불씨 터짐·산산조각 반경(px)·터지기까지(초 — 죽는 그림과 겹치지 않게 조금 뒤, 돌개바람도 같은 지연).</summary>
    public const float EmberRadius = 60f, ShatterRadius = 64f, BurstDelay = 0.12f;
    /// <summary>돌개바람(2026-12-04) 반경(px)·가운데로 끌어당기는 거리(px — 바람 숙련 <c>wind_pull</c> 도 더함).</summary>
    public const float WhirlRadius = 80f, WhirlPull = 24f;

    private static float S(World w, StatKey k) => w.Hero.Stats[k];

    /// <summary>
    /// 패시브 칸 발동 표시(2026-11-18 사용자 결정 "패시브가 활성화되면 롤처럼 표시") — HUD 가 칸 위에 그린다.
    /// <paramref name="Cooldown"/>/<paramref name="CooldownMax"/> = 남은 쿨(덮개), <paramref name="Stacks"/>/<paramref name="StacksMax"/> = 중첩(숫자),
    /// <paramref name="Active"/>/<paramref name="ActiveMax"/> = 켜진 남은 시간(빛나는 테·막대 — 수호자 보호막).
    /// </summary>
    public readonly record struct ProcView(float Cooldown, float CooldownMax, int Stacks, int StacksMax, float Active, float ActiveMax)
    {
        public bool Glow => Active > 0f && (StacksMax == 0 || Stacks >= StacksMax);
    }

    /// <summary>패시브 <paramref name="def"/> 의 지금 발동 상태(쿨·켜짐이 있는 패시브가 아니면 default). 어느 발동인지는 패시브가 주는 능력치 키로 안다.</summary>
    public static ProcView View(Hero hero, PassiveDef def)
    {
        if (Gives(def, StatKey.GuardShieldPct))
            return new(MathF.Max(0f, hero.GuardCooldown), GuardCooldown, 0, 0, hero.Shield > 0f ? MathF.Max(0f, hero.ShieldTime) : 0f, ShieldDuration);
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

    private static bool DirectHit(in DamageRequest r) =>
        (r.Flags & (DamageFlags.Burn | DamageFlags.Poison | DamageFlags.FromHazard | DamageFlags.Splash)) == 0;

    /// <summary>전환을 일으킨 직격과 그 뒤 0.3초 안에 같은 주문으로 맞힌 다른 적에게 한 번씩 적용한다.</summary>
    public static float DamageMul(World w, Enemy e, in DamageRequest r)
    {
        if (r.From != Faction.Hero || SlotDef(w, r.WeaponSlot) is not { } def) return 1f;   // 탐·독 틱·발동 피해는 원소 교차를 쓰지 않는다
        var cross = S(w, StatKey.CrossPct);
        var hero = w.Hero;
        if (cross <= 0f || !DirectHit(r) || hero.LastHitElement < 0) return 1f;
        var switched = hero.LastHitElement != (int)def.Element;
        var follow = w.Tick < hero.CrossUntilTick && hero.CrossSlot == r.WeaponSlot && !hero.CrossTargets.Contains(e.Id);
        return switched || follow ? 1f + cross : 1f;
    }

    /// <summary>주인공 피해가 적에게 들어감(죽었어도) — 무기 CC, 원소 교차의 직전 원소.</summary>
    public static void OnHit(World w, Enemy e, in DamageRequest r)
    {
        if (r.From != Faction.Hero || (r.Flags & (DamageFlags.Burn | DamageFlags.Poison)) != 0) return;   // 탐·독 틱은 CC 를 다시 하지 않는다
        if (SlotDef(w, r.WeaponSlot) is not { } def) return;                                                 // 발동 피해(조각·튄 번개)도
        if (DirectHit(r))
        {
            var hero = w.Hero;
            if (hero.LastHitElement >= 0 && hero.LastHitElement != (int)def.Element && S(w, StatKey.CrossPct) > 0f)
            {
                hero.CrossTargets.Clear();
                hero.CrossSlot = r.WeaponSlot;
                hero.CrossUntilTick = w.Tick + World.TicksPerSecond * 3 / 10;
            }
            hero.LastHitElement = (int)def.Element;
            if (w.Tick < hero.CrossUntilTick && hero.CrossSlot == r.WeaponSlot) hero.CrossTargets.Add(e.Id);
        }
        WeaponCc(w, e, def, w.Hero.Weapons[r.WeaponSlot].Level);
    }

    /// <summary>무기 정의의 CC(<c>base.slow_pct</c> 또는 레벨 표 <c>slow_pct</c>·<c>base.slow_time</c>(기본 1)·<c>base.stun</c>·<c>base.freeze</c>·<c>base.lift</c>).</summary>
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
        var lift = def.Base.GetValueOrDefault("lift", 0f);      // 바람 띄우기(2026-12-07 — 트위스터·토네이도)
        if (lift > 0f) Elements.Lift(e, lift);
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
    public static void Stun(Enemy e, float time, bool shock = false)
    {
        if (!e.IsAlive || time <= 0f || IsBoss(e) || e.StunImmuneTime > 0f) return;
        bool captain = Enemies.Parts.Captain.Is(e);
        if (captain || e.Rank != EnemyRank.Normal) time *= 0.5f;
        e.StunTime = MathF.Max(e.StunTime, time);
        e.StunFromShock = shock;
        e.StunImmuneTime = e.StunTime + (captain ? CaptainStunImmune : StunImmune);
    }

    /// <summary>
    /// 적 처치(주인공 피해로) — 마나 흡수, 그리고 죽을 때 몸 상태(<see cref="Enemy.DeathMark"/>)에 따라
    /// 타던 적 = 불씨 터짐(<c>ember_burst</c> — 불, 맞은 적에 탐), 언 적 = 산산조각(<c>shatter_damage</c> — 냉기 조각). 터짐은 <see cref="BurstDelay"/> 뒤 예약.
    /// 터짐에 죽은 적이 또 타거나 얼어 있으면 다시 터진다(사슬 — 적 수만큼에서 끝남).
    /// </summary>
    public static void OnKill(World w, Enemy e)
    {
        var hero = w.Hero;
        var gain = S(w, StatKey.ManaOnKill);
        if (gain > 0f && e.Source != Contracts.SpawnSource.Summon && w.Tick >= hero.HarvestReadyTick && hero.Mana < S(w, StatKey.MaxMana))
        {
            hero.Mana = MathF.Min(S(w, StatKey.MaxMana), hero.Mana + gain);
            hero.HarvestReadyTick = w.Tick + World.TicksPerSecond / 2;
        }
        switch (e.DeathMark)
        {
            case Contracts.DeathMark.Burnt when S(w, StatKey.EmberBurst) is > 0f and var ember:
                hero.PendingProcs.Add(new PendingProc(EntityId.None, e.Pos, EmberRadius, ember, BurstDelay, "fx_fire_explosion", DamageFlags.Burn));
                break;
            case Contracts.DeathMark.Shatter when S(w, StatKey.ShatterDamage) is > 0f and var shatter:
                hero.PendingProcs.Add(new PendingProc(EntityId.None, e.Pos, ShatterRadius, shatter, BurstDelay, Elements.FreezeEffect, DamageFlags.Cold));
                break;
        }
        // 돌개바람(2026-12-04 바람 연계): 휘말린 채 죽으면 그 자리 바람 폭발 — 몸 상태(탐·얼음)와 따로라 같이 터질 수 있다
        if (e.CaughtTime > 0f && S(w, StatKey.WhirlBurst) is > 0f and var whirl)
            hero.PendingProcs.Add(new PendingProc(EntityId.None, e.Pos, WhirlRadius, whirl, BurstDelay, WhirlEffect, DamageFlags.Wind));
    }

    /// <summary>돌개바람 그림(코드 회오리 — <c>procedural: "whirl"</c>).</summary>
    public const string WhirlEffect = "fx_whirl_burst";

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

    /// <summary>무기 단계 맨 앞: 시간 줄이기 + 때가 된 예약 피해를 큐에(같은 틱 DamageResolve).</summary>
    public static void Tick(World w)
    {
        var hero = w.Hero;
        var dt = World.Dt;
        if (hero.ShieldTime > 0f && (hero.ShieldTime -= dt) <= 0f) hero.Shield = 0f;
        if (hero.GuardCooldown > 0f) hero.GuardCooldown -= dt;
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

    /// <summary>
    /// 예약 피해 내보내기: 대상 하나(연쇄 감전) 또는 반경 안 모두(불씨 터짐·산산조각). 원소는 <see cref="PendingProc.Flags"/>(<c>Burn</c> = 불, <c>Cold</c> = 냉기, <c>Wind</c> = 바람 — 가운데로 끌어당김, 없으면 비전).
    /// 불씨 터짐은 맞은 산 적에게 탐을 옮겨 붙인다(그 터짐 피해의 <see cref="Elements.BurnShare"/> 를 <see cref="Elements.BurnTime"/> 동안).
    /// </summary>
    private static void Release(World w, in PendingProc p)
    {
        var pct = S(w, StatKey.DamagePct);
        if (p.Target != EntityId.None)
        {
            if (w.Enemies.Get(p.Target) is { IsTargetable: true } e)
            {
                w.Damage.Add(new DamageRequest(e.Id, EntityId.None, Faction.Hero, p.Damage, pct, 0f, -1, Vector2.Zero, 0f, p.Flags));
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
            // 돌개바람(바람)은 밀치지 않고 가운데로 끌어당긴다(가운데를 넘지 않게 남은 거리까지) — 나머지 터짐은 밖으로 20px
            var wind = (p.Flags & DamageFlags.Wind) != 0;
            var to = p.Pos - e.Pos;
            var (dir, dist) = wind ? (to, MathF.Min(WhirlPull + MathF.Max(0f, S(w, StatKey.WindPull)), to.Length())) : (e.Pos - p.Pos, 20f);
            w.Damage.Add(new DamageRequest(e.Id, EntityId.None, Faction.Hero, p.Damage, pct, 0f, -1, dir, dist, p.Flags));
            if ((p.Flags & DamageFlags.Burn) != 0) Elements.Ignite(e, p.Damage, pct);
        }
    }

    private static void Fx(World w, string id, Vector2 pos, float radius)
    {
        if (!w.Presentation.Enabled || !w.Defs.Effects.TryGet(id, out var def)) return;
        w.Presentation.Effect(new FxEvent(w.Tick, def, pos, 1f, def.Tint, radius, Vector2.Zero));
    }
}
