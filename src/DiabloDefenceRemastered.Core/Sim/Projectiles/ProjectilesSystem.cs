using DiabloDefenceRemastered.Core.Sim.Combat;
using DiabloDefenceRemastered.Core.Sim.Weapons;

namespace DiabloDefenceRemastered.Core.Sim.Projectiles;

/// <summary>궤적 한 곳(설계서 5.4 — <see cref="MotionKind"/> switch).</summary>
public static class ProjectileMotion
{
    public static void Move(World world, Projectile p)
    {
        var dt = World.Dt;
        switch (p.Motion)
        {
            case MotionKind.IceLob:
                IceBurst.Move(world, p);
                break;
            case MotionKind.Homing:
                if (TargetPos(world, p, out var tp))
                {
                    var cur = p.Vel.LengthSquared() > 1e-6f ? Vector2.Normalize(p.Vel) : FacingOr(tp - p.Pos);
                    var want = FacingOr(tp - p.Pos);
                    var maxTurn = p.TurnRate * dt;
                    var angle = MathF.Atan2(Cross(cur, want), Vector2.Dot(cur, want));
                    var turn = Math.Clamp(angle, -maxTurn, maxTurn);
                    var (s, c) = MathF.SinCos(turn);
                    var dir = new Vector2(cur.X * c - cur.Y * s, cur.X * s + cur.Y * c);
                    p.Vel = dir * p.Speed;
                }
                p.Pos += p.Vel * dt;
                break;
            case MotionKind.Orbit:
                p.OrbitAngle += p.AngularSpeed * dt;
                PlaceOrbit(p, world.Hero.Pos);
                break;
            case MotionKind.Chase:
                Chase(world, p, dt);
                break;
            case MotionKind.Spiral:
                // 나선(2026-11-17 블레스드 해머): 쏜 자리를 돌며 반경이 늘어남 — 궤도와 같은 자리 계산, 중심만 고정
                p.OrbitAngle += p.AngularSpeed * dt;
                p.OrbitRadius += p.RadialSpeed * dt;
                PlaceOrbit(p, p.SpiralCenter);
                break;
            case MotionKind.Ricochet when p.WanderAngle > 0f:
            case MotionKind.Wander:
            {
                // 주문별 편향으로 방향을 바꾸는 전기. 체인은 첫 명중 전까지만 흔들린다.
                var phase = p.Age * (4.8f + 1.8f * StableHash.ToUnit(p.WanderSeed));
                var key = (uint)MathF.Floor(phase);
                var blend = phase - key;
                blend = blend * blend * (3f - 2f * blend);
                var a0 = key == 0 ? 0f : StableHash.ToSigned(StableHash.Of(p.WanderSeed, key));
                var a1 = StableHash.ToSigned(StableHash.Of(p.WanderSeed, key + 1));
                var angle = p.WanderHeading + (a0 + (a1 - a0) * blend) * (p.WanderAngle * MathF.PI / 180f);
                var ground = new Vector2(MathF.Cos(angle), MathF.Sin(angle) * 0.5f);
                p.Vel = Vector2.Normalize(ground) * p.Speed;
                p.Pos += p.Vel * dt;
                break;
            }
            case MotionKind.NovaRing:
                p.NovaPreviousRadius = p.NovaRadius;
                var step = Math.Min(p.RangeLeft, p.Speed * dt);
                p.NovaRadius += step;
                p.RangeLeft = Math.Max(0f, p.RangeLeft - step);
                break;
            default:
                p.Pos += p.Vel * dt;
                break;
        }
    }

    /// <summary>소환수가 적을 찾는 반경(px)·적이 없을 때 주인공 곁에 머무는 거리.</summary>
    public const float ChaseSearch = 500f, ChaseHeel = 60f;

