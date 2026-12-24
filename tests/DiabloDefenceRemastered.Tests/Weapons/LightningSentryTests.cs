using DiabloDefenceRemastered.Core.Data.Loading;
using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Core.Sim.Progression;
using DiabloDefenceRemastered.Tests.Combat;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Weapons;

/// <summary>
/// 라이트닝 센트리(2026-12-24 — 패턴 <c>sentry</c>): 주인공 앞 바닥에 구체 셋을 정삼각형으로 세우고, 주인공이 어디로 가든 그 자리에서 차례로 한 발씩 쏜다. 쏘는 순간에 적을 다시 본다.
/// </summary>
public class LightningSentryTests
{
    private const string Orb = "pj_sentry_orb", Bolt = "pj_sentry_bolt";

    private static readonly Lazy<GameDefs> Defs = new(() =>
    {
        var context = GameModules.CreateContext();
        var data = DataLoader.Load(RealData.Dir, context.Parts, context.Validators);
        Assert.False(data.HasErrors, string.Join("\n", data.Errors));
        return data.Defs;
    });

    private static WeaponDef Spell => Defs.Value.Weapons.Get("lightning_sentry");

    private static TestWorld Setup(int level = 1)
    {
        var t = CombatKit.World(Defs.Value);
        CombatKit.ClearWeapons(t.World);
        CombatKit.SetWeapon(t.World, 0, "lightning_sentry", level);
        t.Hero.Facing = Vector2.UnitX;
        t.World.Presentation.Enabled = true;
        return t;
    }

    private static Enemy Target(TestWorld t, float x, float y)
    {
        var def = Defs.Value.Enemies.Get("skeleton") with { Armor = 0, Resist = null, Speed = 0f, KnockbackResist = 1f };
        var e = t.AddEnemy(def, t.Hero.Pos + new Vector2(x, y));
        e.Hp = e.MaxHp = 1e6f;
        return e;
    }

    private static Projectile[] Orbs(TestWorld t) => t.World.Projectiles.Items.ToArray().Where(p => !p.Removed && p.Def.Id == Orb).ToArray();

    /// <summary>화면 좌표를 바닥 거리로(세로는 절반으로 눌려 보인다).</summary>
    private static float Floor(Vector2 a, Vector2 b) => new Vector2(a.X - b.X, (a.Y - b.Y) * 2f).Length();

    /// <summary>한 번 시전해 구체가 설 때까지.</summary>
    private static Projectile[] Cast(TestWorld t)
    {
        t.HoldSpells();
        for (var i = 0; i < 2 * World.TicksPerSecond && Orbs(t).Length == 0; i++) t.Step();
        t.World.Command = default;
        return Orbs(t);
    }

    [Fact]
    public void RealData_FillsLightningCircle2()
    {
        Assert.Equal((2, Element.Lightning, true), (Spell.Circle, Spell.Element, Spell.Offered));
        Assert.Equal(1, Spell.Projectile!.Def.Emit!.Shots);
        var tip = SkillInfo.WeaponAtLevel(Setup().World, Spell, 1);
        Assert.Contains(tip.Lines, line => line.Contains("구체 3개") && line.Contains("하나씩"));
    }

    [Theory]
    [InlineData(200f, 0f)]
    [InlineData(-150f, 90f)]
    [InlineData(0f, -120f)]
    public void Orbs_StandInAnEvenTriangle_InFrontOfTheHero(float x, float y)
    {
        var t = Setup();
        t.Hero.TargetId = Target(t, x, y).Id;
        var origin = t.Hero.Pos;
        var orbs = Cast(t);
        Assert.Equal(3, orbs.Length);
        var side = Spell.Base["size"] * MathF.Sqrt(3f);
        Assert.All(new[] { (0, 1), (1, 2), (2, 0) }, pair => Assert.Equal(side, Floor(orbs[pair.Item1].Pos, orbs[pair.Item2].Pos), 0.5f));
        var center = (orbs[0].Pos + orbs[1].Pos + orbs[2].Pos) / 3f - origin;
        Assert.True(Vector2.Dot(Vector2.Normalize(center), Vector2.Normalize(new Vector2(x, y))) > 0.99f, $"{center}");
    }

