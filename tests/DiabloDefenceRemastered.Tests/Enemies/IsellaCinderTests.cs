using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Common;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Core.Sim.Hazards;
using DiabloDefenceRemastered.Tests.Combat;
using DiabloDefenceRemastered.Tests.Sim;

namespace DiabloDefenceRemastered.Tests.Enemies;

/// <summary>이셀라가 불티로 사라졌다 나타나는 두 공격(내려찍기, 옮겨 다니는 저격). 서 있으면 맞고, 몸이나 사선을 보고 움직이면 피할 수 있어야 한다.</summary>
public sealed class IsellaCinderTests
{
    private const float Run = 148f, Roll = 427f;
    private static GameDefs Defs => Wp4Data.Defs;
    private static IEnumerable<Vector2> Directions => Enumerable.Range(0, 8).Select(d => FacingMath.FromColumn(d, 8));

    /// <summary>그 공격 하나만 쓰는 이셀라. 거리와 방향을 마음대로 놓고 재려고 시야와 사거리 조건을 뺀다.</summary>
    private static EnemyDef Only(string id, bool enraged)
    {
        var def = Defs.Enemies.Get("blackash");
        var pattern = (enraged ? def.Phases[0].Patterns : def.Patterns).Single(p => p.Id == id);
        return def with { Behaviors = [], Phases = [], Patterns = [pattern with { ClearSight = false, RangeBand = [0f, 900f], PreferredRange = null, Cooldown = 100f }] };
    }

    private static TestWorld Arena()
    {
        var t = new TestWorldBuilder().WithDefs(Defs).WithModules(FakeArena.Modules(weapons: false)).Build();
        t.Hero.Hp = t.Hero.MaxHp = 100000;
        return t;
    }

    private static Enemy Begin(TestWorld t, string id, bool enraged, Vector2 dir, float distance)
    {
        var at = t.Hero.Pos;
        var e = EnemyFactory.Create(t.World, Only(id, enraged), EnemyRank.Normal, [], at - dir * distance, new SpawnContext(SpawnSource.Miniboss, EntityId.None));
        Assert.True(BossKit.StepUntil(t, () => { t.PlaceHero(at); return BossWarningArt.Current(e)?.Def.Id == id; }, 60));
        return e;
    }

