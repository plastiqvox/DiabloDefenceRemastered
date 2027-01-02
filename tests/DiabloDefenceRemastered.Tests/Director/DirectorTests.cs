using DiabloDefenceRemastered.Core.Sim.Director;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Tests.Art;
using DiabloDefenceRemastered.Tests.Sim;
using SimWorld = DiabloDefenceRemastered.Core.Sim.World;
using static DiabloDefenceRemastered.Tests.Enemies.Wp4Defs;

namespace DiabloDefenceRemastered.Tests.Director;

/// <summary>
/// 감독 시험 (설계서 10.1 <c>Director</c>·11.1 WP4 완료 기준): 생성 수(상한 무한·처치 없음 월드에서 구간마다 floor(초당 × 길이) ± 3),
/// 동시 최대·상한 300 과 출처별 막는 순서·지우는 순서(<c>Culled</c>), 마름모 모서리 주인공의 입구 대체 비율 로그(R23),
/// 포위 고리 반경 하한 300(실제 <c>cathedral_arena</c> 진입점의 주인공 — 생략 비율 로그), 방 모드(유예·정리 중 생성 없음, 방 문구).
/// 이웃은 <see cref="FakeArena"/> 가짜다.
/// </summary>
public sealed class DirectorTests(ITestOutputHelper output)
{
    private static readonly EnemyDef Grunt = Enemy("dir_grunt");

    private static SpawnIntervalDef Interval(float from, float to, float perSecond, int maxAlive) => new()
    {
        From = new ClockTime(from), To = new ClockTime(to), PerSecond = perSecond, MaxAlive = maxAlive,
        Weights = [new WeightEntry<EnemyDef>(DefRef<EnemyDef>.To(Grunt), 1f)],
    };

    private static GameDefs IntervalDefs(IReadOnlyList<SpawnIntervalDef> intervals, CapsDef? caps = null, int megaTiles = TestDefs.DefaultMegaTiles) =>
        Defs([Grunt], map => TestDefs.Stage(map) with { SpawnIntervals = intervals }, megaTiles: megaTiles, caps: caps);

    private static readonly CapsDef Unlimited = new() { Enemies = 100_000, EnemiesAbsolute = 100_000 };

    [Fact]
    public void Interval_spawn_count_matches_rate_in_uncapped_world()
    {
        var t = World(IntervalDefs([Interval(0f, 60f, 2f, 100_000), Interval(60f, 120f, 3.5f, 100_000)], Unlimited));
        t.Step(MathX.SecondsToTicks(60f, SimWorld.Dt));
        var first = t.World.DirectorState.IntervalSpawned;
        t.Step(MathX.SecondsToTicks(60f, SimWorld.Dt));
        var second = t.World.DirectorState.IntervalSpawned - first;
        output.WriteLine($"0:00–1:00 {first} (기대 120), 1:00–2:00 {second} (기대 210), 입구 대체 {t.World.DirectorState.EntryFallbacks}/{t.World.DirectorState.BandSpawns}");
        Assert.InRange(first, 117, 123);
        Assert.InRange(second, 207, 213);
    }

    [Fact]
    public void Interval_change_redraws_the_pending_group_but_keeps_accumulated_spawns()
    {
        var old = Enemy("first_wave") with { SpawnGroup = [3, 3] };
        var next = Enemy("second_wave") with { SpawnGroup = [1, 1] };
        var first = Interval(0f, 2f, 1f, 10) with { Weights = [new(DefRef<EnemyDef>.To(old), 1f)] };
        var second = Interval(2f, 6f, 1f, 10) with { Weights = [new(DefRef<EnemyDef>.To(next), 1f)] };
        var defs = Defs([old, next], map => TestDefs.Stage(map) with { SpawnIntervals = [first, second] });
        var w = new TestWorldBuilder().WithDefs(defs).Build().World;
        var director = new DirectorSystem();
        w.DirectorState.Accumulator = 1.25f;
        director.Tick(w);
        Assert.Equal(old.Id, w.DirectorState.NextDef?.Id);
        w.Tick = 2 * SimWorld.TicksPerSecond;
        director.Tick(w);
        Assert.Equal(next.Id, Assert.Single(w.Enemies.Items.ToArray()).Def.Id);
        Assert.Equal(.25f + 2 * SimWorld.Dt, w.DirectorState.Accumulator, .001f);
    }

