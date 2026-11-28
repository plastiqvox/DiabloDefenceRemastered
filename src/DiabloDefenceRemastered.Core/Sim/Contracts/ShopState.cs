namespace DiabloDefenceRemastered.Core.Sim.Contracts;

/// <summary>상인 카드 종류(v0.9, 6.19): 장비(그리스월드·아드리아) / 물약 칸 강화(페핀).</summary>
public enum ShopCardKind : byte { Equip, Potion }

/// <summary>
/// 상인 카드 한 장(v0.9, 6.19). <paramref name="Item"/> = 장비 카드의 굴린 장비(물약 카드는 null), <paramref name="Upgrade"/> = 물약 카드의 종류(장비 카드는 뜻 없음),
/// <paramref name="Price"/> = 지금 값, <paramref name="Bought"/> = 장비 카드는 "산 것"(자리를 지켜 어둡게), 물약 카드는 "살 수 없음"(다 올림·칸 가득 — 기획 12.8).
/// 칸끼리 막지 않으므로(v0.9.1 — 지팡이 + 방패 함께) "빠지는 칸" 자리를 두지 않는다.
/// </summary>
public sealed record ShopCard(ShopCardKind Kind, EquipItem? Item, PotionUpgrade Upgrade, int Price, bool Bought);

/// <summary>
/// 상인 방 상태(v0.9, 설계서 6.19 — 계약 WP1g, 방 수명 → <c>RoomState.Shop</c>). 물건은 상인 방에 <b>들어오는 틱</b>에 <c>RunSession</c> 이 <c>ShopStock.Create</c>(상인 전용 난수 흐름 —
/// 방 난수를 쓰지 않음)로 정한다. 쓰기: <c>RunSession</c>(만들기), WP3 <see cref="IShop"/>(사기·다시 굴리기·떠나기·열기). 읽기: <c>RoomFlow</c>(<see cref="Visited"/> 전에는 문이 안 열림,
/// <see cref="Open"/> 이면 나가지 못함), WP5(상인 그리기), WP6(상인 창), WP4(자동 조작), WP7(해시).
/// </summary>
public sealed class ShopState
{
    public required string MerchantId { get; init; }
    /// <summary>카드(장비 상인은 <c>kinds</c> 순, 페핀은 <c>upgrades</c> 순 — 최대 셋, <c>Choice1~3</c>).</summary>
    public List<ShopCard> Cards { get; } = [];
    /// <summary>이 방에서 누른 다시 굴리기 수(다음 값 = <c>reroll_price + reroll_step × Rerolls</c>, 흐름 = <c>RunSeeds.Shop(…, Rerolls, 카드)</c>).</summary>
    public int Rerolls { get; set; }
    /// <summary>창이 열려 있음(시간 멈춤 — 레벨업 창과 같은 멈춤).</summary>
    public bool Open { get; set; }
    /// <summary>한 번이라도 닫았음 = 보상 받음(문이 열림).</summary>
    public bool Visited { get; set; }
    /// <summary>반지 둘이 찬 채 반지를 고른 카드 번호(−1 = 없음) — 창이 "바꿀 반지" 둘로 바뀐다.</summary>
    public int RingPending { get; set; } = -1;

    /// <summary>
    /// 행상 문·진열대 자리(2026-11-28 사용자 "몬스터를 모두 물리친 뒤 가장자리 문을 열고 나오고, 문 앞에 진열대" — <c>ShopDoor.Find</c>, 들어오는 틱에 정함).
    /// 없으면(맵에 자리가 없음·합성 시험) 예전처럼 보상 자리(<c>RoomState.RewardSpot</c>)에 선다.
    /// </summary>
    public ShopPlace? Place { get; set; }
    /// <summary>행상 문이 열리기 시작한 <c>World.Tick</c>(보상 단계에 들어간 틱). 아직이면 −1 — 그동안 문은 닫혀 있고 상인은 안 보인다.</summary>
    public int DoorTick { get; set; } = -1;

    /// <summary>문이 다 열리는 데 걸리는 틱(0.6초).</summary>
    public const int DoorOpenTicks = 36;
    /// <summary>문에서 서는 자리까지 걷는 틱(1.4초).</summary>
    public const int WalkTicks = 84;

    /// <summary>상인이 진열대 뒤에 다 선 틱(그 전엔 창을 열지 않음). 자리가 없으면 0(곧바로).</summary>
    public int ArriveTick => Place is null ? 0 : DoorTick < 0 ? int.MaxValue : DoorTick + DoorOpenTicks + WalkTicks;

    /// <summary>문 열림 0..1(<paramref name="tick"/> 시점 — 그리기는 소수 틱).</summary>
    public float DoorOpen(float tick) => DoorTick < 0 ? 0f : Math.Clamp((tick - DoorTick) / DoorOpenTicks, 0f, 1f);

    /// <summary>상인 자리(문 → 서는 자리, 걷는 동안 고르게). 문이 다 열리기 전이면 null(안 보임). 자리가 없으면 null.</summary>
    public Vector2? MerchantPos(float tick)
    {
        if (Place is not { } p || DoorTick < 0 || tick < DoorTick + DoorOpenTicks * 0.5f) return null;
        var t = Math.Clamp((tick - DoorTick - DoorOpenTicks * 0.5f) / (DoorOpenTicks * 0.5f + WalkTicks), 0f, 1f);
        return Vector2.Lerp(p.Door, p.Stand, t);
    }

    /// <summary>걷는 중인가(그리기 — 걷기 클립).</summary>
    public bool Walking(float tick) => Place is not null && DoorTick >= 0 && tick >= DoorTick + DoorOpenTicks * 0.5f && tick < ArriveTick;
}

/// <summary>
/// 행상 문 자리(2026-11-28 — <c>ShopDoor.Find</c>). 윗벽(북서·북동 — <paramref name="Side"/>)의 하위 칸 두 줄(<paramref name="Slot"/>·+1 — 맵 문에서 떨어진 줄)의 벽 안쪽 면에 문,
/// 안쪽으로 차례로 <paramref name="Stand"/>(상인)·<paramref name="Stall"/>(진열대 가운데)·<paramref name="Front"/>(손님 — 가까이 오면 창이 열림). 모두 월드 px.
/// <paramref name="Along"/> = 벽을 따라가는 화면 방향(단위 — 문·진열대 그리기), <paramref name="Inward"/> = 벽에서 방 안쪽 화면 방향(단위).
/// </summary>
public sealed record ShopPlace(GateSide Side, int Slot, Vector2 Door, Vector2 Stand, Vector2 Stall, Vector2 Front, Vector2 Along, Vector2 Inward);