    /// <summary>1페이즈에는 공격 하나를 마치면 숨을 고르며 걷기만 한다. 광란부터는 쉬지 않는다.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void She_rests_between_attacks_only_before_the_frenzy(bool enraged)
    {
        var t = Arena();
        var e = Wp4Defs.Spawn(t, "blackash", t.Hero.Pos + Vector2.UnitX * 200f, source: SpawnSource.Miniboss);
        if (enraged)
        {
            e.Hp = e.MaxHp * .49f;
            Assert.True(BossKit.StepUntil(t, () => e.PhaseIdx == 1 && BossWarningArt.Current(e, includeRecovery: true)?.Def.Id == "frenzy", 60));
        }
        var gaps = new List<int>();
        int ended = -1;
        for (int i = 0; i < 3600; i++)
        {
            bool was = e.Action.Active;
            t.Step();
            if (was && !e.Action.Active) ended = t.World.Tick;
            else if (!was && e.Action.Active && ended >= 0) gaps.Add(t.World.Tick - ended);
        }
        Assert.InRange(gaps.Count, enraged ? 14 : 8, 60);
        if (enraged) Assert.InRange(gaps.Min(), 0, 6);
        else Assert.InRange(gaps.Min(), MathX.SecondsToTicks(e.Def.Rest, World.Dt) - 2, 80);
        Assert.InRange(e.Def.Rest, .6f, 1.2f);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 3)]
    public void Each_ambush_lands_before_its_burst_in_both_phases(bool enraged, int count)
    {
        var t = Arena();
        t.World.Presentation.Enabled = true;
        var e = Begin(t, "ambush", enraged, Vector2.UnitX, 200f);
        Assert.True(BossKit.StepUntil(t, () => !e.Action.Active, 900));
        var cues = t.World.Presentation.Cues.AsSpan().ToArray().Where(c => c.Source == e.Id).ToArray();
        var lands = cues.Where(c => c.Kind == CueKind.IsellaLand).ToArray();
        var bursts = cues.Where(c => c.Kind == CueKind.IsellaBurst).ToArray();
        Assert.Equal(count, lands.Length);
        Assert.Equal(count, bursts.Length);
        for (int i = 0; i < count; i++) Assert.True(lands[i].Tick < bursts[i].Tick);
        Assert.DoesNotContain(cues, c => c.Kind is CueKind.StaffArc or CueKind.VeilVanish or CueKind.VeilReturn);
    }

    [Theory]
    [InlineData("piercing_shot", 2, 0)]
    [InlineData("fire_rain", 0, 1)]
    [InlineData("fire_trap", 0, 0)]
    [InlineData("fire_fan", 0, 0)]
    public void Only_repeated_shots_redraw_and_only_rain_whistles(string attack, int redraws, int whistles)
    {
        var t = Arena();
        t.World.Presentation.Enabled = true;
        var e = Begin(t, attack, true, Vector2.UnitX, 200f);
        Assert.True(BossKit.StepUntil(t, () => !e.Action.Active, 900));
        var cues = t.World.Presentation.Cues.AsSpan().ToArray().Where(c => c.Source == e.Id).ToArray();
        Assert.Equal(redraws, cues.Count(c => c.Kind == CueKind.IsellaRedraw));
        Assert.Equal(whistles, cues.Count(c => c.Kind == CueKind.IsellaIncoming));
        if (attack == "fire_fan") Assert.Single(cues, c => c.Kind == CueKind.EnemyShot && c.Pattern == attack);
    }

    private static RecordingSpawner Rec(TestWorld t) => (RecordingSpawner)t.World.Spawner;

    /// <summary>한 번 내려찍는 동안의 일. 시각은 떨어지기 시작한 뒤의 초다.</summary>
    private readonly record struct Fall(float HitAt, float BurstAt, float Hidden, Vector2 From, Vector2 Center, Vector2 HeroAtStart);

    /// <summary><paramref name="move"/> = (떨어지기 시작한 뒤 초(그 전에는 음수), 내려온 이셀라에서 주인공 쪽) → 이번 틱 속도.</summary>
    private static List<Fall> Drop(bool enraged, Vector2 dir, float distance, Func<float, Vector2, Vector2> move, List<EnemyProjectileSpawn>? waves = null)
    {
        var t = Arena();
        var e = Begin(t, "ambush", enraged, dir, distance);
        var at = t.Hero.Pos;
        var falls = new List<Fall>();
        float hp = t.Hero.Hp, clock = -1f, hidden = 0f;
        for (int i = 0; i < 900 && e.Action.Active; i++)
        {
            at += move(clock, MathX.NormalizeOr(at - e.Pos, dir)) * World.Dt;
            t.PlaceHero(at);
            var before = e.Action;
            t.Step();
            if (e.Life == LifeState.Emerging) hidden += World.Dt;
            if (e.Action.Sub == CinderDrop.Dropping && before.Sub != CinderDrop.Dropping)
            {
                falls.Add(new(-1f, -1f, hidden, e.Pos, e.Action.Point, at));
                (clock, hidden) = (0f, 0f);
                hp = t.Hero.Hp;
                continue;
            }
            if (clock >= 0f) clock += World.Dt;
            if (e.Action.Sub != CinderDrop.Dropping || falls.Count == 0) continue;
            Assert.Equal(falls[^1].Center, e.Action.Point);   // 터질 자리는 따라오지 않는다
            if (e.Action.Hit && !before.Hit) falls[^1] = falls[^1] with { BurstAt = clock };
            if (t.Hero.Hp < hp && falls[^1].HitAt < 0f) falls[^1] = falls[^1] with { HitAt = clock };
            hp = t.Hero.Hp;
        }
        Assert.False(e.Action.Active);
        waves?.AddRange(Rec(t).Projectiles);
        return falls;
    }

    [Theory, InlineData(100f), InlineData(260f), InlineData(480f)]
    public void She_drops_beside_whoever_stands_still_and_only_the_final_burst_hurts(float distance)
    {
        Assert.All(Directions, dir =>
        {
            var fall = Assert.Single(Drop(false, dir, distance, (_, _) => Vector2.Zero));
            Assert.InRange(Vector2.Distance(fall.From, fall.Center), 24f, 62f);
            Assert.Equal(fall.HeroAtStart, fall.Center);
            Assert.InRange(fall.Hidden, .6f, .7f);
            // 칼질이 이어지는 1.58초 동안에는 다치지 않고, 베인 자리가 터지는 바로 그 틱에만 맞는다.
            Assert.InRange(fall.BurstAt, IsellaBody.Lead / .8f - .03f, IsellaBody.Lead / .8f + .03f);
            Assert.Equal(fall.BurstAt, fall.HitAt);
        });
    }

    [Theory, InlineData(false), InlineData(true)]
    public void Running_or_rolling_out_during_the_slashes_escapes_the_burst(bool enraged)
    {
        // 내려서는 것을 보고 0.25초 만에 달리거나, 터지기 직전에 한 번 구른다.
        float lead = IsellaBody.Lead / (enraged ? 1.3f : .8f);
        Assert.All(Directions, dir => Assert.All(Drop(enraged, dir, 220f, (t, away) => t >= .25f && t < lead ? away * Run : Vector2.Zero), f => Assert.Equal(-1f, f.HitAt)));
        Assert.All(Directions, dir => Assert.All(Drop(enraged, dir, 220f, (t, away) => t >= lead - .34f && t < lead - .04f ? away * Roll : Vector2.Zero), f => Assert.Equal(-1f, f.HitAt)));
    }

    [Fact]
    public void In_frenzy_she_drops_three_times_from_different_sides_and_ends_with_three_blades_of_fire()
    {
        Assert.All(Directions, dir =>
        {
            var waves = new List<EnemyProjectileSpawn>();
            var falls = Drop(true, dir, 220f, (_, _) => Vector2.Zero, waves);
            Assert.Equal(3, falls.Count);
            Assert.All(falls, f => Assert.Equal(f.BurstAt, f.HitAt));
            for (int i = 1; i < falls.Count; i++)
                Assert.True(BossKit.Between(falls[i].From - falls[i].Center, falls[i - 1].From - falls[i - 1].Center) > 60f);
            Assert.Equal(["pj_ember_slash", "pj_ember_slash", "pj_ember_slash"], waves.Select(w => w.Def.Id));
            Assert.InRange(BossKit.Between(waves[0].Dir, waves[2].Dir), 87f, 89f);
            Assert.InRange(BossKit.Between(waves[1].Dir, falls[^1].Center - falls[^1].From), 0f, 1f);
        });
    }

    /// <summary>다 터진 뒤 일어서는 동안은 다칠 수 있고 움직이지 않는다. 힘없는 1페이즈에는 더 더디게 일어서고, 칼질이 빨라지는 2페이즈에도 이 틈은 줄지 않는다.</summary>
    [Theory, InlineData(false), InlineData(true)]
    public void Rising_always_leaves_an_opening(bool enraged)
    {
        var t = Arena();
        var e = Begin(t, "ambush", enraged, Vector2.UnitX, 220f);
        int chain = enraged ? 3 : 1;
        Assert.True(BossKit.StepUntil(t, () => e.Action is { Sub: CinderDrop.Dropping, Hit: true } && e.Action.Count == chain - 1, 900));
        Assert.True(e.InvulnUntilTick <= t.World.Tick);
        Assert.Equal(LifeState.Active, e.Life);
        var at = e.Pos;
        int open = 0;
        for (; open < 120 && e.Action.Active; open++) t.Step();
        float rise = enraged ? IsellaBody.Rise : IsellaBody.Rise / .8f;
        Assert.InRange(open * World.Dt, rise - .04f, rise + .04f);
        Assert.InRange(Vector2.Distance(at, e.Pos), 0f, 4f);   // 주인공과 겹치지 않게 밀리는 몇 px
    }

    [Fact]
    public void While_vanished_she_can_be_neither_aimed_at_nor_hurt()
    {
        var t = Arena();
        var e = Begin(t, "ambush", false, Vector2.UnitX, 220f);
        Assert.True(e.IsTargetable);
        Assert.True(BossKit.StepUntil(t, () => e.Life == LifeState.Emerging, 90));
        float hp = e.Hp;
        for (; e.Life == LifeState.Emerging; t.Step())
        {
            Assert.False(e.IsTargetable);
            t.World.Damage.ToEnemy(e.Id, 50, 0, 0, -1, Vector2.UnitX);
        }
        Assert.Equal(hp, e.Hp);
    }

    [Fact]
    public void She_does_not_drop_behind_a_wall()
    {
        for (int side = -1; side <= 1; side += 2)
        {
            var t = Arena();
            t.World.Nav = new Heroes.ThinWallNav(t.World.Nav, t.Hero.Pos.X + side * 26f, 8f, false);
            var e = Begin(t, "ambush", true, new Vector2(side, 0f), 220f);
            int seen = 0;
            for (int i = 0; i < 900 && e.Action.Active; i++, t.Step())
            {
                if (e.Action.Sub != CinderDrop.Dropping || e.Action.Stage != 1) continue;
                seen++;
                Assert.True(t.World.Nav.ProjectileLineClear(e.Pos, t.Hero.Pos));
            }
            Assert.True(seen > 100);
        }
    }

    // ── 옮겨 다니는 저격 ──────────────────────────────────────

    /// <summary>한 발: 쏜 자리, 나간 방향, 새 사선을 보여 준 시간, 조준을 멈춘 채 버틴 시간.</summary>
    private readonly record struct Shot(Vector2 From, Vector2 Dir, float Warned, float Locked);

    private static List<Shot> Snipe(TestWorld t, Enemy e, Func<Vector2, Vector2>? move = null)
    {
        var shots = new List<Shot>();
        var marks = new List<BossMark>();
        float warned = 0f, locked = 0f;
        var aim = Vector2.Zero;
        var at = t.Hero.Pos;
        for (int i = 0; i < 900 && e.Action.Active; i++)
        {
            marks.Clear();
            BossWarningArt.Collect(t.World, e, marks);
            if (marks.Count > 0)
            {
                var mark = Assert.Single(marks);
                Assert.Equal(BossMarkKind.Lance, mark.Kind);
                var dir = Vector2.Normalize(mark.To - mark.From);
                warned += World.Dt;
                locked = Vector2.Dot(dir, aim) > .999999f ? locked + World.Dt : 0f;
                aim = dir;
            }
            int before = Rec(t).Projectiles.Count;
            if (move is not null) t.PlaceHero(at += move(e.Action.Dir) * World.Dt);
            t.Step();
            if (Rec(t).Projectiles.Count == before) continue;
            var arrow = Rec(t).Projectiles[^1];
            Assert.Equal(before + 1, Rec(t).Projectiles.Count);
            Assert.Equal(BossWarningArt.LanceId, arrow.Def.Id);
            Assert.True(Vector2.Dot(arrow.Dir, aim) > .999f, "보여 준 사선과 다른 쪽으로 나갔다");
            shots.Add(new(e.Pos, arrow.Dir, warned, locked));
            warned = locked = 0f;
        }
        Assert.False(e.Action.Active);
        return shots;
    }

    [Fact]
    public void In_frenzy_she_snipes_three_times_and_moves_after_each_shot()
    {
        Assert.All(Directions, dir =>
        {
            var t = Arena();
            var e = Begin(t, "piercing_shot", true, dir, 200f);
            float side = 0f;
            var shots = Snipe(t, e, aim => new Vector2(-aim.Y, aim.X) * (80f * MathF.Sin(side += .02f)));
            Assert.Equal(3, shots.Count);
            for (int i = 1; i < shots.Count; i++)
            {
                Assert.True(Vector2.Distance(shots[i].From, shots[i - 1].From) > 120f, $"{Vector2.Distance(shots[i].From, shots[i - 1].From)}px");
                Assert.InRange(Vector2.Distance(shots[i].From, t.Hero.Pos), 95f, 330f);
                // 첫 발보다 빨리 쏘지만 새 사선을 보여 주고, 놓기 전에 조준을 멈추는 시간은 같다.
                Assert.InRange(shots[i].Warned, .6f, .7f);
            }
            Assert.All(shots, s => Assert.InRange(s.Locked, .18f, .27f));
        });
    }

    [Fact]
    public void Before_frenzy_she_snipes_once()
    {
        var t = Arena();
        var e = Begin(t, "piercing_shot", false, Vector2.UnitX, 260f);
        Assert.Single(Snipe(t, e));
        Assert.DoesNotContain(Rec(t).Telegraphs, m => m.Blast.Damage > 0);
    }

    /// <summary>화살이 지나간 길은 가까운 곳부터 차례로 터지고, 벽을 넘지 않는다.</summary>
    [Theory, InlineData(false), InlineData(true)]
    public void The_path_of_each_arrow_explodes_outward_and_stops_at_a_wall(bool walled)
    {
        var t = Arena();
        var e = Begin(t, "piercing_shot", true, Vector2.UnitX, 200f);
        if (walled) t.World.Nav = new Heroes.ThinWallNav(t.World.Nav, t.Hero.Pos.X + 60f, 8f, false);
        Assert.True(BossKit.StepUntil(t, () => Rec(t).Projectiles.Count > 0, 120));
        var arrow = Rec(t).Projectiles[0];
        var blasts = Rec(t).Telegraphs.Where(m => m.Blast.Damage > 0).ToList();
        if (walled) Assert.InRange(blasts.Count, 2, 5);
        else Assert.Equal(8, blasts.Count);
        for (int i = 0; i < blasts.Count; i++)
        {
            var way = blasts[i].Pos - e.Pos;
            Assert.True(BossKit.Between(way, arrow.Dir) < 1f);
            Assert.True(t.World.Nav.ProjectileLineClear(e.Pos, blasts[i].Pos));
            if (i == 0) continue;
            Assert.Equal(60f, Vector2.Distance(blasts[i].Pos, blasts[i - 1].Pos), 1);
            Assert.Equal(.07f, blasts[i].Time - blasts[i - 1].Time, 3);
        }
    }

    [Fact]
    public void She_always_reappears_where_she_can_see_the_hero()
    {
        for (int side = -1; side <= 1; side += 2)
        {
            var t = Arena();
            var e = Begin(t, "piercing_shot", true, new Vector2(side, 0f), 200f);
            // 주인공 바로 옆의 벽. 옮겨 갈 수 있는 자리의 절반이 가려진다.
            t.World.Nav = new Heroes.ThinWallNav(t.World.Nav, t.Hero.Pos.X + side * 40f, 8f, false);
            var shots = Snipe(t, e);
            Assert.Equal(3, shots.Count);
            Assert.All(shots, s => Assert.True(t.World.Nav.ProjectileLineClear(s.From, t.Hero.Pos)));
        }
    }
}
