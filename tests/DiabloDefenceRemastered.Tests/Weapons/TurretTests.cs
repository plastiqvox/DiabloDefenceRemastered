using DiabloDefenceRemastered.Core.Sim.Weapons;
using DiabloDefenceRemastered.Tests.Combat;

namespace DiabloDefenceRemastered.Tests.Weapons;

/// <summary>
/// 설치형(<c>turret</c>) 머리 여럿(2026-11-18 하이드라 — 사용자 "멀뚱멀뚱 서 있는 느낌", "여러 마리 못 소환하나"):
/// <c>base.heads</c> 만큼 장판 머리가 서고, 머리마다 따로 가까운 적에게 쏘며 쏜 방향·틱을 남긴다(그림 방향·공격 동작).
/// </summary>
public class TurretTests
{
    [Fact]
    public void Heads_EachStandsAndFires_FacingTarget()
    {
        var t = CombatKit.World();
        var w = t.World;
        CombatKit.ClearWeapons(w);
        var def = CombatKit.Fireball() with
        {
            Id = "t_turret", Pattern = "turret", Active = false, MaxLevel = 1,
            Base = new Dictionary<string, float> { ["speed"] = 400f, ["range"] = 400f, ["place"] = 80f, ["burst_interval"] = 0.5f, ["heads"] = 3f },
            Levels = new Dictionary<string, float?[]> { ["damage"] = [10f], ["duration"] = [5f], ["cooldown"] = [3f] },
        };
        w.Hero.Weapons[0] = new WeaponSlot { Def = def, Level = 1, Cooldown = 999f, MaxedAtTick = -1 };
        var e = t.AddEnemy(w.Hero.Pos + new Vector2(200f, 0f), CombatKit.Skeleton);
        e.Hp = e.MaxHp = 100000f;

        var pattern = FirePatterns.Of(def);
        var stats = WeaponStats.Resolve(def, 1, w.Hero.Stats, pattern);
        ref var slot = ref w.Hero.Weapons[0];
        Assert.True(pattern.Fire(w, 0, ref slot, stats));
        var heads = w.Hazards.Items.ToArray().Where(h => !h.Removed && h.Turret).ToList();
        Assert.Equal(3, heads.Count);
        Assert.Equal(3, heads.Select(h => h.Pos).Distinct().Count());   // 둘레에 흩어짐

        for (var i = 0; i < 60; i++) pattern.Tick(w, 0, ref slot, stats);   // 1초 — 첫 발 0.3 + 어긋남 0.15 × 2 안
        Assert.All(heads, h => Assert.True(h.AttackTick >= 0));
        Assert.All(heads, h => Assert.True(Vector2.Dot(h.Facing, Vector2.Normalize(e.Pos - h.Pos)) > 0.99f));
        Assert.True(w.Projectiles.LiveCount >= 3);
    }
}
