using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Nav;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Tests.Sim;
using static DiabloDefenceRemastered.Tests.Enemies.BossKit;
using static DiabloDefenceRemastered.Tests.Enemies.Wp4Defs;

namespace DiabloDefenceRemastered.Tests.Enemies;

/// <summary>
/// 돌진 몸통(설계서 6.20 ⑦, 기획 8.3 V19·9.5): <c>charge</c> 가 달리는 동안 공격 클립을 반복, 지나간 길 판정(한 틱에 건너뛴 주인공도 맞음·돌진 하나에 한 번),
/// <c>dash</c> 연속 3번과 다시 노림, 꼬리 탄 48px 마다 양옆, 끝 내려찍기(줄 예고 시작 때 끝 자리 원 예고 + 폭발).
/// </summary>
public sealed class DashBodyTests
{
    private static readonly TelegraphDef Tel = new() { Effect = DefRef<EffectDef>.To(new EffectDef { Id = "fx_t_line" }), Time = 0.5f };

    private static (TestWorld T, Enemy Boss) DashWorld(DashParams p, Vector2 offset, float telegraph = 0.5f)
    {
        var def = Single("dasher", Pattern("dash", Line(telegraph), A("dash", p)));
        var t = World(Defs([def]));
        return (t, SpawnBoss(t, "dasher", t.Hero.Pos + offset));
    }

    [Fact]
    public void Dash_turns_during_the_opening_then_commits_to_the_updated_line()
    {
        var (t, boss) = DashWorld(new DashParams { Speed = 345, Time = .65f, TurnDegrees = 24, Damage = 22 },
            new Vector2(190f, 0f));
        Assert.True(StepUntil(t, () => boss.Action.Stage == 1));
        var start = boss.Action.Dir;
        var hero = t.Hero.Pos;
        t.PlaceHero(hero + new Vector2(0, 115));
        t.Step(16);
        var heading = boss.Action.Dir;
        Assert.InRange(Between(start, heading), 19.6f, 19.8f);
        Assert.True(heading.Y > 0);
        var marks = new List<BossMark>();
        BossWarningArt.Collect(t.World, boss, marks);
        var line = Assert.Single(marks);
        Assert.InRange(Between(line.To - line.From, heading), 0f, .1f);
        Assert.InRange(Vector2.Distance(line.From, line.To), 131f, 133f);
        t.Step(4);
        heading = boss.Action.Dir;
        Assert.InRange(Between(start, heading), 23.9f, 24.1f);
        t.PlaceHero(hero - new Vector2(0, 65));
        t.Step(12);
        Assert.Equal(heading, boss.Action.Dir);
    }

    [Fact]
    public void Ghoul_steers_toward_an_early_sidestep_but_does_not_turn_around()
    {
        var t = World(Wp4Data.Defs);
        var e = Spawn(t, "ghoul", t.Hero.Pos + new Vector2(190, 0));
        Assert.True(StepUntil(t, () => e.Action.Active && e.Action.Stage == 1, 120));
        var start = e.Action.Dir;
        t.PlaceHero(t.Hero.Pos - new Vector2(0, 85));
        t.Step(12);
        var heading = e.Action.Dir;
        Assert.InRange(Between(start, heading), 10.3f, 10.5f);
        Assert.True(heading.Y < 0);
        t.PlaceHero(e.Pos - heading * 90);
        t.Step(10);
        Assert.Equal(heading, e.Action.Dir);
    }

    [Fact]
    public void Dash_tracks_a_mid_run_sidestep_but_leaves_the_final_quarter_straight()
    {
        var (t, boss) = DashWorld(new DashParams { Speed = 400, Time = .6f, TurnDegrees = 30, Overrun = 96 },
            new Vector2(304, 0));
        Assert.True(StepUntil(t, () => boss.Action.Stage == 1));
        var dir = boss.Action.Dir;
        var original = t.Hero.Pos;
        t.Step(30);
        t.PlaceHero(original + Vector2.UnitY * 100);
        t.Step(6);
        Assert.InRange(Between(dir, boss.Action.Dir), 9.9f, 10.1f);
        t.PlaceHero(boss.Pos + boss.Action.Dir * 240);
        t.Step(9);
        var locked = boss.Action.Dir;
        t.PlaceHero(boss.Pos + locked * 200 - Vector2.UnitY * 100);
        t.Step(12);
        Assert.Equal(locked, boss.Action.Dir);
        Assert.True(StepUntil(t, () => !boss.Action.Active));
        Assert.Equal(100, t.Hero.Hp);
    }

