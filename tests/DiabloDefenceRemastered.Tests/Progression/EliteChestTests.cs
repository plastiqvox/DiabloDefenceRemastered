using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Pickups;
using DiabloDefenceRemastered.Core.Sim.Progression;
using DiabloDefenceRemastered.Tests.Art;
using DiabloDefenceRemastered.Tests.Combat;

namespace DiabloDefenceRemastered.Tests.Progression;

/// <summary>정예 상자를 연 뒤 빈 상자가 남는다(2026-12-23). 실데이터 <c>elite_chest</c> — 남은 상자는 다시 집히지 않고 문·보상 줄을 막지 않는다.</summary>
public class EliteChestTests
{
    /// <summary>x 가 <paramref name="wallX"/> 보다 작은 쪽이 모두 벽이다.</summary>
    private sealed class BackWall(INavWorld inner, float wallX) : INavWorld
    {
        public float Clearance(Vector2 p) => MathF.Min(inner.Clearance(p), p.X - wallX);
        public bool HasClearLine(Vector2 a, Vector2 b, float radius) => MathF.Min(a.X, b.X) - radius > wallX && inner.HasClearLine(a, b, radius);
        public bool ProjectileLineClear(Vector2 a, Vector2 b) => MathF.Min(a.X, b.X) > wallX;
        public bool IsInsideMap(Vector2 p) => inner.IsInsideMap(p);
        public float PathLength(Vector2 from, Vector2 to, float radius, float maxLength) => inner.PathLength(from, to, radius, maxLength);
        public float PathLengthToHero(Vector2 from, float radius, float maxLength) => inner.PathLengthToHero(from, radius, maxLength);
        public bool TryPathStep(Vector2 from, Vector2 to, float radius, out Vector2 next) => inner.TryPathStep(from, to, radius, out next);
    }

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

    /// <summary>이셀라가 쓰러지면 상자와 물약이 등 뒤에 떨어져 유언하는 얼굴을 가리지 않는다. 등 뒤가 벽이면 비스듬히 비킨다(2026-12-31).</summary>
    [Theory]
    [InlineData(1f, 0f, false)]
    [InlineData(0f, 1f, false)]
    [InlineData(1f, 0f, true)]
    public void Isella_LeavesHerBodyInSight(float x, float y, bool wall)
    {
        var t = CombatKit.World(RealArtDefs.Defs);
        var w = t.World;
        var at = w.Hero.Pos + new Vector2(200f, 0f);
        if (wall) w.Nav = new BackWall(w.Nav!, at.X - 50f);
        var e = EnemyFactory.Create(w, w.Defs.Enemies.Get("blackash"), EnemyRank.Normal, [], at, new SpawnContext(SpawnSource.Miniboss, EntityId.None));
        e.Facing = new Vector2(x, y);
        (e.Dead, e.KillCause) = (true, KillCause.Damage);
        t.Step();
        var off = Chest(w).Pos - at;
        Assert.InRange(off.Length(), 63.5f - DeathRewardsSystem.DropScatter, 64.5f + DeathRewardsSystem.DropScatter);
        if (wall) Assert.InRange(off.X, -50f, 20f);
        else Assert.True(Vector2.Dot(Vector2.Normalize(off), new Vector2(-x, -y)) > .95f);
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
