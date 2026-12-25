using System.Globalization;
using DiabloDefenceRemastered.Core.Sim.Heroes;
using DiabloDefenceRemastered.Core.Sim.Progression;

namespace DiabloDefenceRemastered.Core.Art;

/// <summary>둘레 아이콘 종류(그리는 쪽이 모양을 고름). <see cref="OsdIcon.Icon"/> 이 있으면 그 그림, 없으면 코드 그림.</summary>
public enum OsdIconKind : byte
{
    /// <summary>올릴 무기(무기 아이콘 + <c>+n</c>).</summary>
    Weapon,
    /// <summary>올릴 무기가 없음 — <c>단련</c>(코드 그림).</summary>
    Temper,
    /// <summary>아직 정하지 않음(닫힌 상자의 무기·정예 상자) — <c>?</c>.</summary>
    Unknown,
    /// <summary>체력 물약(물약 칸이 가득이면 흐리게 + <c>가득</c>).</summary>
    Potion,
    /// <summary>금화 + 값.</summary>
    Gold,
    /// <summary>상자의 강화 선택 횟수.</summary>
    Upgrade,
    /// <summary>주문 보상은 빛기둥이 솟는 마법서 자체가 표시이므로 이름만 그린다.</summary>
    Tome,
    /// <summary>진화 결과 무기 아이콘(금색 테).</summary>
    Evolution,
    /// <summary>빛기둥이 솟는 엘릭서. 이름만 그린다.</summary>
    Elixir,
    /// <summary>상자 아래에 이름과 내용물을 두 줄로 그린다.</summary>
    Contents,
    /// <summary>집기 전에 금서의 대가를 강조한다.</summary>
    Oath,
}

/// <summary>
/// 보상 물체 둘레 아이콘 하나(기획 11.4 "보상 물체 그림과 둘레 아이콘" 표). <see cref="Icon"/> = 그릴 원작 그림(없으면 <see cref="Kind"/> 의 코드 그림),
/// <see cref="Label"/> = 주인공이 300px 안일 때 아이콘 아래 짧은 글자(빈 문자열이면 없음), <see cref="Dim"/> = 흐리게(물약 칸이 가득),
/// <see cref="Detail"/> = 이름 아래 작은 글자(보급 상자의 물약·금화, 정예 상자의 강화 횟수).
/// </summary>
public readonly record struct OsdIcon(OsdIconKind Kind, IconDef? Icon, string Label, bool Dim = false, string Detail = "");

/// <summary>
/// 보상 물체 둘레 아이콘 (v0.9.1 V8, 설계서 6.19 "보상 물체 둘레 아이콘", 기획 11.4 — 표시 전용 순수 함수. 문서는 "WP3 본문, 그리기 WP5" 지만 단계 2 wp5 가 그리기와 함께 만듦,
/// 시험하려고 Core 에 둠 — 13장 WP5 단계 2 기록). 시뮬레이션 상태를 읽기만 하고 바꾸지 않는다(난수를 뽑지 않음).
/// <list type="bullet">
/// <item>보물 상자(<see cref="RewardKind.WeaponBundle"/>): 올릴 무기(<see cref="Pickup.RewardChosen"/> — 상자를 연 뒤 책에. −1 이면 <c>단련</c>, 닫힌 상자는 아직 안 정해 <c>?</c>)
/// + <c>+n</c>, 체력 물약(꾸러미에 있으면 — 칸이 가득이면 흐리게 + <c>가득</c>), 금화(연 뒤 = 정한 값, 닫힌 상자 = 범위 × 액트 <c>gold_scale</c>).
/// 두 단계 보상의 <b>열린 상자</b>는 아이콘이 없다(받을 것은 떨어진 책에).</item>
/// <item>보급 상자(강화 없는 꾸러미): 아이콘 없이 이름과 <c>물약 · 금화 45~90</c> 한 줄. 쏟아진 뒤에는 내용물에 정한 값 한 줄만.</item>
/// <item>마법서·엘릭서: 바닥에 떨어진 보상의 이름 하나. 내용은 집는 순간 정한다.</item>
/// <item>정예 상자(<see cref="PickupKind.Chest"/>): 아이콘 없이 이름과 <c>강화 ×3</c> 한 줄(횟수만큼 마법서가 담겨 보임). 진화가 있으면 진화 아이콘을 따로 놓고 남은 횟수만 강화 메달에 표시한다. 비운 상자는 없음.</item>
/// <item>피의 서약은 닿는 순간 체력을 바치므로 집기 전부터 대가를 표시한다. 그 밖의 성소는 표시하지 않는다.</item>
/// </list>
/// 최대 <see cref="MaxIcons"/> 개. 놓는 자리는 <see cref="Offset"/>(물체 위쪽 호 반지름 28, 위 180° 에 고르게), 흔들림 <see cref="Bob"/>(1초 주기 2px).
/// </summary>
public static class RewardOsd
{
    public const int MaxIcons = 4;
    /// <summary>호 반지름(px, 기획 11.4).</summary>
    public const float ArcRadius = 28f;
    /// <summary>호 가운데 = 발 자리에서 이만큼 위(px — 물체 그림 높이의 어림, 미리보기로 맞춤).</summary>
    public const float ArcLift = 30f;
    /// <summary>아이콘 한 변(px, 기획 11.4 "24px").</summary>
    public const float IconSize = 24f;
    /// <summary>글자를 보이는 주인공 거리(px).</summary>
    public const float LabelRange = 300f;

