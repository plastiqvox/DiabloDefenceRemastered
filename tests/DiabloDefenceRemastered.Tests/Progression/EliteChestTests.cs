using DiabloDefenceRemastered.Core.Sim.Progression;
using DiabloDefenceRemastered.Tests.Art;
using DiabloDefenceRemastered.Tests.Combat;

namespace DiabloDefenceRemastered.Tests.Progression;

/// <summary>정예 상자를 연 뒤 빈 상자가 남는다(2026-12-23). 실데이터 <c>elite_chest</c> — 남은 상자는 다시 집히지 않고 문·보상 줄을 막지 않는다.</summary>
public class EliteChestTests
{
    private static Pickup Chest(World w) => w.Pickups.Items.ToArray().Single(p => !p.Removed && p.Def.Id == "elite_chest");

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void Opened_GivesUpgradesOnce_LeavesEmptyChest(int uses)
    {
        var t = CombatKit.World(RealArtDefs.Defs);
        var w = t.World;
        CombatKit.SetWeapon(w, 0, w.Defs.Weapons.All.First(d => d.MaxLevel > 3).Id, 1);    // 올릴 것이 있어야 강화 창이 뜬다
        var chest = CombatKit.Drop(w, "elite_chest", w.Hero.Pos, uses);
        chest.GatesExit = true;
        t.Step();
        Assert.Equal(uses, w.Progression!.PendingRewards);
        Assert.Same(chest, Chest(w));
        Assert.True(chest.Emptied);
        Assert.False(chest.GatesExit);
        t.Step();
        t.Step();
        Assert.Equal(uses, w.Progression.PendingRewards);                                  // 밟고 서 있어도 다시 받지 않는다
    }

    [Fact]
    public void EmptyChest_StaysWhereOpened_WhenRoomIsCleared()
    {
        var defs = RealArtDefs.Defs;
        var t = new TestWorldBuilder().WithDefs(defs).WithRoom(RoomPhase.Cleanup, reward: defs.Rewards.Get("reward_tome"), fakeSpawner: false).WithModules(CombatKit.Modules()).Build();
        var w = t.World;
        var at = w.Hero.Pos + new Vector2(0f, 90f);
        var empty = CombatKit.Drop(w, "elite_chest", at, 1);
        empty.RewardStage = RewardPickupStage.Dropped;
        for (var i = 0; i < 600 && w.Room!.Phase == RoomPhase.Cleanup; i++) t.Step();
        Assert.Equal(RoomPhase.Reward, w.Room!.Phase);
        Assert.Equal(at, empty.Pos);
        Assert.False(empty.GatesExit);
    }
}