    [Fact]
    public void Cathedral_separates_charge_and_explosion_waves_and_keeps_rings_clear()
    {
        var defs = RealArtDefs.Defs;
        var stage = defs.Stages.Get("stage_cathedral");
        Assert.Equal(4, defs.Enemies.Get("ghoul").IntervalLimit);
        Assert.Equal(5, defs.Enemies.Get("burning_dead").IntervalLimit);
        foreach (var iv in stage.SpawnIntervals)
        {
            var room = stage.Rooms.Last(r => r.From.Seconds <= iv.From!.Value.Seconds);
            var ranged = iv.Weights.Count(w => w.Weight > 0 && w.Ref.Id is "skeleton_archer" or "mourning_bride");
            var rushing = iv.Weights.Count(w => w.Weight > 0 && w.Ref.Id is "ghoul" or "burning_dead");
            Assert.InRange(ranged, 0, 1);
            Assert.InRange(rushing, 0, 1);
            if (room.Number != 8) Assert.InRange(ranged + rushing, 0, 1);
        }
        foreach (var room in stage.Rooms.Where(r => r.Kind == RoomKind.Elite))
        {
            var last = stage.SpawnIntervals.Single(iv => iv.To == room.To);
            Assert.All(last.Weights, w => Assert.True(w.Ref.Id is "skeleton" or "skeleton_guard" or "zombie"));
        }
        foreach (var ring in stage.Events.Where(e => e.Params is RingParams))
        {
            var at = ring.At!.Value.Seconds;
            var iv = stage.SpawnIntervals.Single(x => x.From!.Value.Seconds <= at && at < x.To!.Value.Seconds);
            Assert.All(iv.Weights, w => Assert.True(w.Ref.Def.Strong || w.Ref.Id is "skeleton" or "skeleton_guard" or "zombie"));
        }
    }

    [Fact]
    public void Strong_groups_share_a_gap_and_each_kind_can_appear_only_once_per_room()
    {
        var a = Enemy("rare_a") with { Strong = true, SpawnGroup = [1, 1] };
        var b = Enemy("rare_b") with { Strong = true, SpawnGroup = [1, 1] };
        var iv = Interval(0f, 60f, 1f, 10) with
        {
            Weights = [new(DefRef<EnemyDef>.To(a), 1f), new(DefRef<EnemyDef>.To(b), 1f)]
        };
        var defs = Defs([a, b], map => TestDefs.Stage(map) with { SpawnIntervals = [iv] });
        var w = new TestWorldBuilder().WithDefs(defs).WithRoom(RoomPhase.Survive, 19 * 60).Build().World;
        var director = new DirectorSystem();
        director.Tick(w);
        Assert.Empty(w.Enemies.Items.ToArray());

        w.Room!.ClockTicks = 20 * 60;
        w.DirectorState.Accumulator = 3;
        director.Tick(w);
        var first = Assert.Single(w.Enemies.Items.ToArray());
        Assert.Equal(SpawnSource.Interval, first.Source);
        Assert.Equal(0, SpawnGate.Cull(w, 1));
        w.Tick += 10 * 60;
        director.Tick(w);
        Assert.Equal(1, SpawnGate.Alive(w));
        first.Removed = true;
        w.Tick += 15 * 60 - 1;
        director.Tick(w);
        Assert.Equal(0, SpawnGate.Alive(w));
        w.Tick++;
        director.Tick(w);
        var second = Assert.Single(w.Enemies.Items.ToArray(), e => e.IsAlive);
        Assert.NotEqual(first.Def.Id, second.Def.Id);
        second.Removed = true;
        w.Tick += 16 * 60;
        director.Tick(w);
        Assert.Equal(0, SpawnGate.Alive(w));
    }

