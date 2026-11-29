using DiabloDefenceRemastered.Tests.Sim;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Tests.Combat;

namespace DiabloDefenceRemastered.Tests.Enemies;

/// <summary>
/// 원소 죽음 연출(2026-11-30): 처치될 때 얼어 있었으면 <c>DeathMark.Shatter</c>(얼음이 탐보다 먼저), 타고 있었으면 <c>Burnt</c>, 아니면 None.
/// 무너짐(정리)은 원소와 상관없이 None — 연기처럼 사라짐(<see cref="CollapseVanishTests"/>).
/// </summary>
public class DeathMarkTests
{
    private static GameDefs Defs => Wp4Data.Defs;

    [Theory]
    [InlineData(0f, 0f, DeathMark.None)]
    [InlineData(2f, 0f, DeathMark.Burnt)]
    [InlineData(0f, 1f, DeathMark.Shatter)]
    [InlineData(2f, 1f, DeathMark.Shatter)]
    public void DamageKill_MarksElementState(float burn, float frozen, DeathMark expected)
    {
        var (w, e, t) = Spawn();
        e.BurnTime = burn;
        e.FrozenTime = frozen;
        e.Dead = true;
        e.KillCause = KillCause.Damage;
        t.Step();
        Assert.Equal(expected, Assert.Single(w.Presentation.Corpses.AsSpan().ToArray()).Mark);
    }

    [Fact]
    public void Collapse_NoMark()
    {
        var (w, e, t) = Spawn();
        e.BurnTime = 2f;
        e.FrozenTime = 1f;
        w.CollapseEnemies();
        t.Step();
        var corpse = Assert.Single(w.Presentation.Corpses.AsSpan().ToArray());
        Assert.True(corpse.Vanish);
        Assert.Equal(DeathMark.None, corpse.Mark);
    }

    /// <summary>얼어 깨지거나 타 죽은 몸은 시체 폭발·포이즌 익스플로전에 쓸 시체를 남기지 않는다(2026-11-30 사용자 결정).</summary>
    [Theory]
    [InlineData(0f, 0f, true)]
    [InlineData(2f, 0f, false)]
    [InlineData(0f, 1f, false)]
    public void Kill_LeavesExplodableCorpse_OnlyWhenUnmarked(float burn, float frozen, bool corpse)
    {
        var t = CombatKit.World();
        CombatKit.ClearWeapons(t.World);
        var e = t.AddEnemy(t.World.Hero.Pos + new Vector2(120f, 0f));
        e.BurnTime = burn;
        e.FrozenTime = frozen;
        t.World.Damage.ToEnemy(e.Id, 99999f, 0f, 0f, -1);
        t.Step();
        Assert.Equal(corpse ? 1 : 0, t.World.Combat.Corpses.Count);
    }

    private static (World W, Enemy E, TestWorld T) Spawn()
    {
        var t = new TestWorldBuilder().WithDefs(Defs).WithModules(FakeArena.Modules(weapons: false)).WithPresentation(true).Build();
        var w = t.World;
        var def = Defs.Enemies.All.First(d => d.Rank == DefRank.Normal && d.Sprites.IsBound);
        var e = EnemyFactory.Create(w, def, EnemyRank.Normal, [], w.Hero.Pos + new Vector2(300f, 0f), new SpawnContext(SpawnSource.Interval, EntityId.None));
        return (w, e, t);
    }
}
