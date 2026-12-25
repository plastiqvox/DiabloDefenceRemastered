using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Art;

/// <summary>
/// 획득물·보상의 원작 그림 잇기(단계 2 wp5 — 설계서 6.9 "보석 그림"·6.19, 기획 11.1·11.4 V8): 실제 <c>pickups.json</c>·<c>rewards.json</c>·<c>merchants/</c> 와
/// 바닥 그림 프레임 고르기(<see cref="PickupArt"/>), 가져오기 표의 <c>items\rock</c> 줄.
/// </summary>
public class PickupFloorDataTests
{
    private static readonly Rgb Green = new(110, 230, 120);
    private static readonly Rgb Red = new(255, 80, 80);

    [Fact]
    public void Gems_GreenRedRockLastFrameTinted_DiamondKept_BlueNoFloor()
    {
        var defs = RealArtDefs.Defs;
        var rock = defs.Sprites.Get("item_rock");
        Assert.Equal(20, rock.Frames);                                                    // 원본 확인(probe cel — 20프레임, 칸 96×96)
        Assert.Equal(new Int2(96, 96), rock.Frame);
        foreach (var (id, tint, size) in new[] { ("gem_green", Green, new Int2(12, 16)), ("gem_red", Red, new Int2(14, 20)) })
        {
            var p = defs.Pickups.Get(id);
            Assert.Equal(PickupKind.Xp, p.Kind);
            var floor = Assert.IsType<IconDef>(p.Floor);
            Assert.Same(rock, floor.Sprite.Def);
            Assert.Equal(rock.Frames, floor.Frame);                                       // 마지막 프레임 하나만(떨어짐 애니 없음)
            Assert.Equal(tint, floor.Tint);
            Assert.Equal("gem", p.Draw.Procedural);                                       // 마름모는 대체·빛 색으로 그대로
            Assert.Equal(size, p.Draw.Size);
            Assert.Equal(tint, p.Draw.Color);
        }
        var blue = defs.Pickups.Get("gem_blue");
        Assert.Null(blue.Floor);
        Assert.Equal("gem", blue.Draw.Procedural);
    }

    [Fact]
    public void GoldAndPotions_FloorItems_FullDropAnim()
    {
        var defs = RealArtDefs.Defs;
        foreach (var (id, sprite, frames) in new[]
                 { ("gold", "loot_gold_few", 60), ("healing_potion", "loot_heal", 66), ("mana_potion", "loot_mana", 66), ("rejuv_potion", "loot_rejuv", 66), ("obj_tome", "loot_tome", 66), ("obj_elixir", "loot_elixir", 72),
                   ("obj_shrine_fascinating", "blood_oath", 66), ("obj_chest", "loot_chest", 84), ("pk_supply", "loot_gold_pile", 66), ("elite_chest", "loot_vault", 84) })
        {
            var p = defs.Pickups.Get(id);
            var floor = p.Floor!;
            Assert.Equal(sprite, floor.Sprite.Id);
            Assert.Null(floor.Frame);                                                     // 떨어짐 애니 전부 → 마지막 프레임
            Assert.Equal(frames, floor.Sprite.Def.Frames);
            Assert.Equal(60f, p.FloorFps);
            Assert.True(frames / 60f > PickupArt.LandTime, $"{id}: 바닥에 닿기 전에 멈춘다");
            Assert.NotNull(p.Draw.Sprite);
        }
        Assert.Null(defs.Pickups.Get("magnet_rune").Floor);                               // 원작 아이템 없음
    }

    [Fact]
    public void GoldHeapGrowsWithValue_AndVariesPerPickup()
    {
        var gold = RealArtDefs.Defs.Pickups.Get("gold");
        foreach (var (value, sprite) in new[] { (0, "loot_gold_few"), (9, "loot_gold_few"), (10, "loot_gold_pile"), (39, "loot_gold_pile"), (40, "loot_gold_hoard"), (100, "loot_gold_hoard") })
            Assert.Equal(sprite, PickupArt.Floor(gold, value)!.Sprite.Id);
        Assert.Equal(gold.Floor!.Scale, PickupArt.Floor(gold, 100)!.Scale);
        var few = PickupArt.Floor(gold, 5)!;
        var seen = Enumerable.Range(0, 60).Select(k => PickupArt.Variant(few, (uint)k)).ToHashSet();
        Assert.Equal(Enumerable.Range(0, few.Sprite.Def.Directions), seen.Order());
        Assert.Equal(PickupArt.Variant(few, 7u), PickupArt.Variant(few, 7u));
        Assert.Equal(2, PickupArt.Variant(few with { Dir = 2 }, 7u));
        Assert.Null(PickupArt.Floor(RealArtDefs.Defs.Pickups.Get("gem_blue"), 3));
    }

