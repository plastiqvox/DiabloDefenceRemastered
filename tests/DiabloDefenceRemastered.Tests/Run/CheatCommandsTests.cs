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
    public void Shop_WarpsToClearedNormalRoom_AndKeepsHeroAndShards()
    {
        var defs = RoomActs.Defs();
        var act = defs.Stages.Get(RoomActs.Act1Id);
        act = act with { Rewards = act.Rewards with { RoomShards = new RoomShardsDef { Base = 5, PerRoom = 1 } } };
        var modules = Modules();
        modules.SetHeroCarry(new FakeHeroCarry());
        var s = new RunSession(defs, modules, new RunStart(11, act, null, RunOptions.Default, 2));
        s.World.Hero.Gold = 123;
        var result = CheatCommands.Run(s, "SHOP");
        Assert.Equal(4, result.WarpTo); // 4번 정예를 건너뛰고 5번 일반 방
        Assert.Equal(RewardKind.Merchant, result.ShopReward!.Kind);
        s.Warp(result.WarpTo!.Value, result.ShopReward);
        var w = s.World;
        var room = w.Room!;
        Assert.Equal(RoomPhase.Reward, room.Phase);
        Assert.False(room.SpawningOpen);
        Assert.Equal(0, room.ClearTick);
        Assert.NotNull(room.Shop);
        Assert.NotEmpty(room.Shop.Cards);
        Assert.Equal(room.Shop.Place?.Front ?? room.RewardSpot, w.Hero.Pos);
        Assert.Equal(w.Hero.Pos, w.Hero.PrevPos);
        Assert.Equal(123, w.Hero.Gold);
        Assert.Equal(0, w.RunStats.Shards);
        Assert.Equal(1, s.Run.MerchantRoomsThisAct);
        for (var i = 0; i < 150; i++) StageStepper.AppTick(w, PlayerCommand.None);
        Assert.Equal(RoomPhase.Reward, room.Phase);
        foreach (var enemy in w.Enemies.Items) Assert.False(enemy.IsAlive);
        s.Warp(5);
        Assert.Null(s.World.Room!.Shop);
        Assert.Equal(4, CheatCommands.Run(s, "shop").WarpTo); // 보스 방에서는 마지막 일반 방
        Assert.Equal("shop", CheatCommands.Complete("sho", out _));
        Assert.Contains("shop", CheatCommands.Run(s, "help").Message);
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
        Assert.Contains("fog [on|off]", CheatCommands.Run(Session(), "help").Message);
        Assert.Equal("fog ", CheatCommands.Complete("fo", out _));
        Assert.Equal("fog o", CheatCommands.Complete("fog ", out var fog));
        Assert.Equal(["off", "on"], fog);
        Assert.Equal("fog off", CheatCommands.Complete("FOG of", out _));
        Assert.Contains("fps [on|off]", CheatCommands.Run(Session(), "help").Message);
        Assert.Equal("fps ", CheatCommands.Complete("fp", out _));
        Assert.Equal("fps o", CheatCommands.Complete("fps ", out var fps));
        Assert.Equal(["off", "on"], fps);
        Assert.Equal("fps on", CheatCommands.Complete("FPS on", out _));
        Assert.Equal("room", CheatCommands.Complete("ro", out var c2));          // room · rooms
        Assert.Equal(["room", "rooms"], c2);
        Assert.Equal("room", CheatCommands.Complete("room", out var c3));
        Assert.Equal(2, c3.Count);
        Assert.Equal("zz", CheatCommands.Complete("zz", out var c4));
        Assert.Empty(c4);
        Assert.Equal("room 3", CheatCommands.Complete("room 3", out _));        // 둘째 낱말 후보가 없는 명령은 그대로
        Assert.Equal("kill ", CheatCommands.Complete("KI", out _));             // 대소문자 무시(kill 은 2026-12-03 부터 원소 인자를 받아 띄어쓰기까지)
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

    /// <summary>
    /// 2026-11-29 learn: 주문·패시브 새로 배우기(레벨, 앞부분 id), 이미 가진 것·진화형 거절, 줄이 꽉 차면 준 칸(키·id)이나 기본(가장 낮은 레벨)을 버림. Tab 은 안 가진 id.
    /// </summary>
    [Fact]
    public void Learn_WeaponsAndPassives_ReplaceWhenFull()
    {
        var baseWeapon = TestDefs.Weapon("spell_a") with { MaxLevel = 5 };
        var s = new RunSession(RoomActs.Defs(
            extraWeapons: [baseWeapon, TestDefs.Weapon("spell_b") with { MaxLevel = 3 }, TestDefs.Weapon("spell_c"), TestDefs.Weapon("spell_d"),
                           TestDefs.Weapon("spell_e"), TestDefs.Weapon("spell_evo") with { BaseWeapon = DefRef<WeaponDef>.To(baseWeapon) }],
            extraPassives: [TestDefs.Trait("aura_a") with { Trait = false, MaxLevel = 4 }, TestDefs.Trait("aura_b") with { Trait = false }]),
            Modules(), new RunStart(11, RoomActs.Defs().Stages.Get(RoomActs.Act1Id), null, RunOptions.Default, 0));
        var hero = s.World.Hero;
        for (var i = 0; i < WeaponSlots.SlotCount; i++) hero.Weapons[i] = new WeaponSlot { MaxedAtTick = -1 };
        for (var i = 0; i < PassiveSlots.SlotCount; i++) hero.Passives[i] = default;
        hero.WeaponSlotsOpen = 4;
        hero.PassiveSlotsOpen = 1;

        Assert.Equal("배움: Q spell_a 3/5", CheatCommands.Run(s, "learn spell_a 3").Message);
        Assert.Equal("배움: W spell_b 1/3", CheatCommands.Run(s, "learn spell_b").Message);
        Assert.StartsWith("이미 가진", CheatCommands.Run(s, "learn spell_a").Message);
        Assert.StartsWith("여럿", CheatCommands.Run(s, "learn spell").Message);
        Assert.Contains("진화형", CheatCommands.Run(s, "learn spell_evo").Message);
        Assert.StartsWith("모르는", CheatCommands.Run(s, "learn zz").Message);
        CheatCommands.Run(s, "learn spell_c 2");
        CheatCommands.Run(s, "learn spell_d 2");
        // 주문 줄이 꽉 참: 기본은 레벨이 가장 낮은 칸(W spell_b 1), 키를 주면 그 칸
        Assert.EndsWith("(버림 spell_b)", CheatCommands.Run(s, "learn spell_e").Message);
        Assert.Equal(-1, DiabloDefenceRemastered.Core.Sim.Progression.Build.WeaponSlotOf(hero, "spell_b"));
        Assert.EndsWith("(버림 spell_a)", CheatCommands.Run(s, "learn spell_b q").Message);
        Assert.Contains("줄에 없다", CheatCommands.Run(s, "learn spell_a aura_a").Message);

        // 패시브: 레벨은 최대에서 자름, 한 칸뿐이면 준 id 를 버림
        Assert.Equal("배움: 패시브 aura_a 4/4", CheatCommands.Run(s, "learn aura_a 9").Message);
        Assert.Equal("배움: 패시브 aura_b 1/1 (버림 aura_a)", CheatCommands.Run(s, "learn aura_b aura_a").Message);
        Assert.Equal(-1, DiabloDefenceRemastered.Core.Sim.Progression.Build.PassiveSlotOf(hero, "aura_a"));

        Assert.Equal("learn aura_a", CheatCommands.Complete("learn aura", out _, s));   // 가진 aura_b 는 후보에서 빠짐
    }

    /// <summary>2026-12-03 디버깅 명령: kill fire|ice|hit N 은 가까운 N 마리를 피해로 죽은 것처럼(죽을 때 몸 상태), burn·freeze 는 피해 없는 상태, spawn … at, hold.</summary>
    [Fact]
    public void Kill_Element_Status_SpawnAt_Hold()
    {
        var s = Session();
        var w = s.World;
        foreach (var e in w.Enemies.Items) e.Removed = true;   // 방이 처음 부른 적은 치움
        Assert.Contains("4 마리 소환", CheatCommands.Run(s, $"spawn {TestDefs.EnemyId} 4 at 10 10").Message);
        var at = w.Arena!.Iso.CellCenter(10, 10);
        foreach (var e in w.Enemies.Items) if (e.IsAlive) Assert.InRange(System.Numerics.Vector2.Distance(e.Pos, at), 0f, 51f);
        Assert.StartsWith("spawn", CheatCommands.Run(s, $"spawn {TestDefs.EnemyId} at 10").Message);   // X Y 가 모자라면 사용법

        Assert.Contains("4 마리 탐", CheatCommands.Run(s, "burn 2").Message);
        foreach (var e in w.Enemies.Items) if (e.IsAlive) Assert.Equal(2f, e.BurnTime);

        w.Hero.Pos = at;
        Assert.Equal("적 2 마리 얼어 깨짐", CheatCommands.Run(s, "kill ice 2").Message);
        var dead = w.Enemies.Items.ToArray().Where(e => e.Dead && !e.Removed).ToArray();
        Assert.Equal(2, dead.Length);
        Assert.All(dead, e => Assert.Equal(DeathMark.Shatter, e.DeathMark));
        Assert.All(dead, e => Assert.Equal(KillCause.Damage, e.KillCause));
        Assert.Equal("적 2 마리 타 죽음", CheatCommands.Run(s, "kill fire").Message);
        Assert.Contains(w.Enemies.Items.ToArray(), e => e.Dead && e.DeathMark == DeathMark.Burnt);
        Assert.StartsWith("kill [fire", CheatCommands.Run(s, "kill zz").Message);

        Assert.False(s.CheatHold);
        Assert.Equal("자동 조작 제자리 켬", CheatCommands.Run(s, "hold").Message);
        Assert.True(s.CheatHold);
        CheatCommands.Run(s, "hold");
        Assert.False(s.CheatHold);
    }

    /// <summary>2026-12-03 디버깅 도구: pause 는 켜고 끄기(남은 step 지움), step N 은 멈추고 N 틱을 쌓음(상한), slow X|off.</summary>
    [Fact]
    public void Pause_Step_Slow()
    {
        var s = Session();
        Assert.StartsWith("멈춤", CheatCommands.Run(s, "pause").Message);
        Assert.True(s.CheatPaused);
        Assert.Equal(0, s.CheatSteps);
        Assert.Equal("멈춤 풂", CheatCommands.Run(s, "pause").Message);
        Assert.False(s.CheatPaused);

        CheatCommands.Run(s, "step");
        Assert.True(s.CheatPaused);
        Assert.Equal(1, s.CheatSteps);
        CheatCommands.Run(s, "step 10");
        Assert.Equal(11, s.CheatSteps);
        CheatCommands.Run(s, "step 99999");
        Assert.Equal(CheatCommands.MaxSteps, s.CheatSteps);
        CheatCommands.Run(s, "pause");
        CheatCommands.Run(s, "pause");
        Assert.Equal(0, s.CheatSteps);   // 다시 멈추면 앞의 step 은 버림

        Assert.Equal("느리게 꺼짐 — slow X|off", CheatCommands.Run(s, "slow").Message);
        Assert.Equal("느리게 ×0.25", CheatCommands.Run(s, "slow 0.25").Message);
        Assert.Equal(0.25f, s.CheatSlow);
        CheatCommands.Run(s, "slow 0.001");
        Assert.Equal(CheatCommands.SlowMin, s.CheatSlow);
        Assert.StartsWith("모르는 값", CheatCommands.Run(s, "slow zz").Message);
        Assert.Equal(CheatCommands.SlowMin, s.CheatSlow);   // 틀린 값은 그대로 둠
        Assert.Equal("느리게 끔", CheatCommands.Run(s, "slow off").Message);
        Assert.Null(s.CheatSlow);
        CheatCommands.Run(s, "slow 0.5");
        CheatCommands.Run(s, "slow 1");
        Assert.Null(s.CheatSlow);

        Assert.Equal("slow off", CheatCommands.Complete("slow o", out _));
        Assert.Equal("reload room", CheatCommands.Complete("reload r", out _));
        Assert.Equal("step ", CheatCommands.Complete("ste", out _));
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