    [Theory]
    [InlineData(6, 35, true)]
    [InlineData(6, 35, false, 3)]   // 부하까지 네 자리가 필요하다.
    [InlineData(6, 19, false)]
    [InlineData(6, 71, false)]
    [InlineData(7, 35, false)]
    public void Pending_captain_rechecks_the_room_and_brings_three_thralls(int number, int seconds, bool allowed, int? slots = null)
    {
        var defs = RealArtDefs.Defs;
        var room = defs.Stages.Get("stage_cathedral").Rooms[number - 1];
        var t = new TestWorldBuilder().WithDefs(defs).WithRoom(RoomPhase.Survive, seconds * 60, room).Build();
        var w = t.World;
        if (slots is { } free)
        {
            int fill = DirectorSystem.CurrentInterval(w)!.MaxAlive - free;
            for (int i = 0; i < fill; i++) Spawn(t, "skeleton", w.Hero.Pos + new Vector2(100, 0));
        }
        w.DirectorState.NextDef = defs.Enemies.Get(Captain.Id);
        w.DirectorState.NextSize = 1;
        w.DirectorState.Accumulator = 3;
        new DirectorSystem().Tick(w);
        var enemies = w.Enemies.Items.ToArray();
        Assert.True(w.DirectorState.IntervalSpawned > 0);
        Assert.True(enemies.Length <= DirectorSystem.CurrentInterval(w)!.MaxAlive);
        if (!allowed)
        {
            Assert.DoesNotContain(enemies, e => e.Def.Strong || Captain.IsThrall(e));
            return;
        }
        var captain = Assert.Single(enemies, Captain.Is);
        Assert.Equal(SpawnSource.Interval, captain.Source);
        Assert.Equal(Captain.Chains, enemies.Count(e => Captain.IsThrall(e) && e.Summoner == captain.Id));
        Assert.Empty(w.BossBars);
    }

    [Fact]
    public void Interval_limit_counts_pending_event_spawns_and_reopens_after_removal()
    {
        var rare = Enemy("limited") with { SpawnGroup = [3, 3], IntervalLimit = 2 };
        var interval = Interval(0f, 60f, 10f, 20) with
        {
            Weights = [new WeightEntry<EnemyDef>(DefRef<EnemyDef>.To(rare), 1f)]
        };
        var t = World(Defs([rare], map => TestDefs.Stage(map) with { SpawnIntervals = [interval] }));
        t.Step();
        Assert.Equal(rare.Id, t.World.DirectorState.NextDef?.Id);
        var arrival = Spawn(t, rare.Id, t.Hero.Pos + new Vector2(80, 0), source: SpawnSource.EventOther);
        t.Step(120);
        Assert.Equal(2, SpawnGate.Alive(t.World));
        Assert.Equal(1, t.World.DirectorState.IntervalSpawned);
        Assert.True(t.World.DirectorState.Accumulator <= SpawnRules.AccumulatorHold);

        arrival.Removed = true;
        t.Step(60);
        Assert.Equal(2, SpawnGate.Alive(t.World));
        Assert.Equal(2, t.World.DirectorState.IntervalSpawned);
    }

    [Fact]
    public void Full_species_does_not_block_other_interval_enemies()
    {
        var rare = Enemy("limited") with { IntervalLimit = 1 };
        var interval = Interval(0f, 60f, 15f, 10) with
        {
            Weights = [new(DefRef<EnemyDef>.To(rare), 99f), new(DefRef<EnemyDef>.To(Grunt), 1f)]
        };
        var t = World(Defs([rare, Grunt], map => TestDefs.Stage(map) with { SpawnIntervals = [interval] }));
        Spawn(t, rare.Id, t.Hero.Pos + new Vector2(80, 0));
        t.Step(120);
        Assert.Equal(10, SpawnGate.Alive(t.World));
        Assert.Single(t.World.Enemies.Items.ToArray(), e => e.Def.Id == rare.Id);
    }