    /// <summary>
    /// 쫓기(2026-11-18 네크로맨서 골렘): 대상이 없거나 죽었으면 자기 둘레 <see cref="ChaseSearch"/> 안 가장 가까운 적, 그것도 없으면 주인공 곁으로.
    /// 닿을 거리(반경 × 0.7) 밖이면 <c>Speed</c> 로 걸어가고 안이면 서서 그쪽을 본다(<c>Vel</c> 은 방향만 — 그림 열·공격 그림 판단).
    /// </summary>
    private static void Chase(World world, Projectile p, float dt)
    {
        if (!world.Enemies.TryGet(p.Target, out var t) || !t.IsTargetable || Vector2.DistanceSquared(t.Pos, p.Pos) > ChaseSearch * ChaseSearch)
        {
            p.Target = EntityId.None;
            var best = ChaseSearch * ChaseSearch;
            foreach (var e in world.Enemies.Items)
            {
                if (!e.IsTargetable) continue;
                var d = Vector2.DistanceSquared(e.Pos, p.Pos);
                if (d < best) { best = d; p.Target = e.Id; }
            }
        }
        Vector2 goal;
        float stop;
        if (world.Enemies.TryGet(p.Target, out var target)) { goal = target.Pos; stop = MathF.Max(4f, p.Radius * 0.7f); }
        else { goal = world.Hero.Pos; stop = ChaseHeel; }
        var to = goal - p.Pos;
        var dist = to.Length();
        var dir = dist > 1e-3f ? to / dist : (p.Vel.LengthSquared() > 1e-6f ? Vector2.Normalize(p.Vel) : new Vector2(0f, 1f));
        if (dist > stop)
        {
            var step = MathF.Min(p.Speed * dt, dist - stop);
            p.Pos += dir * step;
            p.Vel = dir * p.Speed;
        }
        else p.Vel = dir * 1e-2f;   // 서서 그쪽을 봄
    }

    /// <summary>궤도 자리: 주인공 + 반경 × (cos, sin), <c>Vel</c> = 접선(그림 방향, 기획 5.2 — 각이 늘면 화면에서 시계 방향).</summary>
    public static void PlaceOrbit(Projectile p, Vector2 heroPos)
    {
        var (s, c) = MathF.SinCos(p.OrbitAngle);
        p.Pos = heroPos + new Vector2(c, s) * p.OrbitRadius;
        var sign = p.AngularSpeed >= 0f ? 1f : -1f;
        p.Vel = new Vector2(-s, c) * sign * MathF.Max(1f, MathF.Abs(p.AngularSpeed) * p.OrbitRadius);
    }

    /// <summary>유도 대상 자리: 주인공 투사체는 대상 적(조준 가능할 때만), 적 투사체는 주인공(MVP 적대 대상).</summary>
    private static bool TargetPos(World world, Projectile p, out Vector2 pos)
    {
        if (p.Faction == Faction.Hero)
        {
            if (world.Enemies.TryGet(p.Target, out var t) && t.IsTargetable) { pos = t.Pos; return true; }
        }
        else if (!world.Hero.Dead) { pos = world.Hero.Pos; return true; }
        pos = default;
        return false;
    }

    private static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;

    private static Vector2 FacingOr(Vector2 d) => d.LengthSquared() > 1e-6f ? Vector2.Normalize(d) : new Vector2(0, 1);
}

/// <summary>
/// 단계 10 Projectiles (WP3, 설계서 5.4): 이동 → 장애물(투사체 막힘 칸만, 궤도는 무시) → 맞음(캡슐, 선분 시작에서 가까운 순으로 관통 수만큼) → 사거리·수명 →
/// 끝(폭발·맞음 이펙트·<c>on_end</c> 장판 — 맞음·사거리 끝·장애물 어느 쪽이든 하나). 이번 틱에 생긴 것은 다음 틱부터 움직인다(3.5).
/// </summary>
public sealed class ProjectilesSystem : ISimSystem
{
    /// <summary>캡슐 질의에 더하는 적 반경 여유(정확한 거리는 다시 거른다).</summary>
    public const float MaxEnemyRadius = 64f;

