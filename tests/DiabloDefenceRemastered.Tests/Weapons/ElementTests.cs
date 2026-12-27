using System.Text.Json.Nodes;
using DiabloDefenceRemastered.Core.Sim.Weapons;
using DiabloDefenceRemastered.Tests.Combat;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Weapons;

/// <summary>
/// 원소(2026-11-18 사용자 결정 "불·전기·얼음 차별성", <see cref="Elements"/>): 불 = 탐, 번개 = 피해 흔들림, 냉기 = 둔화·다섯 번이면 얼음, 실제 데이터의 원소·저항.
/// 무기 칸 0 에 원소만 바꾼 무기를 두고(쿨을 길게 — 쏘지 않음) 피해 요청을 직접 넣는다.
/// </summary>
public class ElementTests
{
    private static (TestWorld T, Enemy E) World(Element element, BurnMode burn = BurnMode.All)
    {
        var t = CombatKit.World();
        CombatKit.ClearWeapons(t.World);
        t.World.Hero.Weapons[0] = new WeaponSlot { Def = CombatKit.Fireball() with { Element = element, Burn = burn }, Level = 1, Cooldown = 999f, MaxedAtTick = -1 };
        var e = t.AddEnemy(t.World.Hero.Pos + new Vector2(150f, 0f));
        e.Hp = e.MaxHp = 10000f;
        return (t, e);
    }

    private static void Hit(TestWorld t, Enemy e, float amount)
    {
        t.World.Damage.ToEnemy(e.Id, amount, 0f, 0f, 0);
        t.Step();
    }

    [Fact]
    public void Fire_BurnsOverTime_AfterTheHit()
    {
        var (t, e) = World(Element.Fire);
        Hit(t, e, 100f);
        var afterHit = e.Hp;
        Assert.True(e.BurnTime > 0f);
        t.Step((int)(Elements.BurnTime * Core.Sim.World.TicksPerSecond) + 10);
        Assert.True(afterHit - e.Hp >= 100f * Elements.BurnShare * 0.8f);   // 탐 합 ≈ 30
        Assert.True(e.BurnTime <= 0f);
    }

    /// <summary>실제 데이터: 지속형 불만 탐(2026-11-30 사용자 결정 — 파이어월·인페르노 모두, 메테오는 떨어진 자리 불만, 나머지는 안 태움).</summary>
    [Fact]
    public void RealData_OnlyLingeringFireBurns()
    {
        // 무기 정의는 부품 등록이 있어야 풀려 JSON 값만 본다(없으면 none). 값 이름이 BurnMode 로 풀리는지는 --validate-data(모르는 속성·값은 오류)
        var burn = new Dictionary<string, string>();
        foreach (var file in Directory.GetFiles(Path.Combine(RealData.RepoRoot(), "src", "DiabloDefenceRemastered", "Data", "weapons"), "*.json"))
            foreach (var w in RealData.Read("weapons/" + Path.GetFileName(file))["weapons"]!.AsArray())
                if ((string?)w!["element"] == "fire") burn[(string)w["id"]!] = (string?)w["burn"] ?? "none";
        Assert.Equal("all", burn["fire_wall"]);
        Assert.Equal("all", burn["inferno"]);
        Assert.Equal("ground", burn["meteor"]);
        Assert.All(burn.Where(kv => kv.Key is not ("fire_wall" or "inferno" or "meteor")), kv => Assert.Equal("none", kv.Value));
        Assert.True(burn.Count >= 6);
        Assert.All(burn.Values, v => Assert.True(Enum.TryParse<BurnMode>(v, ignoreCase: true, out _)));
    }

    /// <summary>탐은 지속형 불만(2026-11-30): None 은 안 태움, Ground 는 장판 틱만.</summary>
    [Fact]
    public void Fire_BurnMode_LimitsWhichHitsBurn()
    {
        var (t, e) = World(Element.Fire, BurnMode.None);
        Hit(t, e, 100f);
        Assert.True(e.BurnTime <= 0f);

        (t, e) = World(Element.Fire, BurnMode.Ground);
        Hit(t, e, 100f);
        Assert.True(e.BurnTime <= 0f);                                       // 직접 맞힘 — 안 탐
        t.World.Damage.ToEnemy(e.Id, 100f, 0f, 0f, 0, default, 0f, DamageFlags.FromHazard);
        t.Step();
        Assert.True(e.BurnTime > 0f);                                        // 장판 틱 — 탐
    }

