namespace DiabloDefenceRemastered.Tests.Run;

/// <summary>
/// 위험 문(2026-12-03 사용자 "위험 문 추가", gdd 74.4 — <c>rules.rooms.rewards.risk</c>): 문 단계에 출구 하나가 위험 문이 되고(늘 안전한 문이 남음),
/// 그 문으로 나가면 다음 방이 <c>RoomState.Risk</c>. 위험 문 난수는 판 흐름·방 난수와 따로(<c>RunSeeds.Risk</c>).
/// </summary>
public class RiskDoorTests
{
    private static ModuleContext Modules()
    {
        var m = new ModuleContext();
        m.AddWorldInstaller((w, _) =>
        {
            w.Presentation.Enabled = false;
            w.Nav = new StraightNav(w.Arena!.Iso);
            w.Spatial = new BruteForceSpatial(w);
            w.Spawner = new FakeSpawner(w);
        });
        m.SetHeroCarry(new FakeHeroCarry());
        return m;
    }

    /// <summary>RoomActs 정의에 위험 문 규칙(늘 생김, 첫 방부터, 보상 종류 = 액트 가중표의 셋 모두)을 단다.</summary>
    private static GameDefs WithRisk(float chance)
    {
        var basic = RoomActs.Defs();
        var rooms = basic.Rules.Rooms!;
        var risk = new RiskDoorDef
        {
            Chance = chance, FirstRoom = 0, HpMul = 1.4f, DamageMul = 1.3f, Times = 2,
            Kinds = [RewardKind.WeaponCards, RewardKind.WeaponBundle, RewardKind.HealNextRoom, RewardKind.MetaShards],
        };
        return new GameDefs
        {
            Rules = basic.Rules with { Rooms = rooms with { Rewards = rooms.Rewards with { Risk = risk } } },
            Sprites = basic.Sprites, SpriteSets = basic.SpriteSets, Weapons = basic.Weapons, Passives = basic.Passives,
            HeroClasses = basic.HeroClasses, Tilesets = basic.Tilesets, Maps = basic.Maps, Enemies = basic.Enemies, Rewards = basic.Rewards,
            Pickups = basic.Pickups, ItemBases = basic.ItemBases, ItemAffixes = basic.ItemAffixes, Merchants = basic.Merchants, Stages = basic.Stages,
        };
    }

    private static RunSession Session(GameDefs defs, ulong seed) =>
        new(defs, Modules(), new RunStart(seed, defs.Stages.Get(RoomActs.Act1Id), null, RunOptions.Default, 0));

    /// <summary>첫 방을 문 단계까지(보상 물체는 치워 문을 막지 않게).</summary>
    private static void ToDoors(World w)
    {
        for (var i = 0; i < 60 * 200 && w.Room!.Phase != RoomPhase.Doors; i++)
        {
            if (w.Room.Phase == RoomPhase.Reward)
                for (var k = 0; k < w.Pickups.Count; k++)
                    if (w.Pickups[k].GatesExit) w.Pickups.Remove(w.Pickups[k].Id);
            StageStepper.AppTick(w, PlayerCommand.None);
        }
        Assert.Equal(RoomPhase.Doors, w.Room!.Phase);
    }

    [Fact]
    public void RiskSeed_Deterministic_InUnitRange_DiffersByRoom()
    {
        var a = RunSeeds.Risk(7, 1, 3);
        Assert.Equal(a, RunSeeds.Risk(7, 1, 3));
        Assert.NotEqual(a, RunSeeds.Risk(7, 1, 4));
        for (ulong s = 1; s <= 200; s++)
        {
            var (roll, pick) = RunSeeds.Risk(s, 1, 2);
            Assert.InRange(roll, 0f, 0.99999994f);
            Assert.InRange(pick, 0f, 0.99999994f);
        }
    }

    [Fact]
    public void AlwaysRisk_ExactlyOneRiskExit_ExitThroughIt_NextRoomIsRisk()
    {
        var checkedRuns = 0;
        for (ulong seed = 1; seed <= 12; seed++)
        {
            var s = Session(WithRisk(1f), seed);
            var w = s.World;
            ToDoors(w);
            var exits = w.Room!.Exits;
            if (exits.Count < 2 || exits[0].NextKind != RoomKind.Normal)
            {
                Assert.DoesNotContain(exits, e => e.Risk);                                  // 출구 하나·정예 앞 문은 위험 문 없음
                continue;
            }
            Assert.Single(exits, e => e.Risk);                                              // 늘 안전한 문이 남음
            var risky = exits.ToList().FindIndex(e => e.Risk);
            StageStepper.AppTick(w, new PlayerCommand(Vector2.Zero, CommandButtons.Exit, (byte)risky));
            s.Advance();
            Assert.True(s.World.Room!.Risk);
            Assert.False(s.Run.NextRisk);
            checkedRuns++;
        }
        Assert.True(checkedRuns > 0);
    }

    /// <summary>원소 표시 문(2026-12-04 — gdd 74.4)도 같은 길: 고른 문의 <c>Tag</c> 가 다음 방 <c>RoomState.Tag</c> 로 가고, 판 상태에는 남지 않는다. 원소 난수도 따로 흐름.</summary>
    [Fact]
    public void ChosenExitTag_CarriedToNextRoom_ElementSeedSeparate()
    {
        var s = Session(RoomActs.Defs(), 3);
        var w = s.World;
        ToDoors(w);
        var exits = w.Room!.Exits;
        Assert.DoesNotContain(exits, e => e.Tag is not null);                                   // 진행 모듈이 없으면 원소 표시 없음
        w.Room.Exits = exits.Select((e, i) => e with { Tag = i == 0 ? Element.Cold : null }).ToArray();
        StageStepper.AppTick(w, new PlayerCommand(Vector2.Zero, CommandButtons.Exit, 0));
        s.Advance();
        Assert.Equal(Element.Cold, s.World.Room!.Tag);
        Assert.Null(s.Run.NextTag);

        var a = RunSeeds.Element(7, 1, 3, 0);
        Assert.Equal(a, RunSeeds.Element(7, 1, 3, 0));
        Assert.NotEqual(a, RunSeeds.Element(7, 1, 3, 1));                                       // 문마다 다름
        Assert.NotEqual(a, RunSeeds.Risk(7, 1, 3));
    }

    [Fact]
    public void SafeExit_NextRoomNotRisk_NoRiskRule_NoRiskDoors_SameRewards()
    {
        var withRisk = Session(WithRisk(1f), 3);
        var without = Session(RoomActs.Defs(), 3);
        ToDoors(withRisk.World);
        ToDoors(without.World);
        Assert.DoesNotContain(without.World.Room!.Exits, e => e.Risk);
        Assert.Equal(without.World.Room.Exits.Select(e => e.Reward?.Id), withRisk.World.Room!.Exits.Select(e => e.Reward?.Id));   // 위험 문이 보상 뽑기를 밀지 않음
        var safe = withRisk.World.Room.Exits.ToList().FindIndex(e => !e.Risk);
        StageStepper.AppTick(withRisk.World, new PlayerCommand(Vector2.Zero, CommandButtons.Exit, (byte)safe));
        withRisk.Advance();
        Assert.False(withRisk.World.Room!.Risk);
    }
}
