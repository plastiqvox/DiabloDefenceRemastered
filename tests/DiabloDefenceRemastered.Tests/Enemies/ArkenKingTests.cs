using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Combat;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Core.Sim.Hazards;
using DiabloDefenceRemastered.Core.Sim.Projectiles;
using DiabloDefenceRemastered.Tests.Combat;
using DiabloDefenceRemastered.Tests.Sim;

namespace DiabloDefenceRemastered.Tests.Enemies;

/// <summary>
/// 아르켄(2026-12-29 새 패턴): 표의 숫자, 페이즈를 넘기는 차례, 보이는 지팡이·촉수·다리만 맞는가, 그리고 공격마다 피하는 길이 하나씩 있는가를 실제 <c>Data/enemies</c> 로 본다.
/// 피해량과 쉬는 시간은 난이도를 맞추며 바뀌므로 여기서 못 박지 않는다.
/// </summary>
public sealed class ArkenKingTests
{
    private const int Never = int.MaxValue / 2;

    public static TheoryData<ArkenMove> Everything() => [.. Enum.GetValues<ArkenMove>().Where(m => m != ArkenMove.None)];

    // 판정이 실제 투사체와 예고로 나가는 월드. 왕의 동작과 따로 도는 압박(호위·땅속의 촉수)은 부르는 시험에서만 켠다.
    private static (TestWorld T, Enemy King) Duel(Vector2 dir, float ground, int form = 0, bool pressed = false)
    {
        var t = new TestWorldBuilder().WithDefs(Wp4Data.Defs).WithModules(FakeArena.Modules(weapons: false))
            .WithSystem(SimPhase.Projectiles, new ProjectilesSystem()).WithSystem(SimPhase.Hazards, new HazardsSystem()).Build();
        t.World.Spawner = new CombatSpawner(t.World);
        t.World.Presentation.Enabled = true;
        t.Hero.Hp = t.Hero.MaxHp = 1e6f;
        var king = EnemyFactory.Create(t.World, Wp4Data.Defs.Enemies.Get("skeleton_king"), EnemyRank.Normal, [], t.Hero.Pos - Ahead(dir, ground), new SpawnContext(SpawnSource.Boss, EntityId.None));
        king.Life = LifeState.Active;
        king.Facing = dir;
        king.Hp = king.MaxHp * (form == 0 ? 1f : form == 1 ? .5f : .25f);
        king.Parts[0] = new PartSlot { Fired = true, Form = (byte)form, Seen = king.Hp, Start = king.Hp, Cooldown = 100f, NextJab = pressed ? 0 : Never, NextRise = pressed ? 0 : Never };
        t.Step();
        return (t, king);
    }

    /// <summary>땅에서 잰 거리만큼 떨어진 화면 자리.</summary>
    private static Vector2 Ahead(Vector2 dir, float ground) => dir * (ground / new Vector2(dir.X, dir.Y * FacingMath.IsoYScale).Length());

    private static float Far(TestWorld t, Enemy king) => ArkenBody.Near(t.Hero.Pos, king.Pos, king.Pos);

    private static void Do(Enemy king, ArkenMove move, Vector2 dir)
    {
        var action = ActionState.None;
        (action.PartIndex, action.Stage, action.Dir, action.From, action.Sub) = (0, (byte)move, dir, Vector2.UnitX, 1);   // 이어진 동작으로 적어 다른 공격으로 넘어가지 않게 한다
        king.Action = action;
        king.Facing = dir;
    }

    private static ArkenMove Now(Enemy king) => king.Action.Active ? (ArkenMove)king.Action.Stage : ArkenMove.None;

    /// <summary>그 동작을 끝까지 돌리며 맞은 때(동작의 초)를 모은다.</summary>
    private static List<float> Hits(TestWorld t, Enemy king, Action? each = null)
    {
        var hits = new List<float>();
        var move = king.Action.Stage;
        for (var i = 0; i < 600 && king.Action.Active && king.Action.Stage == move; i++)
        {
            each?.Invoke();
            float at = king.Action.T;
            t.Step();
            hits.AddRange(Enumerable.Repeat(at, Struck(t, king)));
        }
        return hits;
    }

