using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Art;

/// <summary>WP5 데이터(<c>sprites/objects.json</c> — 보상 물체 대체 그림)와 액트 미리 읽기 목록(7.5).</summary>
public class ArtDataTests
{
    [Theory]
    [InlineData("rotfeast", 2)]
    [InlineData("blackash", 3)]
    [InlineData("skeleton_king", 4)]
    public void BossPreload_SkipsRoadsAndOtherFloors(string id, int home)
    {
        var stages = RealArtDefs.Defs.Stages;
        Assert.False(ActPreload.HasBoss(stages.Get("stage_shrine"), 0, id));
        Assert.False(ActPreload.HasBoss(stages.Get("stage_forest"), 0, id));
        var cathedral = stages.Get("stage_cathedral");
        for (int floor = 1; floor <= 4; floor++)
            Assert.Equal(home == floor, ActPreload.HasBoss(cathedral, floor, id));
        Assert.True(ActPreload.HasBoss(cathedral, 0, id));
        Assert.True(ActPreload.HasBoss(null, 0, id));
    }

    [Theory]
    [InlineData("stage_shrine", 0, false)]
    [InlineData("stage_forest", 0, true)]
    [InlineData("stage_cathedral", 1, false)]
    [InlineData("stage_cathedral", 2, true)]
    [InlineData("stage_cathedral", 3, true)]
    [InlineData("stage_cathedral", 4, true)]
    [InlineData(null, 0, true)]
    public void BossBarPreload_FollowsEnemiesWithVisibleBars(string? stageId, int floor, bool expected)
    {
        var defs = RealArtDefs.Defs;
        var scope = stageId is null ? null : ActPreload.ForFloor(defs.Stages.Get(stageId), floor);
        ActPreload.Sprites(defs, scope, null, out var needsBossBar);
        Assert.Equal(expected, needsBossBar);
    }

    [Fact]
    public void FloorPreload_OnlyCurrentBossAndReachableEnemies()
    {
        var defs = RealArtDefs.Defs;
        var stage = defs.Stages.Get("stage_cathedral");
        var all = new HashSet<string>();
        foreach (var floor in stage.Rooms.Select(r => r.Floor).Distinct())
        {
            var scope = ActPreload.ForFloor(stage, floor);
            Assert.All(scope.Rooms, room => Assert.Equal(floor, room.Floor));
            var ids = StageReach.Enemies(scope, defs).Select(e => e.Id).ToHashSet();
            foreach (var boss in stage.Rooms.Where(r => r.Boss is not null || r.Miniboss is not null))
                Assert.Equal(boss.Floor == floor, ids.Contains(boss.Boss?.Id ?? boss.Miniboss!.Id));
            if (floor == 1)
            {
                Assert.Contains("skeleton_archer", ids);
                Assert.DoesNotContain("mourning_bride", ids);
            }
            all.UnionWith(ids);
        }
        Assert.True(all.SetEquals(StageReach.Enemies(stage, defs).Select(e => e.Id)));
        Assert.Same(stage, ActPreload.ForFloor(stage, 0));
    }

