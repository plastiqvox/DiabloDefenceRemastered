namespace DiabloDefenceRemastered.Core.Sim.Road;

/// <summary>
/// 길 스테이지 하나의 상태(<c>World.Road</c>, 방 수명). 자리는 만들 때 월드 px 로 풀어 둔다. 진행은 <see cref="RoadFlow"/>, 그리기와 소리는 이것을 읽기만 한다.
/// </summary>
public sealed class RoadState
{
    internal RoadState(RoadDef def, ResolvedMap map, RoadMemory memory)
    {
        Memory = memory;
        var start = def.Start is { } first && !memory.Returned ? map.Anchor(first) : map.HeroStart;
        End = def.End.Length > 0 ? map.Anchor(def.End) : start;
        Legs = [.. def.Legs.Select((leg, i) => new RoadLeg(leg, i, map, memory, End))];
        foreach (var leg in Legs)
        {
            foreach (var folk in leg.Folk)
                if (folk.Stone) Stones.Add(folk.At);
            foreach (var (at, _) in leg.Statues) Stones.Add(at);
        }
        Gifts = [.. def.Gifts.Select(g => (g.Pickup.Def, map.Anchor(g.At)))];
        if (def.Altar is { } altar) Altar = map.Anchor(altar);
        Start = Legs.Count > memory.Leg && Legs[memory.Leg].Def.Wake is { } wake ? map.Anchor(wake) : start;
        if (def.Door is not { } door) return;
        Next = door.To.Def;
        if (door.At.Length > 0) Door = new Barrier(map.Anchor(door.At), map.Anchor(door.At + "_to"));
        Sill = new Barrier(map.Anchor(door.Sill), map.Anchor(door.Sill + "_to"));
    }

    /// <summary>주인공이 눈을 뜨는 자리. 쓰러진 적이 있으면 그 구간에 가까운 관이다.</summary>
    public Vector2 Start { get; }
    /// <summary>길 끝의 문 앞. 문이 없는 곳에서는 <see cref="Start"/> 와 같다.</summary>
    public Vector2 End { get; }
    /// <summary>어둠 파편을 바치는 제단. 없는 길도 있다.</summary>
    public Vector2? Altar { get; }
    /// <summary>제단에 손이 닿는 거리(땅 기준 px).</summary>
    public const float AltarReach = 118f;
    /// <summary><paramref name="hero"/> 가 제단 앞에 서 있는가.</summary>
    public bool AtAltar(Vector2 hero) => Altar is { } at && RoadFlow.Ground(hero - at).Length() < AltarReach;
    /// <summary>닫힌 문이 막는 선. 열려서 지나갈 수 있게 되면 <c>World.Barriers</c> 에서 빠진다. 늘 열려 있는 문에는 없다.</summary>
    public Barrier? Door { get; }
    /// <summary>넘어서면 문을 지난 것으로 보는 선.</summary>
    public Barrier? Sill { get; }
    /// <summary>문 너머의 스테이지.</summary>
    public StageDef? Next { get; }
    /// <summary>문이 열리기 시작한 틱. 아직이면 −1.</summary>
    public int DoorTick { get; internal set; } = -1;
    public IReadOnlyList<RoadLeg> Legs { get; }
    /// <summary>출구 없이 전투로 끝나는 길의 마지막 구간.</summary>
    public RoadLeg? LastFight => Legs is [.., { Out: null } last] ? last : null;
    public IReadOnlyList<(PickupDef Pickup, Vector2 At)> Gifts { get; }
    /// <summary>길에 선 석상의 자리. 몸도 투사체도 지나가지 못한다.</summary>
    public List<Vector2> Stones { get; } = [];
    /// <summary>석상의 굵기(px).</summary>
    public const float StoneRadius = 15f;
    /// <summary>머무는 무리를 세웠는가.</summary>
    public bool Placed { get; internal set; }
    internal RoadMemory Memory { get; }

    /// <summary>처음 겪는 근접 공격 앞에서 시간이 느려진 틱. 아직이면 −1. 구르기를 이때 알려 준다.</summary>
    public int SlowedTick { get; internal set; } = -1;

    /// <summary>싸우고 있는 구간(길목이 막혀 있다).</summary>
    public RoadLeg? Fighting => Legs.FirstOrDefault(leg => leg.Fighting);

    /// <summary>길에 머무는 무리 중 <paramref name="id"/> 인 하나.</summary>
    public RoadFolk? Of(EntityId id)
    {
        foreach (var leg in Legs)
            foreach (var folk in leg.Folk)
                if (folk.Id == id && id != EntityId.None) return folk;
        return null;
    }
}

/// <summary>구간 하나.</summary>
public sealed class RoadLeg
{
    private readonly Vector2 _end;

