namespace DiabloDefenceRemastered.Core.Sim.Contracts;

/// <summary>진영. 같은 진영 대상 피해 요청은 버린다. Ally 는 E 단계 아군 자리(R14).</summary>
public enum Faction : byte { Hero, Enemy, Ally, Neutral }

/// <summary>
/// 죽음 이유 (설계서 3.5). Damage = 보통 처치(훅·보석·드롭·처치 수·시체),
/// Collapse = 승리 때 무너짐(시체만), Culled = 상한 정리(아무것도 없음, 시체도 없음).
/// <c>Dead</c> 가 참일 때만 뜻이 있다.
/// </summary>
public enum KillCause : byte { Damage, Collapse, Culled }

[Flags]
public enum DamageFlags : ushort
{
    None = 0,
    /// <summary>피격 무적을 무시한다.</summary>
    IgnoreInvuln = 1,
    /// <summary>장판 틱(적별 타격 간격·결과 집계 구분).</summary>
    FromHazard = 2,
    /// <summary>피해 없이 밀어내기만(레벨업 밀어내기).</summary>
    NoDamage = 4,
    /// <summary>맞으면 주인공 냉기 둔화(2026-11-14, 기획 9.3 냉기 강화 — <c>rules.hero.chill</c>). 피해가 실제로 들어갔을 때만.</summary>
    Chill = 8,
    /// <summary>불 원소의 탐 피해(2026-11-18 원소) — 원소는 불, 맞은 뒤 처리(<c>Procs.OnHit</c>)를 다시 하지 않는다(탐이 탐을 걸지 않게).</summary>
    Burn = 16,
    /// <summary>독 원소의 독 틱(2026-11-18 네크로맨서) — 원소는 독, 맞은 뒤 처리를 다시 하지 않는다.</summary>
    Poison = 32,
    /// <summary>맞으면 주인공에게 앰플리파이 데미지 저주(2026-11-18 우두머리 "저주받은" 접두사 — <c>hit_flags</c>). 피해가 실제로 들어갔을 때만.</summary>
    Amplify = 64,
    /// <summary>냉기 원소의 발동 피해(2026-12-03 산산조각 조각 — 무기 칸이 없는 주인공 피해를 냉기로). 맞은 뒤 냉기 쌓임은 그대로 한다.</summary>
    Cold = 128,
    /// <summary>바람 원소의 발동 피해(2026-12-04 돌개바람 — 무기 칸이 없는 주인공 피해를 바람으로). 맞은 뒤 휘말림은 그대로 건다. 8 비트가 차서 열거형을 ushort 로 넓혔다.</summary>
    Wind = 256,
    /// <summary>직격에 딸린 파편 피해. 원소와 피해 집계는 유지하고 상태 이상과 빙결 보너스는 적용하지 않는다.</summary>
    Splash = 512,
    /// <summary>좀비 양팔 붙잡기. 실제 체력 피해가 들어간 경우에만 둔화한다.</summary>
    Grab = 1024,
    /// <summary>프리징 스트라이크의 얼음 검이나 검기에 직접 베임. 닿은 자리에서 얼음 조각이 튄다.</summary>
    Blade = 2048,
    /// <summary>얼음 검의 세 번째 타와 운석처럼 무거운 한 방. 피해와 밀어내는 거리는 그대로이고 맞은 몸이 더 깊게 오래 밀린다(<see cref="Enemy.Flinch"/>).</summary>
    Heavy = 4096,
}

/// <summary>
/// 피해 요청의 원인(v0.9 WP1g — WP3 요청: 공정성 <c>hidden_hits</c>(10.1)를 "투사체 단계 전 요청" 으로 어림하던 것을 원인으로 가른다).
/// <see cref="None"/> = 적지 않음(주인공 무기·밀어내기·옛 호출). 적 쪽 요청을 넣는 묶음(WP3·WP4)이 채운다.
/// </summary>
public enum DamageCause : byte
{
    None,
    /// <summary>적 본체(근접·자폭·돌진 — 닿아서 맞음).</summary>
    Body,
    /// <summary>투사체(적 화살·마법, 폭발 포함).</summary>
    Projectile,
    /// <summary>장판 틱.</summary>
    Hazard,
    /// <summary>예고된 지연 폭발(<c>telegraphed_blast</c>).</summary>
    Telegraph,
    Charge,
    Explosion,
}

