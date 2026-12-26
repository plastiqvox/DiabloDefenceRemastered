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

/// <summary>
/// 액트 1 중간 보스·보스·해골 대장 (기획 8.2·8.3·9.4·9.5, 설계 6.5·6.6 — 단계 2 wp4): 실제 <c>Data/enemies</c>(<see cref="Wp4Data"/> — 페이즈는 로더와 같은 풀기)를
/// 가짜 이웃 월드(<see cref="FakeArena"/> — 투사체·장판·예고는 기록만)에서 돌린다.
/// 아르켄의 연격·반격 시간·탄막·페이즈 전환, 모르덴의 맨손 공격·돌진과 배로 덮치기·분사·토하기·복부 파열과 공격 고르기를 검증한다(동작별 판정은 MordenFistTests·MordenLeapTests·MordenVomitTests).
/// 이셀라(<c>blackash</c>)의 kite 띠(220~320, 2페이즈는 바짝)·불화살 부채 5발 ±30°·연사 3발 × 5번은 화면 안에서 길이 트였을 때만(<c>clear_sight</c>, 탄 <c>pj_ash_arrow</c>, 방 전체를 보고 거리를 좁히는 규칙은 BossApproachTests, 내려찍기와 옮겨 다니는 저격은 IsellaCinderTests); 해골 대장 지휘 오라가 반경 안 해골(호위 포함)에 걸리고 보스·자신에는 안 걸림.
/// </summary>
public sealed class BossAct1Tests
{
    private static GameDefs Defs => Wp4Data.Defs;

    private static TestWorld World()
    {
        var b = new TestWorldBuilder().WithDefs(Defs).WithModules(FakeArena.Modules(weapons: false));
        return b.Build();
    }

    private static Enemy Spawn(TestWorld t, string id, Vector2 pos, SpawnSource source = SpawnSource.Boss) =>
        EnemyFactory.Create(t.World, Defs.Enemies.Get(id), EnemyRank.Normal, [], pos, new SpawnContext(source, EntityId.None));

    private static RecordingSpawner Rec(TestWorld t) => (RecordingSpawner)t.World.Spawner;

    /// <summary>보스 본체 피해 = 정의 값 × 액트 <c>scaling.boss_damage</c>(2026-11-24).</summary>
    private static int Boss(TestWorld t, int damage) => (int)MathF.Round(damage * (t.World.Stage?.Scaling?.BossDamage ?? 1f));

    private static int Summoned(TestWorld t, Enemy by) => t.World.Enemies.Items.ToArray().Count(e => e.IsAlive && e.Summoner == by.Id);

    /// <summary>이셀라를 절반 아래로 떨어뜨리고 광란의 폭발이 끝날 때까지 돌린다.</summary>
    private static void Enrage(TestWorld t, params Enemy[] archers)
    {
        foreach (var e in archers) e.Hp = MathF.Min(e.Hp, e.MaxHp * .49f);
        foreach (var e in archers)
        {
            Assert.True(BossKit.StepUntil(t, () => BossWarningArt.Current(e)?.Def.Id == "frenzy" || e.PhaseIdx > 0 && !e.Action.Active && t.World.Tick > e.InvulnUntilTick, 120));
            Assert.True(BossKit.StepUntil(t, () => !e.Action.Active, 200));
            Assert.Equal(1, e.PhaseIdx);
        }
    }

    /// <summary>발사 방향 둘 사이 가장 큰 각(도) — ±180° 경계와 무관.</summary>
    private static float Spread(List<EnemyProjectileSpawn> shots)
    {
        var max = 0f;
        foreach (var a in shots)
            foreach (var b in shots)
                max = MathF.Max(max, MathF.Acos(Math.Clamp(Vector2.Dot(Vector2.Normalize(a.Dir), Vector2.Normalize(b.Dir)), -1f, 1f)) * 180f / MathF.PI);
        return max;
    }

    [Fact]
    public void Arken_uses_only_scheduled_patterns_in_both_phases()
    {
        var k = Defs.Enemies.Get("skeleton_king");
        Assert.Equal((17500f, 82f, 30f, DefRank.Boss, false), (k.Hp, k.Speed, k.Radius!.Value, k.Rank, k.TimeScaling));
        Assert.Contains("knockback", k.Immunities);
        Assert.Contains("slow", k.Immunities);
        var p2 = Assert.Single(k.Phases);
        Assert.Equal((0.5f, 1.3f, 98f, true), (p2.HpBelow, p2.Invulnerable, p2.Speed!.Value, p2.ClearProjectiles));
        Assert.Equal(["charge", "royal_cuts", "crown", "judgment", "royal_cuts"], k.Sequence!.Steps.Select(s => s.Pattern));
        Assert.Equal(["veil", "lash", "venom", "cursed_cuts", "broken_crown", "cross_charge", "last_judgment", "eclipse"], p2.Sequence!.Steps.Select(s => s.Pattern));
        Assert.Equal(1, EnemyKit.Build(k, 0, []).Count);
        Assert.Equal("dt_boss", k.DropTable!.Id);
        Assert.Equal(100f, Defs.Enemies.Get("rotfeast").Xp);
    }

    private static Enemy StartStep(TestWorld t, int step, bool second = false, float distance = 70f)
    {
        t.Hero.Hp = t.Hero.MaxHp = 1000f;
        var king = Spawn(t, "skeleton_king", t.Hero.Pos + new Vector2(distance, 0f));
        if (second) king.Hp = king.MaxHp * .49f;
        t.Step(2);
        king.Parts[king.Kit.SequencerSlot] = new PartSlot { Counter = step };
        t.Step();
        return king;
    }

    [Fact]
    public void Arken_phase_change_interrupts_and_restarts_with_veil_once()
    {
        var t = World();
        t.World.Presentation.Enabled = true;
        var king = StartStep(t, 1);
        king.Hp = king.MaxHp * .5f;
        t.Step();
        Assert.True(king.Action.Active);
        Assert.Equal(0, king.PhaseIdx);
        king.Hp--;
        t.Step();
        Assert.False(king.Action.Active);
        Assert.Equal(1, king.PhaseIdx);
        Assert.Equal(t.World.Tick - 1 + 78, king.InvulnUntilTick);
        Assert.Equal(98f, king.PhaseSpeed);
        Assert.Single(t.World.Presentation.Cues.AsSpan().ToArray(), c => c.Kind == CueKind.BossPhase && c.Source == king.Id);
        t.World.Presentation.Clear();
        var slot = king.Parts[king.Kit.SequencerSlot];
        Assert.Equal(0, slot.Counter);
        Assert.InRange(slot.Cooldown, 1.6f, 1.65f);
        t.Step(100);
        Assert.Equal("veil", BossWarningArt.Current(king)?.Def.Id);
        Assert.DoesNotContain(t.World.Presentation.Cues.AsSpan().ToArray(), c => c.Kind == CueKind.BossPhase);
        Assert.Equal(1000f, t.Hero.Hp);
    }

    [Theory]
    [InlineData(false, false, 3)]
    [InlineData(false, true, 0)]
    [InlineData(true, false, 3)]
    [InlineData(true, true, 0)]
    public void Arken_cuts_lock_direction_and_leave_an_opening(bool second, bool behind, int expected)
    {
        var t = World();
        var king = StartStep(t, second ? 3 : 1, second);
        if (behind) t.PlaceHero(king.Pos + new Vector2(70, 0));
        var hits = new List<int>();
        for (int i = 0; i < 300 && king.Action.Active; i++)
        {
            var hp = t.Hero.Hp;
            t.Step();
            if (t.Hero.Hp < hp) hits.Add(i);
        }
        Assert.Equal(expected, hits.Count);
        if (expected == 3) Assert.True(hits[2] - hits[1] > hits[1] - hits[0] + 10);
        Assert.False(king.Action.Active);
        // 3타 뒤 1.2초는 동작 안의 후딜이고, 순서표의 대기까지 이어서 제자리에 선다.
        var pos = king.Pos;
        t.PlaceHero(pos + new Vector2(180, 0));
        Assert.Equal(second ? .6f : .5f, king.Parts[king.Kit.SequencerSlot].Cooldown);
        t.Step(second ? 34 : 28);
        Assert.Equal(pos, king.Pos);
        Assert.False(king.Action.Active);
        Assert.True(t.World.Tick >= king.InvulnUntilTick);
    }

    /// <summary>주인공이 왕의 <paramref name="dir"/> 쪽 <paramref name="distance"/>px 에 선 채로 연타가 막 시작된 상태.</summary>
    private static Enemy StartCombo(TestWorld t, Vector2 dir, float distance, bool second = false)
    {
        t.Hero.Hp = t.Hero.MaxHp = 1000f;
        var king = Spawn(t, "skeleton_king", t.Hero.Pos - dir * distance);
        if (second) king.Hp = king.MaxHp * .49f;
        t.Step(2);
        king.Parts[king.Kit.SequencerSlot] = new PartSlot { Counter = second ? 3 : 1 };
        Assert.True(BossKit.StepUntil(t, () => BossWarningArt.Current(king)?.Def.Id == (second ? "cursed_cuts" : "royal_cuts")));
        return king;
    }

