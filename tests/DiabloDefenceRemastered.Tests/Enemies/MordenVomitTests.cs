using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Common;
using DiabloDefenceRemastered.Core.Sim.Combat;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Core.Sim.Hazards;
using DiabloDefenceRemastered.Core.Sim.Projectiles;
using DiabloDefenceRemastered.Tests.Combat;
using DiabloDefenceRemastered.Tests.Sim;

namespace DiabloDefenceRemastered.Tests.Enemies;

/// <summary>모르덴이 토하는 독물. 줄기는 주인공을 따라 쏟아지고 떨어진 자리에만 장판이 깔린다. 2페이즈에는 섞여 나온 알이 거기서 깬다.</summary>
public sealed class MordenVomitTests
{
    private const float Run = 148f, Roll = 427f;
    private static GameDefs Defs => Wp4Data.Defs;
    private static IEnumerable<Vector2> Directions => Enumerable.Range(0, 8).Select(d => FacingMath.FromColumn(d, 8));

    /// <summary>토하기만 하는 모르덴.</summary>
    private static EnemyDef Only(bool ruptured)
    {
        var def = Defs.Enemies.Get("rotfeast");
        var pattern = def.Patterns.First(p => p.Id == "spit");
        if (ruptured) pattern = def.Phases[0].Patterns.FirstOrDefault(p => p.Id == "spit") ?? pattern;
        return def with
        {
            Behaviors = [], Phases = [],
            Patterns = [pattern with { ClearSight = false, RangeBand = [0f, 900f], PreferredRange = null, Cooldown = 60f }]
        };
    }

    /// <summary>
    /// "독장판이랑 독방울 탄막을 동시에 하진 말고": 바닥에 장판이 남아 있는 동안에는 탄막이 없다. 늘 떨어져 있는 상대에게는 거리를 좁히는 공격이
    /// 먼저지만, 그 사이에도 둘 다 거르지 않고 쓴다.
    /// </summary>
    [Theory]
    [InlineData(1f, 120f)]
    [InlineData(1f, 210f)]
    [InlineData(.45f, 120f)]
    [InlineData(.45f, 210f)]
    public void Pools_and_bubble_shots_take_turns(float health, float distance)
    {
        // 어느 길로 도느냐에 따라 다른 공격이 끼어들어 한 길의 수는 들쭉날쭉하다. 세 길을 합쳐 센다.
        int vomits = 0, sprays = 0, both = 0;
        foreach (float pace in new[] { .002f, .003f, .004f })
        {
            var t = new TestWorldBuilder().WithDefs(Defs).WithModules(FakeArena.Modules(weapons: false))
                .WithSystem(SimPhase.Hazards, new HazardsSystem()).WithSystem(SimPhase.Projectiles, new ProjectilesSystem()).Build();
            t.World.Spawner = new CombatSpawner(t.World);
            var home = t.Hero.Pos;
            var boss = EnemyFactory.Create(t.World, Defs.Enemies.Get("rotfeast"), EnemyRank.Normal, [], home, new SpawnContext(SpawnSource.Miniboss, EntityId.None));
            boss.Hp = boss.MaxHp * health;
            string? last = null;
            for (int i = 0; i < 90 * World.TicksPerSecond; i++)
            {
                t.Hero.Hp = t.Hero.MaxHp = 100000;
                if (health < 1f) boss.Hp = boss.MaxHp * health;
                t.PlaceHero(boss.Pos + MathX.FromAngle(i * pace) * distance);
                t.Step();
                var now = BossWarningArt.Current(boss)?.Def.Id;
                if (now != last && now == "spit") vomits++;
                if (now != last && now == "belly_spray") sprays++;
                last = now;
                bool pools = t.World.Hazards.Items.ToArray().Any(h => !h.Removed && h.Owner == boss.Id && h.CapGroup == "rot_glob");
                bool shots = t.World.Projectiles.Items.ToArray().Any(p => p.Def.Id == "pj_rot_shot" && p.Owner == boss.Id);
                if (pools && shots) both++;
            }
        }
        Assert.True(vomits >= 8 && sprays >= 8 && both <= 30, $"토하기 {vomits}, 분사 {sprays}, 겹침 {both}틱");
    }