/// <summary>
/// 피해 요청 (설계서 5.1, 계약). 근접 타격·투사체·폭발·장판 틱·레벨업 밀어내기가 모두 이것을 큐에 넣고
/// DamageResolve(12) 한 곳이 적용한다. 다른 길은 없다. v0.9: 끝 인자 <c>Cause</c>(기본 <see cref="DamageCause.None"/> — 기존 호출 그대로).
/// </summary>
public readonly record struct DamageRequest(
    EntityId Target,          // 적 또는 주인공(EntityId.Hero). E: 아군
    EntityId Attacker,        // 때린 적(적중 수정·흡혈용). 주인공 무기·환경이면 None
    Faction From,             // Hero / Enemy / Ally / Neutral — 같은 진영 대상은 버림
    float Amount,             // 주인공 쪽: 무기 원값(레벨 표 값, damage_pct 없음). 적 쪽: 그 적의 '최종 피해'(5.2, 이미 정수)
    float DamagePct,          // 주인공 쪽: 발사 순간 복사한 damage_pct. 적 쪽 0
    float CritChance,         // 주인공 쪽: 발사 순간 복사. 적 쪽 0
    sbyte WeaponSlot,         // 주인공 무기 칸(결과 화면 합계·적별 타격 간격). 없으면 −1
    Vector2 KnockbackDir, float KnockbackDist,
    DamageFlags Flags,        // IgnoreInvuln, FromHazard, NoDamage(밀어내기만) …
    DamageCause Cause = DamageCause.None);   // v0.9: 원인(공정성 hidden_hits — 적 본체만 셈)

/// <summary>
/// 피해 요청 큐(<c>World.Damage</c>). DamageResolve 가 모두 처리하고 비운다.
/// DamageResolve 뒤 단계(죽음 훅 폭발 등)가 넣은 요청은 다음 틱에 처리된다. 도우미도 큐에 넣기만 한다.
/// </summary>
public sealed class DamageQueue
{
    public EventList<DamageRequest> Requests { get; } = new(256);

    public int Count => Requests.Count;

    public void Add(in DamageRequest request) => Requests.Add(request);

    /// <summary>적 → 주인공. amount 는 그 적의 최종 피해.</summary>
    public void ToHero(EntityId attacker, float amount, Vector2 knockbackDir = default, float knockbackDist = 0f, DamageFlags flags = DamageFlags.None,
                       DamageCause cause = DamageCause.None)
        => Requests.Add(new DamageRequest(EntityId.Hero, attacker, Faction.Enemy, amount, 0f, 0f, -1, knockbackDir, knockbackDist, flags, cause));

    /// <summary>주인공 무기 → 적. amount 는 레벨 표 원값, damagePct·critChance 는 발사 순간 복사한 값.</summary>
    public void ToEnemy(EntityId target, float amount, float damagePct, float critChance, sbyte weaponSlot,
                        Vector2 knockbackDir = default, float knockbackDist = 0f, DamageFlags flags = DamageFlags.None)
        => Requests.Add(new DamageRequest(target, EntityId.None, Faction.Hero, amount, damagePct, critChance, weaponSlot, knockbackDir, knockbackDist, flags));

    /// <summary>피해 없는 밀어내기.</summary>
    public void Push(EntityId target, Faction from, Vector2 dir, float dist)
        => Requests.Add(new DamageRequest(target, EntityId.None, from, 0f, 0f, 0f, -1, dir, dist, DamageFlags.NoDamage));

    public void Clear() => Requests.Clear();
}
