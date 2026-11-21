using DiabloDefenceRemastered.Core.Sim.Heroes;
using DiabloDefenceRemastered.Core.Sim.Weapons;
using DiabloDefenceRemastered.Tests.Combat;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Weapons;

/// <summary>
/// 등불 — 빛을 자원으로(2026-11-20 사용자 결정 "이 게임만의 특징 — 빛과 어둠", 1단계 — <see cref="Lantern"/>):
/// 게이지가 줄고 보석이 채우고, 빛 반경이 게이지를 따르고, 빛이 닿지 않은 적은 받는 피해가 준다(불 장판·타는 적·언 적은 빛 안).
/// </summary>
public class LanternTests
{
    private static readonly LanternRulesDef Rules = new() { Max = 100f, Start = 100f, Decay = 10f, MinRadiusFrac = 0.5f, DarkTakenMul = 0.5f, FireLightPad = 40f };

    private static (TestWorld T, World W) World()
    {
        var d = CombatKit.Defs();
        var defs = new GameDefs
        {
            Rules = d.Rules with { Lantern = Rules },
            Sprites = d.Sprites, SpriteSets = d.SpriteSets, Effects = d.Effects, Projectiles = d.Projectiles,
            Weapons = d.Weapons, Passives = d.Passives, HeroClasses = d.HeroClasses,
            Tilesets = d.Tilesets, Maps = d.Maps, Stages = d.Stages, Enemies = d.Enemies, Rewards = d.Rewards, Pickups = d.Pickups,
        };
        var t = CombatKit.World(defs);
        t.World.Lighting.HeroLightBase = t.World.Lighting.HeroLightRadius = 300f;
        return (t, t.World);
    }

    [Fact]
    public void Tick_StartsFull_DecaysPerSecond_RadiusFollowsGauge()
    {
        var (_, w) = World();
        Lantern.Tick(w);
        Assert.Equal(100f, w.Hero.Light);
        Assert.Equal(300f, w.Lighting.HeroLightRadius, 2);
        for (var i = 0; i < Core.Sim.World.TicksPerSecond * 5; i++) Lantern.Tick(w);   // 5초 × 10/초
        Assert.Equal(50f, w.Hero.Light, 1);
        Assert.Equal(300f * 0.75f, w.Lighting.HeroLightRadius, 1);                       // 0.5 + 0.5 × 0.5
        for (var i = 0; i < Core.Sim.World.TicksPerSecond * 10; i++) Lantern.Tick(w);
        Assert.Equal(0f, w.Hero.Light);
        Assert.Equal(150f, w.Lighting.HeroLightRadius, 1);                               // 바닥 = 기준 × 0.5
        Lantern.Add(w, 30f);
        Assert.Equal(30f, w.Hero.Light);
        Lantern.Add(w, 999f);
        Assert.Equal(100f, w.Hero.Light);                                               // 최대에서 멈춤
    }

    [Fact]
    public void IsLit_HeroCore_Burning_Frozen_FireHazard()
    {
        var (t, w) = World();
        Lantern.Tick(w);
        var near = t.AddEnemy(w.Hero.Pos + new Vector2(150f, 0f));                       // 빛 중심부(300 × 0.6 = 180) 안
        var rim = t.AddEnemy(w.Hero.Pos + new Vector2(250f, 0f));                        // 보이지만 어둑한 테두리(2026-11-21)
        var far = t.AddEnemy(w.Hero.Pos + new Vector2(600f, 0f));
        Assert.True(Lantern.IsLit(w, near));
        Assert.False(Lantern.IsLit(w, rim));
        Assert.False(Lantern.IsLit(w, far));
        far.BurnTime = 1f;
        Assert.True(Lantern.IsLit(w, far));                                              // 타는 적은 스스로 빛남
        far.BurnTime = 0f;
        far.FrozenTime = 1f;
        Assert.True(Lantern.IsLit(w, far));
        far.FrozenTime = 0f;

        w.Hero.Weapons[0] = new WeaponSlot { Def = CombatKit.Fireball() with { Element = Element.Fire }, Level = 1, Cooldown = 999f, MaxedAtTick = -1 };
        var h = w.Hazards.Add();
        h.Faction = Faction.Hero;
        h.WeaponSlot = 0;
        h.Pos = far.Pos + new Vector2(80f, 0f);
        h.Radius = 50f;
        Assert.True(Lantern.IsLit(w, far));                                              // 불 장판 둘레(50 + 40)
        h.Pos = far.Pos + new Vector2(120f, 0f);
        Assert.False(Lantern.IsLit(w, far));
    }