    /// <summary>그림은 틱 사이를 앞질러 그린다. 막 나온 토사물도 주인공 쪽을 향해야 입에서 끊기지 않는다.</summary>
    [Fact]
    public void Stream_points_at_the_hero_even_before_the_next_tick()
    {
        var t = new TestWorldBuilder().WithDefs(Defs).WithModules(FakeArena.Modules(weapons: false)).Build();
        var home = t.Hero.Pos;
        var boss = EnemyFactory.Create(t.World, Only(false), EnemyRank.Normal, [], home, new SpawnContext(SpawnSource.Miniboss, EntityId.None));
        int seen = 0;
        for (int i = 0; i < 300 && seen < 60; i++)
        {
            t.Hero.Hp = t.Hero.MaxHp;
            t.PlaceHero(boss.Pos + new Vector2(-150f, 40f));
            t.Step();
            if (BossWarningArt.Current(boss)?.Actions is not [Vomit vomit, ..] || vomit.Path(boss, boss.Action, t.World.Tick) is not { } path) continue;
            seen++;
            var toHero = Vector2.Normalize(t.Hero.Pos - boss.Pos);
            for (float ahead = 0f; ahead <= 1f; ahead += .25f)
                Assert.InRange(Vector2.Dot(path.Dir((t.World.Tick - boss.Action.BeginTick + ahead - 1f) * World.Dt), toHero), .98f, 1.001f);
        }
        Assert.Equal(60, seen);
    }

    private sealed record Outcome(World World, Enemy Boss, int Blows, List<(Vector2 Pos, float Radius, float At)> Pools, Vector2 Hero);

    /// <param name="move">(토하기 시작한 뒤 초(음수는 준비 중), 보스에서 주인공 쪽) → 이번 틱 속도</param>
    private static Outcome Play(bool ruptured, Vector2 dir, float distance, Func<float, Vector2, Vector2> move, float seconds = 2.2f)
    {
        var t = new TestWorldBuilder().WithDefs(Defs).WithModules(FakeArena.Modules(weapons: false)).Build();
        t.Hero.Hp = t.Hero.MaxHp = 100000;
        var home = t.Hero.Pos - dir * (distance * .5f);
        var at = home + dir * distance;
        t.PlaceHero(at);
        var e = EnemyFactory.Create(t.World, Only(ruptured), EnemyRank.Normal, [], home, new SpawnContext(SpawnSource.Miniboss, EntityId.None));
        for (int i = 0; i < 600 && BossWarningArt.Current(e)?.Def.Id != "spit"; i++)
        {
            e.Pos = e.PrevPos = home;
            t.PlaceHero(at);
            t.Step();
        }
        var pattern = BossWarningArt.Current(e);
        var vomit = Assert.IsType<Vomit>(pattern!.Actions[0]);
        var spawner = Assert.IsType<RecordingSpawner>(t.World.Spawner);
        Assert.Empty(spawner.Hazards);   // 준비하는 동안에는 바닥에 아무것도 없다
        float clock = e.Action.T - pattern.Def.Telegraph!.Time, hp = t.Hero.Hp;
        int blows = 0;
        var pools = new List<(Vector2, float, float)>();
        for (; clock < seconds; clock += World.Dt)
        {
            t.Hero.Vel = move(clock, dir);
            at += t.Hero.Vel * World.Dt;
            t.PlaceHero(at);
            t.Step();
            if (hp - t.Hero.Hp >= vomit.Params.Damage) blows++;
            hp = t.Hero.Hp;
            foreach (var h in spawner.Hazards.Skip(pools.Count)) pools.Add((h.Pos, h.Radius, clock));
        }
        return new(t.World, e, blows, pools, at);
    }

    [Fact]
    public void Pools_appear_only_where_the_stream_lands_around_the_hero()
    {
        Assert.All(Directions, dir =>
        {
            var o = Play(false, dir, 170f, (_, _) => Vector2.Zero);
            Assert.InRange(o.Pools.Count, 5, 7);
            Assert.All(o.Pools, p => Assert.InRange(p.At, MordenBody.Soon - .02f, MordenBody.Pour + MordenBody.Late + .05f));
            Assert.All(o.Pools, p => Assert.InRange(Vector2.Distance(p.Pos, o.Hero), 0f, 60f));
            for (int i = 1; i < o.Pools.Count; i++)
                Assert.True(Vector2.Distance(o.Pools[i].Pos, o.Pools[i - 1].Pos) < o.Pools[i].Radius + o.Pools[i - 1].Radius);
        });
    }

    [Theory, InlineData(60f), InlineData(120f), InlineData(175f), InlineData(280f), InlineData(360f)]
    public void Standing_still_is_hit_once_by_the_stream(float distance) =>
        Assert.All(Directions, dir => Assert.Equal(1, Play(false, dir, distance, (_, _) => Vector2.Zero).Blows));

