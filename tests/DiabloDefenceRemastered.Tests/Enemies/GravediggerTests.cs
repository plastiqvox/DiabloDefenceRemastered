using DiabloDefenceRemastered.Core.Audio;
using DiabloDefenceRemastered.Core.Sim.Combat;
using DiabloDefenceRemastered.Core.Sim.Director;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Hazards;
using DiabloDefenceRemastered.Core.Sim.Heroes;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Tests.Art;
using DiabloDefenceRemastered.Tests.Combat;
using DiabloDefenceRemastered.Tests.Heroes;

namespace DiabloDefenceRemastered.Tests.Enemies;

/// <summary>무덤지기 규칙(2026-12-31). 피해는 납골당의 최초 배율 2배가 곱해진 값이다.</summary>
public sealed class GravediggerTests
{
    private const float Life = 1000f;

    private static (TestWorld T, Enemy E) Duel(float dx, float dy = 0f, bool control = false)
    {
        var b = new TestWorldBuilder().WithDefs(RealArtDefs.Defs)
            .Setup(w =>
            {
                w.Spawner = new CombatSpawner(w);
                w.Hero.MaxHp = w.Hero.Hp = Life;
            })
            .WithSystem(SimPhase.EnemyThink, new EnemyThinkSystem())
            .WithSystem(SimPhase.Locomotion, new Motion())
            .WithSystem(SimPhase.Hazards, new HazardsSystem())
            .WithSystem(SimPhase.DamageResolve, new DamageResolveSystem());
        if (control) b.WithSystem(SimPhase.HeroControl, new HeroControlSystem());
        var t = b.Build();
        t.PlaceHero(t.World.MapSize * .5f);
        t.Hero.MaxHp = t.Hero.Hp = Life;
        var e = Wp4Defs.Spawn(t, Gravedigger.Id, t.Hero.Pos - new Vector2(dx, dy));
        e.Life = LifeState.Active;
        return (t, e);
    }

    /// <summary>주인공과, 곧게 내딛는 적만 옮긴다. 걷기는 규칙 밖이라 뺀다.</summary>
    private sealed class Motion : ISimSystem
    {
        private readonly BlinkKit.HeroMotion _hero = new();

        public void Tick(World world)
        {
            _hero.Tick(world);
            foreach (var e in world.Enemies.Items)
                if (e.Intent.Kind == MoveKind.Straight && e.Action.Active) e.Pos += e.Intent.Dir * (e.MoveSpeed * e.Intent.SpeedMul * World.Dt);
        }
    }

    private static ref PartSlot Slot(Enemy e) => ref Gravedigger.Slot(e);

    /// <summary>직전 공격을 정해 두고 다음 공격이 무엇인지 본다.</summary>
    private static byte? Next(float dx, byte? last = null, Action<TestWorld, Enemy>? setup = null, int within = 3)
    {
        var (t, e) = Duel(dx);
        t.Step();
        e.Action = ActionState.None;
        ref var slot = ref Slot(e);
        slot = default;
        slot.Fired = true;
        slot.NextSink = int.MaxValue;
        if (last is { } l) slot.Next = (byte)(l + 1);
        setup?.Invoke(t, e);
        for (int i = 0; i < within && !e.Action.Active; i++) t.Step();
        return e.Action.Active ? e.Action.Stage : null;
    }

    private static void StepUntil(TestWorld t, Func<bool> done, int limit = 400)
    {
        for (int i = 0; i < limit && !done(); i++) t.Step();
        Assert.True(done());
    }

    // ── 고르기 ─────────────────────────────────────────────

    [Theory]
    [InlineData(60, null, Gravedigger.Sweep)]
    [InlineData(60, Gravedigger.Slam, Gravedigger.Dirt)]
    [InlineData(60, Gravedigger.Dirt, Gravedigger.Sweep)]
    [InlineData(110, null, Gravedigger.Dirt)]
    [InlineData(110, Gravedigger.Dirt, Gravedigger.Skull)]
    [InlineData(110, Gravedigger.Skull, Gravedigger.Dirt)]
    [InlineData(155, Gravedigger.Skull, Gravedigger.Dirt)]
    [InlineData(200, null, Gravedigger.Skull)]
    public void Distance_and_the_last_attack_choose_the_next(int distance, byte? last, byte expected) =>
        Assert.Equal(expected, Next(distance, last));

    [Fact]
    public void Same_skull_waits_for_a_longer_walk()
    {
        Assert.Null(Next(220, Gravedigger.Skull, (t, e) => Slot(e).NextJab = t.World.Tick + 60));
        Assert.Equal(Gravedigger.Skull, Next(220, Gravedigger.Skull));
    }

    [Fact]
    public void Hook_opens_four_seconds_after_the_first_look_and_then_every_eight()
    {
        var (t, e) = Duel(220);
        t.Step(2);
        Assert.Equal(Gravedigger.Skull, e.Action.Stage);
        Assert.InRange(Slot(e).NextSink - t.World.Tick, 235, 240);
        Assert.Equal(Gravedigger.Hook, Next(220, null, (t, e) => Slot(e).NextSink = 0));
        var (t2, e2) = Duel(220);
        Slot(e2).Fired = true;
        t2.Step(2);
        Assert.Equal(Gravedigger.Hook, e2.Action.Stage);
        Assert.InRange(Slot(e2).NextSink - t2.World.Tick, 475, 480);
    }