    // 방금 틱에 왕이 준 피해의 수. 깨진 땅에서 일어난 호위가 때린 것은 빼고 센다.
    private static int Struck(TestWorld t, Enemy king) => t.World.Events.Current.HeroDamaged.AsSpan().ToArray().Count(d => d.Attacker == king.Id);

    private static CueEvent[] Cues(TestWorld t) => t.World.Presentation.Cues.AsSpan().ToArray();

    private static Enemy[] Guards(TestWorld t, Enemy king) => [.. t.World.Enemies.Items.ToArray().Where(e => e.IsAlive && e.Summoner == king.Id)];

    [Fact]
    public void Data_KeepsThreePhasesInOrder()
    {
        var def = Wp4Data.Defs.Enemies.Get("skeleton_king");
        Assert.Equal((82f, 30f, DefRank.Boss, false), (def.Speed, def.Radius!.Value, def.Rank, def.TimeScaling));
        Assert.Contains("knockback", def.Immunities);
        Assert.Contains("slow", def.Immunities);
        Assert.Equal("dt_boss", def.DropTable!.Id);
        Assert.Empty(def.Phases);      // 페이즈는 왕의 부품이 스스로 넘긴다
        Assert.Equal(1, EnemyKit.Build(def, 0, []).Count);
        var p = Assert.IsType<ArkenKingParams>(Assert.Single(def.Behaviors).Params);
        Assert.True(1f > p.Wake && p.Wake > p.Open && p.Open > p.Hold && p.Hold > 0f);
        Assert.Equal(0, p.Only);       // 시험용으로 한 공격만 남긴 채 내보내지 않는다
        Assert.NotNull(p.Guard);
    }

    [Theory]
    [MemberData(nameof(Everything))]
    public void Moves_AreFiniteAndLeaveAnOpening(ArkenMove move)
    {
        float length = ArkenBody.Length(move), last = 0f;
        Assert.InRange(length, .9f, 8f);
        foreach (var (on, off) in ArkenBody.Blows(move))
        {
            Assert.True(on < off && off < length, $"{move} {on}~{off}");
            Assert.True(on >= last - .5f);
            last = on;
        }
        for (var t = 0f; t <= length; t += World.Dt)
        {
            var way = ArkenBody.Way(move, t);
            Assert.True(float.IsFinite(way.X) && float.IsFinite(way.Y));
        }
        if (ArkenBody.Blows(move).Length > 0) Assert.True(length - ArkenBody.Open(move) > .5f, $"{move} 뒤에 때릴 틈이 없다");
        if (ArkenBody.SlamAt(move) is > 0f and var slam)
        {
            var (on, off) = ArkenBody.Blows(move)[ArkenBody.ChopOf(move)];
            Assert.InRange(slam, on, off + .1f);
        }
    }

    /// <summary>늘 노크로 시작하고, 가슴이 열리면 촉수 휘두르기, 갈비뼈가 벌어지면 덮치기를 먼저 보여 준다. 바뀌는 동안에는 다치지 않고 전환 대사는 한 번뿐이다.</summary>
    [Fact]
    public void Phases_ChangeInOrderAndOpenWithTheirOwnAttack()
    {
        var (t, king) = Duel(Vector2.UnitX, 90f);
        king.Parts[0].Cooldown = 0f;
        Assert.True(BossKit.StepUntil(t, () => king.Action.Active));
        Assert.Equal(ArkenMove.Knock, Now(king));

        int phases = 0;
        void Until(ArkenMove move, int max = 900) =>
            Assert.True(BossKit.StepUntil(t, () =>
            {
                phases += Cues(t).Count(c => c.Kind == CueKind.BossPhase);
                t.World.Presentation.Clear();
                return Now(king) == move;
            }, max), $"{move} 를 하지 않는다({Now(king)})");

        var p = ArkenParams();
        king.Hp = king.MaxHp * p.Wake - 1f;
        Assert.Equal(ArkenMove.Knock, Now(king));      // 하던 동작은 마친다
        Until(ArkenMove.Wake);
        Safe(ArkenBody.OpenAt);
        Until(ArkenMove.Lash);
        Assert.Equal(1, ArkenKing.Look(king).Form);

        king.Hp = king.MaxHp * p.Open - 1f;
        Until(ArkenMove.Opened);
        Safe(ArkenBody.RootedAt);
        Until(ArkenMove.Pounce);
        Assert.Equal(2, ArkenKing.Look(king).Form);

        king.Hp = king.MaxHp * p.Hold - 1f;
        Until(ArkenMove.Hold);
        Assert.Empty(Hits(t, king));                    // 제 가슴을 붙든 동안에는 공격하지 않는다
        Assert.True(BossKit.StepUntil(t, () => king.Action.Active));
        Assert.NotEqual(ArkenMove.Hold, Now(king));
        Assert.Equal(1, phases);

        void Safe(float until)
        {
            while (king.Action.T < until - .05f)
            {
                t.Step();
                Assert.True(king.InvulnUntilTick > t.World.Tick, $"{Now(king)} {king.Action.T:0.00}초에 다친다");
            }
        }
    }

