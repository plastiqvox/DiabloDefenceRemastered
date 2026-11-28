using DiabloDefenceRemastered.Core.Dev;

namespace DiabloDefenceRemastered.Tests.Run;

/// <summary>
/// 치트 콘솔 명령(2026-11-15 임시 — "패턴보고 싶은데 치트키로 넘어가게", "`로 퀘이크처럼"): clear 는 보상 단계로, next·room·boss 는 같은 액트 방으로
/// (지금 방은 문 없이 닫음, 짐 유지), god 은 다음 방에도 이어짐. 합성 액트(<see cref="RoomActs"/>).
/// </summary>
public class CheatCommandsTests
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
        return m;
    }

    private static RunSession Session() =>
        new(RoomActs.Defs(), Modules(), new RunStart(11, RoomActs.Defs().Stages.Get(RoomActs.Act1Id), null, RunOptions.Default, 0));

    [Fact]
    public void Clear_SurviveGoesToReward_OnlyBeforeReward()
    {
        var s = Session();
        var w = s.World;
        for (var i = 0; i < 5 * 60 && w.Room!.Phase != RoomPhase.Survive; i++) StageStepper.AppTick(w, PlayerCommand.None);
        Assert.Equal(RoomPhase.Survive, w.Room!.Phase);

        var r = CheatCommands.Run(s, "clear");
        Assert.Equal("방 클리어", r.Message);
        Assert.Null(r.WarpTo);
        Assert.Equal(RoomPhase.Reward, w.Room.Phase);
        foreach (var e in w.Enemies.Items) Assert.False(e.IsAlive);
        Assert.NotEqual("방 클리어", CheatCommands.Run(s, "clear").Message);   // 이미 보상 단계
    }

    [Fact]
    public void NextRoomBoss_WarpKeepsActAndClosesRoomWithoutDoor()
    {
        var s = Session();
        var count = s.Run.Act.Rooms.Count;
        Assert.True(count >= 3);

        var r = CheatCommands.Run(s, "next");
        Assert.Equal(1, r.WarpTo);
        s.Warp(r.WarpTo!.Value);
        Assert.Equal(1, s.Run.RoomIndex);
        Assert.Single(s.Run.Rooms);
        Assert.Null(s.Run.Rooms[0].Door);                    // 문 없이 닫음

        r = CheatCommands.Run(s, "room 3");
        Assert.Equal(2, r.WarpTo);
        s.Warp(2);
        Assert.Equal(2, s.Run.RoomIndex);

        Assert.Equal(count - 1, CheatCommands.Run(s, "boss").WarpTo);
        Assert.Null(CheatCommands.Run(s, $"room {count + 1}").WarpTo);   // 범위 밖
        Assert.Null(CheatCommands.Run(s, "room x").WarpTo);
        Assert.StartsWith("모르는 명령", CheatCommands.Run(s, "fly").Message);
        Assert.Contains("clear", CheatCommands.Run(s, "help").Message);
        Assert.Contains("3:", CheatCommands.Run(s, "rooms").Message);
    }

    [Fact]
    public void God_TogglesAndCarriesToNextRoom()
    {
        var s = Session();
        Assert.False(s.World.Options.God);
        Assert.Equal("무적 켬", CheatCommands.Run(s, "GOD ").Message);   // 대소문자·띄어쓰기 무시
        Assert.True(s.World.Options.God);
        s.Warp(1);
        Assert.True(s.World.Options.God);
        Assert.Equal("무적 끔", CheatCommands.Run(s, "god").Message);
        Assert.False(s.World.Options.God);
    }

    /// <summary>2026-11-28 Tab 자동 완성: 하나면 끝까지(값 받는 명령은 띄어쓰기), 여럿이면 공통 앞부분 + 후보, sight 뒤는 reset, 없으면 그대로.</summary>
    [Fact]
    public void Complete_CommandNames_SightReset_Ambiguous()
    {
        Assert.Equal("clear", CheatCommands.Complete("cl", out var c1));
        Assert.Empty(c1);
        Assert.Equal("sight ", CheatCommands.Complete("si", out _));
        Assert.Equal("sight reset", CheatCommands.Complete("sight r", out _));
        Assert.Equal("room", CheatCommands.Complete("ro", out var c2));          // room · rooms
        Assert.Equal(["room", "rooms"], c2);
        Assert.Equal("room", CheatCommands.Complete("room", out var c3));
        Assert.Equal(2, c3.Count);
        Assert.Equal("zz", CheatCommands.Complete("zz", out var c4));
        Assert.Empty(c4);
        Assert.Equal("room 3", CheatCommands.Complete("room 3", out _));        // 둘째 낱말 후보가 없는 명령은 그대로
        Assert.Equal("kill", CheatCommands.Complete("KI", out _));              // 대소문자 무시
    }

    /// <summary>2026-11-28 weapon: 키·id·all 대상, +N·N·max·-N, 범위(1..max) 자르기, 없는 대상. Tab 은 가진 무기 id 까지.</summary>
    [Fact]
    public void Weapon_LevelsByKeyIdAll_Clamps()
    {
        var s = Session();
        var hero = s.World.Hero;
        for (var i = 0; i < WeaponSlots.SlotCount; i++) hero.Weapons[i] = new WeaponSlot { MaxedAtTick = -1 };
        hero.Weapons[0] = new WeaponSlot { Def = TestDefs.Weapon("bolt_a") with { MaxLevel = 8 }, Level = 1, MaxedAtTick = -1 };
        hero.Weapons[1] = new WeaponSlot { Def = TestDefs.Weapon("bolt_b") with { MaxLevel = 5 }, Level = 2, MaxedAtTick = -1 };

        Assert.Equal("Q bolt_a 1/8 · W bolt_b 2/5", CheatCommands.Run(s, "weapon").Message);
        CheatCommands.Run(s, "weapon q");
        Assert.Equal(2, hero.Weapons[0].Level);
        CheatCommands.Run(s, "weapon bolt_a +3");
        Assert.Equal(5, hero.Weapons[0].Level);
        CheatCommands.Run(s, "weapon 2 4");
        Assert.Equal(4, hero.Weapons[1].Level);
        CheatCommands.Run(s, "weapon all -10");
        Assert.Equal(1, hero.Weapons[0].Level);
        Assert.Equal(1, hero.Weapons[1].Level);
        CheatCommands.Run(s, "weapon max");
        Assert.Equal(8, hero.Weapons[0].Level);
        Assert.Equal(5, hero.Weapons[1].Level);
        Assert.True(hero.Weapons[0].MaxedAtTick >= 0);
        Assert.StartsWith("무기 'e' 없음", CheatCommands.Run(s, "weapon e").Message);
        Assert.StartsWith("weapon 대상", CheatCommands.Run(s, "weapon q abc").Message);

        Assert.Equal("weapon bolt_", CheatCommands.Complete("weapon bo", out var c, s));
        Assert.Equal(["bolt_a", "bolt_b"], c);
    }

    /// <summary>2026-11-28 spawn·kill·heal·gold·lvup.</summary>
    [Fact]
    public void Spawn_Kill_Heal_Gold_LevelUp()
    {
        var s = Session();
        var w = s.World;
        int Alive() => w.Enemies.Items.ToArray().Count(e => e.IsAlive);
        var before = Alive();
        Assert.Contains("3 마리 소환", CheatCommands.Run(s, $"spawn {TestDefs.EnemyId} 3").Message);
        Assert.Equal(before + 3, Alive());
        Assert.Contains("정예", CheatCommands.Run(s, "spawn test_en elite").Message);   // 앞부분이 하나만 맞으면
        Assert.Contains(w.Enemies.Items.ToArray(), e => e.IsAlive && e.Rank == EnemyRank.Elite);
        Assert.StartsWith("모르는 적", CheatCommands.Run(s, "spawn zz").Message);
        Assert.Equal($"spawn {TestDefs.EnemyId}", CheatCommands.Complete("spawn test_en", out _, s));

        CheatCommands.Run(s, "kill");
        Assert.Equal(0, Alive());

        w.Hero.Hp = 1f;
        CheatCommands.Run(s, "heal");
        Assert.Equal(w.Hero.MaxHp, w.Hero.Hp);

        var gold = w.Hero.Gold;
        CheatCommands.Run(s, "gold 500");
        Assert.Equal(gold + 500, w.Hero.Gold);

        Assert.Equal("레벨이 없는 판이다", CheatCommands.Run(s, "lvup").Message);   // 이 합성 월드에는 진행(전투 모듈)이 없다
        var p = new DiabloDefenceRemastered.Core.Sim.Progression.ProgressionService(w);
        w.Progression = p;
        var level = p.Level;
        CheatCommands.Run(s, "lvup 2");
        Assert.Equal(level + 2, p.Level);
        Assert.Equal(2, p.PendingLevelUps);
    }

    /// <summary>2026-11-28 sight: 정하기·늘리기·범위 자르기, 시야(VisibilityField)에 다음 틱 반영, 조명 바꾸기보다 우선, 다음 방에도 이어짐, reset 은 정의 값.</summary>
    [Fact]
    public void Sight_SetsRadius_BeatsLightChange_CarriesToNextRoom_Resets()
    {
        var s = Session();
        var basis = s.World.Lighting.HeroLightRadius;
        Assert.Contains($"시야 {basis:0}", CheatCommands.Run(s, "sight").Message);

        CheatCommands.Run(s, "sight 600");
        Assert.Equal(600f, s.World.Lighting.HeroLightRadius);
        StageStepper.AppTick(s.World, PlayerCommand.None);
        Assert.Equal(600f, s.World.Visibility.Radius);

        CheatCommands.Run(s, "sight -100");
        Assert.Equal(500f, s.World.Lighting.HeroLightRadius);
        CheatCommands.Run(s, "sight 99999");
        Assert.Equal(CheatCommands.SightMax, s.World.Lighting.HeroLightRadius);
        CheatCommands.Run(s, "sight 500");

        s.World.Lighting.HeroLightRadius = 123f;                       // 조명 바꾸기 이벤트가 쓰는 길
        Assert.Equal(500f, s.World.Lighting.HeroLightRadius);
        Assert.Equal(123f, s.World.Lighting.HeroLightRadiusBase);

        s.Warp(1);
        Assert.Equal(500f, s.World.Lighting.HeroLightRadius);

        Assert.Contains("sight N", CheatCommands.Run(s, "sight abc").Message);
        CheatCommands.Run(s, "sight reset");
        Assert.Null(s.CheatSight);
        Assert.Equal(s.World.Lighting.HeroLightRadiusBase, s.World.Lighting.HeroLightRadius);
    }
}
