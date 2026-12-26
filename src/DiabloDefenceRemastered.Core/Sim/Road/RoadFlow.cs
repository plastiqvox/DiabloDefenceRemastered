using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Geometry;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

namespace DiabloDefenceRemastered.Core.Sim.Road;

/// <summary>
/// 길 스테이지의 진행(<c>RoomFlow</c> 의 생존 단계가 부른다). 주인공이 곁을 지나가도 무리는 비석을 보거나 빌기만 한다.
/// 나가는 길목에 다가서거나 먼저 주문을 쏘면 앞뒤 길목이 막히고 그 구간의 무리가 가까운 순서로 돌아본다. 모두 쓰러지면 다시 열린다.
/// </summary>
public static class RoadFlow
{
    /// <summary>나가는 길목이 막히기 시작하는 거리(땅 기준 px, 한 칸이 45px).</summary>
    public const float Springs = 112f;
    /// <summary>흙이 들썩이는 소리를 듣고 돌아보기까지와 다음 하나가 어긋나는 시간(틱).</summary>
    public const int Startled = 20, Stagger = 13;
    /// <summary>마지막 하나가 쓰러진 뒤 길목이 열리기 시작하기까지, 열리기 시작해 지나갈 수 있기까지(틱).</summary>
    public const int Rest = 50, Withdraw = 77;
    /// <summary>길의 끝에 다다랐다고 보는 거리(땅 기준 px).</summary>
    public const float Arrive = 60f;
    /// <summary>처음 겪는 근접 공격이 시작되고 시간이 느려지기까지(초), 느려진 빠르기와 그동안의 앱 틱. 무기가 지나가기 전에 제 빠르기로 돌아온다.</summary>
    private const float SlowFrom = .3f, SlowScale = .35f;
    private const int SlowTicks = 66;

    public static void Step(World world)
    {
        if (world.Road is not { } road) return;
        if (!road.Placed) Place(world, road);
        var hero = world.Hero;
        foreach (var leg in road.Legs) StepLeg(world, road, leg);
        Slow(world, road);
        if (!hero.Dead && road.Fighting is null && Ground(road.End - hero.Pos).Length() < Arrive) world.BeginVictory();
    }

    private static void Place(World world, RoadState road)
    {
        road.Placed = true;
        foreach (var leg in road.Legs)
            foreach (var folk in leg.Folk)
            {
                if (folk.Fallen) continue;
                var e = EnemyFactory.Create(world, folk.Def.Enemy.Def, EnemyRank.Normal, [], folk.At, new SpawnContext(SpawnSource.EventOther, EntityId.None));
                e.Facing = FacingMath.FromColumn(FacingMath.ToColumn(folk.Look, 8), 8);
                e.Intent = MoveIntent.Hold;
                folk.Id = e.Id;
            }
        foreach (var (pickup, at) in road.Gifts) world.Spawner.SpawnPickup(new PickupSpawn(pickup, at, 1, OnGround: true));
    }

    /// <summary>주인공에게 닿을 만한 첫 휘두르기나 후려치기의 전조를 한 번만 느리게 보여 준다. 무엇을 보고 피해야 하는지 여기서 익힌다.</summary>
    private static void Slow(World world, RoadState road)
    {
        if (road.Memory.Slowed || road.Fighting is not { } leg || world.Hero.DashTime > 0f) return;
        foreach (var folk in leg.Folk)
        {
            if (!world.Enemies.TryGet(folk.Id, out var e) || !Pilgrim.Strikes(e) || e.Action.T < SlowFrom) continue;
            road.Memory.Slowed = true;
            road.SlowedTick = world.Tick;
            world.SlowMotion(SlowScale, SlowTicks);
            return;
        }
    }

    private static void StepLeg(World world, RoadState road, RoadLeg leg)
    {
        var hero = world.Hero;
        foreach (var folk in leg.Folk)
            if (!folk.Fallen && (!world.Enemies.TryGet(folk.Id, out var e) || !e.IsAlive))
            {
                folk.Fallen = true;
                road.Memory.Fallen.Add((leg.Index, folk.Index));
            }

        if (leg.ClearTick >= 0)
        {
            if (leg.OpenTick < 0 && world.Tick - leg.ClearTick >= Rest)
            {
                leg.OpenTick = world.Tick;
                Cue(world, leg, CueKind.RoadOpened);
            }
            if (leg.OpenTick >= 0 && world.Tick - leg.OpenTick == Withdraw)
            {
                world.Barriers.Remove(leg.In);
                world.Barriers.Remove(leg.Out);
            }
            return;
        }
        if (leg.ShutTick >= 0)
        {
            // 길목 밖에 남은 하나 때문에 갇히지 않게 안에 있는 무리만 센다.
            if (Within(world, leg) == 0) leg.ClearTick = world.Tick;
            return;
        }
        if (hero.Dead || !leg.Holds(hero.Pos)) return;
        road.Memory.Leg = leg.Index;
        if (Within(world, leg) > 0 && (Near(leg.Out, hero.Pos) < Springs || Attacks(world))) Shut(world, leg);
    }

    private static void Shut(World world, RoadLeg leg)
    {
        leg.ShutTick = world.Tick;
        world.Barriers.Add(leg.In);
        world.Barriers.Add(leg.Out);
        var order = 0;
        foreach (var folk in leg.Folk.Where(f => !f.Fallen && f.WakeTick < 0).OrderBy(f => Ground(world.Hero.Pos - f.At).LengthSquared()))
            folk.WakeTick = world.Tick + Startled + Stagger * order++;
        Cue(world, leg, CueKind.RoadShut);
    }

    /// <summary>두 길목 사이에 서 있는 무리 수.</summary>
    private static int Within(World world, RoadLeg leg) =>
        leg.Folk.Count(f => !f.Fallen && world.Enemies.TryGet(f.Id, out var e) && leg.Holds(e.Pos));

    /// <summary>주인공이 주문을 외거나 쏜 것이 날아가는 중인가.</summary>
    private static bool Attacks(World world)
    {
        if (world.Hero.SpellCast > 0f) return true;
        foreach (var p in world.Projectiles.Items)
            if (!p.Removed && p.Faction == Faction.Hero) return true;
        return false;
    }

    /// <summary>길목마다 한 번씩. 나가는 길목이 먼저 울린다.</summary>
    private static void Cue(World world, RoadLeg leg, CueKind kind)
    {
        foreach (var gate in (ReadOnlySpan<Barrier>)[leg.Out, leg.In])
            world.Presentation.Cue(new CueEvent(world.Tick, kind, (gate.From + gate.To) * .5f, null));
    }

    private static float Near(Barrier gate, Vector2 p)
    {
        Vector2 a = Ground(gate.From), b = Ground(gate.To), at = Ground(p);
        return Vector2.Distance(at, Geo.ClosestOnSegment(at, a, b));
    }

    /// <summary>화면의 세로를 땅 기준으로 편다.</summary>
    private static Vector2 Ground(Vector2 v) => new(v.X, v.Y * FacingMath.IsoYScale);
}
