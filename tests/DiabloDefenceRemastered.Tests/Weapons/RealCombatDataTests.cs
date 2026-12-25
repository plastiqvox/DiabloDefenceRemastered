using System.Text.Json;
using System.Text.Json.Nodes;
using DiabloDefenceRemastered.Core.Sim.Weapons;
using DiabloDefenceRemastered.Tests.Combat;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Weapons;

/// <summary>
/// WP3 이 쓴 실제 <c>Data/</c>(무기 셋·패시브·획득물·드롭 표·문 보상·주인공 규칙·직업)가 형대로 읽히고(모르는 속성 오류), 서로 가리키는 ID 가 있고,
/// 실제 무기 레벨 표가 13.5-2 검사(<see cref="WeaponTableValidator"/>)를 통과하는지. WP7 로더 전이라 참조 연결은 ID 대조로 대신한다.
/// </summary>
public class RealCombatDataTests
{
    private static readonly string[] WeaponFiles = ["weapons/firebolt.json", "weapons/fireball.json", "weapons/arcane_orbit.json"];

    private static readonly string[] PartKeys = ["targeting", "on_hit", "on_explode", "on_crit"];

    /// <summary>
    /// 실제 무기(부품 칸 <c>targeting</c>·<c>on_*</c> 은 부품 등록부가 읽는 형이라 STJ 로는 못 읽음 — 떼어 내고 읽은 뒤 조준 종류·반경만 따로 본다).
    /// </summary>
    private static List<WeaponDef> Weapons()
    {
        var list = new List<WeaponDef>();
        foreach (var f in WeaponFiles)
            foreach (var n in (JsonArray)RealData.Read(f)["weapons"]!)
            {
                var o = (JsonObject)n!.DeepClone();
                var targeting = o["targeting"]!;
                var type = (string)targeting["type"]!;
                Assert.Contains(type, Targetings.Ids);
                if (type != "none") Assert.True((float)targeting["radius"]! > 0f, $"{o["id"]}: 조준 반경");
                foreach (var k in PartKeys) o.Remove(k);
                list.Add(o.Deserialize<WeaponDef>(TestJson.Options)!);
            }
        return list;
    }

    [Fact]
    public void RealWeapons_PassTableValidator_ProjectilesExist()
    {
        var weapons = Weapons();
        Assert.Equal(["firebolt", "fireball", "arcane_orbit"], weapons.Select(w => w.Id));
        // 투사체는 hit_effect 가 이펙트 참조 형(로더가 읽음)이라 ID 만
        var projectiles = WeaponFiles.SelectMany(f => (JsonArray)RealData.Read(f)["projectiles"]!).Select(p => (string)p!["id"]!).ToHashSet();
        foreach (var w in weapons)
        {
            Assert.True(FirePatterns.TryGet(w.Pattern, out _), $"{w.Id}: 패턴 '{w.Pattern}'");
            if (w.Projectile is { } pj) Assert.Contains(pj.Id, projectiles);
        }

        var basic = CombatKit.Defs();
        var defs = new GameDefs
        {
            Rules = basic.Rules, Sprites = basic.Sprites, SpriteSets = basic.SpriteSets, Projectiles = basic.Projectiles,
            Weapons = new DefTable<WeaponDef>(weapons), Passives = basic.Passives, HeroClasses = basic.HeroClasses,
            Tilesets = basic.Tilesets, Maps = basic.Maps, Stages = basic.Stages, Enemies = basic.Enemies, Rewards = basic.Rewards, Pickups = basic.Pickups,
        };
        var ctx = new ValidationContext();
        new WeaponTableValidator().Validate(defs, ctx);
        Assert.Empty(ctx.Errors);
    }

    /// <summary>
    /// 2026-11-15 사용자 결정 "마법들은 기본적으로 광원효과": 주인공 무기(weapons/*.json 전부)의 투사체·맞은 자리 이펙트·무기 이펙트는 모두 빛(<c>light</c>)이 있다.
    /// 새 주문을 더할 때 빛을 빠뜨리면 여기서 걸린다.
    /// </summary>
    [Fact]
    public void RealWeapons_AllSpellVisuals_HaveLight()
    {
        var files = Directory.GetFiles(Path.Combine(RealData.Dir, "weapons"), "*.json").Select(p => "weapons/" + Path.GetFileName(p)).ToList();
        // 효과 정의는 common.json 외의 개별 파일에도 있다.
        var effects = Directory.GetFiles(Path.Combine(RealData.Dir, "effects"), "*.json")
            .SelectMany(p => RealData.Read("effects/" + Path.GetFileName(p))["effects"] as JsonArray ?? [])
            .ToDictionary(e => (string)e!["id"]!, e => e!["light"] is not null);
        var used = new HashSet<string>();
        foreach (var f in files)
        {
            var doc = RealData.Read(f);
            foreach (var w in (JsonArray)doc["weapons"]!)
                if (EffectId(w!["effect"]) is { } id) used.Add(id);
            foreach (var p in doc["projectiles"] as JsonArray ?? [])
            {
                Assert.True(p!["light"] is not null, $"{f}: 투사체 {p["id"]} 에 light 가 없다");
                if (EffectId(p["hit_effect"]) is { } hit) used.Add(hit);
            }
        }
        foreach (var id in used)
            Assert.True(effects.GetValueOrDefault(id), $"이펙트 {id} 에 light 가 없다(주인공 마법이 씀)");

        static string? EffectId(JsonNode? n) => n switch
        {
            null => null,
            JsonObject o => (string?)o["effect"],
            _ => (string?)n,
        };
    }