    private static int Hits(TestWorld t, Enemy king, Action<int>? each = null)
    {
        int hits = 0;
        for (int i = 0; i < 300 && king.Action.Active; i++)
        {
            each?.Invoke(i);
            var hp = t.Hero.Hp;
            t.Step();
            if (t.Hero.Hp < hp) hits++;
        }
        return hits;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Arken_staff_reaches_a_standing_hero_three_times_from_every_side(bool second)
    {
        for (int i = 0; i < 16; i++)
        {
            var (sin, cos) = MathF.SinCos(i * MathF.PI / 8f);
            var dir = new Vector2(cos, sin);
            foreach (float distance in new[] { RoyalStaff.Stand(dir), RoyalStaff.Approach(dir) - 1f })
            {
                var t = World();
                var king = StartCombo(t, dir, distance, second);
                Assert.True(Hits(t, king) == 3, $"{i * 22.5f}° {distance:0}px");
            }
        }
    }

    [Fact]
    public void Arken_staff_misses_a_hero_who_backs_out_of_its_length()
    {
        for (int i = 0; i < 8; i++)
        {
            var dir = FacingMath.FromColumn(i, 8);
            var t = World();
            var king = StartCombo(t, dir, RoyalStaff.Stand(dir));
            // 세 번 내딛는 걸음까지 더해도 길게 뻗은 날이 닿지 않는 자리
            t.PlaceHero(king.Pos + dir * (Combo(king).Reach(dir) + 80f));
            Assert.Equal(0, Hits(t, king));
        }
    }

    private static RoyalCombo Combo(Enemy king) => Assert.IsType<RoyalCombo>(Assert.Single(BossWarningArt.Current(king)!.Actions));

    /// <summary>1페이즈는 지팡이보다 길게 뻗은 날이 함께 휘둘려 옆으로는 못 피하고 물러나면 안 닿는다. 2페이즈의 검기는 멀리까지 가지만 옆으로 비킬 수 있다.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Arken_blows_reach_past_the_staff_but_never_strike_twice(bool second)
    {
        for (int i = 0; i < 8; i++)
        {
            var dir = FacingMath.FromColumn(i, 8);
            float floor = new Vector2(dir.X, dir.Y * 2f).Length();
            (float, float, int)[] near = [(RoyalStaff.Stand(dir), 0f, 3), (260f / floor, 0f, 3), (180f / floor, 150f, 2), (360f / floor, 0f, 1), (430f, 0f, 1)];
            (float, float, int)[] far = [(RoyalStaff.Stand(dir), 0f, 3), (250f, 0f, 3), (430f, 0f, 3), (250f, 190f, 0)];
            foreach (var (distance, aside, expected) in second ? far : near)
            {
                var t = new TestWorldBuilder().WithDefs(Defs).WithModules(FakeArena.Modules(weapons: false))
                    .WithSystem(SimPhase.Projectiles, new ProjectilesSystem()).Build();
                t.World.Spawner = new CombatSpawner(t.World);
                var king = StartCombo(t, dir, RoyalStaff.Stand(dir), second);   // 다가오는 동안 부른 호위가 끼어들지 않게 바로 앞에서 시작한다
                int hits = 0;
                for (int n = 0; n < 420 && (king.Action.Active || t.World.Projectiles.Count > 0); n++)
                {
                    // 옆으로 비키는 주인공은 왕이 다시 겨눌 때마다 또 비켜선다.
                    var aim = king.Action.Count > 0 ? king.Action.Dir : dir;
                    var side = BladeWave.Side(BladeWave.Front(aim)) * aside;
                    t.PlaceHero(king.Pos + aim * distance + new Vector2(side.X, side.Y * .5f));
                    var hp = t.Hero.Hp;
                    t.Step();
                    if (t.Hero.Hp < hp) hits++;
                }
                Assert.True(hits == expected, $"{dir} {distance:0}px 옆 {aside:0}: {hits}번");
            }
        }
    }

    [Fact]
    public void Arken_arc_stops_at_a_wall_and_passes_a_body_quicker_than_a_roll()
    {
        for (int i = 0; i < 16; i++)
        {
            var (sin, cos) = MathF.SinCos(i * MathF.PI / 8f);
            var dir = Vector2.Normalize(new Vector2(cos, sin));
            float floor = new Vector2(dir.X, dir.Y * 2f).Length();
            foreach (float far in new[] { 150f, 220f, 290f })
            {
                int ticks = 0;
                for (int n = -6; n < 48; n++)
                    if (RoyalStaff.Slashes(Vector2.Zero, 1f, dir, n * TickSeconds, (n + 1) * TickSeconds, dir * (far / floor), 14f, 300f)) ticks++;
                Assert.InRange(ticks, 2, 6);   // 두 타를 더해도 구르기의 무적(0.17초)보다 짧다
                Assert.False(RoyalStaff.Slashes(Vector2.Zero, 1f, dir, -.05f, .01f, -dir * (far / floor), 14f, 300f));
            }
        }
        var t = World();
        var king = StartCombo(t, Vector2.UnitX, 200f);
        t.World.Nav = new WallNav(t.World.Nav, king.Pos.X + 140f);
        Assert.Equal(0, Hits(t, king, _ => t.PlaceHero(king.Pos + new Vector2(200f, 0f))));
    }

    /// <summary>실제 투사체로 연타를 끝까지 돌려 균열이 떠난 틱에 멈춘다. 벌레가 있으면 그때 이미 정해져 있다.</summary>
    private static (TestWorld T, Enemy King, Projectile Rift, Enemy[] Larvae) Rift(Vector2 dir, bool second = true, Action<TestWorld, Enemy>? before = null)
    {
        var t = new TestWorldBuilder().WithDefs(Defs).WithModules(FakeArena.Modules(weapons: false))
            .WithSystem(SimPhase.Projectiles, new ProjectilesSystem()).Build();
        t.World.Spawner = new CombatSpawner(t.World);
        t.World.Presentation.Enabled = true;
        var king = StartCombo(t, dir, 250f, second);
        t.Hero.Hp = t.Hero.MaxHp = 100000f;
        before?.Invoke(t, king);
        Projectile? rift = null;
        Assert.True(BossKit.StepUntil(t, () => (rift = t.World.Projectiles.Items.ToArray().FirstOrDefault(p => p.Def.Wave is { Ground: true })) is not null, 400));
        return (t, king, rift!, Larvae(t, king));
    }

    /// <summary>실제 투사체가 나는 월드에서 연타를 이어서 시킨다. 마무리는 균열과 파장이 번갈아 나온다.</summary>
    private static (TestWorld T, Enemy King) Duel(Vector2 dir, float distance, bool second = false)
    {
        var t = new TestWorldBuilder().WithDefs(Defs).WithModules(FakeArena.Modules(weapons: false))
            .WithSystem(SimPhase.Projectiles, new ProjectilesSystem()).Build();
        t.World.Spawner = new CombatSpawner(t.World);
        var king = StartCombo(t, dir, distance, second);
        t.Hero.Hp = t.Hero.MaxHp = 100000f;
        return (t, king);
    }

    // 이번 연타를 끝까지 돌린다. 달라붙은 균열이나 파장이 사라질 때까지 보고, 3타의 투사체와 그때까지 맞은 횟수를 돌려준다.
    private static (string Finisher, int Hits, int Tell) Finish(TestWorld t, Enemy king, Action? each = null)
    {
        string finisher = "";
        int hits = 0, tell = 0;
        for (int n = 0; n < 420 && (king.Action.Active || t.World.Projectiles.Count > 0); n++)
        {
            each?.Invoke();
            var hp = t.Hero.Hp;
            t.Step();
            if (t.Hero.Hp < hp) hits++;
            if (t.World.Projectiles.Items.ToArray().FirstOrDefault(p => p.Def.Wave is { Ground: true }) is { } last) finisher = last.Def.Id;
            else if (RoyalCombo.Rings(king.Action) && finisher == "") tell++;
        }
        return (finisher, hits, tell);
    }

    private static void Again(TestWorld t, Enemy king, bool second)
    {
        king.Parts[king.Kit.SequencerSlot] = new PartSlot { Counter = second ? 3 : 1 };
        Assert.True(BossKit.StepUntil(t, () => BossWarningArt.Current(king)?.Def.Id == (second ? "cursed_cuts" : "royal_cuts")));
    }

    [Fact]
    public void Arken_finisher_alternates_and_the_ring_is_told_while_he_raises_the_staff()
    {
        var (t, king) = Duel(Vector2.UnitX, 200f);
        foreach (bool second in new[] { false, true })
        {
            if (second)
            {
                king.Hp = king.MaxHp * .49f;
                Assert.True(BossKit.StepUntil(t, () => king.PhaseIdx == 1 && !king.Action.Active, 400));
                Again(t, king, true);
            }
            // 페이즈마다 균열이 먼저다. 파장은 0.6초 넘게 미리 드러나고, 균열에는 그 전조가 없다.
            foreach (var expected in new[] { "pj_royal_rift", "pj_royal_ring", "pj_royal_rift", "pj_royal_ring" })
            {
                var (finisher, _, tell) = Finish(t, king);
                Assert.Equal(expected, finisher);
                if (expected == "pj_royal_ring") Assert.InRange(tell, 37, 42);
                else Assert.Equal(0, tell);
                foreach (var larva in Larvae(t, king)) larva.Dead = true;
                Again(t, king, second);
            }
        }
    }

    [Fact]
    public void Arken_ring_hits_all_around_him_but_not_far_ahead_like_the_crack()
    {
        for (int i = 0; i < 8; i++)
        {
            var dir = FacingMath.FromColumn(i, 8);
            // 바닥에서 잰 거리. 코앞에서는 세 타를 한 번씩, 바로 등 뒤에서는 파장만, 멀찍이 물러나면 균열만 맞는다.
            float floor = new Vector2(dir.X, dir.Y * 2f).Length();
            // 파장은 왕의 발밑까지 돌아온다. 왕의 바로 뒤에는 닿고 더 물러서면 안 닿는다.
            float back = Defs.Projectiles.Get("pj_royal_ring").Range!.Value - BladeWave.Floor(RoyalStaff.Impact(Vector2.Zero, 1f, dir)).Length();
            Assert.InRange(back, 20f, 140f);
            foreach (var (turn, distance, crack, ring) in new[] { (1f, RoyalStaff.Stand(dir), 3, 3), (1f, 400f / floor, 1, 0), (-1f, (back - 10f) / floor, 0, 1), (-1f, (back + 50f) / floor, 0, 0) })
            {
                var (t, king) = Duel(dir, RoyalStaff.Stand(dir));
                Vector2 aim = dir;
                void Stay()
                {
                    if (king.Action.Active && king.Action.Count > 0) aim = king.Action.Dir;
                    t.PlaceHero(king.Pos + aim * (distance * turn));
                }
                Assert.Equal(("pj_royal_rift", crack), Finish(t, king, Stay) is var a ? (a.Finisher, a.Hits) : default);
                t.PlaceHero(king.Pos + dir * RoyalStaff.Stand(dir));
                Again(t, king, false);
                aim = dir;
                Assert.Equal(("pj_royal_ring", ring), Finish(t, king, Stay) is var b ? (b.Finisher, b.Hits) : default);
            }
        }
    }

    private static Enemy[] Larvae(TestWorld t, Enemy king) =>
        [.. t.World.Enemies.Items.ToArray().Where(e => e.IsAlive && e.Summoner == king.Id && e.Def.Id == "rot_larva")];

    [Fact]
    public void Arken_larvae_crawl_out_of_the_crack_after_it_has_passed()
    {
        for (int i = 0; i < 8; i++)
        {
            var (t, king, rift, larvae) = Rift(FacingMath.FromColumn(i, 8));
            Assert.Equal(4, larvae.Length);
            var speed = BladeWave.Floor(rift.Vel).Length();
            var plan = larvae.Select(e => (Larva: e, e.Crawl, Wake: e.WakeTick, e.Pos)).ToArray();
            foreach (var (e, crawl, wake, pos) in plan)
            {
                // 그려진 금 위에서, 머리가 지나간 뒤, 금이 닫히기 전에 나온다
                var hole = pos - new Vector2(crawl.Dir.X, crawl.Dir.Y * .5f) * CrawlClock.Reach;
                var (off, along) = Enumerable.Range(0, 1400).Select(a => (Vector2.Distance(BladeWave.Fissure(rift, a), hole), a)).Min();
                Assert.InRange(off, 0f, .8f);
                float passed = (crawl.StartTick - rift.SpawnTick) / 60f - along / speed;
                Assert.InRange(passed, .3f, .8f);
                Assert.InRange((wake - rift.SpawnTick) / 60f - along / speed, .3f, 1.75f);
                Assert.Equal(1f, crawl.Dir.Length(), 3);
                Assert.True(MathF.Abs(Vector2.Dot(crawl.Dir, BladeWave.Front(rift.Vel))) < .6f, "금을 따라가지 않고 옆으로 나온다");
            }
            Assert.True(plan.Select(p => p.Crawl.StartTick).Distinct().Count() > 1);

            var heard = new HashSet<(int, EntityId)>();
            t.PlaceHero(king.Pos - Vector2.UnitY * 400f);
            while (t.World.Tick <= plan.Max(p => p.Wake) + 1)
            {
                t.Step();
                foreach (var cue in t.World.Presentation.Cues.AsSpan())
                    if (cue.Kind == CueKind.LarvaSpawn) heard.Add((cue.Tick, cue.Source));
                var ran = t.World.Tick - 1;
                foreach (var (e, crawl, wake, pos) in plan)
                {
                    Assert.Equal(ran >= crawl.StartTick, e.IsTargetable);   // 땅속에서는 맞지 않고, 머리가 나오면 맞는다
                    Assert.Equal(ran < wake, e.Crawling);
                    if (ran < wake) Assert.Equal(pos, e.Pos);
                }
            }
            Assert.Equal(plan.Select(p => (p.Crawl.StartTick, p.Larva.Id)).ToHashSet(), heard);
            Assert.All(larvae, e => Assert.Equal(e.Def.KnockbackResist, e.KnockbackResist));
        }
    }

    [Fact]
    public void Arken_first_phase_crack_is_empty() => Assert.Empty(Rift(Vector2.UnitX, second: false).Larvae);

    [Fact]
    public void Arken_larvae_stay_under_their_cap_and_leave_room_for_his_guards()
    {
        var (t, king, _, larvae) = Rift(Vector2.UnitX, before: (t, king) =>
        {
            for (int i = 0; i < 5; i++)
            {
                var old = Spawn(t, "rot_larva", king.Pos + new Vector2(-60f - 30f * i, -160f), SpawnSource.Summon);
                old.Summoner = king.Id;
                old.StunTime = 100f;
            }
        });
        Assert.Equal(6, larvae.Length);
        Assert.Single(larvae, e => e.Crawling);
        var call = Assert.IsType<Summon>(king.Def.Phases[0].Patterns.Single(p => p.Id == "cross_charge").Actions[0].Instance);
        var state = new ActionState();
        call.Begin(new EnemyCtx(t.World, king), ref state);
        Assert.Equal(11, Summoned(t, king));
        var born = larvae.Single(e => e.Crawling);
        var ordinary = Spawn(t, "rot_larva", king.Pos + new Vector2(-200f, 160f), SpawnSource.Summon);
        Assert.Equal(ordinary.DamageMul * .64f, born.DamageMul, 4);
    }

    [Fact]
    public void Arken_larvae_never_crawl_out_beyond_a_wall()
    {
        float wall = 0f;
        var (_, king, rift, larvae) = Rift(Vector2.UnitX, before: (t, king) =>
        {
            wall = king.Pos.X + 300f;
            t.PlaceHero(king.Pos + new Vector2(240f, 0f));
            t.World.Nav = new WallNav(t.World.Nav, wall);
        });
        Assert.NotEmpty(larvae);
        Assert.All(larvae, e => Assert.InRange(e.Pos.X, king.Pos.X, wall));
        Assert.True(BladeWave.Reach(rift.WaveLanes!, 0f) < 300f);
    }

    [Fact]
    public void Arken_larva_stunned_halfway_out_stays_stuck_and_buried_ones_fall_with_him()
    {
        var (t, king, _, larvae) = Rift(Vector2.UnitX);
        var first = larvae.MinBy(e => e.Crawl.StartTick)!;
        while (t.World.Tick <= first.Crawl.StartTick + 10) t.Step();
        var (start, wake) = (first.Crawl.StartTick, first.WakeTick);
        first.StunTime = 30.5f * TickSeconds;
        t.Step(40);
        Assert.Equal((start + 30, wake + 30), (first.Crawl.StartTick, first.WakeTick));

        (t, king, _, larvae) = Rift(Vector2.UnitX);
        Assert.All(larvae, e => Assert.False(e.IsTargetable));
        king.Dead = true;
        king.KillCause = KillCause.Damage;
        t.Step(2);
        Assert.Empty(Larvae(t, king));
    }

    [Fact]
    public void Arken_staff_sounds_just_before_each_blow_lands()
    {
        var t = World();
        t.World.Presentation.Enabled = true;
        var king = StartStep(t, 1);
        var swings = new List<int>();
        var hits = new List<int>();
        int winds = 0;
        for (int i = 0; i < 300 && king.Action.Active; i++)
        {
            foreach (var cue in t.World.Presentation.Cues.AsSpan())
            {
                if (cue.Source != king.Id) continue;
                if (cue.Kind == CueKind.EnemyAttack) swings.Add(i);
                if (cue.Kind == CueKind.EnemyWindup) winds++;
            }
            t.World.Presentation.Clear();
            var hp = t.Hero.Hp;
            t.Step();
            if (t.Hero.Hp < hp) hits.Add(i);
        }
        Assert.Equal(1, winds);
        Assert.Equal(3, swings.Count);
        Assert.Equal(3, hits.Count);
        Assert.All(swings.Zip(hits), s => Assert.InRange(s.Second - s.First, 1, 9));
    }

    [Fact]
    public void Arken_staff_breaks_the_floor_once_where_its_orb_lands()
    {
        for (int i = 0; i < 8; i++)
        {
            var dir = FacingMath.FromColumn(i, 8);
            var t = World();
            t.World.Presentation.Enabled = true;
            var king = StartCombo(t, dir, RoyalStaff.Stand(dir));
            var slams = new List<FxEvent>();
            for (int n = 0; n < 300 && king.Action.Active; n++)
            {
                t.World.Presentation.Clear();
                t.Step();
                foreach (ref readonly var fx in t.World.Presentation.Effects.AsSpan())
                {
                    if (fx.Def.Id != "fx_staff_slam") continue;
                    slams.Add(fx);
                    Assert.Equal(RoyalStaff.Impact(king.Pos, king.Def.Scale, king.Action.Dir), fx.Pos);
                    // 금이 뻗고 돌이 튀는 쪽
                    Assert.Equal(king.Action.Dir, fx.Dir);
                }
            }
            Assert.Single(slams);
        }
    }

    [Theory]
    [InlineData(false, 2, 12, 2, 15f)]
    [InlineData(true, 4, 16, 3, 11.25f)]
    [InlineData(true, 7, 3, 12, -17f)]
    public void Arken_barrage_rotates_each_wave(bool second, int step, int count, int waves, float turn)
    {
        var t = World();
        var king = StartStep(t, step, second, 240f);
        var shots = Rec(t).Projectiles;
        for (int i = 0; i < 300 && king.Action.Active; i++) t.Step();
        Assert.Equal(count * waves, shots.Count);
        for (var i = count; i < shots.Count; i += count)
        {
            var a = shots[i - count].Dir;
            var b = shots[i].Dir;
            var angle = MathF.Atan2(a.X * b.Y - a.Y * b.X, Vector2.Dot(a, b)) * 180f / MathF.PI;
            Assert.InRange(angle, turn - .01f, turn + .01f);
        }
    }

    [Theory]
    [InlineData(-120, 0, true)]
    [InlineData(-215, 215, true)]
    [InlineData(-215, -215, true)]
    [InlineData(40, 80, false)]
    [InlineData(-355, 0, false)]
    public void Tendril_sweeps_the_warned_front_only_once(float x, float y, bool hit)
    {
        var t = World();
        t.World.Presentation.Enabled = true;
        var king = StartStep(t, 1, second: true, distance: 120f);
        var marks = new List<BossMark>();
        BossWarningArt.Collect(t.World, king, marks);
        Assert.All(marks, m => Assert.Equal(BossMarkKind.Wall, m.Kind));
        Assert.Equal(320f + 14f + t.Hero.Radius, king.Pos.X - marks.Min(m => m.To.X), 2);
        Assert.True(marks[0].To.Y > king.Pos.Y && marks[^1].To.Y < king.Pos.Y);
        var initial = t.Hero.Pos;
        t.Step(45);
        t.PlaceHero(king.Pos + new Vector2(x, y));
        t.Step(9);
        Assert.Equal(1000f, t.Hero.Hp);
        t.Step(28);
        Assert.Equal(1000f - (hit ? Boss(t, 26) : 0), t.Hero.Hp);
        var cues = t.World.Presentation.Cues.AsSpan().ToArray();
        var sweep = Assert.Single(cues, c => c.Kind == CueKind.TendrilSweep);
        var snap = Assert.Single(cues, c => c.Kind == CueKind.TendrilSnap);
        Assert.True(sweep.Pos.Y > king.Pos.Y && snap.Pos.Y < king.Pos.Y);
        Assert.InRange(snap.Tick - sweep.Tick, 15, 16);
        var hp = t.Hero.Hp;
        t.PlaceHero(initial);
        t.Step(65);
        Assert.Equal(hp, t.Hero.Hp);
        Assert.False(king.Action.Active);
    }

    [Fact]
    public void Tendril_does_not_hit_before_it_arrives_or_after_it_passes()
    {
        var t = World();
        var king = StartStep(t, 1, second: true, distance: 120f);
        t.PlaceHero(king.Pos + new Vector2(-100, -200));
        t.Step(68);
        Assert.Equal(1, king.Action.Stage);
        Assert.Equal(1000f, t.Hero.Hp);
        t.PlaceHero(king.Pos + new Vector2(-100, 200));
        t.Step(45);
        Assert.Equal(1000f, t.Hero.Hp);
    }

    [Fact]
    public void Tendril_cannot_damage_through_a_wall()
    {
        var t = World();
        StartStep(t, 1, second: true, distance: 120f);
        t.World.Nav = new Combat.WallNav(t.World.Nav, t.Hero.Pos.X + 60);
        t.Step(105);
        Assert.Equal(1000f, t.Hero.Hp);
    }

    [Fact]
    public void Eclipse_warns_each_following_wave_in_the_direction_it_fires()
    {
        var t = World();
        var king = StartStep(t, 7, second: true, distance: 180f);
        var shots = Rec(t).Projectiles;
        var marks = new List<BossMark>();
        for (int wave = 0; wave < 12; wave++)
        {
            marks.Clear();
            BossWarningArt.Collect(t.World, king, marks);
            Assert.Equal(3, marks.Count);
            for (int j = 0; j < 90 && shots.Count == wave * 3; j++) t.Step();
            Assert.Equal((wave + 1) * 3, shots.Count);
            for (int j = 0; j < 3; j++)
                Assert.True(Vector2.Dot(shots[wave * 3 + j].Dir, Vector2.Normalize(marks[j].To - marks[j].From)) > .999f);
            t.PlaceHero(king.Pos + new Vector2(0, -180));
        }
        marks.Clear();
        BossWarningArt.Collect(t.World, king, marks);
        Assert.Empty(marks);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Venom_locks_both_direction_and_distance_a_quarter_second_before_release(bool broken)
    {
        var t = World();
        var king = StartStep(t, 2, second: true, distance: 180f);
        if (broken) king.SeverTick = t.World.Tick;
        t.Step(36);
        t.PlaceHero(king.Pos + new Vector2(0, 135));
        t.Step(13);
        var marks = new List<BossMark>();
        BossWarningArt.Collect(t.World, king, marks);
        Assert.Equal(broken ? 3 : 6, marks.Count);
        t.PlaceHero(king.Pos + new Vector2(210, 0));
        t.Step(18);
        var shots = Rec(t).Projectiles;
        Assert.Equal(marks.Count, shots.Count);
        for (int i = 0; i < shots.Count; i++)
        {
            Assert.True(Vector2.Dot(shots[i].Dir, Vector2.Normalize(marks[i].To - marks[i].From)) > .999f);
            Assert.True(MathF.Abs(shots[i].Dir.X) > .6f);
        }
        Assert.Equal(135f * .82f, shots[0].Range, 2);
    }

    [Fact]
    public void Venom_splits_around_a_clear_lane_and_matches_warning()
    {
        var t = World();
        var king = StartStep(t, 2, second: true, distance: 180f);
        var marks = new List<BossMark>();
        BossWarningArt.Collect(t.World, king, marks);
        Assert.Equal(6, marks.Count);
        Assert.All(marks, m => Assert.Equal(WarningMagic.Bile, m.Magic));
        t.Step(60);
        var shots = Rec(t).Projectiles;
        Assert.Empty(shots);
        t.Step(6);
        Assert.Equal(6, shots.Count);
        Assert.Equal(3, shots.Count(s => s.Dir.Y > 0));
        for (int i = 0; i < shots.Count; i++)
        {
            Assert.Equal("pj_rot_glob", shots[i].Def.Id);
            Assert.True(MathF.Abs(shots[i].Dir.Y) > .6f);
            Assert.True(Vector2.Dot(shots[i].Dir, Vector2.Normalize(marks[i].To - marks[i].From)) > .999f);
        }
    }

    /// <summary>걸어서 못 닿는 상대에게 몸을 던졌는데도 다시 멀어져, 낙인을 찍기 시작한 순간까지 돌린다. 주인공은 다치지 않는다.</summary>
    private static Enemy StartMark(TestWorld t, int step, bool second = false)
    {
        var king = StartStep(t, step, second, distance: 400f);
        Assert.True(BossKit.StepUntil(t, () => BossWarningArt.Current(king)?.Def.Id == "lunge", 60));
        Assert.True(BossKit.StepUntil(t, () => king.Action.Stage == 1, 60));
        t.PlaceHero(king.Pos + new Vector2(0f, 240f));
        Assert.True(BossKit.StepUntil(t, () => !king.Action.Active, 90));
        t.PlaceHero(king.Pos - new Vector2(400f, 0f));
        Assert.True(BossKit.StepUntil(t, () => king.Action.Active, 30));
        Assert.Equal(1000f, t.Hero.Hp);
        Assert.Equal(second ? "sentence_2" : "sentence", BossWarningArt.Current(king)?.Def.Id);
        return king;
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Arken_punishes_kiting_with_fixed_blasts_then_resumes_sequence(bool second, bool dodge)
    {
        var t = new TestWorldBuilder().WithDefs(Defs).WithModules(FakeArena.Modules(weapons: false))
            .WithSystem(SimPhase.Hazards, new HazardsSystem()).Build();
        t.World.Spawner = new CombatSpawner(t.World);
        var king = StartMark(t, second ? 3 : 1, second);
        var pos = t.Hero.Pos;
        t.World.Presentation.Enabled = true;
        t.Step(20);
        var damage = Boss(t, second ? 19 : 17);
        var marks = t.World.Telegraphs.Items.ToArray();
        Assert.Equal(second ? 3 : 1, marks.Length);
        Assert.Single(marks, m => m.Pos == pos);
        Assert.All(marks, m =>
        {
            Assert.Equal(damage, m.Blast.Damage);
            Assert.Equal(m.Size, m.Blast.Radius);
            Assert.Equal(second ? .82f : .9f, m.Duration);
        });
        Assert.Equal(1000f, t.Hero.Hp);
        var expected = marks.Select(m => (m.Pos, m.Size,
            Tick: m.SpawnTick + (int)MathF.Ceiling(m.Duration * Core.Sim.World.TicksPerSecond))).ToArray();
        if (dodge) t.PlaceHero(pos + new Vector2(0f, 210f));
        t.Step(76);
        var impacts = t.World.Presentation.Effects.AsSpan().ToArray().Where(e => e.Def.Id == "fx_royal_sentence").ToArray();
        Assert.Equal(expected.Length, impacts.Length);
        foreach (var mark in expected)
            Assert.Single(impacts, e => e.Pos == mark.Pos && e.Radius == mark.Size && e.Tick == mark.Tick);
        Assert.Equal(1000f - (dodge ? 0 : damage), t.Hero.Hp);
        Assert.Equal(second ? "broken_crown" : "crown", BossWarningArt.Current(king)?.Def.Id);
    }

    [Fact]
    public void Arken_replaces_only_his_guards_then_replenishes_each_kind()
    {
        var t = World();
        var king = StartStep(t, 0, distance: 280f);
        Enemy[] Guards() => t.World.Enemies.Items.ToArray().Where(e => e.IsAlive && e.Summoner == king.Id).ToArray();
        t.Step(42);
        Assert.Equal(3, Summoned(t, king));
        Assert.All(Guards(), e => Assert.Equal("skeleton", e.Def.Id));
        var oldGuards = Guards().Select(e => e.Id).ToHashSet();
        var other = Spawn(t, "skeleton", t.Hero.Pos + new Vector2(-260, 0));
        king.Hp = king.MaxHp * .49f;
        t.Step();
        Assert.Empty(Guards());
        Assert.True(other.IsAlive);
        var dismissed = t.World.Events.Current.EnemyKilled.AsSpan().ToArray();
        Assert.Equal(3, dismissed.Count(k => oldGuards.Contains(k.Id) && k.Cause == KillCause.Collapse));
        t.Step(107);
        AssertRetinue();
        var ordinary = Spawn(t, "gravedigger", t.Hero.Pos + new Vector2(-270, 20), SpawnSource.Summon);
        Assert.All(Guards(), e => Assert.Equal(ordinary.DamageMul * .64f, e.DamageMul, 4));
        var survivors = Guards();
        survivors.First(e => e.Def.Id == "gravedigger").Dead = true;
        survivors.First(e => e.Def.Id == "mourning_bride").Dead = true;
        t.Step();
        var slain = t.World.Events.Current.EnemyKilled.AsSpan().ToArray();
        Assert.Equal(2, slain.Count(k => k.IsSummoned && k.Cause == KillCause.Damage));
        var kept = Guards().Select(e => e.Id).ToArray();
        var call = Assert.IsType<Summon>(king.Def.Phases[0].Patterns.Single(p => p.Id == "cross_charge").Actions[0].Instance);
        var state = new ActionState();
        call.Begin(new EnemyCtx(t.World, king), ref state);
        AssertRetinue();
        call.Begin(new EnemyCtx(t.World, king), ref state);
        AssertRetinue();
        Assert.All(kept, id => Assert.Contains(Guards(), e => e.Id == id));

        void AssertRetinue()
        {
            var guards = Guards();
            Assert.Equal(5, guards.Length);
            Assert.Equal(3, guards.Count(e => e.Def.Id == "gravedigger"));
            Assert.Equal(2, guards.Count(e => e.Def.Id == "mourning_bride"));
        }
    }

    [Theory]
    [InlineData(false, 148f, 0f, true)]
    [InlineData(false, 148f, 1f, false)]
    [InlineData(true, 240f, 0f, true)]
    [InlineData(true, 240f, 1f, false)]
    public void Arken_slam_hits_only_inside_the_warning(bool second, float radius, float extra, bool hit)
    {
        var t = World();
        t.World.Presentation.Enabled = true;
        var king = StartStep(t, second ? 6 : 3, second);
        Assert.Single(t.World.Presentation.Cues.AsSpan().ToArray(), c => c.Kind == CueKind.JudgmentDraw && c.Source == king.Id);
        var marks = new List<BossMark>();
        BossWarningArt.Collect(t.World, king, marks);
        var mark = Assert.Single(marks);
        Assert.Equal((BossMarkKind.Blast, radius + t.Hero.Radius), (mark.Kind, mark.Size));
        t.PlaceHero(king.Pos - Vector2.UnitX * (mark.Size + extra));
        t.Step(59);
        Assert.Equal(1000f, t.Hero.Hp);
        Assert.DoesNotContain(t.World.Presentation.Effects.AsSpan().ToArray(), e => e.Def.Id == "fx_royal_judgment");
        t.Step(10);
        Assert.Equal(hit, t.Hero.Hp < 1000f);
        var impact = Assert.Single(t.World.Presentation.Effects.AsSpan().ToArray(), e => e.Def.Id == "fx_royal_judgment");
        Assert.Equal(mark.From, impact.Pos);
        Assert.Equal(mark.Size, impact.Radius + t.Hero.Radius);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Direct_hits_on_the_exposed_tendril_weaken_lash_and_remove_one_poison_fan(int step)
    {
        var t = World();
        t.World.Presentation.Enabled = true;
        var king = StartStep(t, step, second: true, distance: 120f);
        // StartStep은 전환 대기 1.65초를 건너뛰므로 전환 무적도 끝낸다.
        king.InvulnUntilTick = t.World.Tick;
        Assert.True(king.TendrilExposed);
        Assert.Single(t.World.Presentation.Cues.AsSpan().ToArray(), x => x.Kind == CueKind.ArkenEye);
        var resolve = new DamageResolveSystem();
        var damage = (int)(king.MaxHp * .05f);
        t.World.Damage.ToEnemy(king.Id, damage, 0, 0, -1, Vector2.UnitX, flags: DamageFlags.FromHazard);
        resolve.Tick(t.World);
        Assert.Equal(0, king.TendrilDamage);
        t.World.Damage.ToEnemy(king.Id, damage, 0, 0, -1, Vector2.UnitX);
        resolve.Tick(t.World);
        Assert.True(king.TendrilBroken);
        Assert.Equal(king.Pos, king.SeverPos);
        Assert.Equal(king.Facing, king.SeverFacing);
        Assert.Equal(WeakPoint.Tendril, t.World.Presentation.DamageNumbers.AsSpan()[^1].WeakPoint);
        Assert.Equal(CueKind.TendrilSever, t.World.Presentation.Cues.AsSpan()[^1].Kind);
        t.World.Damage.ToEnemy(king.Id, 10, 0, 0, -1, Vector2.UnitX);
        resolve.Tick(t.World);
        Assert.Equal(WeakPoint.None, t.World.Presentation.DamageNumbers.AsSpan()[^1].WeakPoint);
        Assert.False(king.TendrilExposed);
        var marks = new List<BossMark>();
        BossWarningArt.Collect(t.World, king, marks);
        if (step == 1) Assert.Contains(marks, m => m.Kind == BossMarkKind.Wall);
        else Assert.Equal(3, marks.Count);
        t.Step(72);
        if (step == 1) Assert.Equal(1000f - MathF.Round(26 * .6f * king.DamageMul), t.Hero.Hp);
        else
        {
            var shots = Rec(t).Projectiles;
            Assert.Equal(3, shots.Count);
            for (int i = 0; i < shots.Count; i++)
                Assert.True(Vector2.Dot(shots[i].Dir, Vector2.Normalize(marks[i].To - marks[i].From)) > .999f);
        }
    }

    [Fact]
    public void Rupture_has_six_warned_shots_and_leaves_no_weak_point()
    {
        var t = World();
        var e = Spawn(t, "rotfeast", t.Hero.Pos + Vector2.UnitX * 150, SpawnSource.Miniboss);
        e.Hp = e.MaxHp * .45f;
        t.Step(5);
        var marks = new List<BossMark>();
        BossWarningArt.Collect(t.World, e, marks);
        Assert.Equal(6, marks.Count);
        Assert.Equal(-1, e.RuptureTick);
        t.Step(55);
        Assert.Empty(Rec(t).Projectiles);
        t.Step(12);
        Assert.True(e.RuptureTick > 0);
        t.World.Presentation.Enabled = true;
        Assert.Equal(6, Rec(t).Projectiles.Count);
        var resolve = new DamageResolveSystem();
        float Hit(Vector2 direction, DamageFlags flags = DamageFlags.None)
        {
            float hp = e.Hp;
            t.World.Damage.ToEnemy(e.Id, 100, 0, 0, -1, direction, flags: flags);
            resolve.Tick(t.World);
            return hp - e.Hp;
        }
        float normal = Hit(e.Facing);
        Assert.Equal(WeakPoint.None, t.World.Presentation.DamageNumbers.AsSpan()[^1].WeakPoint);
        // 2026-12-23 사용자 "약점 빼자": 배를 정면에서 맞혀도 다른 곳과 같다
        Assert.Equal(normal, Hit(-e.Facing));
        Assert.Equal(WeakPoint.None, t.World.Presentation.DamageNumbers.AsSpan()[^1].WeakPoint);
        Assert.Equal(CueKind.EnemyHit, t.World.Presentation.Cues.AsSpan()[^1].Kind);
    }

    [Fact]
    public void Miniboss_death_collapses_its_own_summons_even_in_earlier_slots()
    {
        var t = World();
        var p = t.Hero.Pos;
        var first = Spawn(t, "zombie", p);
        var rot = Spawn(t, "rotfeast", p, SpawnSource.Miniboss);
        var last = Spawn(t, "rot_larva", p);
        var other = Spawn(t, "zombie", p);
        first.Summoner = last.Summoner = rot.Id;
        rot.Dead = true;
        rot.KillCause = KillCause.Damage;
        new DeathHooksSystem().Tick(t.World);
        Assert.True(first.Removed && last.Removed);
        Assert.Equal(KillCause.Collapse, first.KillCause);
        Assert.Equal(KillCause.Collapse, last.KillCause);
        Assert.True(other.IsAlive);
        Assert.Equal(18, t.World.SlowMoAppTicks);
        Assert.Equal(.42f, t.World.SlowMoScale);
    }

    [Fact]
    public void Weak_numbers_merge_only_with_the_same_weak_point()
    {
        var pool = new DamageNumberPool();
        var hit = new DamageNumber(5, EntityId.Hero, Vector2.Zero, 10, false, false);
        pool.Add(hit);
        pool.Add(hit with { WeakPoint = WeakPoint.Tendril });
        pool.Add(hit with { WeakPoint = WeakPoint.Tendril });
        var active = pool.Items.ToArray().Where(n => n.Active).ToArray();
        Assert.Equal(2, active.Length);
        Assert.Equal(20, active.Single(n => n.WeakPoint == WeakPoint.Tendril).Value);
    }

    [Fact]
    public void Rotfeast_raises_six_zombies_and_eight_eggs_once_at_half_hp()
    {
        var t = World();
        t.Hero.Hp = t.Hero.MaxHp = 100000;
        var rot = Spawn(t, "rotfeast", t.Hero.Pos + new Vector2(220f, 0f), SpawnSource.Miniboss);   // 시야(빛 반경 300 — 2026-11-29, 경계 흐림 40) 안: 안 보이는 적은 패턴을 쓰지 않는다
        t.Step(2);
        Assert.Equal(0, Summoned(t, rot));
        t.World.Presentation.Enabled = true;
        rot.Hp = rot.MaxHp * 0.49f;
        for (var i = 0; i < 180 && Summoned(t, rot) == 0; i++) t.Step();
        var brood = t.World.Enemies.Items.ToArray().Where(e => e.Summoner == rot.Id).ToArray();
        Assert.Equal(6, brood.Count(e => e.Def.Id == "zombie"));
        var larvae = brood.Where(e => e.Def.Id == "rot_larva").ToArray();
        Assert.Single(t.World.Presentation.Cues.AsSpan().ToArray(), x => x.Kind == CueKind.LarvaSpawn);
        Assert.Equal(8, larvae.Length);
        Assert.All(larvae, e => Assert.True(e.InEgg));
        var set = larvae[0].Def.Sprites.Def;
        Assert.Equal("set_rot_larva", set.Id);
        Assert.Equal(8, set.Clips.Attack!.EventFrame);
        Assert.Equal(12, set.Clips.Attack.Sprite.Def.Frames);
        Assert.Equal(0.05f, set.Clips.Attack.FrameTime ?? set.FrameTime);
        Assert.Equal(larvae[0].Def.Speed, set.BaseSpeed);
        Assert.Equal("rot_larva_walk", set.Clips.Walk!.Sprite.Id);
        Assert.Equal(1, rot.PhaseIdx);
        // 배는 한 번만 터진다. 그 뒤로 알은 토해서 채우지만 좀비는 더 나오지 않는다.
        rot.Hp = rot.MaxHp * 0.2f;
        t.Step(20 * 60);
        Assert.All(t.World.Enemies.Items.ToArray().Where(e => e.Summoner == rot.Id && e.Def.Id == "zombie"), e => Assert.Contains(e, brood));
    }

    [Fact]
    public void Arken_phase_change_cancels_only_his_pending_blast()
    {
        var t = new TestWorldBuilder().WithDefs(Defs).WithModules(FakeArena.Modules(weapons: false))
            .WithSystem(SimPhase.Hazards, new HazardsSystem()).Build();
        t.World.Spawner = new CombatSpawner(t.World);
        var king = StartMark(t, 1);
        t.Step(20);
        var mark = Assert.Single(t.World.Telegraphs.Items.ToArray());
        Assert.True(mark.Blast.Damage > 0);
        var other = t.World.Telegraphs.Add();
        other.Faction = Faction.Enemy;
        other.TimeLeft = other.Duration = 2f;
        other.Owner = EntityId.None;
        king.Hp = king.MaxHp * .49f;
        t.Step(65);
        Assert.Equal(1000f, t.Hero.Hp);
        Assert.Same(other, Assert.Single(t.World.Telegraphs.Items.ToArray()));
    }

    [Theory]
    [InlineData(70f, 3, 2)]
    [InlineData(280f, 2, 3)]
    public void Arken_orders_crown_and_judgment_by_range_without_losing_either(float range, int first, int second)
    {
        var t = World();
        var king = StartStep(t, 1, distance: range);
        ref var slot = ref king.Parts[king.Kit.SequencerSlot];
        for (int i = 0; i < 240 && slot.Counter == 1; i++) t.Step();
        Assert.Equal(first, slot.Counter);
        for (int i = 0; i < 240 && slot.Counter == first; i++) t.Step();
        Assert.Equal(second, slot.Counter);
        for (int i = 0; i < 240 && slot.Counter == second; i++) t.Step();
        Assert.Equal(4, slot.Counter);
    }

    [Fact]
    public void Arken_guards_split_during_slam_windup()
    {
        var t = World();
        var king = StartStep(t, 3);
        var left = Spawn(t, "skeleton", t.Hero.Pos + new Vector2(0, -35), SpawnSource.Summon);
        var right = Spawn(t, "skeleton", t.Hero.Pos + new Vector2(0, 35), SpawnSource.Summon);
        left.Summoner = right.Summoner = king.Id;
        t.Step(3);
        Assert.False(left.Action.Active || right.Action.Active);
        Assert.Equal(MoveKind.SeekPoint, left.Intent.Kind);
        Assert.Equal(MoveKind.SeekPoint, right.Intent.Kind);
        Assert.True(left.Intent.Point.Y < left.Pos.Y && right.Intent.Point.Y > right.Pos.Y);
    }

    [Fact]
    public void Arken_guards_wait_to_start_attacks_during_recovery()
    {
        var t = World();
        var king = StartStep(t, 1);
        for (int i = 0; i < 200 && king.Action.Active; i++) t.Step();
        var guard = Spawn(t, "skeleton", t.Hero.Pos + new Vector2(-34, 0), SpawnSource.Summon);
        guard.Summoner = king.Id;
        t.Step(10);
        Assert.True(king.Parts[king.Kit.SequencerSlot].Fired);
        Assert.False(guard.Action.Active);
        Assert.Equal(MoveKind.Away, guard.Intent.Kind);
        guard.Summoner = EntityId.None;
        t.Step();
        Assert.True(guard.Action.Active);
    }

    [Fact]
    public void Repeated_dodge_prediction_skips_every_third_landing()
    {
        var t = World();
        var rot = Spawn(t, "rotfeast", t.Hero.Pos + new Vector2(220, 0), SpawnSource.Miniboss);
        t.Step(2);
        t.Hero.BlinkDir = Vector2.UnitY;
        foreach (bool predicts in new[] { false, true, false, true, true, false })
        {
            t.Hero.LandingTick = t.World.Tick;
            t.Step(5);
            Assert.Equal(predicts, rot.Tactics!.Dodge != Vector2.Zero);
        }
    }

    [Fact]
    public void Blackash_fire_fan_keeps_the_warned_direction_during_a_late_dodge()
    {
        var t = World();
        var ash = Spawn(t, "blackash", t.Hero.Pos + new Vector2(160, 0), SpawnSource.Miniboss);
        float warning = BossKit.Ready(t, ash, "fire_fan").Def.Telegraph!.Time;
        t.PlaceHero(ash.Pos + new Vector2(-160, 38));
        Assert.True(BossKit.StepUntil(t, () => ash.Action.T > warning - .03f, 60));
        var aim = ash.Action.Dir;
        Assert.True(aim.Y > .2f);
        t.PlaceHero(ash.Pos + new Vector2(-160, -105));
        t.Step();
        var marks = new List<BossMark>();
        BossWarningArt.Collect(t.World, ash, marks);
        Assert.Equal(5, marks.Count);
        Assert.True(Vector2.Dot(aim, Vector2.Normalize(marks[2].To - marks[2].From)) > .999f);
        Assert.True(BossKit.StepUntil(t, () => Rec(t).Projectiles.Count > 0, 25));
        Assert.True(Vector2.Dot(aim, Rec(t).Projectiles[2].Dir) > .999f);
    }

    /// <summary>같은 쪽으로 거듭 피하면 돌아서며 뒤쫓는 토사물로 바꾼다. 평소에는 독방울을 먼저 뿌린다.</summary>
    [Theory]
    [InlineData(false, "belly_spray")]
    [InlineData(true, "spit")]
    public void Rotfeast_answers_repeated_dodges_with_a_stream_that_follows(bool dodging, string expected)
    {
        var t = World();
        var rot = Spawn(t, "rotfeast", t.Hero.Pos + new Vector2(145, 0), SpawnSource.Miniboss);
        foreach (var i in rot.Kit.Abilities[0]) rot.Parts[i].Cooldown = 3f;
        t.Step(2);
        t.Hero.BlinkDir = Vector2.UnitY;
        t.Hero.LandingTick = t.World.Tick;
        t.Step(20);
        Assert.Equal(Vector2.Zero, rot.Tactics!.Dodge);
        if (dodging) t.Hero.LandingTick = t.World.Tick;
        foreach (var i in rot.Kit.Abilities[0]) rot.Parts[i].Cooldown = 0f;
        t.PlaceHero(rot.Pos - new Vector2(145, 0));   // 거리부터 좁힐 만큼 멀지도, 사방 분사가 제격일 만큼 가깝지도 않은 자리
        t.Step();
        Assert.Equal(expected, BossWarningArt.Current(rot)?.Def.Id);
    }

    [Theory]
    [InlineData("rot_glob", 3f, "belly_rush")]
    [InlineData("rot_trail", 2f, "belly_rush")]
    [InlineData("poison", 3f, "belly_rush")]
    [InlineData("rot_glob", .3f, "belly_spray")]
    public void Rotfeast_charges_while_a_pool_limits_escape(string group, float remaining, string expected)
    {
        var t = World();
        var rot = Spawn(t, "rotfeast", t.Hero.Pos + new Vector2(150, 0), SpawnSource.Miniboss);
        var pool = t.World.Hazards.Add();
        pool.Pos = t.Hero.Pos + new Vector2(0, 48);
        pool.Radius = 32;
        pool.Faction = Faction.Enemy;
        pool.TimeLeft = remaining;
        pool.CapGroup = group;
        t.Step(2);
        Assert.Equal(expected, BossWarningArt.Current(rot)?.Def.Id);
    }

    [Fact]
    public void Rotfeast_rejects_a_blocked_charge_before_committing()
    {
        var t = World();
        var rot = Spawn(t, "rotfeast", t.Hero.Pos + new Vector2(220, 0), SpawnSource.Miniboss);
        t.World.Nav = new Heroes.ThinWallNav(t.World.Nav, rot.Pos.X - 60, 8, false);
        t.Step(2);
        Assert.NotEqual("belly_rush", BossWarningArt.Current(rot)?.Def.Id);
        var i = Assert.Single(rot.Kit.Abilities[0], i => rot.Kit.Part(0, i) is PatternAbility { Def.Id: "belly_rush" });
        Assert.Equal(0f, rot.Parts[i].Cooldown);
    }

    [Theory]
    [InlineData("potion", "fire_rain")]
    [InlineData("cast", "fire_rain")]
    [InlineData("ranged", "ambush")]
    public void Blackash_waits_for_an_observable_opening_before_answering_it(string cause, string expected)
    {
        var t = World();
        var ash = Spawn(t, "blackash", t.Hero.Pos + new Vector2(245, 0), SpawnSource.Miniboss);
        foreach (var i in ash.Kit.Abilities[0]) ash.Parts[i].Cooldown = 3f;
        t.Step(2);
        if (cause == "potion") t.World.RunStats.PotionsDrunk++;
        if (cause == "cast") t.Hero.SpellCast = 1f;
        if (cause == "ranged") t.Hero.CastReleaseTick = t.World.Tick - 1;
        t.Step(10);
        Assert.False(ash.Tactics!.Opening || ash.Tactics.Kiting);
        if (cause == "ranged") t.Hero.CastReleaseTick = t.World.Tick - 1;
        t.Step(6);
        foreach (var i in ash.Kit.Abilities[0]) ash.Parts[i].Cooldown = 0f;
        t.Step();
        Assert.Equal(expected, BossWarningArt.Current(ash)?.Def.Id);
    }

    [Fact]
    public void Blackash_saves_a_second_escape_lane_before_reaching_a_wall()
    {
        var t = World();
        var ash = Spawn(t, "blackash", t.Hero.Pos + new Vector2(80, 0), SpawnSource.Miniboss);
        t.World.Nav = new Heroes.WallXNav(t.World.Nav, ash.Pos.X + 205);   // 162px 를 뛰고도 한 번 더 물러날 자리(64px)는 비스듬히만 남는다
        BossKit.Ready(t, ash, "backstep");
        Assert.True(BossKit.StepUntil(t, () => ash.Action.Stage == 1));
        Assert.InRange(MathF.Abs(ash.Action.Point.Y), .69f, .72f);
    }

    [Fact]
    public void Blackash_traps_escape_opposite_his_own_guard()
    {
        var t = World();
        var ash = Spawn(t, "blackash", t.Hero.Pos + new Vector2(180, 0), SpawnSource.Miniboss);
        var guard = Spawn(t, "burning_dead", t.Hero.Pos - new Vector2(0, 70), SpawnSource.Summon);
        guard.Summoner = ash.Id;
        t.Step(2);
        Assert.Equal("fire_trap", BossWarningArt.Current(ash)?.Def.Id);
        Assert.True(BossKit.StepUntil(t, () => Rec(t).Telegraphs.Any(m => m.Blast.Damage > 0)));
        Assert.Contains(Rec(t).Telegraphs, m => m.Blast.Damage > 0 && Vector2.Distance(m.Pos, t.Hero.Pos + new Vector2(0, 98)) < 1f);
    }

    /// <summary>보스는 방 전체를 본다(2026-12-26). 벽 너머에서 한 회피와 물약도 기억하고, 오래된 회피는 잊는다.</summary>
    [Fact]
    public void Blackash_reads_dodges_and_drinks_even_across_a_wall_then_forgets()
    {
        var t = World();
        var ash = Spawn(t, "blackash", t.Hero.Pos + new Vector2(160, 0), SpawnSource.Miniboss);
        foreach (var i in ash.Kit.Abilities[0]) ash.Parts[i].Cooldown = 10f;
        t.Step(2);
        t.World.Nav = new Combat.WallNav(t.World.Nav, t.Hero.Pos.X + 60);
        t.Hero.BlinkDir = Vector2.UnitY;
        t.Hero.LandingTick = t.World.Tick;
        t.World.RunStats.PotionsDrunk++;
        t.Step(20);
        Assert.Equal(Vector2.Zero, ash.Tactics!.Dodge);   // 한 번은 버릇이 아니다
        Assert.True(ash.Tactics.Opening);
        t.Hero.LandingTick = t.World.Tick;
        t.Step();
        Assert.Equal(Vector2.UnitY, ash.Tactics.Dodge);
        t.Step(301);
        Assert.Equal(Vector2.Zero, ash.Tactics.Dodge);
        Assert.False(ash.Tactics.Opening);
    }

    /// <summary>걸어서 못 닿으면 칸마다 한 번 몸을 던지고, 그래도 멀면 낙인을 찍는다. 회복하는 상대에게는 더 일찍 던진다. 낙인을 두 번 잇지는 않는다.</summary>
    [Theory]
    [InlineData(false, 25, 28)]
    [InlineData(true, 14, 18)]
    public void Arken_throws_himself_once_per_step_then_marks_and_does_not_repeat_the_mark(bool drink, int early, int late)
    {
        var t = World();
        var king = StartStep(t, 3, distance: 300f);
        if (drink) t.World.RunStats.PotionsDrunk++;
        int waited = 0;
        while (!king.Action.Active && waited < 60) { t.Step(); waited++; }
        Assert.Equal("lunge", BossWarningArt.Current(king)?.Def.Id);
        Assert.InRange(waited, early, late);

        void Slip(float distance)
        {
            Assert.True(BossKit.StepUntil(t, () => king.Action.Stage == 1, 60));
            t.PlaceHero(king.Pos + new Vector2(0f, 240f));
            Assert.True(BossKit.StepUntil(t, () => !king.Action.Active, 90));
            t.PlaceHero(king.Pos - new Vector2(distance, 0f));
        }

        Slip(300f);
        ref var slot = ref king.Parts[king.Kit.SequencerSlot];
        Assert.Equal(3, slot.Counter);                 // 미뤄 둔 칸이 그대로 남는다
        Assert.True(BossKit.StepUntil(t, () => king.Action.Active, 30));
        Assert.Equal("sentence", BossWarningArt.Current(king)?.Def.Id);
        Assert.True(BossKit.StepUntil(t, () => !king.Action.Active));
        Assert.True(slot.LastRanged);
        Assert.Equal(4, slot.Counter);
        Assert.InRange(slot.Cooldown, .79f, .81f);

        t.PlaceHero(king.Pos - new Vector2(420, 0));   // 쫓아와도 검기로 연타를 시작하지 않는 거리
        Assert.True(BossKit.StepUntil(t, () => king.Action.Active));
        Assert.Equal("lunge", BossWarningArt.Current(king)?.Def.Id);
        Slip(420f);
        Assert.True(BossKit.StepUntil(t, () => king.Action.Active));
        Assert.Equal("charge", BossWarningArt.Current(king)?.Def.Id);
        Assert.Equal(1000f, t.Hero.Hp);
    }

    /// <summary>몸을 던져 붙었으면 미뤄 둔 칸을 바로 잇는다.</summary>
    [Fact]
    public void Arken_follows_the_lunge_with_the_step_he_could_not_reach()
    {
        var t = World();
        var king = StartStep(t, 3, distance: 260f);
        Assert.True(BossKit.StepUntil(t, () => king.Action.Active, 40));
        Assert.Equal("lunge", BossWarningArt.Current(king)?.Def.Id);
        Assert.True(BossKit.StepUntil(t, () => !king.Action.Active, 90));
        Assert.True(t.Hero.Hp < 1000f);
        int gap = 0;
        while (!king.Action.Active && gap < 30) { t.Step(); gap++; }
        Assert.Equal("judgment", BossWarningArt.Current(king)?.Def.Id);
        Assert.InRange(gap, 1, 12);
    }

    [Fact]
    public void Arken_delays_second_swing_against_repeat_dodges_and_keeps_recovery()
    {
        var t = World();
        var king = StartStep(t, 1);
        t.Hero.BlinkDir = Vector2.UnitY;
        t.Hero.LandingTick = t.World.Tick;
        t.Step(20);
        t.Hero.LandingTick = t.World.Tick;
        Assert.True(BossKit.StepUntil(t, () => king.Action.Count == 2));
        // 늦추지 않은 2타라면 이미 때렸을 때다.
        t.Step(25);
        Assert.False(king.Action.Hit);
        Assert.True(RoyalStaff.Clock(king.Action, 0f) < RoyalStaff.Second);
        t.Step(14);
        Assert.True(king.Action.Hit);
        Assert.True(BossKit.StepUntil(t, () => !king.Action.Active));
        Assert.InRange(king.Parts[king.Kit.SequencerSlot].Cooldown, .49f, .51f);
    }

    [Fact]
    public void Arken_prefers_barrage_with_guards_and_melee_when_wounded()
    {
        foreach (bool wounded in new[] { false, true })
        {
            var t = World();
            var king = StartStep(t, 2, second: true, distance: 90f);
            if (wounded) king.Hp = king.MaxHp * .24f;
            var guard = Spawn(t, "skeleton", t.Hero.Pos - new Vector2(60, 0), SpawnSource.Summon);
            guard.Summoner = king.Id;
            Assert.True(BossKit.StepUntil(t, () => !king.Action.Active));
            Assert.True(king.Tactics!.Supported);
            Assert.Equal(wounded ? 3 : 4, king.Parts[king.Kit.SequencerSlot].Counter);
        }
    }

    [Fact]
    public void Rotfeast_keeps_to_his_fists_at_contact()
    {
        var t = World();
        var rot = Spawn(t, "rotfeast", t.Hero.Pos + new Vector2(40, 0), SpawnSource.Miniboss);
        t.Step(2);
        var first = BossWarningArt.Current(rot);
        Assert.IsType<FistBlow>(Assert.Single(first!.Actions));
        // 방금 쓴 주먹이 쉬는 동안에도 붙은 상대에게는 다른 주먹을 쓴다.
        int next = MinibossTactics.PickPattern(new EnemyCtx(t.World, rot), rot.Kit.Abilities[0]);
        var second = Assert.IsType<PatternAbility>(rot.Kit.Part(0, next));
        Assert.IsType<FistBlow>(Assert.Single(second.Actions));
        Assert.NotSame(first, second);
    }

    [Theory]
    [InlineData("rotfeast", 80, "belly_spray")]
    [InlineData("rotfeast", 230, "belly_rush")]
    [InlineData("rotfeast", 420, "pounce")]
    [InlineData("blackash", 90, "backstep")]
    [InlineData("blackash", 180, "ambush")]
    [InlineData("blackash", 255, "ambush")]
    [InlineData("blackash", 180, "fire_fan", "ambush")]
    [InlineData("blackash", 220, "fire_rain", "ambush")]
    [InlineData("blackash", 255, "piercing_shot", "ambush")]
    public void Miniboss_prioritizes_ready_attacks_by_distance(string id, int range, string expected, string? resting = null)
    {
        var t = World();
        var enemy = Spawn(t, id, t.Hero.Pos + new Vector2(range, 0), SpawnSource.Miniboss);
        foreach (int i in enemy.Kit.Abilities[0])
            if (resting is not null && enemy.Kit.Part(0, i) is PatternAbility p && p.Def.Id == resting) enemy.Parts[i].Cooldown = 10f;
        for (int i = 0; i < 10 && BossWarningArt.Current(enemy) is null; i++) t.Step();
        Assert.Equal(expected, BossWarningArt.Current(enemy)?.Def.Id);
        var next = MinibossTactics.PickPattern(new EnemyCtx(t.World, enemy), enemy.Kit.Abilities[0]);
        Assert.NotEqual(enemy.Action.PartIndex, next);
        if (id == "blackash") Assert.True(next >= 0);
    }

    /// <summary>독을 뿌린 뒤 쉬는 동안에는 거리에 맞는 몸놀림을 고른다. 닿으면 주먹, 조금 떨어지면 도약이나 돌진, 방 건너편이면 도약.</summary>
    [Theory]
    [InlineData(100, "fist")]
    [InlineData(150, "pounce")]
    [InlineData(190, "belly_rush")]
    [InlineData(600, "pounce")]
    public void Rotfeast_closes_the_gap_by_distance_while_his_venom_rests(int range, string expected)
    {
        var t = World();
        var rot = Spawn(t, "rotfeast", t.Hero.Pos + new Vector2(range, 0), SpawnSource.Miniboss);
        foreach (var i in rot.Kit.Abilities[0])
            if (rot.Kit.Part(0, i) is PatternAbility { Def.Id: "spit" or "belly_spray" }) rot.Parts[i].Cooldown = 5f;
        t.Step(2);
        var pattern = BossWarningArt.Current(rot);
        Assert.Equal(expected, pattern?.Actions is [FistBlow] ? "fist" : pattern?.Def.Id);
    }

    [Theory]
    [InlineData(false, 78, "royal_cuts")]
    [InlineData(false, 310, "lunge")]
    [InlineData(true, 180, "last_judgment")]
    [InlineData(true, 310, "eclipse")]
    public void Arken_links_only_the_final_dash_to_a_range_appropriate_attack(bool second, int range, string expected)
    {
        var t = World();
        var king = StartStep(t, second ? 5 : 0, second, distance: 225f);
        var dash = second ? "cross_charge" : "charge";
        for (int i = 0; i < 240 && king.Action.Active; i++)
        {
            Assert.Equal(dash, BossWarningArt.Current(king, true)?.Def.Id);
            if (king.Action.Sub == 1) t.PlaceHero(king.Pos + new Vector2(0, range));
            t.Step();
        }
        Assert.False(king.Action.Active);
        int delay = 0;
        while (!king.Action.Active && delay++ < 42) t.Step();
        Assert.InRange(delay, 15, 41);
        Assert.Equal(expected, BossWarningArt.Current(king)?.Def.Id);
    }

    /// <summary>돌진 끝에 뛰어올라 배로 덮친다. 판정은 떨어지는 순간 한 번이고, 빗나가도 한참 일어나지 못한다.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Rotfeast_rush_ends_in_one_belly_flop_and_a_long_recovery(bool dodge)
    {
        var (t, rot) = RushingRotfeast(ruptured: false);
        Assert.True(BossKit.StepUntil(t, () => rot.Action.Sub == Dash.WindingUp, 180));
        var rush = Assert.IsType<Dash>(BossWarningArt.Current(rot)!.Actions[0]);
        var marks = new List<BossMark>();
        BossWarningArt.Collect(t.World, rot, marks);
        var circle = Assert.Single(marks);
        Assert.Equal(BossMarkKind.Blast, circle.Kind);
        Assert.Equal(rush.LandingPoint(new EnemyCtx(t.World, rot), rot.Action), circle.From);
        Assert.Equal(66f + t.Hero.Radius, circle.Size);
        Assert.Equal(WarningMagic.Bile, circle.Magic);
        t.PlaceHero(circle.From + Vector2.UnitY * (dodge ? 260f : 0f));

        var hp = t.Hero.Hp;
        float highest = 0f;
        int air = 0;
        for (; rot.Action.Sub == Dash.WindingUp && air < 90; air++)
        {
            Assert.Equal(hp, t.Hero.Hp);
            highest = MathF.Max(highest, MordenBody.Height(rot));
            t.Step();
        }
        Assert.InRange(air * Core.Sim.World.Dt, .64f, .70f);
        Assert.InRange(highest, 40f, 60f);
        Assert.Equal(hp - (dodge ? 0 : Boss(t, 20)), t.Hero.Hp);

        var at = rot.Pos;
        int down = 0;
        for (; rot.Action.Active && down < 200; down++)
        {
            Assert.Equal((2, at), ((int)rot.Action.Sub, rot.Pos));
            marks.Clear();
            BossWarningArt.Collect(t.World, rot, marks);
            Assert.Empty(marks);
            t.Step();
        }
        Assert.InRange(down * Core.Sim.World.Dt, 1.88f, 1.98f);
        Assert.Equal(hp - (dodge ? 0 : Boss(t, 20)), t.Hero.Hp);
    }

    /// <summary>벌레가 한 배(8마리)보다 줄면 붙어 있든 떨어져 있든 다른 공격보다 먼저 알을 토한다.</summary>
    [Theory]
    [InlineData(40f)]
    [InlineData(200f)]
    public void Rotfeast_vomits_a_new_brood_first_when_the_larvae_run_low(float range)
    {
        var (t, rot, _) = Rupture();
        Enemy[] Larvae() => t.World.Enemies.Items.ToArray().Where(e => e.IsAlive && e.Summoner == rot.Id && e.Def.Id == "rot_larva").ToArray();
        Assert.Equal(8, Larvae().Length);
        // 배가 터지며 쏟아진 첫 무리 뒤에는 한 주기를 기다린다.
        t.Step(9 * 60);
        Assert.True(BossKit.StepUntil(t, () => !rot.Action.Active));
        foreach (var e in t.World.Enemies.Items)
            if (e.Summoner == rot.Id && (e.Def.Id == "zombie" || Larvae()[..3].All(keep => keep != e))) e.Dead = true;
        Assert.Equal(3, Larvae().Length);
        foreach (var i in rot.Kit.Abilities[1]) rot.Parts[i].Cooldown = 0f;
        t.PlaceHero(rot.Pos + Vector2.UnitX * range);
        Assert.True(BossKit.StepUntil(t, () => rot.Action.Active, 60));
        Assert.Equal("spit", BossWarningArt.Current(rot)?.Def.Id);
        Assert.True(BossKit.StepUntil(t, () => !rot.Action.Active, 400));
        Assert.InRange(Larvae().Length, 9, 11);
    }

    [Fact]
    public void Rotfeast_never_keeps_more_than_sixteen_larvae()
    {
        var (t, rot, _) = Rupture();
        t.Hero.Hp = t.Hero.MaxHp = 1000000;
        int most = 0;
        for (int i = 0; i < 60 * 60; i++)
        {
            t.PlaceHero(rot.Pos + MathX.FromAngle(i * .004f) * 180f);
            t.Step();
            most = Math.Max(most, t.World.Enemies.Items.ToArray().Count(e => e.IsAlive && e.Summoner == rot.Id && e.Def.Id == "rot_larva"));
        }
        Assert.Equal(16, most);
    }

    /// <summary>모르덴의 배가 막 터져 알이 날아가는 순간.</summary>
    private static (TestWorld T, Enemy Rot, Enemy[] Eggs) Rupture()
    {
        var t = World();
        t.Hero.Hp = t.Hero.MaxHp = 10000;
        t.World.Presentation.Enabled = true;
        var rot = Spawn(t, "rotfeast", t.Hero.Pos + Vector2.UnitX * 230, SpawnSource.Miniboss);
        rot.Hp = rot.MaxHp * .45f;
        for (int i = 0; i < 180 && rot.RuptureTick < 0; i++) t.Step();
        return (t, rot, t.World.Enemies.Items.ToArray().Where(e => e.InEgg && e.Summoner == rot.Id).ToArray());
    }

    [Fact]
    public void Rotfeast_eggs_burst_from_the_body_land_and_hatch_in_order()
    {
        var (t, rot, eggs) = Rupture();
        Assert.Equal(8, eggs.Length);
        Assert.Equal(8, eggs.Select(e => e.Egg.LaunchTick).Distinct().Count());   // 한꺼번에가 아니라 쏟아진다
        var clocks = eggs.Select(e => (Larva: e, Clock: e.Egg, Wake: e.WakeTick, e.Pos)).ToArray();
        Assert.All(clocks, c =>
        {
            Assert.Equal(rot.Pos, c.Clock.From);
            Assert.True(c.Clock.LaunchTick < c.Clock.LandTick && c.Clock.LandTick < c.Clock.HatchTick && c.Clock.HatchTick < c.Wake);
        });
        var cues = new HashSet<(int, CueKind, EntityId)>();
        while (t.World.Tick <= clocks.Max(c => c.Wake) + 1)
        {
            t.Step();
            foreach (var cue in t.World.Presentation.Cues.AsSpan())
                if (cue.Kind is CueKind.EggLanded or CueKind.EggHatched) cues.Add((cue.Tick, cue.Kind, cue.Source));
            var ran = t.World.Tick - 1;   // 방금 돈 틱
            Assert.All(clocks, c =>
            {
                Assert.Equal(ran >= c.Clock.LandTick, c.Larva.IsTargetable);   // 날아가는 동안에는 맞지 않는다
                Assert.Equal(ran < c.Wake, c.Larva.InEgg);
                if (ran < c.Wake) Assert.Equal(c.Pos, c.Larva.Pos);
            });
        }
        Assert.All(clocks, c =>
        {
            Assert.Contains((c.Clock.LandTick, CueKind.EggLanded, c.Larva.Id), cues);
            Assert.Contains((c.Clock.HatchTick, CueKind.EggHatched, c.Larva.Id), cues);
            Assert.Equal(c.Larva.Def.KnockbackResist, c.Larva.KnockbackResist);
        });
        Assert.Equal(16, cues.Count);
    }

    [Fact]
    public void Egg_smashed_before_it_opens_never_becomes_a_larva()
    {
        var (t, rot, eggs) = Rupture();
        while (t.World.Tick <= eggs.Max(e => e.Egg.LandTick)) t.Step();
        var (egg, id) = (eggs[0], eggs[0].Id);
        Assert.True(egg.InEgg && egg.IsTargetable);
        egg.Dead = true;
        egg.KillCause = KillCause.Damage;
        t.World.Presentation.Clear();
        t.Step();
        var corpse = Assert.Single(t.World.Presentation.Corpses.AsSpan().ToArray());
        Assert.True(corpse.Egg);
        Assert.Equal(id, corpse.Id);
        Assert.Single(t.World.Presentation.Cues.AsSpan().ToArray(), c => c.Kind == CueKind.EggBurst);
        t.Step(150);
        Assert.Equal(7, t.World.Enemies.Items.ToArray().Count(e => e.IsAlive && e.Summoner == rot.Id && e.Def.Id == "rot_larva"));
    }

    [Fact]
    public void Egg_hit_sounds_like_an_egg_and_the_killing_blow_only_bursts()
    {
        var (t, _, eggs) = Rupture();
        while (t.World.Tick <= eggs.Max(e => e.Egg.LandTick)) t.Step();
        var egg = eggs[0];
        egg.Hp = egg.MaxHp = 1000f;
        var resolve = new DamageResolveSystem();
        t.World.Presentation.Enabled = true;
        CueKind[] Strike(float damage)
        {
            var id = egg.Id;
            t.World.Presentation.Clear();
            t.World.Damage.ToEnemy(id, damage, 0, 0, -1, Vector2.UnitX);
            resolve.Tick(t.World);
            t.Step();
            return [.. t.World.Presentation.Cues.AsSpan().ToArray().Where(c => c.Source == id).Select(c => c.Kind)];
        }
        Assert.Equal([CueKind.EggHit], Strike(10f));
        Assert.Equal([CueKind.EggBurst], Strike(100000f));
    }

    [Fact]
    public void Stunned_egg_waits_before_hatching()
    {
        var (t, _, eggs) = Rupture();
        while (t.World.Tick <= eggs.Max(e => e.Egg.LandTick)) t.Step();
        var (held, wake, other) = (eggs[0], eggs[0].WakeTick, eggs[1].WakeTick);
        var hatch = held.Egg.HatchTick;
        held.StunTime = 30.5f * TickSeconds;
        t.Step(40);
        Assert.Equal((hatch + 30, wake + 30), (held.Egg.HatchTick, held.WakeTick));
        Assert.Equal(other, eggs[1].WakeTick);
    }

    private const float TickSeconds = Core.Sim.World.Dt;

    [Fact]
    public void Larvae_spit_three_drops_one_larva_at_a_time()
    {
        var t = World();
        t.Hero.Hp = t.Hero.MaxHp = 10000;
        for (int i = 0; i < 4; i++) Spawn(t, "rot_larva", t.Hero.Pos + MathX.FromAngle(i * MathF.Tau / 4f) * 120f);
        var shots = new List<(int Tick, int Count)>();
        for (int i = 0, seen = 0; i < 600; i++)
        {
            t.Step();
            var spits = Rec(t).Projectiles.Count(p => p.Def.Id == "pj_larva_spit");
            if (spits > seen) shots.Add((t.World.Tick, spits - seen));
            seen = spits;
        }
        Assert.NotEmpty(shots);
        Assert.All(shots, s => Assert.Equal(3, s.Count));
        for (int i = 1; i < shots.Count; i++) Assert.True(shots[i].Tick - shots[i - 1].Tick >= 24);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public void Rotfeast_ruptured_rush_breaks_on_walls_or_warns_again_without_stacking_poison(bool wall, bool sidestep)
    {
        const float pause = .733f;
        var (t, rot) = RushingRotfeast(ruptured: true);
        Hazard[] Trail() => t.World.Hazards.Items.ToArray().Where(h => !h.Removed && h.CapGroup == "rot_trail").ToArray();
        Assert.True(BossKit.StepUntil(t, () => rot.Action.Sub == 1, 90));
        var dir = rot.Action.Dir;
        t.Step(20);
        // 미리 차오른 독늪 위를 달리는 동안에는 웅덩이를 겹쳐 만들지 않는다.
        var bog = Assert.Single(Trail());
        Assert.Equal(("fx_poison_pool", 26f), (bog.Effect!.Id, bog.Radius));
        Assert.Equal(2.4f, bog.Duration - bog.Rise, 3);
        Assert.True(Vector2.Dot(Vector2.Normalize(bog.Span), dir) > .999f);
        Assert.Equal(Boss(t, 3), bog.TickDamage);
        if (wall)
        {
            rot.MoveBlockedTime = .1f;
            t.Step();
            Assert.Equal(2, rot.Action.Sub);
            Assert.Equal(0, rot.Action.Count);
            return;
        }
        if (sidestep)
        {
            t.Step(29); // 첫 돌진의 선회 구간이 끝난 뒤 옆으로 피한다.
            t.PlaceHero(rot.Pos + dir * 42 + Vector2.UnitY * 230);
        }
        Assert.True(BossKit.StepUntil(t, () => rot.Action.Count == 1, 90));
        Assert.True(rot.Action.Hit);   // 첫 돌진은 뛰지 않고 주인공을 지나쳐 달린다. 길에 서 있던 주인공은 치인다.
        Assert.Equal(0, rot.Action.Sub);
        var second = rot.Action.Dir;
        Assert.True(Vector2.Dot(sidestep ? Vector2.UnitY : -dir, second) > .95f);
        var marks = new List<BossMark>();
        BossWarningArt.Collect(t.World, rot, marks);
        Assert.Equal(BossMarkKind.Dash, Assert.Single(marks).Kind);
        // 두 번째 돌진도 새로 바닥을 긁으며 알린다.
        Assert.True(RotfeastArt.TryHeave(new EnemyCtx(t.World, rot), out var paw));
        Assert.Equal((RotfeastArt.HeaveKind.Rush, pause, second), (paw.Kind, paw.Duration, paw.Dir));
        var at = rot.Pos;
        // 두 번째 길에 새 늪이 솟는 동안 앞 늪은 빠진다.
        var fresh = Assert.Single(Trail(), h => h.Span != Vector2.Zero && h != bog);
        Assert.Equal((at, pause), (fresh.Pos, fresh.Rise));
        Assert.True(Vector2.Dot(Vector2.Normalize(fresh.Span), second) > .999f);
        Assert.True(bog.TimeLeft <= fresh.Rise);
        t.PlaceHero(at + new Vector2(-second.Y, second.X) * 335);
        int ticks = 0;
        for (; rot.Action.Sub == 0 && ticks < 90; ticks++)
        {
            Assert.Equal(at, rot.Pos);
            t.Step();
        }
        Assert.InRange(ticks * Core.Sim.World.Dt, pause - .02f, pause + .03f);
        // 마지막 돌진은 덜 달리고 뛰어올라 덮친다. 늪은 떨어질 자리까지 차 있다.
        Assert.True(BossKit.StepUntil(t, () => rot.Action.Sub == Dash.WindingUp, 60));
        Assert.True(BossKit.StepUntil(t, () => rot.Action.Sub == 2, 60));
        // 표적이 코앞이면 넘어가지 않게 짧게 달리고 제자리에서 덮친다.
        Assert.True(Vector2.Dot(rot.Pos - at, second) > (sidestep ? 150f : 40f));
        Assert.InRange(Vector2.Distance(rot.Pos, fresh.Nearest(rot.Pos)), 0f, fresh.Radius);
        // 둥근 웅덩이는 늪 밖으로 꺾인 자리에만 생긴다.
        Assert.InRange(Trail().Length, 1, 8);
        Assert.All(Trail().Where(h => h.Span == Vector2.Zero), h =>
            Assert.True(Vector2.Distance(h.Pos, fresh.Nearest(h.Pos)) >= 45f || Vector2.Distance(h.Pos, bog.Nearest(h.Pos)) >= 45f));
    }

    private static (TestWorld World, Enemy Rot) RushingRotfeast(bool ruptured, bool shots = false)
    {
        var builder = new TestWorldBuilder().WithDefs(Defs).WithModules(FakeArena.Modules(weapons: false))
            .WithSystem(SimPhase.Hazards, new HazardsSystem());
        if (shots) builder.WithSystem(SimPhase.Projectiles, new ProjectilesSystem());
        var t = builder.Build();
        t.World.Presentation.Enabled = true;
        t.World.Spawner = new CombatSpawner(t.World);
        t.Hero.Hp = t.Hero.MaxHp = 10000;
        var rot = Spawn(t, "rotfeast", t.Hero.Pos + Vector2.UnitX * 230, SpawnSource.Miniboss);
        if (ruptured)
        {
            rot.Hp = rot.MaxHp * .45f;
            for (int i = 0; i < 180 && rot.RuptureTick < 0; i++) t.Step();
            foreach (var e in t.World.Enemies.Items)
                if (e.Summoner == rot.Id) e.Dead = true;
        }
        BossKit.Ready(t, rot, "belly_rush");
        return (t, rot);
    }

    private static Hazard[] Bogs(TestWorld t) => t.World.Hazards.Items.ToArray().Where(h => !h.Removed && h.Span != Vector2.Zero).ToArray();

    [Fact]
    public void Rotfeast_wades_through_a_bog_that_rises_with_the_warning_only_after_rupture()
    {
        var (calm, first) = RushingRotfeast(ruptured: false);
        for (int i = 0; i < 240 && first.Action.Sub != 2; i++)
        {
            calm.Step();
            Assert.Empty(Bogs(calm));
            Assert.DoesNotContain(calm.World.Presentation.Cues.AsSpan().ToArray(), c => c.Kind is CueKind.SwampRise or CueKind.SwampStep);
            Assert.Empty(Spatters(calm));
        }
        Assert.Equal(2, first.Action.Sub);

        var (t, rot) = RushingRotfeast(ruptured: true);
        var bog = Assert.Single(Bogs(t));
        Assert.Equal(rot.Pos, bog.Pos);
        t.PlaceHero(bog.Pos + bog.Span * .5f);
        // 예고하는 동안에는 늪 안에 서 있어도 다치지 않고, 달리기 시작할 때 다 차 있다.
        var hp = t.Hero.Hp;
        while (rot.Action.Sub != 1 && bog.Age < 2f) t.Step();
        Assert.Equal(hp, t.Hero.Hp);
        Assert.InRange(bog.Age - bog.Rise, -2f / 60f, 3f / 60f);

        for (int i = 0; i < 120 && rot.Action.Sub == 1; i++) t.Step();
        var cues = t.World.Presentation.Cues.AsSpan().ToArray();
        Assert.Single(cues, c => c.Kind == CueKind.SwampRise && c.Source == rot.Id && c.Tick <= bog.SpawnTick);
        // 걸음마다 한 번, 멈춰 고꾸라질 때 한 번 더
        var ran = Vector2.Distance(rot.Pos, bog.Pos);
        Assert.InRange(cues.Count(c => c.Kind == CueKind.SwampStep && c.Source == rot.Id), (int)(ran / Dash.Stride), (int)(ran / Dash.Stride) + 2);
    }

    private static Projectile[] Spatters(TestWorld t) => t.World.Projectiles.Items.ToArray().Where(p => !p.Removed && p.Def.Id == RotAcidMotion.SpatterId).ToArray();

    [Fact]
    public void Rotfeast_kicks_harmful_spatter_to_both_sides_from_every_step_in_the_bog()
    {
        var (t, rot) = RushingRotfeast(ruptured: true, shots: true);
        Assert.Empty(Spatters(t));   // 늪이 솟는 동안에는 튀지 않는다
        t.PlaceHero(rot.Pos - rot.Action.Dir * 300f);
        while (rot.Action.Sub != 1) t.Step();
        var dir = rot.Action.Dir;
        var seen = new Dictionary<EntityId, (Vector2 From, Vector2 Vel, float Range)>();
        for (int i = 0; i < 120 && rot.Action.Sub == 1; i++)
        {
            t.Step();
            foreach (var p in Spatters(t)) seen.TryAdd(p.Id, (p.PrevPos, p.Vel, p.RangeLeft + p.Age * p.Speed));
        }
        var steps = t.World.Presentation.Cues.AsSpan().ToArray().Count(c => c.Kind == CueKind.SwampStep && c.Source == rot.Id);
        Assert.True(steps >= 3);
        Assert.Equal(steps * 8, seen.Count);
        var side = new Vector2(-dir.Y, dir.X);
        Assert.Equal(steps * 4, seen.Values.Count(s => Vector2.Dot(s.Vel, side) > 0f));
        Assert.All(seen.Values, s => Assert.InRange(s.Range, 55f, 190f));

        // 떨어진 자리마다 자국 신호 하나, 장판은 더 생기지 않는다
        var pools = t.World.Hazards.Items.ToArray().Count(h => !h.Removed && h.Span == Vector2.Zero);
        for (int i = 0; i < 60 && Spatters(t).Any(p => seen.ContainsKey(p.Id)); i++) t.Step();
        Assert.DoesNotContain(Spatters(t), p => seen.ContainsKey(p.Id));
        Assert.Equal(seen.Count, t.World.Presentation.Cues.AsSpan().ToArray().Count(c => c.Kind == CueKind.ProjectileLanded && c.Subject?.Id == RotAcidMotion.SpatterId));
        Assert.InRange(t.World.Hazards.Items.ToArray().Count(h => !h.Removed && h.Span == Vector2.Zero), 0, pools);
    }

    [Fact]
    public void Rotfeast_spatter_hurts_the_hero_it_reaches_and_falls_short_of_a_farther_one()
    {
        foreach (var reached in new[] { true, false })
        {
            var (t, rot) = RushingRotfeast(ruptured: true, shots: true);
            t.PlaceHero(rot.Pos - rot.Action.Dir * 300f);
            for (int i = 0; i < 200 && Spatters(t).Length == 0; i++) t.Step();
            var drop = Spatters(t).MaxBy(p => p.RangeLeft)!;
            var away = drop.Vel / drop.Speed;
            // 다른 덩어리와 늪은 치우고 하나만 본다
            foreach (var p in Spatters(t))
                if (p != drop) p.Removed = true;
            t.PlaceHero(drop.Pos + away * (reached ? drop.RangeLeft - 5f : drop.RangeLeft + 25f));
            var hp = t.Hero.Hp;
            var id = drop.Id;
            for (int i = 0; i < 90 && t.World.Projectiles.Get(id) is not null; i++) t.Step();
            Assert.Null(t.World.Projectiles.Get(id));
            if (reached) Assert.InRange(hp - t.Hero.Hp, 1f, 12f);
            else Assert.Equal(hp, t.Hero.Hp);
        }
    }

    [Fact]
    public void Spatter_leaves_the_ground_and_returns_to_it_within_body_height()
    {
        for (var range = 60f; range <= 185f; range += 25f)
        {
            Assert.Equal(0f, RotAcidMotion.SpatterHeight(0f, range, 225f));
            Assert.Equal(0f, RotAcidMotion.SpatterHeight(range, 0f, 225f));
            Assert.InRange(RotAcidMotion.SpatterHeight(range / 2f, range / 2f, 225f), 4f, 50f);
        }
    }

    [Fact]
    public void Sprayed_shots_pour_from_the_belly_then_skip_low_and_land_as_their_range_ends()
    {
        var def = Defs.Projectiles.Get(RotAcidMotion.ShotId);
        var flight = def.Range!.Value / def.Speed!.Value;
        for (var age = 0f; age <= flight; age += 1f / 60f) Assert.InRange(RotAcidMotion.ShotHeight(age), 0f, 22f);
        Assert.InRange(RotAcidMotion.ShotHeight(0f), 20f, 22f);
        Assert.InRange(RotAcidMotion.ShotHeight(RotAcidMotion.ShotDrop), 0f, .01f);
        Assert.InRange(RotAcidMotion.ShotHeight(flight), 0f, 1f);
    }

    private readonly record struct Shot(int Tick, Vector2 From, Vector2 Vel, float Range);

    /// <summary>모르덴이 고른 사방 분사 한 번에서 나간 탄(틱 순서).</summary>
    private static Shot[] Spray(bool ruptured, out Vector2 center, out Vector2 aim, out int start)
    {
        var t = World();
        t.Hero.Hp = t.Hero.MaxHp = 10000;
        var rot = Spawn(t, "rotfeast", t.Hero.Pos + new Vector2(80, 0), SpawnSource.Miniboss);
        if (ruptured)
        {
            rot.Hp = rot.MaxHp * .45f;
            for (int i = 0; i < 240 && (rot.RuptureTick < 0 || rot.Action.Active); i++) t.Step();
        }
        BossKit.Ready(t, rot, "belly_spray");
        var all = Rec(t).Projectiles;
        int seen = all.Count;
        var shots = new List<Shot>();
        for (int i = 0; i < 400 && rot.Action.Active; i++)
        {
            t.Step();
            // 뿌리는 동안 주인공을 멀리 두어 생성 금지(48px)로 빠지는 탄이 없게 한다
            if (shots.Count > 0) t.PlaceHero(rot.Pos + rot.Action.Dir * 330f);
            for (; seen < all.Count; seen++)
            {
                var s = all[seen];
                // 새끼가 예고 직전에 뱉은 독은 모르덴의 탄이 아니다. 쏟아지는 동안에는 새끼가 뱉지 않는다.
                if (s.Owner != rot.Id)
                {
                    Assert.Empty(shots);
                    continue;
                }
                Assert.Null(s.Def.OnEnd);   // 장판을 남기지 않는다. 장판은 토사물만 만든다.
                shots.Add(new Shot(t.World.Tick, s.Pos, Vector2.Normalize(s.Dir) * s.Speed, s.Range > 0f ? s.Range : s.Def.Range!.Value));
            }
        }
        center = rot.Pos;
        aim = Vector2.Normalize(shots[0].Vel);
        start = shots[0].Tick;
        return [.. shots];
    }

    [Theory]
    [InlineData(false, 70, 7)]
    [InlineData(true, 112, 14)]
    public void Rotfeast_sprays_even_waves_that_leave_readable_gaps(bool ruptured, int count, int waves)
    {
        var shots = Spray(ruptured, out _, out _, out _);
        Assert.Equal(count, shots.Length);
        var byTick = shots.GroupBy(s => s.Tick).ToArray();
        Assert.Equal(waves, byTick.Length);
        foreach (var wave in byTick)
        {
            Assert.All(wave, s => Assert.InRange(s.Vel.Length(), 100f, 150f));
            // 보스에서 80px 떨어진 곳의 탄 간격은 25px 이상(기획 38.1)
            foreach (var s in wave)
                Assert.All(wave.Where(o => o != s), o =>
                    Assert.True(MathF.Acos(Math.Clamp(Vector2.Dot(Vector2.Normalize(s.Vel), Vector2.Normalize(o.Vel)), -1f, 1f)) * 80f >= 25f));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Rotfeast_spray_can_be_walked_through_without_a_dash(bool ruptured)
    {
        // 기획 38.1 "걷기로 피할 길": 쏟아지기 시작한 순간 어디에 있든 걷기 95px/s만으로 끝까지 맞지 않는 길이 있어야 한다
        var shots = Spray(ruptured, out var center, out var aim, out var start);
        const int beat = 6, half = 34;   // 0.1초마다 한 칸
        const float cell = 9.5f, body = 40f;
        var side = new Vector2(-aim.Y, aim.X);
        Vector2 At(int x, int y) => center + aim * (x * cell) + side * (y * cell);
        var ticks = shots.Max(s => s.Tick + (int)(s.Range / s.Vel.Length() * 60f)) - start;
        bool Clear(int tick, Vector2 at)
        {
            if (Vector2.DistanceSquared(at, center) < body * body) return false;
            foreach (var s in shots)
            {
                var age = (tick - s.Tick) / 60f;
                if (age < 0f) continue;
                var flight = s.Range / s.Vel.Length();
                // 판정 = 탄 반경 5~6 + 주인공 6
                if (age <= flight && Vector2.DistanceSquared(s.From + s.Vel * age, at) <= 12f * 12f) return false;
            }
            return true;
        }
        // 끝에서부터 거꾸로: 다음 박자에 살아남는 칸으로 갈 수 있는 칸만 남긴다
        HashSet<(int, int)> safe = [];
        for (int n = ticks / beat + 1; n >= 0; n--)
        {
            var next = safe;
            safe = [];
            for (int x = -half; x <= half; x++)
                for (int y = -half; y <= half; y++)
                    foreach (var (dx, dy) in new[] { (0, 0), (1, 0), (-1, 0), (0, 1), (0, -1) })
                    {
                        if (n <= ticks / beat && !next.Contains((x + dx, y + dy))) continue;
                        var ok = true;
                        for (int k = 0; ok && k < beat; k += 2)
                            ok = Clear(start + n * beat + k, Vector2.Lerp(At(x, y), At(x + dx, y + dy), k / (float)beat));
                        if (ok) { safe.Add((x, y)); break; }
                    }
        }
        int tried = 0, alive = 0;
        for (int x = -26; x <= 26; x++)
            for (int y = -26; y <= 26; y++)
                if (new Vector2(x, y).Length() * cell is >= 70f and <= 240f) { tried++; if (safe.Contains((x, y))) alive++; }
        Assert.True(alive >= tried * .97f, $"{alive}/{tried}");
    }

    [Fact]
    public void Rotfeast_bog_drains_without_harm_when_the_rush_is_cancelled()
    {
        var (t, rot) = RushingRotfeast(ruptured: true);
        t.Step(10);
        var bog = Assert.Single(Bogs(t));
        t.PlaceHero(bog.Pos + bog.Span * .5f);
        var hp = t.Hero.Hp;
        rot.KillCause = KillCause.Damage;
        rot.Dead = true;
        t.Step();
        Assert.Equal(0f, bog.TickDamage);
        t.Step(30);
        Assert.DoesNotContain(bog, Bogs(t));
        Assert.Equal(hp, t.Hero.Hp);
    }

    /// <summary>벽에 막히면 뛰어오르지 못하고 그 자리에 엎어진다.</summary>
    [Fact]
    public void Rotfeast_wall_stop_leaves_a_recovery_opening()
    {
        var (t, rot) = RushingRotfeast(ruptured: false);
        Assert.True(BossKit.StepUntil(t, () => rot.Action.Sub == 1 && rot.Action.T > .15f, 120));
        t.PlaceHero(rot.Pos + Vector2.UnitY * 75);
        var hp = t.Hero.Hp;
        rot.MoveBlockedTime = .1f;
        t.Step();
        Assert.Equal(2, rot.Action.Sub);
        Assert.Equal(0f, rot.Action.T);
        t.Step(110);
        Assert.Equal(2, rot.Action.Sub);
        Assert.Equal(hp, t.Hero.Hp);   // 덮치지 않았으니 번지는 독물도 없다
    }

    [Theory]
    [InlineData("belly_rush", 230, RotfeastArt.HeaveKind.Rush)]
    [InlineData("belly_spray", 120, RotfeastArt.HeaveKind.Spray)]
    [InlineData("spit", 120, RotfeastArt.HeaveKind.Spray)]
    [InlineData("crush", 40, RotfeastArt.HeaveKind.Crush)]
    public void Rotfeast_warns_with_its_body_until_the_blow(string pattern, int distance, RotfeastArt.HeaveKind kind)
    {
        var t = World();
        t.Hero.Hp = t.Hero.MaxHp = 100000;
        var rot = Spawn(t, "rotfeast", t.Hero.Pos + new Vector2(distance, 0), SpawnSource.Miniboss);
        float warning = BossKit.Ready(t, rot, pattern).Def.Telegraph!.Time;
        bool Heaving(out RotfeastArt.Heave heave) => RotfeastArt.TryHeave(new EnemyCtx(t.World, rot), out heave);
        Assert.True(Heaving(out var first));
        Assert.Equal((kind, warning), (first.Kind, first.Duration));
        int ticks = 0;
        for (; Heaving(out var now) && ticks < 120; ticks++)
        {
            Assert.Equal((first.Seed, first.Duration), (now.Seed, now.Duration));
            Assert.InRange(now.Time, first.Time, now.Duration);
            if (kind == RotfeastArt.HeaveKind.Rush) Assert.Equal(rot.Action.Dir, now.Dir);
            t.Step();
        }
        // 준비 동작은 판정이 시작될 때까지 이어지고, 시작되면 바로 사라진다.
        Assert.InRange(ticks * Core.Sim.World.Dt, warning - .05f, warning + .05f);
        Assert.Equal(1, rot.Action.Stage);
        for (int i = 0; i < 300 && rot.Action.Active; i++)
        {
            Assert.False(Heaving(out _));
            t.Step();
        }
    }

    /// <summary>"표식보단 몸에서 표현하는 게 맞을 것 같은데": 어떤 공격도 바닥에 원이나 길을 긋지 않는다.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Rotfeast_draws_no_warning_on_the_floor(bool ruptured)
    {
        var t = World();
        t.Hero.Hp = t.Hero.MaxHp = 1000000;
        var rot = Spawn(t, "rotfeast", t.Hero.Pos + new Vector2(200, 0), SpawnSource.Miniboss);
        var marks = new List<BossMark>();
        int seen = 0;
        void Watch()
        {
            for (int i = 0; i < 600 && rot.Action.Active; i++)
            {
                marks.Clear();
                BossWarningArt.Collect(t.World, rot, marks);
                Assert.All(marks, m => Assert.True(BossWarningArt.ShownOnBody(m)));
                seen += marks.Count;
                t.Step();
            }
            Assert.False(rot.Action.Active);
        }
        if (ruptured)
        {
            rot.Hp = rot.MaxHp * .45f;
            Assert.True(BossKit.StepUntil(t, () => BossWarningArt.Current(rot)?.Def.Id == "rupture", 180));
            Watch();
        }
        Assert.Equal(ruptured ? 1 : 0, rot.PhaseIdx);
        var attacks = BossKit.Repeated(rot).ToArray();
        Assert.Equal(ruptured ? 8 : 7, attacks.Length);
        foreach (var (id, distance) in attacks)
        {
            t.PlaceHero(rot.Pos - Vector2.UnitX * distance);
            BossKit.Ready(t, rot, id);
            Watch();
        }
        Assert.True(seen > 0);
    }

    /// <summary>주먹마다 치켜드는 시간과 아픈 정도가 다르고, 담즙은 넓게 터지는 주먹에만 엉긴다. 피하는 길은 <see cref="MordenFistTests"/> 가 본다.</summary>
    [Theory]
    [InlineData("slam", .6f, 16)]
    [InlineData("sweep", .8f, 20)]
    [InlineData("crush", 1f, 24)]
    public void Rotfeast_raises_a_bare_or_a_bile_fist_before_the_blow(string pattern, float warning, int damage)
    {
        var t = World();
        t.Hero.Hp = t.Hero.MaxHp = 100000;
        var rot = Spawn(t, "rotfeast", t.Hero.Pos + new Vector2(40, 0), SpawnSource.Miniboss);
        BossKit.Ready(t, rot, pattern);
        bool bile = pattern == "crush";
        var marks = new List<BossMark>();
        BossWarningArt.Collect(t.World, rot, marks);
        Assert.Equal(bile ? 1 : 0, marks.Count);
        Assert.Equal(bile, RotfeastArt.TryHeave(new EnemyCtx(t.World, rot), out _));

        var from = rot.Pos;
        var hp = t.Hero.Hp;
        int ticks = 0;
        for (; t.Hero.Hp == hp && ticks < 90; ticks++) t.Step();
        Assert.InRange(ticks * Core.Sim.World.Dt, warning - .1f, warning + .1f);
        Assert.InRange(Vector2.Distance(from, rot.Pos), 0f, 1f);
        Assert.Equal(hp - Boss(t, damage), t.Hero.Hp);
    }

    [Fact]
    public void Rotfeast_mixes_his_fists_at_contact_without_a_fixed_order()
    {
        var t = World();
        t.Hero.Hp = t.Hero.MaxHp = 1000000;
        var rot = Spawn(t, "rotfeast", t.Hero.Pos + new Vector2(40, 0), SpawnSource.Miniboss);
        var order = new List<string>();
        int last = -1;
        for (int i = 0; i < 180 * 60 && order.Count < 40; i++)
        {
            t.PlaceHero(rot.Pos - Vector2.UnitX * 40);
            t.Step();
            if (BossWarningArt.Current(rot) is not { Actions: [FistBlow] } pattern || rot.Action.Stage != 0 || rot.Action.BeginTick == last) continue;
            last = rot.Action.BeginTick;
            order.Add(pattern.Def.Id!);
        }
        Assert.Equal(40, order.Count);
        foreach (var fist in new[] { "slam", "sweep", "crush" })
        {
            Assert.InRange(order.Count(o => o == fist), 6, 22);
            // 같은 주먹이 돌아오는 간격이 늘 같으면 외워서 피할 수 있다.
            var gaps = string.Concat(order.Select(o => o == fist ? '|' : '.')).Split('|').Skip(1).SkipLast(1).Select(s => s.Length).Distinct();
            Assert.True(gaps.Count() > 1, $"{fist}: {string.Join(' ', order)}");
        }
    }

    /// <summary>담즙은 그림의 주먹을 따라 올라가고, 내려치기 직전까지 머리 위에 머문다. 어느 방향에서도 몸에 묻히지 않는다.</summary>
    [Fact]
    public void Rotfeast_keeps_the_bile_on_the_drawn_fist()
    {
        var t = World();
        var rot = Spawn(t, "rotfeast", t.Hero.Pos + new Vector2(40, 0), SpawnSource.Miniboss);
        for (int d = 0; d < 8; d++)
        {
            rot.Facing = FacingMath.FromColumn(d, 8);
            float low = MordenBody.Fist(rot, 0f).Y / rot.Def.Scale;
            for (float u = .5f; u <= 1f; u += .05f)
            {
                var fist = MordenBody.Fist(rot, u) / rot.Def.Scale;
                Assert.InRange(fist.Y, -95f, low - 35f);
                Assert.InRange(fist.X, -25f, 25f);
            }
        }
    }

    [Fact]
    public void Rotfeast_finishes_the_warned_charge_if_the_hero_dodges_out_of_sight()
    {
        var t = World();
        var rot = Spawn(t, "rotfeast", t.Hero.Pos + new Vector2(230, 0), SpawnSource.Miniboss);
        BossKit.Ready(t, rot, "belly_rush");
        var marks = new List<BossMark>();
        BossWarningArt.Collect(t.World, rot, marks);
        var first = Assert.Single(marks);
        Assert.Equal(BossMarkKind.Dash, first.Kind);
        t.PlaceHero(rot.Pos + new Vector2(0, 335));
        t.Step(20);
        Assert.False(t.World.Visibility.IsClearlyVisible(rot.Pos, rot.BodyTop));
        marks.Clear();
        BossWarningArt.Collect(t.World, rot, marks);
        Assert.Equal(first.To, Assert.Single(marks).To);
        Assert.True(BossKit.StepUntil(t, () => rot.Action.Sub == Dash.WindingUp, 90));
        Assert.InRange(Vector2.Distance(rot.Pos, first.To), 0f, 10f);
        // 보이지 않아도 달리던 쪽으로 마저 덮치고 엎어진다.
        Assert.True(BossKit.StepUntil(t, () => rot.Action.Sub == 2, 60));
        Assert.True(Vector2.Dot(rot.Pos - first.To, Vector2.Normalize(first.To - first.From)) > 80f);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    public void Cover_blocks_enemy_pools_and_blasts_only_across_the_wall(bool pool, bool covered)
    {
        var t = new TestWorldBuilder().WithDefs(Defs).WithModules(FakeArena.Modules(weapons: false))
            .WithSystem(SimPhase.Hazards, new HazardsSystem()).Build();
        var w = t.World;
        w.Nav = new Combat.WallNav(w.Nav, t.Hero.Pos.X + 16);
        w.Spawner = new CombatSpawner(w);
        var origin = t.Hero.Pos + new Vector2(covered ? 32 : -32, 0);
        if (pool)
            w.Spawner.SpawnHazard(new HazardSpawn(null, origin, 50f, 2f, .5f, 10, Faction.Enemy, EntityId.None));
        else
            w.Spawner.SpawnTelegraph(new TelegraphSpawn(null, TelegraphShape.Circle, origin, origin, 50f, .1f,
                Faction.Enemy, EntityId.None, new BlastSpec(50f, 10)));
        float hp = t.Hero.Hp;
        t.Step(10);
        Assert.Equal(covered ? hp : hp - 10, t.Hero.Hp);
    }

    [Fact]
    public void Rotfeast_pool_waits_for_spread_before_first_tick()
    {
        var t = new TestWorldBuilder().WithDefs(Defs).WithModules(FakeArena.Modules(weapons: false))
            .WithSystem(SimPhase.Hazards, new HazardsSystem()).Build();
        var pool = Assert.IsType<Vomit>(Defs.Enemies.Get("rotfeast").Patterns.Single(p => p.Id == "spit").Actions[0].Instance).Params.Pool;
        Assert.Equal(("fx_poison_pool", 36f, 4f, .5f), (pool.Effect!.Effect.Id, pool.Radius, pool.Duration, pool.Tick));
        new CombatSpawner(t.World).SpawnHazard(new HazardSpawn(pool.Effect, t.Hero.Pos, pool.Radius, pool.Duration, pool.Tick, 5, Faction.Enemy, EntityId.None));
        var h = Assert.Single(t.World.Hazards.Items.ToArray());
        Assert.InRange(h.NextTickIn, .39f, .43f);
        var hp = t.Hero.Hp;
        t.Step(21);
        Assert.Equal(hp, t.Hero.Hp);
        t.Step(7);
        Assert.Equal(hp - h.TickDamage, t.Hero.Hp);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Rotfeast_can_only_devour_a_surviving_guard(bool interrupt)
    {
        var t = World();
        t.World.Presentation.Enabled = true;
        var rot = Spawn(t, "rotfeast", t.Hero.Pos + new Vector2(170, 0), SpawnSource.Miniboss);
        rot.Hp = rot.MaxHp * .45f;
        for (int i = 0; i < 360 && (!rot.Action.Active || rot.Kit.Part(rot.PhaseIdx, rot.Action.PartIndex) is not Devour); i++)
            t.Step();
        Assert.True(rot.Action.Active);
        var target = t.World.Enemies.Get(rot.Action.Target)!;
        Assert.Equal("zombie", target.Def.Id);
        var hp = rot.Hp;
        t.Step(15);
        int Drawn() => MordenBody.Frame(rot, null, t.World.Tick);
        int bite = MordenBody.Feed.At(0f);   // 좀비가 손에 잡힌 첫 장
        Assert.InRange(Drawn(), MordenBody.Feed.Start, bite - 1);
        if (interrupt) target.Dead = true;
        t.Step(37);
        Assert.Equal(interrupt ? 0 : 1, t.World.Presentation.Cues.AsSpan().ToArray().Count(c => c.Kind == CueKind.DevourHeal));
        Assert.Equal(hp + (interrupt ? 0 : 90), rot.Hp);
        Assert.Equal(!interrupt, rot.DevourHasteUntil > t.World.Tick);
        if (!interrupt)
        {
            int rush = Assert.Single(rot.Kit.Abilities[1], s => rot.Kit.Part(1, s) is PatternAbility { Def.Id: "belly_rush" });
            int sink = Assert.Single(rot.Kit.Abilities[1], s => rot.Kit.Part(1, s) is PatternAbility { Def.Id: "submerge" });
            rot.Parts[rush].Cooldown = rot.Parts[sink].Cooldown = 10f;
            int chewing = Drawn();
            Assert.True(chewing >= bite);
            t.Step(15);
            Assert.InRange(Drawn(), chewing + 1, MordenBody.Feed.Start + MordenBody.Feed.Count - 1);
            Assert.Equal(hp + 90, rot.Hp);
            // 먹은 뒤에는 공격만 빨리 돌아온다. 늪으로 가라앉는 이동은 그대로다.
            Assert.Equal(10f - .25f * 1.25f, rot.Parts[rush].Cooldown, 3);
            Assert.Equal(10f - .25f, rot.Parts[sink].Cooldown, 3);
            t.Step(6 * 60);
            Assert.True(t.World.Tick >= rot.DevourHasteUntil);
            float cd = rot.Parts[rush].Cooldown;
            t.Step(15);
            Assert.Equal(cd - .25f, rot.Parts[rush].Cooldown, 3);
        }
    }

    [Fact]
    public void Blackash_jumps_out_of_contact_before_shooting()
    {
        var t = World();
        var ash = Spawn(t, "blackash", t.Hero.Pos + new Vector2(38f, 0f), SpawnSource.Miniboss);
        t.Step(2);
        Assert.Equal("backstep", BossWarningArt.Current(ash)?.Def.Id);
        for (int i = 0; i < 120 && Rec(t).Projectiles.Count == 0; i++) t.Step();
        var arrow = Assert.Single(Rec(t).Projectiles);
        Assert.True(Vector2.Distance(arrow.Pos, t.Hero.Pos) > 80f);
        Assert.True(arrow.Dir.X < -.9f);
    }

    [Theory]
    [InlineData("volley", 3)]
    [InlineData("fire_fan", 5)]
    [InlineData("blazing_volley", 4)]
    [InlineData("fire_fan", 9)]
    public void Blackash_makes_room_for_the_entire_first_wave_when_rushed(string pattern, int count)
    {
        var t = World();
        var ash = Spawn(t, "blackash", t.Hero.Pos + new Vector2(250, 0), SpawnSource.Miniboss);
        if (pattern == "blazing_volley" || count == 9) Enrage(t, ash);
        BossKit.Ready(t, ash, pattern);
        var warning = BossWarningArt.Current(ash)!.Def.Telegraph!.Time;
        for (int i = 0; i < 60 && ash.Action.T < warning - .05f; i++) t.Step();
        Assert.Equal(0, ash.Action.Stage);
        t.PlaceHero(ash.Pos - Vector2.UnitX * 62f);
        var shots = Rec(t).Projectiles;
        var before = shots.Count;
        var marks = new List<BossMark>();
        var warned = 0;
        for (int i = 0; i < 60 && shots.Count == before; i++)
        {
            marks.Clear();
            BossWarningArt.Collect(t.World, ash, marks);
            if (marks.Count == count) warned++;
            t.Step();
        }
        Assert.True(warned >= 8);
        Assert.True(Vector2.Distance(ash.Pos, t.Hero.Pos) >= 68f);
        Assert.Equal(count, shots.Count - before);
        Assert.All(shots.Skip(before), p =>
        {
            Assert.Equal("pj_ash_arrow", p.Def.Id);
            Assert.True(Vector2.Distance(p.Pos, t.Hero.Pos) >= 48f);
        });
    }

    [Theory]
    [InlineData("volley")]
    [InlineData("fire_fan")]
    [InlineData("blazing_volley")]
    [InlineData("fire_fan", true)]
    public void Blackash_breaks_away_with_one_shot_if_the_hero_keeps_closing_the_gap(string pattern, bool enraged = false)
    {
        var t = World();
        var ash = Spawn(t, "blackash", t.Hero.Pos + new Vector2(250, 0), SpawnSource.Miniboss);
        if (pattern == "blazing_volley" || enraged) Enrage(t, ash);
        BossKit.Ready(t, ash, pattern);
        var before = Rec(t).Projectiles.Count;
        for (int i = 0; i < 60 && ash.Action is { Active: true, Stage: 0 }; i++)
        {
            t.PlaceHero(ash.Pos - Vector2.UnitX * 62f);
            t.Step();
        }
        Assert.Equal(RetreatShot.EscapeStage, ash.Action.Stage);
        Assert.Equal(before, Rec(t).Projectiles.Count);
        var start = ash.Pos;
        // 뛰어 쏘고, 손을 짚고 미끄러져 일어서기까지.
        for (int i = 0; i < 70 && ash.Action.Active; i++) t.Step();
        Assert.False(ash.Action.Active);
        Assert.True(MathF.Abs(ash.Pos.Y - start.Y) > 30);
        var shot = Assert.Single(Rec(t).Projectiles.Skip(before));
        Assert.Equal("pj_ash_arrow", shot.Def.Id);
        Assert.True(shot.SightGated);
        Assert.True(Vector2.Distance(shot.Pos, t.Hero.Pos) >= 48f);
    }

    [Fact]
    public void Blackash_pauses_the_volley_during_retreat_and_cancels_under_continuous_pressure()
    {
        foreach (bool pursue in new[] { false, true })
        {
            var t = World();
            var ash = Spawn(t, "blackash", t.Hero.Pos + new Vector2(250, 0), SpawnSource.Miniboss);
            bool Firing() => BossWarningArt.Current(ash)?.Def.Id == "volley" && ash.Action.Stage == 1;
            for (int i = 0; i < 600 && !Firing(); i++) t.Step();
            Assert.True(Firing());
            var shots = Rec(t).Projectiles;
            var before = shots.Count;
            var start = ash.Pos;
            var waves = new List<int>();
            t.PlaceHero(start - Vector2.UnitX * 38f);
            for (int i = 1; i <= 160 && Firing(); i++)
            {
                if (pursue) t.PlaceHero(ash.Pos - Vector2.UnitX * 38f);
                var n = shots.Count;
                t.Step();
                if (shots.Count == n) continue;
                Assert.Equal(3, shots.Count - n);
                waves.Add(i);
            }
            Assert.False(Firing());
            Assert.True(ash.Pos.X > start.X);
            Assert.Equal(pursue ? 0 : 12, shots.Count - before);
            if (pursue)
            {
                Assert.Equal(RetreatShot.EscapeStage, ash.Action.Stage);
                for (int i = 0; i < 70 && ash.Action.Active; i++)
                {
                    t.PlaceHero(ash.Pos - Vector2.UnitX * 38f);
                    t.Step();
                }
                Assert.Equal(before, shots.Count);
                continue;
            }
            Assert.True(waves[0] > 12);
            for (int i = 1; i < waves.Count; i++) Assert.Equal(12, waves[i] - waves[i - 1]);
            Assert.All(shots.Skip(before), p => Assert.True(Vector2.Distance(p.Pos, t.Hero.Pos) >= 48f));
        }
    }

    [Theory]
    [InlineData("rotfeast", "belly_spray", 70)]
    [InlineData("blackash", "piercing_shot", 1)]
    [InlineData("blackash", "volley", 15)]
    [InlineData("blackash", "fire_fan", 5)]
    [InlineData("blackash", "blazing_volley", 28)]
    public void Only_committed_shots_keep_the_warned_aim_on_lost_sight(string id, string pattern, int count)
    {
        foreach (bool hidden in new[] { false, true })
        {
            var t = World();
            float distance = pattern == "belly_spray" ? 80 : 230;
            var enemy = Spawn(t, id, t.Hero.Pos + new Vector2(distance, 0), SpawnSource.Miniboss);
            if (pattern == "blazing_volley") Enrage(t, enemy);
            BossKit.Ready(t, enemy, pattern);
            var marks = new List<BossMark>();
            BossWarningArt.Collect(t.World, enemy, marks);
            Assert.NotEmpty(marks);
            var shots = Rec(t).Projectiles;
            int before = shots.Count;
            bool committed = pattern is "belly_spray" or "piercing_shot";
            var original = t.Hero.Pos - enemy.Pos;
            t.PlaceHero(enemy.Pos + new Vector2(0, hidden ? 335 : -160));
            t.Step(8);
            marks.Clear();
            BossWarningArt.Collect(t.World, enemy, marks);
            Assert.Equal(!hidden || committed, marks.Count > 0);
            for (int i = 0; i < 300 && enemy.Action.Active; i++) t.Step();
            Assert.False(enemy.Action.Active);
            Assert.Equal(!hidden, t.World.Visibility.IsClearlyVisible(enemy.Pos, enemy.BodyTop));
            Assert.Equal(hidden && !committed ? 0 : count, shots.Count - before);
            if (!committed) continue;
            var expected = hidden ? original : new Vector2(0, -160);
            Assert.True(Vector2.Dot(shots[before].Dir, Vector2.Normalize(expected)) > .999f);
        }
    }

    [Fact]
    public void Rotfeast_releases_at_the_last_warned_position_even_if_the_hero_dashes_behind_him()
    {
        var t = World();
        var rot = Spawn(t, "rotfeast", t.Hero.Pos + new Vector2(80, 0), SpawnSource.Miniboss);
        var warning = BossKit.Ready(t, rot, "belly_spray");
        var target = new Vector2(-135, -65);
        t.PlaceHero(rot.Pos + target);
        for (int i = 0; i < 75 && rot.Action.T < warning.Def.Telegraph!.Time - .12f; i++) t.Step();
        var before = Rec(t).Projectiles.Count;
        var marks = new List<BossMark>();
        BossWarningArt.Collect(t.World, rot, marks);
        Assert.Equal(10, marks.Count);
        Assert.All(marks, m => Assert.Equal(WarningMagic.Bile, m.Magic));
        t.PlaceHero(rot.Pos - target);
        t.Step(18);
        var shots = Rec(t).Projectiles.Skip(before).ToArray();
        Assert.True(shots.Length >= marks.Count);
        for (int i = 0; i < marks.Count; i++)
            Assert.True(Vector2.Dot(Vector2.Normalize(marks[i].To - marks[i].From), shots[i].Dir) > .999f);
    }

    [Fact]
    public void Blackash_piercing_shot_tracks_early_then_holds_the_final_warning_direction()
    {
        var t = World();
        t.World.Presentation.Enabled = true;
        var ash = Spawn(t, "blackash", t.Hero.Pos + new Vector2(220, 0), SpawnSource.Miniboss);
        for (int i = 0; i < 600 && BossWarningArt.Current(ash)?.Def.Id != "piercing_shot"; i++) t.Step();
        var marks = new List<BossMark>();
        BossWarningArt.Collect(t.World, ash, marks);
        var line = Assert.Single(marks);
        Assert.Equal(BossMarkKind.Lance, line.Kind);
        Assert.Equal(22f, line.Size);
        Assert.True(Vector2.Distance(line.From, line.To) > 300f);
        var target = t.Hero.Pos + new Vector2(0, 64);
        t.PlaceHero(target);
        t.Step(60);
        marks.Clear();
        BossWarningArt.Collect(t.World, ash, marks);
        var charged = Assert.Single(marks);
        var locked = Assert.Single(t.World.Presentation.Cues.AsSpan().ToArray(), c => c.Kind == CueKind.IsellaLock);
        var draw = Assert.Single(t.World.Presentation.Cues.AsSpan().ToArray(), c => c.Kind == CueKind.IsellaDraw);
        Assert.Equal(ash.Id, draw.Source);
        Assert.InRange(locked.Tick - draw.Tick, 54, 56);
        Assert.InRange(t.World.Tick - locked.Tick, 2, 7);
        Assert.InRange(charged.Progress, .85f, 1f);
        var aim = Vector2.Normalize(charged.To - charged.From);
        Assert.True(Vector2.Dot(aim, Vector2.Normalize(target - ash.Pos)) > .999f);
        Assert.True(Vector2.Dot(aim, Vector2.Normalize(line.To - line.From)) < .98f);
        t.PlaceHero(target - new Vector2(0, 128));
        Assert.DoesNotContain(Rec(t).Projectiles, p => p.Def.Id == "pj_ash_lance");
        t.Step(20);
        var arrow = Assert.Single(Rec(t).Projectiles, p => p.Def.Id == "pj_ash_lance");
        Assert.Equal(Boss(t, 32), arrow.Damage);
        Assert.Equal(760f, arrow.Speed > 0 ? arrow.Speed : arrow.Def.Speed);
        Assert.Equal(line.Size, arrow.Def.Radius + arrow.Def.HeroHitRadius);
        Assert.Single(t.World.Presentation.Cues.AsSpan().ToArray(), c => c.Kind == CueKind.IsellaLock);
        Assert.Equal(aim.X, arrow.Dir.X, 3);
        Assert.Equal(aim.Y, arrow.Dir.Y, 3);
    }

    [Theory]
    [InlineData(80f)]
    [InlineData(148f)]
    public void Blackash_lance_catches_a_strafe_but_can_be_dodged_by_reversing_after_lock(float speed)
    {
        var t = World();
        var ash = Spawn(t, "blackash", t.Hero.Pos + new Vector2(220, 0), SpawnSource.Miniboss);
        for (int i = 0; i < 600 && BossWarningArt.Current(ash)?.Def.Id != "piercing_shot"; i++) t.Step();
        Assert.Equal("piercing_shot", BossWarningArt.Current(ash)?.Def.Id);
        t.Hero.MoveSpeed = speed;
        t.World.Command = new PlayerCommand(Vector2.UnitY);
        t.Step(58);
        var locked = ash.Action.Dir;
        var atLock = t.Hero.Pos;
        var marks = new List<BossMark>();
        BossWarningArt.Collect(t.World, ash, marks);
        var mark = Assert.Single(marks);
        Assert.InRange(ash.Action.Point.Y - atLock.Y, 23f, 72f);
        var shots = Rec(t).Projectiles;
        int before = shots.Count;
        for (int i = 0; i < 20 && shots.Count == before; i++) t.Step();
        var arrow = Assert.Single(shots.Skip(before));
        Assert.Equal(BossWarningArt.LanceId, arrow.Def.Id);
        Assert.True(Vector2.Dot(locked, arrow.Dir) > .999f);
        // 발사까지 이동한 거리와 발사 후 상대 속도로 두 경로의 최소 간격을 비교한다.
        float Miss(float sign)
        {
            var start = arrow.Pos - (atLock + (t.Hero.Pos - atLock) * sign);
            var velocity = arrow.Dir * arrow.Def.Speed!.Value - Vector2.UnitY * (speed * sign);
            var end = start + velocity * (arrow.Def.Range!.Value / arrow.Def.Speed.Value);
            return MathF.Sqrt(MathX.DistanceSqToSegment(Vector2.Zero, start, end));
        }
        Assert.True(Miss(1f) < mark.Size, $"같은 방향 이동 시 간격 {Miss(1f)}px");
        Assert.True(Miss(-1f) > mark.Size, $"방향 전환 시 간격 {Miss(-1f)}px");
    }

    [Fact]
    public void Blackash_raises_the_dead_before_and_again_when_frenzy_begins()
    {
        var t = World();
        t.Hero.Hp = t.Hero.MaxHp = 10000;
        var ash = Spawn(t, "blackash", t.Hero.Pos + new Vector2(240, 0), SpawnSource.Miniboss);
        ash.Hp = ash.MaxHp * .7f;
        t.Step(2);
        Assert.Equal("raise_75", BossWarningArt.Current(ash)?.Def.Id);
        Assert.True(BossKit.StepUntil(t, () => Summoned(t, ash) > 0, 60));
        Assert.Equal(4, Summoned(t, ash));
        Enrage(t, ash);
        Assert.InRange(Summoned(t, ash), 5, 8);   // 먼저 나온 시체는 그사이 터졌을 수 있다
    }

    /// <summary>한 방에 절반 아래로 떨어져 첫 소환이 끊겨도 광란의 폭발이 시체를 깨운다.</summary>
    [Fact]
    public void Blackash_still_raises_the_dead_when_frenzy_interrupts_the_first_summon()
    {
        var t = World();
        t.Hero.Hp = t.Hero.MaxHp = 10000;
        var ash = Spawn(t, "blackash", t.Hero.Pos + new Vector2(240, 0), SpawnSource.Miniboss);
        ash.Hp = ash.MaxHp * .7f;
        t.Step(2);
        Assert.Equal("raise_75", BossWarningArt.Current(ash)?.Def.Id);
        Assert.Equal(0, Summoned(t, ash));
        Enrage(t, ash);
        Assert.Equal(4, Summoned(t, ash));
    }

    /// <summary>광란은 다치지 않는 동안 힘을 모아 터진다. 가까우면 폭발과 바닥의 불에, 멀면 사방으로 퍼지는 화살에 닿는다.</summary>
    [Fact]
    public void Blackash_frenzy_bursts_once_while_she_cannot_be_hurt()
    {
        var t = World();
        t.Hero.Hp = t.Hero.MaxHp = 10000;
        var ash = Spawn(t, "blackash", t.Hero.Pos + new Vector2(80, 0), SpawnSource.Miniboss);
        ash.Hp = ash.MaxHp * .49f;
        Assert.True(BossKit.StepUntil(t, () => BossWarningArt.Current(ash)?.Def.Id == "frenzy", 30));
        Assert.True(BossKit.StepUntil(t, () => ash.Action.Stage > 0, 90));
        Assert.True(ash.InvulnUntilTick > t.World.Tick);
        Assert.True(t.Hero.Hp < t.Hero.MaxHp);
        Assert.Single(Rec(t).Projectiles, p => p.Def.Id == "pj_ember_ring");
        var arrows = Rec(t).Projectiles.Where(p => p.Def.Id == "pj_ash_arrow").ToList();
        Assert.InRange(arrows.Count, 16, 20);   // 주인공 코앞에는 화살을 만들지 않는다
        Assert.True(BossKit.StepUntil(t, () => !ash.Action.Active, 120));
        t.Step(900);
        Assert.Single(Rec(t).Projectiles, p => p.Def.Id == "pj_ember_ring");
    }

    [Fact]
    public void Blackash_frenzy_fires_seven_waves_of_four()
    {
        var t = World();
        t.Hero.Hp = t.Hero.MaxHp = 10000;
        var ash = Spawn(t, "blackash", t.Hero.Pos + new Vector2(250, 0), SpawnSource.Miniboss);
        Enrage(t, ash);
        t.PlaceHero(ash.Pos - Vector2.UnitX * 130f);
        BossKit.Ready(t, ash, "blazing_volley");
        var waves = new List<int>();
        for (int i = 0; i < 240 && ash.Action.Active; i++)
        {
            var before = Rec(t).Projectiles.Count;
            t.Step();
            if (Rec(t).Projectiles.Count > before) waves.Add(Rec(t).Projectiles.Count - before);
        }
        Assert.Equal(Enumerable.Repeat(4, 7), waves);
    }

    [Fact]
    public void Blackash_fire_fan_five_arrows_only_from_inside_the_screen()
    {
        // 화면 밖(주인공 바로 위 300px): 1초 동안 불화살은 없고, 기다리는 대신 머리 위로 건너온다
        var hidden = World();
        Assert.True(hidden.World.Visibility.Enabled);
        var up = Spawn(hidden, "blackash", hidden.Hero.Pos + new Vector2(0f, -300f), SpawnSource.Miniboss);
        hidden.Step(2);
        Assert.False(hidden.World.Visibility.InView(up.Pos, up.BodyTop * .5f));
        Assert.Equal("ambush", BossWarningArt.Current(up)?.Def.Id);
        hidden.Step(58);
        Assert.DoesNotContain(Rec(hidden).Projectiles, p => p.Def.Id == "pj_ash_arrow");

        var t = World();
        var ash = Spawn(t, "blackash", t.Hero.Pos + new Vector2(260f, 0f), SpawnSource.Miniboss);
        var rec = Rec(t);
        // 옆 260px에서 관통 사격·불비 후 연사(3발 24° × 5번, 9), 그다음 부채(5발 ±30°, 10). 모두 시야 조건 표시
        var volleys = new List<List<EnemyProjectileSpawn>>();
        List<EnemyProjectileSpawn>? fan = null;
        for (var i = 0; i < 900 && fan is null; i++)
        {
            var before = rec.Projectiles.Count;
            t.Step();
            var added = rec.Projectiles.Skip(before).Where(p => p.Def.Id == "pj_ash_arrow").ToList();
            if (added.Count == 3) volleys.Add(added);
            else if (added.Count == 5) fan = added;
        }
        Assert.Equal(5, volleys.Count);
        Assert.All(volleys, v => Assert.InRange(Spread(v), 23.5f, 24.5f));
        Assert.All(volleys, v => Assert.All(v, p => Assert.Equal((Boss(t, 9), 240f, true), (p.Damage, p.Speed, p.SightGated))));
        Assert.NotNull(fan);
        Assert.All(fan!, p => Assert.True(p.SightGated));
        Assert.InRange(Spread(fan!), 59f, 61f);
        Assert.Equal(Boss(t, 10), fan![0].Damage);
        Assert.Equal(6f, fan[0].Def.HeroHitRadius);                             // 블랙애시 전용 불화살(판정 6, 열린 질문 57)

        // 패턴 정의가 겨누는 둘(불비·불화살 부채)에 clear_sight 를 단다 — 시야 조건 자체는 PatternAbility(SightWallTests·EnemyRulesTests·BossApproachTests 가 본다)
        var def = Defs.Enemies.Get("blackash");
        Assert.True(def.Patterns.Single(p => p.Id == "fire_fan").ClearSight);
        Assert.True(def.Patterns.Single(p => p.Id == "fire_rain").ClearSight);
        Assert.False(def.Patterns.Single(p => p.Id == "raise_75").ClearSight);
    }

    [Fact]
    public void Blackash_kites_inside_band_220_320_and_presses_close_in_frenzy()
    {
        foreach (bool enraged in new[] { false, true })
        {
            var t = World();
            t.Hero.Hp = t.Hero.MaxHp = 100000;
            var ash = Spawn(t, "blackash", t.Hero.Pos + new Vector2(120f, 0f), SpawnSource.Miniboss);
            var far = Spawn(t, "blackash", t.Hero.Pos + new Vector2(-400f, 0f), SpawnSource.Miniboss);
            if (enraged) Enrage(t, ash, far);
            // 공격을 쉬게 하고 걸음만 본다. 가까운 쪽은 띠 쪽으로 물러나고 먼 쪽은 다가온다.
            foreach (var e in new[] { ash, far })
                foreach (int i in e.Kit.Abilities[e.PhaseIdx]) e.Parts[i].Cooldown = 1000f;
            t.Step(8 * 60);
            // 화살은 주인공 코앞 48px 안에서 생기지 않는다. 바짝 붙어도 쏠 자리(68px)는 남긴다.
            var (near, wide) = enraged ? (68f, 160f) : (200f, 340f);
            Assert.InRange(Vector2.Distance(ash.Pos, t.Hero.Pos), near, wide);
            Assert.InRange(Vector2.Distance(far.Pos, t.Hero.Pos), near, wide);
        }
    }

    [Fact]
    public void Captain_command_aura_reaches_escorts_but_not_self_or_bosses()
    {
        var t = World();
        var captain = Spawn(t, "skeleton_captain", t.Hero.Pos + new Vector2(600f, 0f), SpawnSource.Escort);
        var escorts = t.World.Enemies.Items.ToArray().Where(e => e.IsAlive && e.Leader == captain.Id).ToList();
        Assert.Equal(8, escorts.Count);                                         // 이벤트로 나온 대장은 호위 8(기본)
        var king = Spawn(t, "skeleton_king", captain.Pos + new Vector2(0f, 60f));
        var outside = Spawn(t, "skeleton", captain.Pos + new Vector2(0f, -260f), SpawnSource.Interval);
        t.Step(2);
        var command = Defs.Buffs.IndexOf("command");
        bool Has(Enemy e) => e.Buffs.Has(command);
        Assert.All(escorts.Where(e => Vector2.Distance(e.Pos, captain.Pos) <= 200f), e => Assert.True(Has(e), "호위에 오라가 없다"));
        Assert.False(Has(captain));                                             // 자신 제외
        Assert.False(Has(king));                                                // 보스 본체 제외
        Assert.False(Has(outside));                                             // 반경 200 밖
        Assert.Contains(escorts, Has);
    }
}