    /// <summary>"도달하는 속도를 줄여줘"(2026-12-31): 멀수록 늦게 닿아 줄기를 보고 비킬 틈이 있다. 가까워도 0.5초는 걸린다.</summary>
    [Fact]
    public void The_stream_takes_longer_to_reach_a_farther_hero()
    {
        float First(float distance) => Play(false, new(1f, 0f), distance, (_, _) => Vector2.Zero).Pools[0].At;
        float close = First(80f), middle = First(230f), away = First(340f);
        Assert.InRange(close, MordenBody.Soon, MordenBody.Soon + .15f);
        Assert.True(middle > close + .1f && away > middle + .2f, $"{close} {middle} {away}");
        for (float far = 0f; far <= 520f; far += 20f)
        {
            float flight = MordenBody.Flight(far);
            Assert.InRange(flight, MordenBody.Soon, MordenBody.Late);
            // 입에서 나온 것이 머리 위로 솟구치지 않고, 정한 때에 바닥에 닿는다.
            for (float air = 0f; air <= flight; air += .02f) Assert.InRange(VomitPath.Height(60f, air, flight), -.5f, 60f + 19f);
            Assert.InRange(VomitPath.Height(60f, flight, flight), -.01f, .01f);
        }
    }

    /// <summary>"토사물 뿌릴 때 캐릭터 쪽으로 뿌리고": 걷고 있어도 줄기가 뒤에 떨어지지 않는다.</summary>
    [Theory, InlineData(130f), InlineData(260f)]
    public void Walking_aside_is_still_hit(float distance)
    {
        foreach (float side in new[] { -1f, 1f })
            Assert.All(Directions, dir => Assert.Equal(1, Play(false, dir, distance, (_, away) => new Vector2(-away.Y, away.X) * (side * 80f)).Blows));
    }

    [Fact]
    public void Backing_off_or_running_or_rolling_aside_in_time_escapes_the_stream()
    {
        // 토하기 시작하는 것을 보고 움직인다.
        Assert.All(Directions, dir => Assert.Equal(0, Play(false, dir, 170f, (t, away) => t >= .1f ? away * Run : Vector2.Zero).Blows));
        foreach (float side in new[] { -1f, 1f })
        {
            Assert.All(Directions, dir => Assert.Equal(0, Play(false, dir, 170f, (t, away) => t >= .1f ? new Vector2(-away.Y, away.X) * (side * Run) : Vector2.Zero).Blows));
            Assert.All(Directions, dir => Assert.Equal(0, Play(false, dir, 170f, (t, away) =>
                t is >= .15f and < .45f ? new Vector2(-away.Y, away.X) * (side * Roll) : t >= .45f ? new Vector2(-away.Y, away.X) * (side * Run) : Vector2.Zero).Blows));
        }
    }

    [Fact]
    public void The_stream_turns_after_a_hero_who_moves_aside()
    {
        Assert.All(Directions, dir =>
        {
            var o = Play(false, dir, 170f, (t, away) => t < 1.4f ? new Vector2(-away.Y, away.X) * Run : Vector2.Zero);
            float turned = Vector2.Dot(o.Pools[^1].Pos - o.Pools[0].Pos, new Vector2(-dir.Y, dir.X));
            Assert.True(turned > 45f, $"{turned}");
            Assert.True(Vector2.Dot(o.Boss.Facing, Vector2.Normalize(o.Hero - o.Boss.Pos)) > .8f);
        });
    }

    [Fact]
    public void Eggs_come_up_only_after_the_belly_bursts_and_hatch_in_the_pools()
    {
        Assert.DoesNotContain(Play(false, new(0f, 1f), 170f, (_, _) => Vector2.Zero).World.Enemies.Items.ToArray(), e => e.Def.Id == "rot_larva");
        Assert.All(Directions, dir =>
        {
            var o = Play(true, dir, 170f, (_, _) => Vector2.Zero, seconds: 1.8f);
            var eggs = o.World.Enemies.Items.ToArray().Where(e => e.Def.Id == "rot_larva").ToList();
            Assert.InRange(eggs.Count, 6, 8);
            Assert.All(eggs, e =>
            {
                Assert.True(e.InEgg && e.Egg.Height > 0f);
                Assert.Contains(o.Pools, p => Vector2.Distance(p.Pos, e.Pos) < p.Radius + 26f);
            });
        });
        var late = Play(true, new(1f, 0f), 170f, (_, _) => Vector2.Zero, seconds: 5f);
        var larvae = late.World.Enemies.Items.ToArray().Where(e => e.Def.Id == "rot_larva").ToList();
        Assert.NotEmpty(larvae);
        Assert.All(larvae, e => Assert.False(e.InEgg));
    }

    [Fact]
    public void Morden_has_no_pool_that_appears_by_itself() =>
        Assert.DoesNotContain(Defs.Enemies.Get("rotfeast").Behaviors, b => b.Type == "ground_hazard");
}
