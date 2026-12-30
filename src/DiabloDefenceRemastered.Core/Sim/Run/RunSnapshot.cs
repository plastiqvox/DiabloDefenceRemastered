using System.Globalization;
using System.Text;
using System.Text.Json;
using DiabloDefenceRemastered.Core.Data.Json;

namespace DiabloDefenceRemastered.Core.Sim.Run;

/// <summary>
/// 멈춘 판 하나(v0.8 → v0.8.1, 설계서 3.6 결정 4 "계단 저장"·8.3 — 계약·구현 WP1f, 파일 <c>run.json</c> 은 WP7). STJ 로 그대로 쓰고 읽는다(저장 파일 모양 = 이 record).
/// 2026-12-28 부터는 방에 들어설 때마다 <see cref="RunSession.Checkpoint"/> 가 만들고, 게임은 이것을 쓴다. 이때 <see cref="Room"/> 이 있고 <see cref="NextActId"/> 는 그 방의 액트다.
/// <see cref="RunSession.Suspend"/> 가 계단 문으로 나간 틱의 정산 뒤에 만들고, 이어 하기 생성자가 다음 액트 1번 방부터 잇는다 — 이어 한 판 = 끊지 않은 판.
/// <list type="bullet">
/// <item><see cref="Carry"/> 는 <see cref="IHeroCarry"/> 가 없는 판(WP3 없는 시험)에서만 null — 등록 여부와 null 여부가 다르면 불일치.</item>
/// <item><see cref="Format"/>: 짐·<see cref="RunStats"/>·<see cref="FairnessCounters"/>·<see cref="RoomRecord"/>·<see cref="RunDepth"/>·이 record 의 모양이 바뀌면 <see cref="CurrentFormat"/> 을 올린다
/// (모양 지문 시험이 지킴). 17·18은 이전 패시브를 변환해 읽으며 나머지 불일치는 거부한다.</item>
/// </list>
/// </summary>
/// <param name="NextActRoomsHash">다음 액트 <c>rooms</c> 표 해시(<see cref="RoomsHash"/> — 8.3 깊이 기록과 같은 식).</param>
/// <param name="MerchantsMet">v0.9: 이 판에 들어간 상인 방의 상인 ID(서수 순 — <c>RunState.MerchantsMet</c>). 액트마다 세는 상인 수는 다음 액트에서 0 이라 넣지 않는다.</param>
/// <param name="Room">방 입구에서 멈춘 판이면 그 방에 들어설 때의 값. 계단에서 멈춘 판이면 null(다음 액트의 첫 방부터).</param>
public sealed record RunSnapshot(int Format, ulong Seed, string StartActId, string? HeroClassId, string NextActId, int NextActNumber, string NextActRoomsHash,
                                 HeroCarry? Carry, RunStats Stats, FairnessCounters Fairness, int ElapsedTicks, RunDepth Depth, IReadOnlyList<RoomRecord> Rooms,
                                 IReadOnlyList<string> MerchantsMet, RoomEntry? Room = null)
{
    /// <summary>
    /// 지금 저장 모양의 판(v0.8.1 → v0.9 WP1g: 2 — 짐에 장비·지갑·물약 칸·만렙 순번, <c>RunStats.GoldSpent</c>·<c>PotionsDrunk</c>, <c>RoomRecord</c> 새 열, <c>MerchantsMet</c>).
    /// 모양 지문 시험의 기대 값(<see cref="ShapeFingerprint"/>)과 함께 올린다. 옛 판 1 의 <c>run.json</c> 은 불일치로 버려진다(8.3 — 단계 1 은 계단 저장을 쓰지 않음).
    /// 보스 묶음 B(6.20 ⑮): 3 — <c>StatKey</c> 에 순간이동 키 셋(짐 <c>CarriedStat</c> 이 담음)·<c>RunStats.Blinks</c>. 옛 판 2 의 <c>run.json</c> 은 버려진다 —
    /// 액트 1 보스 방 문 단계의 계단 저장(<c>RunSession.CanSuspend</c> — 다음 액트가 있으면 열림)으로 판 2 저장을 해 둔 사용자는 그 판 하나를 잃는다(8.3, 6.20 ⑮ 가 받아들임).
    /// 4 — <c>StatKey.BlinkDistance</c>(2026-11-13 순간이동 1칸·96px 시작, 숙련이 거리를 늘림). 옛 판 3 의 계단 저장은 같은 식으로 버려진다.
    /// </summary>
    public const int CurrentFormat = 21;   // 21: 방 입구 저장 Room(없으면 앞 판과 같은 모양이라 20 호환), 20: 마력 비축 키를 끝에 추가(19 호환), 19: 보조 패시브·영구 성장 능력치 추가, 18: 결과 화면 전투·주문·방 기록, 17: StatKey 바람 연계 whirl_burst·caught_pct(2026-12-04 — 뒤에 더함), 16: StatKey 바람 숙련 wind_pct·wind_pull(2026-12-04 — 뒤에 더함), 15: StatKey 패시브 재편(2026-12-03 — 옛 발동 키 9 빼고 원소 숙련·연계 키 13), 14: StatKey.CritDamage(2026-12-03 육성 재설계 — 정밀 카드), 13: StatKey.FrostSlow 없앰(2026-11-29 자동 스킬·서리 손길 없앰 — 뒤 키 번호가 당겨짐), 12: StatKey.ThornsDamage(2026-11-21 가시 패시브), 11: RoomRecord.Collapsed 없앰(2026-11-19 정리 안전장치 없앰), 10: StatKey.BlinkInvuln(2026-11-18 순간이동 숙련 Lv3), 9: StatKey 발동 패시브·CC 11(2026-11-15), 8: 짐 ManaPotions·RejuvPotions(2026-11-15 마나·회복 물약), 7: 무기 그릇 6 → 8(DamageByWeapon·짐 칸 길이 — 액티브 4 + 자동 4)

    /// <summary>
    /// <see cref="CurrentFormat"/> 의 모양 지문(v0.8.1, R41) — <see cref="ComputeShapeFingerprint"/> 가 이 값이어야 한다(시험). WP3·WP4 가 <c>RunStats</c> 조각에 멤버를 더하거나
    /// 짐 모양을 바꾸면 계산 값이 달라져 시험이 깨진다 → 고치는 사람이 <see cref="CurrentFormat"/> 을 올리고 이 값을 새 계산 값으로 바꾼다(옛 저장은 버려진다).
    /// </summary>
    public const string ShapeFingerprint = "24a8ab9d";   // 21: 방 입구 저장 (20 = "e8a37235"), 20: 마력 비축 (19 = "0eeee6a1"), 19: 성장 개편 (18 = "5804156c"), 18: 결과 화면 통계 (17 = "1e831000") 17: StatKey 바람 연계 (16 = "c029a110" — StatKey 바람 숙련) (15 = "8d988274" — StatKey 패시브 재편) (14 = "335b55df" — StatKey.CritDamage) (13 = "83a41f88" — StatKey.FrostSlow 없앰) (12 = "a3e05d16" — StatKey.ThornsDamage) (11 = "85527ddb" — RoomRecord.Collapsed 없앰) (10 = "1c8054b8" — StatKey.BlinkInvuln) (9 = "8b6b55c8" — StatKey 발동 패시브·CC) (8 = "935376f8" — 짐 마나·회복 물약 (7 은 모양 같음 — 무기 그릇 길이만) (6 = "c3e9aa44" — StatKey.MaxMana·ManaRegen(2026-11-15 마나) (5 = "b8df6b56" — RunStats.Shards·DeathDefiance(2026-11-15 영구 성장) (4 = "5bf3231e" — StatKey.BlinkDistance, 3 = "505f4283" — 보스 묶음 B 순간이동 키 셋·RunStats.Blinks, 2 = "4bf0bbef" — v0.9 WP1g)

    /// <summary>모양 지문에 드는 형(<see cref="RunSnapshot"/> 에서 닿는 형 전부).</summary>
    public static IReadOnlyList<Type> ShapeTypes { get; } =
        [typeof(RunSnapshot), typeof(RoomEntry), typeof(RoomCard), typeof(HeroCarry), typeof(CarriedSlot), typeof(CarriedStat), typeof(CarriedEffect),
         typeof(CarriedEquip), typeof(EquipItem), typeof(RolledAffix),
         typeof(RunStats), typeof(SpellTally), typeof(FairnessCounters), typeof(RoomRecord), typeof(RunDepth)];

    // 폐기된 라이트닝 월은 같은 4서클의 볼 라이트닝으로 잇는다. 이미 있으면 기존 칸을 유지한다.
    internal RunSnapshot UpgradeLightningWall()
    {
        if (Carry?.Weapons is not { } slots || !slots.Any(w => w.Id == "lightning_wall")) return this;
        var weapons = slots.ToArray();
        var hasBall = weapons.Any(w => w.Id == "ball_lightning");
        for (var i = 0; i < weapons.Length; i++)
        {
            if (weapons[i].Id != "lightning_wall") continue;
            weapons[i] = hasBall ? new CarriedSlot("", 0, false) : weapons[i] with { Id = "ball_lightning" };
            hasBall = true;
        }
        return this with { Carry = Carry with { Weapons = weapons } };
    }

    // 기존 능력치 번호는 유지했다. 구형 패시브 여섯 종은 중복 없이 대응하는 보조 능력으로 이관한다.
    internal RunSnapshot UpgradePassives(GameDefs defs)
    {
        if (Format is not (17 or 18) || Carry?.Passives is not { Count: > 0 } slots) return this;
        CarriedSlot Convert(CarriedSlot slot)
        {
            if (string.IsNullOrEmpty(slot.Id)) return slot;
            var id = slot.Id switch
            {
                "ember_burst" => "vitality",
                "shatter" => "precision",
                "chain_shock" => "concentration",
                "mana_shield" => "mana_saving",
                "field_runner" => "breathing",
                "guardian_rune" => "guard",
                _ => slot.Id,
            };
            return defs.Passives.TryGet(id, out var def) ? slot with { Id = id, Level = Math.Min(def.MaxLevel, slot.Level) } : slot;
        }
        return this with { Carry = Carry with { Passives = slots.Select(Convert).ToArray() } };
    }

    /// <summary>
    /// 모양 지문 계산: <see cref="ShapeTypes"/> 마다 공개 인스턴스 필드·속성의 (형 이름, 멤버 이름, 멤버 형)과,
    /// v0.8.2 검증 반영: 그 멤버 형에서 닿는 열거형(배열·제네릭 인자·nullable 안 포함 — <c>StatKey</c> 등)마다 값의 JSON 이름 목록(<see cref="JsonOptions"/> 로 쓴 문자열)을
    /// 서수로 정렬해 이은 문자열의 <c>StableHash</c>(16진 8자리). 열거형 값을 없애거나 이름을 바꿔도 지문이 바뀐다(옛 저장이 <c>FromJson</c> 에서 깨지기 전에 시험이 잡음).
    /// </summary>
    public static string ComputeShapeFingerprint()
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance;
        var lines = new List<string>();
        var enums = new HashSet<Type>();
        foreach (var t in ShapeTypes)
        {
            foreach (var f in t.GetFields(flags))
            {
                lines.Add($"{t.Name}.{f.Name}:{TypeName(f.FieldType)}");
                CollectEnums(f.FieldType, enums);
            }
            foreach (var p in t.GetProperties(flags))
                if (p.GetIndexParameters().Length == 0 && p.GetCustomAttributes(typeof(System.Text.Json.Serialization.JsonIgnoreAttribute), true).Length == 0)
                {
                    lines.Add($"{t.Name}.{p.Name}:{TypeName(p.PropertyType)}");
                    CollectEnums(p.PropertyType, enums);
                }
        }
        foreach (var e in enums)
        {
            var names = new List<string>();
            foreach (var v in Enum.GetValues(e)) names.Add(JsonSerializer.Serialize(v, e, JsonOptions));
            lines.Add($"enum {e.Name}:{string.Join(",", names)}");
        }
        lines.Sort(StringComparer.Ordinal);
        return StableHash.Of(string.Join("\n", lines)).ToString("x8", CultureInfo.InvariantCulture);

        static string TypeName(Type t) =>
            t.IsGenericType ? $"{t.Name}<{string.Join(",", t.GetGenericArguments().Select(TypeName))}>" : t.Name;

        static void CollectEnums(Type t, HashSet<Type> into)
        {
            if (t.IsEnum) into.Add(t);
            else if (t.IsArray) CollectEnums(t.GetElementType()!, into);
            else if (t.IsGenericType)
                foreach (var a in t.GetGenericArguments()) CollectEnums(a, into);
        }
    }

    /// <summary>
    /// 저장 파일 STJ 옵션: 공용 규칙(<see cref="DefJson"/> — snake_case·모르는 속성 오류·열거형 문자열) + <b>필드 포함</b>(<c>RunStats</c> 조각이 공개 필드를 더해도 왕복 — 3.6 "저장 멤버 규칙")
    /// + v0.9(WP1g — WP7 요청): 위치 record 의 기본값 없는 생성자 인자는 필수(<c>RespectRequiredConstructorParameters</c> — 빠지면 <see cref="JsonException"/>, 기본값으로 조용히 채우지 않음).
    /// </summary>
    public static JsonSerializerOptions JsonOptions { get; } = CreateJsonOptions();

    /// <summary>저장 파일 본문(한 줄 JSON).</summary>
    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    /// <summary>저장 파일 읽기. 깨진 JSON·<c>required</c> 가 빠진 JSON 은 <see cref="JsonException"/>(앱은 <c>run.json.bad</c> 로 옮김 — 8.3).</summary>
    public static RunSnapshot FromJson(string json) =>
        JsonSerializer.Deserialize<RunSnapshot>(json, JsonOptions) ?? throw new JsonException("계단 저장이 null 이다");

    /// <summary>
    /// 액트 <c>rooms</c> 표 해시(8.3 "깊이 모양" — 각 원소의 (<c>kind</c>, <c>number</c>, <c>from</c>, <c>to</c>)만, 맵·보상 가중을 바꿔도 같음). <c>StableHash</c> 16진 8자리.
    /// 저장 구현(WP7)의 <c>best_depth.rooms_hash</c> 도 이 함수를 쓴다.
    /// </summary>
    public static string RoomsHash(StageDef act)
    {
        ArgumentNullException.ThrowIfNull(act);
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder(act.Rooms.Count * 24);
        sb.Append("rooms/1|");
        foreach (var r in act.Rooms)
            sb.Append((int)r.Kind).Append(',').Append(r.Number.ToString(inv)).Append(',')
              .Append(r.From.Seconds.ToString("R", inv)).Append(',').Append(r.To?.Seconds.ToString("R", inv) ?? "-").Append(';');
        return StableHash.Of(sb.ToString()).ToString("x8", inv);
    }

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var o = DefJson.CreateOptions();
        o.IncludeFields = true;
        o.RespectRequiredConstructorParameters = true;
        o.MakeReadOnly(populateMissingResolver: true);
        return o;
    }
}

