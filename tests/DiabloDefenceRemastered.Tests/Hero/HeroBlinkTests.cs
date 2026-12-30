using DiabloDefenceRemastered.Core.Data.Loading;
using DiabloDefenceRemastered.Core.Dev;
using DiabloDefenceRemastered.Core.Modules;
using DiabloDefenceRemastered.Core.Nav;
using DiabloDefenceRemastered.Core.Sim.Heroes;
using DiabloDefenceRemastered.Core.Sim.Progression;
using DiabloDefenceRemastered.Tests.Combat;
using DiabloDefenceRemastered.Tests.Data;
using DiabloDefenceRemastered.Tests.Shops;
using static DiabloDefenceRemastered.Tests.Heroes.BlinkKit;

namespace DiabloDefenceRemastered.Tests.Heroes;

/// <summary>달리기·회피 대시의 자원, 이동 경로, 무적과 시점 검증.</summary>
public sealed class HeroBlinkTests
{
    private static readonly Vector2 Right = new(1f, 0f);

    private static void PressAndRun(TestWorld t, Vector2 move)
    {
        t.AppTick(Blink(move));
        for (var i = 1; i < 18; i++) t.AppTick();
    }

    [Theory]
    [InlineData(5f, 3)]
    [InlineData(25f, 5)]
    [InlineData(60f, 8)]
    public void SpellCost_ClampedAndReserved(float mana, int cost)
    {
        var t = World();
        Assert.Equal(cost, HeroBlink.SpendForCast(t.World, mana));
        Assert.Equal(100 - cost, t.Hero.Stamina);
        t.Hero.Stamina = 31.5f;
        Assert.Equal(1.5f, HeroBlink.SpendForCast(t.World, mana));
        t.AppTick(Blink(Right));
        Assert.True(t.Hero.DashTime > 0f);
        Assert.Equal(0, t.Hero.Stamina);
    }

    [Fact]
    public void ZombieGrabSlowsWalkingAndOnlySuccessfulDashBreaksIt()
    {
        var t = World();
        t.AppTick(Walk(Right));
        float normal = t.Hero.MoveSpeed;
        Assert.True(normal > 0);
        t.Hero.GrabTime = 1.1f;
        t.AppTick(Walk(Right));
        Assert.Equal(normal * .6f, t.Hero.MoveSpeed, 3);
        t.Hero.Stamina = 0;
        t.AppTick(Blink(Right));
        Assert.True(t.Hero.GrabTime > 0f);
        t.Hero.Stamina = 100;
        t.AppTick(Blink(Right));
        Assert.True(t.Hero.DashTime > 0f);
        Assert.Equal(0f, t.Hero.GrabTime);
    }

    [Fact]
    public void DashMovesImmediatelyAndSlowsDown()
    {
        var t = World();
        var start = t.Hero.Pos;
        t.AppTick(Blink(Right));
        Assert.InRange(t.Hero.Pos.X - start.X, 1f, 20f);
        Assert.Equal(start, t.Hero.PrevPos);
        Assert.Equal(70f, t.Hero.Stamina);
        Assert.Equal(1, t.World.RunStats.Blinks);
        Assert.Single(ShopKit.Cues(t.World, CueKind.Blink));
        Assert.Equal(0, t.World.Presentation.Effects.Count);
        var speed = t.Hero.Vel.X;
        for (var i = 1; i < 18; i++)
        {
            t.AppTick(Walk(-Right));
            Assert.Equal(Right, t.Hero.Facing);
            Assert.InRange(t.Hero.Vel.X, 0f, speed);
            speed = t.Hero.Vel.X;
        }
        Assert.Equal(start.X + 160f, t.Hero.Pos.X, 2);
        Assert.Equal(start.Y, t.Hero.Pos.Y);
        t.AppTick(Walk(-Right));
        Assert.Equal(-Right, t.Hero.Facing);
    }