    public void Tick(World world)
    {
        world.Combat.OwnEnemyRequestsFrom = world.Damage.Count;
        var bursts = world.Combat.IceBursts;
        for (var j = 0; j < bursts.Count; j++)
            if (bursts[j].Advance(world)) bursts.RemoveAt(j--);
        var store = world.Projectiles;
        for (var i = 0; i < store.Count; i++)
        {
            var p = store[i];
            if (p.Removed || p.SpawnTick >= world.Tick) continue;
            p.Age += World.Dt;
            if (p.Motion == MotionKind.HoverBolt && IceBoltPattern.Waiting(world, p)) continue;
            var from = p.Pos;
            ProjectileMotion.Move(world, p);
            if (p.Faction == Faction.Hero && p.Def.Emit is { } emit) EmitTick(world, p, emit);
            if (p.Faction == Faction.Hero && p.Def.Zap is { } zap) ZapTick(world, p, zap);
            var to = p.Pos;

            var blocked = false;
            if (p.Def.BlockedByObstacles && p.Motion != MotionKind.Orbit && world.Nav is { } nav && !nav.ProjectileLineClear(from, to))
            {
                to = LastClear(nav, from, to);
                p.Pos = to;
                blocked = true;
            }

            if (!blocked && p.Motion == MotionKind.IceLob && p.Age >= p.Duration * IceBurst.Bounce &&
                p.Age - World.Dt < p.Duration * IceBurst.Bounce)
                world.Presentation.Cue(new CueEvent(world.Tick, CueKind.ProjectileBounced, p.Pos, p.Def));

            // 라이트닝 실드에 받아쳐진 탄은 맞음·끝 장판 없이 사라지고, 번개가 대신 돌아간다
            if (p.Faction == Faction.Enemy && Weapons.HeroGuard.TryParry(world, p, from, to))
            {
                store.RemoveAt(i);
                continue;
            }

            var bounces = p.BouncesLeft;
            var ended = p.Faction == Faction.Hero ? HitEnemies(world, p, from, to) : HitHero(world, p, from, to);
            // 저격 화살이 주인공 옆을 실제로 지나간 순간에만 스침. 직격·벽 너머·발사음과 구분한다.
            if (!ended && p.Def.Id == "pj_ash_lance" && !p.HasHit(world.Hero.Id) && world.Presentation.Enabled)
            {
                var listener = world.Hero.Pos;
                var step = to - from;
                if (Vector2.Dot(listener - from, step) > 0f && Vector2.Dot(listener - to, step) <= 0f &&
                    MathX.DistanceSqToSegment(listener, from, to) <= 52f * 52f &&
                    (world.Nav is null || world.Nav.ProjectileLineClear(listener, to)))
                    world.Presentation.Cue(new CueEvent(world.Tick, CueKind.LancePass, to, p.Def));
            }
            if (!ended && p.Motion != MotionKind.Orbit)
            {
                // 같은 틱에 먼저 적에게 맞아 사라지거나 튕긴 탄은 벽까지 닿지 않았다.
                if (blocked && p.BouncesLeft == bounces && world.Presentation.Enabled)
                {
                    // 벽 접촉 그림은 아래에서 따로 낸다. 적중 이펙트를 한 번 더 그리지 않는다.
                    if (p.Faction == Faction.Enemy && p.Def.HitEffect is { Effect.IsBound: true } impact &&
                        impact.Effect.Id is "fx_ash_impact" or "fx_soul_impact")
                        world.Presentation.Cue(new CueEvent(world.Tick, CueKind.ProjectileLanded, to, impact.Effect.Def));
                    var element = p.Weapon?.Element ?? (p.Def.Light?.Fx switch
                    {
                        LightFx.AshArrow or LightFx.Embers => Element.Fire,
                        LightFx.Frost => Element.Cold,
                        LightFx.Arcs => Element.Lightning,
                        _ => Element.Magic
                    });
                    if (element is Element.Fire or Element.Cold or Element.Lightning)
                        world.Presentation.WallImpacts.Add(new WallImpact(world.Tick, to, element, p.Radius, StableHash.Of(p.Id.Key, (uint)world.Tick)));
                }
                p.RangeLeft -= Vector2.Distance(from, p.Pos);
                p.TimeLeft -= World.Dt;
                ended = blocked || p.RangeLeft <= 0f || p.TimeLeft <= 1e-5f;
            }
            if (world.Presentation.Enabled && ProjectileTrace.Tracks(p))
                world.Presentation.Trace(new ProjectileTrace(world.Tick, p.Id, p.Def, from, p.Pos, p.BouncesLeft != bounces, ended, p.VisualLevel));
            if (ended)
            {
                if (p.Motion != MotionKind.IceLob || !blocked) End(world, p);
                store.RemoveAt(i);
            }
        }
    }

