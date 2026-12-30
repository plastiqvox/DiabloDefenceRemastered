using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Common;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Tests.Combat;
using DiabloDefenceRemastered.Tests.Sim;

namespace DiabloDefenceRemastered.Tests.Enemies;

/// <summary>모르덴이 거리를 좁히는 두 공격(도약, 독늪에서 솟구치기). 서 있으면 맞고, 몸이나 늪을 보고 움직이면 피할 수 있어야 한다.</summary>
public sealed class MordenLeapTests
{
    private const float Walk = 80f, Run = 148f, Roll = 427f;
    private static GameDefs Defs => Wp4Data.Defs;
    private static IEnumerable<Vector2> Directions => Enumerable.Range(0, 8).Select(d => FacingMath.FromColumn(d, 8));

    /// <summary>그 공격 하나만 쓰는 모르덴. 거리와 방향을 마음대로 놓고 재려고 시야와 사거리 조건을 뺀다.</summary>
    private static EnemyDef Only(string id)
    {
        var def = Defs.Enemies.Get("rotfeast");
        var pattern = def.Patterns.Concat(def.Phases.SelectMany(p => p.Patterns)).First(p => p.Id == id);
        return def with { Behaviors = [], Phases = [], Patterns = [pattern with { ClearSight = false, RangeBand = [0f, 900f], PreferredRange = null, Cooldown = 1f }] };
    }

    private readonly record struct Outcome(int Blows, float Nearest, int HiddenTicks, bool HurtWhileHidden);

    /// <summary>
    /// <paramref name="id"/> 가 끝날 때까지 주인공이 몸에 맞은 횟수(늪과 튄 독물의 작은 피해는 세지 않는다).
    /// <paramref name="move"/> = (웅크림이나 가라앉기가 시작된 뒤 초, 보스에서 주인공 쪽) → 이번 틱 속도.
    /// </summary>
    private static Outcome Play(string id, Vector2 dir, float distance, Func<float, Vector2, Vector2> move)
    {
        var t = new TestWorldBuilder().WithDefs(Defs).WithModules(FakeArena.Modules(weapons: false)).Build();
        t.Hero.Hp = t.Hero.MaxHp = 100000;
        var home = t.Hero.Pos - dir * (distance * .5f);
        var at = home + dir * distance;
        t.PlaceHero(at);
        var e = EnemyFactory.Create(t.World, Only(id), EnemyRank.Normal, [], home, new SpawnContext(SpawnSource.Miniboss, EntityId.None));
        for (int i = 0; i < 1200 && !(BossWarningArt.Current(e)?.Def.Id == id && e.Action.Stage == 0); i++)
        {
            if (!e.Action.Active) e.Pos = e.PrevPos = home;
            t.PlaceHero(at);
            t.Step();
        }
        var pattern = BossWarningArt.Current(e);
        Assert.Equal(id, pattern?.Def.Id);
        float body = ((IDamageInfo)pattern!.Actions[0]).BaseDamage!.Value, hp = t.Hero.Hp, clock = e.Action.T, nearest = float.MaxValue;
        int blows = 0, hidden = 0;
        bool hurt = false;
        while (e.Action.Active && clock < 8f)
        {
            at += move(clock, dir) * World.Dt;
            t.PlaceHero(at);
            float before = e.Hp;
            t.Step();
            if (hp - t.Hero.Hp > body * 1.2f) blows++;
            hp = t.Hero.Hp;
            clock += World.Dt;
            nearest = MathF.Min(nearest, Vector2.Distance(e.Pos, at));
            if (e.Life != LifeState.Emerging) continue;
            hidden++;
            hurt |= e.Hp < before;
        }
        return new(blows, nearest, hidden, hurt);
    }

