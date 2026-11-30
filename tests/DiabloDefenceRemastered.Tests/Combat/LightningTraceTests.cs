using DiabloDefenceRemastered.Core.Sim.Projectiles;

namespace DiabloDefenceRemastered.Tests.Combat;

public class LightningTraceTests
{
    private static (List<ProjectileTrace> Traces, int DamageRequests) Run(bool chain, bool presentation = true)
    {
        var t = CombatKit.World(configure: b => b.WithPresentation(presentation));
        var w = t.World;
        CombatKit.ClearWeapons(w);
        var origin = w.Hero.Pos;
        if (chain)
        {
            t.AddEnemy(origin + new Vector2(60f, 0f));
            t.AddEnemy(origin + new Vector2(60f, 70f));
        }
        var p = w.Projectiles.Add();
        p.Def = CombatKit.PjMm with { Id = chain ? "pj_chain_lightning" : "pj_lightning", BlockedByObstacles = false };
        p.Pos = p.PrevPos = origin;
        p.Faction = Faction.Hero;
        p.Speed = 600f;
        p.Vel = new Vector2(600f, 0f);
        p.Radius = 2f;
        p.RangeLeft = chain ? 400f : 45f;
        p.TimeLeft = p.Duration = float.PositiveInfinity;
        p.Motion = chain ? MotionKind.Ricochet : MotionKind.Straight;
        p.BouncesLeft = chain ? 1 : 0;
        p.BounceRange = 120f;
        p.PierceLeft = chain ? 1 : 99;
        p.Damage = 1f;
        var system = new ProjectilesSystem();
        var traces = new List<ProjectileTrace>();
        for (var tick = 1; tick < 80 && w.Projectiles.Count > 0; tick++)
        {
            w.Tick = tick;
            system.Tick(w);
            traces.AddRange(w.Presentation.ProjectileTraces.AsSpan().ToArray());
            w.Projectiles.Compact();
            w.Presentation.Clear();
            Assert.Empty(w.Presentation.ProjectileTraces.AsSpan().ToArray());
        }
        Assert.Equal(0, w.Projectiles.Count);
        return (traces, w.Damage.Count);
    }

    [Fact]
    public void Straight_ReportsContinuousPathAndTermination()
    {
        var (traces, _) = Run(chain: false);
        Assert.NotEmpty(traces);
        Assert.True(traces[^1].End);
        Assert.All(traces, trace => Assert.False(trace.Turn));
        for (var i = 1; i < traces.Count; i++) Assert.Equal(traces[i - 1].To, traces[i].From);
        Assert.True(Vector2.Distance(traces[0].From, traces[^1].To) >= 45f);
    }

    [Fact]
    public void Chain_ReportsCollisionCornerBeforeNextLeg()
    {
        var (traces, damage) = Run(chain: true);
        var corner = Assert.Single(traces.Where(t => t.Turn));
        var next = traces.First(t => t.Tick > corner.Tick);
        Assert.Equal(corner.To, next.From);
        Assert.True(next.To.Y > next.From.Y);
        Assert.True(traces[^1].End);
        Assert.Equal(2, damage);
    }

    [Fact]
    public void DisabledPresentation_PreservesChainHits()
    {
        var shown = Run(chain: true);
        var headless = Run(chain: true, presentation: false);
        Assert.Empty(headless.Traces);
        Assert.Equal(shown.DamageRequests, headless.DamageRequests);
    }
}