    [Theory]
    [InlineData("ghoul")]
    [InlineData("rotfeast")]
    [InlineData("skeleton_king")]
    public void Same_sidestep_is_caught_early_but_escapes_just_before_contact(string id)
    {
        foreach (bool late in new[] { false, true })
        {
            var t = World(Wp4Data.Defs);
            var enemy = Spawn(t, id, t.Hero.Pos + Vector2.UnitX * 250);
            enemy.Life = LifeState.Active;
            Assert.True(StepUntil(t, () => enemy.Action.DashLength > 0 && enemy.Intent.Kind == MoveKind.Straight, 180));
            if (late)
                Assert.True(StepUntil(t, () => Vector2.Distance(enemy.Pos, t.Hero.Pos) <= 72f, 60));
            Assert.False(enemy.Action.Hit);
            t.PlaceHero(t.Hero.Pos + Vector2.UnitY * 72);
            Assert.True(StepUntil(t, () => enemy.Intent.Kind != MoveKind.Straight, 90));
            Assert.Equal(!late, t.Hero.Hp < t.Hero.MaxHp);
        }
    }

    [Theory]
    [InlineData("ghoul", 250, 80)]
    [InlineData("rotfeast", 230, 88)]
    [InlineData("skeleton_king", 280, 96)]
    public void Charge_crosses_the_hero_without_pushing_or_stopping_in_real_collision(string id, int range, int overrun)
    {
        var modules = new ModuleContext();
        new NavModule().Register(modules);
        new EnemyModule().Register(modules);
        var damage = new FakeDamage();
        var t = new TestWorldBuilder().WithDefs(Wp4Data.Defs).WithModules(modules)
            .WithSystem(SimPhase.DamageResolve, damage).Build();
        t.World.Spawner = new RecordingSpawner(t.World);
        var hero = t.Hero.Pos;
        var enemy = Spawn(t, id, hero + Vector2.UnitX * range);
        enemy.Life = LifeState.Active;
        Assert.True(StepUntil(t, () => enemy.Action.DashLength > 0, 120));
        var line = Assert.Single(Spawner(t).Telegraphs, m => m.Shape == TelegraphShape.Line);
        var heading = Vector2.Normalize(hero - line.Pos);
        Assert.InRange(Vector2.Distance(line.End, hero + heading * overrun), 0, .1f);
        Assert.True(StepUntil(t, () => enemy.Intent.Kind == MoveKind.Straight, 120));
        Assert.InRange(Vector2.Distance(line.Pos, enemy.PrevPos), 0, .1f);
        for (int i = 0; i < 120 && enemy.Intent.Kind == MoveKind.Straight; i++)
        {
            t.Step();
            Assert.Equal(hero, t.Hero.Pos);
        }
        Assert.Equal(1, damage.HeroHits);
        Assert.InRange(Vector2.Distance(line.End, enemy.Pos), 0, 1f);
        // 후딜이 없는 아르켄은 정지 직후 추격을 재개할 수 있다.
        Assert.InRange(enemy.Vel.Length(), 0, enemy.MoveSpeed);
    }

    [Fact]
    public void Chain_replans_each_leg_once_and_resets_the_turn_budget()
    {
        var (t, boss) = DashWorld(new DashParams { Speed = 490, Time = .47f, Overrun = 96, TurnDegrees = 34, Chain = 2 },
            new Vector2(250, 0));
        Assert.True(StepUntil(t, () => boss.Action.Stage == 1));
        Assert.Equal(346f, boss.Action.DashLength);
        t.PlaceHero(t.Hero.Pos + Vector2.UnitY * 290);
        Assert.True(StepUntil(t, () => boss.Action.Count == 1));
        var length = Vector2.Distance(boss.Pos, t.Hero.Pos) + 96f;
        var next = Spawner(t).Telegraphs.Last(x => x.Shape == TelegraphShape.Line);
        Assert.Equal(length, Vector2.Distance(next.Pos, next.End), 2);
        t.PlaceHero(t.Hero.Pos + Vector2.UnitY * 50);
        Assert.True(StepUntil(t, () => boss.Action.Sub == 1));
        Assert.Equal(length, boss.Action.DashLength);
        Assert.Equal(34f, boss.Action.DashTurnLeft);
    }

