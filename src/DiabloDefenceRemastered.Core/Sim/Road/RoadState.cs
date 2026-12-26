namespace DiabloDefenceRemastered.Core.Sim.Road;

/// <summary>
/// 길 스테이지 하나의 상태(<c>World.Road</c>, 방 수명). 자리는 만들 때 월드 px 로 풀어 둔다. 진행은 <see cref="RoadFlow"/>, 그리기와 소리는 이것을 읽기만 한다.
/// </summary>
public sealed class RoadState
{
    internal RoadState(RoadDef def, ResolvedMap map, RoadMemory memory)
    {
        Memory = memory;
        End = map.Anchor(def.End);
        Legs = [.. def.Legs.Select((leg, i) => new RoadLeg(leg, i, map, memory))];
        Gifts = [.. def.Gifts.Select(g => (g.Pickup.Def, map.Anchor(g.At)))];
        Start = Legs.Count > memory.Leg && Legs[memory.Leg].Def.Wake is { } wake ? map.Anchor(wake) : map.HeroStart;
    }

    /// <summary>주인공이 눈을 뜨는 자리. 쓰러진 적이 있으면 그 구간에 가까운 관이다.</summary>
    public Vector2 Start { get; }
    public Vector2 End { get; }
    public IReadOnlyList<RoadLeg> Legs { get; }
    public IReadOnlyList<(PickupDef Pickup, Vector2 At)> Gifts { get; }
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
    internal RoadLeg(RoadLegDef def, int index, ResolvedMap map, RoadMemory memory)
    {
        Def = def;
        Index = index;
        In = Gate(def.In);
        Out = Gate(def.Out);
        Folk = [.. def.Folk.Select((folk, i) => new RoadFolk(folk, map, i) { Fallen = memory.Fallen.Contains((index, i)) })];
        Barrier Gate(string anchor) => new(map.Anchor(anchor), map.Anchor(anchor + "_to"));
    }

    public RoadLegDef Def { get; }
    public int Index { get; }
    public Barrier In { get; }
    public Barrier Out { get; }
    public IReadOnlyList<RoadFolk> Folk { get; }

    /// <summary>길목이 막히기 시작한 틱, 무리가 모두 쓰러진 틱, 열리기 시작한 틱. 아직이면 −1.</summary>
    public int ShutTick { get; internal set; } = -1;
    public int ClearTick { get; internal set; } = -1;
    public int OpenTick { get; internal set; } = -1;

    public bool Fighting => ShutTick >= 0 && ClearTick < 0;

    /// <summary>두 길목 사이인가. 상대 길목이 있는 쪽을 안쪽으로 본다.</summary>
    public bool Holds(Vector2 p) =>
        In.Side(p) * In.Side((Out.From + Out.To) * .5f) > 0f && Out.Side(p) * Out.Side((In.From + In.To) * .5f) > 0f;
}

/// <summary>구간에 머무는 적 하나.</summary>
public sealed class RoadFolk
{
    internal RoadFolk(RoadFolkDef def, ResolvedMap map, int index)
    {
        Def = def;
        Index = index;
        At = map.Anchor(def.At);
        Look = MathX.NormalizeOr(map.Anchor(def.At + "_to") - At, Vector2.UnitY);
    }

    public RoadFolkDef Def { get; }
    public int Index { get; }
    public Vector2 At { get; }
    /// <summary>바라보는 비석이나 제단 쪽.</summary>
    public Vector2 Look { get; }
    public bool Prays => Def.Prays;
    public EntityId Id { get; internal set; } = EntityId.None;
    /// <summary>주인공을 알아챌 틱. 아직이면 −1.</summary>
    public int WakeTick { get; internal set; } = -1;
    /// <summary>쓰러졌다. 주인공이 다시 깨어나도 일어나지 않는다.</summary>
    public bool Fallen { get; internal set; }
}

/// <summary>쓰러진 주인공이 다시 깨어날 때 이어지는 것(판 수명 — <c>RunState.Road</c>).</summary>
public sealed class RoadMemory
{
    /// <summary>마지막으로 들어선 구간.</summary>
    public int Leg { get; internal set; }
    /// <summary>쓰러뜨린 적(구간, 자리).</summary>
    public HashSet<(int Leg, int Folk)> Fallen { get; } = [];
    /// <summary>첫 근접 공격의 전조를 느리게 보여 주었다.</summary>
    public bool Slowed { get; internal set; }
}
