using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Heroes;
using DiabloDefenceRemastered.Core.Sim.Progression;
using DiabloDefenceRemastered.Core.Sim.Shops;

namespace DiabloDefenceRemastered.Core.Sim.Pickups;

/// <summary>
/// 단계 14 DeathRewards (WP3, 설계서 3.5·6.9): 이번 틱 <c>EnemyKilled</c> 중 <c>KillCause.Damage</c> 만 — 처치 수, 경험치 보석 하나(값 = 적 경험치 × 등급 배율, 색 = 값 범위),
/// 드롭 표(일반 = 적 정의, 정예·우두머리 = 등급 표가 있으면 그것). 보석이 상한(<c>rules.caps.gems</c>)이면 새 보석 대신 마지막 보석(더미)에 값을 더한다(기획 11.1).
/// </summary>
public sealed class DeathRewardsSystem : ISimSystem
{
    public const int DefaultGemCap = 300;
    /// <summary>드롭이 보석과 겹치지 않게 비키는 거리(px).</summary>
    public const float DropScatter = 12f;

    public void Tick(World world)
    {
        var kills = world.Events.Current.EnemyKilled;
        for (var i = 0; i < kills.Count; i++)
        {
            ref readonly var k = ref kills[i];
            if (k.Cause != KillCause.Damage || (uint)k.DefIndex >= (uint)world.Defs.Enemies.Count) continue;
            var def = world.Defs.Enemies[k.DefIndex];
            world.RunStats.Kills++;
            int nth = world.RunStats.EliteKills;
            if (def.Strong || k.Rank != EnemyRank.Normal) world.RunStats.EliteKills++;
            var rank = k.Rank switch
            {
                EnemyRank.Elite => world.Defs.Rules.Ranks?.Elite,
                EnemyRank.Unique => world.Defs.Rules.Ranks?.Unique,
                _ => null,
            };
            // 소환된 부하는 처치 수와 드롭만 인정한다. 즉시 지급과 보석 모두 경험치가 없다.
            var xp = k.IsSummoned ? 0 : (int)MathF.Round(def.Xp * (rank?.Xp ?? 1f), MidpointRounding.AwayFromZero);
            // 2026-11-15 사용자 결정 "경험치 보석을 없애기": xp_on_kill 이면 처치 순간 바로 경험치(보석을 줍는 동선 없음), 아니면 예전 보석
            if (xp > 0)
            {
                if (world.Defs.Rules.LevelUp?.XpOnKill == true) (world.Progression as ProgressionService)?.AddXp(xp);
                else DropGem(world, k.Pos, xp);
            }
            var table = rank?.DropTable?.Def ?? def.DropTable?.Def;
            if (table is not null) Roll(world, table, Beside(world, k, def), nth);
        }
    }

    // 등 뒤에서 가까운 쪽부터 본다. 쓰러지는 몸은 옆과 앞으로 퍼진다
    private static readonly float[] DropTurns = [0f, 45f, -45f, 90f, -90f];

    /// <summary>드롭의 가운데 자리. <c>drop_behind</c> 가 있으면 몸의 등 뒤로 비키고, 벽에 막혀 비킬 데가 없으면 그 자리에 둔다.</summary>
    private static Vector2 Beside(World world, in EnemyKilled k, EnemyDef def)
    {
        if (def.DropBehind <= 0f || world.Nav is not { } nav) return k.Pos;
        var back = -MathX.NormalizeOr(k.Facing, Vector2.UnitY);
        foreach (var turn in DropTurns)
        {
            var (sin, cos) = MathF.SinCos(turn * MathF.PI / 180f);
            var at = k.Pos + new Vector2(back.X * cos - back.Y * sin, back.X * sin + back.Y * cos) * def.DropBehind;
            if (nav.IsInsideMap(at) && nav.Clearance(at) >= DropScatter && nav.HasClearLine(k.Pos, at, 1f)) return at;
        }
        return k.Pos;
    }