    /// <summary>아이콘 없이 이름만 띄우는 보상.</summary>
    private static OsdIconKind? NameOnly(RewardDef reward) => reward switch
    {
        { Kind: RewardKind.WeaponCards, Cards.PassivesOnly: true } => OsdIconKind.Elixir,
        { Kind: RewardKind.WeaponCards } => OsdIconKind.Tome,
        _ => null,
    };

    public static IReadOnlyList<OsdIcon> Icons(Pickup pickup, World world)
    {
        ArgumentNullException.ThrowIfNull(pickup);
        ArgumentNullException.ThrowIfNull(world);
        if (pickup.Emptied) return [];
        if (pickup.Reward is { } reward)
        {
            if (pickup.Potions is { } potions)   // 보급 상자: 놓일 때 정한 것을 그대로 적는다
                return [new OsdIcon(OsdIconKind.Contents, null, pickup.RewardStage == RewardPickupStage.Dropped ? "" : reward.Name, Detail: Contents(world, potions, pickup.Value))];
            return Icons(reward, world, pickup.RewardStage == RewardPickupStage.Dropped, pickup.RewardChosen, pickup.Value);
        }
        return pickup.Def.Kind == PickupKind.Chest ? EliteChest(world, Math.Max(1, pickup.Value)) : [];
    }

    /// <summary>담긴 것 한 줄: <c>체력 물약 · 금화 67</c>, <c>체력·마나 물약 · 금화 130</c>, <c>마나 물약 2 · 금화 130</c>. 받을 자리가 없으면 <c>가득 참</c>.</summary>
    private static string Contents(World world, IReadOnlyList<PickupKind> potions, int gold)
    {
        var parts = new List<string>(2);
        if (potions.Count > 0)
        {
            var names = potions.Select(k => k switch { PickupKind.ManaPotionStack => "마나", PickupKind.RejuvPotionStack => "회복", _ => "체력" }).Distinct().ToArray();
            var text = string.Join("·", names) + " 물약";
            if (names.Length < potions.Count) text += $" {potions.Count}";
            parts.Add(potions.Any(k => HeroPotions.CanTake(world, k)) ? text : text + " 가득 참");
        }
        if (gold > 0) parts.Add($"금화 {gold.ToString(CultureInfo.InvariantCulture)}");
        return string.Join(" · ", parts);
    }

