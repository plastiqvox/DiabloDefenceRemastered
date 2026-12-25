namespace DiabloDefenceRemastered.Tests.Combat;

/// <summary>
/// 적 탄 주인공 판정(설계서 6.20 ⑤ — 보스 묶음 A 이음새, 기획 38.1 ①·열린 질문 57): <c>hero_hit_radius</c> 가 있으면 몸 반경 대신 그 값.
/// 실제 전투 모듈(WP3 <c>ProjectilesSystem</c>)에서 탄을 주인공 옆으로 지나가게 한다. 주인공 몸 반경 14, 탄 반경 5.
/// </summary>
public sealed class ProjectileHitboxTests
{
    private static readonly ProjectileDef Small = CombatKit.Projectile("t_pj_small", 5f, 200f, range: 600f) with { HeroHitRadius = 6f };
    private static readonly ProjectileDef Normal = CombatKit.Projectile("t_pj_normal", 5f, 200f, range: 600f);

    /// <summary>주인공 발에서 가로 <paramref name="side"/> 떨어진 줄로 위에서 아래로 지나가게 쏘고 받은 피해.</summary>
    private static float Pass(ProjectileDef def, float side)
    {
        var t = CombatKit.World(configure: b => b.WithPresentation(false));
        CombatKit.ClearWeapons(t.World);
        var hp = t.Hero.Hp;
        t.World.Spawner.SpawnProjectile(new EnemyProjectileSpawn(def, t.Hero.Pos + new Vector2(side, -150f), new Vector2(0f, 1f), 9, EntityId.None));
        t.Step(150);
        return hp - t.Hero.Hp;
    }

    [Fact]
    public void SmallHitbox_Passes10pxHits5px()
    {
        // 판정 = 탄 반경 5 + 6 = 11: 탄 가장자리가 주인공 발에서 10px(가운데 15px) 옆이면 안 맞고, 5px(가운데 10px) 이면 맞는다
        Assert.Equal(0f, Pass(Small, 15f));
        Assert.Equal(9f, Pass(Small, 10f));
    }

    [Theory]
    [InlineData(0, false, false, 0, 1)]
    [InlineData(0, true, false, 1, 0)]
    [InlineData(33, false, false, 1, 0)]
    [InlineData(70, false, false, 0, 0)]
    [InlineData(33, false, true, 0, 0)]
    public void IsellaLance_OnlyWhistlesOnClosePass(int offset, bool dodge, bool wall, int passes, int hits)
    {
        var t = CombatKit.World(configure: b => b.WithPresentation(true));
        CombatKit.ClearWeapons(t.World);
        if (wall) t.World.Nav = new WallNav(t.World.Nav, t.Hero.Pos.X - 50f);
        if (dodge) t.Hero.BlinkInvulnTime = 1;
        var lance = Sim.Wp4Data.Defs.Projectiles.Get("pj_ash_lance");
        t.World.Spawner.SpawnProjectile(new EnemyProjectileSpawn(lance,
            t.Hero.Pos + new Vector2(-145, offset), Vector2.UnitX, 9, EntityId.None));
        t.Step(24);
        var buffer = t.World.Presentation;
        Assert.Equal(passes, buffer.Cues.AsSpan().ToArray().Count(c => c.Kind == CueKind.LancePass));
        Assert.Equal(hits, buffer.Effects.AsSpan().ToArray().Count(f => f.Def?.Id == "fx_ash_impact"));
        Assert.Equal(wall ? 1 : 0, buffer.Cues.AsSpan().ToArray().Count(c =>
            c.Kind == CueKind.ProjectileLanded && c.Subject?.Id == "fx_ash_impact"));
    }

    [Fact]
    public void Piercing_arrow_crosses_hero_once()
    {
        var t = CombatKit.World(configure: b => b.WithPresentation(false));
        CombatKit.ClearWeapons(t.World);
        var hp = t.Hero.Hp;
        var id = t.World.Spawner.SpawnProjectile(new EnemyProjectileSpawn(Small with { Pierce = 3 },
            t.Hero.Pos - new Vector2(40, 0), Vector2.UnitX, 9, EntityId.None));
        t.Step(25);
        Assert.True(t.World.Projectiles.Get(id)!.Pos.X > t.Hero.Pos.X + 20f);
        Assert.Equal(hp - 9, t.Hero.Hp);
    }

    [Fact]
    public void NormalArrow_Unchanged()
    {
        // 판정 값이 없는 탄은 지금처럼 탄 반경 + 몸 반경 14 = 19 — 가운데 15px 옆도 맞는다
        Assert.Equal(9f, Pass(Normal, 15f));
        Assert.Equal(0f, Pass(Normal, 20f));
    }
}