    [Fact]
    public void DarkEnemy_TakesLessDamage()
    {
        var (t, w) = World();
        CombatKit.ClearWeapons(w);
        Lantern.Tick(w);
        var near = t.AddEnemy(w.Hero.Pos + new Vector2(150f, 0f));
        var far = t.AddEnemy(w.Hero.Pos + new Vector2(600f, 0f));
        near.Hp = near.MaxHp = far.Hp = far.MaxHp = 10000f;
        w.Damage.ToEnemy(near.Id, 100f, 0f, 0f, -1);
        w.Damage.ToEnemy(far.Id, 100f, 0f, 0f, -1);
        t.Step();
        var nearLoss = 10000f - near.Hp;
        var farLoss = 10000f - far.Hp;
        Assert.True(nearLoss > 0f);
        Assert.Equal(nearLoss * 0.5f, farLoss, 1);
    }

    private static (TestWorld T, World W) LampWorld(LampRulesDef lamps)
    {
        var d = CombatKit.Defs();
        var defs = new GameDefs
        {
            Rules = d.Rules with { Lantern = Rules with { Decay = 0f, Lamps = lamps } },
            Sprites = d.Sprites, SpriteSets = d.SpriteSets, Effects = d.Effects, Projectiles = d.Projectiles,
            Weapons = d.Weapons, Passives = d.Passives, HeroClasses = d.HeroClasses,
            Tilesets = d.Tilesets, Maps = d.Maps, Stages = d.Stages, Enemies = d.Enemies, Rewards = d.Rewards, Pickups = d.Pickups,
        };
        var t = CombatKit.World(defs);
        t.World.Lighting.HeroLightBase = t.World.Lighting.HeroLightRadius = 300f;
        Lantern.Tick(t.World);                                                           // 첫 틱 — 시작 값(Count 0 이라 놓지 않음)
        return (t, t.World);
    }

    private static readonly LampRulesDef TestLamps = new()
    {
        Count = 0, Light = 30f, Radius = 150f, Recharge = 10f, Burn = 2f, Cooldown = 1f, KindleRadius = 60f, KindleTime = 1f, DouseRadius = 50f, DouseTime = 1f, Spacing = 200f,
    };