    [Fact]
    public void Hook_waits_while_a_ghoul_leaps_or_the_landing_is_about_to_burst()
    {
        Assert.Equal(Gravedigger.Skull, Next(220, null, (t, e) =>
        {
            Slot(e).NextSink = 0;
            t.World.Spawner.SpawnTelegraph(new TelegraphSpawn(null, TelegraphShape.Circle, e.Pos + new Vector2(90, 0), default, 40f, 1f, Faction.Enemy, EntityId.None, new BlastSpec(38f, 1)));
        }));
        Assert.Equal(Gravedigger.Hook, Next(220, null, (t, e) =>
        {
            Slot(e).NextSink = 0;
            t.World.Spawner.SpawnTelegraph(new TelegraphSpawn(null, TelegraphShape.Circle, e.Pos + new Vector2(0, 200), default, 40f, 1f, Faction.Enemy, EntityId.None, new BlastSpec(38f, 1)));
        }));
    }

    [Fact]
    public void Lost_sight_waits_a_moment_before_attacking_again()
    {
        var (t, e) = Duel(60);
        var open = t.World.Nav;
        Slot(e).Next = Gravedigger.Dirt + 1;
        Slot(e).Fired = true;
        t.World.Nav = new WallNav(open, e.Pos.X + 28f);
        t.Step(5);
        Assert.False(e.Action.Active);
        t.World.Nav = open;
        t.Step(16);
        Assert.False(e.Action.Active);
        t.Step(4);
        Assert.True(e.Action.Active);
    }

    // ── 어둠 ───────────────────────────────────────────────

    /// <summary>등불이 닿지 않는 거리에 세운다. 걷지 못하게 매 틱 제자리로 돌린다.</summary>
    private static (TestWorld T, Enemy E, Func<int, bool> Hold) Far(float dx, float dy = 0f)
    {
        var (t, e) = Duel(dx, dy);
        var home = e.Pos;
        e.SpawnTick = -1000;
        return (t, e, ticks =>
        {
            for (int i = 0; i < ticks && !e.Action.Active; i++)
            {
                e.Pos = e.PrevPos = home;
                t.Step();
            }
            return e.Action.Active;
        });
    }

    [Fact]
    public void Throws_from_the_dark_and_shows_itself_while_throwing()
    {
        var (t, e, hold) = Far(400);
        Assert.True(t.World.Visibility.Enabled);
        Assert.True(hold(10));
        Assert.Equal(Gravedigger.Skull, e.Action.Stage);
        Assert.False(t.World.Visibility.IsClearlyVisible(e.Pos, e.BodyTop));
        Assert.InRange(FogMath.EnemyAlpha(t.World, e, t.World.Tick), 0f, .2f);
        // 던지기 한참 전에 몸이 다 드러난다.
        StepUntil(t, () => e.Action.T >= .27f);
        Assert.Equal(1f, FogMath.EnemyAlpha(t.World, e, t.World.Tick));
        StepUntil(t, () => e.Action.Hit);
        Assert.Single(t.World.Telegraphs.Items.ToArray());
        Assert.Equal(1f, FogMath.EnemyAlpha(t.World, e, t.World.Tick));
        StepUntil(t, () => !e.Action.Active);
        t.Step();
        Assert.Equal(0f, FogMath.EnemyAlpha(t.World, e, t.World.Tick));
    }

    [Theory]
    [InlineData(400f, 0f, 0f)]          // 벽 너머
    [InlineData(450f, 0f, -1f)]         // 420px 밖
    [InlineData(0f, 330f, -1f)]         // 화면 밖
    public void Does_not_throw_through_walls_beyond_reach_or_from_off_screen(float dx, float dy, float wall)
    {
        var (t, e, hold) = Far(dx, dy);
        if (wall >= 0f) t.World.Nav = new WallNav(t.World.Nav, t.Hero.Pos.X - 60f);
        Assert.False(hold(240));
        Assert.Equal(0f, FogMath.EnemyAlpha(t.World, e, t.World.Tick));
    }

    [Fact]
    public void In_the_dark_everything_but_the_skull_waits_for_the_light()
    {
        // 갈고리가 준비되고 파내기와 등불 깨짐이 밀려 있어도 어둠 속에서는 해골뿐이다.
        foreach (var setup in (Action<Enemy>[])[e => Slot(e).NextSink = 0, e => e.Hp = e.MaxHp * .6f, e => Slot(e).Form = 2])
        {
            var (t, e, hold) = Far(290);
            Slot(e).Fired = true;
            setup(e);
            Assert.True(hold(10));
            Assert.Equal(Gravedigger.Skull, e.Action.Stage);
        }
        // 등불 안으로 들어서면 한 박자 뒤에 밀린 것을 한다.
        var (u, d, stay) = Far(290);
        Slot(d).Next = Gravedigger.Skull + 1;
        Slot(d).NextJab = int.MaxValue;
        d.Hp = d.MaxHp * .6f;
        Assert.False(stay(20));
        u.PlaceHero(d.Pos + new Vector2(120f, 0f));
        u.Step(16);
        Assert.False(d.Action.Active);
        u.Step(6);
        Assert.Equal(Gravedigger.Dig, d.Action.Stage);
    }