    [Fact]
    public void RealProjectiles_AllHaveLightWithFx()
    {
        // 2026-11-17 "투사체 모두 광원화": 주인공·적 투사체 전부 light + 입자 종류(fx) — 빠뜨리면 그림 모양 빛만 있고 입자가 없다
        var files = Directory.GetFiles(Path.Combine(RealData.Dir, "weapons"), "*.json").Select(p => "weapons/" + Path.GetFileName(p))
            .Append("effects/common.json").Append("enemies/bosses/act1.json");
        var n = 0;
        foreach (var f in files)
            foreach (var p in RealData.Read(f)["projectiles"] as JsonArray ?? [])
            {
                n++;
                // 검기와 균열(wave)은 입자를 호의 모양대로 따로 뿌린다
                Assert.True(p!["light"]?["fx"] is not null || p["light"] is not null && p["wave"] is not null, $"{f}: 투사체 {p["id"]} 에 light.fx 가 없다");
            }
        Assert.True(n >= 22);
    }

    [Fact]
    public void RealPassives_Pickups_DropTables_Rewards_Hero_ReferencesResolve()
    {
        var passives = RealData.Kind<PassiveDef>("passives.json", "passives");
        var active = passives.Where(p => !p.Trait && p.Element != Element.Wind).ToList();
        Assert.Equal(["fire_mastery", "cold_mastery", "lightning_mastery", "element_cross", "mana_saving", "mana_reserve", "concentration",
            "precision", "blink_mastery", "breathing", "mana_siphon", "vitality", "guard"], active.Select(p => p.Id));
        Assert.All(active, p => Assert.Equal(3, p.MaxLevel));
        Assert.DoesNotContain(passives, p => p.Blessing);                                           // v0.8 E — 축복은 MVP 데이터 밖
        var trait = Assert.Single(passives, p => p.Trait);
        Assert.Equal(0.05f, trait.PerLevel[StatKey.CooldownPct], 5);

        var pickups = RealData.Kind<PickupDef>("pickups.json", "pickups").Select(p => p.Id).ToHashSet();
        foreach (var table in RealData.Kind<DropTableDef>("drop_tables.json", "drop_tables"))
            foreach (var e in table.Entries) Assert.Contains(e.Pickup.Id, pickups);

        var rewards = RealData.Kind<RewardDef>("rewards.json", "rewards");
        // 단계 1 가중표 = 마법서·보물 상자. v0.9(WP1g): 회복 문·상인 정의(방 안 물체 없음 — 가중표에 넣는 것은 단계 2). 2026-11-28 상인 셋 → 구울 넝마주이 하나
        Assert.Equal([RewardKind.WeaponCards, RewardKind.WeaponCards, RewardKind.WeaponCards, RewardKind.WeaponBundle, RewardKind.HealNextRoom, RewardKind.Merchant, RewardKind.MetaShards,
                      RewardKind.WeaponCards, RewardKind.Shrine, RewardKind.Shrine, RewardKind.Shrine], rewards.Select(r => r.Kind));   // 영구 재화 2026-11-15, 판 시작 주문(reward_start_spell) 2026-11-18, 강화 창·성소 셋 2026-11-18 육성 개편 1단계, 엘릭서 2026-11-18
        Assert.DoesNotContain(passives, p => !p.Offer);   // 2026-12-03 후보 밖 능력치형 패시브(활력·마력 증폭·정신 집중) 정의도 지움
        foreach (var r in rewards)
            if (r.Object is { } obj) Assert.Contains(obj.Id, pickups);
            else Assert.True(r.Kind is RewardKind.HealNextRoom or RewardKind.Merchant);

        var sorc = Assert.Single(RealData.Kind<HeroClassDef>("heroes/sorcerer.json", "hero_classes"));
        Assert.Empty(sorc.StartWeapons);   // 2026-11-28 자동 스킬(매직 미사일) 없이 시작 — 첫 키 주문은 시작 마법서
        Assert.Equal([trait.Id], sorc.Traits.Select(t => t.Id));
        Assert.Equal(["sorcerer"], trait.Classes.Select(c => c.Id));
    }
}
