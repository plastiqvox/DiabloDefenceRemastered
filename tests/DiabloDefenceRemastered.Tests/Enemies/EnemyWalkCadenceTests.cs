using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Tests.Sim;

namespace DiabloDefenceRemastered.Tests.Enemies;

public sealed class EnemyWalkCadenceTests
{
    [Theory]
    [InlineData("skeleton")]
    [InlineData("burning_dead")]
    [InlineData("skeleton_archer")]
    [InlineData("mourning_bride")]
    [InlineData("skeleton_captain")]
    [InlineData("zombie")]
    [InlineData("ghoul")]
    [InlineData("rotfeast")]
    [InlineData("blackash")]
    [InlineData("skeleton_king")]
    public void SameSpeed_AllHeadings_HaveSameWalkCadence(string id)
    {
        var t = Wp4Defs.World(Wp4Data.Defs);
        var directions = new[]
        {
            Vector2.UnitX, -Vector2.UnitX, Vector2.UnitY, -Vector2.UnitY,
            new Vector2(1, 1), new Vector2(-1, 1), new Vector2(1, -1), new Vector2(-1, -1),
            new Vector2(2, 1), new Vector2(-2, 1), new Vector2(2, -1), new Vector2(-2, -1),
        };
        foreach (var hasVelocity in new[] { false, true })
        foreach (var heading in directions)
        {
            var direction = Vector2.Normalize(heading);
            var e = Wp4Defs.Spawn(t, id, t.Hero.Pos + new Vector2(100, 0), source: SpawnSource.Boss);
            // 진입 이동으로 전투 행동을 시작하지 않고 실제 데이터의 공통 보행 처리를 통과한다.
            e.Life = LifeState.Entering;
            e.EntryTarget = e.Pos + direction * 200f;
            e.Vel = hasVelocity ? direction * e.MoveSpeed : Vector2.Zero;
            EnemyThinkSystem.Think(t.World, e);

            var set = e.Def.Sprites.Def;
            var expected = e.MoveSpeed / set.BaseSpeed * (e.Def.AnimSpeed > 0f ? e.Def.AnimSpeed : 1f);
            Assert.Equal(ClipKind.Walk, e.Anim.Clip);
            Assert.True(MathF.Abs(expected - e.Anim.Rate) < 1e-5f,
                $"{id} heading={heading} hasVelocity={hasVelocity}: expected {expected}, actual {e.Anim.Rate}");
            Assert.Equal(World.Dt * expected, e.Anim.Time, 5);
            t.World.Enemies.Remove(e.Id);
            t.World.Enemies.Compact();
        }
    }

    [Fact]
    public void HeadingChange_KeepsWalkPhase()
    {
        var t = Wp4Defs.World(Wp4Data.Defs);
        var e = Wp4Defs.Spawn(t, "skeleton", t.Hero.Pos + new Vector2(100, 0));
        e.Life = LifeState.Entering;
        var expected = 0f;
        foreach (var heading in new[] { Vector2.UnitX, Vector2.UnitY, Vector2.Normalize(new Vector2(-1, -1)) })
        {
            e.EntryTarget = e.Pos + heading * 200f;
            e.Vel = heading * e.MoveSpeed;
            expected += World.Dt * e.MoveSpeed / e.Def.Sprites.Def.BaseSpeed;
            EnemyThinkSystem.Think(t.World, e);
            Assert.Equal(expected, e.Anim.Time, 5);
        }
    }
}
