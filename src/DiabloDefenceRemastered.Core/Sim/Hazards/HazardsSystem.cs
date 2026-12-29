using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Geometry;
using DiabloDefenceRemastered.Core.Sim.Combat;
using DiabloDefenceRemastered.Core.Sim.Projectiles;

namespace DiabloDefenceRemastered.Core.Sim.Hazards;

/// <summary>
/// 단계 11 Hazards (WP3, 설계서 5.5): 장판 틱(주인공 쪽 = 반경 안 적, 무기 칸이 있으면 적별 타격 간격 / 적 쪽 = 주인공)·붙이는 버프·수명,
/// 예고 시간 → 끝나면 폭발(원·선). 이번 틱에 생긴 것은 다음 틱부터(3.5).
/// </summary>
public sealed class HazardsSystem : ISimSystem
{
    /// <summary>폭발·장판 피해의 밀어내기 거리 기본값(예고 폭발에 넉백이 없으면 0).</summary>
    public void Tick(World world)
    {
        TickHazards(world);
        TickTelegraphs(world);
    }

    private static void TickHazards(World world)
    {
        bool hasLava = false, hasAcid = false;
        var store = world.Hazards;
        for (var i = 0; i < store.Count; i++)
        {
            var h = store[i];
            if (h.Removed || h.SpawnTick >= world.Tick) continue;
            hasLava |= h.Effect?.Id == RotAcidMotion.LavaId;
            hasAcid |= h.Effect?.Id == RotAcidMotion.PoolId && !h.ContactSoundPlayed;
            h.Age += World.Dt;
            // 첫 피해는 생성 시 정한 대기 후, 이후에는 간격마다 적용한다.
            if (h.NextTickIn <= 1e-5f)
            {
                h.NextTickIn += h.TickInterval;
                if (h.Faction == Faction.Hero) HitEnemies(world, h);
                else HitHero(world, h);
            }
            h.NextTickIn -= World.Dt;
            h.TimeLeft -= World.Dt;
            if (h.TimeLeft > 1e-5f) continue;
            if (h.Faction == Faction.Hero && h.BurstDamage > 0f) EndBurst(world, h);
            store.RemoveAt(i);
        }

        // 두 장판 모두 이번 틱의 나이로 맞춘 뒤 화면의 발화 시점과 위치를 그대로 쓴다.
        if (!hasLava || !hasAcid) return;
        foreach (var acid in store.Items)
        {
            if (acid.ContactSoundPlayed || acid.Effect?.Id != RotAcidMotion.PoolId) continue;
            foreach (var lava in store.Items)
            {
                if (!RotAcidMotion.TryIgnition(acid, lava, 0f, out var contact, out _)) continue;
                acid.ContactSoundPlayed = true;
                world.Presentation.Cue(new CueEvent(world.Tick, CueKind.LavaIgnition, contact, null));
                break;
            }
        }
    }

