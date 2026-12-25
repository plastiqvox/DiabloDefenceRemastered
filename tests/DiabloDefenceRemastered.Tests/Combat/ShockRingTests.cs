using System.Text.Json;
using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Projectiles;
using DiabloDefenceRemastered.Tests.Data;
using DiabloDefenceRemastered.Tests.Enemies;
using DiabloDefenceRemastered.Tests.Heroes;
using DiabloDefenceRemastered.Tests.Sim;

namespace DiabloDefenceRemastered.Tests.Combat;

/// <summary>아르켄의 파장(<see cref="ShockRing"/>): 어느 쪽에 서 있든 물마루가 지날 때 한 번만 맞고, 기둥 뒤와 굴러 넘은 안쪽은 안전한지 본다.</summary>
public sealed class ShockRingTests
{
    private static readonly ProjectileDef Def = Wp4Data.Defs.Projectiles.Get("pj_royal_ring");

    // Wp4Data 에는 주인공 규칙이 없어 실제 파일에서 회피 규칙만 읽는다
    private static readonly BlinkRulesDef Dodge = RealData.Read("rules/hero.json")["rules"]!["hero"]!["blink"]!.Deserialize<BlinkRulesDef>(TestJson.Options)!;

    private static TestWorld World()
    {
        var t = CombatKit.World();
        CombatKit.ClearWeapons(t.World);
        t.Hero.Hp = t.Hero.MaxHp = 1000f;
        t.Step();
        return t;
    }

    // 바닥에서 angle 쪽으로 distance 만큼 떨어진 자리(화면 px)
    private static Vector2 Off(float angle, float distance) => new Vector2(MathF.Cos(angle), MathF.Sin(angle) * .5f) * distance;

    private static Projectile Slam(TestWorld t, Vector2 at)
    {
        var id = t.World.Spawner.SpawnProjectile(new EnemyProjectileSpawn(Def, at, Vector2.UnitY, 10, EntityId.None, EntityId.Hero));
        Assert.True(t.World.Projectiles.TryGet(id, out var ring));
        return ring;
    }

    private static List<int> Hits(TestWorld t, Projectile ring, Action? each = null)
    {
        var hits = new List<int>();
        int i = 0;
        for (; i < 120 && t.World.Projectiles.TryGet(ring.Id, out _); i++)
        {
            var hp = t.Hero.Hp;
            if (each is null) t.Step();
            else each();
            if (t.Hero.Hp < hp) hits.Add(i);
        }
        Assert.InRange(i, 1, 119);
        return hits;
    }

    [Fact]
    public void Ring_HitsOnce_FromEverySide_WhenItsCrestArrives()
    {
        for (int k = 0; k < 24; k++)
        {
            float angle = MathF.Tau * k / 24f;
            foreach (float distance in new[] { 60f, 120f, Def.Range!.Value - 20f, Def.Range.Value + 40f })
            {
                var t = World();
                var hits = Hits(t, Slam(t, t.Hero.Pos - Off(angle, distance)));
                if (distance > Def.Range.Value)
                {
                    Assert.Empty(hits);
                    continue;
                }
                float arrive = (distance - t.Hero.Radius) / Def.Speed!.Value * 60f;
                Assert.InRange(Assert.Single(hits), arrive - 2f, arrive + 2f);
            }
        }
    }

    [Fact]
    public void Ring_IsSafeBehindAPillar_ButNotBesideIt()
    {
        foreach (var (y, hit) in new[] { (0f, false), (50f, true), (-50f, true) })
        {
            var t = World();
            var from = t.Hero.Pos - new Vector2(160f, y);
            t.World.Nav = new PillarNav(t.World.Nav, from + new Vector2(115f, 0f), 24f);
            var ring = Slam(t, from);
            Assert.Equal(hit ? 1 : 0, Hits(t, ring).Count);
            // 기둥 쪽 갈래만 기둥에서 끝난다
            Assert.InRange(ShockRing.Reach(ring.WaveLanes!, Vector2.UnitX), 105f, 116f);
            Assert.Equal(Def.Range!.Value, ShockRing.Reach(ring.WaveLanes!, -Vector2.UnitX));
        }
    }

