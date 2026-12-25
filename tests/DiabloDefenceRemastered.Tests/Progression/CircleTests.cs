using System.Text.Json.Nodes;
using DiabloDefenceRemastered.Core.Sim.Progression;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Progression;

/// <summary>
/// 주문 서클(2026-11-17 사용자 결정 "스펠들 서클을 매겨야겠어 — 더 좋은 게 너무 명확함", "방 깊이로", 대가 = 마나·쿨·긴 시전):
/// 서클 상한 계산(<see cref="Build.CircleCap(IReadOnlyList{int}, int, int)"/>)과 실제 데이터.
/// </summary>
public class CircleTests
{
    [Theory]
    [InlineData(1, 1, 2)]   // 1번 방: 서클 1·2
    [InlineData(1, 2, 2)]
    [InlineData(1, 3, 3)]   // 3번 방부터 3
    [InlineData(1, 6, 4)]
    [InlineData(1, 7, 5)]
    [InlineData(1, 9, 5)]
    public void CircleCap_ByRoomNumber(int act, int number, int cap) =>
        Assert.Equal(cap, Build.CircleCap([1, 1, 3, 5, 7], act, number));

    [Fact]
    public void CircleCap_LaterActOrNoRule_Unlimited()
    {
        Assert.Equal(int.MaxValue, Build.CircleCap([1, 1, 3, 5, 7], 2, 1));
        Assert.Equal(int.MaxValue, Build.CircleCap([], 1, 1));
    }

    /// <summary>시전 시간(2026-12-25 사용자 "같은 서클끼리 맞추자"): 지금 나오는 주문은 1서클 0.2초, 2~4서클 0.3초, 5서클 0.5초. 즉시 쓰는 주문(실드·텔레포트)과 채널은 뺀다.</summary>
    [Fact]
    public void RealData_SameCircleSharesCastTime()
    {
        var n = 0;
        foreach (var w in Art.RealArtDefs.Defs.Weapons.All)
        {
            if (!w.Offered || w.BaseWeapon is not null || !Build.InProgression(w.Element) || w.CastTime <= 0f || w.Base.ContainsKey("channel")) continue;
            Assert.True(w.CastTime == w.Circle switch { 1 => 0.2f, 5 => 0.5f, _ => 0.3f }, $"{w.Id}(서클 {w.Circle}) 시전 {w.CastTime}초");
            n++;
        }
        Assert.Equal(17, n);
    }

    [Fact]
    public void RealData_EveryWeaponHasCircle_HigherKeySpellsCostMore()
    {
        var spells = new List<(int Circle, float Mana, float Cast, string Id)>();
        foreach (var f in Directory.GetFiles(Path.Combine(RealData.Dir, "weapons"), "*.json"))
            foreach (var w in (JsonArray)RealData.Read("weapons/" + Path.GetFileName(f))["weapons"]!)
            {
                var id = (string)w!["id"]!;
                Assert.True(w["circle"] is not null, $"{id} 에 circle 이 없다");
                if (w["active"] is not null && (bool)w["active"]!)
                    spells.Add(((int)w["circle"]!, (float)w["mana_cost"]!, (float)w["cast_time"]!, id));
            }
        // 키 주문: 서클이 높으면 같은 서클 이하의 어느 주문보다 마나·시전이 적지 않다(서클 n 의 최소 ≥ 서클 n−1 의 최소)
        var byCircle = spells.GroupBy(s => s.Circle).OrderBy(g => g.Key).ToList();
        for (var i = 1; i < byCircle.Count; i++)
        {
            Assert.True(byCircle[i].Min(s => s.Mana) >= byCircle[i - 1].Min(s => s.Mana), $"서클 {byCircle[i].Key} 의 가장 싼 주문이 서클 {byCircle[i - 1].Key} 보다 싸다");
            Assert.True(byCircle[i].Min(s => s.Cast) >= byCircle[i - 1].Min(s => s.Cast), $"서클 {byCircle[i].Key} 의 가장 빠른 시전이 서클 {byCircle[i - 1].Key} 보다 빠르다");
        }
    }
}
