using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Geometry;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

namespace DiabloDefenceRemastered.Core.Sim.Road;

/// <summary>
/// 길 스테이지의 진행(<c>RoomFlow</c> 의 생존 단계가 부른다). 주인공이 곁을 지나가도 무리는 비석을 보거나 빌기만 한다.
/// 나가는 길목에 다가서거나 먼저 주문을 쏘면 앞뒤 길목이 막히고 그 구간의 무리가 가까운 순서로 돌아본다. 모두 쓰러지면 다시 열린다.
/// 길의 끝에 있는 구간에는 나가는 길목이 없다. 닫힌 문에 다가서면 문 앞의 석상이 깨어난다.
/// 문지기가 다 쓰러지고 나면 문이 열리고, 문 안으로 걸어 들어가면 방 나감 단계(<see cref="RoomPhase.Exit"/>)로 바뀌어 다음 스테이지로 간다.
/// 제사장의 묘지 철문처럼 처음부터 열려 있는 문은 들어서기만 하면 된다.
/// </summary>
public static class RoadFlow
{
    /// <summary>나가는 길목이 막히기 시작하는 거리(땅 기준 px, 한 칸이 45px).</summary>
    public const float Springs = 112f;
    /// <summary>흙이 들썩이는 소리를 듣고 돌아보기까지와 다음 하나가 어긋나는 시간(틱).</summary>
    public const int Startled = 20, Stagger = 13;
    /// <summary>마지막 하나가 쓰러진 뒤 길목이 열리기 시작하기까지, 열리기 시작해 지나갈 수 있기까지(틱).</summary>
    public const int Rest = 50, Withdraw = 77;
    /// <summary>문지기가 죽은 뒤 무릎 꿇고 굳기까지 지켜보는 시간과, 문이 열리기 시작해 지나갈 수 있기까지(틱).</summary>
    public static readonly int Settle = MathX.SecondsToTicks(GateKnightBody.Length(KnightMove.Die) + 1.2f, World.Dt);
    public const int Swing = 100;
    /// <summary>길의 끝에 이만큼 다가서면 석상이 깨어난다. 한 번 깨어난 뒤에는 들어온 길목에서 이만큼만 들어서도 싸움이 시작된다(땅 기준 px).</summary>
    public const float Stirs = 150f, Enters = 62f;
    /// <summary>처음 겪는 근접 공격이 시작되고 시간이 느려지기까지(초), 느려진 빠르기와 그동안의 앱 틱. 무기가 지나가기 전에 제 빠르기로 돌아온다.</summary>
    private const float SlowFrom = .3f, SlowScale = .35f;
    private const int SlowTicks = 66;
    /// <summary>문을 지난 것으로 보는 깊이(땅 기준 px). 문턱의 연장선 너머나 문 뒤로 돌아가는 길을 걷는 것과 가른다.</summary>
    private const float Depth = 45f;

    public static void Step(World world)
    {
        if (world.Road is not { } road) return;
        if (!road.Placed) Place(world, road);
        var hero = world.Hero;
        foreach (var leg in road.Legs) StepLeg(world, road, leg);
        Slow(world, road);
        if (hero.Dead || road.Fighting is not null || road.Sill is not { } sill) return;
        if (road.Door is { } door)
        {
            if (road.DoorTick < 0)
            {
                if (Settled(world, road)) road.DoorTick = world.Tick;
                return;
            }
            if (world.Tick - road.DoorTick == Swing) world.Barriers.Remove(door);
        }
        if (sill.Side(hero.Pos) * sill.Side(road.End) < 0f && Near(sill, hero.Pos) < Depth) world.Room!.EnterPhase(RoomPhase.Exit, world.Tick);
    }

    /// <summary>문을 열 때가 되었는가. 지난번에 이미 쓰러뜨린 문지기라면 문 앞에 다시 다가섰을 때다.</summary>
    private static bool Settled(World world, RoadState road) => road.LastFight switch
    {
        { ClearTick: >= 0 } fight => world.Tick - fight.ClearTick >= Settle,
        { Cleared: false } => false,
        _ => Ground(road.End - world.Hero.Pos).Length() < Stirs,
    };

    /// <summary>주인공을 문턱 앞에 문을 보고 세운다. 문까지 걸어가 미는 모습은 컷신이 보여 준다.</summary>
    public static void StandAtDoor(World world)
    {
        if (world.Road is not { Door: { } door, Sill: { } sill }) return;
        var hero = world.Hero;
        Vector2 at = (door.From + door.To) * .5f, way = MathX.NormalizeOr((sill.From + sill.To) * .5f - at, -Vector2.UnitY);
        hero.Pos = hero.PrevPos = at - way * (hero.Radius + 12f);
        hero.Facing = way;
    }