    [Fact]
    public void NoInput_UsesFacing()
    {
        var t = World();
        var start = t.Hero.Pos;
        t.Hero.Facing = -Vector2.UnitY;
        PressAndRun(t, Vector2.Zero);
        Assert.Equal(start.Y - 160f, t.Hero.Pos.Y, 2);
    }

    [Fact]
    public void DistanceAndInvulnRespectStatsAndLimits()
    {
        var t = World();
        var rules = t.World.Defs.Rules.Hero!.Blink!;
        var start = t.Hero.Pos;
        t.Hero.Stats[StatKey.BlinkDistance] = 24f;
        t.Hero.Stats[StatKey.BlinkInvuln] = 0.05f;
        Assert.Equal(0.25f, HeroBlink.InvulnTime(t.Hero, rules), 4);
        PressAndRun(t, Right);
        Assert.Equal(start.X + 184f, t.Hero.Pos.X, 2);
        t.Hero.Stats[StatKey.BlinkDistance] = -1000f;
        t.Hero.Stats[StatKey.BlinkInvuln] = -1f;
        Assert.Equal(rules.MinDistance, HeroBlink.Distance(t.Hero, rules));
        Assert.Equal(0f, HeroBlink.InvulnTime(t.Hero, rules));
    }

    [Fact]
    public void StopsBeforeWall()
    {
        // 벽 x = 시작 + 100: 4px 마다 clearance ≥ 몸 반경 14 인 마지막 자리 = 시작 + 84
        var t = World(nav: w => new WallXNav(w.Nav, w.MapSize.X * 0.5f + 100f));
        var start = t.Hero.Pos;
        PressAndRun(t, Right);
        Assert.Equal(start.X + 84f, t.Hero.Pos.X, 2);
        Assert.True(t.World.Nav.Clearance(t.Hero.Pos) >= t.Hero.Radius);
    }

    /// <summary>얇은 벽도 통과하지 않는다. 걸어서 돌아갈 수 있는지와 무관하다.</summary>
    [Fact]
    public void ThinWall_StopsOnBothSidesOfNavigationRule()
    {
        var t = World(nav: w => new ThinWallNav(w.Nav, w.MapSize.X * 0.5f + 60f, 24f, sealedBeyond: false));
        var start = t.Hero.Pos;
        PressAndRun(t, Right);
        Assert.Equal(start.X + 44f, t.Hero.Pos.X, 2);

        var s = World(nav: w => new ThinWallNav(w.Nav, w.MapSize.X * 0.5f + 60f, 24f, sealedBeyond: true));
        var start2 = s.Hero.Pos;
        PressAndRun(s, Right);
        Assert.Equal(start2.X + 44f, s.Hero.Pos.X, 2);                // 벽 x = +60, 몸 반경 14 → 4px 마다 마지막 자리 +44
    }

    [Fact]
    public void UnderMinDistance_DeniedKeepsStamina()
    {
        // 벽 x = 시작 + 30: 갈 수 있는 것은 16px(< 24) — 스태미나를 쓰지 않고 못 함
        var t = World(nav: w => new WallXNav(w.Nav, w.MapSize.X * 0.5f + 30f));
        var start = t.Hero.Pos;
        t.AppTick(Blink(Right));
        Assert.Equal(100f, t.Hero.Stamina);
        Assert.Equal(0f, t.Hero.DashTime);
        Assert.Equal(t.World.Tick - 1, t.Hero.BlinkDeniedTick);
        var denied = Assert.Single(ShopKit.Cues(t.World, CueKind.BlinkDenied));
        Assert.Null(denied.Subject);
        Assert.Equal(0, t.World.RunStats.Blinks);
        Assert.True(t.Hero.Pos.X - start.X < 24f);   // 일반 보행은 가능하다.
        Assert.Empty(ShopKit.Cues(t.World, CueKind.Blink));
    }