    [Fact]
    public void Stays_visible_while_the_gate_is_open()
    {
        var (t, e, _) = Far(450);
        e.SpawnTick = t.World.Tick;
        float Seen() => FogMath.EnemyAlpha(t.World, e, t.World.Tick);
        t.Step(80);
        Assert.Equal(1f, Seen());
        t.Step(22);
        Assert.InRange(Seen(), .3f, .9f);
        t.Step(20);
        Assert.Equal(0f, Seen());
    }

    // ── 해동 ───────────────────────────────────────────────

    /// <summary>타격까지 <paramref name="left"/>초 남았을 때 얼리고, 풀린 뒤 타격까지 걸린 틱을 센다.</summary>
    private static int AfterThaw(TestWorld t, Enemy e, float left, bool ice = true)
    {
        StepUntil(t, () => e.Action.Active && Gravedigger.Windup(e.Action) - e.Action.T <= left + 1e-4f);
        Assert.False(e.Action.Hit);
        e.StunTime = 20f * World.Dt;
        e.FrozenTime = ice ? e.StunTime : 0f;
        float at = e.Action.T;
        StepUntil(t, () => !e.Stunned || e.Action.T != at);
        e.FrozenTime = 0f;
        int ticks = e.Action.T != at ? 1 : 0;
        for (; !e.Action.Hit; ticks++) t.Step();
        return ticks;
    }

    [Theory]
    [InlineData(56, .05f, 15)]          // 베기 직전
    [InlineData(110, .10f, 15)]         // 흙 직전
    [InlineData(220, .02f, 15)]         // 던지기 직전
    [InlineData(56, .40f, 24)]          // 넉넉히 남았으면 그대로
    public void Thawing_leaves_a_quarter_second_before_the_blow(int distance, float left, int ticks)
    {
        var (t, e) = Duel(distance);
        Assert.InRange(AfterThaw(t, e, left), ticks - 1, ticks + 1);
        // 얼음이 아닌 기절은 멈춘 자리에서 그대로 이어진다.
        var (u, d) = Duel(distance);
        Assert.Equal(3, AfterThaw(u, d, .05f, ice: false));
    }

    [Fact]
    public void Thawing_after_the_blow_changes_nothing()
    {
        var (t, e) = Duel(220);
        StepUntil(t, () => e.Action.Hit);
        float at = e.Action.T;
        e.StunTime = e.FrozenTime = 10f * World.Dt;
        StepUntil(t, () => e.Action.T != at);
        Assert.Equal(at + World.Dt, e.Action.T, 3);
        Assert.Single(t.World.Telegraphs.Items.ToArray());
    }

    // ── 삼연타 ─────────────────────────────────────────────

    [Fact]
    public void Three_impacts_then_a_long_opening()
    {
        var (t, e) = Duel(56);
        var hits = new List<(int Tick, float Damage)>();
        for (int i = 0; i < 160; i++)
        {
            float hp = t.Hero.Hp;
            t.Step();
            if (hp != t.Hero.Hp) hits.Add((i, hp - t.Hero.Hp));
        }
        Assert.Equal(3, hits.Count);
        Assert.InRange(hits[0].Tick, 42, 44);
        Assert.Equal(29, hits[1].Tick - hits[0].Tick);
        Assert.Equal(57, hits[2].Tick - hits[1].Tick);
        Assert.Equal([20f, 20f, 36f], hits.Select(h => h.Damage));
        t.Step(hits[2].Tick + 88 - 160);
        Assert.True(e.Action.Active && e.Action.Stage == Gravedigger.Slam && e.Action.Hit);
        t.Step(4);
        Assert.False(e.Action.Active);
        // 쉬는 1.2초 동안은 걷기만 한다.
        t.Step(68);
        Assert.False(e.Action.Active);
        t.Step(4);
        Assert.Equal(Gravedigger.Dirt, e.Action.Stage);
    }

    [Fact]
    public void Delays_only_the_return_then_only_the_slam()
    {
        float[] At(byte sub)
        {
            var a = new ActionState { Sub = sub };
            return [Of(Gravedigger.Sweep), Of(Gravedigger.Return), Of(Gravedigger.Slam)];
            float Of(byte stage) { a.Stage = stage; return Gravedigger.Windup(a); }
        }
        Assert.Equal([.70f, .30f, .75f], At(0));
        Assert.Equal([.70f, .62f, .75f], At(1));
        Assert.Equal([.70f, .30f, 1.15f], At(2));
    }

    [Theory]
    [InlineData(103, 0, true)]
    [InlineData(107, 0, false)]
    [InlineData(0, 51, true)]    // 바닥이 세로로 눌려 있어 위아래로는 화면 거리의 두 배를 간다.
    [InlineData(0, 54, false)]
    public void Sweep_touches_the_body_on_the_floor(int dx, int dy, bool hit)
    {
        var (t, e) = Duel(50);
        t.Step(30);
        Assert.Equal(Gravedigger.Sweep, e.Action.Stage);
        e.Action.Dir = Vector2.Normalize(new Vector2(dx, dy));
        e.Action.DashLength = 0f;        // 내딛지 않고 닿는 거리만 잰다
        t.PlaceHero(e.Pos + new Vector2(dx, dy));
        t.Step(14);
        Assert.Equal(hit, t.Hero.Hp < Life);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(70, true)]
    [InlineData(90, false)]
    public void Sweep_covers_the_front_arc_plus_the_body(int degrees, bool hit)
    {
        var (t, e) = Duel(60);
        t.Step(30);
        e.Action.DashLength = 0f;
        var (sin, cos) = MathF.SinCos(degrees * MathF.PI / 180f);
        t.PlaceHero(e.Pos + new Vector2(cos, sin * .5f) * 60f);
        t.Step(14);
        Assert.Equal(hit, t.Hero.Hp < Life);
    }