    /// <summary>장애물 앞 마지막 트인 자리(이분 6번).</summary>
    internal static Vector2 LastClear(INavWorld nav, Vector2 from, Vector2 to)
    {
        float lo = 0f, hi = 1f;
        for (var k = 0; k < 6; k++)
        {
            var mid = (lo + hi) * 0.5f;
            if (nav.ProjectileLineClear(from, Vector2.Lerp(from, to, mid))) lo = mid;
            else hi = mid;
        }
        return Vector2.Lerp(from, to, lo);
    }

    /// <summary>주인공 투사체의 맞음. 끝났으면 참(그때 <c>p.Pos</c> = 맞은 자리).</summary>
    private static bool HitEnemies(World world, Projectile p, Vector2 from, Vector2 to)
    {
        if (p.NoHit || p.Def.Emit is not null || p.Def.Zap is not null) return false;   // 운반체(오브·볼 라이트닝)·지연 폭발(메테오 표시)은 맞히지 않는다
        if (p.Motion == MotionKind.NovaRing) return HitNova(world, p);
        var buf = world.Combat.Query;
        var enemies = world.Enemies;
        if (p.Motion is MotionKind.Orbit or MotionKind.Chase)   // 궤도 구체·소환수: 끝나지 않고 반경 안 적을 적별 간격마다
        {
            var n = Math.Min(world.Spatial.Query(p.Pos, p.Radius + MaxEnemyRadius, buf), buf.Length);
            var now = world.StageTime;
            for (var k = 0; k < n; k++)
            {
                var e = enemies[buf[k]];
                if (Vector2.Distance(e.Pos, p.Pos) > p.Radius + e.Radius) continue;
                ref var next = ref e.NextHitBySlot[p.WeaponSlot];
                if (now < next - 1e-5f) continue;
                next = now + p.HitInterval - World.Dt * 0.5f;
                HitOne(world, p, e, FirePatternsDir(e.Pos - (p.Motion == MotionKind.Chase ? p.Pos : world.Hero.Pos), p.Vel), p.Damage);
            }
            return false;
        }

        var count = Math.Min(world.Spatial.QueryCapsule(from, to, p.Radius + MaxEnemyRadius, buf), buf.Length);
        if (count == 0) return false;
        // 선분 시작에서 가까운 순(같으면 밀집 인덱스 순)
        Span<int> order = count <= 256 ? stackalloc int[count] : new int[count];
        Span<float> ts = count <= 256 ? stackalloc float[count] : new float[count];
        var m = 0;
        var seg = to - from;
        var len2 = MathF.Max(seg.LengthSquared(), 1e-6f);
        for (var k = 0; k < count; k++)
        {
            var e = enemies[buf[k]];
            if (p.HasHit(e.Id)) continue;
            if (e.Id != world.Hero.TargetId && Enemies.Parts.Captain.PassedOver(world, e)) continue;      // 해골 대장을 겨눈 탄은 메쳐진 부하를 지나간다
            if (MathX.DistanceSqToSegment(e.Pos, from, to) > Sq(p.Radius + e.Radius)) continue;
            var t = Math.Clamp(Vector2.Dot(e.Pos - from, seg) / len2, 0f, 1f);
            var j = m++;
            while (j > 0 && (ts[j - 1] > t || ts[j - 1] == t && order[j - 1] > buf[k])) { ts[j] = ts[j - 1]; order[j] = order[j - 1]; j--; }
            ts[j] = t;
            order[j] = buf[k];
        }
        for (var k = 0; k < m; k++)
        {
            var e = enemies[order[k]];
            var at = Vector2.Lerp(from, to, ts[k]);
            p.AddHit(e.Id);
            if (p.ExplodeRadius > 0f)
            {
                p.Pos = at;
                return true;   // 폭발은 End 가 한 번(처음 맞은 적 포함)
            }
            HitOne(world, p, e, FirePatternsDir(p.Vel, e.Pos - at), p.Damage);
            p.PierceLeft--;
            if (p.Motion == MotionKind.Ricochet && p.BouncesLeft > 0)
            {
                p.Pos = at;
                if (Bounce(world, p, e)) return false;
                return true;
            }
            if (p.PierceLeft <= 0)
            {
                p.Pos = at;
                return true;
            }
        }
        return false;
    }

