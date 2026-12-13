using DiabloDefenceRemastered.Tests.Combat;

namespace DiabloDefenceRemastered.Tests.Heroes;

/// <summary>달리기와 회피 대시, 숙련의 합성 정의.</summary>
public static class BlinkKit
{
    public const string Mastery = "t_blink_mastery";

    public static BlinkRulesDef Rules() => new()
    {
        Stamina = 100, SprintMultiplier = 1.55f, SprintDrain = 18, Regen = 25, RegenDelay = 0.65f,
        Cost = 30, Duration = 0.3f, Distance = 160, Invuln = 0.2f, MinDistance = 24,
    };

    public static PassiveDef MasteryDef() => new()
    {
        Id = Mastery, Name = "회피 숙련", MaxLevel = 5,
        Levels =
        [
            new Dictionary<StatKey, float> { [StatKey.BlinkCast] = -0.05f },
            new Dictionary<StatKey, float> { [StatKey.BlinkCharges] = 20f },
            new Dictionary<StatKey, float> { [StatKey.BlinkCast] = -0.05f },
            new Dictionary<StatKey, float> { [StatKey.BlinkRechargePct] = 0.12f },
            new Dictionary<StatKey, float> { [StatKey.BlinkCast] = -0.05f },
        ],
    };

    /// <summary>합성 정의 + 회피 규칙(<paramref name="rules"/> 가 null 이면 기본)·숙련 패시브·카드 라벨 셋.</summary>
    public static GameDefs Defs(BlinkRulesDef? rules = null, bool noBlink = false)
    {
        var d = CombatKit.Defs();
        var labels = new Dictionary<string, StatLabelDef>
        {
            ["blink_charges"] = new() { Label = "최대 스태미나" },
            ["blink_cast"] = new() { Label = "회복 대기", Unit = "s" },
            ["blink_recharge_pct"] = new() { Label = "회복 속도", Format = StatFormat.Pct },
        };
        return new GameDefs
        {
            Rules = d.Rules with { Hero = d.Rules.Hero! with { Blink = noBlink ? null : rules ?? Rules() }, LevelUp = d.Rules.LevelUp! with { StatLabels = labels } },
            Sprites = d.Sprites, SpriteSets = d.SpriteSets, Effects = d.Effects, Projectiles = d.Projectiles,
            Weapons = d.Weapons, Passives = new DefTable<PassiveDef>([.. d.Passives.All, MasteryDef()]), HeroClasses = d.HeroClasses,
            Tilesets = d.Tilesets, Maps = d.Maps, Stages = d.Stages, Enemies = d.Enemies, Rewards = d.Rewards, Pickups = d.Pickups,
        };
    }

    /// <summary>무기 없는 시험 월드(쏘지 않음), 주인공을 맵 가운데에. <paramref name="nav"/> 를 주면 내비를 바꿔 끼움.</summary>
    public static TestWorld World(GameDefs? defs = null, Func<World, INavWorld>? nav = null, ulong seed = 1)
    {
        var t = CombatKit.World(defs ?? Defs(), seed, b =>
        {
            b.WithPresentation().WithSystem(SimPhase.Locomotion, new HeroMotion());
            if (nav is not null) b.Setup(w => w.Nav = nav(w));
        });
        CombatKit.ClearWeapons(t.World);
        t.PlaceHero(t.World.MapSize * 0.5f);
        return t;
    }

    // 전투 전용 시험 월드는 이동 모듈이 없으므로 실제 주인공 이동 단계만 연결한다.
    public sealed class HeroMotion : ISimSystem
    {
        public void Tick(World world)
        {
            Core.Sim.Movement.LocomotionSystem.MoveHero(world.Hero);
            Core.Sim.Heroes.HeroBlink.FinishMovement(world);
        }
    }

    /// <summary>숙련을 칸 0 에 <paramref name="level"/> 로 두고 능력치를 다시 계산(최대 스태미나가 늘면 <c>Recompute</c> 가 채움).</summary>
    public static void SetMastery(World world, int level)
    {
        world.Hero.Passives[0] = new PassiveSlot { Def = world.Defs.Passives.Get(Mastery), Level = level };
        Core.Sim.Heroes.HeroStats.Recompute(world);
    }

    public static PlayerCommand Blink(Vector2 move = default) => new(move, CommandButtons.Blink);

    public static PlayerCommand Walk(Vector2 move) => new(move);
}

/// <summary>x = <paramref name="wallX"/> 에 세로 벽이 있는 내비(그 왼쪽만 걸을 수 있음 — clearance = 벽까지 거리). 나머지는 <paramref name="inner"/>.</summary>
public sealed class WallXNav(INavWorld inner, float wallX) : INavWorld
{
    public float Clearance(Vector2 p) => MathF.Min(inner.Clearance(p), wallX - p.X);
    public bool HasClearLine(Vector2 a, Vector2 b, float radius) => Clearance(a) >= radius && Clearance(b) >= radius;
    public bool ProjectileLineClear(Vector2 a, Vector2 b) => a.X < wallX && b.X < wallX;
    public bool IsInsideMap(Vector2 p) => inner.IsInsideMap(p);
    public float PathLength(Vector2 from, Vector2 to, float radius, float maxLength) => inner.PathLength(from, to, radius, maxLength);
    public float PathLengthToHero(Vector2 from, float radius, float maxLength) => inner.PathLengthToHero(from, radius, maxLength);
    public bool TryPathStep(Vector2 from, Vector2 to, float radius, out Vector2 next) => inner.TryPathStep(from, to, radius, out next);
}

/// <summary>
/// 얇은 벽(2026-11-15 순간이동 벽 넘기): x ∈ [wallX, wallX + thick] 만 막힘. <paramref name="sealedBeyond"/> 면 벽 너머는 걸어서 못 닿는 주머니(길 길이 ∞).
/// </summary>
public sealed class ThinWallNav(INavWorld inner, float wallX, float thick, bool sealedBeyond) : INavWorld
{
    private float Wall(Vector2 p) => p.X < wallX ? wallX - p.X : p.X > wallX + thick ? p.X - wallX - thick : -1f;
    public float Clearance(Vector2 p) => MathF.Min(inner.Clearance(p), Wall(p));
    public bool HasClearLine(Vector2 a, Vector2 b, float radius) => Clearance(a) >= radius && Clearance(b) >= radius && (a.X < wallX) == (b.X < wallX);
    public bool ProjectileLineClear(Vector2 a, Vector2 b) => (a.X < wallX) == (b.X < wallX);
    public bool IsInsideMap(Vector2 p) => inner.IsInsideMap(p);
    public float PathLength(Vector2 from, Vector2 to, float radius, float maxLength) =>
        sealedBeyond && (from.X > wallX) != (to.X > wallX) ? float.PositiveInfinity : inner.PathLength(from, to, radius, maxLength);
    public float PathLengthToHero(Vector2 from, float radius, float maxLength) => inner.PathLengthToHero(from, radius, maxLength);
    public bool TryPathStep(Vector2 from, Vector2 to, float radius, out Vector2 next) => inner.TryPathStep(from, to, radius, out next);
}