    [Fact]
    public void Interval_spawning_holds_at_max_alive_and_cap()
    {
        // 구간 동시 최대 40 → 그 위로 일반 생성 없음
        var t = World(IntervalDefs([Interval(0f, 600f, 20f, 40)]));
        var peak = 0;
        for (var i = 0; i < 600; i++)
        {
            t.Step();
            peak = Math.Max(peak, SpawnGate.Alive(t.World));
        }
        Assert.Equal(40, peak);
        Assert.True(t.World.DirectorState.Accumulator <= SpawnRules.AccumulatorHold + 20f * SimWorld.Dt + 1e-3f, "가득 찬 동안 누적기가 hold 값에 묶이지 않았다");

        // 상한(caps.enemies 50)이 구간 최대(1000)보다 먼저 막는다
        var c = World(IntervalDefs([Interval(0f, 600f, 30f, 1000)], new CapsDef { Enemies = 50, EnemiesAbsolute = 60 }));
        c.Step(600);
        Assert.Equal(50, SpawnGate.Alive(c.World));
    }

    [Fact]
    public void Event_spawns_cull_far_offscreen_interval_enemies_first()
    {
        var t = World(IntervalDefs([], new CapsDef { Enemies = 10, EnemiesAbsolute = 12 }));
        var w = t.World;
        var view = w.ViewRect;
        var hero = t.Hero.Pos;
        // 화면 밖 일반 적 8(거리 다르게)·화면 안 일반 적 2
        var far = new List<Enemy>();
        for (var i = 0; i < 8; i++)
            far.Add(EnemyFactory.Create(w, Grunt, EnemyRank.Normal, [], new Vector2(view.X1 + 20f + 20f * i, hero.Y), new SpawnContext(SpawnSource.Interval, EntityId.None)));
        var near = new[]
        {
            EnemyFactory.Create(w, Grunt, EnemyRank.Normal, [], hero + new Vector2(50f, 0f), new SpawnContext(SpawnSource.Interval, EntityId.None)),
            EnemyFactory.Create(w, Grunt, EnemyRank.Normal, [], hero + new Vector2(-50f, 0f), new SpawnContext(SpawnSource.Interval, EntityId.None)),
        };
        Assert.Equal(10, SpawnGate.Alive(w));

        Assert.Equal(0, SpawnGate.Reserve(w, SpawnSource.Interval, 3));     // 일반 = 막힘
        Assert.Equal(3, SpawnGate.Reserve(w, SpawnSource.Escort, 3));    // 이벤트 = 먼 화면 밖 일반 적 3 을 지움
        Assert.All(far.Skip(5), e => Assert.Equal(KillCause.Culled, e.KillCause));
        Assert.All(far.Take(5), e => Assert.False(e.Dead));
        Assert.All(near, e => Assert.False(e.Dead));
        // 분열·소환 = 절대 상한(12)까지 — 남은 화면 밖 5 를 다 지워도 화면 안 2 는 남는다
        Assert.Equal(10, SpawnGate.Reserve(w, SpawnSource.Summon, 50));
        Assert.All(near, e => Assert.False(e.Dead));
    }

    [Fact]
    public void Diamond_corner_hero_logs_entry_fallback_ratio()
    {
        // R23: 마름모 왼쪽 꼭짓점 가까이에 주인공을 두면 시야 사각형 둘레의 생성 띠 대부분이 맵 밖 — 입구 대체 비율을 로그로 낸다
        var t = World(IntervalDefs([Interval(0f, 600f, 3f, 100_000)], Unlimited));
        var iso = t.World.Arena!.Iso;
        var n = t.World.Arena.Size;
        var corner = iso.CellCenter(2, n - 3);
        t.PlaceHero(corner);
        t.Step(MathX.SecondsToTicks(60f, SimWorld.Dt));
        var st = t.World.DirectorState;
        var ratio = st.BandSpawns == 0 ? 0f : (float)st.EntryFallbacks / st.BandSpawns;
        output.WriteLine($"R23 corner=({corner.X:0},{corner.Y:0}) band_spawns={st.BandSpawns} entry_fallbacks={st.EntryFallbacks} ratio={ratio:P0} spawned={st.IntervalSpawned}");
        Assert.True(st.BandSpawns > 0);
        Assert.InRange(st.IntervalSpawned, 177, 183);   // 대체여도 마리 수는 같다
    }

