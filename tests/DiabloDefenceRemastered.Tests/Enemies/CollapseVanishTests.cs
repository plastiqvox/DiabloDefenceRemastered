using DiabloDefenceRemastered.Tests.Sim;
using DiabloDefenceRemastered.Core.Sim.Enemies;

namespace DiabloDefenceRemastered.Tests.Enemies;

/// <summary>
/// 무너짐은 연기처럼 사라짐(2026-11-15 사용자 결정 "연기처럼 사라지는건?" — "갑자기 다 죽는 현상"이 버그처럼 보였다):
/// <c>KillCause.Collapse</c> 의 시체 신호는 <c>Vanish</c>(그리기: 시체 대신 잿빛으로 바래며 흐려지고 연기, 소리: 죽음 소리 없음), 처치는 그대로 시체.
/// </summary>
public class CollapseVanishTests
{
    private static GameDefs Defs => Wp4Data.Defs;

    [Fact]
    public void Collapse_CorpseVanishes_DamageKill_NormalCorpse()
    {
        var t = new TestWorldBuilder().WithDefs(Defs).WithModules(FakeArena.Modules(weapons: false)).WithPresentation(true).Build();
        var w = t.World;
        var def = Defs.Enemies.All.First(e => e.Rank == DefRank.Normal && e.Sprites.IsBound);
        var killed = EnemyFactory.Create(w, def, EnemyRank.Normal, [], w.Hero.Pos + new Vector2(300f, 0f), new SpawnContext(SpawnSource.Interval, EntityId.None));
        EnemyFactory.Create(w, def, EnemyRank.Normal, [], w.Hero.Pos + new Vector2(-300f, 0f), new SpawnContext(SpawnSource.Interval, EntityId.None));
        killed.Dead = true;
        killed.KillCause = KillCause.Damage;
        w.CollapseEnemies();
        t.Step();
        var corpses = w.Presentation.Corpses.AsSpan().ToArray();
        Assert.Equal(2, corpses.Length);
        Assert.Single(corpses, c => c.Vanish);
        Assert.Single(corpses, c => !c.Vanish);
    }
}
