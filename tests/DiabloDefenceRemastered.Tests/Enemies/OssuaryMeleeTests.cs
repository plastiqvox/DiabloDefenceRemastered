using DiabloDefenceRemastered.Core.Sim.Combat;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Tests.Sim;

namespace DiabloDefenceRemastered.Tests.Enemies;

public sealed class OssuaryMeleeTests
{
    [Fact]
    public void Ghoul_scrapes_once_during_pounce_warning()
    {
        var t = Wp4Defs.World(Wp4Data.Defs, presentation: true);
        var ghoul = Wp4Defs.Spawn(t, "ghoul", t.Hero.Pos - Vector2.UnitY * 130);
        ghoul.Life = LifeState.Active;
        t.Step(15);
        Assert.True(ghoul.ChargeWarn);
        Assert.Single(t.World.Presentation.Cues.AsSpan().ToArray(), c => c.Kind == CueKind.GhoulPounce && c.Source == ghoul.Id);
    }

    [Fact]
    public void Veil_cues_follow_the_bride_from_departure_to_landing()
    {
        var t = Wp4Defs.World(Wp4Data.Defs, presentation: true);
        t.Hero.Facing = Vector2.UnitX;
        var start = t.Hero.Pos + Vector2.UnitX * 52;
        var bride = Wp4Defs.Spawn(t, "mourning_bride", start);
        bride.Life = LifeState.Active;
        t.Step(30);
        var cues = t.World.Presentation.Cues.AsSpan().ToArray();
        var vanish = Assert.Single(cues, c => c.Kind == CueKind.VeilVanish && c.Source == bride.Id);
        var appear = Assert.Single(cues, c => c.Kind == CueKind.VeilReturn && c.Source == bride.Id);
        Assert.Equal(start, vanish.Pos);
        Assert.Equal(bride.Pos, appear.Pos);
        Assert.NotEqual(vanish.Pos, appear.Pos);
        Assert.Equal(MathX.SecondsToTicks(VeilStep.Vanish, World.Dt), appear.Tick - vanish.Tick);
    }

    [Fact]
    public void Melee_group_splits_to_both_sides_and_rotates_attackers()
    {
        var t = Wp4Defs.World(Wp4Data.Defs);
        t.Hero.Hp = t.Hero.MaxHp = 10000;
        var pack = Enumerable.Range(0, 6).Select(i =>
            Wp4Defs.Spawn(t, i switch { 1 => "skeleton_guard", 2 => "zombie", _ => "skeleton" },
                t.Hero.Pos - Vector2.UnitX * (28 + i * 6))).ToArray();
        foreach (var e in pack) e.Life = LifeState.Active;
        var archer = Wp4Defs.Spawn(t, "skeleton_archer", t.Hero.Pos + Vector2.UnitY * 100);
        archer.Life = LifeState.Active;
        var ghoul = Wp4Defs.Spawn(t, "ghoul", t.Hero.Pos - Vector2.UnitY * 130);
        ghoul.Life = LifeState.Active;
        t.Step(2);
        Assert.True(archer.Action.Active);
        Assert.True(ghoul.Action.Active);
        Assert.Single(pack, e => e.Action.Active);
        Assert.Contains(pack, e => e.Intent.Kind == MoveKind.SeekPoint && e.Intent.Point.Y < t.Hero.Pos.Y);
        Assert.Contains(pack, e => e.Intent.Kind == MoveKind.SeekPoint && e.Intent.Point.Y > t.Hero.Pos.Y);
        Assert.Equal(MoveKind.Hold, pack[^1].Intent.Kind);
        var turns = new HashSet<EntityId>();
        var starts = new List<int>();
        for (int i = 0; i < 240; i++)
        {
            Assert.InRange(pack.Count(e => e.Action.Active), 0, 3);
            foreach (var e in pack.Where(e => e.Action.Active && e.Action.BeginTick == t.World.Tick - 1))
            {
                turns.Add(e.Id);
                starts.Add(i);
            }
            t.Step();
        }
        Assert.True(turns.Count >= 4, $"교대한 적 {turns.Count}마리");
        Assert.True(starts.Count >= 10, string.Join(",", starts));
        for (int i = 1; i < starts.Count; i++) Assert.True(starts[i] - starts[i - 1] >= 12);
    }