    /// <summary>지면의 팽창 고리가 지나가는 적을 한 번씩 맞힌다. 벽 뒤·이미 지나간 안쪽에는 새 피해를 만들지 않는다.</summary>
    private static bool HitNova(World world, Projectile p)
    {
        var buf = world.Combat.Query;
        var count = Math.Min(world.Spatial.Query(p.Pos, p.NovaRadius + p.Radius + MaxEnemyRadius, buf), buf.Length);
        var hits = p.NovaHits ??= [];
        for (var i = 0; i < count; i++)
        {
            var e = world.Enemies[buf[i]];
            if (!e.IsTargetable || hits.Contains(e.Id)) continue;
            var delta = e.Pos - p.Pos;
            var distance = NovaWave.Distance(delta);
            var reach = NovaWave.BodyReach(delta, e.Radius + p.Radius);
            if (distance - reach > p.NovaRadius || distance + reach < p.NovaPreviousRadius) continue;
            if (p.Def.BlockedByObstacles && world.Nav is { } nav && !nav.ProjectileLineClear(p.Pos, e.Pos)) continue;
            hits.Add(e.Id);
            HitOne(world, p, e, FirePatternsDir(delta, Vector2.UnitX), p.Damage);
        }
        return false;
    }

    /// <summary>튕김: 맞은 적 둘레 <c>BounceRange</c> 안 아직 안 맞은 가장 가까운 적으로. 없으면 끝.</summary>
    private static bool Bounce(World world, Projectile p, Enemy from)
    {
        var buf = world.Combat.Query;
        var n = Math.Min(world.Spatial.Query(from.Pos, p.BounceRange, buf), buf.Length);
        Enemy? best = null;
        var bestD = float.MaxValue;
        for (var k = 0; k < n; k++)
        {
            var e = world.Enemies[buf[k]];
            if (p.HasHit(e.Id)) continue;
            var d = Vector2.DistanceSquared(e.Pos, from.Pos);
            if (d < bestD) { bestD = d; best = e; }
        }
        if (best is null) return false;
        p.BouncesLeft--;
        p.PierceLeft = 1;
        p.Target = best.Id;
        p.Vel = FirePatternsDir(best.Pos - p.Pos, p.Vel) * p.Speed;
        p.WanderAngle = p.WanderHeading = 0f;
        p.WanderSeed = 0;
        return true;
    }

    private static void HitOne(World world, Projectile p, Enemy e, Vector2 dir, float damage)
    {
        // 바람(2026-12-04 — Elements.Pull): 밀치는 대신 그 바람(투사체 가운데) 쪽으로 끌어당긴다 — 회오리가 지나가며 적을 휘말아 모음
        if (p.Faction == Faction.Hero && Weapons.Elements.Pull(world, p.Weapon) is > 0f and var pull)
        {
            var to = p.Pos - e.Pos;
            world.Damage.ToEnemy(e.Id, damage, p.DamagePct, p.CritChance, p.WeaponSlot, to, MathF.Min(pull, MathF.Max(0f, to.Length() - e.Radius)));
        }
        else world.Damage.ToEnemy(e.Id, damage, p.DamagePct, p.CritChance, p.WeaponSlot, dir, p.Knockback);
        if (p.Def.HitEffect is { } fx) CombatFx.Effect(world, fx, e.Pos, 0f, dir, p);
    }

