using DiabloDefenceRemastered.Core.Sim.Projectiles;
using DiabloDefenceRemastered.Tests.Enemies;
using DiabloDefenceRemastered.Tests.Sim;

namespace DiabloDefenceRemastered.Tests.Combat;

/// <summary>아르켄의 검기와 균열(<see cref="BladeWave"/>): 실제 투사체 시스템으로 날려 닿은 자리만 한 번 맞는지, 기둥 뒤가 안전한지 본다.</summary>
public sealed class BladeWaveTests
{
    private const string Slash = "pj_royal_slash", Rift = "pj_royal_rift";
    private static ProjectileDef Def(string id) => Wp4Data.Defs.Projectiles.Get(id);

    private static TestWorld World(Func<INavWorld, INavWorld>? nav = null)
    {
        var t = CombatKit.World();
        CombatKit.ClearWeapons(t.World);
        t.Hero.Hp = t.Hero.MaxHp = 1000f;
        if (nav is not null) t.World.Nav = nav(t.World.Nav);
        t.Step();
        return t;
    }

    /// <summary>한 번 날려 끝날 때까지 맞은 횟수와 첫 틱.</summary>
    private static (int Hits, int First) Fly(TestWorld t, string id, Vector2 from, Vector2 dir)
    {
        var shot = t.World.Spawner.SpawnProjectile(new EnemyProjectileSpawn(Def(id), from, dir, 10, EntityId.None, EntityId.Hero));
        int hits = 0, first = -1, i = 0;
        for (; i < 180 && t.World.Projectiles.TryGet(shot, out _); i++)
        {
            var hp = t.Hero.Hp;
            t.Step();
            if (t.Hero.Hp >= hp) continue;
            hits++;
            if (first < 0) first = i;
        }
        Assert.InRange(i, 1, 179);   // 사거리 끝에서 사라진다
        return (hits, first);
    }

    // 화면 방향 dir 로 날 때, 바닥에서 옆으로 side 만큼 떨어진 자리(화면 px)
    private static Vector2 Aside(Vector2 dir, float side)
    {
        var g = BladeWave.Side(BladeWave.Front(dir)) * side;
        return new Vector2(g.X, g.Y * .5f);
    }

    [Theory]
    [InlineData(Slash)]
    [InlineData(Rift)]
    public void Wave_HitsOnce_AcrossTheScreen_AndOnlyInsideItsWidth(string id)
    {
        var def = Def(id);
        for (int i = 0; i < 16; i++)
        {
            var (sin, cos) = MathF.SinCos(i * MathF.PI / 8f);
            var dir = new Vector2(cos, sin);
            foreach (float distance in new[] { 60f, 320f, def.Range!.Value - 40f })
            {
                float width = BladeWave.Width(def.Wave!, distance / def.Range.Value);
                foreach (var (side, hit) in new[] { (0f, true), (width * .8f, true), (-width * .8f, true), (width + 30f, false), (-width - 30f, false) })
                {
                    var t = World();
                    var from = t.Hero.Pos - dir * distance - Aside(dir, side);
                    var (hits, first) = Fly(t, id, from, dir);
                    Assert.True(hits == (hit ? 1 : 0), $"{id} {i * 22.5f}° {distance}px 옆 {side:0}: {hits}번");
                    // 눈에 보이는 앞날이 닿는 때에 맞는다
                    if (hit && side == 0f) Assert.InRange(first, (distance - 40f) / def.Speed!.Value * 60f - 2f, distance / def.Speed.Value * 60f + 1f);
                }
            }
        }
    }

    [Fact]
    public void Wave_IsCutOnlyWhereAPillarStands()
    {
        // 앞 150px 에 반폭 24px 기둥. 바로 뒤는 안전하고, 기둥 옆을 지나는 폭은 그대로 날아온다.
        foreach (var (y, hit) in new[] { (0f, false), (52f, true), (-52f, true) })
        {
            var t = World();
            var from = t.Hero.Pos - new Vector2(300f, y);
            t.World.Nav = new PillarNav(t.World.Nav, from + new Vector2(150f, 0f), 24f);
            Assert.Equal(hit ? 1 : 0, Fly(t, Slash, from, Vector2.UnitX).Hits);
        }
    }

    [Fact]
    public void Wave_DoesNotStartBeyondAWall()
    {
        var t = World();
        var king = t.Hero.Pos - new Vector2(120f, 0f);
        t.World.Nav = new WallNav(t.World.Nav, king.X + 20f);
        var owner = t.AddEnemy(king);
        t.World.Spawner.SpawnProjectile(new EnemyProjectileSpawn(Def(Slash), king + new Vector2(60f, 0f), Vector2.UnitX, 10, owner.Id, EntityId.Hero));
        var hp = t.Hero.Hp;
        t.Step(90);
        Assert.Equal(hp, t.Hero.Hp);
    }

    [Fact]
    public void WaveData_CoversTheScreenAndGrowsWithoutPiercingWalls()
    {
        foreach (var id in new[] { Slash, Rift })
        {
            var def = Def(id);
            Assert.Equal((2, 2), (def.Wave!.Width.Length, def.Wave.Bow.Length));
            Assert.True(def.Wave.Width[1] >= def.Wave.Width[0] && def.Wave.Width[0] > 0f);
            Assert.True(def.Range >= 640f, "화면 가운데에서 끝까지");
            Assert.False(def.BlockedByObstacles);   // 벽은 갈래마다 잰다
            Assert.NotNull(def.Speed);
        }
        Assert.False(Def(Slash).Wave!.Ground);
        Assert.True(Def(Rift).Wave!.Ground);
    }
}