    [Fact]
    public void ExhaustedOrAlreadyDashing_Denied()
    {
        var t = World();
        t.Hero.Stamina = 10;
        t.AppTick(Blink(Right));
        Assert.Single(ShopKit.Cues(t.World, CueKind.BlinkDenied));
        Assert.Equal(0f, t.Hero.DashTime);
        t.World.Presentation.Clear();
        HeroBlink.Fill(t.World);
        t.AppTick(Blink(Right));
        t.AppTick(Blink(-Right));
        Assert.Equal(70f, t.Hero.Stamina);
        Assert.Single(ShopKit.Cues(t.World, CueKind.BlinkDenied));
        Assert.Equal(Right, t.Hero.BlinkDir);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(80, 0)]
    public void PerfectDodge_CountsOnlyIntersectingProjectiles(int offset, int expected)
    {
        var t = World();
        var pj = CombatKit.Projectile("t_pj_bullet", 5f, 600f, range: 900f, blocked: false);
        var start = t.Hero.Pos + Right * 40 + new Vector2(0, offset);
        t.World.Spawner.SpawnProjectile(new EnemyProjectileSpawn(pj, start, -Right, 9, EntityId.None));
        t.AppTick(Blink(Right));
        for (var i = 1; i < 12; i++) t.AppTick();
        Assert.Equal(expected, t.World.RunStats.PerfectDodges);
    }

    [Fact]
    public void InvulnerableOnPress_BulletPasses_RecoveryIsVulnerable()
    {
        var t = World();
        var hp = t.Hero.Hp;
        t.World.Damage.ToHero(EntityId.None, 10f, Right, 40f);
        var pj = CombatKit.Projectile("t_pj_bullet", 5f, 600f, range: 900f, blocked: false);
        var id = t.World.Spawner.SpawnProjectile(new EnemyProjectileSpawn(pj, t.Hero.Pos + Right * 40, -Right, 9, EntityId.None));
        t.AppTick(Blink(Right));
        Assert.Equal(0.2f, t.Hero.BlinkInvulnTime, 4);
        for (var i = 1; i < 12; i++) t.AppTick();
        Assert.Equal(hp, t.Hero.Hp);
        Assert.Equal(0f, t.Hero.KnockbackTime);
        Assert.True(t.World.Projectiles.Get(id)!.Pos.X < t.Hero.Pos.X);
        t.World.Damage.ToHero(EntityId.None, 10f);
        t.AppTick();
        Assert.Equal(0f, t.Hero.BlinkInvulnTime);
        Assert.True(t.Hero.DashTime > 0f);
        Assert.Equal(hp - 10f, t.Hero.Hp);
    }

    [Fact]
    public void SprintCostsOnlyWhileMoving_AndSharesMeterWithDash()
    {
        var t = World();
        t.AppTick(new PlayerCommand(Vector2.Zero, CommandButtons.Sprint));
        Assert.Equal(100f, t.Hero.Stamina);
        var normal = t.Hero.MoveSpeed;
        for (var i = 0; i < 60; i++) t.AppTick(new PlayerCommand(Right, CommandButtons.Sprint));
        Assert.True(t.Hero.Sprinting);
        Assert.Equal(1.55f * normal, t.Hero.MoveSpeed, 3);
        Assert.Equal(82f, t.Hero.Stamina, 3);
        t.AppTick(new PlayerCommand(-Right, CommandButtons.Sprint | CommandButtons.Blink));
        Assert.False(t.Hero.Sprinting);
        Assert.Equal(52f, t.Hero.Stamina, 3);
        for (var i = 0; i < 39; i++) t.AppTick();
        Assert.Equal(52f, t.Hero.Stamina, 3);
        for (var i = 0; i < 60; i++) t.AppTick();
        Assert.Equal(77f, t.Hero.Stamina, 3);
        for (var i = 0; i < 120; i++) t.AppTick();
        Assert.Equal(100f, t.Hero.Stamina);
    }