    [Fact]
    public void Slam_misses_the_one_who_circled_and_the_one_who_stepped_out()
    {
        foreach (var (at, hit) in new[] { (new Vector2(50, 0), true), (new Vector2(108, 0), true), (new Vector2(116, 0), false), (new Vector2(0, 45), false) })
        {
            var (t, e) = Duel(50);
            StepUntil(t, () => e.Action.Stage == Gravedigger.Slam && e.Action.T > .5f);
            float hp = t.Hero.Hp;
            e.Action.DashLength = 0f;
            t.PlaceHero(e.Pos + at);
            t.Step(20);
            Assert.True(e.Action.Hit);
            Assert.Equal(hit, t.Hero.Hp < hp);
        }
    }

    [Fact]
    public void Turns_a_quarter_toward_a_sidestep_but_never_toward_the_one_behind()
    {
        var (t, e) = Duel(55);
        t.Step(34);
        t.PlaceHero(e.Pos + new Vector2(-55, 0));
        StepUntil(t, () => e.Action.Stage == Gravedigger.Slam);
        Assert.Equal(Vector2.UnitX, e.Action.Dir);
        Assert.Equal(Life, t.Hero.Hp);

        (t, e) = Duel(55);
        t.Step(34);
        e.Action.DashLength = 0f;
        t.PlaceHero(e.Pos + new Vector2(0, 40));
        StepUntil(t, () => e.Action.Stage == Gravedigger.Return);
        var g = Gravedigger.Ground(e.Action.Dir);
        Assert.Equal(90f * .26f, MathF.Atan2(g.Y, g.X) * 180f / MathF.PI, .5f);
    }

    /// <summary>칠 때마다 겨눈 쪽으로 한 걸음 밀고 들어간다. 세로로는 바닥이 눌려 있어 화면에서 절반만 간다.</summary>
    [Theory]
    [InlineData(1, 0, 1f)]
    [InlineData(-1, 0, 1f)]
    [InlineData(0, 1, .5f)]
    public void Each_blow_treads_toward_the_hero(int x, int y, float squash)
    {
        var way = new Vector2(x, y);
        var (t, e) = Duel(60 * x, 40 * y);
        var from = e.Pos;
        float gone = 0f;
        foreach (byte stage in new[] { Gravedigger.Sweep, Gravedigger.Return, Gravedigger.Slam })
        {
            StepUntil(t, () => e.Action.Active && e.Action.Stage == stage);
            t.PlaceHero(e.Pos + way * 200f);
            Assert.InRange(Vector2.Distance(e.Pos, from + way * gone), 0f, .5f);
            StepUntil(t, () => e.Action.Hit);
            t.Step();
            gone += Gravedigger.Stride(stage) * squash;
            Assert.InRange(Vector2.Distance(e.Pos, from + way * gone), 0f, .5f);
        }
        t.Step(60);
        Assert.InRange(Vector2.Distance(e.Pos, from + way * gone), 0f, .5f);
    }

    [Fact]
    public void Treads_up_to_the_body_and_stands_when_there_is_no_room()
    {
        var (t, e) = Duel(56);
        var from = e.Pos;
        StepUntil(t, () => e.Action.Hit);
        Assert.InRange(e.Pos.X - from.X, 19f, 22f);              // 몸이 닿는 34px 앞에서 멈춘다
        var hero = t.Hero.Pos;
        StepUntil(t, () => e.Action.Stage == Gravedigger.Slam && e.Action.Hit);
        Assert.Equal(0f, e.Action.DashLength);
        Assert.InRange(e.Pos.X - from.X, 19f, 22f);
        Assert.InRange(Vector2.Distance(hero, t.Hero.Pos), 0f, .5f);         // 밀어내지 않는다

        (t, e) = Duel(-85);
        from = e.Pos;
        t.Step(20);
        t.World.Nav = new BodyWall(t.World.Nav, e.Pos.X - 30f);
        StepUntil(t, () => e.Action.Hit);
        Assert.Equal(0f, e.Action.DashLength);
        Assert.Equal(from.X, e.Pos.X, 1f);
    }

    /// <summary>첫 베기에 뒤로 굴러 피해도 그대로 서 있으면 밀고 들어온 내려찍기가 닿는다. 옆으로 돌면 닿지 않는다.</summary>
    [Theory]
    [InlineData(128, 0, true)]
    [InlineData(170, 0, false)]
    [InlineData(0, 64, false)]
    public void The_slam_reaches_the_one_who_only_rolled_back_once(int dx, int dy, bool hit)
    {
        var (t, e) = Duel(56);
        t.Step(34);
        t.PlaceHero(t.Hero.Pos + new Vector2(dx, dy));
        StepUntil(t, () => e.Action.Stage == Gravedigger.Slam);
        Assert.Equal(Life, t.Hero.Hp);
        StepUntil(t, () => e.Action.Hit);
        t.Step();
        Assert.Equal(hit, t.Hero.Hp < Life);
    }