    // 넓은 날은 호로, 나머지는 지나간 선분에서 잰 거리로 닿는다. 보스 묶음 A 이음새(6.20 ⑤): 탄 정의에 hero_hit_radius 가 있으면 주인공 몸 반경 대신 그 값(보스·중간 보스 탄 6)
    private static bool Reaches(Projectile p, Vector2 from, Vector2 to, Vector2 at, float body) =>
        p.Def.Wave is null ? MathX.DistanceSqToSegment(at, from, to) <= Sq(p.Radius + body) : BladeWave.Touches(p, from, to, at, body);

    /// <summary>적 투사체의 맞음(적대 대상 = 주인공, MVP).</summary>
    private static bool HitHero(World world, Projectile p, Vector2 from, Vector2 to)
    {
        var hero = world.Hero;
        if (hero.Dead || p.Faction == Faction.Hero) return false;
        if (HitGolem(world, p, from, to)) return true;
        if (p.HasHit(hero.Id)) return false;
        if (!Reaches(p, from, to, hero.Pos, p.Def.HeroHitRadius ?? hero.Radius)) return false;
        if (hero.BlinkInvulnTime > 0f)
        {
            if (p.Damage > 0 && (p.HitFlags & DamageFlags.NoDamage) == 0) world.RunStats.Dodge(hero);
            return false;   // 실제 교차만 세고 탄은 그대로 통과시킨다.
        }
        var dir = FirePatternsDir(BladeWave.Push(p, hero.Pos), hero.Pos - from);
        world.Damage.ToHero(p.Owner, p.Damage, dir, p.Knockback, p.HitFlags, DamageCause.Projectile);
        if (p.Def.HitEffect is { } fx) CombatFx.Effect(world, fx, hero.Pos, 0f, dir);
        if (p.PierceLeft > 1)
        {
            p.AddHit(hero.Id);
            p.PierceLeft--;
            return false;
        }
        p.Pos = Vector2.Lerp(from, to, Math.Clamp(Vector2.Dot(hero.Pos - from, to - from) / MathF.Max((to - from).LengthSquared(), 1e-6f), 0f, 1f));
        return true;
    }

    /// <summary>
    /// 적 탄이 골렘을 맞힘(2026-11-18 골렘 정식 아군): 이번 선분이 골렘 몸(판정 반경 × 0.5 — <c>EnemyCtx.Contact</c> 와 같음)에 닿고,
    /// 주인공에도 닿는다면 골렘이 선분 시작에 더 가까울 때만. 주인공 무적과 무관.
    /// </summary>
    private static bool HitGolem(World world, Projectile p, Vector2 from, Vector2 to)
    {
        if (world.Combat.Decoy is not { Removed: false, Motion: MotionKind.Chase, SummonHp: > 0f } golem) return false;
        if (p.HasHit(golem.Id)) return false;
        if (!Reaches(p, from, to, golem.Pos, golem.Radius * 0.5f)) return false;
        var seg = to - from;
        var len2 = MathF.Max(seg.LengthSquared(), 1e-6f);
        var tGolem = Math.Clamp(Vector2.Dot(golem.Pos - from, seg) / len2, 0f, 1f);
        var hero = world.Hero;
        if (p.PierceLeft <= 1 && !p.HasHit(hero.Id) && Reaches(p, from, to, hero.Pos, p.Def.HeroHitRadius ?? hero.Radius)
            && Math.Clamp(Vector2.Dot(hero.Pos - from, seg) / len2, 0f, 1f) < tGolem) return false;
        var dir = FirePatternsDir(BladeWave.Push(p, golem.Pos), golem.Pos - from);
        if (p.Def.HitEffect is { } fx) CombatFx.Effect(world, fx, golem.Pos, 0f, dir);
        Weapons.SummonPattern.Hurt(world, golem, p.Damage);
        if (p.PierceLeft > 1)
        {
            p.AddHit(golem.Id);
            p.PierceLeft--;
            return false;
        }
        p.Pos = Vector2.Lerp(from, to, tGolem);
        return true;
    }