    private static void DropGem(World world, Vector2 pos, int value)
    {
        var cap = world.Defs.Rules.Caps?.Gems ?? DefaultGemCap;
        var pickups = world.Pickups;
        var count = 0;
        Pickup? last = null;
        for (var i = 0; i < pickups.Count; i++)
        {
            var p = pickups[i];
            if (p.Removed || p.Def.Kind != PickupKind.Xp) continue;
            count++;
            last = p;
        }
        if (count >= cap && last is not null)
        {
            last.Value += value;
            var red = GemFor(world, int.MaxValue);
            if (red is not null && last.Def != red) last.Def = red;
            return;
        }
        if (GemFor(world, value) is { } gem) world.Spawner.SpawnPickup(new PickupSpawn(gem, pos, value));
    }

    /// <summary>값이 범위 안인 보석(없으면 범위 최솟값이 가장 큰 보석 중 값 이하인 것, 그래도 없으면 첫 보석).</summary>
    internal static PickupDef? GemFor(World world, int value)
    {
        PickupDef? best = null;
        PickupDef? first = null;
        foreach (var p in world.Defs.Pickups.All)
        {
            if (p.Kind != PickupKind.Xp) continue;
            first ??= p;
            if (p.ValueRange is not [var lo, var hi]) continue;
            if (value >= lo && value <= hi) return p;
            if (value >= lo && (best?.ValueRange is not [var blo, _] || lo > blo)) best = p;
        }
        return best ?? first;
    }

    /// <summary>
    /// 이 판에서 <paramref name="nth"/>번째(0부터)로 잡은 강한 적이 주는가. 판 씨앗과 차례만으로 정해서, 저장에 적지 않아도
    /// <paramref name="sure"/>번 잇달아 안 나온 뒤에는 반드시 나온다.
    /// </summary>
    public static bool Promised(ulong seed, int nth, float chance, int sure)
    {
        int dry = 0;
        for (int i = 0; ; i++)
        {
            uint h = StableHash.Of(StableHash.Of((uint)seed, (uint)(seed >> 32)), (uint)i);
            bool drops = dry >= sure || h / 4294967296.0 < chance;
            if (i == nth) return drops;
            dry = drops ? 0 : dry + 1;
        }
    }

    private static void Roll(World world, DropTableDef table, Vector2 pos, int nth)
    {
        var rng = world.Rng.Drop;
        var n = 0;
        foreach (var entry in table.Entries)
        {
            if (!(entry.SureAfter > 0 ? Promised(world.Run?.Seed ?? world.Seed, nth, entry.Chance, entry.SureAfter) : rng.Chance(entry.Chance))) continue;
            var value = entry.Value is [var lo, var hi] ? rng.RangeInclusive(lo, hi) : 0;
            var a = MathF.Tau * (n++ % 8) / 8f;
            world.Spawner.SpawnPickup(new PickupSpawn(entry.Pickup.Def, pos + new Vector2(MathF.Cos(a), MathF.Sin(a)) * DropScatter, value));
        }
    }
}

/// <summary>
/// 단계 15 Pickups (WP3, 기획 11.1·11.4, 설계서 6.9·6.18): 앞 틱 <c>RoomCleared</c> → 보석·금화 끌어당김(보스 방이면 체력 전부) →
/// 획득 반경 안 보석·금화가 날아옴(처음 200px/s, 초당 +600) → 몸에 닿으면 획득(물약·룬·상자·보상 물체는 닿아야). 물약 칸이 가득이면 체력 물약은 남는다(보상 물체는 늘 집힘).
/// 보상 물체 = <see cref="ProgressionService.CollectReward"/>·신호 <c>RewardCollected</c>(v0.9.1 두 단계 보상은 상자에 닿으면 <see cref="ProgressionService.DropReward"/> — 책에 닿아야 받음),
/// 방 보급 = <c>SupplyCollected</c>, 금화 = 지갑과 얻은 금화(<see cref="Wallet"/>). 끝에 상인 열기 판정(v0.9 — <see cref="ShopService.TryOpen"/>, 이동이 끝난 자리로).
/// </summary>
public sealed class PickupsSystem : ISimSystem
{
    public const float MagnetStartSpeed = 200f;
    public const float MagnetAccel = 600f;