    [Fact]
    public void Submerge_has_one_warning_at_the_destination_then_a_breach_even_on_miss()
    {
        var t = new TestWorldBuilder().WithDefs(Defs).WithModules(FakeArena.Modules(weapons: false)).Build();
        var start = t.Hero.Pos - Vector2.UnitX * 200f;
        var boss = EnemyFactory.Create(t.World, Only("submerge"), EnemyRank.Normal, [], start, new SpawnContext(SpawnSource.Miniboss, EntityId.None));
        t.World.Presentation.Enabled = true;
        Assert.True(BossKit.StepUntil(t, () => boss.Life == LifeState.Emerging, 600));
        var target = boss.Pos;
        // 솟구친 뒤의 돌진과 착지 범위까지 벗어나도 예고와 돌파음이 나야 한다.
        t.PlaceHero(target + Vector2.UnitY * 500f);
        var hp = t.Hero.Hp;
        Assert.True(BossKit.StepUntil(t, () => !boss.Action.Active, 600));
        Assert.Equal(hp, t.Hero.Hp);
        var cues = t.World.Presentation.Cues.AsSpan().ToArray().Where(c => c.Source == boss.Id).ToArray();
        var dive = Assert.Single(cues, c => c.Kind == CueKind.MordenDive);
        var rise = Assert.Single(cues, c => c.Kind == CueKind.MordenRise);
        var burst = Assert.Single(cues, c => c.Kind == CueKind.MordenBreach);
        Assert.Equal(target, rise.Pos);
        Assert.Equal(target, burst.Pos);
        Assert.True(dive.Tick < rise.Tick);
        Assert.InRange(burst.Tick - rise.Tick, World.TicksPerSecond - 1, World.TicksPerSecond + 1);
        Assert.DoesNotContain(cues, c => c.Kind is CueKind.SwampStep or CueKind.EnemyAttack);
    }

    private static Vector2 Side(Vector2 away) => new(-away.Y, away.X);

    /// <summary>
    /// 배로 덮치는 동안과 그 뒤에 입은 피해. <paramref name="where"/> = (뛰어오르기 시작한 뒤 초, 그때 주인공이 선 자리, 덮친 자리(떨어지기 전에는 없음)) → 주인공 자리.
    /// </summary>
    private static List<float> Flop(Func<float, Vector2, Vector2?, Vector2> where)
    {
        var t = new TestWorldBuilder().WithDefs(Defs).WithModules(FakeArena.Modules(weapons: false)).Build();
        t.Hero.Hp = t.Hero.MaxHp = 100000;
        var at = t.Hero.Pos;
        var e = EnemyFactory.Create(t.World, Only("belly_rush"), EnemyRank.Normal, [], at - new Vector2(260f, 0f), new SpawnContext(SpawnSource.Miniboss, EntityId.None));
        for (int i = 0; i < 900 && e.Action.Sub != Dash.WindingUp; i++) { t.PlaceHero(at); t.Step(); }
        Assert.Equal(Dash.WindingUp, e.Action.Sub);
        var hits = new List<float>();
        float hp = t.Hero.Hp;
        for (float clock = 0f; clock < 1.6f; clock += World.Dt)
        {
            t.PlaceHero(where(clock, at, e.Action.Sub == 2 ? e.Action.Point : null));
            t.Step();
            if (t.Hero.Hp < hp) hits.Add(hp - t.Hero.Hp);
            hp = t.Hero.Hp;
        }
        return hits;
    }

    private static Vector2 Around(Vector2 center, float angle, float distance) =>
        center + new Vector2(0f, 12f) + new Vector2(MathF.Cos(angle), MathF.Sin(angle) / MordenBody.Depth) * distance;

    /// <summary>"배치기할 때 독 퍼짐을 좀 더 넓혀줘": 몸에 깔리지 않아도 번지는 독물에 한 번 덜 아프게 다치고, 그 바깥은 안전하다.</summary>
    [Fact]
    public void Poison_spreads_past_the_belly_and_stops_where_it_is_drawn()
    {
        var under = Assert.Single(Flop((_, at, _) => at));
        for (int i = 0; i < 8; i++)
        {
            float angle = MathF.Tau * i / 8f;
            var edge = Assert.Single(Flop((_, at, fell) => fell is { } c ? Around(c, angle, 112f) : at + new Vector2(0f, 400f)));
            Assert.True(edge < under * .6f, $"{edge} {under}");
            Assert.Empty(Flop((_, at, fell) => fell is { } c ? Around(c, angle, 130f) : at + new Vector2(0f, 400f)));
        }
    }

    [Fact]
    public void Running_or_rolling_as_he_leaps_escapes_both_the_belly_and_the_poison()
    {
        for (int i = 0; i < 8; i++)
        {
            var way = FacingMath.FromColumn(i, 8);
            if (way.X < -.1f) continue;   // 덮쳐 오는 몸 밑으로 달리는 쪽은 뺀다
            Assert.Empty(Flop((t, at, _) => at + way * (Run * MathF.Max(0f, t - .1f))));
            Assert.Empty(Flop((t, at, _) => at + way * (Roll * Math.Clamp(t - .3f, 0f, .3f) + Run * MathF.Max(0f, t - .6f))));
        }
    }

    /// <summary>웅크리고 뜨는 시간. 뜬 뒤에는 따라오지 않는다.</summary>
    private const float Crouch = .667f;