    [Fact]
    public void Cold_SlowsEveryHit_FreezesOnFifth()
    {
        var (t, e) = World(Element.Cold);
        Hit(t, e, 10f);
        Assert.True(e.SlowTime > 0f);
        Assert.False(e.Stunned);
        for (var i = 0; i < Elements.FreezeStacks - 1; i++) Hit(t, e, 10f);
        Assert.True(e.Stunned);
        Assert.True(e.FrozenTime > 0f);
    }

    /// <summary>무기 <c>base.freeze_stacks</c>(블리자드 3 — 2026-12-01): 그 수만큼 맞으면 얼음(그전엔 둔화만).</summary>
    [Fact]
    public void BaseFreezeStacks_FreezesSooner()
    {
        var (t, e) = World(Element.Cold);
        var def = t.World.Hero.Weapons[0].Def!;
        t.World.Hero.Weapons[0].Def = def with { Base = new Dictionary<string, float>(def.Base) { ["freeze_stacks"] = 3f } };
        Hit(t, e, 10f);
        Hit(t, e, 10f);
        Assert.True(e.SlowTime > 0f);
        Assert.False(e.Stunned);
        Hit(t, e, 10f);
        Assert.True(e.Stunned);
        Assert.True(e.FrozenTime > 0f);
    }

    [Fact]
    public void Freeze_CuesOnlyOnTransitionFromUnfrozen()
    {
        var (t, e) = World(Element.Cold);
        var buffer = t.World.Presentation;
        buffer.Enabled = true;
        e.StunImmuneTime = 1f;
        Elements.Freeze(t.World, e, 1f, burst: true);
        Assert.DoesNotContain(buffer.Cues.AsSpan().ToArray(), c => c.Kind == CueKind.EnemyFrozen);
        e.StunImmuneTime = 0f;
        Elements.Freeze(t.World, e, 1f, burst: false);
        Elements.Freeze(t.World, e, 1f, burst: true);
        var cue = Assert.Single(buffer.Cues.AsSpan().ToArray(), c => c.Kind == CueKind.EnemyFrozen);
        Assert.Equal(e.Id, cue.Source);
        Assert.Equal(e.Pos, cue.Pos);
    }

    /// <summary>무기 <c>base.freeze</c>(글레이셜 스파이크 — 2026-11-18): 한 번 맞으면 바로 얼음, 기절 면역 중이면 대신 둔화.</summary>
    [Fact]
    public void BaseFreeze_FreezesOnFirstHit_ImmuneGetsChillInstead()
    {
        var (t, e) = World(Element.Cold);
        var def = t.World.Hero.Weapons[0].Def!;
        t.World.Hero.Weapons[0].Def = def with { Base = new Dictionary<string, float>(def.Base) { ["freeze"] = 1.5f } };
        Hit(t, e, 10f);
        Assert.True(e.Stunned);
        Assert.True(e.FrozenTime > 1f);

        var other = t.AddEnemy(t.World.Hero.Pos + new Vector2(-150f, 0f));
        other.Hp = other.MaxHp = 10000f;
        other.StunImmuneTime = 5f;
        Hit(t, other, 10f);
        Assert.False(other.Stunned);
        Assert.Equal(0f, other.FrozenTime);
        Assert.True(other.SlowTime > 0f);
    }

