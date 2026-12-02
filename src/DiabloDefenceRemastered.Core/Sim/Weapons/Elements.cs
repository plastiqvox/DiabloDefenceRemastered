namespace DiabloDefenceRemastered.Core.Sim.Weapons;

/// <summary>
/// 원소(2026-11-18 사용자 결정 "불·전기·얼음에 대한 차별성이 필요", "제안안대로", "몬스터 원소 저항도"). 원소는 무기 정의 <c>element</c>(탐 피해는 불).
/// <list type="bullet">
/// <item>불: 탐을 거는 무기(<see cref="WeaponDef.Burn"/> — 2026-11-30 지속형만)에 맞으면 맞은 무기 원값의 <see cref="BurnShare"/> 를 <see cref="BurnTime"/> 초 동안 <see cref="BurnTick"/> 초마다 나눠 줌(탐 — 더 센 탐이 덮고, 같거나 약하면 시간만 새로). 탐은 탐을 걸지 않는다.</item>
/// <item>번개: 피해가 <see cref="LightningMin"/>~<see cref="LightningMax"/> 배로 흔들림(무기 난수), <see cref="ShockChance"/> 확률로 <see cref="ShockStun"/> 초 감전 기절.</item>
/// <item>냉기: 맞으면 늘 둔화(<see cref="ChillPct"/>·<see cref="ChillTime"/>), <see cref="ColdWindow"/> 초 안에 <see cref="FreezeStacks"/> 번이면 <see cref="FreezeTime"/> 초 얼음
/// (기절 — 보스·중간 보스 면역), 언 적은 받는 피해 +<see cref="FrozenBonus"/>.</item>
/// <item>비전: 효과 없음.</item>
/// <item>저항: 적 정의 <c>resist</c> — 받는 피해 × (1 − 값), 값 −1..0.9.</item>
/// </list>
/// 주인공 → 적 피해에만. <c>DamageResolve</c> 가 피해 전 <see cref="DamageMul"/>, 피해 뒤 <see cref="OnHit"/>, 무기 단계 앞 <c>Procs.Tick</c> 이 <see cref="Tick"/>.
/// </summary>
public static class Elements
{
    public const float BurnShare = 0.3f, BurnTime = 3f, BurnTick = 0.5f;
    public const float LightningMin = 0.5f, LightningMax = 1.5f, ShockChance = 0.1f, ShockStun = 0.3f;
    /// <remarks>
    /// 원소 밸런스(2026-12-03 사용자 "불 = 피해 좋고 마나·쿨 큼, 얼음 = 둔화·얼림 대신 피해 낮음, 전기 = 광역 많고 명중 낮음"):
    /// 냉기 무기 피해를 ×0.7 로 낮춘 대신 둔화 0.3 → 0.35, 얼기까지 5 → 4 번. 무기 수치는 Data/weapons(불 피해 ×1.25·마나 ×1.4·쿨 ×1.2,
    /// 냉기 피해 ×0.7·마나 ×0.85·쿨 ×0.9, 전기는 피해 그대로 발 수·튕김·관통을 늘리고 흔들림 각을 키움).
    /// </remarks>
    public const float ChillPct = 0.35f, ChillTime = 1.5f, ColdWindow = 3f, FreezeTime = 1f, FrozenBonus = 0.25f;
    public const int FreezeStacks = 4;
    /// <summary>독(2026-11-18 네크로맨서): 맞는 순간은 피해의 <see cref="PoisonInstant"/> 만, 무기 원값의 <see cref="PoisonShare"/> 를 <see cref="PoisonTime"/> 초 동안 나눠 줌(늦지만 합이 큼).</summary>
    public const float PoisonInstant = 0.25f, PoisonShare = 1f, PoisonTime = 4f, PoisonTick = 0.5f;

    /// <summary>얼 때 그 자리 얼음 터짐(2026-11-18 사용자 "얼어 보이는 시각 효과" — 그림만, 피해 없음). 이펙트 정의가 없으면 그리지 않는다.</summary>
    public const string FreezeEffect = "fx_frostnova_hit";

    /// <summary>
    /// 얼림(<paramref name="time"/> 초 — 기절과 같은 규칙: 보스·중간 보스 면역, 정예·우두머리 절반, 풀린 뒤 2초 면역). 언 적은 받는 피해 +<see cref="FrozenBonus"/>.
    /// 얼지 않으면(면역) 대신 둔화 <see cref="ChillPct"/>. <paramref name="burst"/> 면 그 자리 얼음 터짐(범위 무기는 자기 터짐 그림이 있어 끈다).
    /// 냉기 쌓임(<see cref="FreezeStacks"/>)과 무기 <c>base.freeze</c>(글레이셜 스파이크 — <c>Procs.WeaponCc</c>)가 쓴다.
    /// </summary>
    public static void Freeze(World w, Enemy e, float time, bool burst)
    {
        if (!e.IsAlive || time <= 0f) return;
        Procs.Stun(e, time);
        if (e.Stunned)
        {
            e.FrozenTime = MathF.Max(e.FrozenTime, e.StunTime);
            if (burst) FreezeBurst(w, e.Pos);
        }
        else Procs.Slow(e, ChillPct, time);
    }