    [Theory, InlineData(160f), InlineData(240f), InlineData(330f)]
    public void A_leap_closes_the_gap_and_hits_whoever_stands_still(float distance)
    {
        Assert.All(Directions, dir =>
        {
            var o = Play("pounce", dir, distance, (_, _) => Vector2.Zero);
            Assert.Equal(1, o.Blows);
            Assert.True(o.Nearest < 80f, $"{o.Nearest}");
        });
    }

    [Fact]
    public void Running_or_rolling_once_he_is_in_the_air_escapes_the_leap()
    {
        Assert.All(Directions, dir => Assert.Equal(0, Play("pounce", dir, 240f, (t, away) => t >= Crouch + .1f ? Side(away) * Run : Vector2.Zero).Blows));
        Assert.All(Directions, dir => Assert.Equal(0, Play("pounce", dir, 240f, (t, away) => t >= Crouch + .3f && t < Crouch + .6f ? Side(away) * Roll : Vector2.Zero).Blows));
    }

    /// <summary>웅크린 동안에는 겨눔이 따라온다. 미리 옮겨 봐야 소용없고, 뜬 다음에 움직여야 한다.</summary>
    [Fact]
    public void Moving_during_the_crouch_alone_does_not_help() =>
        Assert.All(Directions, dir => Assert.Equal(1, Play("pounce", dir, 240f, (t, away) => t < Crouch - .1f ? Side(away) * Run : Vector2.Zero).Blows));

    /// <summary>늪이 차오르기 시작하는 때.</summary>
    private const float Flooded = .6f + MordenBody.Sunk;

    [Theory, InlineData(130f), InlineData(260f), InlineData(450f)]
    public void He_bursts_out_of_the_swamp_under_whoever_stands_still(float distance)
    {
        Assert.All(Directions, dir =>
        {
            var o = Play("submerge", dir, distance, (_, _) => Vector2.Zero);
            Assert.Equal(1, o.Blows);
            Assert.True(o.Nearest < 46f, $"{o.Nearest}");
        });
    }

    /// <summary>수면을 뚫고 몸을 날리는 때.</summary>
    private const float Breaks = Flooded + 1f;

    /// <summary>늪을 보고 <c>.3</c> 초 만에 달려 나온 뒤, 솟는 것을 보고 <paramref name="react"/> 초 만에 <paramref name="then"/> 으로 바꾼다.</summary>
    private static Func<float, Vector2, Vector2> Flee(float react, Func<float, Vector2, Vector2> then) => (t, away) =>
        t < Flooded + .3f ? Vector2.Zero : t < Breaks + react ? away * Run : then(t - Breaks - react, away);

    [Fact]
    public void Running_straight_away_from_the_swamp_is_caught_by_the_lunge() =>
        Assert.All(Directions, dir => Assert.Equal(1, Play("submerge", dir, 260f, Flee(0f, (_, away) => away * Run)).Blows));

    [Fact]
    public void Stopping_just_outside_the_swamp_is_caught_by_the_lunge() =>
        Assert.All(Directions, dir => Assert.Equal(1, Play("submerge", dir, 260f, Flee(0f, (_, _) => Vector2.Zero)).Blows));

    [Theory, InlineData(1f), InlineData(-1f)]
    public void Turning_aside_as_he_bursts_out_escapes_the_lunge(float side)
    {
        Assert.All(Directions, dir => Assert.Equal(0, Play("submerge", dir, 260f, Flee(.05f, (_, away) => Side(away) * (side * Run))).Blows));
        Assert.All(Directions, dir => Assert.Equal(0, Play("submerge", dir, 260f, Flee(.2f, (t, away) => t < .3f ? Side(away) * (side * Roll) : Vector2.Zero)).Blows));
    }

    /// <summary>늪 안에서 솟는 몸에 맞았으면 날아가는 몸과 주먹에 또 맞지 않는다.</summary>
    [Fact]
    public void Walking_out_of_the_swamp_is_never_hit_twice() =>
        Assert.All(Directions, dir => Assert.InRange(Play("submerge", dir, 260f, (t, away) => t >= Flooded + .1f ? away * Walk : Vector2.Zero).Blows, 0, 1));

    [Fact]
    public void Under_the_swamp_he_is_out_of_reach_for_the_whole_rise()
    {
        var o = Play("submerge", new Vector2(1f, 0f), 260f, (_, _) => Vector2.Zero);
        Assert.InRange(o.HiddenTicks * World.Dt, .9f, 1.1f);
        Assert.False(o.HurtWhileHidden);
    }
}