    /// <summary>끝: 주인공 폭발(반경 안 모든 적 한 번씩) 또는 적 쪽 <c>on_end</c> 장판.</summary>
    private static void End(World world, Projectile p)
    {
        if (p.Faction == Faction.Hero && p.ExplodeRadius > 0f) Explode(world, p, p.Pos);
        if (p.Def.OnEnd is { } onEnd) CombatSpawner.OnEndHazard(world, p, onEnd);
        // 튄 독물과 뿌린 탄막은 장판 없이 터진 자국만 남긴다.
        if (Art.RotAcidMotion.Small(p.Def.Id)) world.Presentation.Cue(new CueEvent(world.Tick, CueKind.ProjectileLanded, p.Pos, p.Def, p.Owner));
        if (p.Faction == Faction.Hero && p.Def.Emit is { EndCount: > 0 } emit)
        {
            Emit(world, p, emit, emit.EndCount, 0f);
            if (p.Def.HitEffect is { } fx) CombatFx.Effect(world, fx, p.Pos, p.Radius * 3f, default, p);
        }
    }

    /// <summary>자식 뿌리기 시간(<c>ProjectileDef.Emit</c> — 2026-11-17 프로즌 오브): 쏜 다음 틱부터 <c>interval</c> 마다.</summary>
    private static void EmitTick(World world, Projectile p, EmitDef emit)
    {
        p.EmitTimer -= World.Dt;
        while (p.EmitTimer <= 1e-6f && (emit.Shots <= 0 || p.EmitIndex < emit.Shots))
        {
            Emit(world, p, emit, emit.Count, emit.Aimed ? AimDeg(world, p, emit) : p.EmitIndex * emit.Spin);
            // 비행 중 방출에만 신호를 보낸다. 마지막 일제 방출은 폭발음 하나로 처리한다.
            world.Presentation.Cue(new CueEvent(world.Tick, CueKind.ProjectileReleased, p.Pos, emit.Projectile.Def));
            p.EmitIndex++;
            p.EmitTimer += MathF.Max(World.Dt, emit.Interval);
        }
    }

    /// <summary>제자리에 선 부모가 지금 쏠 쪽(<c>EmitDef.Aimed</c>). 세울 때 정해 두면 그새 다가온 적을 비켜 간다. 새로 고르는 적은 앞쪽에서만 — 뒤로 돌면 전류가 주인공을 지난다.</summary>
    private static float AimDeg(World world, Projectile p, EmitDef emit)
    {
        if (!world.Enemies.TryGet(p.Target, out var e) || !e.IsTargetable)
        {
            e = null;
            var best = float.PositiveInfinity;
            var n = Targetings.Candidates(world, p.Pos, emit.Projectile.Def.Range ?? 400f, out var near);
            for (var i = 0; i < n; i++)
            {
                var other = world.Enemies[near[i]];
                var (to, d) = (other.Pos - p.Pos, Vector2.DistanceSquared(other.Pos, p.Pos));
                if (!other.IsTargetable || d >= best || to.X * p.Vel.X + to.Y * p.Vel.Y * 4f <= 0f || world.Nav is { } nav && !nav.ProjectileLineClear(p.Pos, other.Pos)) continue;
                (e, best) = (other, d);
            }
        }
        var line = e is not null && Vector2.DistanceSquared(e.Pos, p.Pos) > 1f ? e.Pos - p.Pos : p.Vel;
        return MathF.Atan2(line.Y, line.X) / MathX.DegToRad;
    }

    /// <summary><paramref name="count"/> 개를 같은 간격으로(시작 각 <paramref name="startDeg"/>). 자식은 다음 틱부터 움직이고 다시 뿌리지 않는다.</summary>
    private static void Emit(World world, Projectile p, EmitDef emit, int count, float startDeg)
    {
        var child = emit.Projectile.Def;
        for (var k = 0; k < count; k++)
        {
            var a = (startDeg + 360f * k / Math.Max(1, count)) * MathX.DegToRad;
            HeroShots.SpawnChild(world, p, child, p.Pos, new Vector2(MathF.Cos(a), MathF.Sin(a)), p.Damage * emit.DamageMul);
        }
    }