    private static void FreezeBurst(World w, Vector2 pos)
    {
        if (!w.Presentation.Enabled || !w.Defs.Effects.TryGet(FreezeEffect, out var def)) return;
        w.Presentation.Effect(new FxEvent(w.Tick, def, pos, 1f, def.Tint, 0f, Vector2.Zero));
    }

    /// <summary>
    /// 얼기까지 맞을 수(무기 <c>base.freeze_stacks</c> — 없으면 <see cref="FreezeStacks"/>). 블리자드는 0.25초 장판 틱이라 그때 기본 다섯 번을 채우기 전에 대부분 죽어
    /// "둔화 → 얼음"이 안 보였다(2026-12-01 사용자 "블리자드도 슬로우 걸리다가 얼다가") — 세 번으로.
    /// </summary>
    private static int FreezeStacksOf(World w, in DamageRequest r) =>
        r.WeaponSlot >= 0 && r.WeaponSlot < WeaponSlots.SlotCount && w.Hero.Weapons[r.WeaponSlot].Def is { } d
        && d.Base.TryGetValue("freeze_stacks", out var n) && n >= 1f ? (int)n : FreezeStacks;

    /// <summary>이 맞힘이 탐을 거나 — 무기 <see cref="WeaponDef.Burn"/>(Ground 는 장판 틱만).</summary>
    private static bool Burns(World w, in DamageRequest r) =>
        r.WeaponSlot >= 0 && r.WeaponSlot < WeaponSlots.SlotCount && w.Hero.Weapons[r.WeaponSlot].Def is { } d
        && (d.Burn == BurnMode.All || d.Burn == BurnMode.Ground && (r.Flags & DamageFlags.FromHazard) != 0);

    /// <summary>요청의 원소: 탐 = 불, 독 틱 = 독, 주인공 무기 칸이면 그 무기 원소(또는 <paramref name="forced"/>), 그 밖(감전·혜성 등 발동 피해)은 비전.</summary>
    public static Element Of(World w, in DamageRequest r)
    {
        if ((r.Flags & DamageFlags.Burn) != 0) return Element.Fire;
        if ((r.Flags & DamageFlags.Poison) != 0) return Element.Poison;
        return r.From == Faction.Hero && r.WeaponSlot >= 0 && r.WeaponSlot < WeaponSlots.SlotCount && w.Hero.Weapons[r.WeaponSlot].Def is { } d ? d.Element : Element.Magic;
    }

    /// <summary>피해 전 배율: 저항 × 얼음 추가 × 저주 × 번개 흔들림(탐 틱은 흔들지 않음).</summary>
    public static float DamageMul(World w, Enemy e, in DamageRequest r, Element el)
    {
        if (r.From != Faction.Hero) return 1f;
        var resist = e.Def.Resist?.Of(el) ?? 0f;
        if (e.CurseTime > 0f && el != Element.Magic) resist -= e.CurseResistDown;   // 로워 레지스트(저주)
        var m = 1f - Math.Clamp(resist, -1f, 0.9f);
        if (e.FrozenTime > 0f) m *= 1f + FrozenBonus;
        if (e.CurseTime > 0f) m *= 1f + e.CurseAmp;                                // 앰플리파이 데미지·디크레피파이(저주)
        if (el == Element.Lightning) m *= w.Rng.Weapon.Range(LightningMin, LightningMax);
        if (el == Element.Poison && (r.Flags & DamageFlags.Poison) == 0) m *= PoisonInstant;   // 독은 맞는 순간 조금만 — 나머지는 독 틱
        return m;
    }