    [Fact]
    public void Shield_break_staggers_once_and_uses_unshielded_art_until_death()
    {
        var t = Wp4Defs.World(Wp4Data.Defs, presentation: true);
        var e = Wp4Defs.Spawn(t, "skeleton_guard", t.Hero.Pos - Vector2.UnitX * 60);
        e.Life = LifeState.Active;
        e.Facing = Vector2.UnitX;
        var resolve = new DamageResolveSystem();
        e.MaxHp = e.Hp = 14;
        void Hit(int amount)
        {
            t.World.Damage.ToEnemy(e.Id, amount, 0, 0, -1, -Vector2.UnitX);
            resolve.Tick(t.World);
        }
        Hit(10);
        Assert.False(e.GuardBroken);
        Assert.Equal("set_guard", e.CurrentSprites.Id);
        Hit(10);
        Assert.True(e.GuardBroken && e.Stunned, $"방패 누적 {e.GuardDamage}, 체력 {e.MaxHp}, 기절 {e.StunTime}");
        Assert.Equal("set_guard_broken", e.CurrentSprites.Id);
        Assert.Equal(e.Def.Sprites.Def.Clips.Attack!.FrameTime, e.CurrentSprites.Clips.Attack!.FrameTime);
        Assert.Equal(e.Def.Sprites.Def.BodyHeight, e.CurrentSprites.BodyHeight);
        Assert.Single(t.World.Presentation.Cues.AsSpan().ToArray(), c => c.Kind == CueKind.GuardBlock && c.Source == e.Id);
        Assert.Single(t.World.Presentation.DamageNumbers.AsSpan().ToArray(), h => h.GuardBreak);
        Assert.Single(t.World.Presentation.Cues.AsSpan().ToArray(), c => c.Kind == CueKind.GuardBreak && c.Source == e.Id);
        t.Step(35);
        Assert.True(e.Stunned);
        Assert.Equal(MoveKind.Hold, e.Intent.Kind);
        t.Step(6);
        Assert.False(e.Stunned);
        var hp = e.Hp;
        Hit(3);
        Assert.Equal(hp - 3, e.Hp);
        Assert.Single(t.World.Presentation.Cues.AsSpan().ToArray(), c => c.Kind == CueKind.GuardBreak && c.Source == e.Id);
        Assert.False(e.Stunned);
        Hit(50);
        t.Step();
        Assert.Equal("set_guard_broken", Assert.Single(t.World.Presentation.Corpses.AsSpan().ToArray()).Sprites.Id);
        e.Reset();
        Assert.False(e.GuardBroken);
        Assert.Equal(0, e.GuardDamage);
    }

    [Theory]
    [InlineData("skeleton", false, false)]
    [InlineData("skeleton", false, true)]
    [InlineData("skeleton_guard", false, true)]
    [InlineData("skeleton_guard", true, false)]
    public void Axe_sounds_once_at_sweep_start_even_on_miss(string id, bool broken, bool retreat)
    {
        var t = Wp4Defs.World(Wp4Data.Defs, presentation: true);
        var e = Wp4Defs.Spawn(t, id, t.Hero.Pos - Vector2.UnitX * 24);
        e.GuardBroken = broken;
        var ctx = new EnemyCtx(t.World, e);
        var attack = Assert.IsType<ChaseMelee>(e.Def.Behaviors[0].Instance);
        var slot = new PartSlot();
        Assert.True(attack.TryBegin(ctx, ref slot, ref e.Action));
        if (retreat) t.Hero.Pos += Vector2.UnitX * 120;

        var start = ctx.EventTime(ClipKind.Attack) - attack.SweepDuration * .5f;
        while (e.Anim.Time + World.Dt * e.Anim.Rate <= start)
            Assert.Equal(ActionStatus.Running, attack.Tick(ctx, ref slot, ref e.Action));
        Assert.Empty(Swings());
        attack.Tick(ctx, ref slot, ref e.Action);
        Assert.Equal(e.Pos, Assert.Single(Swings()).Pos);
        Finish(ctx, attack, ref slot);
        Assert.Single(Swings());
        Assert.Equal(retreat ? 0 : 1, t.World.Damage.Count);

        IEnumerable<CueEvent> Swings() => t.World.Presentation.Cues.AsSpan().ToArray()
            .Where(c => c.Kind == CueKind.EnemyAttack && c.Source == e.Id);
    }

    [Theory]
    [InlineData("skeleton", 18)]
    [InlineData("skeleton_guard", 18)]
    [InlineData("zombie", 6)]
    public void Sweep_reach_and_retreat_limit(string id, int extra)
    {
        foreach (int retreat in new[] { 10, 11 })
        {
            var t = Wp4Defs.World(Wp4Data.Defs);
            var e = Wp4Defs.Spawn(t, id, t.Hero.Pos - Vector2.UnitX * 60);
            var attack = Assert.IsType<ChaseMelee>(e.Def.Behaviors[0].Instance);
            var ctx = new EnemyCtx(t.World, e);
            var slot = new PartSlot();
            t.Hero.Pos = e.Pos + Vector2.UnitX * (ctx.Contact + extra + 1);
            Assert.False(attack.TryBegin(ctx, ref slot, ref e.Action));
            t.Hero.Pos -= Vector2.UnitX;
            Assert.True(attack.TryBegin(ctx, ref slot, ref e.Action));
            t.Hero.Pos += Vector2.UnitX * retreat;
            Finish(ctx, attack, ref slot);
            Assert.Equal(retreat == 10 ? 1 : 0, t.World.Damage.Count);
        }
    }