    [Fact]
    public void Orbs_StayAndFireOneBoltEach_InTurn_WhileTheHeroWalksOff()
    {
        var t = Setup();
        t.Hero.TargetId = Target(t, 220, 0).Id;
        var aim = t.Hero.Pos + new Vector2(220f, 0f);
        var orbs = Cast(t);
        var places = orbs.Select(p => p.Pos).ToArray();
        var from = t.Hero.Pos;
        var roots = new Dictionary<EntityId, (int Tick, Vector2 Pos, Vector2 Dir)>();
        for (var i = 0; i < 3 * World.TicksPerSecond && Orbs(t).Length > 0; i++)
        {
            t.World.Presentation.Clear();
            t.PlaceHero(t.Hero.Pos - new Vector2(0f, 2f));
            t.Step();
            foreach (var trace in t.World.Presentation.ProjectileTraces.AsSpan())
                if (trace.Def.Id == Bolt) roots.TryAdd(trace.Id, (trace.Tick, trace.From, trace.To - trace.From));
            foreach (var p in Orbs(t)) Assert.Contains(places, at => Vector2.Distance(at, p.Pos) < 0.1f);   // 보는 쪽을 남기려고 아주 느린 속도를 준다
        }
        Assert.Empty(Orbs(t));
        Assert.True(Vector2.Distance(from, t.Hero.Pos) > 60f);
        Assert.Equal(3, roots.Count);
        Assert.All(places, at => Assert.Single(roots.Values, r => Vector2.Distance(r.Pos, at) < 1f));
        var ticks = roots.Values.Select(r => r.Tick).Order().ToArray();
        var gap = Spell.Base["launch_interval"] * World.TicksPerSecond;
        Assert.All(new[] { ticks[1] - ticks[0], ticks[2] - ticks[1] }, n => Assert.Equal(gap, n, 1.5f));
        // 주인공이 걸어가도 저마다 선 자리에서 적을 본다
        Assert.All(roots.Values, r => Assert.True(Vector2.Dot(Vector2.Normalize(r.Dir), Vector2.Normalize(aim - r.Pos)) > 0.9999f, $"{r.Dir}"));
    }

    [Theory]
    [InlineData(110f, 0f)]
    [InlineData(220f, 0f)]
    [InlineData(-260f, 100f)]
    [InlineData(0f, 150f)]
    [InlineData(60f, -170f)]
    public void EveryBolt_HitsTheAimedEnemy_AndPiercesTheOneBehind(float x, float y)
    {
        var t = Setup();
        Enemy[] line = [Target(t, x, y), Target(t, x * 1.25f, y * 1.25f)];
        t.Hero.TargetId = line[0].Id;
        Cast(t);
        var hits = Count(t, line);
        Assert.Equal(3, hits[0]);
        Assert.InRange(hits[1], 1, 3);
    }

    [Theory]
    [InlineData(22f, 0f)]
    [InlineData(-14f, 9f)]
    public void EnemyThatClosedIn_IsStillHitByEveryBolt(float x, float y)
    {
        var t = Setup();
        var e = Target(t, 130, 0);
        t.Hero.TargetId = e.Id;
        Cast(t);
        e.Pos = t.Hero.Pos + new Vector2(x, y);   // 구체 사이로 파고들었다
        Assert.Equal(3, Count(t, [e])[0]);
    }

    [Fact]
    public void WhenTheAimedEnemyDies_TheRestTurnToTheNearestOneAhead()
    {
        var t = Setup();
        var first = Target(t, 180, 0);
        var other = Target(t, 120, 110);
        var behind = Target(t, -70, 0);
        first.Hp = 1f;
        (t.Hero.TargetId, t.Hero.TargetLocked) = (first.Id, true);   // 잡아 두지 않으면 시전하는 동안 더 가까운 적으로 바뀐다
        Cast(t);
        Assert.Equal([2, 0], Count(t, [other, behind]));   // 뒤의 적이 더 가까워도 주인공 쪽으로는 쏘지 않는다
    }

    private static int[] Count(TestWorld t, Enemy[] line)
    {
        var hits = new int[line.Length];
        var hp = line.Select(e => e.Hp).ToArray();
        for (var i = 0; i < 2 * World.TicksPerSecond; i++)
        {
            t.Step();
            for (var k = 0; k < line.Length; k++)
            {
                if (line[k].Hp < hp[k]) hits[k]++;
                hp[k] = line[k].Hp;
            }
        }
        return hits;
    }

    [Fact]
    public void AdjacentEnemy_IsStillHit()
    {
        var t = Setup();
        var close = Target(t, 34, 0);
        t.Hero.TargetId = close.Id;
        Cast(t);
        for (var i = 0; i < 2 * World.TicksPerSecond; i++) t.Step();
        Assert.True(close.Hp < 1e6f);
    }

    [Fact]
    public void Wall_KeepsOrbsOnTheHeroSide_AndStopsTheBolts()
    {
        var t = Setup();
        var wall = t.Hero.Pos.X + 50f;
        var behind = Target(t, 200, 0);
        t.World.Nav = new WallNav(t.World.Nav!, wall);
        var orbs = Cast(t);
        Assert.Equal(3, orbs.Length);
        Assert.All(orbs, p => Assert.True(p.Pos.X < wall, $"{p.Pos.X}"));
        for (var i = 0; i < 2 * World.TicksPerSecond; i++) t.Step();
        Assert.Equal(1e6f, behind.Hp);
    }
}