    private static ArkenKingParams ArkenParams() => (ArkenKingParams)Wp4Data.Defs.Enemies.Get("skeleton_king").Behaviors[0].Params;

    /// <summary>어느 쪽을 보든 앞에 선 상대는 맞고, 한 타격에 두 번 맞지 않는다. 멀리 물러나 있으면 맞지 않는다.</summary>
    [Theory]
    [InlineData(ArkenMove.Cuts, 0)]
    [InlineData(ArkenMove.Cuts2, 1)]
    [InlineData(ArkenMove.Lash, 1)]
    [InlineData(ArkenMove.Twin, 1)]
    [InlineData(ArkenMove.Hook, 1)]
    [InlineData(ArkenMove.Smash, 2)]
    [InlineData(ArkenMove.Stab, 2)]
    [InlineData(ArkenMove.Maw, 2)]
    [InlineData(ArkenMove.Gyre, 2)]
    public void Blows_HitWhoStandsInFrontOnceEach_InEveryDirection(ArkenMove move, int form)
    {
        for (var column = 0; column < 8; column++)
        {
            var dir = FacingMath.FromColumn(column, 8);
            var (t, king) = Duel(dir, 80f, form);
            Do(king, move, dir);
            var hits = Hits(t, king);
            int most = ArkenBody.Blows(move).Length + (move is ArkenMove.Maw ? 1 : 0);
            Assert.True(hits.Count >= 1 && hits.Count <= most, $"{move} {column}쪽: {hits.Count}번");
            if (move == ArkenMove.Cuts) Assert.True(hits.Count >= 2, $"{move} {column}쪽: {hits.Count}번");

            var (away, other) = Duel(dir, 330f, form);      // 균열은 660px 까지 달린다
            Do(other, move, dir);
            Assert.Empty(Hits(away, other, () => away.PlaceHero(other.Pos + new Vector2(-dir.Y, dir.X) * 1000f)));
        }
    }

    /// <summary>치기 직전부터는 돌지 않는다. 고리가 빛난 뒤에 등 뒤로 돌아가면 셋째 판결을 비낀다.</summary>
    [Fact]
    public void Verdict_LocksItsDirectionBeforeItFalls()
    {
        foreach (var move in new[] { ArkenMove.Cuts, ArkenMove.CutsLate })
        {
            var (t, king) = Duel(Vector2.UnitX, 80f);
            Do(king, move, Vector2.UnitX);
            Vector2? locked = null;
            float from = ArkenBody.SlamAt(move) - ArkenBody.Glint;
            var hits = Hits(t, king, () =>
            {
                if (king.Action.T < from + World.Dt) return;
                locked ??= king.Action.Dir;
                Assert.Equal(locked.Value, king.Action.Dir);
                t.PlaceHero(king.Pos - Ahead(locked.Value, 90f));
            });
            Assert.NotNull(locked);
            Assert.All(hits, at => Assert.True(at < from));
        }
    }

