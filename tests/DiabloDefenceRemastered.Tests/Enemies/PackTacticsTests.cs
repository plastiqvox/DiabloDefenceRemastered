using DiabloDefenceRemastered.Core.Audio;
using DiabloDefenceRemastered.Tests.Audio;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Tests.Heroes;
using DiabloDefenceRemastered.Tests.Sim;

namespace DiabloDefenceRemastered.Tests.Enemies;

public sealed class PackTacticsTests
{
    private static Enemy Spawn(TestWorld t, string id, float x, float y = 0)
    {
        var e = Wp4Defs.Spawn(t, id, t.Hero.Pos + new Vector2(x, y));
        e.Life = LifeState.Active;
        return e;
    }

    [Fact]
    public void Thawing_together_still_reserves_one_turn_and_a_clear_exit()
    {
        var t = Wp4Defs.World(Wp4Data.Defs);
        var group = Enumerable.Range(0, 6).Select(i =>
            Spawn(t, "skeleton", 38 * MathF.Cos(i * MathF.Tau / 6), 38 * MathF.Sin(i * MathF.Tau / 6))).ToArray();
        foreach (var e in group) Core.Sim.Weapons.Elements.Freeze(t.World, e, .2f, false);
        Assert.True(BossKit.StepUntil(t, () => group.Any(e => e.Action.Active), 20));
        Assert.Single(group, e => e.Action.Active);
        Assert.Equal(MoveKind.SeekPoint, group[3].Intent.Kind);
        Assert.True(MathF.Abs(group[3].Intent.Point.Y - t.Hero.Pos.Y) > 35);
        t.Step(13);
        Assert.Single(group, e => e.Action.Active);
    }

    [Fact]
    public void Second_line_leaves_the_side_exit_open_when_back_is_blocked()
    {
        var t = Wp4Defs.World(Wp4Data.Defs);
        t.World.Nav = new ThinWallNav(t.World.Nav, t.Hero.Pos.X - 60, 2, true);
        Spawn(t, "skeleton", 40);
        Spawn(t, "skeleton", 55, 20);
        Spawn(t, "skeleton", 55, -20);
        var waiting = Spawn(t, "skeleton", 45, 80);
        Spawn(t, "skeleton", 45, -85);
        t.Step(2);
        Assert.Equal(MoveKind.SeekPoint, waiting.Intent.Kind);
        Assert.True(waiting.Intent.Point.X - t.Hero.Pos.X > 35f);
    }

    [Theory]
    [InlineData("skeleton_captain")]
    [InlineData("zombie")]
    [InlineData("burning_dead")]
    public void Thin_wall_blocks_windup_without_reserving_the_pack(string id)
    {
        var t = Wp4Defs.World(Wp4Data.Defs);
        var e = Spawn(t, id, 32);
        var ghoul = Spawn(t, "ghoul", 0, 152);
        t.World.Nav = new ThinWallNav(t.World.Nav, t.Hero.Pos.X + 14, 2, true);
        t.Step(2);
        Assert.False(e.Action.Active);
        Assert.False(e.Igniting);
        Assert.True(ghoul.ChargeWarn);
    }

    [Fact]
    public void Captain_cannot_hit_across_a_wall_during_his_swing()
    {
        var t = Wp4Defs.World(Wp4Data.Defs);
        var e = Spawn(t, "skeleton_captain", 32);
        t.Step(2);
        Assert.True(e.Action.Active);
        t.World.Nav = new ThinWallNav(t.World.Nav, t.Hero.Pos.X + 14, 2, true);
        var hp = t.Hero.Hp;
        Assert.True(BossKit.StepUntil(t, () => !e.Action.Active, 90));
        Assert.Equal(hp, t.Hero.Hp);
    }

    [Fact]
    public void Near_ghoul_waits_for_the_distant_one_to_land()
    {
        var t = Wp4Defs.World(Wp4Data.Defs);
        var first = Spawn(t, "ghoul", -255);
        var next = Spawn(t, "ghoul", 67);
        int a = 0, b = 0;
        for (int i = 1; i <= 130; i++)
        {
            t.Step();
            if (first.Action.Hit && a == 0) a = i;
            if (next.Action.Hit && b == 0) b = i;
        }
        Assert.True(a > 0 && b - a >= 18, $"접촉 틱 {a}, {b}");
    }

    [Fact]
    public void Archer_covers_recent_side_dodge_after_ghoul_and_locks_the_shot()
    {
        var t = Wp4Defs.World(Wp4Data.Defs);
        var ghoul = Spawn(t, "ghoul", -160);
        t.Step(55);
        Assert.Equal(1, ghoul.Action.Stage);
        var archer = Spawn(t, "skeleton_archer", 175);
        t.Hero.LandingTick = t.World.Tick;
        t.Hero.BlinkDir = Vector2.UnitY;
        t.Step(2);
        var dir = archer.Action.Dir;
        Assert.True(dir.Y > .1f);
        t.Hero.BlinkDir = -Vector2.UnitY;
        Assert.True(BossKit.StepUntil(t, () => Wp4Defs.Spawner(t).Projectiles.Count > 0, 90));
        Assert.Equal(dir, Assert.Single(Wp4Defs.Spawner(t).Projectiles).Dir);
    }