    [Fact]
    public void Charge_LoopsAttackClip()
    {
        var ghoul = Enemy("ghoulish", B("charge", new ChargeParams { Telegraph = Tel, Speed = 280f, Time = 1.0f, Damage = 10f, RangeBand = [0f, 260f], Cooldown = 30f }));
        var t = World(Defs([ghoul]));
        var e = Spawn(t, "ghoulish", t.Hero.Pos + new Vector2(0f, -200f));
        Assert.True(StepUntil(t, () => e.Action.Active && e.Action.Stage == 1, 120), "돌진에 들어가지 않았다");
        Assert.Equal(ClipKind.Attack, e.Anim.Clip);
        Assert.True(e.Anim.Loop);
        var looped = false;
        var last = e.Anim.Time;
        for (var i = 0; i < 50 && e.Action.Stage == 1; i++)                     // 공격 클립 0.48s 보다 길게 달림 — 처음으로 돌아가며 반복
        {
            t.Step();
            if (e.Anim.Time < last) looped = true;
            last = e.Anim.Time;
            if (e.Action.Stage == 1) Assert.Equal(ClipKind.Attack, e.Anim.Clip);
        }
        Assert.True(looped, "공격 클립이 반복되지 않았다");
    }

    [Fact]
    public void Sweep_HitsHeroSkippedInOneTick()
    {
        // 6000px/s = 틱 100px: 보스 자리 250 → 150 → 50 → −50(주인공 기준) — 어느 틱 자리도 닿는 거리(30 + 14 + 4 = 48) 안이 아니지만 지나간 길이 주인공을 지난다
        var (t, boss) = DashWorld(new DashParams { Speed = 6000f, Time = 0.1f, Damage = 25f }, new Vector2(250f, 0f));
        var hp = t.Hero.Hp;
        Assert.True(StepUntil(t, () => boss.Action.Active && boss.Action.Stage == 1, 120));
        var touched = false;
        for (var i = 0; i < 20 && boss.Action.Active; i++)
        {
            t.Step();
            touched |= Vector2.Distance(boss.Pos, t.Hero.Pos) <= boss.Radius + t.Hero.Radius + 4f;
        }
        Assert.False(touched, "시험 전제: 어느 틱 자리도 닿지 않아야 한다");
        Assert.Equal(hp - 25f, t.Hero.Hp);
    }

    [Fact]
    public void HitsOncePerDash()
    {
        // 느린 돌진(100px/s, 2s)이 주인공을 지나는 동안 여러 틱 겹쳐도 한 번만
        var (t, boss) = DashWorld(new DashParams { Speed = 100f, Time = 2f, Damage = 25f }, new Vector2(80f, 0f));
        Assert.True(StepUntil(t, () => boss.Action.Active && boss.Action.Stage == 1, 120));
        Assert.True(StepUntil(t, () => !boss.Action.Active, 300));
        Assert.Equal(75f, t.Hero.Hp);
    }

    [Fact]
    public void Chain3_Reaims()
    {
        var p = new DashParams { Speed = 400f, Time = 0.3f, Damage = 25f, Chain = 3, ChainPause = 0.45f, Reaim = true };
        var (t, boss) = DashWorld(p, new Vector2(400f, 0f));
        var rec = Spawner(t);
        Assert.True(StepUntil(t, () => boss.Action.Active && boss.Action.Stage == 1, 120));
        Assert.Equal(1, rec.Telegraphs.Count(x => x.Shape == TelegraphShape.Line));
        t.Hero.Pos += new Vector2(0f, 160f);                                     // 첫 돌진 중에 주인공이 비킴
        Assert.True(StepUntil(t, () => boss.Action.Count == 1, 60));
        Assert.Equal(0, boss.Action.Sub);                                        // 서서 줄 예고
        var line2 = rec.Telegraphs.Last(x => x.Shape == TelegraphShape.Line);
        Assert.True(Between(line2.End - line2.Pos, t.Hero.Pos - boss.Pos) < 1f, "둘째 돌진이 주인공을 다시 노리지 않았다");
        Assert.Equal(0.45f, line2.Time);
        Assert.InRange(Vector2.Distance(line2.Pos, line2.End), 119f, 121f);       // 길이 = 속도 × 시간
        Assert.Equal(boss.Radius, line2.Size);                                   // 반폭 = 몸 반경(폭 = 몸 지름)
        Assert.True(StepUntil(t, () => !boss.Action.Active, 200));
        Assert.Equal(3, rec.Telegraphs.Count(x => x.Shape == TelegraphShape.Line));
    }