    /// <summary>피해가 들어간 뒤(산 적만): 탐 걸기·감전·냉기 중첩과 얼음.</summary>
    public static void OnHit(World w, Enemy e, in DamageRequest r, Element el)
    {
        if (r.From != Faction.Hero || (r.Flags & (DamageFlags.Burn | DamageFlags.Poison)) != 0 || !e.IsAlive) return;
        switch (el)
        {
            case Element.Poison:
            {
                var dps = r.Amount * PoisonShare / PoisonTime;
                if (e.PoisonTime <= 0f || dps >= e.PoisonDps)
                {
                    e.PoisonDps = dps;
                    e.PoisonPct = r.DamagePct;
                    e.PoisonSlot = r.WeaponSlot;
                }
                if (e.PoisonTime <= 0f) e.PoisonTickIn = PoisonTick;
                e.PoisonTime = PoisonTime;
                break;
            }
            case Element.Fire:
            {
                if (!Burns(w, r)) break;
                var dps = r.Amount * BurnShare / BurnTime;
                if (e.BurnTime <= 0f || dps >= e.BurnDps)
                {
                    e.BurnDps = dps;
                    e.BurnPct = r.DamagePct;
                    e.BurnSlot = r.WeaponSlot;
                }
                if (e.BurnTime <= 0f) e.BurnTickIn = BurnTick;
                e.BurnTime = BurnTime;
                break;
            }
            case Element.Lightning:
                if (w.Rng.Weapon.Chance(ShockChance)) Procs.Stun(e, ShockStun);
                break;
            case Element.Cold:
                Procs.Slow(e, ChillPct, ChillTime);
                e.ColdStacks++;
                e.ColdTime = ColdWindow;
                if (e.ColdStacks >= FreezeStacksOf(w, r))
                {
                    e.ColdStacks = 0;
                    Freeze(w, e, FreezeTime, burst: true);
                }
                break;
        }
    }

    /// <summary>
    /// 저주 걸기(2026-11-18 네크로맨서 — 한 번에 하나, 새 저주가 덮음): 받는 피해 +<paramref name="amp"/>, 주는 피해 −<paramref name="weaken"/>, 불·번개·냉기 저항 −<paramref name="resistDown"/>,
    /// <paramref name="slow"/> 면 둔화도. 보스·중간 보스는 주는 피해 감소·둔화가 절반(둔화는 <c>Procs.Slow</c> 가 이미 절반).
    /// </summary>
    public static void Curse(World w, Enemy e, float time, float amp, float weaken, float resistDown, float slow, EffectDef? fx)
    {
        if (!e.IsAlive || time <= 0f) return;
        var boss = e.Def.Rank is DefRank.Miniboss or DefRank.Boss;
        e.CurseTime = time;
        e.CurseAmp = amp;
        e.CurseWeaken = boss ? weaken * 0.5f : weaken;
        e.CurseResistDown = resistDown;
        e.CurseFx = fx;
        e.CurseTick = w.Tick;
        if (slow > 0f) Procs.Slow(e, slow, time);
    }

    private static void Uncurse(Enemy e)
    {
        e.CurseTime = e.CurseAmp = e.CurseWeaken = e.CurseResistDown = 0f;
        e.CurseFx = null;
    }

    /// <summary>주인공에게 걸린 앰플리파이 데미지(2026-11-18 "저주받은" 우두머리): 받는 피해 증가·시간.</summary>
    public const float HeroAmplify = 0.33f, HeroAmplifyTime = 3f;

    /// <summary>적 → 주인공 피해 배율: 위큰·디크레피파이(공격한 적의 저주) × 주인공 앰플리파이 데미지.</summary>
    public static float EnemyDamageMul(World w, in DamageRequest r)
    {
        var m = r.From == Faction.Enemy && w.Enemies.TryGet(r.Attacker, out var a) && a.CurseTime > 0f ? 1f - a.CurseWeaken : 1f;
        if (w.Hero.AmplifyTime > 0f) m *= 1f + HeroAmplify;
        return m;
    }

    /// <summary>시간 줄이기·탐 틱(요청은 같은 틱 DamageResolve 가 처리).</summary>
    public static void Tick(World w)
    {
        var dt = World.Dt;
        foreach (var e in w.Enemies.Items)
        {
            if (!e.IsAlive) continue;
            if (e.CurseTime > 0f && (e.CurseTime -= dt) <= 0f) Uncurse(e);
            if (e.FrozenTime > 0f) e.FrozenTime -= dt;
            if (e.ColdTime > 0f && (e.ColdTime -= dt) <= 0f) e.ColdStacks = 0;
            if (e.PoisonTime > 0f)
            {
                e.PoisonTime -= dt;
                if ((e.PoisonTickIn -= dt) <= 1e-5f)
                {
                    e.PoisonTickIn += PoisonTick;
                    w.Damage.Add(new DamageRequest(e.Id, EntityId.None, Faction.Hero, e.PoisonDps * PoisonTick, e.PoisonPct, 0f, e.PoisonSlot, default, 0f, DamageFlags.Poison));
                }
            }
            if (e.BurnTime <= 0f) continue;
            e.BurnTime -= dt;
            e.BurnTickIn -= dt;
            if (e.BurnTickIn > 1e-5f) continue;
            e.BurnTickIn += BurnTick;
            w.Damage.Add(new DamageRequest(e.Id, EntityId.None, Faction.Hero, e.BurnDps * BurnTick, e.BurnPct, 0f, e.BurnSlot, default, 0f, DamageFlags.Burn));
        }
    }
}