    [Fact]
    public void Guard_keeps_the_front_while_zombie_closes_to_the_side()
    {
        var t = Wp4Defs.World(Wp4Data.Defs);
        var guard = Spawn(t, "skeleton_guard", -40);
        guard.Parts[guard.Kit.GroupMeleeSlot].Cooldown = 2f;
        var zombie = Spawn(t, "zombie", -80);
        zombie.Parts[zombie.Kit.GroupMeleeSlot].Timer = 10f;   // 덮칠 수 없는 동안
        t.Step(2);
        Assert.Equal(MoveKind.Hold, guard.Intent.Kind);
        Assert.Equal(MoveKind.SeekPoint, zombie.Intent.Kind);
        Assert.InRange(Vector2.Distance(zombie.Intent.Point, t.Hero.Pos), 29, 34);
        Assert.True(BossKit.StepUntil(t, () => zombie.Action.Active, 120));
    }

    [Fact]
    public void Guard_screens_archer_and_opens_zombie_flank_until_shield_breaks()
    {
        var t = Wp4Defs.World(Wp4Data.Defs);
        var guard = Spawn(t, "skeleton_guard", -65);
        var zombie = Spawn(t, "zombie", -102);
        var archer = Spawn(t, "skeleton_archer", -128, 48);
        foreach (var i in archer.Kit.Abilities[0]) archer.Parts[i].Cooldown = 3f;
        t.Step(2);
        Assert.Equal(MoveKind.SeekHero, guard.Intent.Kind);
        Assert.Equal(MoveKind.SeekPoint, zombie.Intent.Kind);
        Assert.True(MathF.Abs(zombie.Intent.Point.Y - t.Hero.Pos.Y) > 35f);
        Assert.Equal(MoveKind.SeekPoint, archer.Intent.Kind);
        Assert.True(archer.Intent.Point.X < archer.Pos.X);
        Assert.Equal(t.Hero.Pos.Y, archer.Intent.Point.Y, 2);
        guard.GuardBroken = true;
        t.Step();
        Assert.Equal(MoveKind.SeekHero, zombie.Intent.Kind);
        Assert.Equal(MoveKind.Away, archer.Intent.Kind);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Archers_lead_only_with_support_and_never_correct_after_drawing(bool supported)
    {
        var t = Wp4Defs.World(Wp4Data.Defs);
        if (supported) Spawn(t, "skeleton_guard", -60);
        var archer = Spawn(t, "skeleton_archer", -180);
        t.World.Command = new PlayerCommand(Vector2.UnitY);
        t.Step(2);
        var aim = archer.Action.Dir;
        Assert.Equal(supported, aim.Y > .1f);
        t.World.Command = new PlayerCommand(-Vector2.UnitY);
        Assert.True(BossKit.StepUntil(t, () => Wp4Defs.Spawner(t).Projectiles.Count > 0, 90));
        var arrow = Assert.Single(Wp4Defs.Spawner(t).Projectiles);
        Assert.True(Vector2.Dot(arrow.Dir, aim) > .999f);
    }

    [Fact]
    public void Archers_do_not_lead_for_a_zombie_playing_dead()
    {
        var t = Wp4Defs.World(Wp4Data.Defs);
        var zombie = Spawn(t, "zombie", -60);
        zombie.Hp = 0f;
        Assert.True(ZombieMaul.TryTopple(t.World, zombie));
        var archer = Spawn(t, "skeleton_archer", -180);
        t.World.Command = new PlayerCommand(Vector2.UnitY);
        t.Step(2);
        Assert.True(archer.Action.Active && ZombieMaul.Feigning(zombie));
        Assert.InRange(archer.Action.Dir.Y, -.1f, .1f);
    }

    [Fact]
    public void Second_shooter_waits_without_spending_cooldown()
    {
        var t = Wp4Defs.World(Wp4Data.Defs);
        var archer = Spawn(t, "skeleton_archer", -225);
        var bride = Spawn(t, "mourning_bride", 215);
        t.Step(2);
        Assert.True(archer.Action.Active);
        Assert.False(bride.Action.Active);
        foreach (var i in bride.Kit.Abilities[0]) Assert.Equal(0f, bride.Parts[i].Cooldown);
        t.Step(17);
        Assert.False(bride.Action.Active);
        t.Step();
        Assert.True(bride.Action.Active);
        Assert.IsType<ShootProjectile>(bride.Kit.Part(0, bride.Action.PartIndex));
    }

    [Fact]
    public void Bride_uses_the_open_side_of_a_melee_engagement()
    {
        var t = Wp4Defs.World(Wp4Data.Defs);
        t.Hero.Facing = -Vector2.UnitX;
        Spawn(t, "skeleton_guard", 0, 75);
        var bride = Spawn(t, "mourning_bride", -48);
        t.Step(28);
        Assert.Equal(LifeState.Emerging, bride.Life);
        Assert.True(bride.Pos.Y < t.Hero.Pos.Y - 100f);
        Assert.Equal(192f, Vector2.Distance(bride.Pos, t.Hero.Pos), 2);
    }

    [Fact]
    public void Ghouls_approach_from_different_angles_and_charge_in_turn()
    {
        var t = Wp4Defs.World(Wp4Data.Defs);
        var first = Spawn(t, "ghoul", -165);
        var second = Spawn(t, "ghoul", -204);
        t.Step(2);
        Assert.True(first.ChargeWarn);
        Assert.False(second.Action.Active);
        Assert.Equal(MoveKind.SeekPoint, second.Intent.Kind);
        t.Step(41);
        Assert.False(second.Action.Active);
        t.Step();
        Assert.True(second.ChargeWarn);
        Assert.True(MathF.Abs(second.Action.Dir.Y) > .08f);
    }

    [Fact]
    public void Ghoul_does_not_flank_through_wall_or_charge_during_ignition()
    {
        var t = Wp4Defs.World(Wp4Data.Defs);
        t.World.Nav = new WallXNav(t.World.Nav, t.Hero.Pos.X + 36f);
        var fuse = Spawn(t, "burning_dead", 0, 27);
        var ghoul = Spawn(t, "ghoul", 0, 125);
        t.Step(2);
        Assert.True(fuse.Igniting);
        Assert.Equal(MoveKind.SeekHero, ghoul.Intent.Kind);
        Assert.False(ghoul.ChargeWarn);
        t.Step(28);
        Assert.True(ghoul.ChargeWarn);
    }

    [Fact]
    public void Captain_calls_the_intact_shield_even_if_it_arrived_last()
    {
        var t = Wp4Defs.World(Wp4Data.Defs);
        var captain = Spawn(t, "skeleton_captain", -205);
        var group = Enumerable.Range(0, 4).Select(i => Spawn(t, "skeleton", -186, 30 * i - 42)).ToArray();
        var shield = Spawn(t, "skeleton_guard", -192, -76);
        t.Step(50);
        Assert.Equal(OrderKind.Rush, shield.Order.Kind);
        Assert.Equal(captain.Id, shield.Order.Leader);
        Assert.Equal(3, group.Count(e => e.Order.Kind == OrderKind.Rush));
        captain.Dead = true;
        captain.KillCause = KillCause.Damage;
        t.Step();
        Assert.Equal(OrderKind.Flee, shield.Order.Kind);
        Assert.Equal(3, group.Count(e => e.Order.Kind == OrderKind.Flee));
    }

    [Fact]
    public void InterruptedIgnitionReleasesOnlyItsOwnSound()
    {
        var t = Wp4Defs.World(Wp4Data.Defs, presentation: true);
        var first = Spawn(t, "burning_dead", 27);
        t.Step(2);
        var cue = Assert.Single(t.World.Presentation.Cues.AsSpan().ToArray(), c => c.Kind == CueKind.BurningFuse);
        Assert.Equal(first.Id, cue.Source);
        var mixer = AudioTestDefs.Mixer();
        mixer.Request(new SoundRequest(AudioTestDefs.Sound("fuse", "monster"), cue.Tick, Fuse: cue.Source));
        mixer.Request(new SoundRequest(AudioTestDefs.Sound("swing", "monster"), cue.Tick));
        Assert.Equal(2, mixer.Mix(2, AudioTestDefs.View).Count);
        var sink = new AudioTestDefs.RecordingSink();
        mixer.StopInactiveFuses(t.World, sink);
        Assert.Empty(sink.StoppedFuses);
        first.Igniting = false;
        mixer.StopInactiveFuses(t.World, sink);
        Assert.Equal(first.Id, Assert.Single(sink.StoppedFuses));
        Assert.Equal(1, mixer.ActiveVoices(3));
    }

    [Fact]
    public void Second_ignition_must_still_be_in_contact_after_the_first()
    {
        var t = Wp4Defs.World(Wp4Data.Defs);
        var first = Spawn(t, "burning_dead", 27);
        var second = Spawn(t, "burning_dead", -27);
        t.Step(2);
        Assert.True(first.Igniting);
        Assert.False(second.Igniting);
        t.PlaceHero(t.Hero.Pos + Vector2.UnitY * 150);
        t.Step(30);
        Assert.False(second.Igniting);
    }

    [Fact]
    public void Digger_covers_the_exit_and_the_second_throw_waits()
    {
        var t = Wp4Defs.World(Wp4Data.Defs);
        Spawn(t, "skeleton_guard", -65);
        var first = Spawn(t, "gravedigger", -200);
        var second = Spawn(t, "gravedigger", 200);
        t.World.Command = new PlayerCommand(Vector2.UnitY);
        t.Step(2);
        Assert.Equal(Gravedigger.Dig, first.Action.Stage);
        Assert.False(second.Action.Active);
        Assert.True(first.Action.Point.Y > t.Hero.Pos.Y + 25f);
        t.Step(36);
        var target = first.Action.Point;
        t.PlaceHero(t.Hero.Pos - new Vector2(0, 90));
        t.Step(20);
        Assert.True(second.Action.Active);
        Assert.Equal(target, Assert.Single(Wp4Defs.Spawner(t).Telegraphs).Pos);
    }
}