    [Fact]
    public void ObjectSprites_StrictGridSheets_CoverRewardIcons()
    {
        var sprites = RealData.Kind<SpriteDef>("sprites/objects.json", "sprites");
        Assert.Equal(sprites.Count, sprites.Select(s => s.Id).Distinct().Count());
        // 단계 2 wp5: 원작 그림(atlas — 바닥 아이템 item_*·물체 obj_*1·상인 towner_*)은 가져오기가 만든 d1/ 아래, 대체 그림(grid)은 exe PNG
        foreach (var s in sprites.Where(s => s.Source == SpriteSource.Atlas))
        {
            Assert.Matches("^(item_|obj_[a-z]+1$|obj_lamp_[a-z]+$|towner_)", s.Id);   // obj_lamp_* = 방 등불 받침·불꽃(2026-11-21)
            Assert.StartsWith("d1/", s.File);
            Assert.Equal(1, s.Directions);
            Assert.True(s.Origin.X >= 0 && s.Origin.X <= s.Frame.X && s.Origin.Y >= 0 && s.Origin.Y <= s.Frame.Y, $"{s.Id} origin 이 칸 밖");
        }
        foreach (var s in sprites.Where(s => s.Source != SpriteSource.Atlas))
        {
            Assert.StartsWith("obj_", s.Id);
            Assert.Equal(SpriteSource.Grid, s.Source);
            Assert.DoesNotContain('/', s.File);                          // 원작 exe PNG = 자원 뿌리 바로 아래
            Assert.EndsWith(".png", s.File);
            Assert.Equal(new Int2(s.Frame.X * s.Directions, s.Frame.Y * s.Frames), s.Sheet);   // 13.5-7 정의끼리: 시트 = 칸 × 개수
            Assert.True(s.Origin.X >= 0 && s.Origin.X <= s.Frame.X && s.Origin.Y >= 0 && s.Origin.Y <= s.Frame.Y, $"{s.Id} origin 이 칸 밖");
        }
        // 설계서 6.18 예의 아이콘·물체 ID(rewards.json·pickups.json 은 WP3 가 이 이름으로 가리킨다)
        string[] expected = ["obj_book_icon", "obj_chest_icon", "obj_potion_icon", "obj_shrine_icon", "obj_shrine_dark_icon",
                             "obj_tome", "obj_chest", "obj_potion", "obj_shrine", "obj_shrine_dark"];
        Assert.Empty(expected.Except(sprites.Select(s => s.Id)));
    }

    [Fact]
    public void BloodOath_BookOpensAtLanding_OnlyInkPulses()
    {
        var defs = RealArtDefs.Defs;
        var reward = defs.Rewards.Get("shrine_fascinating");
        var pickup = reward.Object!.Def;
        var book = pickup.Floor!.Sprite.Def;
        var icon = reward.Icon!.Sprite.Def;
        var light = pickup.Glow!.Light!.Def;
        Assert.Equal("blood_oath", book.Id);
        Assert.Equal("blood_oath_icon", icon.Id);
        Assert.Equal(book.File, icon.File);
        Assert.Same(icon, pickup.Draw.Sprite!.Def);
        Assert.Equal("blood_oath_light", light.Id);
        Assert.Equal(PickupArt.LandTime, pickup.Glow.From);
        Assert.True(pickup.Glow.Heartbeat);
        Assert.True(PickupArt.Heartbeat(0.32f) > PickupArt.Heartbeat(0.59f));
        Assert.True(PickupArt.Heartbeat(0.59f) > PickupArt.Heartbeat(1.1f));
        Assert.Null(pickup.Beam);
        var uses = ActPreload.Sprites(defs, defs.Stages.Get("stage_cathedral"), defs.HeroClasses.Get("sorcerer"));
        Assert.Contains(uses, u => u.Sprite == book);
        Assert.Contains(uses, u => u.Sprite == icon);
        Assert.Contains(uses, u => u.Sprite == light);
    }