    /// <summary>강화 창과 같은 이름을 쓰고, 여러 번 열릴 때만 횟수를 붙인다.</summary>
    private static OsdIcon Upgrade(RewardDef reward, int count)
    {
        var name = reward.Name is { Length: > 0 } text ? text : "강화";
        var label = count > 1 ? string.Create(CultureInfo.InvariantCulture, $"{name} ×{count}") : name;
        return new OsdIcon(OsdIconKind.Upgrade, reward.Icon, label);
    }

    private static RewardDef? UpgradeReward(World world) =>
        world.Defs.Rules.Rooms?.UpgradeReward is { } up ? (up.IsBound ? up.Def : world.Defs.Rewards.Get(up.Id)) : null;

    /// <summary>
    /// 보상 하나의 아이콘. <paramref name="decided"/> = 올릴 무기·금화를 정했음(두 단계 보상의 책), <paramref name="chosen"/>·<paramref name="gold"/> = 그 값.
    /// </summary>
    public static IReadOnlyList<OsdIcon> Icons(RewardDef reward, World world, bool decided, int chosen, int gold)
    {
        ArgumentNullException.ThrowIfNull(reward);
        ArgumentNullException.ThrowIfNull(world);
        if (NameOnly(reward) is { } kind) return [new OsdIcon(kind, null, reward.Name)];
        if (reward.Shrine is { PickWeapon: > 0 })
            return [new OsdIcon(OsdIconKind.Oath, null, reward.Name, Detail: reward.Desc ?? "")];
        var list = new List<OsdIcon>(MaxIcons);
        switch (reward.Kind)
        {
            case RewardKind.WeaponBundle:
            {
                var bundle = reward.Bundle ?? new RewardBundleDef();
                var levels = bundle.WeaponLevels;
                var full = HeroPotions.Full(world) && HeroPotions.FullMana(world);   // 모자란 쪽을 채우므로 둘 다 차야 빠진다
                var potion = bundle.Potions <= 0 ? "" : full ? "가득 참" : bundle.Potions > 1 ? $"물약 {bundle.Potions}" : "물약";
                var coins = !decided ? (bundle.Gold is [_, _] ? GoldRange(world, bundle) : "")
                    : gold > 0 ? $"금화 {gold.ToString(CultureInfo.InvariantCulture)}" : "";
                if (levels <= 0)
                {
                    if (full && potion.Length > 0) potion = $"물약 {potion}";
                    return [new OsdIcon(OsdIconKind.Contents, null, decided ? "" : reward.Name, Detail: string.Join(" · ", new[] { potion, coins }.Where(t => t.Length > 0)))];
                }
                if (UpgradeReward(world) is { } upgrade) list.Add(Upgrade(upgrade, levels));
                else if (!decided) list.Add(new OsdIcon(OsdIconKind.Unknown, null, $"레벨 +{levels}"));
                else if (chosen >= 0 && chosen < WeaponSlots.SlotCount && world.Hero.Weapons[chosen].Def is { } w)
                    list.Add(new OsdIcon(OsdIconKind.Weapon, w.Icon, $"{w.Name} +{levels}"));
                else if (chosen >= Build.BundlePassiveBase && chosen < Build.BundlePassiveBase + PassiveSlots.SlotCount
                         && world.Hero.Passives[chosen - Build.BundlePassiveBase].Def is { } p)
                    list.Add(new OsdIcon(OsdIconKind.Weapon, p.Icon, $"{p.Name} +{levels}"));   // 패시브도 같은 모양(아이콘 + n) — 2026-11-17
                else list.Add(new OsdIcon(OsdIconKind.Temper, null, TemperName(world)));
                if (potion.Length > 0) list.Add(new OsdIcon(OsdIconKind.Potion, PotionIcon(world), potion, full));
                if (coins.Length > 0) list.Add(new OsdIcon(OsdIconKind.Gold, GoldIcon(world), coins));
                break;
            }
        }
        if (list.Count > MaxIcons) list.RemoveRange(MaxIcons, list.Count - MaxIcons);
        return list;
    }

    /// <summary>중간 보스·우두머리·보스가 떨군 상자의 이름.</summary>
    public const string EliteChestName = "정예 상자";