    [Theory]
    [InlineData("skeleton")]
    [InlineData("skeleton_guard")]
    public void Skeleton_holds_between_swings_until_target_leaves_reach(string id)
    {
        var t = Wp4Defs.World(Wp4Data.Defs);
        var e = Wp4Defs.Spawn(t, id, t.Hero.Pos - Vector2.UnitX * 43);
        e.Life = LifeState.Active;
        t.Step(3);
        Assert.True(e.Action.Active);
        for (int i = 0; i < 90 && e.Action.Active; i++) t.Step();
        Assert.False(e.Action.Active);
        Assert.Equal(MoveKind.Hold, e.Intent.Kind);
        t.Hero.Pos += Vector2.UnitX * 12;
        t.Step();
        Assert.Equal(MoveKind.SeekHero, e.Intent.Kind);
    }

    [Theory]
    [InlineData("skeleton")]
    [InlineData("skeleton_guard")]
    [InlineData("zombie")]
    public void Sweep_locks_direction_and_hits_only_once_in_front(string id)
    {
        foreach (int side in new[] { -1, 1 })
        {
            var t = Wp4Defs.World(Wp4Data.Defs);
            var e = Wp4Defs.Spawn(t, id, t.Hero.Pos - Vector2.UnitX * 20);
            var attack = Assert.IsType<ChaseMelee>(e.Def.Behaviors[0].Instance);
            var ctx = new EnemyCtx(t.World, e);
            var slot = new PartSlot();
            Assert.True(attack.TryBegin(ctx, ref slot, ref e.Action));
            Assert.Equal(ClipKind.Attack, e.Anim.Clip);
            t.Hero.Pos = e.Pos + Vector2.UnitX * (20 * side);
            Finish(ctx, attack, ref slot);
            Assert.Equal(side == 1 ? 1 : 0, t.World.Damage.Count);
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Second_zombie_strike_grabs_only_on_actual_hit(bool dodge, bool leave)
    {
        var t = Wp4Defs.World(Wp4Data.Defs, presentation: true);
        var e = Wp4Defs.Spawn(t, "zombie", t.Hero.Pos - Vector2.UnitX * 20);
        var ctx = new EnemyCtx(t.World, e);
        var attack = Assert.IsType<ChaseMelee>(e.Def.Behaviors[0].Instance);
        var slot = new PartSlot();
        Assert.True(attack.TryBegin(ctx, ref slot, ref e.Action));
        Finish(ctx, attack, ref slot);
        Assert.Equal(DamageFlags.None, t.World.Damage.Requests[0].Flags & DamageFlags.Grab);
        t.World.Damage.Clear();
        slot.Cooldown = 0;
        Assert.True(attack.TryBegin(ctx, ref slot, ref e.Action));
        Assert.Equal(ClipKind.Special, e.Anim.Clip);
        if (leave) t.Hero.Pos += Vector2.UnitX * 70;
        if (dodge) t.Hero.BlinkInvulnTime = 1;
        Finish(ctx, attack, ref slot);
        new DamageResolveSystem().Tick(t.World);
        Assert.Equal(!dodge && !leave, t.World.Presentation.Cues.AsSpan().ToArray().Any(c => c.Kind == CueKind.ZombieGrab));
        Assert.Equal(dodge || leave ? 0f : 1.1f, t.Hero.GrabTime);
    }

    private static void Finish(EnemyCtx ctx, ChaseMelee attack, ref PartSlot slot)
    {
        for (int i = 0; i < 90; i++)
            if (attack.Tick(ctx, ref slot, ref ctx.Self.Action) == ActionStatus.Done) return;
        Assert.Fail("근접 공격이 끝나지 않음");
    }

    [Theory]
    [InlineData(1, false, DamageFlags.None, 4)]
    [InlineData(-1, false, DamageFlags.None, 10)]
    [InlineData(1, true, DamageFlags.None, 10)]
    [InlineData(1, false, DamageFlags.FromHazard, 10)]
    public void Shield_reduces_only_frontal_direct_hits_while_guarding(int side, bool attacking, DamageFlags flags, int lost)
    {
        var t = Wp4Defs.World(Wp4Data.Defs);
        var e = Wp4Defs.Spawn(t, "skeleton_guard", t.Hero.Pos - Vector2.UnitX * 60);
        e.Life = LifeState.Active;
        e.Facing = Vector2.UnitX;
        if (attacking) e.Action.PartIndex = 0;
        float hp = e.Hp;
        t.World.Damage.ToEnemy(e.Id, 10, 0, 0, -1, -side * Vector2.UnitX, flags: flags);
        new DamageResolveSystem().Tick(t.World);
        Assert.Equal(lost, hp - e.Hp);
        Assert.Equal(lost == 4 ? 10f : 0f, e.GuardDamage);
    }
}