    public void Tick(World world)
    {
        var hero = world.Hero;
        var cleared = world.Events.Previous.RoomCleared;
        for (var i = 0; i < cleared.Count; i++)
        {
            MagnetizeAll(world, includeGold: true);
            if (cleared[i].Kind == RoomKind.Boss && !hero.Dead) world.ApplyHealing(hero.MaxHp);
        }
        if (hero.Dead) return;

        var radius = HeroStats.PickupRadius(hero);
        var lifeBonus = MetaProgress.PickupLife(world);
        var store = world.Pickups;
        for (var i = 0; i < store.Count; i++)
        {
            var p = store[i];
            if (p.Removed) continue;
            var prevAge = p.Age;
            p.Age += World.Dt;
            if (LifeLeft(p, lifeBonus) <= 0f) { store.RemoveAt(i); continue; }   // 2026-11-24 "일정 시간 지나면 사라지게"
            // 병만 정점에서 출렁인다. 마법서와 피의 서약도 같은 시점에 처음 착지하고 공중에서 주우면 남은 소리를 생략한다.
            var potion = p.Def.Kind is PickupKind.PotionStack or PickupKind.ManaPotionStack or PickupKind.RejuvPotionStack;
            if (potion || p.Reward is { Kind: RewardKind.WeaponCards } or { Shrine.PickWeapon: > 0 })
            {
                var bottle = potion || p.Reward?.Cards is { PassivesOnly: true };
                if (bottle && prevAge < PickupArt.PotionFallTime && p.Age >= PickupArt.PotionFallTime)
                    world.Presentation.Cue(new CueEvent(world.Tick, CueKind.PotionFalling, p.Pos, p.Def));
                if (prevAge < PickupArt.LandTime && p.Age >= PickupArt.LandTime)
                    world.Presentation.Cue(new CueEvent(world.Tick, CueKind.PickupLanded, p.Pos, p.Def));
            }
            var d = hero.Pos - p.Pos;
            var dist = d.Length();
            if (!p.Magnetized && p.Def.Magnet && p.Reward is null && dist <= radius) Magnetize(p);
            if (p.Magnetized)
            {
                p.MagnetSpeed += MagnetAccel * World.Dt;
                var step = p.MagnetSpeed * World.Dt;
                p.Pos = step >= dist ? hero.Pos : p.Pos + d / dist * step;
                dist = Vector2.Distance(hero.Pos, p.Pos);
            }
            if (dist > hero.Radius + p.Radius) continue;
            // v0.9.1 V8(단계 2 wp5 이음새): 상자를 연 이 틱에 떨어진 책은 이 틱에 집지 않는다 — DropReward 가 저장소 끝에 붙여 이 반복이 곧 만나고,
            // 책 자리가 벽·맵 끝 때문에 상자 쪽으로 당겨지면 몸에 바로 닿아 책이 한 프레임도 안 보인 채 받아졌다(시험 Art/ChestBookSameTickTests)
            if (p.Reward is not null && p.RewardStage == RewardPickupStage.Dropped && p.SpawnTick == world.Tick) continue;
            if (Collect(world, p)) store.RemoveAt(i);
        }
        (world.ShopService as ShopService)?.TryOpen();
    }

    /// <summary>
    /// 바닥에서 사라지기까지 남은 초(2026-11-24 사용자 "템은 직접 먹어야 함, 일정 시간 지나면 사라지게" — <c>PickupDef.Life</c> + 해금 <c>pickup_life</c>).
    /// 수명이 없거나 방 보급·문 보상 물체면 무한. 그리기가 끝 몇 초를 깜빡인다.
    /// </summary>
    public static float LifeLeft(World world, Pickup p) => LifeLeft(p, p.Def.Life is null ? 0f : MetaProgress.PickupLife(world));

    private static float LifeLeft(Pickup p, float bonus) =>
        p.Def.Life is { } life && p.SupplyRoom is null && p.Reward is null ? life + bonus - p.Age : float.PositiveInfinity;

    private static void Magnetize(Pickup p)
    {
        p.Magnetized = true;
        p.MagnetSpeed = MagnetStartSpeed;
    }

