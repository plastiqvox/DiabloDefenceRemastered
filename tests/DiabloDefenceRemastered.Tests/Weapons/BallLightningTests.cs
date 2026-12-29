using DiabloDefenceRemastered.Core.Data.Loading;
using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Core.Sim.Progression;
using DiabloDefenceRemastered.Tests.Combat;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Weapons;

/// <summary>
/// 볼 라이트닝(2026-12-24 — 투사체 정의 <c>zap</c>): 몸으로는 맞히지 않고 천천히 나아가며 둘레 적을 번갈아 지지고, 사거리 끝이나 벽에서 한 번 터진다.
/// </summary>
public class BallLightningTests
{
    private static readonly Lazy<GameDefs> Defs = new(() =>
    {
        var context = GameModules.CreateContext();
        var data = DataLoader.Load(RealData.Dir, context.Parts, context.Validators);
        Assert.False(data.HasErrors, string.Join("\n", data.Errors));
        return data.Defs;
    });

    private static ZapDef Rules => Defs.Value.Projectiles.Get("pj_ball_lightning").Zap!;

    private static TestWorld Setup(int level = 1)
    {
        var t = CombatKit.World(Defs.Value);
        CombatKit.ClearWeapons(t.World);
        CombatKit.SetWeapon(t.World, 0, "ball_lightning", level);
        t.Hero.Facing = Vector2.UnitX;
        t.World.Presentation.Enabled = true;
        return t;
    }

    private static Enemy Target(TestWorld t, float x, float y)
    {
        var def = Defs.Value.Enemies.Get("skeleton") with { Armor = 0, Resist = null, Speed = 0f };
        var e = t.AddEnemy(def, t.Hero.Pos + new Vector2(x, y));
        e.Hp = e.MaxHp = 1e6f;
        return e;
    }

    /// <summary>한 번 쏘고 뭉치가 사라질 때까지 — 지진 순간들과 터진 자리.</summary>
    private static (List<ProjectileZap> Zaps, List<FxEvent> Bursts, Vector2 Origin) Fly(TestWorld t)
    {
        var zaps = new List<ProjectileZap>();
        var bursts = new List<FxEvent>();
        var origin = t.Hero.Pos;
        t.HoldSpells();
        for (var i = 0; i < 6 * World.TicksPerSecond && bursts.Count == 0; i++)
        {
            t.World.Presentation.Clear();
            t.Hero.Hp = t.Hero.MaxHp;
            t.Step();
            if (t.World.Projectiles.Count > 0) t.World.Command = default;
            zaps.AddRange(t.World.Presentation.ProjectileZaps.AsSpan().ToArray());
            bursts.AddRange(t.World.Presentation.Effects.AsSpan().ToArray().Where(e => e.Def.Id == "fx_ball_burst"));
        }
        return (zaps, bursts, origin);
    }

    [Fact]
    public void RealData_Circle4Lightning_ReplacesTheRemovedSpells()
    {
        var spell = Defs.Value.Weapons.Get("ball_lightning");
        Assert.Equal((4, Element.Lightning, true), (spell.Circle, spell.Element, spell.Offered));
        Assert.False(Defs.Value.Weapons.Get("lightning").Offered);
        Assert.False(Defs.Value.Weapons.TryGet("lightning_wall", out _));
        var tip = SkillInfo.WeaponAtLevel(Setup().World, spell, 1);
        Assert.Contains(tip.Lines, line => line.Contains("방전"));
        Assert.Contains(tip.Lines, line => line.Contains("폭발"));
    }

    [Fact]
    public void Zaps_TakeTurnsWithinReach_AtTheInterval()
    {
        var t = Setup();
        // 지나는 길 옆에 여섯, 닿지 않는 곳에 하나. 한 번에 넷씩이므로 여섯이 돌아가며 맞아야 한다
        Enemy[] near = [Target(t, 150, 40), Target(t, 160, -40), Target(t, 175, 55), Target(t, 185, -55), Target(t, 170, 70), Target(t, 165, -70)];
        Assert.True(near.Length > Rules.Targets);
        var far = Target(t, 200, 420);
        t.Hero.TargetId = near[0].Id;
        var (zaps, bursts, _) = Fly(t);
        Assert.Single(bursts);
        Assert.Equal(1e6f, far.Hp);
        Assert.All(near, e => Assert.True(e.Hp < 1e6f));
        var hits = near.Select(e => zaps.Count(z => z.To == e.Pos)).ToArray();
        Assert.True(hits.Max() - hits.Min() <= hits.Max() / 2, string.Join(",", hits));
        var gap = (int)MathF.Round(Rules.Interval * World.TicksPerSecond);
        var volleys = zaps.GroupBy(z => z.Tick).OrderBy(g => g.Key).ToList();
        Assert.All(volleys, g => Assert.InRange(g.Count(), 1, Rules.Targets));
        Assert.All(volleys, g => Assert.Equal(g.Count(), g.Select(z => z.To).Distinct().Count()));
        for (var i = 1; i < volleys.Count; i++) Assert.True(volleys[i].Key - volleys[i - 1].Key >= gap - 1, $"{volleys[i].Key - volleys[i - 1].Key}");
    }

    [Fact]
    public void PassesThroughEnemies_ThenBurstsAtRangeEnd()
    {
        var t = Setup();
        var blocker = Target(t, 120, 0);
        var spell = Defs.Value.Weapons.Get("ball_lightning");
        var (_, bursts, origin) = Fly(t);
        var burst = Assert.Single(bursts);
        Assert.Equal(spell.Base["range"], Vector2.Distance(origin, burst.Pos), 3f);   // 적에게 막히지 않고 끝까지
        Assert.Equal(spell.Levels["radius"][0]!.Value, burst.Radius);
        Assert.True(blocker.Hp < 1e6f);
        Assert.Equal(0, t.World.Projectiles.Count);
    }

    [Fact]
    public void Burst_HitsHarderThanAZap()
    {
        var t = Setup();
        var spell = Defs.Value.Weapons.Get("ball_lightning");
        var end = Target(t, spell.Base["range"], 0);
        t.Hero.TargetId = end.Id;
        var damage = spell.Levels["damage"][0]!.Value;
        var before = end.Hp;
        var worst = 0f;
        t.HoldSpells();
        for (var i = 0; i < 6 * World.TicksPerSecond; i++)
        {
            t.Hero.Hp = t.Hero.MaxHp;
            t.Step();
            if (t.World.Projectiles.Count > 0) t.World.Command = default;
            worst = MathF.Max(worst, before - end.Hp);
            before = end.Hp;
        }
        // 번개 피해는 0.5~1.5배로 흔들린다. 터짐(3배)은 가장 약해도 지지기의 가장 센 값과 같다
        Assert.True(worst >= damage * 1.5f - 1f, $"{worst}");
    }
}
