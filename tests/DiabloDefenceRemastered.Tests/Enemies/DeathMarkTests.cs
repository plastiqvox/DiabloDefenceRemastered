using DiabloDefenceRemastered.Tests.Sim;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Tests.Combat;

namespace DiabloDefenceRemastered.Tests.Enemies;

/// <summary>
/// 원소 죽음 연출(2026-11-30): 처치될 때 얼어 있었으면 <c>DeathMark.Shatter</c>(얼음이 탐보다 먼저), 타고 있었으면 <c>Burnt</c>, 아니면 None.
/// 무너짐(정리)은 원소와 상관없이 None — 연기처럼 사라짐(<see cref="CollapseVanishTests"/>).
/// </summary>
public class DeathMarkTests
{
    private static GameDefs Defs => Wp4Data.Defs;

    [Theory]
    [InlineData(0f, 0f, DeathMark.None)]
    [InlineData(2f, 0f, DeathMark.Burnt)]
    [InlineData(0f, 1f, DeathMark.Shatter)]
    [InlineData(2f, 1f, DeathMark.Shatter)]
    public void DamageKill_MarksElementState(float burn, float frozen, DeathMark expected)
    {
        var (w, e, t) = Spawn();
        e.BurnTime = burn;
        e.FrozenTime = frozen;
        e.Dead = true;
        e.KillCause = KillCause.Damage;
        t.Step();
        Assert.Equal(expected, Assert.Single(w.Presentation.Corpses.AsSpan().ToArray()).Mark);
    }

    [Theory]
    [InlineData(Element.Fire)]
    [InlineData(Element.Lightning)]
    public void LethalHit_PreservesElementWithoutConsumingCorpse(Element element)
    {
        var (w, e, t) = Spawn();
        var weapon = CombatKit.Fireball() with { Element = element };
        w.Hero.Weapons[0] = new WeaponSlot { Def = weapon, Level = 1, Cooldown = 999f, MaxedAtTick = -1 };
        w.Damage.ToEnemy(e.Id, 99999f, 0f, 0f, 0);
        new Core.Sim.Combat.DamageResolveSystem().Tick(w);
        Assert.Single(w.Combat.Corpses);
        t.Step();
        var corpse = Assert.Single(w.Presentation.Corpses.AsSpan().ToArray());
        Assert.Equal(element, corpse.KillingElement);
        Assert.Equal(DeathMark.None, corpse.Mark);
    }

    [Fact]
    public void Collapse_NoMark()
    {
        var (w, e, t) = Spawn();
        e.BurnTime = 2f;
        e.FrozenTime = 1f;
        e.KillingElement = Element.Lightning;
        w.CollapseEnemies();
        t.Step();
        var corpse = Assert.Single(w.Presentation.Corpses.AsSpan().ToArray());
        Assert.True(corpse.Vanish);
        Assert.Equal(Element.Magic, corpse.KillingElement);
        Assert.Equal(DeathMark.None, corpse.Mark);
    }

    /// <summary>얼어 깨지거나 타 죽은 몸은 시체 폭발·포이즌 익스플로전에 쓸 시체를 남기지 않는다(2026-11-30 사용자 결정).</summary>
    [Theory]
    [InlineData(0f, 0f, true)]
    [InlineData(2f, 0f, false)]
    [InlineData(0f, 1f, false)]
    public void Kill_LeavesExplodableCorpse_OnlyWhenUnmarked(float burn, float frozen, bool corpse)
    {
        var t = CombatKit.World();
        CombatKit.ClearWeapons(t.World);
        var e = t.AddEnemy(t.World.Hero.Pos + new Vector2(120f, 0f));
        e.BurnTime = burn;
        e.FrozenTime = frozen;
        t.World.Damage.ToEnemy(e.Id, 99999f, 0f, 0f, -1);
        t.Step();
        Assert.Equal(corpse ? 1 : 0, t.World.Combat.Corpses.Count);
    }

    /// <summary>"죽이면 깨짐" 무기(base.shatter_kill — 블리자드, 2026-12-01): 얼지 않고 한 번에 죽어도 깨짐 — 시체 폭발용 시체도 안 남음.</summary>
    [Theory]
    [InlineData(false, DeathMark.None)]
    [InlineData(true, DeathMark.Shatter)]
    public void ShatterKillWeapon_KillShatters_EvenUnfrozen(bool shatterKill, DeathMark expected)
    {
        var t = CombatKit.World();
        CombatKit.ClearWeapons(t.World);
        var weapon = CombatKit.Fireball() with
        {
            Id = "t_blizzard", Element = Element.Cold,
            Base = new Dictionary<string, float> { ["shatter_kill"] = shatterKill ? 1f : 0f },
        };
        t.World.Hero.Weapons[0] = new WeaponSlot { Def = weapon, Level = 1, Cooldown = 999f, MaxedAtTick = -1 };
        var e = t.AddEnemy(t.World.Hero.Pos + new Vector2(120f, 0f));
        Assert.Equal(0f, e.FrozenTime);
        t.World.Damage.ToEnemy(e.Id, 99999f, 0f, 0f, 0);
        t.Step();
        // 처치 순간의 표시는 시체 폭발용 시체가 남는지로 본다(죽은 적은 목록에서 빠지며 상태가 지워짐)
        Assert.Equal(expected == DeathMark.Shatter ? 0 : 1, t.World.Combat.Corpses.Count);
    }

    /// <summary>실제 데이터: 블리자드는 세 번째 틱에 얼고 죽이면 깨짐, 깨진 시체는 몬스터 죽음 소리 대신 디아2 깨짐 소리(2026-12-01).</summary>
    [Fact]
    public void RealData_BlizzardShatters_WithShatterSound()
    {
        var ctx = Core.Modules.GameModules.CreateContext();
        var r = Core.Data.Loading.DataLoader.Load(Data.RealData.Dir, ctx.Parts, ctx.Validators);
        Assert.False(r.HasErrors, string.Join("\n", r.Errors));
        var defs = r.Defs;
        var blizzard = defs.Weapons.Get("blizzard");
        Assert.Equal(3f, blizzard.Base["freeze_stacks"]);
        Assert.Equal(1f, blizzard.Base["shatter_kill"]);

        var router = new Core.Audio.SoundRouter(defs);
        var enemy = defs.Enemies.All.First(d => d.Rank == DefRank.Normal && d.Sprites.IsBound);
        CorpseSpawned Corpse(DeathMark mark) => new(5, enemy, enemy.Sprites.Def, enemy.Variant, Vector2.Zero, Vector2.UnitX, Rgb.White, 1f, 1f, default, 0f, enemy.Death, Mark: mark);
        Assert.True(router.TryCorpse(Corpse(DeathMark.Shatter), out var shatter));
        Assert.Equal("snd_d2_shatter", shatter.Def.Id);
        Assert.Equal(3, shatter.Def.Files.Count);
        if (router.TryCorpse(Corpse(DeathMark.None), out var normal)) Assert.NotEqual("snd_d2_shatter", normal.Def.Id);
    }

    private static (World W, Enemy E, TestWorld T) Spawn()
    {
        var t = new TestWorldBuilder().WithDefs(Defs).WithModules(FakeArena.Modules(weapons: false)).WithPresentation(true).Build();
        var w = t.World;
        var def = Defs.Enemies.All.First(d => d.Rank == DefRank.Normal && d.Sprites.IsBound);
        var e = EnemyFactory.Create(w, def, EnemyRank.Normal, [], w.Hero.Pos + new Vector2(300f, 0f), new SpawnContext(SpawnSource.Interval, EntityId.None));
        return (w, e, t);
    }
}