    /// <summary>약액·마법서·금서의 잉크 빛 그림은 물건과 칸·원점·프레임이 같아야 겹친다.</summary>
    [Fact]
    public void Contents_GlowWithMatchingLightSprite()
    {
        var lit = RealArtDefs.Defs.Pickups.All.Where(p => p.Glow?.Light is not null).ToArray();
        Assert.Equal(["elite_chest", "healing_potion", "mana_potion", "obj_elixir", "obj_shrine_fascinating", "rejuv_potion"], lit.Select(p => p.Id).Order(StringComparer.Ordinal));
        foreach (var p in lit)
            foreach (var value in p.Heaps.Select(h => h.From).Prepend(0))
            {
                var (body, light) = (PickupArt.Floor(p, value)!.Sprite.Def, PickupArt.Light(p, value)!.Def);
                Assert.Equal((body.Source, body.Frame, body.Origin, body.Frames, body.Directions), (light.Source, light.Frame, light.Origin, light.Frames, light.Directions));
                Assert.Equal(body.File, light.File);
                Assert.Equal($"{body.Action}_light", light.Action);
            }
    }

    /// <summary>정예 상자는 강화 횟수만큼 마법서가 담겨 보인다. 드롭 표가 주는 횟수(1·3)마다 그림이 있어야 한다.</summary>
    [Fact]
    public void EliteChest_ShowsOneBookPerUpgrade()
    {
        var defs = RealArtDefs.Defs;
        var chest = defs.Pickups.Get("elite_chest");
        var books = new Dictionary<int, string> { [1] = "loot_vault", [3] = "loot_vault_three" };
        var uses = defs.DropTables.All.SelectMany(t => t.Entries).Where(e => e.Pickup.Id == chest.Id).SelectMany(e => e.Value!).ToHashSet();
        Assert.Equal([1, 3], uses.Order());
        Assert.All(uses, n => Assert.Equal(books[n], PickupArt.Floor(chest, n)!.Sprite.Id));
        Assert.Equal("loot_vault_empty", PickupArt.Floor(chest, 3, opened: true)!.Sprite.Id);
        Assert.InRange(chest.Glow!.From, PickupArt.LandTime, chest.Floor!.Sprite.Def.Frames / 60f);   // 빛은 뚜껑이 열린 뒤
    }

    /// <summary>빛기둥은 마법서와 엘릭서에만 선다.</summary>
    [Fact]
    public void Beam_OnlyTomeAndElixir()
    {
        var beams = RealArtDefs.Defs.Pickups.All.Where(p => p.Beam is not null).ToArray();
        Assert.Equal(["obj_elixir", "obj_tome"], beams.Select(p => p.Id).Order(StringComparer.Ordinal));
        Assert.All(beams, p => Assert.NotNull(p.Glow));
    }

    [Fact]
    public void RejuvIsPurpleAndSurgeIsNoLongerAPickup()
    {
        var defs = RealArtDefs.Defs;
        Assert.False(defs.Pickups.TryGet("mana_surge", out _));
        var potion = defs.Pickups.Get("rejuv_potion");
        Assert.Equal(PickupArt.RejuvColor, potion.Glow!.Color);
        Assert.Equal("loot_rejuv_icon", potion.Draw.Sprite!.Id);
        Assert.NotEqual(defs.Pickups.Get("obj_elixir").Floor!.Sprite.Id, potion.Floor!.Sprite.Id);
        byte[] pixels = [255, 150, 0, 255, 90, 90, 90, 128, 0, 0, 0, 0];
        PickupArt.RecolorRejuv(pixels);
        Assert.Equal(new byte[] { 186, 82, 255, 255, 90, 90, 90, 128, 0, 0, 0, 0 }, pixels);
    }

