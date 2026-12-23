using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Common;
using DiabloDefenceRemastered.Core.Sim.Combat;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Core.Sim.Hazards;
using DiabloDefenceRemastered.Tests.Sim;

namespace DiabloDefenceRemastered.Tests.Enemies;

/// <summary>
/// 액트 1 중간 보스·보스·해골 대장 (기획 8.2·8.3·9.4·9.5, 설계 6.5·6.6 — 단계 2 wp4): 실제 <c>Data/enemies</c>(<see cref="Wp4Data"/> — 페이즈는 로더와 같은 풀기)를
/// 가짜 이웃 월드(<see cref="FakeArena"/> — 투사체·장판·예고는 기록만)에서 돌린다.
/// 아르켄의 연격·반격 시간·탄막·페이즈 전환, 로트피스트 독 웅덩이·좀비 소환과 바닥액을 검증한다.
/// 블랙애시 kite 띠(220~320)·불화살 부채 5발 ±30°·연사 3발 × 5번은 또렷이 보일 때만(<c>clear_sight</c>, 탄 <c>pj_ash_arrow</c>); 해골 대장 지휘 오라가 반경 안 해골(호위 포함)에 걸리고 보스·자신에는 안 걸림.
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
    [InlineData(false, false, 2)]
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
        if (expected == 3) Assert.True(hits[2] - hits[1] > hits[1] - hits[0] + 15);
        Assert.False(king.Action.Active);
        var pos = king.Pos;
        t.PlaceHero(pos + new Vector2(180, 0));
        Assert.Equal(second ? 1.2f : 1.1f, king.Parts[king.Kit.SequencerSlot].Cooldown);
        t.Step(60);
        Assert.Equal(pos, king.Pos);
        Assert.False(king.Action.Active);
        Assert.True(t.World.Tick >= king.InvulnUntilTick);
    }

    [Theory]
    [InlineData(false, 144f)]
    [InlineData(true, 164f)]
    public void Arken_first_sweep_covers_the_front_half_out_to_the_trail(bool second, float reach)
    {
        foreach (var (offset, hit) in new[]
        {
            (new Vector2(-reach, 0), true),
            (new Vector2(-reach - 1, 0), false),
            (new Vector2(-1, reach - 1), true),
            (new Vector2(1, reach - 1), false),
        })
        {
            var t = World();
            var king = StartStep(t, second ? 3 : 1, second);
            t.PlaceHero(king.Pos + offset);
            t.Step(46);
            Assert.Equal(hit, t.Hero.Hp < 1000f);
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
        Assert.All(marks, m => Assert.True(m.Poison));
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
        var pos = t.Hero.Pos;
        var king = StartStep(t, second ? 3 : 1, second, distance: 400f);
        t.World.Presentation.Enabled = true;
        t.Step(40);
        Assert.False(king.Action.Active);
        t.Step(14);
        Assert.Equal(second ? "sentence_2" : "sentence", BossWarningArt.Current(king)?.Def.Id);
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
    public void Rupture_has_six_warned_shots_then_only_frontal_direct_hits_gain_damage()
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
        Assert.Equal(normal, Hit(-e.Facing, DamageFlags.FromHazard));
        Assert.Equal(WeakPoint.None, t.World.Presentation.DamageNumbers.AsSpan()[^1].WeakPoint);
        Assert.Equal(normal + 35, Hit(-e.Facing));
        Assert.Equal(WeakPoint.Belly, t.World.Presentation.DamageNumbers.AsSpan()[^1].WeakPoint);
        Assert.Equal(CueKind.BellyHit, t.World.Presentation.Cues.AsSpan()[^1].Kind);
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
        pool.Add(hit with { WeakPoint = WeakPoint.Belly });
        pool.Add(hit with { WeakPoint = WeakPoint.Belly });
        var active = pool.Items.ToArray().Where(n => n.Active).ToArray();
        Assert.Equal(2, active.Length);
        Assert.Equal(20, active.Single(n => n.WeakPoint == WeakPoint.Belly).Value);
    }

    [Fact]
    public void Rotfeast_leaves_poison_pool_and_raises_six_zombies_at_half_hp()
    {
        var t = World();
        var rot = Spawn(t, "rotfeast", t.Hero.Pos + new Vector2(220f, 0f), SpawnSource.Miniboss);   // 시야(빛 반경 300 — 2026-11-29, 경계 흐림 40) 안: 안 보이는 적은 패턴을 쓰지 않는다
        t.Step(2);
        var pool = Assert.Single(Rec(t).Hazards);
        Assert.Equal(("fx_poison_pool", 64f, 4f, 0.5f), (pool.Effect!.Effect.Id, pool.Radius, pool.Duration, pool.TickInterval));
        Assert.Equal(Boss(t, 6), pool.TickDamage);                              // 중간 보스 본체는 시간 배율 없음 — 액트 boss_damage 만
        t.Step(8 * 60);
        Assert.Equal(2, Rec(t).Hazards.Count);                                  // 8s 마다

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
        rot.Hp = rot.MaxHp * 0.2f;
        t.Step(300);
        Assert.All(t.World.Enemies.Items.ToArray().Where(e => e.Summoner == rot.Id), e => Assert.Contains(e, brood));
    }

    [Fact]
    public void Arken_phase_change_cancels_only_his_pending_blast()
    {
        var t = new TestWorldBuilder().WithDefs(Defs).WithModules(FakeArena.Modules(weapons: false))
            .WithSystem(SimPhase.Hazards, new HazardsSystem()).Build();
        t.World.Spawner = new CombatSpawner(t.World);
        var king = StartStep(t, 1, distance: 400f);
        t.Step(74);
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
        t.Step(2);
        Assert.Equal("fire_fan", BossWarningArt.Current(ash)?.Def.Id);
        t.PlaceHero(ash.Pos + new Vector2(-160, 38));
        t.Step(26);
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

    [Fact]
    public void Rotfeast_leads_repeated_dodges_but_respects_the_locked_warning()
    {
        var t = World();
        var rot = Spawn(t, "rotfeast", t.Hero.Pos + new Vector2(215, 0), SpawnSource.Miniboss);
        foreach (var i in rot.Kit.Abilities[0]) rot.Parts[i].Cooldown = 3f;
        t.Step(2);
        t.Hero.BlinkDir = Vector2.UnitY;
        t.Hero.LandingTick = t.World.Tick;
        t.Step(20);
        Assert.Equal(Vector2.Zero, rot.Tactics!.Dodge);
        t.Hero.LandingTick = t.World.Tick;
        foreach (var i in rot.Kit.Abilities[0]) rot.Parts[i].Cooldown = 0f;
        t.Step();
        Assert.Equal("spit", BossWarningArt.Current(rot)?.Def.Id);
        Assert.InRange(rot.Action.Point.Y - t.Hero.Pos.Y, 35f, 48.1f);
        t.Step(22);
        var dir = rot.Action.Dir;
        t.Hero.BlinkDir = -Vector2.UnitY;
        t.Hero.LandingTick = t.World.Tick;
        t.PlaceHero(t.Hero.Pos - new Vector2(0, 90));
        t.Step(14);
        Assert.Equal(Vector2.Zero, rot.Tactics.Dodge);
        Assert.True(Vector2.Dot(dir, Rec(t).Projectiles[2].Dir) > .999f);
    }

    [Theory]
    [InlineData("rot_glob", 3f, "belly_rush")]
    [InlineData("rot_trail", 2f, "belly_rush")]
    [InlineData("poison", 3f, "belly_rush")]
    [InlineData("rot_glob", .3f, "spit")]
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
    [InlineData("potion")]
    [InlineData("cast")]
    [InlineData("ranged")]
    public void Blackash_waits_for_an_observable_opening_before_choosing_rain(string cause)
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
        Assert.Equal("fire_rain", BossWarningArt.Current(ash)?.Def.Id);
    }

    [Fact]
    public void Blackash_saves_a_second_escape_lane_before_reaching_a_wall()
    {
        var t = World();
        var ash = Spawn(t, "blackash", t.Hero.Pos + new Vector2(80, 0), SpawnSource.Miniboss);
        t.World.Nav = new Heroes.WallXNav(t.World.Nav, ash.Pos.X + 175);
        t.Step(2);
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
        Assert.True(BossKit.StepUntil(t, () => Rec(t).Telegraphs.Count > 0));
        Assert.Contains(Rec(t).Telegraphs, m => Vector2.Distance(m.Pos, t.Hero.Pos + new Vector2(0, 98)) < 1f);
    }

    [Fact]
    public void Blackash_does_not_learn_hidden_dodges_or_react_to_hidden_drinks()
    {
        var t = World();
        var ash = Spawn(t, "blackash", t.Hero.Pos + new Vector2(160, 0), SpawnSource.Miniboss);
        foreach (var i in ash.Kit.Abilities[0]) ash.Parts[i].Cooldown = 10f;
        t.Step(2);
        var nav = t.World.Nav;
        t.World.Nav = new Combat.WallNav(nav, t.Hero.Pos.X + 60);
        t.Hero.BlinkDir = Vector2.UnitY;
        t.Hero.LandingTick = t.World.Tick;
        t.World.RunStats.PotionsDrunk++;
        t.Step(20);
        t.World.Nav = nav;
        t.Hero.LandingTick = t.World.Tick;
        t.Step();
        Assert.Equal(Vector2.Zero, ash.Tactics!.Dodge);
        Assert.False(ash.Tactics.Opening);
        t.Step(20);
        t.Hero.LandingTick = t.World.Tick;
        t.Step();
        Assert.Equal(Vector2.UnitY, ash.Tactics.Dodge);
        t.Step(301);
        Assert.Equal(Vector2.Zero, ash.Tactics.Dodge);
    }

    [Fact]
    public void Arken_shortens_pursuit_only_before_the_mark_and_does_not_repeat_it()
    {
        var t = World();
        var king = StartStep(t, 3, distance: 230f);
        t.World.RunStats.PotionsDrunk++;
        t.Step(15);
        Assert.False(king.Action.Active);
        t.Step(8);
        Assert.Equal("sentence", BossWarningArt.Current(king)?.Def.Id);
        Assert.True(BossKit.StepUntil(t, () => !king.Action.Active));
        ref var slot = ref king.Parts[king.Kit.SequencerSlot];
        Assert.True(slot.LastRanged);
        Assert.Equal(4, slot.Counter);
        Assert.InRange(slot.Cooldown, .79f, .81f);
        t.PlaceHero(king.Pos - new Vector2(245, 0));
        Assert.True(BossKit.StepUntil(t, () => king.Action.Active));
        Assert.Equal("charge", BossWarningArt.Current(king)?.Def.Id);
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
        t.Step(25);
        Assert.False(king.Action.Hit);
        Assert.True(RoyalCombo.SinceImpact(king.Action, 0f) < 0f);
        t.Step(10);
        Assert.True(king.Action.Hit);
        Assert.True(BossKit.StepUntil(t, () => !king.Action.Active));
        Assert.InRange(king.Parts[king.Kit.SequencerSlot].Cooldown, 1.09f, 1.11f);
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
    public void Rotfeast_does_not_prepare_projectiles_at_contact_while_slam_is_cooling_down()
    {
        var t = World();
        var rot = Spawn(t, "rotfeast", t.Hero.Pos + new Vector2(40, 0), SpawnSource.Miniboss);
        t.Step(2);
        Assert.Equal("slam", BossWarningArt.Current(rot)?.Def.Id);
        Assert.Equal(-1, MinibossTactics.PickPattern(new EnemyCtx(t.World, rot), rot.Kit.Abilities[0]));
    }

    [Theory]
    [InlineData("rotfeast", 80, "belly_spray")]
    [InlineData("rotfeast", 150, "spit")]
    [InlineData("rotfeast", 230, "belly_rush")]
    [InlineData("blackash", 90, "backstep")]
    [InlineData("blackash", 180, "fire_fan")]
    [InlineData("blackash", 220, "fire_rain")]
    [InlineData("blackash", 255, "piercing_shot")]
    public void Miniboss_prioritizes_ready_attacks_by_distance(string id, int range, string expected)
    {
        var t = World();
        var enemy = Spawn(t, id, t.Hero.Pos + new Vector2(range, 0), SpawnSource.Miniboss);
        for (int i = 0; i < 10 && BossWarningArt.Current(enemy) is null; i++) t.Step();
        Assert.Equal(expected, BossWarningArt.Current(enemy)?.Def.Id);
        var next = MinibossTactics.PickPattern(new EnemyCtx(t.World, enemy), enemy.Kit.Abilities[0]);
        Assert.NotEqual(enemy.Action.PartIndex, next);
        if (id == "blackash") Assert.True(next >= 0);
    }

    [Theory]
    [InlineData(false, 118, "royal_cuts")]
    [InlineData(false, 310, "sentence")]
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Rotfeast_warns_then_slams_once_at_landing_and_still_recovers(bool dodge)
    {
        var t = World();
        t.Hero.Hp = t.Hero.MaxHp = 1000;
        var rot = Spawn(t, "rotfeast", t.Hero.Pos + new Vector2(230, 0), SpawnSource.Miniboss);
        for (int i = 0; i < 150 && rot.Action.Sub != Dash.WindingUp; i++) t.Step();
        Assert.Equal(Dash.WindingUp, rot.Action.Sub);
        var at = rot.Pos;
        var hp = t.Hero.Hp;
        var marks = new List<BossMark>();
        BossWarningArt.Collect(t.World, rot, marks);
        var circle = Assert.Single(marks);
        Assert.Equal(BossMarkKind.Blast, circle.Kind);
        Assert.Equal(at, circle.From);
        Assert.Equal(94f + t.Hero.Radius, circle.Size);
        Assert.True(circle.Poison);
        var first = RotfeastArt.Pose(rot, BossWarningArt.Current(rot));
        t.PlaceHero(at + Vector2.UnitX * (circle.Size + (dodge ? 2 : -2)));
        t.Step(40);
        Assert.Equal(hp, t.Hero.Hp);
        Assert.NotEqual(first, RotfeastArt.Pose(rot, BossWarningArt.Current(rot)));
        t.Step(5);
        Assert.Equal(2, rot.Action.Sub);
        Assert.Equal(hp - (dodge ? 0 : Boss(t, 16)), t.Hero.Hp);
        marks.Clear();
        BossWarningArt.Collect(t.World, rot, marks);
        Assert.Empty(marks);
        t.Step(70);
        Assert.Equal(2, rot.Action.Sub);
        Assert.Equal(hp - (dodge ? 0 : Boss(t, 16)), t.Hero.Hp);
    }

    [Fact]
    public void Rotfeast_replenishes_only_missing_larvae_after_rupture()
    {
        var t = World();
        t.Hero.Hp = t.Hero.MaxHp = 10000;
        var rot = Spawn(t, "rotfeast", t.Hero.Pos + Vector2.UnitX * 230, SpawnSource.Miniboss);
        rot.Hp = rot.MaxHp * .45f;
        for (int i = 0; i < 180 && rot.RuptureTick < 0; i++) t.Step();
        Enemy[] Larvae() => t.World.Enemies.Items.ToArray().Where(e => e.IsAlive && e.Summoner == rot.Id && e.Def.Id == "rot_larva").ToArray();
        Assert.Equal(8, Larvae().Length);
        foreach (var larva in Larvae().Skip(3)) larva.Dead = true;
        t.Step(450 - 2);
        Assert.Equal(3, Larvae().Length);
        for (int i = 0; i < 420 && Larvae().Length < 8; i++) t.Step();
        Assert.Equal(8, Larvae().Length);
        t.Step(510);
        Assert.Equal(8, Larvae().Length);
        Assert.NotEqual("brood", BossWarningArt.Current(rot)?.Def.Id);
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
        var t = World();
        t.Hero.Hp = t.Hero.MaxHp = 10000;
        var rot = Spawn(t, "rotfeast", t.Hero.Pos + Vector2.UnitX * 230, SpawnSource.Miniboss);
        rot.Hp = rot.MaxHp * .45f;
        for (int i = 0; i < 180 && rot.RuptureTick < 0; i++) t.Step();
        foreach (var e in t.World.Enemies.Items)
            if (e.Summoner == rot.Id) e.Dead = true;
        for (int i = 0; i < 240 && rot.Action.Sub != 1; i++) t.Step();
        Assert.Equal("belly_rush", BossWarningArt.Current(rot)?.Def.Id);
        Assert.Equal(1, rot.Action.Sub);
        // 실제 장판이 남아 있어야 같은 경로를 되짚을 때의 중복 방지도 검증된다.
        t.World.Spawner = new CombatSpawner(t.World);
        Hazard[] Trail() => t.World.Hazards.Items.ToArray().Where(h => !h.Removed && h.CapGroup == "rot_trail").ToArray();
        var dir = rot.Action.Dir;
        t.Step(20);
        var pool = Assert.Single(Trail());
        Assert.Equal(("fx_poison_pool", 30f, 2.4f), (pool.Effect!.Id, pool.Radius, pool.Duration));
        Assert.True(pool.NextTickIn > 0f);
        Assert.Equal(Boss(t, 3), pool.TickDamage);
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
        for (int i = 0; i < 90 && rot.Action.Count == 0; i++) t.Step();
        Assert.Equal(1, rot.Action.Count);
        Assert.Equal(0, rot.Action.Sub);
        var second = rot.Action.Dir;
        Assert.True(Vector2.Dot(sidestep ? Vector2.UnitY : -dir, second) > .95f);
        var marks = new List<BossMark>();
        BossWarningArt.Collect(t.World, rot, marks);
        Assert.Equal(BossMarkKind.Dash, Assert.Single(marks).Kind);
        var at = rot.Pos;
        var before = Trail();
        Assert.InRange(before.Length, 4, 6);
        t.PlaceHero(at + new Vector2(-second.Y, second.X) * 335);
        t.Step(41);
        Assert.Equal(0, rot.Action.Sub);
        Assert.Equal(at, rot.Pos);
        t.Step(24);
        Assert.Equal(1, rot.Action.Sub);
        Assert.True(Vector2.Dot(rot.Pos - at, second) > 80);
        t.Step(40);
        Assert.Equal(2, rot.Action.Sub);
        if (sidestep) Assert.Equal(8, Trail().Length);
        else Assert.Equal(before, Trail());
    }

    [Fact]
    public void Rotfeast_wall_stop_leaves_a_recovery_opening()
    {
        var t = World();
        var rot = Spawn(t, "rotfeast", t.Hero.Pos + new Vector2(230, 0), SpawnSource.Miniboss);
        for (int i = 0; i < 120 && !(rot.Action.Sub == 1 && rot.Action.T > .15f); i++) t.Step();
        Assert.Equal(1, rot.Action.Sub);
        t.PlaceHero(rot.Pos + Vector2.UnitY * 75);
        rot.MoveBlockedTime = .1f;
        t.Step();
        Assert.Equal(2, rot.Action.Sub);
        Assert.Equal(0f, rot.Action.T);
    }

    [Fact]
    public void Rotfeast_finishes_the_warned_charge_if_the_hero_dodges_out_of_sight()
    {
        var t = World();
        var rot = Spawn(t, "rotfeast", t.Hero.Pos + new Vector2(230, 0), SpawnSource.Miniboss);
        for (int i = 0; i < 300 && BossWarningArt.Current(rot)?.Def.Id != "belly_rush"; i++) t.Step();
        Assert.Equal("belly_rush", BossWarningArt.Current(rot)?.Def.Id);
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
        for (int i = 0; i < 90 && rot.Action.Sub != 2; i++) t.Step();
        Assert.Equal("belly_rush", BossWarningArt.Current(rot)?.Def.Id);
        Assert.Equal(2, rot.Action.Sub);
        Assert.InRange(Vector2.Distance(rot.Pos, first.To), 0f, 10f);
    }

    [Fact]
    public void Rotfeast_charge_stops_for_recovery_then_sprays_acid_in_eight_directions()
    {
        var t = World();
        var rot = Spawn(t, "rotfeast", t.Hero.Pos + new Vector2(230, 0), SpawnSource.Miniboss);
        for (int i = 0; i < 300 && rot.Action.Sub != 2; i++) t.Step();
        Assert.Equal("belly_rush", BossWarningArt.Current(rot)?.Def.Id);
        Assert.Equal(2, rot.Action.Sub);
        var at = rot.Pos;
        t.PlaceHero(at + new Vector2(-180, 0));
        t.Step(70);
        Assert.Equal(2, rot.Action.Sub);
        Assert.InRange(Vector2.Distance(at, rot.Pos), 0f, 10f);
        for (int i = 0; i < 120 && BossWarningArt.Current(rot)?.Def.Id != "belly_spray"; i++) t.Step();
        var marks = new List<BossMark>();
        BossWarningArt.Collect(t.World, rot, marks);
        Assert.Equal(8, marks.Count);
        Assert.All(marks, m => Assert.True(m.Poison));
        var count = Rec(t).Projectiles.Count;
        t.Step(65);
        Assert.Equal(8, Rec(t).Projectiles.Skip(count).Count(p => p.Def.Id == "pj_rot_glob"));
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
        t.World.Spawner = new CombatSpawner(t.World);
        var rot = Spawn(t, "rotfeast", t.Hero.Pos + new Vector2(25, 0), SpawnSource.Miniboss);
        t.Step(2);
        var h = Assert.Single(t.World.Hazards.Items.ToArray());
        Assert.InRange(h.NextTickIn, .39f, .43f);
        rot.Dead = true;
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
        Assert.Equal(RotfeastArt.Feast, RotfeastArt.Pose(rot, null));
        if (interrupt) target.Dead = true;
        t.Step(37);
        Assert.Equal(interrupt ? 0 : 1, t.World.Presentation.Cues.AsSpan().ToArray().Count(c => c.Kind == CueKind.DevourHeal));
        Assert.Equal(hp + (interrupt ? 0 : 90), rot.Hp);
        Assert.Equal(!interrupt, rot.DevourHasteUntil > t.World.Tick);
        if (!interrupt)
        {
            int rush = Assert.Single(rot.Kit.Abilities[1], s => rot.Kit.Part(1, s) is PatternAbility { Def.Id: "belly_rush" });
            int brood = Assert.Single(rot.Kit.Abilities[1], s => rot.Kit.Part(1, s) is PatternAbility { Def.Id: "brood" });
            rot.Parts[rush].Cooldown = rot.Parts[brood].Cooldown = 10f;
            Assert.Equal(RotfeastArt.Feast + 1, RotfeastArt.Pose(rot, null));
            t.Step(7);
            Assert.Equal(RotfeastArt.Feast + 2, RotfeastArt.Pose(rot, null));
            t.Step(8);
            Assert.Equal(RotfeastArt.Feast + 3, RotfeastArt.Pose(rot, null));
            Assert.Equal(hp + 90, rot.Hp);
            Assert.Equal(10f - .25f * 1.25f, rot.Parts[rush].Cooldown, 3);
            Assert.Equal(10f - .25f, rot.Parts[brood].Cooldown, 3);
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
    public void Blackash_makes_room_for_the_entire_first_wave_when_rushed(string pattern, int count)
    {
        var t = World();
        var ash = Spawn(t, "blackash", t.Hero.Pos + new Vector2(250, 0), SpawnSource.Miniboss);
        if (pattern == "blazing_volley") ash.Hp = ash.MaxHp * .29f;
        for (int i = 0; i < 900 && BossWarningArt.Current(ash)?.Def.Id != pattern; i++) t.Step();
        Assert.Equal(pattern, BossWarningArt.Current(ash)?.Def.Id);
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
    public void Blackash_breaks_away_with_one_shot_if_the_hero_keeps_closing_the_gap(string pattern)
    {
        var t = World();
        var ash = Spawn(t, "blackash", t.Hero.Pos + new Vector2(250, 0), SpawnSource.Miniboss);
        if (pattern == "blazing_volley") ash.Hp = ash.MaxHp * .29f;
        for (int i = 0; i < 900 && BossWarningArt.Current(ash)?.Def.Id != pattern; i++) t.Step();
        Assert.Equal(pattern, BossWarningArt.Current(ash)?.Def.Id);
        var before = Rec(t).Projectiles.Count;
        for (int i = 0; i < 30 && ash.Action.Active; i++)
        {
            t.PlaceHero(ash.Pos - Vector2.UnitX * 62f);
            t.Step();
        }
        Assert.Equal(RetreatShot.EscapeStage, ash.Action.Stage);
        Assert.Equal(before, Rec(t).Projectiles.Count);
        var start = ash.Pos;
        for (int i = 0; i < 40 && ash.Action.Active; i++) t.Step();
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
            for (int i = 1; i <= 100 && Firing(); i++)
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
                for (int i = 0; i < 40 && ash.Action.Active; i++)
                {
                    t.PlaceHero(ash.Pos - Vector2.UnitX * 38f);
                    t.Step();
                }
                Assert.Equal(before, shots.Count);
                continue;
            }
            Assert.True(waves[0] > 11);
            for (int i = 1; i < waves.Count; i++) Assert.InRange(waves[i] - waves[i - 1], 10, 11);
            Assert.All(shots.Skip(before), p => Assert.True(Vector2.Distance(p.Pos, t.Hero.Pos) >= 48f));
        }
    }

    [Theory]
    [InlineData("rotfeast", "spit", 5)]
    [InlineData("rotfeast", "belly_spray", 8)]
    [InlineData("blackash", "piercing_shot", 1)]
    [InlineData("blackash", "volley", 15)]
    [InlineData("blackash", "fire_fan", 5)]
    [InlineData("blackash", "blazing_volley", 24)]
    public void Only_committed_shots_keep_the_warned_aim_on_lost_sight(string id, string pattern, int count)
    {
        foreach (bool hidden in new[] { false, true })
        {
            var t = World();
            // 사방 분사와 부채 분사는 각각 돌진보다 먼저 선택되는 거리에서 조준을 검증한다.
            float distance = pattern switch { "belly_spray" => 80, "spit" => 150, _ => 230 };
            var enemy = Spawn(t, id, t.Hero.Pos + new Vector2(distance, 0), SpawnSource.Miniboss);
            if (pattern == "blazing_volley") enemy.Hp = enemy.MaxHp * .29f;
            for (int i = 0; i < 900 && BossWarningArt.Current(enemy)?.Def.Id != pattern; i++) t.Step();
            Assert.Equal(pattern, BossWarningArt.Current(enemy)?.Def.Id);
            var marks = new List<BossMark>();
            BossWarningArt.Collect(t.World, enemy, marks);
            Assert.NotEmpty(marks);
            var shots = Rec(t).Projectiles;
            int before = shots.Count;
            bool committed = pattern is "spit" or "belly_spray" or "piercing_shot";
            var original = t.Hero.Pos - enemy.Pos;
            t.PlaceHero(enemy.Pos + new Vector2(0, hidden ? 335 : -160));
            t.Step(8);
            marks.Clear();
            BossWarningArt.Collect(t.World, enemy, marks);
            Assert.Equal(!hidden || committed, marks.Count > 0);
            for (int i = 0; i < 200 && enemy.Action.Active; i++) t.Step();
            Assert.False(enemy.Action.Active);
            Assert.Equal(!hidden, t.World.Visibility.IsClearlyVisible(enemy.Pos, enemy.BodyTop));
            Assert.Equal(hidden && !committed ? 0 : count, shots.Count - before);
            if (!committed) continue;
            var center = shots[before + (pattern == "spit" ? 2 : 0)];
            var expected = hidden ? original : new Vector2(0, -160);
            Assert.True(Vector2.Dot(center.Dir, Vector2.Normalize(expected)) > .999f);
            if (id == "rotfeast")
                Assert.Equal(expected.Length() * (pattern == "spit" ? 1 : .9f), center.Range, 2);
        }
    }

    [Theory]
    [InlineData("spit", 5)]
    [InlineData("belly_spray", 8)]
    public void Rotfeast_releases_at_the_last_warned_position_even_if_the_hero_dashes_behind_him(string pattern, int count)
    {
        var t = World();
        var rot = Spawn(t, "rotfeast", t.Hero.Pos + new Vector2(pattern == "spit" ? 150 : 80, 0), SpawnSource.Miniboss);
        for (int i = 0; i < 300 && BossWarningArt.Current(rot)?.Def.Id != pattern; i++) t.Step();
        var warning = BossWarningArt.Current(rot);
        Assert.Equal(pattern, warning?.Def.Id);
        var target = new Vector2(-135, -65);
        t.PlaceHero(rot.Pos + target);
        for (int i = 0; i < 75 && rot.Action.T < warning!.Def.Telegraph!.Time - .12f; i++) t.Step();
        var before = Rec(t).Projectiles.Count;
        var marks = new List<BossMark>();
        BossWarningArt.Collect(t.World, rot, marks);
        Assert.Equal(count, marks.Count);
        t.PlaceHero(rot.Pos - target);
        t.Step(18);
        var shots = Rec(t).Projectiles.Skip(before).ToArray();
        Assert.Equal(count, shots.Length);
        for (int i = 0; i < count; i++)
            Assert.True(Vector2.Dot(Vector2.Normalize(marks[i].To - marks[i].From), shots[i].Dir) > .999f);
        Assert.Equal(target.Length() * (count == 5 ? 1f : .9f), shots[count == 5 ? 2 : 0].Range, 2);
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
        Assert.InRange(locked.Tick - draw.Tick, 56, 58);
        Assert.InRange(t.World.Tick - locked.Tick, 2, 5);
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
    public void Blackash_does_not_lose_the_first_summon_when_frenzy_interrupts_it()
    {
        var t = World();
        var ash = Spawn(t, "blackash", t.Hero.Pos + new Vector2(240, 0), SpawnSource.Miniboss);
        ash.Hp = ash.MaxHp * .56f;
        t.Step(2);
        Assert.Equal("raise_60", BossWarningArt.Current(ash)?.Def.Id);
        ash.Hp = ash.MaxHp * .28f;
        for (int i = 0; i < 190 && Summoned(t, ash) < 8; i++) t.Step();
        Assert.Equal(8, Summoned(t, ash));
    }

    [Fact]
    public void Blackash_frenzy_fires_six_waves_of_four()
    {
        var t = World();
        var ash = Spawn(t, "blackash", t.Hero.Pos + new Vector2(250, 0), SpawnSource.Miniboss);
        ash.Hp = ash.MaxHp * .29f;
        t.Hero.Hp = t.Hero.MaxHp = 10000;
        var waves = 0;
        for (int i = 0; i < 900 && waves < 6; i++)
        {
            var before = Rec(t).Projectiles.Count;
            t.Step();
            if (Rec(t).Projectiles.Count - before == 4) waves++;
        }
        Assert.Equal(6, waves);
    }

    [Fact]
    public void Blackash_fire_fan_five_arrows_only_when_seen_clearly()
    {
        // 안 보이는 자리: 주인공 바로 위 300px(띠 안·거리 ≤ 340 이지만 몸 위 끝이 화면 위 밖 — 또렷이 보이지 않음) → 1초 동안 불화살 없음
        var hidden = World();
        Assert.True(hidden.World.Visibility.Enabled);
        var up = Spawn(hidden, "blackash", hidden.Hero.Pos + new Vector2(0f, -300f), SpawnSource.Miniboss);
        hidden.Step(60);
        Assert.False(hidden.World.Visibility.IsClearlyVisible(up.Pos, up.BodyTop));
        Assert.DoesNotContain(Rec(hidden).Projectiles, p => p.Def.Id == "pj_ash_arrow");
        Assert.DoesNotContain(Rec(hidden).Telegraphs, _ => true);               // 불비(clear_sight)도 없음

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

        // 패턴 정의가 겨누는 둘(불비·불화살 부채)에 clear_sight 를 단다 — 시야 조건 자체는 PatternAbility(SightWallTests·EnemyRulesTests 가 본다)
        var def = Defs.Enemies.Get("blackash");
        Assert.True(def.Patterns.Single(p => p.Id == "fire_fan").ClearSight);
        Assert.True(def.Patterns.Single(p => p.Id == "fire_rain").ClearSight);
        Assert.False(def.Patterns.Single(p => p.Id == "raise_60").ClearSight);
    }

    [Fact]
    public void Blackash_kites_inside_band_220_320()
    {
        var t = World();
        var ash = Spawn(t, "blackash", t.Hero.Pos + new Vector2(120f, 0f), SpawnSource.Miniboss);
        var far = Spawn(t, "blackash", t.Hero.Pos + new Vector2(-500f, 0f), SpawnSource.Miniboss);
        // 부채·불비(독점 행동) 사이사이 kite: 가까운 쪽은 띠 쪽으로 물러나고 먼 쪽은 다가온다(6초)
        t.Step(6 * 60);
        Assert.InRange(Vector2.Distance(ash.Pos, t.Hero.Pos), 200f, 340f);
        Assert.InRange(Vector2.Distance(far.Pos, t.Hero.Pos), 200f, 499f);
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
