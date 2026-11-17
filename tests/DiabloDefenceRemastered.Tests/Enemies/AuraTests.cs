using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using static DiabloDefenceRemastered.Tests.Enemies.Wp4Defs;

namespace DiabloDefenceRemastered.Tests.Enemies;

/// <summary>
/// 주인공을 해치는 우두머리 오라(2026-11-18 사용자 "오라 스킬은 유니크 몹들이 쓰는 걸로"): <c>hostile_aura</c> 펄스는 반경 안에서만·방어 감소,
/// <c>thorns</c> 는 맞으면 주인공에게 되돌림. 합성 적(오라 부품만 — 움직이지 않음).
/// </summary>
public sealed class AuraTests
{
    private static (TestWorld T, Enemy E) One(PartDef part, float distance)
    {
        var def = Enemy("aura_test", part);
        var t = World(Defs([def]));
        var e = Spawn(t, def.Id, t.Hero.Pos + new Vector2(distance, 0f));
        return (t, e);
    }

    [Fact]
    public void HolyFirePulse_HurtsHeroInsideRadiusOnly()
    {
        var aura = B("hostile_aura", new HostileAuraParams { Radius = 200f, Interval = 0.5f, Damage = 3f });
        var (inside, _) = One(aura, 120f);
        var hp = inside.Hero.Hp;
        inside.Step(70);
        Assert.True(inside.Hero.Hp < hp);

        var (outside, _) = One(aura, 400f);
        hp = outside.Hero.Hp;
        outside.Step(70);
        Assert.Equal(hp, outside.Hero.Hp);
    }

    [Fact]
    public void Conviction_LowersHeroArmorWhileInside()
    {
        var (t, _) = One(B("hostile_aura", new HostileAuraParams { Radius = 200f, ArmorDown = 5f }), 120f);
        t.Step(3);
        Assert.Equal(5f, t.Hero.AuraArmorDown);
        Assert.True(t.Hero.AuraArmorTime > 0f);
    }

    [Fact]
    public void CursedHit_AmplifiesNextDamageToHero()
    {
        // 실제 피해 처리(CombatKit 월드) — 공격자 없이 표시만 실어 보냄(실제 게임은 접두사 → 그 적 hit_flags → 근접·탄 요청)
        var t = Combat.CombatKit.World();
        Combat.CombatKit.ClearWeapons(t.World);
        var hero = t.World.Hero;
        hero.Hp = hero.MaxHp = 1000f;
        t.World.Damage.ToHero(EntityId.None, 30f);
        t.Step();
        var plain = 1000f - hero.Hp;
        t.Step(30);                                                          // 피격 무적이 지나게
        t.World.Damage.ToHero(EntityId.None, 30f, flags: DamageFlags.Amplify);
        t.Step();
        Assert.True(hero.AmplifyTime > 0f);
        var before = hero.Hp;
        t.Step(30);
        t.World.Damage.ToHero(EntityId.None, 30f);
        t.Step();
        Assert.True(before - hero.Hp > plain * 1.2f);                       // +33%(방어 반올림 여유)
    }

    [Fact]
    public void Thorns_HittingTheEnemyHurtsHero()
    {
        var (t, e) = One(B("thorns", new ThornsParams { Damage = 4f, Cooldown = 0.5f }), 300f);
        e.Hp = e.MaxHp = 1000f;
        var hp = t.Hero.Hp;
        t.World.Damage.ToEnemy(e.Id, 5f, 0f, 0f, -1);
        t.Step(3);
        Assert.True(t.Hero.Hp < hp);
    }
}
