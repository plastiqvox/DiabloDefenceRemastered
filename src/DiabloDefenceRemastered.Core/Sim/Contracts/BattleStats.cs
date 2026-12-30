namespace DiabloDefenceRemastered.Core.Sim.Contracts;

/// <summary>교체된 주문도 기록에 남긴다. 채널 주문은 시작할 때만 시전으로 센다.</summary>
public readonly record struct SpellTally(string Id, int Level, int Casts, int Kills, float Damage);

public sealed partial class RunStats
{
    public bool PartialHistory { get; set; }
    public SpellTally[] Spells { get; set; } = [];
    public float DamageDealt { get; set; }
    public float MaxHit { get; set; }
    public int Hits { get; set; }
    public int Crits { get; set; }
    public int PerfectDodges { get; set; }
    public float Healing { get; set; }
    public int SafeTicks { get; set; }
    public int LongestSafeTicks { get; set; }
    public int CombatTicks { get; set; }

    /// <summary>지금 값을 그대로 떼어 둔 사본(방 입구 저장).</summary>
    internal RunStats Copy()
    {
        var copy = (RunStats)MemberwiseClone();
        copy.DamageByWeapon = [.. DamageByWeapon];
        copy.Spells = [.. Spells];
        return copy;
    }

    // 방을 넘기거나 계단에서 저장할 때는 대시 판정이 이어지지 않는다.
    private int _lastDodged;

    internal void Dodge(Hero hero)
    {
        if (Blinks == _lastDodged || hero.InvulnTime > 0f) return;
        _lastDodged = Blinks;
        PerfectDodges++;
    }

    internal void TrackCombatTick(EventList<HeroDamaged> hits)
    {
        CombatTicks++;
        foreach (var hit in hits.AsSpan()) if (hit.Applied > 0) return;
        LongestSafeTicks = Math.Max(LongestSafeTicks, ++SafeTicks);
    }

    internal void Cast(WeaponDef def, int level)
    {
        ref var spell = ref Entry(def.Id);
        spell = spell with { Level = level, Casts = spell.Casts + 1 };
    }

    internal void Hit(Hero hero, int slot, float damage, bool crit, bool killed)
    {
        DamageDealt += damage;
        MaxHit = Math.Max(MaxHit, damage);
        if (damage > 0f)
        {
            Hits++;
            if (crit) Crits++;
        }
        if ((uint)slot >= WeaponSlots.SlotCount || hero.Weapons[slot].Def is not { } def) return;
        ref var spell = ref Entry(def.Id);
        spell = spell with { Level = hero.Weapons[slot].Level, Damage = spell.Damage + damage, Kills = spell.Kills + (killed ? 1 : 0) };
    }

    private ref SpellTally Entry(string id)
    {
        for (var i = 0; i < Spells.Length; i++)
            if (Spells[i].Id == id) return ref Spells[i];
        Spells = [.. Spells, new SpellTally(id, 0, 0, 0, 0)];
        return ref Spells[^1];
    }
}
