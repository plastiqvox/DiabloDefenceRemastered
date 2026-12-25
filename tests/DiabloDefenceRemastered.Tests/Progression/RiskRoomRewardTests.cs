using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Progression;
using DiabloDefenceRemastered.Tests.Combat;

namespace DiabloDefenceRemastered.Tests.Progression;

/// <summary>
/// 위험 방(2026-12-03 gdd 74.4 — <c>rules.rooms.rewards.risk</c>, 2026-12-03 리뷰 "보상 2배가 확인되지 않음"): 그 방 보상을 <c>times</c> 번 받고(마법서 = 창 둘, 상자 = 물약 둘),
/// 적 체력·피해가 방 성장 위에 <c>hp_mul</c>·<c>damage_mul</c> 로 세진다. 위험 방이 아니면 한 번·배율 없음.
/// </summary>
public class RiskRoomRewardTests
{
    private const float HpMul = 1.5f, DamageMul = 1.25f;

    /// <summary>전투 시험 정의 + 위험 문 규칙 + 첫 액트에 방 순번 성장(위험 배율은 그 갈래에서 곱함).</summary>
    private static GameDefs Defs()
    {
        var d = CombatKit.Defs();
        var rooms = d.Rules.Rooms!;
        var risk = new RiskDoorDef
        {
            Chance = 1f, HpMul = HpMul, DamageMul = DamageMul, Times = 2,
            Kinds = [RewardKind.WeaponCards, RewardKind.WeaponBundle, RewardKind.MetaShards],
        };
        var stages = d.Stages.All.Select((s, i) => i == 0 ? s with { Scaling = s.Scaling with { RoomHp = 0.1f, RoomDamage = 0.1f } } : s).ToList();
        return new GameDefs
        {
            Rules = d.Rules with { Rooms = rooms with { Rewards = rooms.Rewards with { Risk = risk } } },
            Sprites = d.Sprites, SpriteSets = d.SpriteSets, Effects = d.Effects, Projectiles = d.Projectiles, Tilesets = d.Tilesets, Maps = d.Maps,
            Enemies = d.Enemies, Affixes = d.Affixes, Buffs = d.Buffs, Weapons = d.Weapons, Passives = d.Passives, Evolutions = d.Evolutions,
            Pickups = d.Pickups, DropTables = d.DropTables, Stages = new DefTable<StageDef>(stages), Sounds = d.Sounds, Music = d.Music,
            HeroClasses = d.HeroClasses, Rewards = d.Rewards, ItemBases = d.ItemBases, ItemAffixes = d.ItemAffixes, Merchants = d.Merchants,
        };
    }

    private static TestWorld Room(GameDefs defs, string rewardId, bool risk) =>
        new TestWorldBuilder().WithSeed(5).WithDefs(defs).WithRoom(RoomPhase.Reward, reward: defs.Rewards.Get(rewardId), fakeSpawner: false, risk: risk)
            .WithModules(CombatKit.Modules()).WithSystem(SimPhase.DeathHooks, new FakeDeathHooks()).Build();

    [Fact]
    public void Tome_RiskRoom_TwoWindows()
    {
        var defs = Defs();
        foreach (var risk in new[] { false, true })
        {
            var t = Room(defs, TestDefs.RewardTomeId, risk);
            var w = t.World;
            Assert.Equal(risk, w.Room!.Risk);
            var p = (ProgressionService)w.Progression!;
            p.CollectReward(w.Room.Reward!);
            Assert.Equal(risk ? 2 : 1, p.PendingRewards);
        }
    }

    [Fact]
    public void Chest_RiskRoom_TwicePotions_OtherRewardNotDoubled()
    {
        var defs = Defs();
        int Potions(bool risk, bool roomReward)
        {
            var t = Room(defs, TestDefs.RewardChestId, risk);
            var w = t.World;
            var h = w.Hero;
            h.Potions = h.ManaPotions = h.RejuvPotions = 0;
            var reward = roomReward ? w.Room!.Reward! : defs.Rewards.Get(TestDefs.RewardChestId) with { };   // 같은 정의라도 이 방 보상(같은 객체)이 아니면 한 번
            ((ProgressionService)w.Progression!).CollectReward(reward);
            return h.Potions + h.ManaPotions + h.RejuvPotions;
        }
        var once = Potions(risk: false, roomReward: true);
        Assert.True(once >= 1);
        Assert.Equal(2 * once, Potions(risk: true, roomReward: true));
        Assert.Equal(once, Potions(risk: true, roomReward: false));
    }

    [Fact]
    public void Enemy_RiskRoom_HpAndDamageMultiplied()
    {
        var defs = Defs();
        (float Hp, float Dmg) Spawn(bool risk)
        {
            var t = Room(defs, TestDefs.RewardTomeId, risk);
            var w = t.World;
            var e = EnemyFactory.Create(w, w.Defs.Enemies.Get(TestDefs.EnemyId), EnemyRank.Normal, [], w.Hero.Pos + new Vector2(120f, 0f),
                                        new SpawnContext(SpawnSource.Interval, EntityId.None));
            return (e.MaxHp, e.DamageMul);
        }
        var normal = Spawn(false);
        var risky = Spawn(true);
        Assert.InRange(risky.Hp, normal.Hp * HpMul - 1f, normal.Hp * HpMul + 1f);   // 체력은 정수로 반올림
        Assert.Equal(normal.Dmg * DamageMul, risky.Dmg, 3);
    }
}