    [Fact]
    public void Ring_keeps_min_radius_300_from_every_real_entry()
    {
        // 기획 10.3 v0.8.1: 작은 방 진입점의 주인공에게 좀비 24·420 고리 → 최소 거리 ≥ 300, 생략 비율을 로그로
        var defs = Wp4Data.Defs;
        var zombie = defs.Enemies.Get("zombie");
        var t = new TestWorldBuilder().WithDefs(defs).WithModules(FakeArena.Modules(weapons: false)).Build();
        var entries = t.World.Resolved!.Entries;
        Assert.NotEmpty(entries);
        foreach (var entry in entries)
        {
            var w = new TestWorldBuilder().WithDefs(defs).WithModules(FakeArena.Modules(weapons: false)).Build();
            w.PlaceHero(entry.Inside);
            var r = DirectorSpawns.Ring(w.World, zombie, 24, 420f, 300f);
            var skipped = 1f - (float)r.Placed / r.Wanted;
            output.WriteLine($"ring entry={entry.Id} placed={r.Placed}/{r.Wanted} skipped={skipped:P0} min_distance={r.MinDistance:0}");
            Assert.True(r.Placed > 0, $"{entry.Id}: 하나도 못 놓음");
            Assert.True(r.MinDistance >= 300f - 1e-3f, $"{entry.Id}: 최소 거리 {r.MinDistance:0} < 300");
        }
    }

    [Fact]
    public void Room_mode_spawns_only_while_spawning_open_and_shows_room_banner()
    {
        var defs = IntervalDefs([Interval(0f, 600f, 3f, 100_000)], Unlimited);
        var t = new TestWorldBuilder().WithDefs(defs).WithRoom(RoomPhase.Enter).WithModules(FakeArena.Modules(weapons: false)).Build();
        var w = t.World;
        t.Step();
        Assert.Equal($"{w.Stage!.Name} · 1번 방", w.Banner.Text);

        var grace = MathX.SecondsToTicks(w.Defs.Rules.Rooms!.Grace, SimWorld.Dt);
        t.Step(grace - 2);
        Assert.Equal(0, w.DirectorState.IntervalSpawned);    // 유예(들어옴) 중 생성 없음
        t.Step(MathX.SecondsToTicks(10f, SimWorld.Dt));
        Assert.Equal(RoomPhase.Survive, w.Room!.Phase);
        Assert.True(w.DirectorState.IntervalSpawned > 0);

        // 생존 끝(방 0:00–1:00) 뒤 정리 단계에서는 생성 없음
        while (w.Room.Phase == RoomPhase.Survive) t.Step();
        var atEnd = w.DirectorState.IntervalSpawned;
        t.Step(MathX.SecondsToTicks(5f, SimWorld.Dt));
        Assert.False(w.Room.SpawningOpen);
        Assert.Equal(atEnd, w.DirectorState.IntervalSpawned);
    }

    [Fact]
    public void Event_entry_equal_to_entered_gate_is_remapped_to_opposite()
    {
        // 들어온 문 gate_se 인 방에서 at_entry gate_se 행진(toward center) → 맞은편 문(RemapEntry)에서 들어온다
        var defs = IntervalDefs([], Unlimited);
        var t = new TestWorldBuilder().WithDefs(defs).WithRoom(RoomPhase.Survive, gateIn: "gate_se").WithModules(FakeArena.Modules(weapons: false)).Build();
        var w = t.World;
        var expected = w.Room!.RemapEntry("gate_se");
        Assert.NotEqual("gate_se", expected);
        Assert.True(w.Resolved!.TryGetEntry(expected, out var entry));
        new MarchEvent(new MarchParams { Enemy = DefRef<EnemyDef>.To(Grunt), Count = 3, AtEntry = "gate_se", Toward = "center" }).Fire(w);
        var marchers = new List<Enemy>();
        foreach (var e in w.Enemies.Items) if (e.Source == SpawnSource.March) marchers.Add(e);
        Assert.Equal(3, marchers.Count);
        Assert.All(marchers, e => Assert.True(Vector2.Distance(e.EntryTarget, entry.Inside) <= 40f, $"진입점 {expected} 가 아닌 곳으로 들어옴"));
    }
}