    private static void HitEnemies(World world, Hazard h)
    {
        var buf = world.Combat.Query;
        var n = Math.Min(world.Spatial.Query(h.Pos, h.Radius + ProjectilesSystem.MaxEnemyRadius, buf), buf.Length);
        var now = world.StageTime;
        var buffIndex = h.Buff is { } b ? world.Defs.Buffs.IndexOf(b.Id) : -1;
        var pull = h.WeaponSlot >= 0 && h.WeaponSlot < WeaponSlots.SlotCount ? Weapons.Elements.Pull(world, world.Hero.Weapons[h.WeaponSlot].Def) : 0f;
        for (var k = 0; k < n; k++)
        {
            var e = world.Enemies[buf[k]];
            if (Vector2.Distance(e.Pos, h.Pos) > h.Radius + e.Radius) continue;
            if (h.WeaponSlot >= 0)
            {
                ref var next = ref e.NextHitBySlot[h.WeaponSlot];
                if (now < next - 1e-5f) continue;
                next = now + h.TickInterval - World.Dt * 0.5f;   // 반 틱 여유 — 장판 틱과 적별 간격이 같을 때 틱 오차로 한 번 건너뛰지 않게
            }
            // 장판 틱 = 지속 피해라 치명 없음(2026-11-25 사용자 "도트딜은 크리티컬 안 터지게" — 탐·독 틱과 같음)
            if (h.TickDamage > 0f)
            {
                if (!h.ContactSoundPlayed && h.Effect?.Id == "fx_lightning_wall")
                {
                    // 한 번에 만든 번개벽은 장판 여러 개로 구성된다. 첫 적중에서만 방전한다.
                    foreach (var part in world.Hazards.Items)
                        if (part.SpawnTick == h.SpawnTick && part.WeaponSlot == h.WeaponSlot && part.Effect == h.Effect)
                            part.ContactSoundPlayed = true;
                    world.Presentation.Cue(new CueEvent(world.Tick, CueKind.WallArc, e.Pos, null));
                }
                // 바람 장판(2026-12-04 볼텍스): 밀치지 않고 장판 가운데로 끌어당긴다(투사체 바람과 같은 Elements.Pull — 가운데를 넘지 않게 남은 거리까지만)
                var to = h.Pos - e.Pos;
                var drag = pull > 0f ? MathF.Min(pull, to.Length()) : 0f;
                world.Damage.ToEnemy(e.Id, h.TickDamage, h.DamagePct, 0f, h.WeaponSlot, drag > 0f ? to : default, drag, DamageFlags.FromHazard);
            }
            else if (pull > 0f)
            {
                // 피해 없이 끌어당기기만(2026-12-07 볼텍스 "끌어모아 터뜨림" — 모으는 동안 0.12초마다 작은 피해 숫자가 쌓여 어지러웠다): 무기 CC·맞음 표시 없음
                var to = h.Pos - e.Pos;
                var drag = MathF.Min(pull, to.Length());
                if (drag > 0.5f) world.Damage.Push(e.Id, Faction.Hero, to, drag);
            }
            if (h.Buff is { } buff && buffIndex >= 0)
                e.Buffs.Apply(buff, buffIndex, world.Tick + Math.Max(1, MathX.SecondsToTicks(h.BuffDuration, World.Dt)), 1f, e.Immunities);
        }
    }

    /// <summary>
    /// 끝날 때 터짐(2026-12-07 볼텍스 — 사용자 "끌어모아 터뜨림"): 끌어모은 가운데 <see cref="Hazard.BurstRadius"/> 안 적에게 무기 칸 피해 + 바깥으로 살짝 밀침 + 띄우기,
    /// 그 자리에 터짐 그림(돌개바람과 같은 바람 터짐). 무기 칸 피해라 원소 상성·숙련·무기 CC 를 받는다.
    /// </summary>
    private static void EndBurst(World world, Hazard h)
    {
        var buf = world.Combat.Query;
        var n = Math.Min(world.Spatial.Query(h.Pos, h.BurstRadius + ProjectilesSystem.MaxEnemyRadius, buf), buf.Length);
        for (var k = 0; k < n; k++)
        {
            var e = world.Enemies[buf[k]];
            if (!e.IsTargetable || Vector2.Distance(e.Pos, h.Pos) > h.BurstRadius + e.Radius) continue;
            var away = e.Pos - h.Pos;
            world.Damage.ToEnemy(e.Id, h.BurstDamage, h.DamagePct, 0f, h.WeaponSlot, away.LengthSquared() > 1e-4f ? away : Vector2.UnitX, BurstPush);
            if (h.BurstLift > 0f) Weapons.Elements.Lift(e, h.BurstLift);
        }
        if (h.BurstEffect is { } fx && world.Presentation.Enabled)
            world.Presentation.Effect(new FxEvent(world.Tick, fx, h.Pos, fx.Scale ?? 1f, fx.Tint, h.BurstRadius, Vector2.Zero));
    }

    /// <summary>터짐이 밀치는 거리(px) — 모인 적이 한 점에 겹친 채 남지 않게 살짝.</summary>
    public const float BurstPush = 24f;

