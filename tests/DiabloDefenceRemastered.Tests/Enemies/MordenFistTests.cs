using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Common;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Tests.Combat;
using DiabloDefenceRemastered.Tests.Sim;

namespace DiabloDefenceRemastered.Tests.Enemies;

/// <summary>모르덴의 맨손 공격. 그림과 같은 궤적으로 맞으므로, 서 있으면 맞고 몸을 보고 움직이면 피할 수 있어야 한다.</summary>
public sealed class MordenFistTests
{
    private static GameDefs Defs => Wp4Data.Defs;

    /// <summary>고른 공격만 쓰는 모르덴. 다른 패턴이 남긴 것에 맞거나 시험 세계의 적이 몰려오기 전에 끝난다.</summary>
    private static EnemyDef Only(string id)
    {
        var def = Defs.Enemies.Get("rotfeast");
        return def with { Behaviors = [], Phases = [], Patterns = [.. def.Patterns.Where(p => p.Id == id)] };
    }

    /// <summary>한 공격이 끝날 때까지 주인공이 맞은 횟수. <paramref name="move"/> = (전조 시작 뒤 초, 보스에서 주인공 쪽) → 이번 틱 속도.</summary>
    private static int Hits(string id, Vector2 dir, Func<float, Vector2, Vector2> move, float gap = 0f)
    {
        var t = new TestWorldBuilder().WithDefs(Defs).WithModules(FakeArena.Modules(weapons: false)).Build();
        t.Hero.Hp = t.Hero.MaxHp = 100000;
        var e = EnemyFactory.Create(t.World, Only(id), EnemyRank.Normal, [], t.Hero.Pos - dir * 40f, new SpawnContext(SpawnSource.Miniboss, EntityId.None));
        for (int i = 0; i < 3600 && !(BossWarningArt.Current(e)?.Def.Id == id && e.Action.Stage == 0); i++)
        {
            t.PlaceHero(e.Pos + dir * 40f);
            t.Step();
        }
        var pattern = BossWarningArt.Current(e);
        Assert.Equal(id, pattern?.Def.Id);
        var blow = (FistBlow)pattern!.Actions[0];
        var at = e.Pos + dir * (blow.StartRange(new EnemyCtx(t.World, e)) - 4f + gap);
        t.PlaceHero(at);
        int hits = 0;
        float hp = t.Hero.Hp, clock = e.Action.T;
        while (e.Action.Active && clock < 6f)
        {
            at += move(clock, dir) * World.Dt;
            t.PlaceHero(at);
            t.Step();
            if (t.Hero.Hp < hp) hits++;
            hp = t.Hero.Hp;
            clock += World.Dt;
        }
        return hits;
    }

    public static TheoryData<string, float, int> Fists => new() { { "slam", .6f, 2 }, { "sweep", .8f, 1 }, { "crush", 1f, 1 } };
    private static IEnumerable<Vector2> Directions => Enumerable.Range(0, 8).Select(d => FacingMath.FromColumn(d, 8));

    /// <summary>뿔이 왼쪽 어깨에만 있어 그림을 반전하지 않는다. 주먹도 어느 쪽을 보든 같은 손이 먼저 온다.</summary>
    [Theory, InlineData(true), InlineData(false)]
    public void The_right_fist_stays_on_his_right_in_every_direction(bool drawn) => Assert.All(Directions, dir =>
    {
        float Side(int hand)
        {
            var at = MordenBody.Impact(FistMotion.Hammer, hand, Vector2.Zero, 1.6f, dir, drawn);
            return dir.X * at.Y - dir.Y * at.X;
        }
        Assert.True(Side(1) > Side(2));
    });

    [Theory, MemberData(nameof(Fists))]
    public void Standing_still_is_hit_from_every_side(string id, float warning, int blows)
    {
        Assert.True(warning > 0f);
        Assert.All(Directions, dir => Assert.Equal(blows, Hits(id, dir, (_, _) => Vector2.Zero)));
        Assert.All(Directions, dir => Assert.Equal(blows, Hits(id, dir, (_, _) => Vector2.Zero, gap: -25f)));
    }

    /// <summary>둘째 주먹은 한 걸음 내디디며 더 멀리 온다. 걸어서 물러나면 그것만 맞고, 달리면 둘 다 벗어난다.</summary>
    [Theory, MemberData(nameof(Fists))]
    public void Backing_away_after_reading_the_raised_fist_escapes(string id, float warning, int blows)
    {
        Assert.All(Directions, dir => Assert.InRange(Hits(id, dir, (t, away) => t >= warning - .45f ? away * 80f : Vector2.Zero), 0, blows - 1));
        Assert.All(Directions, dir => Assert.Equal(0, Hits(id, dir, (t, away) => t >= warning - .3f ? away * 148f : Vector2.Zero)));
    }

    /// <summary>구르기는 0.3초에 128px. 무적이 없다고 쳐도 자리만으로 첫 주먹을 벗어난다.</summary>
    [Theory, MemberData(nameof(Fists))]
    public void A_late_roll_leaves_the_first_blow_behind(string id, float warning, int blows) =>
        Assert.All(Directions, dir => Assert.InRange(Hits(id, dir, (t, away) => t >= warning - .2f && t < warning + .1f ? away * 427f : Vector2.Zero), 0, blows - 1));

    [Theory, MemberData(nameof(Fists))]
    public void Nobody_behind_his_back_is_hit(string id, float warning, int blows)
    {
        Assert.True(blows > 0);
        float reach = id == "crush" ? 130f : 60f;   // 담즙은 바닥에서 둥글게 터져 등 뒤도 조금 닿는다
        Assert.All(Directions, dir =>
        {
            bool moved = false;
            Assert.Equal(0, Hits(id, dir, (t, away) =>
            {
                if (moved || t < warning - .12f) return Vector2.Zero;
                moved = true;
                return -away * ((MordenBody.Reach(id switch { "slam" => FistMotion.Hammer, "sweep" => FistMotion.Sweep, _ => FistMotion.Crush }, away, 1.6f, 14f, id == "crush" ? 66f : null) - 18f + reach) / World.Dt);
            }));
        });
    }
}