    [Fact]
    public void BlockedSprint_DoesNotSpendAndAllowsRecovery()
    {
        var t = World();
        t.Hero.Stamina = 50f;
        t.Hero.Sprinting = true;
        t.Hero.Pos = t.Hero.PrevPos;
        HeroBlink.FinishMovement(t.World);
        Assert.False(t.Hero.Sprinting);
        Assert.True(t.Hero.Stamina > 50f);
        Assert.Equal(0f, t.Hero.StaminaDelay);
    }

    [Fact]
    public void DashChecksAvailableStaminaBeforeThisTicksRecovery()
    {
        var t = World();
        t.Hero.Stamina = 29.9f;
        t.AppTick(Blink(Right));
        Assert.Equal(0f, t.Hero.DashTime);
        Assert.True(t.Hero.Stamina >= 30f);
        var available = t.Hero.Stamina;
        t.AppTick(Blink(Right));
        Assert.True(t.Hero.DashTime > 0f);
        Assert.Equal(available - 30f, t.Hero.Stamina, 3);
    }

    [Fact]
    public void EmptyMeter_DoesNotFlickerWhileShiftHeld()
    {
        var t = World();
        t.Hero.Stamina = 0.1f;
        var sprint = new PlayerCommand(Right, CommandButtons.Sprint);
        t.AppTick(sprint);
        Assert.Equal(0f, t.Hero.Stamina);
        for (var i = 0; i < 75; i++)
        {
            t.AppTick(sprint);
            Assert.False(t.Hero.Sprinting);
        }
        for (var i = 0; i < 20; i++) t.AppTick(sprint);
        Assert.True(t.Hero.Sprinting);
    }

    [Fact]
    public void ChoiceStopsRecovery()
    {
        var t = World();
        t.AppTick(Blink(Right));
        for (var i = 0; i < 45; i++) t.AppTick();
        ((ProgressionService)t.World.Progression!).AddXp(5);
        t.AppTick();
        Assert.Equal(ChoiceKind.LevelUp, t.World.AwaitingChoice);
        var before = t.Hero.Stamina;
        for (var i = 0; i < 120; i++) Assert.Equal(StageStep.AwaitingChoice, t.AppTick(Blink(Right)));
        Assert.Equal(before, t.Hero.Stamina);
    }

    [Fact]
    public void RoomStart_FullStamina()
    {
        var dev = CombatKit.World(Defs());
        new HeroRunSetup().Apply(dev.World, new RunOptions { Passives = [new LoadoutEntry(Mastery, 2)] });
        Assert.Equal(120f, dev.Hero.Stamina);
        dev.Hero.Stamina = 0;
        var b = World();
        new HeroCarrier().Restore(b.World, new HeroCarrier().Capture(dev.World));
        Assert.Equal(120f, b.Hero.Stamina);
        Assert.Equal(0f, b.Hero.StaminaDelay);
    }

    [Fact]
    public void ClosedDoor_StaysInsideMap()
    {
        // 실제 내비(WP2 NavWorld — 벽·문 틈 도형)의 합성 방 맵. 정리 전(생존 단계)이라 문은 닫혀 있다. 문 틈 안쪽에서 바깥으로 대시해도 맵 안에 선다
        var t = new TestWorldBuilder().WithSeed(1).WithDefs(Defs()).WithRoom(RoomPhase.Survive, fakeSpawner: false).WithModules(CombatKit.Modules())
            .WithSystem(SimPhase.DeathHooks, new FakeDeathHooks()).WithSystem(SimPhase.Locomotion, new HeroMotion()).WithPresentation().Setup(w => w.Nav = NavWorld.Build(w)).Build();
        var w = t.World;
        var nav = w.Nav;
        Assert.NotEmpty(w.Gates);
        var inside = w.Resolved!.HeroStart;
        var checkedGates = 0;
        foreach (var (gateId, zone) in w.Gates)
        {
            if (zone.Cells.Count == 0) continue;
            var gate = Vector2.Zero;
            foreach (var c in zone.Cells) gate += t.CellCenter(c.X, c.Y);
            gate /= zone.Cells.Count;
            var inward = Vector2.Normalize(inside - gate);
            var from = gate + inward * 40f;
            for (var k = 0; k < 20 && nav.Clearance(from) < t.Hero.Radius; k++) from += inward * 8f;
            Assert.True(nav.Clearance(from) >= t.Hero.Radius, $"{gateId}: 시작 자리를 못 찾음");
            t.PlaceHero(from);
            HeroBlink.Fill(w);
            PressAndRun(t, -inward);
            Assert.True(nav.IsInsideMap(t.Hero.Pos), $"{gateId}: 맵 밖 {t.Hero.Pos}");
            Assert.True(nav.Clearance(t.Hero.Pos) >= t.Hero.Radius - 1e-3f, $"{gateId}: 벽 안 {t.Hero.Pos} clearance {nav.Clearance(t.Hero.Pos)}");
            checkedGates++;
        }
        Assert.True(checkedGates >= 2);
    }