    [Fact]
    public void Wall_stops_the_blade_and_the_skull()
    {
        foreach (var distance in new[] { 50f, 200f })
        {
            var (t, e) = Duel(distance);
            t.Step(20);
            Assert.True(e.Action.Active);
            t.World.Nav = new WallNav(t.World.Nav, e.Pos.X + 28f);
            t.Step(75);
            Assert.Equal(0, t.World.Telegraphs.Count);
            Assert.Equal(Life, t.Hero.Hp);
        }
    }

    // ── 흙과 해골 ───────────────────────────────────────────

    [Fact]
    public void Dirt_locks_early_and_hits_a_narrow_cone_without_slowing()
    {
        var (t, e) = Duel(120);
        t.Step(26);
        var dir = e.Action.Dir;
        Assert.Equal(Gravedigger.Dirt, e.Action.Stage);
        t.PlaceHero(e.Pos + new Vector2(120, 60));
        t.Step(40);
        Assert.Equal(dir, e.Action.Dir);
        Assert.Equal(Life, t.Hero.Hp);

        (t, e) = Duel(120);
        t.Step(64);
        Assert.Equal(Life - 10f, t.Hero.Hp);
        Assert.Equal(0f, t.Hero.GrabTime + t.Hero.ChillTime);
    }

    [Fact]
    public void Skull_leads_the_walk_by_at_most_forty_and_always_flies_the_same_time()
    {
        foreach (var distance in new[] { 170f, 240f })
        {
            var (t, e) = Duel(distance);
            Vector2 locked = default;
            for (int i = 0; i < 60 && t.World.Telegraphs.Count == 0; i++)
            {
                t.PlaceHero(t.Hero.Pos + new Vector2(0, 66f / 60f));
                t.Step();
                if (e.Action.T <= Gravedigger.SkullAim) locked = t.Hero.Pos;
            }
            Assert.True(t.World.Telegraphs.Count == 1, $"{distance} {e.Action.Active} {e.Action.Stage} {e.Action.T} {e.Action.Count} {e.Action.Point} {t.Hero.Pos} {e.Pos}");
            var shot = t.World.Telegraphs.Items[0];
            Assert.Equal(Gravedigger.SkullFlight, shot.Duration, 3);
            Assert.Equal(Gravedigger.Crater, shot.Blast.Radius);
            Assert.InRange(shot.Pos.Y - locked.Y, 33f, 40f);
            Assert.Equal(e.Pos, shot.End);
        }
        var (t2, e2) = Duel(200);
        for (int i = 0; i < 53; i++)
        {
            t2.PlaceHero(t2.Hero.Pos + new Vector2(0, 4f));
            t2.Step();
        }
        Assert.True(Vector2.Distance(e2.Action.Point, t2.Hero.Pos) < 4f * 20f + 1f);
        Assert.True(e2.Action.Point.Y < t2.Hero.Pos.Y);
    }

    [Theory]
    [InlineData(false, 976)]
    [InlineData(true, 1000)]
    public void Skull_deals_damage_only_at_landing(bool sidestep, int remaining)
    {
        var (t, _) = Duel(200);
        t.Step(80);
        Assert.Equal(Life, t.Hero.Hp);
        Assert.Equal(1, t.World.Telegraphs.Count);
        if (sidestep) t.PlaceHero(t.Hero.Pos + new Vector2(0, 80));
        t.Step(30);
        Assert.Equal(remaining, t.Hero.Hp);
    }

    [Fact]
    public void Blocked_throw_walks_twice_as_long()
    {
        var (t, e) = Duel(200);
        t.Step(36);
        t.World.Nav = new WallNav(t.World.Nav, e.Pos.X + 28f);
        StepUntil(t, () => !e.Action.Active);
        Assert.Equal(2.4f, Slot(e).Cooldown, 2);
        Assert.InRange(Slot(e).NextJab - t.World.Tick, 142, 145);
    }

    // ── 갈고리 ─────────────────────────────────────────────

    private static (TestWorld T, Enemy E) Hooked(float distance = 220f, bool control = false)
    {
        var (t, e) = Duel(distance, control: control);
        Slot(e).Fired = true;
        t.Step(2);
        Assert.Equal(Gravedigger.Hook, e.Action.Stage);
        return (t, e);
    }

    [Fact]
    public void Hook_drags_to_the_front_in_a_third_of_a_second_then_slams()
    {
        var (t, e) = Hooked();
        StepUntil(t, () => e.Action.Stage == Gravedigger.Yank);
        var from = t.Hero.Pos;
        Assert.InRange(from.X - e.Pos.X, 212f, 220f);   // 걸린 틱에 이미 한 걸음 끌렸다.
        int ticks = 0;
        while (e.Action.Stage == Gravedigger.Yank) { t.Step(); ticks++; }
        Assert.Equal(21, ticks);
        t.Step();
        Assert.Equal(80f, t.Hero.Pos.X - e.Pos.X, .5f);
        Assert.Equal(Gravedigger.Drop, e.Action.Stage);
        Assert.Equal(Life - 10f, t.Hero.Hp);
        t.Step(50);
        Assert.Equal(Life - 10f - 36f, t.Hero.Hp);
    }