    /// <summary>방 등불(2026-11-21): 둘레에 머물러야 켜지고(벗어나면 진행이 줄어듦), 켜지면 +light, 빛 안이면 참, 다 타면 꺼지고 기다렸다 다시.</summary>
    [Fact]
    public void Lamp_KindleByStaying_Recharges_BurnsOut_ThenCooldown_LightsEnemies()
    {
        var (t, w) = LampWorld(TestLamps);
        w.Hero.Light = 10f;
        var lamp = new Lamp { Pos = w.Hero.Pos + new Vector2(100f, 0f) };
        w.Lamps.Add(lamp);
        Lantern.Tick(w);
        Assert.Equal(0f, lamp.Kindle);                                                   // 멀다(100 > 60)
        w.Hero.Pos = lamp.Pos + new Vector2(40f, 0f);
        for (var i = 0; i < Core.Sim.World.TicksPerSecond / 2; i++) Lantern.Tick(w);    // 0.5초 — 아직
        Assert.False(lamp.Lit);
        w.Hero.Pos = lamp.Pos + new Vector2(200f, 0f);
        for (var i = 0; i < Core.Sim.World.TicksPerSecond / 4; i++) Lantern.Tick(w);    // 벗어나면 두 배로 줄어듦
        Assert.Equal(0f, lamp.Kindle, 2);
        w.Hero.Pos = lamp.Pos + new Vector2(40f, 0f);
        for (var i = 0; i < Core.Sim.World.TicksPerSecond + 2; i++) Lantern.Tick(w);    // 1초 머묾
        Assert.True(lamp.Lit);
        Assert.InRange(w.Hero.Light, 40f, 41f);                                          // +30, 빛 안 +10/초 조금
        var dark = t.AddEnemy(lamp.Pos + new Vector2(0f, 120f));
        w.Hero.Pos = lamp.Pos + new Vector2(-1000f, 0f);                                 // 주인공은 멀리 — 적은 등불 빛으로만 밝음
        Lantern.Tick(w);
        Assert.True(Lantern.IsLit(w, dark));
        for (var i = 0; i < Core.Sim.World.TicksPerSecond * 2; i++) Lantern.Tick(w);    // 2초 다 탐
        Assert.False(lamp.Lit);
        Assert.False(lamp.Ready);                                                        // 기다림 1초
        Assert.False(Lantern.IsLit(w, dark));
        for (var i = 0; i < Core.Sim.World.TicksPerSecond + 2; i++) Lantern.Tick(w);   // 1초(+ 부동소수 여유)
        Assert.True(lamp.Ready);
    }

    /// <summary>적이 켜진 등불을 끈다(2026-11-21 사용자 "몬스터에 의해 다시 꺼지는"): 둘레 적 수만큼 빨리, 없으면 진행이 줄어듦.</summary>
    [Fact]
    public void Lamp_EnemiesNearbyDouseIt()
    {
        var (t, w) = LampWorld(TestLamps with { Burn = 99f });
        var lamp = new Lamp { Pos = w.Hero.Pos + new Vector2(400f, 0f), Burn = 99f };
        w.Lamps.Add(lamp);
        var a = t.AddEnemy(lamp.Pos + new Vector2(20f, 0f));
        var b = t.AddEnemy(lamp.Pos + new Vector2(-20f, 0f));
        for (var i = 0; i < Core.Sim.World.TicksPerSecond / 2 - 2; i++) Lantern.Tick(w); // 둘이면 0.5초에 꺼짐 — 바로 앞
        Assert.True(lamp.Lit);
        a.Removed = b.Removed = true;
        for (var i = 0; i < 10; i++) Lantern.Tick(w);
        Assert.True(lamp.Lit);                                                           // 적이 없으면 진행이 줄어듦
        Assert.InRange(lamp.Douse, 0.7f, 0.8f);                                          // 0.93 → 10틱 동안 줄어 0.77
        var c = t.AddEnemy(lamp.Pos + new Vector2(0f, 20f));
        for (var i = 0; i < Core.Sim.World.TicksPerSecond + 2; i++) Lantern.Tick(w);
        Assert.False(lamp.Lit);
        Assert.True(lamp.Cooldown > 0f);
        GC.KeepAlive(c);
    }

    [Fact]
    public void RealData_GemsGiveLight_RulesLoaded()
    {
        var gems = RealData.Read("pickups.json")["pickups"]!.AsArray().Where(p => (string?)p!["kind"] == "xp").ToList();
        Assert.Equal(3, gems.Count);
        Assert.All(gems, g => Assert.True((float)g!["light"]! > 0f));
        var lantern = RealData.Read("rules/lantern.json")["rules"]!["lantern"]!;
        Assert.InRange((float)lantern["dark_taken_mul"]!, 0.1f, 1f);
        Assert.InRange((float)lantern["min_radius_frac"]!, 0.3f, 1f);
    }
}