    private static void Place(World world, RoadState road)
    {
        road.Placed = true;
        if (road.Door is { } door) world.Barriers.Add(door);
        foreach (var leg in road.Legs)
            foreach (var folk in leg.Folk)
            {
                if (folk.Fallen || folk.Stone) continue;
                Stand(world, folk, folk.Woken ? MathX.NormalizeOr((leg.In.From + leg.In.To) * .5f - folk.Stands, folk.Look) : FacingMath.FromColumn(FacingMath.ToColumn(folk.Look, 8), 8));
            }
        foreach (var (pickup, at) in road.Gifts) world.Spawner.SpawnPickup(new PickupSpawn(pickup, at, 1, OnGround: true));
    }

    private static void Stand(World world, RoadFolk folk, Vector2 look)
    {
        var e = EnemyFactory.Create(world, folk.Def.Enemy.Def, EnemyRank.Normal, [], folk.Stands, new SpawnContext(SpawnSource.EventOther, EntityId.None));
        e.Facing = look;
        e.Intent = MoveIntent.Hold;
        folk.Id = e.Id;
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
            if (!folk.Fallen && !folk.Stone && (!world.Enemies.TryGet(folk.Id, out var e) || !e.IsAlive))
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
                if (leg.Out is { } way) world.Barriers.Remove(way);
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
        if (Within(world, leg) > 0 && (Reaches(road, leg, hero.Pos) || Attacks(world))) Shut(world, road, leg);
    }

    /// <summary>싸움이 시작될 만큼 다가섰는가.</summary>
    private static bool Reaches(RoadState road, RoadLeg leg, Vector2 hero) =>
        leg.Out is { } gate ? Near(gate, hero) < Springs :
        leg.Folk.Any(f => f.Woken) ? Near(leg.In, hero) > Enters : Ground(road.End - hero).Length() < Stirs;

    private static void Shut(World world, RoadState road, RoadLeg leg)
    {
        leg.ShutTick = world.Tick;
        world.Barriers.Add(leg.In);
        if (leg.Out is { } gate) world.Barriers.Add(gate);
        foreach (var folk in leg.Folk)
        {
            if (!folk.Stone) continue;
            Stand(world, folk, folk.Look);
            folk.WakeTick = world.Tick;
            road.Stones.Remove(folk.At);
            road.Memory.Woken.Add((leg.Index, folk.Index));
        }
        var order = 0;
        foreach (var folk in leg.Folk.Where(f => !f.Fallen && f.WakeTick < 0).OrderBy(f => Ground(world.Hero.Pos - f.At).LengthSquared()))
            folk.WakeTick = world.Tick + Startled + Stagger * order++;
        Cue(world, leg, CueKind.RoadShut);
    }

    /// <summary>
    /// 두 길목 사이에 서 있는 무리 수. 아직 석상인 것도 센다. 길의 끝에 있는 구간은 들어온 길목의 연장선 너머까지 공터라 선 자리를 따지지 않는다.
    /// </summary>
    private static int Within(World world, RoadLeg leg) =>
        leg.Folk.Count(f => !f.Fallen && (f.Stone || world.Enemies.TryGet(f.Id, out var e) && (leg.Out is null || leg.Holds(e.Pos))));

    /// <summary>주인공이 주문을 외거나 쏜 것이 날아가는 중인가.</summary>
    private static bool Attacks(World world)
    {
        if (world.Hero.SpellCast > 0f || Weapons.HeroStrike.Swinging(world.Hero)) return true;
        foreach (var p in world.Projectiles.Items)
            if (!p.Removed && p.Faction == Faction.Hero) return true;
        return false;
    }

    /// <summary>길목마다 한 번씩. 나가는 길목이 먼저 울린다.</summary>
    private static void Cue(World world, RoadLeg leg, CueKind kind)
    {
        foreach (var gate in (ReadOnlySpan<Barrier?>)[leg.Out, leg.In])
            if (gate is { } at) world.Presentation.Cue(new CueEvent(world.Tick, kind, (at.From + at.To) * .5f, null));
    }

    private static float Near(Barrier gate, Vector2 p)
    {
        Vector2 a = Ground(gate.From), b = Ground(gate.To), at = Ground(p);
        return Vector2.Distance(at, Geo.ClosestOnSegment(at, a, b));
    }

    /// <summary>화면의 세로를 땅 기준으로 편다.</summary>
    internal static Vector2 Ground(Vector2 v) => new(v.X, v.Y * FacingMath.IsoYScale);
}
