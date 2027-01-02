using DiabloDefenceRemastered.Core.Nav;
using DiabloDefenceRemastered.Core.Sim.Autoplay;
using DiabloDefenceRemastered.Core.Sim.Combat;
using DiabloDefenceRemastered.Core.Sim.Director;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Core.Sim.Hazards;
using DiabloDefenceRemastered.Core.Sim.Pickups;
using DiabloDefenceRemastered.Core.Sim.Projectiles;
using DiabloDefenceRemastered.Core.Sim.Weapons;
using DiabloDefenceRemastered.Tests.Art;
using DiabloDefenceRemastered.Tests.Combat;
using DiabloDefenceRemastered.Tests.Heroes;
using DiabloDefenceRemastered.Tests.Sim;

namespace DiabloDefenceRemastered.Tests.Enemies;

/// <summary>해골 대장 규칙(2027-01-01). 피해는 납골당의 최초 배율 2배가 곱해진 값이다.</summary>
public sealed class CaptainTests
{
    private const float Life = 1000f;
    private const int Start = 1200, Never = int.MaxValue / 2;

    /// <summary>대장과 부하 셋을 세운다. 나온 지 오래되어 바로 공격할 수 있고, 비킬지는 시험이 직접 정한다.</summary>
    private static (TestWorld T, Enemy E, CaptainState S) Duel(float dx, float dy = 0f, int men = 3)
    {
        var t = new TestWorldBuilder().WithDefs(RealArtDefs.Defs)
            .Setup(w =>
            {
                w.Spawner = new CombatSpawner(w);
                w.Tick = Start;
            })
            .WithSystem(SimPhase.EnemyThink, new EnemyThinkSystem())
            .WithSystem(SimPhase.Locomotion, new Motion())
            .WithSystem(SimPhase.Hazards, new HazardsSystem())
            .WithSystem(SimPhase.DamageResolve, new DamageResolveSystem())
            .Build();
        t.PlaceHero(t.World.MapSize * .5f);
        t.Hero.MaxHp = t.Hero.Hp = Life;
        var e = Wp4Defs.Spawn(t, Captain.Id, t.Hero.Pos - new Vector2(dx, dy));
        var s = Captain.Slot(e);
        (s.Born, s.RollTick) = (0, Never);
        for (int i = men; i < Captain.Chains; i++)
        {
            t.World.Enemies.Remove(s.Men[i]);
            s.Men[i] = EntityId.None;
        }
        return (t, e, s);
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

    /// <summary>x 가 <paramref name="wallX"/>인 벽.</summary>
    private sealed class Wall(INavWorld inner, float wallX) : INavWorld
    {
        public float Clearance(Vector2 p) => MathF.Min(inner.Clearance(p), MathF.Abs(wallX - p.X));
        public bool HasClearLine(Vector2 a, Vector2 b, float radius) => MathF.Min(a.X, b.X) - radius > wallX || MathF.Max(a.X, b.X) + radius < wallX;
        public bool ProjectileLineClear(Vector2 a, Vector2 b) => HasClearLine(a, b, 0f);
        public bool IsInsideMap(Vector2 p) => inner.IsInsideMap(p);
        public float PathLength(Vector2 from, Vector2 to, float radius, float maxLength) => inner.PathLength(from, to, radius, maxLength);
        public float PathLengthToHero(Vector2 from, float radius, float maxLength) => inner.PathLengthToHero(from, radius, maxLength);
        public bool TryPathStep(Vector2 from, Vector2 to, float radius, out Vector2 next) => inner.TryPathStep(from, to, radius, out next);
    }

    private static void StepUntil(TestWorld t, Func<bool> done, int limit = 400)
    {
        for (int i = 0; i < limit && !done(); i++) t.Step();
        Assert.True(done());
    }

    private static void Until(TestWorld t, Enemy e, byte stage, float at = 0f) =>
        StepUntil(t, () => e.Action.Active && e.Action.Stage == stage && e.Action.T >= at);

    private static float Hurt(TestWorld t, Enemy e, float amount, DamageFlags flags = DamageFlags.None)
    {
        float hp = e.Hp;
        t.World.Damage.Add(new DamageRequest(e.Id, EntityId.None, Faction.Hero, amount, 0f, 0f, -1, Vector2.Zero, 0f, flags));
        t.Step();
        return hp - e.Hp;
    }

    private static Enemy[] Men(TestWorld t) => [.. t.World.Enemies.Items.ToArray().Where(x => Captain.IsThrall(x) && x.IsAlive)];

    private static void Late(Enemy e, CaptainState s)
    {
        s.Late = s.Answered = true;
        s.Jaws = 0;
        Assert.Equal(0, s.Count);
    }

    // ── 보임 ───────────────────────────────────────────────

    /// <summary>뒤로 물러나며 피하는 동안 대장이 어둠에 묻히면 다음 타격을 읽을 수 없다. 한 번 보인 공격은 끝날 때까지 보이고 겨눌 수 있다.</summary>
    [Fact]
    public void An_attack_once_seen_stays_out_of_the_dark_until_it_ends()
    {
        var (t, e, s) = Duel(100);
        Assert.True(t.World.Visibility.Enabled);
        Until(t, e, Captain.Cut, .4f);
        Assert.Equal(1f, s.Lit);
        t.PlaceHero(e.Pos + new Vector2(440, 0));
        t.Step(2);
        Assert.True(e.Action.Active);
        Assert.False(t.World.Visibility.IsVisible(e.Pos));
        Assert.Equal(1f, FogMath.EnemyAlpha(t.World, e, t.World.Tick));
        Assert.True(Targetings.Visible(t.World, e));
        var open = t.World.Nav;
        t.World.Nav = new WallNav(open, e.Pos.X + 200f);
        Assert.False(Targetings.Visible(t.World, e));        // 벽 너머는 겨누지 못한다
        t.World.Nav = open;
        StepUntil(t, () => !e.Action.Active);
        t.Step(60);
        Assert.Equal(1f, FogMath.EnemyAlpha(t.World, e, t.World.Tick));
        t.Step(60);
        Assert.Equal(0f, FogMath.EnemyAlpha(t.World, e, t.World.Tick));
        Assert.False(Targetings.Visible(t.World, e));
    }

    [Fact]
    public void Standing_in_the_dark_it_stays_hidden()
    {
        var (t, e, s) = Duel(440);
        t.Step(30);
        Assert.False(e.Action.Active);
        Assert.Equal(0f, s.Lit);
        Assert.False(Targetings.Visible(t.World, e));
    }

    // ── 시각 ───────────────────────────────────────────────

    [Theory]
    [InlineData(Captain.Slam, 17f / 15f + 2f * .20f - .50f, 17f / 15f, 1.4f)]
    [InlineData(Captain.Nail, .70f, 1.45f, 1.5f)]
    [InlineData(Captain.Flail, .60f, 1.10f, 1.2f)]
    [InlineData(Captain.Bell, .60f, 1.30f, .8f)]
    [InlineData(Captain.Sweep, .50f, .80f, 1f)]
    [InlineData(Captain.Lunge, .25f, .55f, 0f)]
    [InlineData(Captain.Spring, .55f, 1.15f, 1.4f)]
    public void Every_attack_locks_then_strikes_then_opens(byte stage, float locks, float strikes, float open)
    {
        var a = new ActionState { Stage = stage };
        Assert.Equal((locks, strikes, open), (Captain.Lock(a), Captain.Windup(a), Captain.Recovery(stage)));
        Assert.Equal(.45f, Captain.Warn(a));
    }

    [Fact]
    public void Each_hung_jaw_delays_the_first_cut_and_the_rest_keep_one_beat()
    {
        float At(byte blows, byte blow = 0) => Captain.Windup(new ActionState { Stage = Captain.Cut, Sub = blows, Count = blow });
        Assert.Equal([.70f, .82f, .94f, 1.06f], new byte[] { 1, 2, 3, 4 }.Select(n => MathF.Round(At(n), 3)));
        Assert.All(new byte[] { 1, 2, 3 }, n => Assert.Equal(.60f, At(4, n)));
        Assert.Equal((1.3f, 1.8f), (Captain.Recovery(Captain.Halt), Captain.Recovery(Captain.Wall)));
        Assert.Equal((1.4f, 1.25f, 1.1f), (Captain.Recovery(Captain.Slam, 3), Captain.Recovery(Captain.Slam, 2), Captain.Recovery(Captain.Slam, 1)));
    }

    [Theory]
    [InlineData(60, 0f)]
    [InlineData(80, 0f)]
    [InlineData(140, .17f)]
    [InlineData(200, .34f)]
    [InlineData(280, .56f)]
    [InlineData(360, .79f)]
    [InlineData(400, .90f)]
    [InlineData(600, .90f)]
    public void Chance_to_slip_grows_with_distance(int floor, float chance) => Assert.Equal(chance, Captain.HopChance(floor), .005f);

    // ── 부하 ───────────────────────────────────────────────

    [Fact]
    public void Brings_three_thralls_that_stay_on_the_chain_and_never_attack_alone()
    {
        var (t, e, s) = Duel(300);
        s.Born = t.World.Tick + 600;
        Assert.Equal(3, s.Count);
        Assert.Equal(1, s.Jaws);
        Assert.All(Men(t), m => Assert.Equal((e.Id, MathF.Round(e.MaxHp * 18f / 100f)), (m.Summoner, m.MaxHp)));
        e.Pos += new Vector2(0, 300);
        t.Step(2);
        Assert.All(Men(t), m => Assert.InRange(Gravedigger.Ground(m.Pos - e.Pos).Length(), 0f, Captain.ChainLength + 1f));
        for (int i = 0; i < 200; i++)
        {
            t.Step();
            Assert.DoesNotContain(Men(t), m => m.Action.Active);
        }
    }

    [Fact]
    public void Only_one_thrall_breaks_at_a_time_and_its_jaw_is_taken_in_the_open()
    {
        var (t, e, s) = Duel(300);
        s.Born = t.World.Tick + 600;
        t.Step();
        var men = Men(t);
        foreach (var m in men) t.World.Damage.Add(new DamageRequest(m.Id, EntityId.None, Faction.Hero, 999f, 0f, 0f, -1, Vector2.Zero, 0f, DamageFlags.None));
        t.Step();
        Assert.Equal(2, s.Count);
        Assert.Equal([1f, 1f], Men(t).Select(m => m.Hp));
        t.Step(2);
        Assert.Equal(Captain.Reap, e.Action.Stage);
        Assert.True(Captain.Exposed(e));
        Assert.Equal(1, s.Jaws);
        StepUntil(t, () => !e.Action.Active);
        Assert.Equal((2, 0), (s.Jaws, s.Owed));
        // 나머지는 4초가 지나야 부서진다.
        var left = Men(t)[0];
        Assert.Equal(0f, Hurt(t, left, 999f));
        StepUntil(t, () => t.World.Tick >= s.GuardUntil);
        Assert.Equal(1f, Hurt(t, left, 999f));
        Assert.Equal(1, s.Count);
    }

    [Fact]
    public void A_wide_spell_aimed_at_the_captain_only_grazes_the_thralls()
    {
        var (t, e, s) = Duel(300);
        s.Born = t.World.Tick + 600;
        t.Step();
        var man = Men(t)[0];
        man.Hp = man.MaxHp = 1000f;
        t.Hero.TargetId = e.Id;
        Assert.Equal(25f, Hurt(t, man, 100f, DamageFlags.FromHazard), 1f);
        t.Hero.TargetId = man.Id;
        Assert.Equal(100f, Hurt(t, man, 100f, DamageFlags.FromHazard), 1f);
    }

    [Fact]
    public void Thralls_fall_with_the_captain()
    {
        var t = new TestWorldBuilder().WithDefs(RealArtDefs.Defs).WithModules(FakeArena.Modules(weapons: false)).Build();
        var e = Wp4Defs.Spawn(t, Captain.Id, t.Hero.Pos + new Vector2(200, 0));
        t.Step(5);
        Assert.Equal(3, Men(t).Length);
        (e.Hp, e.Dead, e.KillCause) = (0f, true, KillCause.Damage);
        t.Step(2);
        Assert.Empty(Men(t));
        Assert.Equal(0, t.World.SlowMoAppTicks);
    }

    // ── 고르기 ─────────────────────────────────────────────

    private static byte? Next(float dx, float dy = 0f, byte? last = null, int men = 3, bool late = false, Action<CaptainState, int>? setup = null)
    {
        var (t, e, s) = Duel(dx, dy, late ? 0 : men);
        if (late) Late(e, s);
        if (last is { } l) (s.Last, s.More) = (l, Never);
        setup?.Invoke(s, t.World.Tick);
        t.Step(3);
        return e.Action.Active ? e.Action.Stage : null;
    }

    [Theory]
    [InlineData(60, null, Captain.Cut)]
    [InlineData(105, null, Captain.Cut)]
    [InlineData(60, Captain.Cut, Captain.Nail)]
    [InlineData(180, null, Captain.Flail)]
    [InlineData(250, null, Captain.Slam)]
    public void Distance_and_the_last_attack_choose_the_next(int distance, byte? last, byte expected) => Assert.Equal(expected, Next(distance, last: last));

    [Fact]
    public void Middle_distance_goes_down_the_list_as_attacks_rest()
    {
        Assert.Equal(Captain.Slam, Next(180, setup: (s, now) => s.FlailTick = Never));
        Assert.Equal(Captain.Bell, Next(180, setup: (s, now) => s.FlailTick = s.SlamTick = Never));
        Assert.Equal(Captain.Nail, Next(180, setup: (s, now) => s.FlailTick = s.SlamTick = s.BellTick = Never));
        Assert.Null(Next(180, setup: (s, now) => s.FlailTick = s.SlamTick = s.BellTick = s.NailTick = Never));
        Assert.Equal(Captain.Flail, Next(180, men: 1));
        Assert.Equal(Captain.Slam, Next(180, men: 1, setup: (s, now) => s.FlailTick = Never));
        Assert.Equal(Captain.Nail, Next(180, men: 1, setup: (s, now) => s.FlailTick = s.SlamTick = Never));     // 혼자서는 점호가 없다
        Assert.Equal(Captain.Cut, Next(105, setup: (s, now) => s.FlailTick = Never));
        // 나온 지 얼마 안 되었으면 메치기, 병사 추, 못박기 차례로 열린다.
        Assert.Null(Next(60, setup: (s, now) => s.Born = now - 60));
        Assert.Equal(Captain.Slam, Next(180, setup: (s, now) => s.Born = now - 130));
    }

    [Fact]
    public void The_same_attack_waits_for_a_longer_walk()
    {
        void Rest(CaptainState s, int now) => s.NailTick = Never;
        Assert.Null(Next(60, last: Captain.Cut, setup: Rest));
        // 바닥이 세로로 눌려 있어 위아래로는 화면 거리의 두 배다.
        Assert.Equal(Captain.Slam, Next(0, -200));
        Assert.Null(Next(0, -200, setup: (s, now) => s.SlamTick = Never));
        Assert.Equal(Captain.Cut, Next(60, last: Captain.Cut, setup: (s, now) => s.NailTick = Never + (s.More = 0)));
        Assert.Null(Next(0, -215));
        Assert.Null(Next(290));         // 등불이 또렷이 비추지 못하는 곳에서는 걷기만 한다
    }

    [Fact]
    public void Without_thralls_the_leap_reaches_farther_and_comes_sooner()
    {
        Assert.Equal(Captain.Nail, Next(180, men: 0));
        Assert.Equal(Captain.Nail, Next(0, -200, men: 0));          // 420px 까지
        Assert.Null(Next(0, -215, men: 0));
        // 쉬는 시간이 9초에서 6초로 준다.
        Assert.Equal(Captain.Nail, Next(0, -200, men: 0, setup: (s, now) => s.NailTick = now + 170));
        Assert.Null(Next(0, -200, men: 0, setup: (s, now) => s.NailTick = now + 190));
    }

    [Theory]
    [InlineData(100, 0, false, Captain.Sweep)]
    [InlineData(200, 0, false, Captain.Spring)]
    [InlineData(200, 0, true, Captain.Lunge)]
    [InlineData(145, 0, true, null)]
    [InlineData(0, -200, false, Captain.Lunge)]
    [InlineData(0, -215, false, null)]
    public void After_the_answer_three_other_attacks(int dx, int dy, bool sprung, byte? expected) =>
        Assert.Equal(expected, Next(dx, dy, late: true, setup: (s, now) => s.SpringTick = sprung ? Never : 0));

    [Fact]
    public void Lost_sight_waits_a_moment_before_attacking_again()
    {
        var (t, e, s) = Duel(60);
        s.Seen = t.Hero.Pos;
        var open = t.World.Nav;
        t.World.Nav = new WallNav(open, e.Pos.X + 28f);
        t.Step(5);
        Assert.False(e.Action.Active);
        t.World.Nav = open;
        t.Step(16);
        Assert.False(e.Action.Active);
        t.Step(4);
        Assert.Equal(Captain.Cut, e.Action.Stage);
    }

    // ── 셈 베기 ─────────────────────────────────────────────

    [Theory]
    [InlineData(1, new[] { 50, 86 })]
    [InlineData(3, new[] { 64, 100, 136, 172 })]
    public void Cuts_once_more_than_the_jaws_on_an_even_beat(int jaws, int[] beats)
    {
        var (t, e, s) = Duel(60);
        s.Jaws = jaws;
        t.World.Presentation.Enabled = true;
        StepUntil(t, () => e.Action.Active);
        int from = t.World.Tick - 1;
        var hits = new List<(int At, float Damage)>();
        while (e.Action.Stage == Captain.Cut && e.Action.Active && t.World.Tick - from < 400)
        {
            Assert.True(Captain.Blow(e, out int blow, out int blows));
            Assert.Equal(jaws + 1, blows);
            Assert.Equal(Math.Min(hits.Count, blows - 1), blow);
            float hp = t.Hero.Hp;
            t.Hero.InvulnTime = 0f;
            t.Step();
            if (t.Hero.Hp < hp) hits.Add((t.World.Tick - 1 - from, hp - t.Hero.Hp));
        }
        Assert.Equal(beats.Length, hits.Count);
        for (int i = 0; i < beats.Length; i++) Assert.InRange(hits[i].At, beats[i] - 1, beats[i] + 1);
        Assert.Equal([.. Enumerable.Repeat(16f, jaws), 24f], hits.Select(h => h.Damage));
        // 첫 타는 0.45초 전에, 이어지는 타는 0.30초 전에 켜진다.
        var snaps = t.World.Presentation.Cues.AsSpan().ToArray().Where(c => c is { Kind: CueKind.Captain, Pattern: "snap" }).Select(c => c.Tick - from).ToArray();
        Assert.Equal(beats.Length, snaps.Length);
        for (int i = 0; i < beats.Length; i++) Assert.InRange(beats[i] - snaps[i], i == 0 ? 26 : 17, i == 0 ? 28 : 19);
        // 마지막 타가 맞았으면 빈틈이 0.6배이고 몸이 벌어지지 않는다.
        Assert.InRange(t.World.Tick - 1 - from - beats[^1], 35, 38);
    }

    [Fact]
    public void Only_a_missed_last_cut_opens_the_body()
    {
        var (t, e, s) = Duel(60);
        Until(t, e, Captain.Cut, .5f);
        Assert.False(Captain.Exposed(e));
        t.PlaceHero(e.Pos - new Vector2(60, 0));
        StepUntil(t, () => e.Action.Hit);
        Assert.Equal(Life, t.Hero.Hp);
        Assert.True(Captain.Exposed(e));
        // 두 번 맞아도 절반에서 피해가 잘리지 않도록 작은 타격으로 배율을 잰다.
        float open = Hurt(t, e, 10f);
        StepUntil(t, () => !e.Action.Active);
        Assert.False(Captain.Exposed(e));
        float closed = Hurt(t, e, 10f);
        Assert.InRange((open + e.Armor) / (closed + e.Armor), 2.45f, 2.55f);
    }

    [Theory]
    [InlineData(150, 0, true)]      // 뒤로만 물러나면 마지막 타가 따라온다
    [InlineData(290, 0, false)]
    [InlineData(-60, 0, false)]     // 안쪽으로 굴러 등 뒤로
    [InlineData(0, 45, false)]      // 옆
    public void The_last_cut_catches_a_straight_retreat(int dx, int dy, bool hit)
    {
        var (t, e, _) = Duel(60);
        Until(t, e, Captain.Cut, .5f);
        t.PlaceHero(e.Pos + new Vector2(dx, dy));
        StepUntil(t, () => e.Action.Hit);
        Assert.Equal(hit, t.Hero.Hp < Life);
    }

    // ── 사슬 메치기 ─────────────────────────────────────────

    private static (TestWorld T, Enemy E, CaptainState S) Slamming(float dx = 250f, int men = 3, float at = 0f)
    {
        var (t, e, s) = Duel(dx, men: men);
        s.FlailTick = Never;
        Until(t, e, Captain.Slam, at);
        return (t, e, s);
    }

    private static void To(TestWorld t, Enemy e, float at) => StepUntil(t, () => e.Action.Stage != Captain.Slam || e.Action.T + 1e-4f >= at);

    /// <summary>떨어지는 차례대로 적는다.</summary>
    private static List<(float At, float X, float Y)> Falls(TestWorld t, Enemy e, CaptainState s)
    {
        var falls = new List<(float, float, float)>();
        var down = new bool[Captain.Chains];
        while (e.Action.Active && e.Action.Stage == Captain.Slam)
        {
            for (int i = 0; i < Captain.Chains; i++)
                if (s.Throws[i] is { Held: true, Down: true } g && !down[i])
                {
                    down[i] = true;
                    falls.Add((e.Action.T, g.Land.X - e.Pos.X, g.Land.Y - e.Pos.Y));
                }
            t.Step();
        }
        return falls;
    }

    [Theory]
    [InlineData(3, new[] { 1.133f, 1.333f, 1.533f }, new[] { -5f, 0f, 5f }, 1.40f)]
    [InlineData(2, new[] { 1.333f, 1.533f }, new[] { 0f, 5f }, 1.25f)]
    [InlineData(1, new[] { 1.333f }, new[] { 0f }, 1.10f)]
    public void The_chain_throws_every_thrall_at_the_hero(int men, float[] times, float[] asides, float open)
    {
        var (t, e, s) = Slamming(men: men, at: 1.05f);
        t.PlaceHero(t.Hero.Pos + new Vector2(0, 50));          // 다 굳은 뒤 옆으로 비키면 아무것도 닿지 않는다
        int from = t.World.Tick;
        float began = e.Action.T;
        var falls = Falls(t, e, s);
        Assert.Equal(men, falls.Count);
        for (int i = 0; i < men; i++)
        {
            Assert.Equal(times[i], falls[i].At, .02f);
            Assert.Equal(230f, falls[i].X, 1f);
            Assert.Equal(asides[i], falls[i].Y, 1f);
        }
        Assert.Equal(Life, t.Hero.Hp);
        Assert.Equal(times[^1] + open, began + (t.World.Tick - from) * World.Dt, .04f);
        Assert.Equal(men, s.Count);
        Assert.All(Men(t), m =>
        {
            Assert.Equal(0f, m.Aloft);
            Assert.InRange(Gravedigger.Ground(m.Pos - e.Pos).Length(), 0f, Captain.ChainLength + 1f);
        });
    }

    /// <summary>떨어진 부하들은 화면에서 서로 겹치지 않게 벌어진다. 미끄러지는 거리는 어느 쪽으로 던지든 같다.</summary>
    [Theory]
    [InlineData(250, 0)]
    [InlineData(-250, 0)]
    [InlineData(0, 110)]
    [InlineData(180, 90)]
    [InlineData(-180, 90)]
    [InlineData(200, -40)]
    public void Fallen_thralls_slide_apart_on_the_screen(int dx, int dy)
    {
        var (t, e, s) = Duel(dx, dy);
        (s.FlailTick, s.BellTick, s.NailTick) = (Never, Never, Never);
        Until(t, e, Captain.Slam, 1.05f);
        t.PlaceHero(t.Hero.Pos + (dx != 0 ? new Vector2(0, 50) : new Vector2(70, 0)));
        To(t, e, 1.55f);
        var slides = s.Throws.OrderBy(g => g.Fall).Select(g => Gravedigger.Ground(g.Slide)).ToArray();
        Assert.Equal(26f, slides[0].Length(), .1f);
        Assert.Equal(0f, slides[1].Length(), .1f);
        Assert.Equal(26f, slides[2].Length(), .1f);
        Assert.InRange(MathF.Abs(slides[2].X), 18f, 26.1f);
        Assert.Equal(0f, (slides[0] + slides[2]).Length(), .1f);
    }

    /// <summary>던질 때마다 자리를 옮겨 부하 셋을 서로 먼 데 떨어뜨리고, 아무것도 닿지 않는 곳에 선다.</summary>
    private static (TestWorld T, Enemy E, CaptainState S, Vector2[] Stood) Scattered()
    {
        var (t, e, s) = Slamming(at: .64f);
        var at = t.Hero.Pos;
        Vector2[] stood = [at, at + new Vector2(0, 60), at - new Vector2(0, 60)];
        t.PlaceHero(stood[1]);
        To(t, e, .84f);
        t.PlaceHero(stood[2]);
        To(t, e, 1.04f);
        t.PlaceHero(at + new Vector2(0, 130));
        return (t, e, s, stood);
    }

    [Fact]
    public void Each_thrall_flies_at_the_hero_as_it_is_thrown()
    {
        var (t, e, s, stood) = Scattered();
        To(t, e, 1.40f);
        for (int i = 0; i < Captain.Chains; i++)
        {
            Assert.InRange(Gravedigger.Ground(s.Throws[i].Land - stood[i]).Length(), 15f, 25f);
            Assert.True(Vector2.Dot(s.Throws[i].Face, Vector2.Normalize(stood[i] - e.Pos)) > .99f);
        }
        To(t, e, 1.64f);
        Assert.Equal(Life, t.Hero.Hp);
    }

    [Theory]
    [InlineData(250, 0, 0, 1, 148f, false)]        // 위아래로 달리기
    [InlineData(0, 100, 1, 0, 148f, false)]        // 좌우로 달리기
    [InlineData(0, 100, -1, 0, 148f, false)]
    [InlineData(0, 100, 1, 0, 66f, true)]          // 걸어서는 벗어나지 못한다
    public void Running_sideways_outpaces_the_throws(int dx, int dy, int x, int y, float pace, bool hit)
    {
        var (t, e, s) = Duel(dx, dy);
        s.FlailTick = Never;
        Until(t, e, Captain.Slam, .67f);
        while (e.Action.T < 1.64f && t.Hero.Hp >= Life)
        {
            t.PlaceHero(t.Hero.Pos + new Vector2(x, y) * (pace * World.Dt));
            t.Step();
        }
        Assert.Equal(hit, t.Hero.Hp < Life);
    }

    [Theory]
    [InlineData(.95f, false)]
    [InlineData(1.05f, false)]
    [InlineData(.72f, true)]        // 너무 일찍 구르고 서 있으면 남은 부하가 따라온다
    public void One_late_roll_is_enough(float at, bool hit)
    {
        var (t, e, s) = Duel(0, 100);
        s.FlailTick = Never;
        Until(t, e, Captain.Slam, at);
        var from = t.Hero.Pos;
        float began = e.Action.T;
        while (e.Action.T < 1.64f && t.Hero.Hp >= Life)
        {
            float gone = e.Action.T - began, left = MathF.Max(0f, 1f - gone / .3f);
            t.PlaceHero(from + new Vector2(128f * (1f - left * left), 0f));        // 구르기: 128px, 0.3초, 끝에서 느려진다
            t.Hero.BlinkInvulnTime = MathF.Max(0f, .17f - gone);
            t.Step();
        }
        Assert.Equal(hit, t.Hero.Hp < Life);
    }

    [Fact]
    public void A_missed_slam_leaves_the_captain_open_while_the_thralls_cut()
    {
        var (t, e, s, _) = Scattered();
        To(t, e, 1.56f);
        Assert.True(Captain.Exposed(e));
        // 둘째 부하 옆에 서 있으면 도끼가 온다. 0.30초 전에 도끼날이 붉어지며 그때의 상대를 본다.
        t.PlaceHero(s.Throws[1].Land + new Vector2(0, 15));
        To(t, e, 1.90f);
        Assert.Equal(Life, t.Hero.Hp);
        To(t, e, 1.97f);
        Assert.Equal(Life - 12f, t.Hero.Hp);
        Assert.True(Captain.Exposed(e));               // 도끼에 맞아도 대장의 빈틈은 그대로다
        // 메치기 한 번에 맞는 것은 한 번뿐이다.
        t.Hero.InvulnTime = 0f;
        t.PlaceHero(s.Throws[2].Land);
        To(t, e, 2.3f);
        Assert.Equal(Life - 12f, t.Hero.Hp);
        Assert.InRange(Hurt(t, e, 10f), 23f, 25f);
    }

    [Theory]
    [InlineData(0f, 44f, true)]
    [InlineData(0f, 56f, false)]       // 도끼는 40px 까지 닿는다
    [InlineData(0f, -20f, true)]       // 겹쳐 서면 방향을 보지 않는다
    public void The_axe_keeps_the_way_it_was_raised(float across, float along, bool hit)
    {
        var (t, e, s, _) = Scattered();
        To(t, e, 1.56f);
        t.PlaceHero(s.Throws[1].Land + new Vector2(30, 0));
        To(t, e, 1.66f);
        Assert.True(Vector2.Dot(s.Throws[1].Face, Vector2.UnitX) > .99f);
        t.PlaceHero(s.Throws[1].Land + Gravedigger.Ground(new Vector2(along + 5f, across)) * new Vector2(1f, .25f));
        To(t, e, 2.02f);
        Assert.Equal(hit, t.Hero.Hp < Life);
    }

    [Fact]
    public void Rolling_behind_a_raised_axe_is_safe()
    {
        var (t, e, s, _) = Scattered();
        To(t, e, 1.56f);
        t.PlaceHero(s.Throws[1].Land + new Vector2(30, 0));
        To(t, e, 1.66f);
        t.PlaceHero(s.Throws[1].Land - new Vector2(40, 0));
        To(t, e, 2.02f);
        Assert.Equal(Life, t.Hero.Hp);
    }

    [Fact]
    public void A_slam_that_lands_hits_once_and_drops_the_axes()
    {
        var (t, e, s) = Slamming();
        t.World.Presentation.Enabled = true;
        To(t, e, 1.40f);
        Assert.Equal(Life - 28f, t.Hero.Hp);
        Assert.InRange(s.Struck, 1.12f, 1.16f);
        int from = t.World.Tick;
        float began = e.Action.T;
        while (e.Action.Active && e.Action.Stage == Captain.Slam)
        {
            t.Hero.InvulnTime = 0f;
            Assert.False(Captain.Exposed(e));
            t.PlaceHero(s.Throws[1].Land);
            t.Step();
        }
        Assert.Equal(Life - 28f, t.Hero.Hp);
        Assert.DoesNotContain(t.World.Presentation.Cues.AsSpan().ToArray(), c => c is { Kind: CueKind.Captain, Pattern: "axe" or "chop" });
        Assert.Equal(1.533f + 1.40f * .6f, began + (t.World.Tick - from) * World.Dt, .04f);      // 맞았으면 빈틈이 0.6배
        Assert.Equal(Captain.Slam, s.Last);
    }

    /// <summary>빗나가도 부하가 지나가는 소리가 난다.</summary>
    [Fact]
    public void The_swung_thrall_is_heard_going_by()
    {
        var (t, e, _) = Duel(180);
        Until(t, e, Captain.Flail, .62f);
        t.World.Presentation.Enabled = true;
        int from = t.World.Tick;
        float began = e.Action.T;
        t.PlaceHero(t.Hero.Pos + new Vector2(-60, 0));
        StepUntil(t, () => !e.Action.Active);
        var heard = t.World.Presentation.Cues.AsSpan().ToArray().Where(c => c is { Kind: CueKind.Captain, Pattern: "flail" }).Select(c => began + (c.Tick - from + 1) * World.Dt).ToArray();
        Assert.Equal(Captain.Windup(Captain.Flail), Assert.Single(heard), .03f);
    }

    [Fact]
    public void Every_step_of_the_slam_is_heard_in_time()
    {
        var (t, e, _) = Slamming();
        t.World.Presentation.Enabled = true;
        int from = t.World.Tick;
        float began = e.Action.T;
        To(t, e, 1.05f);
        t.PlaceHero(t.Hero.Pos + new Vector2(0, 50));
        StepUntil(t, () => !e.Action.Active);
        var heard = t.World.Presentation.Cues.AsSpan().ToArray().Where(c => c.Kind == CueKind.Captain).Select(c => (c.Pattern, At: began + (c.Tick - from + 1) * World.Dt)).ToArray();
        float[] At(string name) => [.. heard.Where(h => h.Pattern == name).Select(h => h.At)];
        void Near(string name, params float[] times)
        {
            var at = At(name);
            Assert.Equal(times.Length, at.Length);
            for (int i = 0; i < times.Length; i++) Assert.Equal(times[i], at[i], .03f);
        }
        Near("snap", .683f);
        Near("hurl", .713f, .913f, 1.113f);
        Near("slam", 1.133f, 1.333f, 1.533f);
        Near("axe", 1.433f, 1.633f, 1.833f);
        Near("chop", 1.633f, 1.833f, 2.033f);        // 바람 소리가 0.1초 앞선다
    }

    [Fact]
    public void A_wall_breaks_the_thrown_thrall_and_opens_the_captain_longest()
    {
        var (t, e, s) = Slamming(at: .88f);
        float wall = e.Pos.X + 180f;
        t.PlaceHero(t.Hero.Pos + new Vector2(0, 50));
        t.World.Nav = new Wall(t.World.Nav, wall);
        StepUntil(t, () => s.Wrecked);
        Assert.Equal(2, s.Count);
        Assert.True(Captain.Exposed(e));
        t.World.Nav = new TestWorldBuilder().WithDefs(RealArtDefs.Defs).Build().World.Nav;
        t.PlaceHero(s.Throws[0].Land);                 // 남은 도끼는 없다
        int ticks = 0;
        for (; e.Action.Active && e.Action.Stage == Captain.Slam; ticks++)
        {
            t.Step();
            Assert.All(Men(t), m => Assert.True(m.Pos.X < wall));
        }
        Assert.InRange(ticks * World.Dt, 1.36f, 1.44f);
        Assert.Equal(Life, t.Hero.Hp);
        StepUntil(t, () => e.Action.Active, 40);
        Assert.Equal(Captain.Reap, e.Action.Stage);
        StepUntil(t, () => !e.Action.Active);
        Assert.Equal(2, s.Jaws);
    }

    [Theory]
    [InlineData(.30f, true, 2)]        // 던지기 전에 부서지면 남은 둘만 던진다
    [InlineData(1.05f, false, 0)]      // 공중에서 부서지면 그 자리에서 끝난다
    public void Breaking_a_thrall_before_it_falls(float at, bool goes, int falls)
    {
        var (t, e, s) = Slamming(at: at);
        t.PlaceHero(t.Hero.Pos + new Vector2(0, 50));
        Hurt(t, t.World.Enemies.Get(s.Men[1])!, 999f);
        t.Step(2);
        Assert.Equal(goes, e.Action.Active && e.Action.Stage == Captain.Slam);
        Assert.Equal(2, s.Count);
        if (goes)
        {
            var seen = Falls(t, e, s);
            Assert.Equal(falls, seen.Count);
            Assert.Equal(1.333f, seen[0].At, .02f);
            return;
        }
        Assert.All(Men(t), m => Assert.Equal(0f, m.Aloft));
        StepUntil(t, () => e.Action.Active, 40);
        Assert.Equal(Captain.Reap, e.Action.Stage);
        Assert.InRange((t.World.Tick - s.SnapTick) * World.Dt, 0f, .1f);
        Assert.True(DiabloDefenceRemastered.Core.Art.CaptainBody.Snap.Holds(DiabloDefenceRemastered.Core.Art.CaptainBody.Frame(e, t.World.Tick)));       // 남은 사슬을 거두기 전에 줄이 끊긴 반동으로 비틀거린다
        Assert.Equal(Life, t.Hero.Hp);
    }

    [Fact]
    public void Breaking_a_fallen_thrall_calls_off_every_axe()
    {
        var (t, e, s, _) = Scattered();
        To(t, e, 1.60f);
        var land = s.Throws[1].Land;
        Hurt(t, t.World.Enemies.Get(s.Men[0])!, 999f);
        t.PlaceHero(land);
        float length = Captain.Length(e);
        t.Step(40);
        Assert.Equal(Life, t.Hero.Hp);
        Assert.Equal(length, Captain.Length(e));       // 무방비는 그대로 남는다
        Assert.True(Captain.Exposed(e));
        Assert.All(Men(t), m => Assert.InRange(Gravedigger.Ground(m.Pos - e.Pos).Length(), 0f, Captain.ChainLength + 1f));
    }

    [Fact]
    public void A_stunned_or_shoved_thrall_never_cuts_late()
    {
        foreach (bool shoved in new[] { false, true })
        {
            var (t, e, s, _) = Scattered();
            To(t, e, 1.60f);
            var man = t.World.Enemies.Get(s.Men[1])!;
            if (shoved) (man.KnockbackTime, man.KnockbackVel) = (.1f, new(100f, 0f));
            else man.StunTime = .1f;
            t.PlaceHero(s.Throws[1].Land + new Vector2(0, 10));
            To(t, e, 2.05f);
            Assert.Equal(Life, t.Hero.Hp);
        }
    }

    [Fact]
    public void Thawing_mid_throw_waits_a_quarter_second_before_the_next_fall()
    {
        var (t, e, s, stood) = Scattered();
        To(t, e, 1.26f);                                // 첫 부하는 떨어졌고 둘째가 곧 떨어진다
        t.PlaceHero(stood[1]);
        e.StunTime = e.FrozenTime = 20f * World.Dt;
        float at = e.Action.T;
        t.Step(2);
        Assert.Equal(at, e.Action.T, .02f);
        StepUntil(t, () => e.StunTime <= 0f);
        e.FrozenTime = 0f;
        int ticks = 0;
        for (; t.Hero.Hp >= Life && ticks < 60; ticks++) t.Step();
        Assert.InRange(ticks, 14, 18);
        Assert.False(s.Throws[0].Armed);
    }

    [Fact]
    public void Half_life_answers_even_while_the_thralls_are_out()
    {
        var (t, e, s, _) = Scattered();
        To(t, e, 1.60f);
        Hurt(t, e, 9999f);
        t.Step();
        Assert.Equal(Captain.Answer, e.Action.Stage);
        Assert.All(Men(t), m => Assert.Equal(0f, m.Aloft));
        Assert.DoesNotContain(s.Throws, g => g.Held);
    }

    [Fact]
    public void Shots_pass_over_the_fallen_thralls_but_not_the_waiting_ones()
    {
        var (t, e, s) = Slamming(at: .88f);
        var man = t.World.Enemies.Get(s.Men[0])!;
        Assert.False(Captain.PassedOver(t.World, man));
        t.PlaceHero(t.Hero.Pos + new Vector2(0, 50));
        To(t, e, 1.60f);
        Assert.All(Men(t), m => Assert.True(Captain.PassedOver(t.World, m)));
        Assert.False(Captain.PassedOver(t.World, e));
        t.Hero.TargetId = EntityId.None;
        Assert.Equal(e.Id, TargetLockSystem.SoftPick(t.World, 600f));
        StepUntil(t, () => !e.Action.Active);
        Assert.All(Men(t), m => Assert.False(Captain.PassedOver(t.World, m)));
    }

    [Fact]
    public void The_throw_shoves_other_enemies_without_hurting_them()
    {
        var (t, e, _) = Slamming(at: .88f);
        var near = Wp4Defs.Spawn(t, "zombie", e.Pos + new Vector2(230, 8));
        var far = Wp4Defs.Spawn(t, "zombie", e.Pos + new Vector2(230, 60));
        float hp = near.Hp;
        To(t, e, 1.15f);
        Assert.Equal(hp, near.Hp);
        Assert.InRange(near.StunTime, .45f, .51f);
        Assert.Equal(30f * (1f - near.KnockbackResist), Gravedigger.Ground(near.KnockbackVel).Length() * DamageResolveSystem.KnockbackDuration, .5f);
        Assert.Equal((0f, 0f), (far.StunTime, far.KnockbackTime));
    }

    [Fact]
    public void It_throws_where_the_hero_was_last_seen()
    {
        var (t, e, _) = Slamming(at: .50f);
        var seen = t.Hero.Pos;
        t.World.Nav = new WallNav(t.World.Nav, e.Pos.X + 28f);
        t.PlaceHero(seen + new Vector2(0, 80));
        To(t, e, .88f);
        Assert.InRange(Vector2.Distance(seen, e.Action.Point), 0f, 2f);
    }

    /// <summary>한 줄 너머(위 −1, 아래 1)로는 몸이 지나가지 못하는 방.</summary>
    private sealed class Ledge(INavWorld inner, float y, int side) : INavWorld
    {
        public float Clearance(Vector2 p) => inner.Clearance(p);
        public bool HasClearLine(Vector2 a, Vector2 b, float radius) => (b.Y - y) * side < 0f && inner.HasClearLine(a, b, radius);
        public bool ProjectileLineClear(Vector2 a, Vector2 b) => inner.ProjectileLineClear(a, b);
        public bool IsInsideMap(Vector2 p) => inner.IsInsideMap(p);
        public float PathLength(Vector2 from, Vector2 to, float radius, float maxLength) => inner.PathLength(from, to, radius, maxLength);
        public float PathLengthToHero(Vector2 from, float radius, float maxLength) => inner.PathLengthToHero(from, radius, maxLength);
        public bool TryPathStep(Vector2 from, Vector2 to, float radius, out Vector2 next) => inner.TryPathStep(from, to, radius, out next);
    }

    /// <summary>길의 한가운데만 트였고 그 옆은 기둥에 막힌 방.</summary>
    private sealed class Slit(INavWorld inner, float y) : INavWorld
    {
        public float Clearance(Vector2 p) => inner.Clearance(p);
        public bool HasClearLine(Vector2 a, Vector2 b, float radius) => inner.HasClearLine(a, b, radius);
        public bool ProjectileLineClear(Vector2 a, Vector2 b) => MathF.Abs(a.Y - y) < 5f && MathF.Abs(b.Y - y) < 5f;
        public bool IsInsideMap(Vector2 p) => inner.IsInsideMap(p);
        public float PathLength(Vector2 from, Vector2 to, float radius, float maxLength) => inner.PathLength(from, to, radius, maxLength);
        public float PathLengthToHero(Vector2 from, float radius, float maxLength) => inner.PathLengthToHero(from, radius, maxLength);
        public bool TryPathStep(Vector2 from, Vector2 to, float radius, out Vector2 next) => inner.TryPathStep(from, to, radius, out next);
    }

    [Fact]
    public void It_needs_a_clear_lane_and_thralls_that_can_break()
    {
        var (t, e, s) = Duel(250);
        t.World.Nav = new Slit(t.World.Nav, e.Pos.Y);
        t.Step(3);
        Assert.Equal(Captain.Nail, e.Action.Stage);
        Assert.Equal(Captain.Nail, Next(250, setup: (s, now) => s.GuardUntil = now + 200));      // 방금 부서져 지켜지는 부하는 던지지 않는다
    }

    [Theory]
    [InlineData(-1f)]
    [InlineData(-.4f)]
    [InlineData(0f)]
    [InlineData(.7f)]
    [InlineData(1.1f)]
    public void A_slanting_run_ends_facing_the_wall(float angle)
    {
        var (t, _, _) = Duel(250);
        var at = t.Hero.Pos;
        var facing = Captain.Against(new Wall(t.World.Nav, at.X + 32f), at, Gravedigger.OnFloor(MathX.FromAngle(angle), 1f));
        Assert.InRange(Gravedigger.Angle(facing, Vector2.UnitX), 0f, .16f);
        Assert.Equal(1f, facing.Length(), .001f);
    }

    // ── 뛰기 ───────────────────────────────────────────────

    [Theory]
    [InlineData(false, 0, true)]
    [InlineData(false, 70, false)]
    [InlineData(true, 0, true)]
    [InlineData(true, 74, true)]
    [InlineData(true, 90, false)]
    public void Leaps_land_where_the_hero_stood(bool late, int step, bool hit)
    {
        var (t, e, s) = Duel(250, men: late ? 0 : 3);
        s.SlamTick = Never;
        if (late) Late(e, s);
        byte stage = late ? Captain.Spring : Captain.Nail;
        Until(t, e, stage, Captain.Lock(new ActionState { Stage = stage }) + .02f);
        Assert.True(Captain.Airborne(e));
        var at = t.Hero.Pos;
        Assert.Equal(at, e.Action.Point);
        t.PlaceHero(at + new Vector2(step, 0));
        StepUntil(t, () => e.Action.Hit);
        Assert.False(Captain.Airborne(e));
        Assert.Equal(26f, at.X - e.Pos.X, .5f);
        Assert.Equal(hit ? Life - (late ? 30f : 32f) : Life, t.Hero.Hp);
        Assert.Equal(!hit, Captain.Exposed(e));
    }

    [Fact]
    public void Nail_rises_straight_and_falls_straight()
    {
        Assert.Equal(0f, Captain.Flown(Captain.Nail, .9f));
        Assert.InRange(Captain.Flown(Captain.Nail, 1.07f), .4f, .6f);
        Assert.Equal(1f, Captain.Flown(Captain.Nail, 1.25f));
    }

    // ── 병사 추와 점호 ──────────────────────────────────────

    [Theory]
    [InlineData(0, true)]
    [InlineData(-60, false)]      // 안쪽은 안전하다
    [InlineData(60, false)]       // 바깥도
    public void The_swung_thrall_sweeps_one_ring(int step, bool hit)
    {
        var (t, e, s) = Duel(180);
        Until(t, e, Captain.Flail, .62f);
        Assert.True(s.Swing.Active);
        var man = t.World.Enemies.Get(s.Men[s.Swing.Man])!;
        t.PlaceHero(t.Hero.Pos + new Vector2(step, 0));
        float most = 0f;
        while (e.Action.T < Captain.Windup(Captain.Flail))
        {
            t.Step();
            most = MathF.Max(most, man.Aloft);
        }
        Assert.Equal(1f, most, .05f);
        Assert.Equal(-Captain.SwingHalf * s.Swing.Side, s.Swing.Angle, .12f);
        StepUntil(t, () => e.Action.Hit);
        Assert.Equal(hit ? Life - 22f : Life, t.Hero.Hp);
        Assert.Equal(!hit, Captain.Exposed(e));
        Assert.Equal(180f, Gravedigger.Ground(man.Pos - e.Pos).Length(), 2f);
        StepUntil(t, () => !e.Action.Active);
        Assert.Equal(0f, man.Aloft);
        Assert.Equal(3, s.Count);
    }

    [Fact]
    public void Breaking_the_lifted_thrall_cuts_the_swing_short()
    {
        var (t, e, s) = Duel(180);
        Until(t, e, Captain.Flail, .8f);
        var man = t.World.Enemies.Get(s.Men[s.Swing.Man])!;
        Hurt(t, man, 999f);
        t.Step(3);
        Assert.Equal(Captain.Reap, e.Action.Stage);
        Assert.False(s.Swing.Active);
        Assert.Equal((2, Life), (s.Count, t.Hero.Hp));
    }

    [Fact]
    public void A_wall_breaks_the_swung_thrall()
    {
        var (t, e, s) = Duel(180);
        Until(t, e, Captain.Flail, 1.05f);
        t.World.Nav = new Wall(t.World.Nav, e.Pos.X + 120f);
        t.Step(40);
        Assert.Equal(2, s.Count);
        Assert.Equal(Captain.Reap, e.Action.Stage);
        Assert.Equal(Life, t.Hero.Hp);
    }

    [Theory]
    [InlineData(3, 0, true)]
    [InlineData(3, 60, true)]
    [InlineData(3, 75, false)]
    [InlineData(2, 60, false)]
    [InlineData(2, 40, true)]
    public void Roll_call_stabs_a_file_as_wide_as_the_thralls_left(int men, int side, bool hit)
    {
        var (t, e, s) = Duel(180, men: men);
        s.FlailTick = s.SlamTick = s.NailTick = Never;
        Until(t, e, Captain.Bell, .62f);
        t.PlaceHero(t.Hero.Pos + new Vector2(0, side * .5f));
        StepUntil(t, () => e.Action.Hit);
        Assert.Equal(hit ? Life - 12f : Life, t.Hero.Hp);
        Assert.Equal(!hit, Captain.Exposed(e));
        // 치는 순간 부하는 줄을 서서 앞으로 나와 있다.
        t.Step(4);
        Assert.All(Men(t), m =>
        {
            Assert.Equal(CaptainThrall.Stab, m.Action.Stage);
            Assert.InRange(m.Pos.X - e.Pos.X, 150f, 220f);
        });
    }

    // ── 대답 ───────────────────────────────────────────────

    [Fact]
    public void Half_life_holds_until_the_answer_then_the_thralls_fall_and_the_pole_comes_out()
    {
        var (t, e, s) = Duel(100);
        s.Born = t.World.Tick;
        t.Step();
        Hurt(t, e, 9999f);
        Assert.InRange(e.Hp, e.MaxHp * .5f - 1f, e.MaxHp * .5f);
        t.Step(2);
        s.Born = 0;
        Assert.Equal(Captain.Answer, e.Action.Stage);
        Assert.Equal(0f, Hurt(t, e, 100f));
        Until(t, e, Captain.Answer, Captain.Windup(Captain.Answer));
        t.Step();
        Assert.Empty(Men(t));
        Assert.Equal((0, 0, 0), (s.Count, s.Jaws, s.Owed));
        Assert.Equal(Life, t.Hero.Hp);
        t.Step(30);
        Assert.InRange(t.Hero.Pos.X - e.Pos.X, 175f, 190f);
        float drawn = Hurt(t, e, 20f);
        Assert.InRange(drawn, 19f, 20f);       // 뽑는 동안은 1배
        t.PlaceHero(e.Pos + new Vector2(90, 0));
        StepUntil(t, () => s.Late);
        t.Step(2);
        Assert.Equal(Captain.Sweep, e.Action.Stage);
        Assert.Equal(68f, e.MoveSpeed, .5f);
    }

    [Fact]
    public void Touching_half_while_open_answers_at_once()
    {
        var (t, e, _) = Duel(60);
        Until(t, e, Captain.Cut, .5f);
        t.PlaceHero(e.Pos - new Vector2(60, 0));
        StepUntil(t, () => Captain.Exposed(e));
        Hurt(t, e, 9999f);
        t.Step();
        Assert.Equal(Captain.Answer, e.Action.Stage);
    }

    [Theory]
    [InlineData(70, 22f, 10f)]
    [InlineData(40, 22f, 0f)]       // 안쪽에는 바닥돌이 떨어지지 않는다
    [InlineData(146, 22f, 10f)]
    [InlineData(160, 0f, 10f)]      // 종 망치는 안 닿고 더 멀리 튄 바닥돌만 닿는다
    public void The_torn_floor_falls_after_the_sweep(int distance, float bell, float rubble)
    {
        var (t, e, s) = Duel(100, men: 0);
        Late(e, s);
        Until(t, e, Captain.Sweep, .4f);
        e.Action.DashLength = 0f;
        t.PlaceHero(e.Pos + new Vector2(distance, 0));
        Until(t, e, Captain.Sweep, .9f);
        Assert.Equal(bell, Life - t.Hero.Hp);
        t.Hero.InvulnTime = 0f;
        t.Hero.Hp = Life;
        t.PlaceHero(e.Pos + new Vector2(distance, 0));
        StepUntil(t, () => e.Action.Hit);
        Assert.Equal(rubble, Life - t.Hero.Hp);
        Assert.False(Captain.Exposed(e));
    }

    // ── 사슬 비키기 ─────────────────────────────────────────

    /// <summary>주인공이 쏜 탄 하나를, 몸에 닿기 <paramref name="left"/>초 전 자리에 멈춰 세운다.</summary>
    private static Projectile Shoot(TestWorld t, Enemy e, string weapon, float left = .18f, float off = 0f, MotionKind motion = MotionKind.Straight)
    {
        var def = t.World.Defs.Weapons.Get(weapon);
        var b = t.World.Projectiles.Add();
        b.Def = def.Projectile!.Def;
        (b.Weapon, b.WeaponSlot, b.Faction, b.Motion) = (def, 0, Faction.Hero, motion);
        (b.Speed, b.Radius, b.RangeLeft) = (520f, 6f, 9999f);
        var dir = Vector2.Normalize(e.Pos - t.Hero.Pos);
        b.Vel = dir * b.Speed;
        float body = b.Radius + e.Radius, along = MathF.Sqrt(MathF.Max(0f, body * body - off * off)) + left * b.Speed;
        b.Pos = b.PrevPos = e.Pos - dir * along + new Vector2(-dir.Y, dir.X) * off;
        return b;
    }

    private static (TestWorld T, Enemy E, CaptainState S) Taut(int men = 3)
    {
        var (t, e, s) = Duel(280, men: men);
        s.Born = t.World.Tick;
        t.Step();
        (s.Taut, s.TautTick) = (true, t.World.Tick - 30);
        return (t, e, s);
    }

    [Fact]
    public void A_taut_chain_jerks_the_body_out_of_the_way_and_toward_the_hero()
    {
        var (t, e, s) = Taut();
        var from = e.Pos;
        Shoot(t, e, "firebolt");
        t.Step();
        Assert.True(Captain.Hopping(e, out var dir, out _));
        Assert.True(dir.X > 0f && dir.Y != 0f);
        Assert.Equal(0f, Hurt(t, e, 50f));
        t.Step(9);
        Assert.InRange(Hurt(t, e, 50f), 45f, 50f);          // 뒤쪽 0.11초에는 맞는다
        StepUntil(t, () => !e.Action.Active);
        var gone = Gravedigger.Ground(e.Pos - from);
        Assert.Equal(96f, gone.Length(), 1f);
        Assert.Equal(96f * MathF.Cos(55f * MathF.PI / 180f), gone.X, 1f);
        Assert.False(s.Taut);
        Assert.Equal(1, s.Hops);
    }

    [Theory]
    [InlineData("firebolt", .18f, 30f, MotionKind.Straight, true)]
    [InlineData("firebolt", .18f, 46f, MotionKind.Straight, false)]      // 몸에서 멀리 지나간다
    [InlineData("firebolt", .08f, 0f, MotionKind.Straight, false)]       // 너무 늦었다
    [InlineData("firebolt", .30f, 0f, MotionKind.Straight, false)]       // 아직 멀다
    [InlineData("glacial_spike", .18f, 0f, MotionKind.Straight, true)]
    [InlineData("chain_lightning", .18f, 0f, MotionKind.Ricochet, true)]
    [InlineData("nova", .18f, 0f, MotionKind.Straight, false)]
    [InlineData("firebolt", .18f, 0f, MotionKind.Homing, false)]
    [InlineData("hydra", .18f, 0f, MotionKind.Straight, false)]
    [InlineData("lightning_sentry", .18f, 0f, MotionKind.Straight, false)]
    public void Only_shots_the_hero_throws_past_the_body_are_slipped(string weapon, float left, float off, MotionKind motion, bool hops)
    {
        var (t, e, _) = Taut();
        Shoot(t, e, weapon, left, off, motion);
        t.Step();
        Assert.Equal(hops, Captain.Hopping(e, out _, out _));
    }

    /// <summary>팽팽해진 사슬은 부하가 많이 남은 쪽의 것이고, 몸은 그쪽으로 끌려간다. 그때 사슬 잠기는 소리가 난다.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void The_tightened_chain_tells_which_way_it_will_go(int gone)
    {
        var (t, e, s) = Duel(280);
        t.World.Presentation.Enabled = true;
        t.Step(20);
        t.World.Enemies.Remove(s.Men[gone]);
        s.Men[gone] = EntityId.None;
        bool heard = false;
        for (int i = 0; i < 400 && !s.Taut; i++)
        {
            (s.Born, s.RollTick, s.Hops) = (t.World.Tick, 0, 0);
            t.Step();
            heard |= t.World.Presentation.Cues.AsSpan().ToArray().Any(c => c is { Kind: CueKind.Captain, Pattern: "taut" });
        }
        Assert.True(s.Taut);
        Assert.True(heard);
        s.RollTick = Never;
        int lean = s.Lean, pulls = s.Pulls;
        var to = Vector2.Normalize(Gravedigger.Ground(t.Hero.Pos - e.Pos));
        for (int i = 0; i < Captain.Chains; i++)
        {
            bool on = (pulls >> i & 1) != 0;
            if (i == gone) Assert.False(on);
            else if (on)
            {
                var way = Vector2.Normalize(Gravedigger.Ground(t.World.Enemies.Get(s.Men[i])!.Pos - e.Pos));
                Assert.True((to.X * way.Y - to.Y * way.X) * lean >= .5f);
            }
        }
        Assert.NotEqual(0, lean);
        Assert.Equal(1, BitOperations.PopCount((uint)pulls));          // 비킬 쪽 하나만 팽팽하다
        t.Step(20);
        Shoot(t, e, "firebolt");
        t.Step();
        Assert.True(Captain.Hopping(e, out var dir, out _));
        Assert.Equal(lean, Math.Sign(to.X * dir.Y - to.Y * dir.X));
    }

    /// <summary>당기던 쪽이 벽에 막히면 그 반대로 몰래 비키지 않고, 다른 사슬을 새로 당겨 보인 뒤에 비킨다.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void It_never_slips_against_the_tightened_chain(int shut)
    {
        var (t, e, s) = Taut();
        s.Lean = (sbyte)shut;
        t.Step();
        Assert.Equal(shut, s.Lean);          // 길이 트였으면 그대로 둔다
        t.World.Nav = new Ledge(t.World.Nav, e.Pos.Y + 20f * shut, shut);
        t.Step();
        Assert.Equal(-shut, s.Lean);
        Assert.Equal(1, BitOperations.PopCount((uint)s.Pulls));
        Shoot(t, e, "firebolt");
        t.Step();
        Assert.False(Captain.Hopping(e, out _, out _));          // 새로 당긴 것이 보이기 전이다
        t.Step(20);
        Shoot(t, e, "firebolt");
        t.Step();
        Assert.True(Captain.Hopping(e, out var dir, out _));
        Assert.Equal(-shut, MathF.Sign(dir.Y));
    }

    [Fact]
    public void A_slack_or_just_tightened_chain_does_nothing()
    {
        foreach (var setup in (Action<TestWorld, CaptainState>[])[(t, s) => s.Taut = false, (t, s) => s.TautTick = t.World.Tick - 5])
        {
            var (t, e, s) = Taut();
            setup(t, s);
            Shoot(t, e, "firebolt");
            t.Step();
            Assert.False(e.Action.Active);
        }
    }

    [Theory]
    [InlineData(3, 3)]
    [InlineData(1, 1)]
    [InlineData(0, 0)]
    public void Slips_in_a_row_are_as_many_as_the_thralls_left(int men, int most)
    {
        var (t, e, s) = Duel(0, 200, men);
        bool Tightens(int ticks)
        {
            for (int i = 0; i < ticks; i++)
            {
                (s.Born, s.RollTick) = (t.World.Tick, 0);
                t.Step();
                if (s.Taut) return true;
            }
            return false;
        }
        for (int i = 0; i < most; i++)
        {
            (s.Hops, s.HopTick) = (i, t.World.Tick);
            Assert.True(Tightens(60));
            s.Taut = false;
        }
        (s.Hops, s.HopTick) = (most, t.World.Tick);
        Assert.False(Tightens(100));
        Assert.Equal(men > 0, Tightens(60));        // 1.8초가 지나면 다시 찬다
    }

    [Fact]
    public void Chain_slackens_when_an_attack_begins()
    {
        var (t, e, s) = Duel(60);
        (s.Taut, s.TautTick) = (true, 0);
        Until(t, e, Captain.Cut);
        t.Step();
        Assert.False(s.Taut);
    }

    // ── 난전 ───────────────────────────────────────────────

    [Fact]
    public void Stun_is_halved_and_does_not_come_back_for_three_seconds()
    {
        var (t, e, _) = Duel(300);
        Procs.Stun(e, 1f);
        Assert.Equal((.5f, 3.5f), (e.StunTime, e.StunImmuneTime));
        e.StunTime = 0f;
        Procs.Stun(e, 1f);
        Assert.Equal(0f, e.StunTime);
    }

    [Fact]
    public void Thawing_leaves_a_quarter_second_before_the_blow()
    {
        var (t, e, _) = Duel(60);
        Until(t, e, Captain.Cut, .66f);
        e.StunTime = e.FrozenTime = 20f * World.Dt;
        float at = e.Action.T;
        StepUntil(t, () => e.Action.T != at);
        e.FrozenTime = 0f;
        Assert.InRange(Captain.Windup(e.Action) - e.Action.T, .22f, .26f);
    }

    [Fact]
    public void Ghouls_hold_their_leap_during_attacks_and_everyone_waits_during_the_answer()
    {
        foreach (bool answers in new[] { false, true })
        {
            var (t, e, s) = Duel(60);
            if (answers) e.Hp = e.MaxHp * .5f;
            StepUntil(t, () => e.Action.Active);
            var ghoul = Wp4Defs.Spawn(t, "ghoul", t.Hero.Pos + new Vector2(150, 0));
            var archer = Wp4Defs.Spawn(t, "skeleton_archer", t.Hero.Pos + new Vector2(120, 60));
            ghoul.WakeTick = archer.WakeTick = 0;
            int held = 0;
            for (; e.Action.Active; held++)
            {
                Assert.False(ghoul.Action.Active);
                if (answers) Assert.False(archer.Action.Active);
                t.Step();
            }
            Assert.True(held > 60);
        }
    }

    [Fact]
    public void Autoplay_reads_the_body_language()
    {
        var (t, e, _) = Duel(60);
        Assert.True(Gestures.Speaks(e));
        Until(t, e, Captain.Cut, .4f);
        Assert.True(Gestures.Danger(e, t.Hero.Pos, t.Hero.Radius, t.World.Tick, out var from, out _, out float reach, out float time));
        Assert.Equal(.42f, time, .03f);
        Assert.True(Vector2.Distance(from, t.Hero.Pos) < reach);
        Assert.False(Gestures.Danger(e, e.Pos - new Vector2(60, 0), t.Hero.Radius, t.World.Tick, out _, out _, out _, out _));
        StepUntil(t, () => e.Action.Hit);
        Assert.False(Gestures.Danger(e, t.Hero.Pos, t.Hero.Radius, t.World.Tick, out _, out _, out _, out _));

        // 메치기는 자리가 굳은 부하를, 다 떨어진 뒤에는 도끼를 읽는다.
        (t, e, _) = Slamming(at: .60f);
        Assert.False(Gestures.Danger(e, t.Hero.Pos, t.Hero.Radius, t.World.Tick, out _, out _, out _, out _));
        To(t, e, .70f);
        Assert.True(Gestures.Danger(e, t.Hero.Pos, t.Hero.Radius, t.World.Tick, out from, out _, out reach, out time));
        Assert.Equal(1.133f - e.Action.T, time, .02f);
        Assert.Equal(230f, from.X - e.Pos.X, 1f);
        t.PlaceHero(t.Hero.Pos + new Vector2(0, 65));
        Assert.False(Gestures.Danger(e, t.Hero.Pos, t.Hero.Radius, t.World.Tick, out _, out _, out _, out _));
        (t, e, var s, _) = Scattered();
        To(t, e, 1.60f);
        t.PlaceHero(s.Throws[2].Land - new Vector2(0, 12));
        Assert.True(Gestures.Danger(e, t.Hero.Pos, t.Hero.Radius, t.World.Tick, out _, out _, out _, out time));
        Assert.Equal(2.133f - e.Action.T, time, .02f);
    }

    // ── 나오는 때와 떨구는 것 ───────────────────────────────

    [Fact]
    public void Scripted_escorts_also_observe_the_shared_strong_enemy_gap()
    {
        var t = new TestWorldBuilder().WithDefs(RealArtDefs.Defs).WithModules(FakeArena.Modules(weapons: false)).Build();
        var w = t.World;
        void Call(string id, float scale = 1f) => new EscortEvent(new EscortEventParams
            { Enemy = DefRef<EnemyDef>.To(w.Defs.Enemies.Get(id)), Escorts = 0, HpScale = scale, AtEntry = "gate_nw" }).Fire(w);
        Enemy? Strong() => w.Enemies.Items.ToArray().FirstOrDefault(x => x.Def.Strong && x.IsAlive);
        t.Step(600);
        w.Hero.MaxHp = w.Hero.Hp = 1e6f;
        Call(Captain.Id, 1.5f);
        Call(Gravedigger.Id);
        var captain = Strong()!;
        Assert.True(Captain.Is(captain));
        Assert.Equal(LifeState.Entering, captain.Life);
        Assert.Equal(3, Men(t).Length);         // 부하는 대장과 같이 걸어 들어온다
        Assert.Equal(1.5f, captain.MaxHp / Wp4Defs.Spawn(t, "skeleton_captain", w.Hero.Pos + new Vector2(200, 0)).MaxHp, .01f);
        foreach (var x in w.Enemies.Items)
            if (x.Def.Strong && x != captain) x.Removed = true;
        t.Step(200);
        Assert.Same(captain, Strong());
        (captain.Hp, captain.Dead, captain.KillCause) = (0f, true, KillCause.Damage);
        t.Step(MathX.SecondsToTicks(DirectorSystem.StrongGap, World.Dt) - 10);
        Assert.Null(Strong());
        t.Step(20);
        Assert.True(Gravedigger.Is(Strong()!));
    }

    [Fact]
    public void The_chest_never_stays_away_twice()
    {
        int drops = 0, kills = 0;
        for (ulong seed = 1; seed <= 400; seed++)
        {
            int dry = 0;
            for (int i = 0; i < 12; i++, kills++)
            {
                bool drop = DeathRewardsSystem.Promised(seed * 7919, i, .50f, 1);
                Assert.Equal(drop, DeathRewardsSystem.Promised(seed * 7919, i, .50f, 1));
                dry = drop ? 0 : dry + 1;
                drops += drop ? 1 : 0;
                Assert.True(dry <= 1);
            }
        }
        Assert.InRange(drops / (float)kills, .62f, .71f);
    }

    [Fact]
    public void Captain_joins_normal_groups_in_four_six_and_eight_without_an_escort_event()
    {
        var stage = RealArtDefs.Defs.Stages.Get("stage_cathedral");
        Assert.DoesNotContain(stage.Events, e => e.Params is EscortEventParams { Enemy.Def.Strong: true });
        Assert.DoesNotContain(stage.SpawnIntervals, i => i.Weights.Any(w => w.Ref.Id == Captain.ThrallId));
        foreach (var iv in stage.SpawnIntervals)
        {
            var room = stage.Rooms.Last(r => r.From.Seconds <= iv.From!.Value.Seconds);
            Assert.Equal(room.Number is 4 or 6 or 8, iv.Weights.Any(w => w.Ref.Id == Captain.Id && w.Weight > 0));
            float strong = iv.Weights.Where(w => w.Ref.Def.Strong).Sum(w => w.Weight);
            Assert.Equal(room.Number switch { 4 => 8f, 6 or 8 => 10f, _ => 0f }, strong);
        }
    }
}