    /// <summary>정예 상자: 강화 횟수 한 줄, 진화가 있으면 그 결과의 아이콘. 둘 다 없는 옛 규칙에서만 <c>?</c> 셋.</summary>
    private static IReadOnlyList<OsdIcon> EliteChest(World world, int uses)
    {
        var upgrade = UpgradeReward(world);
        if (Build.FindEvolution(world) is { } evo)
        {
            var e = new OsdIcon(OsdIconKind.Evolution, evo.Evo.Result.Def.Icon, evo.Evo.Result.Def.Name);
            return upgrade is not null && uses > 1 ? [e, Upgrade(upgrade, uses - 1)] : [e];   // 진화 1회 + 나머지 강화 창(ProgressionService.QueueChest)
        }
        if (upgrade is not null) return [new OsdIcon(OsdIconKind.Contents, null, EliteChestName, Detail: Upgrade(upgrade, uses).Label)];
        return [new OsdIcon(OsdIconKind.Unknown, null, ""), new OsdIcon(OsdIconKind.Unknown, null, "강화"), new OsdIcon(OsdIconKind.Unknown, null, "")];
    }

    /// <summary>
    /// <paramref name="count"/> 개 중 <paramref name="index"/> 번째 아이콘 가운데(호 가운데 기준, 월드 px — y 아래가 +). 위 반원(180°)의 양 끝을 포함해 고르게, 왼쪽부터 —
    /// 하나면 바로 위, 둘이면 왼쪽·오른쪽, 셋이면 180°·90°·0°, 넷이면 60° 간격. 양 끝을 빼고 나누면(45° 간격) 24px 아이콘이 반지름 28 호에서 겹쳤다(미리보기 — 13장 WP5 단계 2 기록).
    /// </summary>
    public static Vector2 Offset(int count, int index)
    {
        if (count <= 0) return Vector2.Zero;
        var a = count == 1 ? MathF.PI * 0.5f : MathF.PI * (count - 1 - index) / (count - 1);   // 왼쪽(π)부터
        return new Vector2(MathF.Cos(a) * ArcRadius, -MathF.Sin(a) * ArcRadius);
    }

    /// <summary>흔들림(px, 1초 주기 ±2 — 스테이지 틱으로, 3.4 표시 시간 규칙).</summary>
    public static float Bob(int stageTick) => 2f * MathF.Sin(MathF.Tau * (stageTick * World.Dt));

    private static string TemperName(World world) =>
        world.Defs.Rules.LevelUp?.Temper is { } id && world.Defs.Rules.LevelUp.Fillers.FirstOrDefault(f => f.Id == id) is { Name.Length: > 0 } f ? f.Name : "단련";

    /// <summary>체력 물약 아이콘: 물약 칸 획득물(<c>potion_stack</c>)의 바닥 그림 마지막 프레임, 없으면 그 draw 그림.</summary>
    private static IconDef? PotionIcon(World world) => FloorIcon(world, PickupKind.PotionStack);

    private static IconDef? GoldIcon(World world) => FloorIcon(world, PickupKind.Gold);

    private static IconDef? FloorIcon(World world, PickupKind kind)
    {
        foreach (var p in world.Defs.Pickups.All)
        {
            if (p.Kind != kind) continue;
            if (p.Floor is { } f) return f.Frame is null && f.Sprite.IsBound ? f with { Frame = f.Sprite.Def.Frames } : f;
            if (p.Draw.Sprite is { } s) return new IconDef { Sprite = s, Frame = p.Draw.Frame };
            return null;
        }
        return null;
    }

    private static string GoldRange(World world, RewardBundleDef bundle)
    {
        var scale = world.Run?.Act.Act.Rewards.GoldScale ?? world.Stage?.Rewards.GoldScale ?? 1f;
        var lo = (int)MathF.Round(bundle.Gold![0] * scale, MidpointRounding.AwayFromZero);
        var hi = (int)MathF.Round(bundle.Gold[1] * scale, MidpointRounding.AwayFromZero);
        return string.Create(CultureInfo.InvariantCulture, $"금화 {lo}~{hi}");
    }
}
