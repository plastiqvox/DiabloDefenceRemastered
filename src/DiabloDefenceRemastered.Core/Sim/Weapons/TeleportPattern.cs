using DiabloDefenceRemastered.Core.Nav;
using DiabloDefenceRemastered.Core.Sim.Heroes;

namespace DiabloDefenceRemastered.Core.Sim.Weapons;

/// <summary>이동 방향으로 한 번에 건너뛴다. 전류가 지난 길과 착지 방전은 하나의 타격이다.</summary>
internal sealed class TeleportPattern : IFirePattern
{
    public string Id => "teleport";
    public IReadOnlyList<string> LevelKeys { get; } = ["damage", "radius", "cooldown"];
    public IReadOnlyList<string> NullableKeys { get; } = [];
    public string? CountKey => null;
    public IReadOnlyList<string> AreaKeys { get; } = ["radius"];
    public IReadOnlyList<string> DurationKeys { get; } = [];

    private const float MinDistance = 16f;

    private static Vector2 Destination(World world, float range)
    {
        var hero = world.Hero;
        var dir = HeroBlink.Direction(hero, world.Command.Move);
        return world.Nav is { } nav ? PlacementResolver.Throw(nav, hero.Pos, dir, range, hero.Radius) : hero.Pos;
    }

    // 벽을 향해 키를 계속 눌러도 마나·스태미나 회복 대기가 다시 시작되지 않게 비용 처리 전에 확인한다.
    internal static bool CanStart(World world) =>
        Vector2.Distance(world.Hero.Pos, Destination(world, MinDistance)) + HeroBlink.Eps >= MinDistance;

    public bool Fire(World world, int slotIndex, ref WeaponSlot slot, in WeaponStats stats)
    {
        var hero = world.Hero;
        var from = hero.Pos;
        var to = Destination(world, stats.Range);
        var travel = to - from;
        var length = travel.Length();
        if (length + HeroBlink.Eps < MinDistance) return false;
        var dir = travel / length;
        hero.Pos = hero.PrevPos = to;
        hero.Facing = dir;

        var pathRadius = slot.Def!.Base["path_radius"] * stats.AreaMul;
        for (var i = 0; i < world.Enemies.Count; i++)
        {
            var e = world.Enemies[i];
            if (!e.IsTargetable) continue;
            var closest = from + dir * Math.Clamp(Vector2.Dot(e.Pos - from, dir), 0f, length);
            var onPath = Vector2.Distance(e.Pos, closest) <= pathRadius + e.Radius;
            var atEnd = Vector2.Distance(e.Pos, to) <= stats.Radius + e.Radius;
            if (!(onPath && world.Nav.ProjectileLineClear(closest, e.Pos)) &&
                !(atEnd && world.Nav.ProjectileLineClear(to, e.Pos))) continue;
            world.Damage.ToEnemy(e.Id, stats.Damage, stats.DamagePct, stats.CritChance, (sbyte)slotIndex,
                                 atEnd ? MathX.NormalizeOr(e.Pos - to, dir) : dir, stats.Knockback);
        }

        if (world.Presentation.Enabled)
        {
            // 출발 효과의 Dir은 두 지점을 잇는 실제 이동 벡터다. 벽에 막혀 짧아진 거리도 반영한다.
            var start = world.Defs.Effects.Get("fx_hero_teleport");
            var end = world.Defs.Effects.Get("fx_hero_teleport_arrive");
            world.Presentation.Effect(new FxEvent(world.Tick, start, from, 1f, start.Tint, 48f, travel));
            world.Presentation.Effect(new FxEvent(world.Tick, end, to, 1f, end.Tint, stats.Radius, dir));
        }
        return true;
    }
}