    [Theory]
    [InlineData(false, Gravedigger.Drop)]
    [InlineData(true, Gravedigger.Miss)]
    public void Hooked_body_is_always_pulled_and_a_stuck_one_is_not_slammed(bool stuck, byte then)
    {
        // 사슬은 지나가지만 몸은 모서리에 걸리는 길. 걸렸으면 일단 끈다.
        var (t, e) = Hooked();
        t.World.Nav = new NarrowNav(t.World.Nav);
        StepUntil(t, () => e.Action.Stage == Gravedigger.Yank);
        Assert.True(t.Hero.HaulTime > 0f);
        var held = t.Hero.Pos;
        while (e.Action.Stage == Gravedigger.Yank)
        {
            if (stuck) t.PlaceHero(held);
            t.Step();
        }
        Assert.Equal(then, e.Action.Stage);
        Assert.Equal(Life - 10f, t.Hero.Hp);
    }

    /// <summary>사슬만 지나갈 수 있는 틈.</summary>
    private sealed class NarrowNav(INavWorld inner) : INavWorld
    {
        public float Clearance(Vector2 p) => inner.Clearance(p);
        public bool HasClearLine(Vector2 a, Vector2 b, float radius) => false;
        public bool ProjectileLineClear(Vector2 a, Vector2 b) => inner.ProjectileLineClear(a, b);
        public bool IsInsideMap(Vector2 p) => inner.IsInsideMap(p);
        public float PathLength(Vector2 from, Vector2 to, float radius, float maxLength) => inner.PathLength(from, to, radius, maxLength);
        public float PathLengthToHero(Vector2 from, float radius, float maxLength) => inner.PathLengthToHero(from, radius, maxLength);
        public bool TryPathStep(Vector2 from, Vector2 to, float radius, out Vector2 next) => inner.TryPathStep(from, to, radius, out next);
    }

    [Fact]
    public void Hook_does_not_push_the_one_who_is_already_close()
    {
        var (t, e) = Hooked();
        t.PlaceHero(e.Pos + new Vector2(60, 0));
        StepUntil(t, () => e.Action.Stage == Gravedigger.Yank);
        t.Step(22);
        Assert.Equal(60f, t.Hero.Pos.X - e.Pos.X, .1f);
    }

    [Fact]
    public void Roll_passes_the_hook_and_the_miss_is_a_long_opening()
    {
        var (t, e) = Hooked();
        for (int i = 0; i < 90 && e.Action.Stage == Gravedigger.Hook; i++)
        {
            t.Hero.BlinkInvulnTime = .1f;
            t.Step();
        }
        Assert.Equal(Gravedigger.Miss, e.Action.Stage);
        Assert.Equal(Life, t.Hero.Hp);
        t.Step(94);
        Assert.Equal(Gravedigger.Miss, e.Action.Stage);
        t.Step(4);
        Assert.False(e.Action.Active);
        Assert.InRange(Slot(e).Cooldown, 1.1f, 1.2f);
    }

    [Fact]
    public void Hook_stops_at_the_wall_and_walks_twice_as_long()
    {
        var (t, e) = Hooked();
        t.Step(20);
        t.World.Nav = new WallNav(t.World.Nav, e.Pos.X + 120f);
        StepUntil(t, () => e.Action.Stage == Gravedigger.Miss);
        Assert.Equal(Life, t.Hero.Hp);
        StepUntil(t, () => !e.Action.Active);
        Assert.Equal(2.4f, Slot(e).Cooldown, 2);
    }

    [Fact]
    public void Dragged_hero_cannot_act_and_a_late_roll_leaves_at_release()
    {
        var (t, e) = Hooked(control: true);
        StepUntil(t, () => e.Action.Stage == Gravedigger.Yank);
        t.World.Command = new PlayerCommand(-Vector2.UnitY, CommandButtons.Blink);
        t.Step();
        Assert.Equal(0f, t.Hero.DashTime);
        Assert.False(t.Hero.HaulDash);   // 너무 이른 입력은 버린다.
        for (int i = 0; i < 14; i++)
        {
            t.World.Command = new PlayerCommand(-Vector2.UnitY);
            t.Step();
        }
        t.World.Command = new PlayerCommand(-Vector2.UnitY, CommandButtons.Blink);
        t.Step();
        Assert.True(t.Hero.HaulDash);
        for (int i = 0; i < 12 && t.Hero.DashTime <= 0f; i++)
        {
            t.World.Command = new PlayerCommand(-Vector2.UnitY);
            t.Step();
        }
        Assert.True(t.Hero.DashTime > 0f);
        Assert.Equal(-Vector2.UnitY, t.Hero.BlinkDir);
        Assert.Equal(80f, t.Hero.Pos.X - e.Pos.X, .5f);
        Assert.True(t.Hero.FreeTime > .7f);
    }