    [Fact]
    public void DeadOrEnded_Ignored()
    {
        var t = World();
        t.Hero.Dead = true;
        t.World.Command = Blink(Right);
        t.Step();
        Assert.Equal(100f, t.Hero.Stamina);
        Assert.Equal(0f, t.Hero.DashTime);
        Assert.Empty(ShopKit.Cues(t.World, CueKind.BlinkDenied));

        var u = World();
        u.World.Outcome = RunOutcome.Victory;
        u.World.Command = Blink(Right);
        u.Step();
        Assert.Equal(100f, u.Hero.Stamina);
        Assert.Empty(ShopKit.Cues(u.World, CueKind.BlinkDenied));
        Assert.Equal(StageStep.Finished, u.AppTick(Blink(Right)));

        // 규칙이 없는 정의: 항상 대시 불가
        var n = World(Defs(noBlink: true));
        Assert.Equal(0f, n.Hero.Stamina);
        n.AppTick(Blink(Right));
        Assert.Single(ShopKit.Cues(n.World, CueKind.BlinkDenied));
    }

    [Fact]
    public void DashCancelsKnockbackAndCast()
    {
        var t = World();
        t.Hero.KnockbackTime = 1f;
        t.Hero.KnockbackVel = -Right * 300f;
        t.Hero.SpellCast = 1f;
        t.Hero.SpellCastSlot = 0;
        t.Hero.Weapons[0].Cooldown = 3f;
        t.Hero.Weapons[1].Cooldown = 2f;
        t.AppTick(Blink(Right));
        Assert.Equal(0f, t.Hero.Weapons[0].Cooldown);     // 쏘지 못한 주문의 쿨은 돌지 않는다
        Assert.True(t.Hero.Weapons[1].Cooldown > 1.9f);   // 다른 칸의 쿨은 그대로
        Assert.Equal(0f, t.Hero.KnockbackTime);
        Assert.Equal(Vector2.Zero, t.Hero.KnockbackVel);
        Assert.Equal(0f, t.Hero.SpellCast);
        Assert.Equal(-1, t.Hero.SpellCastSlot);
        Assert.True(t.Hero.Vel.X > 0);
    }

