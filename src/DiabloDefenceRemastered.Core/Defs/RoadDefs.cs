namespace DiabloDefenceRemastered.Core.Defs;

/// <summary>
/// 길 스테이지(<c>stages[].road</c>): 방을 정리하며 나아가는 액트가 아니라, 긴 맵 하나를 걸어 지나며 구간마다 싸우는 이야기 길이다.
/// 액트 사슬 밖에 있어 문 보상·레벨·영구 강화·판 기록이 없다. 자리는 모두 맵 앵커 이름으로 적는다.
/// </summary>
public sealed record RoadDef
{
    /// <summary>싸우는 구간. 적힌 순서로 지나간다.</summary>
    public IReadOnlyList<RoadLegDef> Legs { get; init; } = [];
    /// <summary>길 끝의 문 앞. 다가서면 문지기가 깨어난다. 싸움이 없는 곳(제사장)에서는 비운다.</summary>
    public string End { get; init; } = "";
    /// <summary>다른 스테이지로 가는 문. 없으면 머무는 곳이다.</summary>
    public RoadDoorDef? Door { get; init; }
    /// <summary>주인공이 처음 서는 자리. 비우면 맵의 시작 자리다.</summary>
    public string? Start { get; init; }
    /// <summary>이 길에서 주인공이 지닌 하나뿐인 주문. 비우면 직업의 시작 주문을 쓴다.</summary>
    public DefRef<WeaponDef>? Spell { get; init; }
    /// <summary>어둠 파편을 바쳐 영구 강화를 하는 제단의 앵커. 비우면 없다.</summary>
    public string? Altar { get; init; }
    /// <summary>길에 놓여 있는 물건.</summary>
    public IReadOnlyList<RoadGiftDef> Gifts { get; init; } = [];
}

/// <summary>다른 스테이지로 가는 문. 닫힌 문은 마지막 싸움이 끝나야 열린다. 열린 문 안으로 걸어 들어가면 <see cref="To"/> 로 간다.</summary>
public sealed record RoadDoorDef
{
    /// <summary>닫힌 문이 막는 선. 앵커 <c>이름</c> 과 <c>이름_to</c> 를 잇는다. 늘 열려 있는 문(제사장의 묘지 철문)은 비운다.</summary>
    public string At { get; init; } = "";
    /// <summary>문을 지났다고 보는 선. 앵커 <c>이름</c> 과 <c>이름_to</c> 를 잇는다.</summary>
    public string Sill { get; init; } = "";
    /// <summary>문 너머의 스테이지. 길 스테이지면 같은 판으로 이어지고, 액트면 그 액트의 1번 방부터 새 판을 연다.</summary>
    public required DefRef<StageDef> To { get; init; }
}

/// <summary>앵커 <c>At</c> 에 놓인 물건 하나.</summary>
public sealed record RoadGiftDef
{
    public required DefRef<PickupDef> Pickup { get; init; }
    public string At { get; init; } = "";
}

/// <summary>
/// 싸우는 구간 하나. 주인공이 나가는 길목에 다가서거나 구간 안에서 먼저 주문을 쏘면 앞뒤 길목이 막히고, 그 안의 무리가 모두 쓰러져야 다시 열린다.
/// </summary>
public sealed record RoadLegDef
{
    /// <summary>들어오는 길목과 나가는 길목. 앵커 <c>이름</c> 과 <c>이름_to</c> 를 잇는 선이다. 길의 끝에 있는 구간은 나가는 길목을 비운다(닫힌 문이 막고 있다).</summary>
    public string In { get; init; } = "";
    public string Out { get; init; } = "";
    /// <summary>이 구간에서 쓰러진 주인공이 다시 깨어나는 자리. 비우면 길의 처음.</summary>
    public string? Wake { get; init; }
    public IReadOnlyList<RoadFolkDef> Folk { get; init; } = [];
    /// <summary>끝까지 깨어나지 않는 석상. 머무는 적의 석상과 같은 모습으로 앵커 <c>이름</c> 에 서서 <c>이름_to</c> 를 바라본다.</summary>
    public IReadOnlyList<string> Statues { get; init; } = [];
}

/// <summary>구간에 머무는 적 하나. 앵커 <c>이름</c> 에 서서 <c>이름_to</c> 를 바라본다.</summary>
public sealed record RoadFolkDef
{
    public required DefRef<EnemyDef> Enemy { get; init; }
    public string At { get; init; } = "";
    /// <summary>엎드려 비는 중(아니면 서서 바라본다).</summary>
    public bool Prays { get; init; }
    /// <summary>석상으로 서 있다가 그 자리에서 깨어난다. 깨어나기 전에는 적이 아니라 길에 놓인 돌이다.</summary>
    public bool Statue { get; init; }
    /// <summary>한 번 깨어난 석상은 쓰러진 주인공이 돌아왔을 때 여기 서서 기다린다.</summary>
    public string? Again { get; init; }
}
