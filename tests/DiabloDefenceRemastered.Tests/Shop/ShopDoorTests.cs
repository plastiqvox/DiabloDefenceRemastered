using DiabloDefenceRemastered.Core.Data.Loading;
using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Core.Sim.Shops;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Shops;

/// <summary>
/// 윗벽의 출구 문 사이에서 행상 문 자리를 찾는다.
/// 행상 문 자리(<see cref="ShopDoor"/>)·문 열림·걸어 나옴·다 나온 뒤 상인 앞에서만 창이 열림.
/// </summary>
public class ShopDoorTests
{
    private static readonly Lazy<GameDefs> Real = new(() =>
    {
        var ctx = GameModules.CreateContext();
        var data = DataLoader.Load(RealData.Dir, ctx.Parts, ctx.Validators);
        Assert.False(data.HasErrors, string.Join("\n", data.Errors));
        return data.Defs;
    });

    private static RunSession PeddlerRoom(string? map = null) =>
        new(Real.Value, GameModules.CreateContext(),
            new RunStart(5, Real.Value.Stages.Get("stage_cathedral"), null, new RunOptions { God = true, ForceReward = "reward_peddler", ForceMap = map }, 3));

    /// <summary>성당 방 맵마다(거울판 포함) 윗벽에 자리가 있고, 문은 맵 문 칸과 떨어졌고, 상인·손님 자리는 걸을 수 있는 바닥이다. 같은 맵이면 같은 자리.</summary>
    [Fact]
    public void RealCathedralRooms_HavePlace_OnUpperWall_AwayFromGates_OnFloor()
    {
        foreach (var map in Real.Value.Maps.All.Where(m => m.Id.StartsWith("cathedral_room_", StringComparison.Ordinal)))
            foreach (var id in new[] { map.Id, map.Id + "@m" })
            {
                var w = PeddlerRoom(id).World;
                var p = w.Room!.Shop!.Place;
                Assert.True(p is not null, id);
                Assert.True(p.Side is GateSide.Nw or GateSide.Ne, id);
                var iso = w.Arena!.Iso;
                foreach (var spot in new[] { p.Stand, p.Front })
                {
                    var t = iso.ToTile(spot);
                    Assert.True(w.Arena.IsWalkable((int)MathF.Round(t.Tx), (int)MathF.Round(t.Ty)), $"{id} {spot}");
                }
                var door = iso.ToTile(p.Door);
                foreach (var zone in w.Gates.Values)
                    foreach (var c in zone.Cells)
                        Assert.True(Vector2.Distance(new Vector2(door.Tx, door.Ty), new Vector2(c.X, c.Y)) >= ShopDoor.GateGap - 1e-3f, $"{id} {zone.GateId}");
                Assert.Equal(p, ShopDoor.Find(w));
            }
    }

    /// <summary>정리가 끝나 보상 단계에 들어가는 틱에 문이 열리기 시작하고, 상인은 줄(보상 자리)에 서지 않는다.</summary>
    [Fact]
    public void Clear_StartsDoor_MerchantWalksFromDoorToStand()
    {
        var s = PeddlerRoom();
        var w = s.World;
        var shop = w.Room!.Shop!;
        Assert.Equal(-1, shop.DoorTick);
        Assert.Null(shop.MerchantPos(w.Tick));
        Assert.True(RoomFlow.CheatClear(w));
        var door = Assert.Single(w.Presentation.Cues.AsSpan().ToArray(), c => c.Kind == CueKind.MorgDoor);
        Assert.Equal(shop.Place!.Door, door.Pos);
        Assert.Equal(w.Tick, door.Tick);
        Assert.Equal(w.Tick, shop.DoorTick);
        Assert.Equal(0f, shop.DoorOpen(w.Tick));
        Assert.Equal(1f, shop.DoorOpen(w.Tick + ShopState.DoorOpenTicks));
        Assert.Null(shop.MerchantPos(w.Tick));                                    // 문이 반쯤 열리기 전엔 안 보임
        Assert.Equal(shop.Place!.Door, shop.MerchantPos(w.Tick + ShopState.DoorOpenTicks / 2f));
        Assert.True(shop.Walking(w.Tick + ShopState.DoorOpenTicks));
        Assert.Equal(shop.Place.Stand, shop.MerchantPos(shop.ArriveTick));
        Assert.False(shop.Walking(shop.ArriveTick));
    }

    /// <summary>창은 상인이 다 걸어 나온 뒤(<see cref="ShopState.ArriveTick"/>), 상인 앞 손님 자리(<see cref="ShopPlace.Front"/>)에서만 열린다.</summary>
    [Fact]
    public void Open_OnlyAfterArrival_AtFront()
    {
        var t = ShopKit.Room(merchantId: TestDefs.SmithId);
        var w = t.World;
        var shop = w.Room!.Shop!;
        var hero = w.Hero.Pos;
        var along = new Vector2(-0.894f, 0.447f);
        var inward = new Vector2(0.894f, 0.447f);
        var door = hero + new Vector2(0f, -200f);
        shop.Place = new ShopPlace(GateSide.Nw, 0, door, door + inward * 70f, door + inward * 110f, along, inward);
        shop.DoorTick = w.Tick;

        t.PlaceHero(shop.Place.Front);
        t.AppTick();
        Assert.False(shop.Open);                                                   // 아직 걸어 나오는 중
        while (w.Tick < shop.ArriveTick) t.AppTick();
        t.AppTick();
        Assert.True(shop.Open);
        Assert.Equal(shop.Place.Front, ShopService.Spot(w));

        // 예전 보상 자리(상인이 서던 곳)는 이제 열지 않음
        var u = ShopKit.Room(merchantId: TestDefs.SmithId);
        var us = u.World.Room!.Shop!;
        us.Place = shop.Place with { Front = u.World.Hero.Pos + new Vector2(0f, -400f) };
        us.DoorTick = 0;
        while (u.World.Tick < us.ArriveTick) u.AppTick();
        u.PlaceHero(u.World.Room.RewardSpot);
        u.AppTick();
        Assert.False(us.Open);
    }
}