    /// <summary>엇박은 셋째만 더 버틴다. 앞의 둘은 바른 박자와 같다.</summary>
    [Theory]
    [InlineData(ArkenMove.Cuts, ArkenMove.CutsLate, ArkenBody.Held)]
    [InlineData(ArkenMove.Cuts2, ArkenMove.Cuts2Late, ArkenBody.Held2)]
    public void Late_verdict_DelaysOnlyTheThird(ArkenMove plain, ArkenMove late, float held)
    {
        for (var n = 0; n < 2; n++) Assert.Equal(ArkenBody.Blows(plain)[n].On, ArkenBody.Blows(late)[n].On, 3);
        Assert.Equal(held, ArkenBody.SlamAt(late) - ArkenBody.SlamAt(plain), 3);
    }

    /// <summary>지팡이와 촉수는 벽을 넘지 못한다. 땅에서 솟는 것은 벽과 상관없다.</summary>
    [Fact]
    public void Walls_StopTheBodyButNotTheGround()
    {
        foreach (var (move, form, reaches) in new[] { (ArkenMove.Cuts, 0, false), (ArkenMove.Lash, 1, false), (ArkenMove.Stab, 2, false), (ArkenMove.Quake, 0, true), (ArkenMove.Knock, 0, true) })
        {
            var (t, king) = Duel(Vector2.UnitX, 80f, form);
            t.World.Nav = new WallNav(t.World.Nav, king.Pos.X + 50f);
            var stand = t.Hero.Pos;
            Do(king, move, Vector2.UnitX);
            var hits = Hits(t, king, () => t.PlaceHero(stand));
            Assert.True(hits.Count > 0 == reaches, $"{move}: {hits.Count}번");
        }
    }

    /// <summary>두드린 자리가 0.75초 뒤에 터진다. 서 있으면 셋 다 맞고, 걸어서 벗어나면 앞의 둘은 맞지 않는다.</summary>
    [Fact]
    public void Knock_BurstsWhereTheHeroStood()
    {
        var (t, king) = Duel(Vector2.UnitX, 200f);
        Do(king, ArkenMove.Knock, Vector2.UnitX);
        var stood = Hits(t, king);
        Assert.Equal(3, stood.Count);
        for (var k = 0; k < 3; k++) Assert.InRange(stood[k], ArkenBody.Knocks[k] + ArkenBody.Fuse - .05f, ArkenBody.Knocks[k] + ArkenBody.Fuse + .02f);

        (t, king) = Duel(Vector2.UnitX, 200f);
        Do(king, ArkenMove.Knock, Vector2.UnitX);
        var walked = Hits(t, king, () => t.PlaceHero(t.Hero.Pos + Vector2.UnitY * (66f * World.Dt)));
        Assert.DoesNotContain(walked, at => at < ArkenBody.Knocks[2]);
    }

    /// <summary>지진: 발밑에 있으면 첫 진동만, 그 바깥에 있으면 여진만 맞는다. 처음에 달아나 있다가 안으로 들어오면 둘 다 피한다.</summary>
    [Theory]
    [InlineData(60f, 60f, 1, 0)]
    [InlineData(150f, 150f, 0, 1)]
    [InlineData(150f, 60f, 0, 0)]
    [InlineData(60f, 150f, 1, 1)]
    [InlineData(250f, 250f, 0, 0)]
    public void Quake_ShakesTheInsideFirstThenOnlyTheOutside(float first, float then, int shock, int after)
    {
        for (var column = 0; column < 8; column++)
        {
            var dir = FacingMath.FromColumn(column, 8);
            var (t, king) = Duel(-dir, first);
            Do(king, ArkenMove.Quake, dir);
            float turn = ArkenBody.QuakeAt + .1f;
            var hits = Hits(t, king, () => t.PlaceHero(king.Pos - Ahead(dir, king.Action.T < turn ? first : then)));
            Assert.Equal((shock, after), (hits.Count(at => at < turn), hits.Count(at => at >= turn)));
        }
    }

    /// <summary>문빛은 다리 사이에 있으면 닿지 않고, 앞에 서 있으면 훑을 때마다 한 번씩 맞는다. 기둥 뒤로는 새지 않는다.</summary>
    [Fact]
    public void Shine_SweepsTwiceAndSparesWhoStandsUnderHim()
    {
        for (var column = 0; column < 8; column++)
        {
            var dir = FacingMath.FromColumn(column, 8);
            Assert.Equal(2, Swept(dir, 200f));
            Assert.Equal(0, Swept(dir, ArkenBody.ShineNear - 20f));
        }
        var (t, king) = Duel(Vector2.UnitX, 200f, 2);
        t.World.Nav = new WallNav(t.World.Nav, king.Pos.X + 60f);
        Do(king, ArkenMove.Shine, Vector2.UnitX);
        Assert.Empty(Hits(t, king));

        static int Swept(Vector2 dir, float far)
        {
            var (t, king) = Duel(dir, far, 2);
            Do(king, ArkenMove.Shine, dir);
            return Hits(t, king).Count;
        }
    }