    [Fact]
    public void Hash_SameSeedTwice_SameHash_BlinkFieldsInHash()
    {
        static ulong Run()
        {
            var t = World(seed: 5);
            var moves = new[] { Right, new Vector2(0f, 1f), Vector2.Zero, new Vector2(-1f, -1f) };
            for (var i = 0; i < 600; i++)
                t.AppTick(i % 50 == 0 ? Blink(moves[i / 50 % moves.Length]) : Walk(moves[i / 50 % moves.Length]));
            Assert.True(t.World.RunStats.Blinks >= 3, $"대시 {t.World.RunStats.Blinks}번");   // 회복 후 다시 사용한다.
            return StateHasher.Room(t.World);
        }
        Assert.Equal(Run(), Run());

        var baseHash = StateHasher.Room(World().World);
        var changes = new Action<Hero>[]
        {
            h => h.Stamina = 1f, h => h.StaminaDelay = 0.5f, h => h.DashTime = 0.1f, h => h.BlinkDir = Right,
            h => h.BlinkInvulnTime = 0.1f, h => h.DashDistance = 88f, h => h.Exhausted = true, h => h.Sprinting = true,
        };
        var seen = new HashSet<ulong> { baseHash };
        foreach (var change in changes)
        {
            var w = World().World;
            change(w.Hero);
            Assert.True(seen.Add(StateHasher.Room(w)));
        }
    }

    [Fact]
    public void RealData_EmptyMeterRecoversOneDashAfterDelayAndFiftyTwoTicks()
    {
        var ctx = GameModules.CreateContext();
        var data = DataLoader.Load(RealData.Dir, ctx.Parts, ctx.Validators);
        Assert.False(data.HasErrors, string.Join("\n", data.Errors));
        var t = World(data.Defs);
        t.Hero.Stamina = 30f;
        t.AppTick(Blink(Right));
        Assert.Equal(0f, t.Hero.Stamina, 3);
        for (var i = 0; i < 39; i++) t.AppTick(); // 소모 뒤 0.65초
        Assert.Equal(0f, t.Hero.Stamina, 3);
        for (var i = 0; i < 51; i++) t.AppTick();
        Assert.Equal(29.75f, t.Hero.Stamina, 3);
        t.AppTick();
        Assert.Equal(30.333f, t.Hero.Stamina, 3);
        t.AppTick(Blink(-Right));
        Assert.True(t.Hero.DashTime > 0f);
        Assert.Equal(0.333f, t.Hero.Stamina, 3);
    }

    [Fact]
    public void RealData_LoadsDashAndMastery()
    {
        var ctx = GameModules.CreateContext();
        var r = DataLoader.Load(RealData.Dir, ctx.Parts, ctx.Validators);
        Assert.False(r.HasErrors, string.Join("\n", r.Errors));
        var defs = r.Defs;
        var rules = defs.Rules.Hero!.Blink!;
        var t = World(defs);
        t.AppTick(Walk(Right));
        Assert.Equal(66f, t.Hero.MoveSpeed);
        var phase = t.Hero.Anim.Time;
        t.AppTick(new PlayerCommand(Right, CommandButtons.Sprint));
        Assert.Equal(148f, t.Hero.MoveSpeed, 1);
        Assert.Equal(ClipKind.Run, t.Hero.Anim.Clip);
        Assert.True(t.Hero.Anim.Time > phase);
        t.AppTick(Blink(Right));
        Assert.Equal(ClipKind.Dash, t.Hero.Anim.Clip);
        Assert.Equal(0f, t.Hero.Anim.Time);
        Assert.Equal((100f, 30f, 128f, 0.3f, 0.17f), (rules.Stamina, rules.Cost, rules.Distance, rules.Duration, rules.Invuln));
        var mastery = defs.Passives.Get("blink_mastery");
        Assert.Equal("회피 숙련", mastery.Name);
        Assert.Equal("skill_icon_blink_mastery", mastery.Icon!.Sprite.Id);
        Assert.Equal([StatKey.DashCostDown, StatKey.DashCostDown, StatKey.DashCostDown],
                     mastery.Levels!.Select(l => Assert.Single(l).Key));
        Assert.Equal([1f, 1f, 1f], mastery.Levels!.Select(l => Assert.Single(l).Value));
        Assert.Equal("최대 스태미나", defs.Rules.LevelUp!.StatLabels["blink_charges"].Label);
        Assert.Equal("snd_blink", defs.SoundBindings.Ui["blink"].Def.Id);
        Assert.False(defs.SoundBindings.Ui.ContainsKey("blink_denied"));
    }
}