    /// <summary>지지기 시간(<c>ProjectileDef.Zap</c>). 닿는 적이 없으면 모아 두었다가 들어오는 순간 지진다.</summary>
    private static void ZapTick(World world, Projectile p, ZapDef zap)
    {
        p.EmitTimer += World.Dt;
        var interval = MathF.Max(World.Dt, zap.Interval);
        if (p.EmitTimer < interval - 1e-5f) return;
        p.EmitTimer = Zap(world, p, zap) ? p.EmitTimer - interval : interval;
    }

    private static bool Zap(World world, Projectile p, ZapDef zap)
    {
        var buf = world.Combat.Query;
        var n = Math.Min(world.Spatial.Query(p.Pos, zap.Radius + MaxEnemyRadius, buf), buf.Length);
        var before = p.HitCount;
        for (var shot = 0; shot < zap.Targets; shot++)
        {
            Enemy? best = null;
            var bestOrder = int.MaxValue;
            var bestD = float.MaxValue;
            for (var k = 0; k < n; k++)
            {
                var e = world.Enemies[buf[k]];
                if (!e.IsTargetable) continue;
                var d = Vector2.Distance(e.Pos, p.Pos) - e.Radius;
                if (d > zap.Radius) continue;
                var order = p.LastHit(e.Id);
                if (order > before) continue;   // 이번에 이미 지진 적
                if (order > bestOrder || order == bestOrder && d >= bestD) continue;
                if (p.Def.BlockedByObstacles && world.Nav is { } nav && !nav.ProjectileLineClear(p.Pos, e.Pos)) continue;
                (best, bestOrder, bestD) = (e, order, d);
            }
            if (best is null) break;
            p.AddHit(best.Id);
            world.Presentation.Zap(new ProjectileZap(world.Tick, p.Id, p.Pos, best.Pos));
            HitOne(world, p, best, FirePatternsDir(best.Pos - p.Pos, p.Vel), p.Damage * zap.DamageMul);
        }
        return p.HitCount > before;
    }

    private static void Explode(World world, Projectile p, Vector2 at)
    {
        if (p.Motion == MotionKind.IceLob || p.Def.Id == "pj_glacial_spike")
        {
            IceBurst.Start(world, p);
            return;
        }
        var mul = p.Def.Explosion?.DamageMul ?? 1f;
        var flags = p.Def.Explosion is { Heavy: true } ? DamageFlags.Heavy : DamageFlags.None;
        var buf = world.Combat.Query;
        var n = Math.Min(world.Spatial.Query(at, p.ExplodeRadius + MaxEnemyRadius, buf), buf.Length);
        var effectAt = at;
        for (var k = 0; k < n; k++)
        {
            var e = world.Enemies[buf[k]];
            if (Vector2.Distance(e.Pos, at) > p.ExplodeRadius + e.Radius) continue;
            if (p.Def.Id == "pj_fireball" && p.HasHit(e.Id)) effectAt = e.Pos;
            var scale = p.ExplosionHits is { } hits && !hits.Add(e.Id) ? p.RepeatDamageMul : 1f;
            world.Damage.ToEnemy(e.Id, p.ExplodeDamage * mul * scale, p.DamagePct, p.CritChance, p.WeaponSlot, FirePatternsDir(e.Pos - at, p.Vel), p.Knockback, flags);
        }
        var fx = p.Weapon?.Override?.ExplosionEffect ?? p.Def.Explosion?.Effect;
        if (fx is not null) CombatFx.Effect(world, fx, effectAt, p.ExplodeRadius, default);
        if (p.Weapon is { } w) WeaponEffects.Run(world, w.OnExplode, p, at);
    }

    private static Vector2 FirePatternsDir(Vector2 d, Vector2 fallback) =>
        d.LengthSquared() > 1e-6f ? Vector2.Normalize(d) : fallback.LengthSquared() > 1e-6f ? Vector2.Normalize(fallback) : new Vector2(0, 1);

    private static float Sq(float x) => x * x;
}
