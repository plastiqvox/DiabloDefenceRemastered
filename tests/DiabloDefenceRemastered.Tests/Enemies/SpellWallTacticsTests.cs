using DiabloDefenceRemastered.Core.Nav;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Hazards;
using DiabloDefenceRemastered.Core.Sim.Weapons;
using DiabloDefenceRemastered.Tests.Art;
using DiabloDefenceRemastered.Tests.Sim;

namespace DiabloDefenceRemastered.Tests.Enemies;

public sealed class SpellWallTacticsTests
{
    private static TestWorld Arena(bool navigation = false)
    {
        var modules = new ModuleContext();
        if (navigation)
        {
            new NavModule().Register(modules);
            new EnemyModule().Register(modules);
        }
        else modules = FakeArena.Modules(weapons: false);
        return new TestWorldBuilder().WithDefs(RealArtDefs.Defs).WithModules(modules)
            .WithSystem(SimPhase.Hazards, new HazardsSystem()).Build();
    }

    private static void Cast(TestWorld t, string id, int distance = 120, int slot = 0)
    {
        var w = t.World;
        var spell = w.Defs.Weapons.Get(id) with { Targeting = Targetings.Part("facing", distance) };
        w.Hero.Weapons[slot] = new WeaponSlot { Def = spell, Level = 1 };
        w.Hero.Facing = Vector2.UnitX;
        var pattern = FirePatterns.Of(spell);
        Assert.True(pattern.Fire(w, slot, ref w.Hero.Weapons[slot], WeaponStats.Resolve(spell, 1, w.Hero.Stats, pattern)));
    }

    private static bool Touches(TestWorld t, Enemy e)
    {
        foreach (var h in t.World.Hazards.Items)
            if (!h.Removed && Vector2.Distance(e.Pos, h.Pos) <= h.Radius + e.Radius) return true;
        return false;
    }

    [Fact]
    public void Flanks_live_wall_then_closes_to_melee()
    {
        var t = Arena(navigation: true);
        Cast(t, "fire_wall");
        var e = Wp4Defs.Spawn(t, "skeleton", t.Hero.Pos + new Vector2(235, 0));
        e.Life = LifeState.Active;
        bool detoured = false;
        for (int i = 0; i < 360 && !e.Action.Active; i++)
        {
            t.Step();
            detoured |= e.Intent.Kind == MoveKind.SeekPoint;
            Assert.False(Touches(t, e), $"tick {i} offset {e.Pos - t.Hero.Pos} intent {e.Intent.Kind}");
        }
        Assert.True(detoured);
        Assert.True(e.Action.Active, $"offset {e.Pos - t.Hero.Pos}");
    }

    [Fact]
    public void Direct_cast_lands_before_a_delayed_escape()
    {
        var t = Arena();
        Cast(t, "fire_wall", 255);
        var e = Wp4Defs.Spawn(t, "skeleton_archer", t.Hero.Pos + new Vector2(255, 0));
        e.Hp = e.MaxHp = 1000f;
        e.Life = LifeState.Active;
        foreach (var i in e.Kit.Abilities[0]) e.Parts[i].Cooldown = 4f;
        t.Step(9);
        Assert.True(e.Hp < e.MaxHp);
        Assert.True(Touches(t, e));
        Assert.Equal(0, e.WallExitUntil);
        t.Step(65);
        Assert.True(e.WallRetryTick > t.World.Tick);
        Assert.False(Touches(t, e), $"offset {e.Pos - t.Hero.Pos} exit {e.WallExit - t.Hero.Pos}");
    }