    [Fact]
    public void Tail_Every48BothSides()
    {
        var tail = new DashTailParams { Projectile = DefRef<ProjectileDef>.To(Orb), Every = 48f, Speed = 70f, Damage = 12f, Range = 240f };
        var (t, boss) = DashWorld(new DashParams { Speed = 300f, Time = 1f, Damage = 25f, Tail = tail }, new Vector2(420f, 0f));
        var rec = Spawner(t);
        Assert.True(StepUntil(t, () => boss.Action.Active && boss.Action.Stage == 1, 120));
        var dir = boss.Action.Dir;
        Assert.True(StepUntil(t, () => !boss.Action.Active, 200));
        var shots = rec.Projectiles;
        Assert.InRange(shots.Count / 2, 5, 6);                                    // 300px / 48
        Assert.Equal(0, shots.Count % 2);
        for (var i = 0; i < shots.Count; i += 2)
        {
            var (a, b) = (shots[i], shots[i + 1]);
            Assert.Equal(a.Pos, b.Pos);
            Assert.InRange(Vector2.Dot(a.Dir, dir), -0.01f, 0.01f);              // 돌진 방향 ±90°
            Assert.InRange(Vector2.Dot(a.Dir, b.Dir), -1.01f, -0.99f);
            Assert.Equal((70f, 12, 240f), (a.Speed, a.Damage, a.Range));
            if (i >= 2) Assert.True(Vector2.Distance(a.Pos, shots[i - 2].Pos) >= 48f);
        }
    }

    [Fact]
    public void DashPreview_LocksDirectionAndOnlyReturnsDuringChainPause()
    {
        var (t, boss) = DashWorld(new DashParams { Chain = 2, Speed = 420f, Time = 0.5f }, new Vector2(300f, 0f));
        Assert.True(StepUntil(t, () => boss.Action.Active));
        var marks = new List<BossMark>();
        var dir = boss.Action.Dir;
        t.Hero.Pos += new Vector2(0f, 160f);
        BossWarningArt.Collect(t.World, boss, marks);
        var first = Assert.Single(marks);
        Assert.Equal(BossMarkKind.Dash, first.Kind);
        Assert.Equal(boss.Pos + dir * 210f, first.To);
        Assert.Equal(boss.Radius + t.Hero.Radius + DashBody.Slack, first.Size);
        marks.Clear();
        Assert.True(StepUntil(t, () => boss.Action.Stage == 1));
        BossWarningArt.Collect(t.World, boss, marks);
        Assert.Empty(marks);
        Assert.True(StepUntil(t, () => boss.Action.Count == 1));
        BossWarningArt.Collect(t.World, boss, marks);
        var next = Assert.Single(marks);
        Assert.True(Between(next.To - next.From, t.Hero.Pos - boss.Pos) < 0.1f);
        boss.Dead = true;
        marks.Clear();
        BossWarningArt.Collect(t.World, boss, marks);
        Assert.Empty(marks);
    }

    [Fact]
    public void EndSlam_TelegraphThenBlastAtMark()
    {
        var slam = new DashEndSlamParams { Radius = 70f, Damage = 20f };
        var (t, boss) = DashWorld(new DashParams { Speed = 420f, Time = 0.5f, Damage = 25f, EndSlam = slam }, new Vector2(300f, 0f), telegraph: 0.6f);
        var rec = Spawner(t);
        var start = boss.Pos;
        Assert.True(StepUntil(t, () => rec.Telegraphs.Count > 0, 30));
        // 줄 예고가 시작되는 틱에 끝 자리 원 예고(같은 틱) — 폭발을 싣고, 시간 = 남은 줄 0.6 + 돌진 0.5 + 0.15
        var circle = Assert.Single(rec.Telegraphs, x => x.Shape == TelegraphShape.Circle);
        var line = Assert.Single(rec.Telegraphs, x => x.Shape == TelegraphShape.Line);
        var mark = start + Vector2.Normalize(line.End - line.Pos) * 210f;
        Assert.InRange(Vector2.Distance(circle.Pos, mark), 0f, 4.5f);              // Throw 4px 걸음
        Assert.Equal(70f, circle.Size);
        Assert.Equal(1.25f, circle.Time, 3);
        Assert.Equal((70f, 20), (circle.Blast.Radius, circle.Blast.Damage));
        Assert.InRange(Vector2.Distance(line.End, mark), 0f, 4.5f);              // 줄 길이 = 속도 × 시간
        Assert.True(StepUntil(t, () => !boss.Action.Active, 200));
        Assert.InRange(Vector2.Distance(boss.Pos, mark), 0f, 12f);                // 막히지 않으면 원 자리에서 멈춤
    }
}