    /// <summary>
    /// 단계 2 wp5: 실제 데이터의 액트 미리 읽기에 겉모습 아홉 벌(상인에게 산 장비로 방 안에서 바뀜)·상인 묶음(방 안 상인·문 위 아이콘)·원작 바닥 그림이 다 든다 —
    /// 빠지면 그리기가 <c>TryGetSprite</c> 에서 예외(미리 읽기 누락 버그 — 7.5). 상인 묶음이 빠져 개발 실행이 문 단계에서 멈춘 것을 고친 시험.
    /// </summary>
    [Fact]
    public void ActPreload_RealData_AllLooksMerchantsAndFloorArt()
    {
        var defs = RealArtDefs.Defs;
        var hero = defs.HeroClasses.Get("sorcerer");
        foreach (var stage in defs.Stages.All)
        {
            var uses = ActPreload.Sprites(defs, stage, hero).Select(u => u.Sprite.Id).ToHashSet();
            foreach (var look in hero.Looks.Values)
                foreach (var kind in Enum.GetValues<ClipKind>())
                    if (look.Def.Clips.Get(kind) is { } clip) Assert.Contains(clip.Sprite.Id, uses);
            foreach (var m in defs.Merchants.All)
                if (m.Sprite is { } set) Assert.Contains(set.Def.Clips.Idle!.Sprite.Id, uses);   // 그림이 없는 상인(2026-11-28 구울 넝마주이 — 코드 그림)은 건너뜀
            foreach (var id in new[] { "item_rock", "item_fbook", "loot_chest", "loot_chest_more", "loot_chest_two", "loot_chest_bottle", "loot_chest_bottle_light", "loot_chest_empty", "loot_vault", "loot_vault_three", "loot_vault_empty", "loot_vault_light", "loot_vault_three_light", "loot_heal_light", "loot_gold_few", "loot_gold_pile", "loot_gold_hoard", "loot_heal", "loot_mana", "loot_rejuv", "loot_tome", "loot_elixir" }) Assert.Contains(id, uses);
        }
    }

    [Fact]
    public void ActPreload_ReachableSetsWithVariants_LooseSpritesAll_MapsWithMirrors()
    {
        var walk = TestDefs.Sprite("walk_a");
        var other = TestDefs.Sprite("walk_b");
        var loose = TestDefs.Sprite("fireba", 16, 14);
        var setA = TestDefs.SpriteSet(walk, "set_a") with { Variants = ["", "white"] };
        var setB = TestDefs.SpriteSet(other, "set_b");
        var heroSet = TestDefs.SpriteSet(TestDefs.Sprite("hero_walk"), "set_hero");
        var enemyA = TestDefs.Enemy(setA, "skeleton") with { Variant = "white" };
        var weapon = TestDefs.Weapon();
        var hero = TestDefs.HeroClass(heroSet, weapon);
        var map = TestDefs.Map();
        var stage = TestDefs.Stage(map) with
        {
            SpawnIntervals = [new SpawnIntervalDef { Weights = [new WeightEntry<EnemyDef>(DefRef<EnemyDef>.To(enemyA), 1f)] }],
        };
        var defs = new GameDefs
        {
            Sprites = new DefTable<SpriteDef>([walk, other, loose, heroSet.Clips.Walk!.Sprite.Def]),
            SpriteSets = new DefTable<SpriteSetDef>([setA, setB, heroSet]),
            Enemies = new DefTable<EnemyDef>([enemyA]),
            Stages = new DefTable<StageDef>([stage]),
        };

        var uses = ActPreload.Sprites(defs, stage, hero).Select(u => (u.Sprite.Id, u.Variant)).ToHashSet();
        Assert.Contains(("walk_a", "white"), uses);          // 나오는 적의 그 변종
        Assert.DoesNotContain(("walk_a", ""), uses);         // 원색 skeleton 은 이 액트에 없음
        Assert.DoesNotContain(("walk_b", ""), uses);         // 안 나오는 묶음
        Assert.Contains(("hero_walk", ""), uses);            // 주인공
        Assert.Contains(("fireba", ""), uses);               // 묶음 밖 그림은 모두

        var all = ActPreload.Sprites(defs, null, null).Select(u => (u.Sprite.Id, u.Variant)).ToHashSet();
        Assert.Contains(("walk_a", ""), all);
        Assert.Contains(("walk_a", "white"), all);
        Assert.Contains(("walk_b", ""), all);

        Assert.Equal([map.Id], ActPreload.Maps(stage).Select(m => m.Id));
        Assert.Empty(ActPreload.Maps(null));
        Assert.Equal(["d1/monsters/zombie.json", "d1/monsters/zombie@bluered.png"],
                     ActPreload.PrimaryFiles(new SpriteUse(new SpriteDef { Id = "z", Source = SpriteSource.Atlas, File = "d1/monsters/zombie.png" }, "bluered")));
    }
}