    /// <summary>
    /// 시체 독 구름(포이즌 익스플로전 — 2026-11-18 "시체에서 독을 발생시켜 독 데미지로 죽이는"): <c>base.cloud</c> 가 있으면 터지는 순간 피해 없이 구름 장판이 남고,
    /// 안의 적은 틱마다 독에 걸려 독 틱으로 깎인다.
    /// </summary>
    [Fact]
    public void CorpseCloud_NoBurst_PoisonsOverTime()
    {
        var (t, e) = World(Element.Poison);
        var w = t.World;
        var def = CombatKit.Fireball() with
        {
            Id = "t_poison_cloud", Element = Element.Poison, Pattern = "corpse_explosion", MaxLevel = 1,
            Base = new Dictionary<string, float> { ["corpse_pct"] = 0f, ["corpse_range"] = 200f, ["cloud"] = 3f },
            Levels = new Dictionary<string, float?[]> { ["damage"] = [100f], ["radius"] = [80f], ["cooldown"] = [9f] },
        };
        w.Hero.Weapons[0] = new WeaponSlot { Def = def, Level = 1, Cooldown = 999f, MaxedAtTick = -1 };
        w.Combat.Corpses.Add((e.Pos, 50f));
        var pattern = FirePatterns.Of(def);
        var stats = WeaponStats.Resolve(def, 1, w.Hero.Stats, pattern);
        ref var slot = ref w.Hero.Weapons[0];
        var hp = e.Hp;
        Assert.True(pattern.Fire(w, 0, ref slot, stats));
        Assert.Empty(w.Combat.Corpses);
        Assert.Equal(hp, e.Hp);                                                          // 터지는 순간 한 방 없음
        Assert.Contains(w.Hazards.Items.ToArray(), h => !h.Removed && h.WeaponSlot == 0 && h.Duration == 3f);
        t.Step(Core.Sim.World.TicksPerSecond * 2);
        Assert.True(e.PoisonTime > 0f);                                                  // 독에 걸림
        var lost = hp - e.Hp;
        Assert.InRange(lost, 1f, 100f * 0.6f);                                           // 2초에 아직 절반 남짓 — 천천히
    }

    [Fact]
    public void Lightning_DamageSwingsWithinRange()
    {
        var (t, e) = World(Element.Lightning);
        var seen = new List<float>();
        for (var i = 0; i < 20; i++)
        {
            var before = e.Hp;
            Hit(t, e, 100f);
            seen.Add(before - e.Hp);
        }
        Assert.All(seen, d => Assert.InRange(d, 100f * Elements.LightningMin - 1f, 100f * Elements.LightningMax + 1f));
        Assert.True(seen.Max() - seen.Min() > 20f);
    }

    [Fact]
    public void Curse_AmplifyRaisesDamage_LowerResistDeepensElement_ExpiresAfterTime()
    {
        var (t, e) = World(Element.Magic);
        var before = e.Hp;
        Hit(t, e, 100f);
        var plain = before - e.Hp;
        Elements.Curse(t.World, e, 1f, amp: 0.3f, weaken: 0f, resistDown: 0f, slow: 0f, fx: null);
        before = e.Hp;
        Hit(t, e, 100f);
        Assert.Equal(plain * 1.3f, before - e.Hp, 1);                      // 앰플리파이 +30%
        t.Step(70);
        Assert.True(e.CurseTime <= 0f);
        Assert.Equal(0f, e.CurseAmp);                                       // 끝나면 풀림
    }

    [Fact]
    public void CursePattern_HitsOnlyEnemiesInRadius()
    {
        var curse = CombatKit.Fireball() with
        {
            Id = "t_curse", Pattern = "curse", Targeting = Targetings.Part("nearest", 450f),
            Base = new Dictionary<string, float> { ["amp_pct"] = 0.3f },
            Levels = new Dictionary<string, float?[]> { ["radius"] = [60, 60, 60, 60, 60, 60, 60, 60], ["duration"] = [5, 5, 5, 5, 5, 5, 5, 5], ["cooldown"] = [99, 99, 99, 99, 99, 99, 99, 99] },
        };
        var t = CombatKit.World();
        t.HoldSpells();   // 2026-11-29 자동 무기 없음 — 주문 키를 누른 채로
        CombatKit.ClearWeapons(t.World);
        t.World.Hero.Weapons[0] = new WeaponSlot { Def = curse, Level = 1, MaxedAtTick = -1 };
        var near = t.AddEnemy(t.World.Hero.Pos + new Vector2(150f, 0f));
        var mate = t.AddEnemy(t.World.Hero.Pos + new Vector2(180f, 0f));
        var far = t.AddEnemy(t.World.Hero.Pos + new Vector2(150f, 300f));
        t.Step(3);
        Assert.True(near.CurseTime > 0f);
        Assert.True(mate.CurseTime > 0f);                                  // 대상 둘레 반경 안
        Assert.Equal(0f, far.CurseTime);
    }

