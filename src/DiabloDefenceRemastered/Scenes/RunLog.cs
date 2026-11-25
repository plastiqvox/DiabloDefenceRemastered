using System.Globalization;
using DiabloDefenceRemastered.Core.Sim.Autoplay;

namespace DiabloDefenceRemastered.Scenes;

/// <summary>
/// <c>ROOM</c> 줄에 <c>RoomRecord</c> 밖에서 더하는 값(단계 2 wp6): 들어올 때 최대 체력(<c>hp_in</c> 비율), 그 방 처치·얻은 금화.
/// 보스 묶음 B: 그 방 순간이동 수(<c>RunStats.Blinks</c> 차이)·받은 피해(<c>RunStats.DamageTaken</c> 차이 — 열린 질문 56·58 의 보스 방 자료).
/// 2026-11-18 육성 개편 1단계: 그 방에서 닫은 선택 창 수(<c>IProgression.WindowsClosed</c>)·방을 나갈 때 스킬 레벨 합·최고 스킬 레벨(무기·패시브 칸, 특성 빼고 — <see cref="SkillLevels"/>).
/// 2026-11-21 조작 정체성 A("키 주문 액션이 주, 자동은 보조"): 그 방에서 키 주문·자동 스킬이 넣은 피해(<c>RunStats.DamageByWeapon</c> 칸별 차이를 나갈 때 칸의 주문 종류로 나눔 — <see cref="SplitDamage"/>).
/// </summary>
public readonly record struct RoomLogExtra(float MaxHpIn, int Kills, int Gold, int Blinks = 0, float Damage = 0f, int Windows = 0, int SkillSum = 0, int SkillMax = 0,
                                           float DamageKey = 0f, float DamageAuto = 0f, float ManaShort = -1f, int Casts = 0)
{
    /// <summary>
    /// 칸별 누적 피해 <paramref name="now"/> − <paramref name="before"/> 를 키 주문(<c>Active</c>)·자동 스킬로 나눈다. 칸의 종류는 나갈 때 그 칸 주문으로 본다
    /// (방 안에서 칸을 바꾸면 그 칸 피해가 새 주문 쪽으로 세어진다 — 드묾). 발동 피해(감전·혜성·가시 — 칸 없음)는 셈에 없다.
    /// </summary>
    public static (float Key, float Auto) SplitDamage(Hero hero, float[] now, float[] before)
    {
        float key = 0f, auto = 0f;
        for (var i = 0; i < Math.Min(now.Length, before.Length) && i < WeaponSlots.SlotCount; i++)
        {
            var d = now[i] - before[i];
            if (d <= 0f || hero.Weapons[i].Def is not { } def) continue;
            if (def.Active) key += d;
            else auto += d;
        }
        return (key, auto);
    }

    /// <summary>주인공 칸의 스킬 레벨 합·최고(무기 그릇 + 패시브 그릇 — 특성은 칸 밖이라 빠짐).</summary>
    public static (int Sum, int Max) SkillLevels(Hero hero)
    {
        var sum = 0;
        var max = 0;
        for (var i = 0; i < WeaponSlots.SlotCount; i++)
            if (!hero.Weapons[i].IsEmpty) { sum += hero.Weapons[i].Level; max = Math.Max(max, hero.Weapons[i].Level); }
        for (var i = 0; i < PassiveSlots.SlotCount; i++)
            if (!hero.Passives[i].IsEmpty) { sum += hero.Passives[i].Level; max = Math.Max(max, hero.Passives[i].Level); }
        return (sum, max);
    }
}