    [Fact]
    public void Death_while_dragging_lets_go_at_once()
    {
        var (t, e) = Hooked();
        StepUntil(t, () => e.Action.Stage == Gravedigger.Yank);
        t.Step(5);
        EnemyThinkSystem.Interrupt(new EnemyCtx(t.World, e), InterruptReason.Death);
        Assert.Equal(0f, t.Hero.HaulTime);
        Assert.Equal(0f, t.Hero.KnockbackTime);
    }

    // ── 파내기 ─────────────────────────────────────────────

    private static (TestWorld T, Enemy E) Digging(float share, float distance = 200f)
    {
        var (t, e) = Duel(distance);
        t.Step();
        e.Action = ActionState.None;
        e.Hp = e.MaxHp * share;
        t.Step();
        Assert.Equal(Gravedigger.Dig, e.Action.Stage);
        return (t, e);
    }

    [Fact]
    public void Dig_raises_three_away_from_the_hero_and_only_once_per_threshold()
    {
        var (t, e) = Digging(.69f);
        t.Step(94);
        Assert.Equal(1, t.World.Enemies.Count);
        Assert.Equal(7, Slot(e).Sites.Open);
        t.Step(3);
        var raised = t.World.Enemies.Items.ToArray().Where(x => x.Def.Id == "skeleton").ToArray();
        Assert.Equal(3, raised.Length);
        Assert.All(raised, s =>
        {
            Assert.Equal(e.Id, s.Summoner);
            Assert.Equal(LifeState.Emerging, s.Life);
            Assert.InRange(s.WakeTick - t.World.Tick, 34, 37);
            Assert.True(Vector2.Distance(s.Pos, t.Hero.Pos) >= 65f);
        });
        StepUntil(t, () => e.Action.Stage != Gravedigger.Dig);
        Assert.Equal(1, Slot(e).Form);
        Assert.NotEqual(Gravedigger.Dig, e.Action.Stage);
        t.Step(3);
        Assert.True(e.Action.Active);   // 파내기 뒤에는 걷지 않는다.
    }

    [Fact]
    public void Standing_on_a_grave_cancels_only_that_one()
    {
        var (t, e) = Digging(.6f);
        t.Step(80);
        t.PlaceHero(Slot(e).Sites[0]);
        t.Step(20);
        Assert.Equal(2, t.World.Enemies.Items.ToArray().Count(x => x.Def.Id == "skeleton"));
        Assert.Equal(6, Slot(e).Sites.Open);
    }

    [Fact]
    public void Eight_percent_breaks_the_dig_ring_by_ring()
    {
        var (t, e) = Digging(.6f);
        float third = e.MaxHp * .08f / 3f;
        t.Step(10);
        for (int k = 1; k <= 2; k++)
        {
            e.Hp -= third + .1f;
            t.Step();
            Assert.Equal(k, Slot(e).JabsLeft);
            Assert.Equal(Gravedigger.Dig, e.Action.Stage);
        }
        t.Step(70);
        Assert.NotEqual(0, Slot(e).Sites.Open);
        e.Hp -= third;
        t.Step();
        Assert.Equal(Gravedigger.Stagger, e.Action.Stage);
        Assert.Equal(0, Slot(e).Sites.Open);
        t.Step(106);
        Assert.Equal(Gravedigger.Stagger, e.Action.Stage);
        Assert.Equal(1, t.World.Enemies.Count);
        t.Step(4);
        Assert.NotEqual(Gravedigger.Stagger, e.Action.Stage);
        Assert.False(Slot(e).Limp);
    }

    [Fact]
    public void Two_thresholds_at_once_become_the_last_dig_and_the_lamp_breaks()
    {
        var (t, e) = Digging(.3f);
        Assert.Equal(2, Slot(e).Form);
        t.Step(97);
        Assert.Equal(Gravedigger.Burst, e.Action.Stage);
        Assert.False(Slot(e).Limp);
        t.Step(26);
        Assert.True(Slot(e).Limp);
        StepUntil(t, () => e.Action.Stage != Gravedigger.Burst);
        for (int i = 0; i < 400; i++)
        {
            t.Step();
            Assert.False(e.Action.Active && e.Action.Stage is Gravedigger.Dig or Gravedigger.Burst);
        }
    }

    [Fact]
    public void Crossing_the_second_threshold_during_the_first_dig_merges_them()
    {
        var (t, e) = Digging(.38f);
        Assert.Equal(1, Slot(e).Form);
        t.Step(20);
        e.Hp = e.MaxHp * .34f;
        StepUntil(t, () => e.Action.Stage == Gravedigger.Burst);
        Assert.Equal(2, Slot(e).Form);
    }

    [Fact]
    public void Broken_second_dig_staggers_in_full_before_the_lamp_breaks()
    {
        var (t, e) = Digging(.34f);
        t.Step(10);
        e.Hp -= e.MaxHp * .09f;
        t.Step();
        Assert.Equal(Gravedigger.Stagger, e.Action.Stage);
        t.Step(106);
        Assert.Equal(Gravedigger.Stagger, e.Action.Stage);
        t.Step(3);
        Assert.Equal(Gravedigger.Burst, e.Action.Stage);
    }