    /// <summary>상대 양옆에서 솟은 문은 서 있으면 물리고, 벌어진 쪽인 왕에게로 걸어 나오면 놓친다. 다 닫히면 길을 막지 않는다.</summary>
    [Fact]
    public void Doors_CatchWhoStaysAndFreeWhoWalksTowardHim()
    {
        for (var column = 0; column < 8; column++)
        {
            var dir = FacingMath.FromColumn(column, 8);
            var (t, king) = Duel(dir, 260f);
            Do(king, ArkenMove.Doors, dir);
            Assert.InRange(Hits(t, king).Count, 1, 2);

            (t, king) = Duel(dir, 260f);
            Do(king, ArkenMove.Doors, dir);
            Assert.True(BossKit.StepUntil(t, () => ArkenKing.Court(king) is { Doors.Count: > 0 }));
            Assert.Empty(Hits(t, king, () => t.PlaceHero(t.Hero.Pos - dir * MathF.Min(148f * World.Dt, MathF.Max(0f, Far(t, king) - 70f)))));
            t.Step(120);
            Assert.Empty(ArkenKing.Court(king)!.Doors);
            Assert.Empty(t.World.Barriers);
        }
    }

    /// <summary>유령 호위대는 빈 통로에 선 상대를 지나친다. 통로는 늘 있고, 왕의 발밑까지는 들어오지 않는다.</summary>
    [Fact]
    public void Parade_LeavesALaneOpenInEachLine()
    {
        for (var column = 0; column < 8; column++)
        {
            var dir = FacingMath.FromColumn(column, 8);
            var (t, king) = Duel(dir, 260f);
            Do(king, ArkenMove.Parade, dir);
            Assert.InRange(Hits(t, king, () => { }).Count, 1, 2);

            (t, king) = Duel(dir, 260f);
            Do(king, ArkenMove.Parade, dir);
            var home = t.Hero.Pos;
            for (var i = 0; i < 400; i++)
            {
                // 지금 달려오는 줄의 빈 통로로 옮겨 선다
                if (ArkenKing.Court(king)?.Escorts.FirstOrDefault(e => e.Gone == 0) is { } line)
                {
                    Assert.Equal(ArkenBody.Lanes - 2, Enumerable.Range(0, ArkenBody.Lanes).Count(line.Full));
                    t.PlaceHero(line.Spot(ArkenBody.Near(home, line.At, line.At) < 1f ? 0f : 20f, ArkenKing.Aside(line.Gap + .5f)));
                }
                if (!king.Action.Active) king.Parts[0].Cooldown = 100f;      // 뒤따라 치러 오지 않게 한다
                t.Step();
                Assert.Equal(0, Struck(t, king));
            }
        }
    }

    /// <summary>빈틈에 쏟아부으면 촉수가 처져 다음 공격 한 번은 1페이즈의 것이 나온다. 때리지 않으면 촉수가 함께 친다.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Tendril_SkipsOneAnswerAfterBeingPunished(bool punished)
    {
        var (t, king) = Duel(Vector2.UnitX, 90f, 1);
        king.Hp = king.MaxHp * .55f;
        king.Parts[0].Counter = (1 << (int)ArkenMove.Guard) << 8;      // 첫 공격은 이미 보여 줬다
        Do(king, ArkenMove.Lash, Vector2.UnitX);
        Assert.True(BossKit.StepUntil(t, () => king.Action.T > ArkenBody.Open(ArkenMove.Lash) + .1f));
        if (punished) king.Hp -= king.MaxHp * (ArkenParams().Limp + .005f);
        t.Step();
        Assert.Equal(punished, ArkenKing.Look(king).Limp);
        Assert.True(BossKit.StepUntil(t, () => king.Action.Active && Now(king) != ArkenMove.Lash));
        Assert.Equal(punished, Now(king) < ArkenMove.Lash && Now(king) != ArkenMove.Hook && Now(king) != ArkenMove.Twin);
        Assert.False(ArkenKing.Look(king).Limp);
    }