/// <summary>
/// 판정용 고정 로그 문장 중 화면 쪽(WP6)이 쓰는 것 (설계서 9절): <c>SCENE</c>·<c>RESULT</c>·<c>ROOM</c>·<c>INNER_ROOMS</c>·<c>DOOR_SKIP</c>·<c>REWARD_STALL</c>·<c>VISIT</c>·<c>VISIT_SKIP</c>·<c>VISITS</c>.
/// 문장 모양만 여기서 만든다(순수 함수) — 언제 쓰는지는 <c>PlayScene</c>·<c>ResultScene</c>.
/// 숫자는 고정 문화(점 소수, 쉼표 없음)로 쓴다 — 로그를 읽는 판정 스크립트가 PC 지역 설정에 흔들리지 않게.
/// </summary>
public static class RunLog
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static string Seconds(int ticks) => (ticks / (float)World.TicksPerSecond).ToString("0.##", Inv);

    /// <summary><c>SCENE &lt;이름&gt; app_tick=…</c>.</summary>
    public static string Scene(string name, AppTick tick) => $"SCENE {name} app_tick={tick}";

    /// <summary>
    /// <c>RESULT start=&lt;시작 액트 ID&gt; hero=… outcome=victory|defeat depth=&lt;액트&gt;:&lt;순번&gt; run_time=… level=… kills=… gold_spent=… seed=…</c>(v0.7 — 단계 2 wp6: <c>gold_spent</c> = <c>RunStats.GoldSpent</c>).
    /// </summary>
    public static string Result(RunResult r, ulong seed, int goldSpent = 0) =>
        string.Create(Inv, $"RESULT start={r.StartActId} hero={r.HeroClassId} outcome={(r.Victory ? "victory" : "defeat")} depth={r.Reached} run_time={r.RunTime:0.##} level={r.Level} kills={r.Kills} gold_spent={goldSpent} seed={seed}");

    /// <summary>
    /// <c>ROOM act=&lt;n&gt; room=&lt;n&gt; map=&lt;원판 id&gt; mirror=&lt;0|1&gt; gate_in=&lt;id&gt; reward=&lt;id|-&gt; door=&lt;id|-&gt; clear_tick=&lt;틱&gt; cleanup_s=&lt;초&gt; boss_s=&lt;초|-&gt; picks_left=&lt;n|-&gt; level=&lt;n&gt;</c>(v0.8)
    /// + 단계 2 wp6(기획 15절 v0.9·v0.9.1): <c>hp_in=&lt;0..1|-&gt; kills=&lt;n&gt; gold=&lt;n&gt; gold_spent=&lt;n&gt; shop=&lt;상인 ID|-&gt; potions=&lt;n&gt; drunk=&lt;n&gt;</c>
    /// + 보스 묶음 B: <c>blinks=&lt;n&gt; damage=&lt;받은 피해&gt;</c>(<paramref name="extra"/>)
    /// + 2026-11-18 육성 개편 1단계: <c>windows=&lt;그 방에서 닫은 선택 창 수&gt; skill_sum=&lt;스킬 레벨 합&gt; skill_max=&lt;최고 스킬 레벨&gt;</c>(나갈 때 — <paramref name="extra"/>)
    /// + 2026-11-21 조작 정체성 A: <c>dmg_key=&lt;키 주문 피해&gt; dmg_auto=&lt;자동 스킬 피해&gt; mana_short=&lt;쿨이 끝난 키 주문 칸 틱 중 마나 부족 비율|-&gt; casts=&lt;키 주문 시전 수&gt;</c>(그 방).
    /// <c>hp_in</c> = <c>RoomRecord.HpIn</c> ÷ 들어올 때 최대 체력(<paramref name="extra"/> — 모르면 <c>-</c>), <c>kills</c>·<c>gold</c> = 그 방 동안 <c>RunStats.Kills</c>·<c>Gold</c>(얻은 금화)의 차이
    /// (<c>RoomRecord</c> 에 없는 두 값 — <c>PlayScene</c> 이 방마다 센다, 13장 WP6 단계 2 기록의 WP1h 요청), 나머지는 <c>RoomRecord</c> 그대로.
    /// </summary>
    public static string Room(in RoomRecord r, in RoomLogExtra extra = default) =>
        string.Create(Inv,
            $"ROOM act={r.Act} room={r.Number} map={r.MapId} mirror={(r.Mirrored ? 1 : 0)} gate_in={r.GateIn} reward={r.RewardId ?? "-"} door={r.Door ?? "-"} " +
            $"clear_tick={r.ClearTick} cleanup_s={Seconds(r.CleanupTicks)} " +
            $"boss_s={(r.BossClockTicks >= 0 ? Seconds(r.BossClockTicks) : "-")} picks_left={(r.PicksLeft >= 0 ? r.PicksLeft.ToString(Inv) : "-")} level={r.Level} " +
            $"hp_in={(r.HpIn >= 0f && extra.MaxHpIn > 0f ? Math.Clamp(r.HpIn / extra.MaxHpIn, 0f, 1f).ToString("0.##", Inv) : "-")} kills={extra.Kills} gold={extra.Gold} " +
            $"gold_spent={r.GoldSpent} shop={r.Shop ?? "-"} potions={r.Potions} drunk={r.Drunk} blinks={extra.Blinks} damage={extra.Damage:0.#} " +
            $"windows={extra.Windows} skill_sum={extra.SkillSum} skill_max={extra.SkillMax} dmg_key={extra.DamageKey:0} dmg_auto={extra.DamageAuto:0} " +
            $"mana_short={(extra.ManaShort >= 0f ? extra.ManaShort.ToString("0.##", Inv) : "-")} casts={extra.Casts}");

    /// <summary>
    /// 방이 끝날 때 안쪽 방 기준점마다 한 줄(v0.7.1): <c>INNER_ROOMS act=&lt;n&gt; room=&lt;n&gt; map=&lt;id&gt; anchor=&lt;기준점 ID&gt; doors=… inside_s=… damage=… supplies=…</c>.
    /// 안쪽 방이 없는 맵이면 빈 목록. <c>World.InnerRoomPresence</c> 를 아직 채우지 않은 월드(배열 길이가 방 수보다 짧음)는 0 으로 쓴다.
    /// </summary>
    public static IEnumerable<string> InnerRooms(World world)
    {
        if (world.Room is not { } room) yield break;
        var rooms = world.InnerRooms.Rooms;
        var p = world.InnerRoomPresence;
        for (var i = 0; i < rooms.Count; i++)
        {
            var r = rooms[i];
            var ticks = i < p.TicksInside.Length ? p.TicksInside[i] : 0;
            var damage = i < p.DamageInside.Length ? p.DamageInside[i] : 0f;
            var supplies = i < p.SuppliesTaken.Length ? p.SuppliesTaken[i] : 0;
            yield return string.Create(Inv,
                $"INNER_ROOMS act={room.Plan.Act} room={room.Plan.Number} map={room.Plan.MapId} anchor={r.Id} doors={r.Doors} inside_s={Seconds(ticks)} damage={damage:0.#} supplies={supplies}");
        }
    }

    /// <summary><c>CLEAR act=&lt;액트 ID&gt; nth=&lt;몇 번째 클리어&gt; shards=&lt;파편 덩이&gt;</c>(2026-11-18 첫 클리어 플래그 — 이긴 판의 결과 화면에서 한 줄).</summary>
    public static string Clear(string actId, int nth, int shards) => string.Create(Inv, $"CLEAR act={actId} nth={nth} shards={shards}");

    /// <summary><c>DOOR_SKIP act=&lt;n&gt; room=&lt;n&gt; stage_tick=&lt;틱&gt;</c>.</summary>
    public static string DoorSkip(in DoorSkip s) => string.Create(Inv, $"DOOR_SKIP act={s.Act} room={s.Room} stage_tick={s.StageTick}");

    /// <summary><c>REWARD_STALL act=&lt;n&gt; room=&lt;n&gt; phase=&lt;단계&gt; stage_tick=&lt;틱&gt;</c>.</summary>
    public static string RewardStall(in RewardStall s) =>
        string.Create(Inv, $"REWARD_STALL act={s.Act} room={s.Room} phase={s.Phase.ToString().ToLowerInvariant()} stage_tick={s.StageTick}");

    /// <summary><c>VISIT map=… room=… stage_tick=…</c> 또는 <c>VISIT_SKIP …</c>(v0.7 — <c>map=</c>).</summary>
    public static string Visit(in RoomVisit v) =>
        string.Create(Inv, $"{(v.Skipped ? "VISIT_SKIP" : "VISIT")} map={v.MapId} room={v.RoomId} stage_tick={v.StageTick}");

    /// <summary>판 끝 <c>VISITS map=… room=… visits=… skips=… inside_s=… damage=…</c>.</summary>
    public static string Visits(in RoomVisitStats s) =>
        string.Create(Inv, $"VISITS map={s.MapId} room={s.RoomId} visits={s.Visits} skips={s.Skips} inside_s={Seconds(s.TicksInside)} damage={s.DamageInside:0.#}");
}