    internal RoadLeg(RoadLegDef def, int index, ResolvedMap map, RoadMemory memory, Vector2 end)
    {
        Def = def;
        Index = index;
        In = Gate(def.In);
        if (def.Out.Length > 0) Out = Gate(def.Out);
        _end = end;
        Folk = [.. def.Folk.Select((folk, i) => new RoadFolk(folk, map, i, memory.Woken.Contains((index, i))) { Fallen = memory.Fallen.Contains((index, i)) })];
        Statues = [.. def.Statues.Select(name => (map.Anchor(name), RoadFolk.Toward(map, name)))];
        Barrier Gate(string anchor) => new(map.Anchor(anchor), map.Anchor(anchor + "_to"));
    }

    public RoadLegDef Def { get; }
    public int Index { get; }
    public Barrier In { get; }
    /// <summary>나가는 길목. 길의 끝에 있는 구간에는 없다.</summary>
    public Barrier? Out { get; }
    public IReadOnlyList<RoadFolk> Folk { get; }
    /// <summary>깨어나지 않는 석상의 자리와 바라보는 쪽.</summary>
    public IReadOnlyList<(Vector2 At, Vector2 Look)> Statues { get; }

    /// <summary>길목이 막히기 시작한 틱, 무리가 모두 쓰러진 틱, 열리기 시작한 틱. 아직이면 −1.</summary>
    public int ShutTick { get; internal set; } = -1;
    public int ClearTick { get; internal set; } = -1;
    public int OpenTick { get; internal set; } = -1;

    public bool Fighting => ShutTick >= 0 && ClearTick < 0;

    /// <summary>모두 쓰러뜨려 지나갈 수 있는가.</summary>
    public bool Cleared => ClearTick >= 0 || Folk.All(f => f.Fallen);

    /// <summary>두 길목 사이인가. 상대 길목(없으면 길의 끝)이 있는 쪽을 안쪽으로 본다.</summary>
    public bool Holds(Vector2 p) =>
        In.Side(p) * In.Side(Out is { } far ? (far.From + far.To) * .5f : _end) > 0f &&
        (Out is not { } gate || gate.Side(p) * gate.Side((In.From + In.To) * .5f) > 0f);
}

/// <summary>구간에 머무는 적 하나.</summary>
public sealed class RoadFolk
{
    internal RoadFolk(RoadFolkDef def, ResolvedMap map, int index, bool woken)
    {
        Def = def;
        Index = index;
        At = map.Anchor(def.At);
        Look = Toward(map, def.At);
        Woken = def.Statue && woken;
        Stands = Woken && def.Again is { } again ? map.Anchor(again) : At;
    }

    internal static Vector2 Toward(ResolvedMap map, string name) => MathX.NormalizeOr(map.Anchor(name + "_to") - map.Anchor(name), Vector2.UnitY);

    public RoadFolkDef Def { get; }
    public int Index { get; }
    public Vector2 At { get; }
    /// <summary>바라보는 비석이나 제단 쪽.</summary>
    public Vector2 Look { get; }
    public bool Prays => Def.Prays;
    /// <summary>지난번에 이미 깨어난 석상인가. 그러면 <see cref="Stands"/> 에 칼을 뽑아 들고 서 있다.</summary>
    public bool Woken { get; }
    /// <summary>이번에 처음 서는 자리.</summary>
    public Vector2 Stands { get; }
    /// <summary>아직 석상인가. 적으로 세우지 않고 길에 놓인 돌로 둔다.</summary>
    public bool Stone => Def.Statue && !Woken && !Fallen && Id == EntityId.None;
    public EntityId Id { get; internal set; } = EntityId.None;
    /// <summary>주인공을 알아챌 틱. 아직이면 −1.</summary>
    public int WakeTick { get; internal set; } = -1;
    /// <summary>쓰러졌다. 주인공이 다시 깨어나도 일어나지 않는다.</summary>
    public bool Fallen { get; internal set; }
}

/// <summary>쓰러진 주인공이 다시 깨어나거나 저장한 길을 이어 걸을 때 이어지는 것(판 수명 — <c>RunState.Road</c>, 저장은 <c>PlaceData</c>).</summary>
public sealed class RoadMemory
{
    /// <summary>쓰러진 횟수. 다시 깨어날 때마다 적의 움직임이 달라지게 월드의 씨앗에 섞는다.</summary>
    public ulong Falls { get; internal set; }
    /// <summary>마지막으로 들어선 구간.</summary>
    public int Leg { get; internal set; }
    /// <summary>쓰러뜨린 적(구간, 자리).</summary>
    public HashSet<(int Leg, int Folk)> Fallen { get; } = [];
    /// <summary>한 번이라도 깨어난 석상(구간, 자리).</summary>
    public HashSet<(int Leg, int Folk)> Woken { get; } = [];
    /// <summary>첫 근접 공격의 전조를 느리게 보여 주었다.</summary>
    public bool Slowed { get; internal set; }
    /// <summary>납골당에서 죽거나 이기고 돌아왔다. 처음 들어서는 자리(<c>road.start</c>)가 아니라 맵의 시작 자리, 관 곁에서 깨어난다.</summary>
    public bool Returned { get; init; }
}
