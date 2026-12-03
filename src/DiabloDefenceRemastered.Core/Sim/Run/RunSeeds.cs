namespace DiabloDefenceRemastered.Core.Sim.Run;

/// <summary>
/// 판 씨앗 → 방마다 씨앗 (v0.7, 설계서 3.6 결정 2 — 계약·구현 WP1e). SplitMix64 섞기 한 곳이다.
/// <b>씨앗 이름(소금)·섞는 순서를 바꾸면 모든 판이 바뀐다</b> — 같은 씨앗의 기록·<c>--room</c> 같음이 깨지므로 계약이다(11.3, 메인 세션).
/// 방마다 따로라 "앞 방 플레이와 상관없이 같은 순번 방의 생성이 같다"(기획 2.5)가 구조로 선다.
/// </summary>
public static class RunSeeds
{
    private const ulong FlowSalt = 0x464C4F575F524F4Ful;   // "FLOW_ROO"
    private const ulong RoomSalt = 0x524F4F4D5F574F52ul;   // "ROOM_WOR"
    private const ulong ShopSalt = 0x53484F505F535443ul;   // "SHOP_STC"

    /// <summary>판 흐름(방 맵·들어오는 문·출구 문 수·보상 후보 — <see cref="RunPlanner"/>). <paramref name="number"/> = <c>RoomDef.Number</c>(보이는 번호, v0.7.1).</summary>
    public static ulong Flow(ulong runSeed, int act, int number) => Mix(runSeed, FlowSalt, act, number);

    /// <summary>방 <c>World</c> 의 <c>SimRandom</c> 씨앗.</summary>
    public static ulong Room(ulong runSeed, int act, int number) => Mix(runSeed, RoomSalt, act, number);

    /// <summary>
    /// 상인 전용 흐름(v0.9, 6.19 "물건을 정하는 때" — 계약): 방 <c>(act, number)</c> 의 다시 굴리기 <paramref name="rerolls"/> 번째, 카드 <paramref name="card"/>(0부터).
    /// 방 난수(<see cref="Room"/> 의 <c>SimRandom</c>)를 하나도 쓰지 않아 상인 방이든 아니든 그 방의 적·드롭이 같다. 카드마다 흐름이 따로라 정의 표에 접사를 더해도 다른 칸 카드가 밀리지 않는다.
    /// </summary>
    public static ulong Shop(ulong runSeed, int act, int number, int rerolls, int card)
    {
        var x = Mix(runSeed, ShopSalt, act, number);
        x = SplitMix64(x ^ (uint)rerolls);
        return SplitMix64(x ^ ((ulong)(uint)card << 32));
    }

    private const ulong RiskSalt = 0x5249534B5F444F52ul;   // "RISK_DOR"

    /// <summary>
    /// 위험 문 흐름(2026-12-03 — <c>rules.rooms.rewards.risk</c>): 방 <c>(act, number)</c>(문이 열리는 방)의 [0, 1) 두 개 — 위험 문이 생기나·어느 문인가.
    /// 다른 흐름을 하나도 쓰지 않아 위험 문 규칙을 켜고 꺼도 방 맵·보상 후보·적·드롭이 그대로다.
    /// </summary>
    public static (float Roll, float Pick) Risk(ulong runSeed, int act, int number)
    {
        var x = Mix(runSeed, RiskSalt, act, number);
        var y = SplitMix64(x);
        return (Unit(x), Unit(y));
    }

    private const ulong ElementSalt = 0x454C454D5F444F52ul;   // "ELEM_DOR"

    /// <summary>
    /// 원소 표시 문 흐름(2026-12-04 — gdd 74.4, <c>cards.element_tag</c>): 방 <c>(act, number)</c>(문이 열리는 방)의 문 <paramref name="gate"/>(출구 순서)에 [0, 1) 두 개 —
    /// 가진 주문의 원소로 하나(<c>element_owned_chance</c> 와 견줌)·몇 번째를 고르나. 위험 문처럼 다른 흐름을 쓰지 않는다.
    /// </summary>
    public static (float Roll, float Pick) Element(ulong runSeed, int act, int number, int gate)
    {
        var x = SplitMix64(Mix(runSeed, ElementSalt, act, number) ^ (uint)gate);
        var y = SplitMix64(x);
        return (Unit(x), Unit(y));
    }

    private static float Unit(ulong x) => (x >> 40) * (1f / (1 << 24));

    private static ulong Mix(ulong seed, ulong salt, int act, int number)
    {
        var x = SplitMix64(seed ^ salt);
        x = SplitMix64(x ^ (uint)act);
        return SplitMix64(x ^ ((ulong)(uint)number << 32));
    }

    /// <summary>SplitMix64 한 걸음(Steele·Lea·Flood 2014 의 섞기 함수).</summary>
    public static ulong SplitMix64(ulong z)
    {
        unchecked
        {
            z += 0x9E3779B97F4A7C15ul;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9ul;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBul;
            return z ^ (z >> 31);
        }
    }
}