    private static void HitHero(World world, Hazard h)
    {
        var hero = world.Hero;
        if (hero.Dead || h.TickDamage <= 0f) return;
        var origin = h.Nearest(hero.Pos);
        if (Vector2.Distance(hero.Pos, origin) > h.Radius + hero.Radius) return;
        if (!world.Nav.ProjectileLineClear(origin, hero.Pos)) return;
        world.Damage.ToHero(h.Owner, h.TickDamage, default, 0f, DamageFlags.FromHazard, DamageCause.Hazard);
    }

    private static void TickTelegraphs(World world)
    {
        var store = world.Telegraphs;
        for (var i = 0; i < store.Count; i++)
        {
            var t = store[i];
            if (t.Removed || t.SpawnTick >= world.Tick) continue;
            t.Age += World.Dt;
            t.TimeLeft -= World.Dt;
            if (t.TimeLeft > 1e-5f) continue;
            if (t.Blast.Radius > 0f) Blast(world, t);
            if (t.Gate && world.Enemies.Get(t.Owner) is { } riser) world.Presentation.Cue(new CueEvent(world.Tick, CueKind.KnightSlam, t.Pos, riser.Def, riser.Id, "gate"));
            if (t.Sprout && world.Enemies.Get(t.Owner) is { } king) world.Presentation.Cue(new CueEvent(world.Tick, CueKind.KnightSpike, t.Pos, king.Def, king.Id, "jab"));
            store.RemoveAt(i);
        }
    }

    /// <summary>예고 끝 폭발: 원은 중심에서, 선은 선분에서 반경 안. 적 쪽이면 주인공, 주인공 쪽이면 적.</summary>
    private static void Blast(World world, Telegraph t)
    {
        var blast = t.Blast;
        var center = t.Shape == TelegraphShape.Line ? (t.Pos + t.End) * 0.5f : t.Pos;
        if (t.Faction == Faction.Hero)
        {
            var buf = world.Combat.Query;
            var reach = blast.Radius + (t.Shape == TelegraphShape.Line ? Vector2.Distance(t.Pos, t.End) : 0f) + ProjectilesSystem.MaxEnemyRadius;
            var n = Math.Min(world.Spatial.Query(center, reach, buf), buf.Length);
            for (var k = 0; k < n; k++)
            {
                var e = world.Enemies[buf[k]];
                if (Distance(t, e.Pos) > blast.Radius + e.Radius) continue;
                world.Damage.ToEnemy(e.Id, blast.Damage, 0f, 0f, -1, Away(e.Pos, t), blast.Knockback);
            }
        }
        else
        {
            var hero = world.Hero;
            var origin = t.Shape == TelegraphShape.Line ? Geo.ClosestOnSegment(hero.Pos, t.Pos, t.End) : t.Pos;
            if (!hero.Dead && Vector2.Distance(origin, hero.Pos) <= blast.Radius + hero.Radius &&
                world.Nav.ProjectileLineClear(origin, hero.Pos))
                world.Damage.ToHero(t.Owner, blast.Damage, Away(hero.Pos, t), blast.Knockback, cause: DamageCause.Telegraph);
        }
        if (blast.Effect is { } fx) CombatFx.Effect(world, fx, center, blast.Radius, default);
        if (blast.Shake is { } shake && world.Presentation.Enabled) world.Presentation.Shake(new ShakeEvent(world.Tick, shake.Px, shake.Duration));
    }

    private static float Distance(Telegraph t, Vector2 p) =>
        t.Shape == TelegraphShape.Line ? MathF.Sqrt(MathX.DistanceSqToSegment(p, t.Pos, t.End)) : Vector2.Distance(p, t.Pos);

    private static Vector2 Away(Vector2 p, Telegraph t)
    {
        var d = p - t.Pos;
        return d.LengthSquared() > 1e-6f ? Vector2.Normalize(d) : new Vector2(0, 1);
    }
}