    [Fact]
    public void Ring_StartsOnTheKingsSideOfAWall()
    {
        var t = World();
        var king = t.Hero.Pos - new Vector2(120f, 0f);
        float wall = king.X + 20f;
        t.World.Nav = new WallNav(t.World.Nav, wall);
        var owner = t.AddEnemy(king);
        t.World.Spawner.SpawnProjectile(new EnemyProjectileSpawn(Def, king + new Vector2(60f, 0f), Vector2.UnitX, 10, owner.Id, EntityId.Hero));
        Assert.InRange(Assert.Single(t.World.Projectiles.Items.ToArray()).WaveFrom.X, king.X, wall);
        var hp = t.Hero.Hp;
        t.Step(90);
        Assert.Equal(hp, t.Hero.Hp);
    }

    /// <summary>게임의 회피 대시로 물마루를 마주 넘으면 맞지 않는다. 바닥 세로는 눌려 있어 방향마다 겹치는 시간이 다르다.</summary>
    [Fact]
    public void Ring_IsClearedByRollingThroughIt()
    {
        for (int k = 0; k < 8; k++)
        {
            float angle = MathF.Tau * k / 8f;
            var t = BlinkKit.World(BlinkKit.Defs(Dodge));
            t.Hero.Hp = t.Hero.MaxHp = 1000f;
            var from = t.Hero.Pos - Off(angle, 150f);
            var ring = Slam(t, from);
            bool rolled = false;
            var hits = Hits(t, ring, () =>
            {
                bool now = BladeWave.Approaches(ring, t.Hero.Pos, t.Hero.Radius, out var time, out var inward) && time < .07f && !rolled;
                if (now) Assert.True(Vector2.Dot(inward, from - t.Hero.Pos) > 0f);
                t.AppTick(now ? BlinkKit.Blink(inward) : default);
                rolled |= now;
            });
            Assert.True(rolled);
            Assert.Empty(hits);
        }
    }

    [Fact]
    public void Ring_PushesOutwardFromTheSlam()
    {
        var t = World();
        var ring = Slam(t, t.Hero.Pos - Off(2.2f, 100f));
        foreach (var at in new[] { new Vector2(90f, 0f), new Vector2(-90f, 0f), new Vector2(0f, 60f) })
            Assert.Equal(1f, Vector2.Dot(BladeWave.Push(ring, ring.WaveFrom + at), Vector2.Normalize(at)), 3);
    }

    [Fact]
    public void RingData_CanBeRolledThroughOrLeft_ButNotParried()
    {
        Assert.True(Def.Wave!.Ring && Def.Wave.Ground);
        Assert.False(Def.BlockedByObstacles);
        // 찍히는 자리 한가운데 있어도 구슬이 달아오른 뒤 0.25초 만에 알아채고 한 번 굴러 달리면 벗어난다.
        float sprint = RealData.Read("rules/hero.json")["rules"]!["hero"]!["stats"]!["move_speed"]!.GetValue<float>() * Dodge.SprintMultiplier;
        float left = RoyalStaff.Third - RoyalStaff.Second - RoyalStaff.Turnover - .25f + Def.Range!.Value / Def.Speed!.Value;
        Assert.True(sprint * (left - Dodge.Duration) + Dodge.Distance > Def.Range + World().Hero.Radius);
        // 무적 시간 안에 마주 굴러 넘을 수 있는 두께여야 한다.
        float roll = Dodge.Distance / Dodge.Duration;
        Assert.True((Def.Wave.Depth + 2f * World().Hero.Radius) / (Def.Speed!.Value + roll) < Dodge.Invuln * .5f);
    }
}