    /// <summary>맵의 보석(과 금화)을 모두 끌어당김(끌어당김 룬·방 정리).</summary>
    internal static void MagnetizeAll(World world, bool includeGold)
    {
        var store = world.Pickups;
        for (var i = 0; i < store.Count; i++)
        {
            var p = store[i];
            if (p.Removed || p.Magnetized || p.Reward is not null) continue;
            if (p.Def.Kind == PickupKind.Xp || includeGold && p.Def.Kind == PickupKind.Gold) Magnetize(p);
        }
    }

    /// <summary>획득. 집지 않고 남으면 false(물약 칸이 가득일 때의 체력 물약·두 단계 보상의 상자 — v0.9.1, 연 정예 상자).</summary>
    private static bool Collect(World world, Pickup p)
    {
        var hero = world.Hero;
        var def = p.Def;
        var progression = world.Progression as ProgressionService;
        if (p.Emptied) return false;
        if (p.Reward is { } reward)
        {
            if (reward.Drop is { } drop && p.Def.Id != drop.Id && progression is not null)
            {
                // v0.9.1 V8 두 단계 보상: 닫힌 상자에 닿으면 열려 책이 떨어진다(열린 상자는 그대로 남고 다시 집히지 않음)
                progression.DropReward(p);
                return false;
            }
            progression?.CollectReward(reward, p);
            if (world.Room is { } current && current.Reward == reward) current.RewardCollected = true;
            world.Presentation.Cue(new CueEvent(world.Tick, CueKind.RewardCollected, p.Pos, reward));
            if (p.SupplyRoom is { } room) world.Events.Current.SupplyCollected.Add(new SupplyCollected(room, def, p.Pos));
            return true;
        }
        switch (def.Kind)
        {
            case PickupKind.Xp:
                progression?.AddXp(p.Value);
                break;
            case PickupKind.Gold:
                Wallet.Earn(world, (int)MathF.Round(p.Value * (1f + hero.Stats[StatKey.GoldPct]), MidpointRounding.AwayFromZero));
                break;
            case PickupKind.PotionStack:
                // v0.9.1 V9: 물약 칸에 하나 쌓임(바로 마시지 않음). 칸이 가득이면 안 집힘(그대로 남음 — 6.19 "물약 칸")
                if (HeroPotions.Full(world)) return false;
                HeroPotions.Add(world, 1);
                break;
            case PickupKind.ManaPotionStack:   // 2026-11-15 마나 물약 — 체력 물약과 같은 규칙(가득이면 안 집힘)
                if (HeroPotions.FullMana(world)) return false;
                HeroPotions.AddMana(world, 1);
                break;
            case PickupKind.RejuvPotionStack:  // 2026-11-15 회복 물약(체력·마나 둘 다)
                if (HeroPotions.FullRejuv(world)) return false;
                HeroPotions.AddRejuv(world, 1);
                break;
            case PickupKind.Surge:
                world.Combat.SurgeTicks = Math.Max(1, MathX.SecondsToTicks(def.Duration ?? 0f, World.Dt));
                world.Combat.SurgePct = def.Amount ?? 0f;
                for (var i = 0; i < WeaponSlots.SlotCount; i++)
                    if (!hero.Weapons[i].IsEmpty && !hero.Weapons[i].Pattern.Active) hero.Weapons[i].Cooldown = 0f;
                break;
            case PickupKind.Magnet:
                MagnetizeAll(world, includeGold: false);
                break;
            case PickupKind.Chest:
                // 2026-11-18 육성 개편 1단계: 강화 창 규칙이 있으면 강화 횟수만큼 강화 창(성장 모듈이 없으면 예전 상자 대기)
                if (progression is not null) progression.QueueChest(p.Value);
                else world.Combat.Chests.Add(Math.Max(1, p.Value));
                break;
        }
        world.Presentation.Cue(new CueEvent(world.Tick, CueKind.PickupCollected, p.Pos, def));
        if (p.SupplyRoom is { } supply) world.Events.Current.SupplyCollected.Add(new SupplyCollected(supply, def, p.Pos));
        if (def is not { Kind: PickupKind.Chest, Opened: not null }) return true;
        // 2026-12-23 정예 상자도 보급 상자처럼 연 뒤 빈 상자가 남는다. 문은 더 막지 않는다
        p.RewardStage = RewardPickupStage.Dropped;
        p.GatesExit = false;
        return false;
    }
}