/// <summary>
/// 방 입구 저장(2026-12-28): 고른 문을 지나 방에 들어서는 순간의 값. 같은 방을 처음부터 다시 연다.
/// </summary>
/// <param name="Index">액트 <c>rooms</c> 의 자리(0 부터).</param>
/// <param name="RewardId">이 방의 보상(고른 문에 걸려 있던 것).</param>
/// <param name="Card">문 위에 보였던 카드.</param>
/// <param name="Risk">위험 문으로 들어왔다.</param>
/// <param name="Tag">문에 표시된 원소.</param>
/// <param name="MerchantRooms">이 방에 들어서기 전까지 이 액트에서 들른 상인 방 수.</param>
/// <param name="MerchantShown">이 액트에서 상인 문이 한 번이라도 보였다.</param>
public sealed record RoomEntry(int Index, string? RewardId = null, RoomCard? Card = null, bool Risk = false, Element? Tag = null,
                               int MerchantRooms = 0, bool MerchantShown = false);

/// <summary>문 위에 보였던 카드(<see cref="CardPreview"/>)의 종류와 주문·패시브 ID.</summary>
public sealed record RoomCard(CardKind Kind, string Id);

/// <summary>
/// 이어 하기 정의 불일치(v0.8 → v0.8.1, 3.6 "정의가 안 맞으면"): <c>Format</c> 다름, 시작·다음 액트·직업 없음, <c>rooms_hash</c>·액트 번호 다름, 짐의 정의 ID 없음,
/// <c>DamageByWeapon</c> 길이 ≠ 8, <c>IHeroCarry</c> 등록 여부와 <c>Carry</c> null 여부가 다름, <c>IHeroCarry.Validate</c> 가 이유를 돌려줌. 모두 <c>Restore</c> 전에 본다.
/// v0.9: 짐 장비의 기본 아이템·접사 ID, 만난 상인 ID 가 없음도 불일치.
/// 앱은 그 판을 <c>run.json.bad</c> 로 치우고 제사장에서 시작한다(8.3).
/// </summary>
public sealed class RunSnapshotMismatchException(string message) : Exception(message);