    [Fact]
    public void After_the_lamp_breaks_only_the_combo_slam_leaves_a_fissure_and_rests_shorten()
    {
        var (t, e) = Duel(56);
        ref var slot = ref Slot(e);
        slot.Fired = slot.Limp = true;
        slot.Form = 2;
        StepUntil(t, () => e.Action.Stage == Gravedigger.Slam && e.Action.Hit);
        var fissure = Assert.Single(t.World.Telegraphs.Items.ToArray());
        Assert.Equal(TelegraphShape.Line, fissure.Shape);
        Assert.Equal(16f, fissure.Blast.Radius);
        Assert.Equal(120f, Gravedigger.Ground(fissure.End - fissure.Pos).Length(), .5f);
        Assert.Equal(.6f, fissure.Duration, 3);
        StepUntil(t, () => !e.Action.Active);
        Assert.Equal(.9f, Slot(e).Cooldown, 2);
    }

    // ── 무리와 등장 ─────────────────────────────────────────

    [Fact]
    public void Ghouls_hold_their_leap_during_the_combo_and_everyone_waits_during_the_haul()
    {
        var (t, e) = Hooked();
        var archer = Wp4Defs.Spawn(t, "skeleton_archer", e.Pos + new Vector2(80, 170));
        var ghoul = Wp4Defs.Spawn(t, "ghoul", e.Pos + new Vector2(80, -150));
        archer.Life = ghoul.Life = LifeState.Active;
        archer.WakeTick = ghoul.WakeTick = 0;
        int freed = 0, first = 0, second = 0;
        for (int i = 0; i < 260; i++)
        {
            t.Step();
            bool hauls = e.Action.Stage is Gravedigger.Hook or Gravedigger.Yank || e.Action.Stage == Gravedigger.Drop && !e.Action.Hit;
            if (e.Action.Active && hauls) Assert.False(ghoul.Action.Active);
            if (e.Action.Stage == Gravedigger.Drop && e.Action.T > .5f && freed == 0) freed = i;
            if (freed > 0 && ghoul.Action.Active && first == 0) first = i;
            if (freed > 0 && archer.Action.Active && second == 0) second = i;
        }
        Assert.True(freed > 0 && first > freed);
        Assert.True(second == 0 || Math.Abs(first - second) >= 9, $"{freed} {first} {second}");
    }

    [Fact]
    public void Enters_rooms_six_and_eight_once_each_and_never_from_the_crowd()
    {
        var stage = RealArtDefs.Defs.Stages.Get("stage_cathedral");
        Assert.DoesNotContain(stage.SpawnIntervals, i => i.Weights.Any(w => w.Ref.Id == Gravedigger.Id));
        Assert.All(stage.SpawnIntervals, i => Assert.Equal(100f, i.Weights.Sum(w => w.Weight)));
        var at = stage.Events.Where(e => e.Params is EscortEventParams v && v.Enemy.Id == Gravedigger.Id).Select(e => e.At!.Value.Seconds).ToArray();
        Assert.Equal(2, at.Length);
        Assert.InRange(at[0], stage.Rooms[5].From.Seconds, stage.Rooms[6].From.Seconds);
        Assert.InRange(at[1], stage.Rooms[7].From.Seconds, stage.Rooms[8].From.Seconds);
    }

    [Theory]
    [InlineData(55, 155, 3, "snd_grave_slam")]
    [InlineData(200, 104, 0, "snd_grave_skull")]
    public void ShovelAndImpactSoundsFollowTheAttack(int distance, int ticks, int swings, string impact)
    {
        var (t, _) = Duel(distance);
        var router = new SoundRouter(RealArtDefs.Defs);
        var buffer = t.World.Presentation;
        buffer.Enabled = true;
        t.Step(ticks);
        var sounds = new List<string>();
        foreach (var cue in buffer.Cues.AsSpan())
            if (router.TryCue(cue, t.World, out var sound)) sounds.Add(sound.Def.Id);
        Assert.Equal(swings, sounds.Count(id => id == "snd_grave_swing"));
        Assert.Equal(swings == 0 ? 1 : 0, sounds.Count(id => id == "snd_grave_flight"));
        Assert.Equal(swings == 0, sounds.Contains("snd_grave_dig"));
        Assert.Single(buffer.Effects.AsSpan().ToArray(), fx => router.TryEffect(fx, out var s) && s.Def.Id == impact);
    }

    /// <summary>x 가 <paramref name="wallX"/>인 벽. 몸이 닿아도 막힌 것으로 본다.</summary>
    private sealed class BodyWall(INavWorld inner, float wallX) : INavWorld
    {
        public float Clearance(Vector2 p) => inner.Clearance(p);
        public bool HasClearLine(Vector2 a, Vector2 b, float radius) => MathF.Min(a.X, b.X) - radius > wallX || MathF.Max(a.X, b.X) + radius < wallX;
        public bool ProjectileLineClear(Vector2 a, Vector2 b) => HasClearLine(a, b, 0f);
        public bool IsInsideMap(Vector2 p) => inner.IsInsideMap(p);
        public float PathLength(Vector2 from, Vector2 to, float radius, float maxLength) => inner.PathLength(from, to, radius, maxLength);
        public float PathLengthToHero(Vector2 from, float radius, float maxLength) => inner.PathLengthToHero(from, radius, maxLength);
        public bool TryPathStep(Vector2 from, Vector2 to, float radius, out Vector2 next) => inner.TryPathStep(from, to, radius, out next);
    }
}