    /// <summary>호위는 정해 둔 수를 넘지 않고, 왕이 내려찍은 자리에 있으면 제 호위도 부서진다. 남의 부하는 그대로다.</summary>
    [Fact]
    public void Guards_KeepRisingUnderTheirCapAndBreakUnderHisStaff()
    {
        var (t, king) = Duel(Vector2.UnitX, 120f, pressed: true);
        king.Parts[0].Cooldown = 0f;
        int cap = ArkenParams().Guard!.AliveCap, most = 0;
        for (var i = 0; i < 60 * 40; i++)
        {
            t.Step();
            t.Hero.Hp = t.Hero.MaxHp;
            most = Math.Max(most, Guards(t, king).Length);
        }
        Assert.InRange(most, 3, cap);

        (t, king) = Duel(Vector2.UnitX, 80f);
        var mine = Wp4Defs.Spawn(t, "skeleton", king.Pos + new Vector2(70f, 0f));
        var other = Wp4Defs.Spawn(t, "skeleton", king.Pos + new Vector2(70f, 4f));
        mine.Summoner = king.Id;
        mine.Hp = mine.MaxHp = other.Hp = other.MaxHp = 1e6f;
        Do(king, ArkenMove.Seal, Vector2.UnitX);
        Assert.True(BossKit.StepUntil(t, () =>
        {
            if (mine.IsAlive) mine.Pos = mine.PrevPos = king.Pos + new Vector2(70f, 0f);
            other.Pos = other.PrevPos = king.Pos + new Vector2(70f, 4f);
            return king.Action.T > ArkenBody.SealAt + .05f;
        }));
        Assert.Empty(Guards(t, king));
        Assert.Contains(other, t.World.Enemies.Items.ToArray());
    }

    /// <summary>땅속으로 다니는 동안에는 숨어 있고 다치지 않는다. 상대 곁에서 솟아 판결로 잇는다.</summary>
    [Fact]
    public void Sink_ComesUpBesideTheHeroAndStrikes()
    {
        var (t, king) = Duel(Vector2.UnitX, 380f, 1);
        Do(king, ArkenMove.Sink, Vector2.UnitX);
        Assert.True(BossKit.StepUntil(t, () => king.Life == LifeState.Emerging, 120));
        var at = king.Pos;
        Assert.InRange(ArkenBody.Near(at, t.Hero.Pos, t.Hero.Pos), 80f, 140f);
        Assert.True(king.InvulnUntilTick >= king.WakeTick);
        Assert.True(BossKit.StepUntil(t, () => ArkenBody.Cuts(Now(king)), 240));
        Assert.Equal(LifeState.Active, king.Life);
        Assert.InRange(ArkenBody.Near(king.Pos, at, at), 0f, 20f);
    }

    /// <summary>몸이 바뀌거나 쓰러지면 땅속의 촉수와 문, 유령, 날아가던 균열을 거둔다. 남의 예고는 건드리지 않는다.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Changing_OrDying_CancelsOnlyWhatHeStarted(bool dies)
    {
        var (t, king) = Duel(Vector2.UnitX, 240f, 1, pressed: true);
        var other = t.World.Telegraphs.Add();
        (other.Faction, other.Owner) = (Faction.Enemy, EntityId.None);
        other.TimeLeft = other.Duration = 60f;
        Do(king, ArkenMove.Doors2, Vector2.UnitX);
        Assert.True(BossKit.StepUntil(t, () => ArkenKing.Court(king) is { Doors.Count: > 0 } && t.World.Telegraphs.Items.ToArray().Any(m => m.Sprout && m.Owner == king.Id), 1200, () =>
        {
            if (!king.Action.Active) Do(king, ArkenMove.Doors2, Vector2.UnitX);
        }));
        if (dies)
        {
            king.Dead = true;
            king.KillCause = KillCause.Damage;
        }
        else
        {
            king.Hp = king.MaxHp * .2f;
            king.Action = ActionState.None;
        }
        t.Step(2);
        Assert.DoesNotContain(t.World.Telegraphs.Items.ToArray(), m => m.Owner == king.Id);
        if (!dies)
        {
            Assert.Contains(other, t.World.Telegraphs.Items.ToArray());
            Assert.Equal(ArkenMove.Opened, Now(king));
            Assert.Empty(ArkenKing.Court(king)!.Doors);
        }
        Assert.Empty(t.World.Barriers);
    }