    [Fact]
    public void Crossing_walls_require_an_exit_outside_both_spells()
    {
        var t = Arena();
        Cast(t, "fire_wall");
        Cast(t, "fire_wall", slot: 1);
        var center = t.Hero.Pos + Vector2.UnitX * 120;
        foreach (var h in t.World.Hazards.Items)
        {
            if (h.WeaponSlot == 1) h.Pos = center + Vector2.UnitX * (h.Pos.Y - center.Y);
            h.Age = .8f;
        }
        var e = Wp4Defs.Spawn(t, "blackash", center);
        e.Life = LifeState.Active;
        t.Step(2);
        Assert.Equal(MoveKind.SeekPoint, e.Intent.Kind);
        foreach (var h in t.World.Hazards.Items)
            Assert.True(Vector2.Distance(e.Intent.Point, h.Pos) > h.Radius + e.Radius);
    }

    [Fact]
    public void Boss_keeps_punish_window_then_escapes()
    {
        var t = Arena();
        Cast(t, "fire_wall");
        // 정해진 차례로 공격하는 보스(지금 데이터에는 없다)의 반격 시간
        var def = Wp4Data.Defs.Enemies.Get("skeleton") with { Behaviors = [], Patterns = [BossKit.Pattern("slam", BossKit.Circle, BossKit.Barrage(BossKit.Ring(8)))], Sequence = BossKit.Seq(1f, ("slam", 1f)) };
        var e = EnemyFactory.Create(t.World, def, EnemyRank.Normal, [], t.Hero.Pos + Vector2.UnitX * 120, new SpawnContext(SpawnSource.Boss, EntityId.None));
        e.Life = LifeState.Active;
        e.Hp = e.MaxHp = 1000f;
        ref var seq = ref e.Parts[e.Kit.SequencerSlot];
        seq.Fired = true;
        seq.Cooldown = .5f;
        t.Step(22);
        Assert.Equal(MoveKind.Hold, e.Intent.Kind);
        Assert.Equal(0, e.WallRetryTick);
        t.Step(12);
        Assert.True(e.WallExitUntil > t.World.Tick);
    }

    [Fact]
    public void Sealed_corridor_does_not_make_melee_wait_out_the_wall()
    {
        var t = Arena();
        t.World.Nav = new StraightNav(new Vector2(850, 80));
        t.PlaceHero(new Vector2(360, 40));
        Cast(t, "fire_wall");
        var e = Wp4Defs.Spawn(t, "skeleton", t.Hero.Pos + Vector2.UnitX * 190);
        e.Life = LifeState.Active;
        e.Hp = e.MaxHp = 1000f;
        for (int i = 0; i < 285 && !e.Action.Active; i++) t.Step();
        Assert.True(e.Hp < e.MaxHp);
        Assert.True(e.Action.Active);
    }

    [Fact]
    public void Wall_under_charging_ghoul_does_not_cancel_its_warning()
    {
        var t = Arena();
        var e = Wp4Defs.Spawn(t, "ghoul", t.Hero.Pos + Vector2.UnitX * 180);
        e.Life = LifeState.Active;
        e.Hp = e.MaxHp = 1000f;
        t.Step(2);
        Assert.True(e.ChargeWarn);
        Cast(t, "fire_wall", 180);
        for (int i = 0; i < 60 && e.ChargeWarn; i++) t.Step();
        Assert.Equal(1, e.Action.Stage);
        t.Step();
        Assert.Equal(MoveKind.Straight, e.Intent.Kind);
        Assert.Equal(0, e.WallRetryTick);
    }

    [Fact]
    public void Short_lived_wall_and_ordinary_pools_do_not_block_the_chase()
    {
        var t = Arena();
        Cast(t, "fire_wall");
        var e = Wp4Defs.Spawn(t, "skeleton", t.Hero.Pos + Vector2.UnitX * 200);
        e.Life = LifeState.Active;
        foreach (var h in t.World.Hazards.Items)
        {
            h.Age = 1f;
            h.TimeLeft = .20f;
        }
        t.Step(2);
        Assert.Equal(MoveKind.SeekHero, e.Intent.Kind);
        foreach (var h in t.World.Hazards.Items)
        {
            h.TimeLeft = 4f;
            h.SpellWall = false;
        }
        t.Step();
        Assert.Equal(MoveKind.SeekHero, e.Intent.Kind);
    }
}
