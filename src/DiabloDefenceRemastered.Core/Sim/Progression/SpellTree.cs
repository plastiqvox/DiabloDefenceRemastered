using DiabloDefenceRemastered.Core.Sim.Weapons;

namespace DiabloDefenceRemastered.Core.Sim.Progression;

/// <summary>주문 선택과 같은 규칙으로 만든 읽기 전용 목록. 원소와 서클은 배치 기준이며 선행 주문 조건은 없다.</summary>
public sealed record SpellNode(WeaponDef Spell, int Level, int KeyIndex, bool Available, string[] Requirements)
{
    public bool Learned => Level > 0;
}

public sealed record PassiveNode(PassiveDef Skill, int Level, string? Requirement)
{
    public bool Learned => Level > 0;
    public bool Available => Requirement is null;
}

public static class SpellTree
{
    public static IReadOnlyList<PassiveNode> ReadPassives(World world)
    {
        List<PassiveNode> nodes = [];
        foreach (var skill in world.Defs.Passives.All)
        {
            if (!skill.Offer || !Build.Selectable(world, skill)) continue;
            var slot = Build.PassiveSlotOf(world.Hero, skill.Id);
            var level = slot >= 0 ? world.Hero.Passives[slot].Level : 0;
            string? requirement = null;
            if (level == 0 && skill.MetaLocked && !MetaProgress.Unlocked(world, skill.Id))
                requirement = world.Defs.Rules.Meta?.Milestones.FirstOrDefault(m => m.Unlocks.Contains(skill.Id))?.Name
                    ?? "영구 해금 필요";
            else if (level == 0 && world.Hero.PassiveSlotsOpen == 0)
                requirement = "패시브 칸 해금 필요";
            nodes.Add(new(skill, level, requirement));
        }
        return nodes;
    }

    public static IReadOnlyList<SpellNode> Read(World world)
    {
        List<Candidate> pool = [];
        Build.WeaponCandidates(world, pool, 1f, 1f);
        var cap = Build.CircleCap(world);
        List<SpellNode> nodes = [];
        foreach (var spell in world.Defs.Weapons.All)
        {
            var slot = Build.WeaponSlotOf(world.Hero, spell.Id);
            if (slot >= 0)
            {
                nodes.Add(new(spell, world.Hero.Weapons[slot].Level, WeaponsSystem.SpellIndex(world.Hero, slot), true, []));
                continue;
            }
            if (!Build.Selectable(world, spell)) continue;
            var available = pool.Any(c => c.Kind == CardKind.NewWeapon && c.Id == spell.Id);
            List<string> requirements = [];
            if (spell.Circle > cap && world.Defs.Rules.Rooms?.CircleFrom is { } rooms && spell.Circle <= rooms.Count)
                requirements.Add($"제{rooms[spell.Circle - 1]}방 도달");
            if (world.Defs.Rules.Meta is { } meta)
                foreach (var m in meta.Milestones)
                    if (m.Circles.Contains(spell.Circle) && !world.Options.Milestones.Contains(m.Id))
                        requirements.Add(m.Name);
            if (MetaProgress.CircleOpen(world, spell.Circle) && !MetaProgress.SpellOpen(world, spell))
                requirements.Add("아르켄 처치 보상에서 선택");
            if (spell.MetaLocked && !MetaProgress.Unlocked(world, spell.Id)) requirements.Add("영구 해금 필요");
            if (!available && requirements.Count == 0) requirements.Add("주문 칸 해금 필요");
            nodes.Add(new(spell, 0, -1, available, [.. requirements]));
        }
        return nodes;
    }
}