    /// <summary>사람 몸으로는 걸어서 따라오고, 뼈 다리로는 뛰는 주인공보다 빠르다.</summary>
    [Theory]
    [InlineData(0, 0f, 148f)]
    [InlineData(1, 0f, 148f)]
    [InlineData(2, 148f, 260f)]
    public void Walk_OutrunsTheHeroOnlyOnBoneLegs(int form, float slower, float faster)
    {
        for (var column = 0; column < 8; column++)
        {
            var (t, king) = Duel(FacingMath.FromColumn(column, 8), 420f, form);
            t.Step(20);
            var from = king.Pos;
            t.Step(30);
            Assert.False(king.Action.Active);
            Assert.InRange(Vector2.Distance(from, king.Pos) / (30 * World.Dt), slower + 1f, faster);
        }
    }

    /// <summary>걸어 다니는 상대와 오래 싸우면 그 페이즈의 공격을 고루 쓰고, 같은 공격을 거듭하지 않는다.</summary>
    [Theory]
    [InlineData(0, new[] { ArkenMove.Cuts, ArkenMove.Parade, ArkenMove.Seal, ArkenMove.Knock, ArkenMove.Quake, ArkenMove.Doors })]
    [InlineData(1, new[] { ArkenMove.Cuts2, ArkenMove.Parade2, ArkenMove.Seal2, ArkenMove.Knock2, ArkenMove.Doors2, ArkenMove.Hook, ArkenMove.Twin, ArkenMove.Lash })]
    [InlineData(2, new[] { ArkenMove.Smash, ArkenMove.Stab, ArkenMove.Pounce, ArkenMove.Grasp, ArkenMove.Shine, ArkenMove.Maw, ArkenMove.Gyre })]
    public void EveryAttackIsUsed(int form, ArkenMove[] expected)
    {
        var used = new Dictionary<ArkenMove, int>();
        var (t, king) = Duel(Vector2.UnitX, 120f, form);
        king.Parts[0].Cooldown = 0f;
        var home = t.Hero.Pos;
        var was = ArkenMove.None;
        float time = 0f;
        for (var i = 0; i < 60 * 240; i++)
        {
            // 다가섰다 물러났다 하며 둘레를 돈다
            float turn = i * World.Dt * .35f, far = 80f + 180f * (.5f + .5f * MathF.Sin(i * World.Dt * .23f));
            var want = king.Pos + new Vector2(MathF.Cos(turn), MathF.Sin(turn) * .5f) * far - t.Hero.Pos;
            if (want.Length() > 1f) t.PlaceHero(t.Hero.Pos + want / want.Length() * MathF.Min(want.Length(), 148f * World.Dt));
            if (Vector2.Distance(t.Hero.Pos, home) > 900f)
            {
                var back = home - t.Hero.Pos;
                t.PlaceHero(t.Hero.Pos + back);
                king.Pos = king.PrevPos = king.Pos + back;
            }
            t.Step();
            t.Hero.Hp = t.Hero.MaxHp;
            Assert.True(float.IsFinite(king.Pos.X) && float.IsFinite(king.Pos.Y) && float.IsFinite(king.Action.Dir.X));
            var now = Now(king);
            if (now != ArkenMove.None && (now != was || king.Action.T < time)) used[now] = used.GetValueOrDefault(now) + 1;
            (was, time) = (now, king.Action.T);
        }
        int all = used.Values.Sum();
        Assert.All(expected, m => Assert.True(used.ContainsKey(m), $"{m} 를 쓰지 않는다: {string.Join(' ', used)}"));
        Assert.All(used, u => Assert.True(u.Value < all * .45f, $"{u.Key} 만 쓴다: {string.Join(' ', used)}"));
    }
}