    [Fact]
    public void Poison_SmallHitThenLongDamageOverTime()
    {
        var (t, e) = World(Element.Poison);
        var before = e.Hp;
        Hit(t, e, 100f);
        Assert.Equal(100f * Elements.PoisonInstant, before - e.Hp, 1);   // 맞는 순간 25%
        t.Step((int)(Elements.PoisonTime * Core.Sim.World.TicksPerSecond) + 10);
        Assert.True(before - e.Hp >= 100f * (Elements.PoisonInstant + Elements.PoisonShare) * 0.9f);
        Assert.True(e.PoisonTime <= 0f);
    }

    [Fact]
    public void CorpseExplosion_UsesCorpseLeftByKill_NoCorpseRefunds()
    {
        var ce = CombatKit.Fireball() with
        {
            Id = "t_ce", Pattern = "corpse_explosion", ManaCost = 10f, Targeting = Targetings.Part("nearest", 450f), Element = Element.Fire,
            Base = new Dictionary<string, float> { ["corpse_pct"] = 1f, ["corpse_range"] = 200f },
            Levels = new Dictionary<string, float?[]> { ["damage"] = [5, 5, 5, 5, 5, 5, 5, 5], ["radius"] = [80, 80, 80, 80, 80, 80, 80, 80], ["cooldown"] = [1, 1, 1, 1, 1, 1, 1, 1] },
        };
        var t = CombatKit.World();
        CombatKit.ClearWeapons(t.World);
        t.World.Hero.Weapons[0] = new WeaponSlot { Def = ce, Level = 1, MaxedAtTick = -1 };
        t.World.Combat.Mods[(int)StatKey.MaxMana] = 100f;
        Core.Sim.Heroes.HeroStats.Recompute(t.World);
        t.World.Hero.Mana = 50f;
        var victim = t.AddEnemy(t.World.Hero.Pos + new Vector2(150f, 0f));
        var other = t.AddEnemy(t.World.Hero.Pos + new Vector2(170f, 0f));
        other.Hp = other.MaxHp = 10000f;
        // 시체가 없을 때: 못 쏘고 마나를 돌려줌
        t.World.Command = new PlayerCommand(Vector2.Zero, CommandButtons.Spell1);
        t.Step();
        t.World.Command = PlayerCommand.None;
        Assert.Equal(50f, t.World.Hero.Mana, 0);
        // 죽이면 시체가 남는다
        t.World.Damage.ToEnemy(victim.Id, 99999f, 0f, 0f, -1);
        t.Step();
        var corpse = Assert.Single(t.World.Combat.Corpses);
        var hp = other.Hp;
        t.World.Command = new PlayerCommand(Vector2.Zero, CommandButtons.Spell1);
        t.Step(2);
        t.World.Command = PlayerCommand.None;
        Assert.Empty(t.World.Combat.Corpses);                                // 쓴 시체는 사라짐
        Assert.True(hp - other.Hp >= corpse.MaxHp);                          // 시체 최대 체력 × 100% 이상
    }

    [Fact]
    public void RealData_EverySpellHasElement_BurningDeadResistsFire()
    {
        foreach (var f in Directory.GetFiles(Path.Combine(RealData.Dir, "weapons"), "*.json"))
            foreach (var w in (JsonArray)RealData.Read("weapons/" + Path.GetFileName(f))["weapons"]!)
                Assert.True(w!["element"] is not null, $"{w["id"]} 에 element 가 없다");
        var burning = ((JsonArray)RealData.Read("enemies/cathedral.json")["enemies"]!).First(x => (string)x!["id"]! == "burning_dead")!;
        Assert.True((float)burning["resist"]!["fire"]! >= 0.5f);
    }
}
