using DiabloDefenceRemastered.Core.Sim.Combat;

namespace DiabloDefenceRemastered.Core.Sim.Projectiles;

/// <summary>얼음덩이의 두 번째 착지와 얼음 창의 직격에서 퍼지는 파편·가시. 풀에 돌아가는 탄의 수치는 착탄 때 복사한다.</summary>
public sealed class IceBurst
{
    public const float Bounce = 0.68f;
    public const float ShardTime = 0.10f, SpikeTime = 0.20f;
    private readonly Vector2 _center;
    private readonly float _radius, _damage, _pct, _crit, _push;
    private readonly sbyte _slot;
    private readonly bool _shards;
    private readonly HashSet<EntityId> _hits = [];
    private float _age;

    private IceBurst(Projectile p, Vector2 center)
    {
        _center = center;
        _radius = p.ExplodeRadius;
        _shards = p.Motion == MotionKind.IceLob;
        _damage = p.ExplodeDamage * (p.Def.Explosion?.DamageMul ?? 1f)
            * (_shards ? p.Weapon!.Base["splash_damage_mul"] : 1f);
        _pct = p.DamagePct;
        _crit = p.CritChance;
        _slot = p.WeaponSlot;
        _push = _shards ? 0f : p.Knockback;
    }

    internal static void Launch(Projectile p, EntityId target, Vector2 point)
    {
        p.Motion = MotionKind.IceLob;
        p.Target = target;
        p.NoHit = true; // 공중에서는 적을 넘어가고, 두 번째 착지에서만 직격을 고른다.
        var distance = Math.Min(p.RangeLeft, Vector2.Distance(p.Pos, point));
        p.Duration = p.TimeLeft = MathF.Ceiling(Math.Max(0.4f, distance / p.Speed) / World.Dt) * World.Dt;
        p.Vel *= distance / (p.Speed * p.Duration);
    }

    internal static void Move(World world, Projectile p)
    {
        // 첫 착지까지만 움직이는 표적을 따라간다. 튄 뒤에는 속도와 방향이 고정된다.
        if (p.Age <= p.Duration * Bounce && world.Enemies.Get(p.Target) is { IsTargetable: true } target)
        {
            var delta = target.Pos - p.Pos;
            p.Vel = delta / p.TimeLeft;
            if (p.Vel.LengthSquared() > p.Speed * p.Speed) p.Vel = Vector2.Normalize(delta) * p.Speed;
        }
        p.Pos += p.Vel * World.Dt;
    }

    internal static void Start(World world, Projectile p)
    {
        var center = p.Pos;
        if (p.Motion != MotionKind.IceLob)
        {
            if (p.HitCount == 0 || !world.Enemies.TryGet(p.Hits[0], out var hit)) return;
            if (world.Nav is { } nav && !nav.ProjectileLineClear(p.Pos, hit.Pos)) return;
            center = hit.Pos;
        }
        var burst = new IceBurst(p, center);
        if (burst._shards) burst.DirectHit(world, p);
        world.Combat.IceBursts.Add(burst);
        if ((p.Weapon?.Override?.ExplosionEffect ?? p.Def.Explosion?.Effect) is { } fx)
            CombatFx.Effect(world, fx, center, p.ExplodeRadius, default, p);
    }

    private void DirectHit(World world, Projectile p)
    {
        var buf = world.Combat.Query;
        var count = Math.Min(world.Spatial.Query(_center, p.Radius + ProjectilesSystem.MaxEnemyRadius, buf), buf.Length);
        Enemy? nearest = null;
        var best = float.MaxValue;
        for (var i = 0; i < count; i++)
        {
            var e = world.Enemies[buf[i]];
            var distance = Vector2.Distance(e.Pos, _center);
            if (!e.IsTargetable || distance > p.Radius + e.Radius || distance >= best) continue;
            if (world.Nav is { } nav && !nav.ProjectileLineClear(_center, e.Pos)) continue;
            nearest = e;
            best = distance;
        }
        if (nearest is null) return;
        _hits.Add(nearest.Id);
        world.Damage.ToEnemy(nearest.Id, p.Damage, _pct, _crit, _slot,
            p.Vel.LengthSquared() > 0f ? Vector2.Normalize(p.Vel) : Vector2.Zero, p.Knockback);
    }

    internal bool Advance(World world)
    {
        var duration = _shards ? ShardTime : SpikeTime;
        var inner = _radius * (_age / duration);
        _age += World.Dt;
        var outer = _radius * Math.Min(1f, _age / duration);
        var buf = world.Combat.Query;
        var count = Math.Min(world.Spatial.Query(_center, outer + ProjectilesSystem.MaxEnemyRadius, buf), buf.Length);
        for (var i = 0; i < count; i++)
        {
            var e = world.Enemies[buf[i]];
            if (!e.IsTargetable || _hits.Contains(e.Id)) continue;
            var delta = e.Pos - _center;
            var d = _shards ? delta.Length() : NovaWave.Distance(delta);
            var reach = _shards ? e.Radius : NovaWave.BodyReach(delta, e.Radius);
            if (d - reach > outer || d + reach < inner) continue;
            if (world.Nav is { } nav && !nav.ProjectileLineClear(_center, e.Pos)) continue;
            _hits.Add(e.Id);
            world.Damage.ToEnemy(e.Id, _damage, _pct, _crit, _slot, d > 0f ? Vector2.Normalize(delta) : Vector2.Zero, _push,
                _shards ? DamageFlags.Splash : DamageFlags.None);
        }
        return _age >= duration;
    }
}