    [Fact]
    public void RewardObjects_BookAndChest_ChestDropsSupplyWithPotion()
    {
        var defs = RealArtDefs.Defs;
        var box = defs.Pickups.Get("obj_chest");                                          // 2026-12-23 금화와 물약이 담긴 상자 → 닿으면 빈 상자
        Assert.Equal("loot_chest", PickupArt.Floor(box, 0)!.Sprite.Id);
        Assert.Equal("loot_chest_empty", PickupArt.Floor(box, 0, opened: true)!.Sprite.Id);
        Assert.InRange(box.Glow!.From, PickupArt.LandTime, box.Floor!.Sprite.Def.Frames / 60f);   // 빛은 뚜껑이 열린 뒤

        var book = defs.Pickups.Get("pk_book");
        Assert.Equal(PickupKind.Reward, book.Kind);
        Assert.False(book.Magnet);
        Assert.Equal("item_fbook", book.Floor!.Sprite.Id);
        Assert.Null(book.Floor.Frame);
        Assert.NotNull(book.Draw.Sprite);                                                 // 대체 그림

        // 2026-12-04 보상 문 재편(gdd 74.4): 문 상자 = 보급 상자(물약·금화만) — 책 대신 금화 더미가 떨어지고 강화 없음
        var chest = defs.Rewards.Get("reward_chest");
        var supply = defs.Pickups.Get("pk_supply");
        Assert.Same(supply, chest.Drop!.Def);
        Assert.Equal((PickupKind.Reward, "loot_gold_pile"), (supply.Kind, supply.Floor!.Sprite.Id));
        Assert.Equal(1, chest.Bundle!.Potions);
        Assert.Equal(0, chest.Bundle.WeaponLevels);
        Assert.Null(defs.Rewards.Get("reward_tome").Drop);

        // 문 위 아이콘(7.11): 마법서·엘릭서·회복·보급 상자 = 바닥에 떨어지는 것과 같은 모델, 상인 = 상인 그림(icon 없음)
        Assert.Equal("loot_tome_icon", defs.Rewards.Get("reward_tome").Icon!.Sprite.Id);
        Assert.Equal("loot_elixir_icon", defs.Rewards.Get("reward_elixir").Icon!.Sprite.Id);
        Assert.Equal("loot_chest_icon", chest.Icon!.Sprite.Id);
        Assert.Equal("loot_heal_icon", defs.Rewards.Get("reward_potion").Icon!.Sprite.Id);
        // 2026-11-28 던전 상인 = 구울 넝마주이 하나(직접 제작 그림 — 대기·걷기·인사 8방향, 문). 마을 사람 그림 묶음은 남겨 둠(마을용)
        var peddler = defs.Merchants.Get("peddler").Sprite!.Def;
        Assert.Equal("set_ghoul_peddler", peddler.Id);
        Assert.Equal((12, 24, 12), (peddler.Clips.Idle!.Sprite.Def.Frames, peddler.Clips.Walk!.Sprite.Def.Frames, peddler.Clips.Greet!.Sprite.Def.Frames));
        Assert.All(new[] { peddler.Clips.Idle, peddler.Clips.Walk, peddler.Clips.Greet }, c => Assert.Equal(8, c!.Sprite.Def.Directions));
        Assert.False(defs.Sprites.TryGet("merchant_stall", out _));
        Assert.Equal(6, defs.Sprites.Get("merchant_door").Frames);
        // 2026-11-28 포탈 그림 직접 제작(portal_remaster.json) — 원작 portal1·2 와 같은 칸·원점·프레임
        Assert.Equal(("portal_blue_idle", "portal_blue_open"), (defs.Effects.Get("fx_portal_blue").Sprite!.Id, defs.Effects.Get("fx_portal_blue").Intro!.Sprite.Id));
        Assert.Equal(("portal_red_idle", "portal_red_open"), (defs.Effects.Get("fx_portal_red").Sprite!.Id, defs.Effects.Get("fx_portal_red").Intro!.Sprite.Id));
        Assert.Equal([16, 19, 20], new[] { "towner_smith", "towner_witch", "towner_healer" }.Select(id => defs.Sprites.Get(id).Frames));
    }

    [Fact]
    public void FloorFrame_DropAnimThenLast_FixedFrame()
    {
        var anim = new IconDef { Sprite = new DefRef<SpriteDef>("item_goldflip") };
        Assert.Equal(1, PickupArt.FloorFrame(anim, 10, 0f));
        Assert.Equal(3, PickupArt.FloorFrame(anim, 10, 0.1f + 1e-4f));                   // 0.05s 마다 한 프레임
        Assert.Equal(10, PickupArt.FloorFrame(anim, 10, 0.45f + 1e-4f));
        Assert.Equal(10, PickupArt.FloorFrame(anim, 10, 30f));                            // 마지막에서 멈춤
        Assert.Equal(37, PickupArt.FloorFrame(anim, 66, PickupArt.LandTime + 1e-4f, 60f));   // 직접 구운 전리품은 60fps
        Assert.Equal(66, PickupArt.FloorFrame(anim, 66, 30f, 60f));
        var rock = anim with { Frame = 20 };
        Assert.Equal(20, PickupArt.FloorFrame(rock, 20, 0f));                             // 보석: 처음부터 그 프레임

        var defs = RealArtDefs.Defs;
        Assert.Equal(1f, PickupArt.GlowScale(defs.Pickups.Get("gem_blue"), false));
        Assert.Equal(0.6f, PickupArt.GlowScale(defs.Pickups.Get("gem_green"), true));
        Assert.Equal(1f, PickupArt.GlowScale(defs.Pickups.Get("gem_red"), false));       // 돌을 못 그리면 마름모 빛 그대로
        Assert.Equal(0f, PickupArt.GlowScale(defs.Pickups.Get("gold"), true));
    }

    [Fact]
    public void ImportTable_RockLineAfterFloorItems_DoubleBackslash()
    {
        var text = File.ReadAllText(Path.Combine(RealData.RepoRoot(), "tools", "DiabloAssetImporter", "Table", "missiles.json"));
        var bb = text.IndexOf("\"d1/items/fbttlebb\"", StringComparison.Ordinal);
        var rock = text.IndexOf("{ \"out\": \"d1/items/rock\",     \"cl2\": \"items\\\\rock.cel\",     \"width\": 96, \"shadow_alpha\": 0.5 }", StringComparison.Ordinal);
        Assert.True(bb > 0 && rock > bb, "rock 줄은 바닥 아이템 묶음 끝(fbttlebb 뒤)");
        Assert.True(rock < text.IndexOf("\"d1/objects/chest1\"", StringComparison.Ordinal));
    }
}
