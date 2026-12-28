using System.Text.Json;
using System.Text.Json.Serialization;
using DiabloDefenceRemastered.Core.Sim.Items;
using DiabloDefenceRemastered.Core.Sim.Road;
using DiabloDefenceRemastered.Core.Sim.Run;

namespace DiabloDefenceRemastered.Core.Save;

/// <summary>
/// 저장 파일 <c>save.json</c> 의 모양 (설계서 8.3, WP7). 기록 = 시작 액트 × 직업, 누적 금화, 설정, 마지막 직업. 해금 없음(v0.7).
/// 2026-12-28 부터 슬롯마다 하나씩 있고(<see cref="SaveShelf"/>), 설정은 슬롯 밖의 <c>save.json</c> 것만 쓴다.
/// 읽기는 <see cref="SaveBook"/> 이 규칙대로(모르는 키 무시·깨진 기록 한 줄만 버림·높은 판은 읽기 전용·깨진 JSON 은 <c>.bad</c>) 한다.
/// 게임 쪽 계약 형(<c>GameSettings</c>·<c>RunRecord</c>)은 Core 가 모르므로 같은 모양의 Core 형을 두고 게임 <c>SaveStore</c> 가 옮긴다.
/// </summary>
public sealed record SaveData
{
    /// <summary>
    /// 지금 저장 모양의 판. 파일의 판이 이보다 높으면 읽기 전용. 2(2026-11-18): <see cref="ActClears"/> 더함 — 판 1 파일은 그대로 읽고(빈 표) 쓸 때 2 로 올린다.
    /// 3(2026-12-04): <see cref="Milestones"/> 더함 — 옛 판이 이 파일을 덮어써 이정표를 지우지 않게 올린다.
    /// </summary>
    public const int CurrentVersion = 7;   // 7: 슬롯의 멈춘 자리·플레이 시간, 4: 주문 선택 이정표와 새 영구 강화 ID, 5: 마력 강화 가격 차액 정산, 6: 죽은 판 기록

    public int Version { get; init; } = CurrentVersion;
    public int TotalGold { get; init; }
    /// <summary>쓰지 않은 영구 재화(2026-11-15 — 판이 끝나면 <c>RunStats.Shards</c> 를 더함).</summary>
    public int MetaShards { get; init; }
    /// <summary>영구 해금 단계(해금 ID → 단계, 2026-11-15). 쓸 때 서수 정렬.</summary>
    public IReadOnlyDictionary<string, int> MetaRanks { get; init; } = new Dictionary<string, int>(StringComparer.Ordinal);
    /// <summary>액트 ID → 그 액트 보스를 이긴 판 수(2026-11-18 첫 클리어 플래그·반복 클리어 파편 덩이 — <c>SaveBook.RecordRunEnd</c>). 쓸 때 서수 정렬.</summary>
    public IReadOnlyDictionary<string, int> ActClears { get; init; } = new Dictionary<string, int>(StringComparer.Ordinal);
    /// <summary>해금 이정표 ID → 넘은 판 수(2026-12-04 — <c>rules.meta.milestones</c>, <c>SaveBook.RecordRunEnd</c>). 쓸 때 서수 정렬.</summary>
    public IReadOnlyDictionary<string, int> Milestones { get; init; } = new Dictionary<string, int>(StringComparer.Ordinal);
    /// <summary>지금까지 죽은 판 수(2026-12-26). 포기한 판과 개발 옵션 실행은 세지 않는다.</summary>
    public int Deaths { get; init; }
    /// <summary>최근에 죽은 판 <see cref="FallenLimit"/>개, 오래된 것부터(2026-12-26, story.md 7절 — 심연에 놓일 주인공의 시체).</summary>
    public IReadOnlyList<FallenData> Fallen { get; init; } = [];
    /// <summary>숲의 튜토리얼을 마쳤나(2026-12-26). 끝난 판 기록이 있는 저장은 마친 것으로 읽는다.</summary>
    public bool TutorialDone { get; init; }
    public const int FallenLimit = 24;
    /// <summary>이야기에서 멈춘 자리(2026-12-28). null = 아직 자리를 남기지 않은 저장(<see cref="SaveBook.Place"/> 가 정한다).</summary>
    public PlaceData? Place { get; init; }
    /// <summary>마지막으로 한 때(UTC). 이어 하기가 가장 최근 슬롯을 고르는 데 쓴다.</summary>
    public DateTimeOffset? LastPlayed { get; init; }
    /// <summary>플레이한 시간(초). 일시정지와 메뉴는 세지 않는다.</summary>
    public int PlaySeconds { get; init; }
    public string? LastHero { get; init; }
    public SettingsData Settings { get; init; } = new();
    /// <summary><c>records.&lt;시작 액트&gt;.&lt;직업&gt;</c>. 키 순서는 쓸 때 서수 정렬(같은 내용 같은 바이트).</summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, RecordData>> Records { get; init; } =
        new Dictionary<string, IReadOnlyDictionary<string, RecordData>>(StringComparer.Ordinal);

    /// <summary>쓰기 옵션: snake_case, 들여쓰기(손으로 고치기 쉽게), null 은 생략.</summary>
    public static JsonSerializerOptions WriteOptions { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>읽기 옵션: 모르는 키 무시(옛 <c>unlocked</c> 등), 주석·끝 쉼표 허용.</summary>
    public static JsonSerializerOptions ReadOptions { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };
}

/// <summary>설정(8.3 — 게임 <c>GameSettings</c> 와 같은 모양). 음량 null = 저장에 없음 → <c>rules.audio.defaults</c>.</summary>
public sealed record SettingsData
{
    public bool Fullscreen { get; init; }
    public bool ScreenShake { get; init; } = true;
    public bool ShowMinimap { get; init; } = true;
    public bool ShowDamageNumbers { get; init; } = true;
    /// <summary>리마스터 그림(2026-11-23). 옛 저장에는 없음 = 켬.</summary>
    public bool RemasterSprites { get; init; } = true;
    /// <summary>주인공을 가린 벽 반투명(2026-11-27). 옛 저장에는 없음 = 끔(벽 불투명, 윤곽만).</summary>
    public bool SeeThroughWalls { get; init; }
    /// <summary>주변광 가림(2026-11-29). 옛 저장에는 없음 = 켬.</summary>
    public bool AmbientOcclusion { get; init; } = true;
    /// <summary>부드러운 그림자(2026-11-29). 옛 저장에는 없음 = 켬.</summary>
    public bool SoftShadows { get; init; } = true;
    /// <summary>그래픽 설정(2026-11-29 — 게임 <c>GameSettings</c> 와 같은 뜻). 옛 저장에는 없음 = 수직 동기화 켬·제한 없음·밝기 0·빛 번짐 보통·가장자리 흐림 켬.</summary>
    public bool Vsync { get; init; } = true;
    public int FrameLimit { get; init; }
    public int Brightness { get; init; }
    public int Bloom { get; init; } = 2;
    public bool TiltShift { get; init; } = true;
    /// <summary>계단 줄이기(FXAA, 2026-11-29). 옛 저장에는 없음 = 켬.</summary>
    public bool Fxaa { get; init; } = true;
    /// <summary>필름 그레인(2026-11-30). 옛 저장에는 없음 = 켬.</summary>
    public bool FilmGrain { get; init; } = true;
    /// <summary>해상도 <c>"1920x1080"</c>(2026-11-23). 없음 = 자동.</summary>
    public string? Resolution { get; init; }
    public float? MasterVolume { get; init; }
    public float? SfxVolume { get; init; }
    public float? MusicVolume { get; init; }
    /// <summary>대사 음량(2026-12-22). 옛 저장에는 없음 = 효과음 음량과 같게.</summary>
    public float? VoiceVolume { get; init; }
}

/// <summary>
/// 깊이 기록(8.3 "깊이 모양", v0.7.1): 액트 ID·번호·순번·방 종류·그 액트 <c>rooms</c> 표 해시(<see cref="Sim.Run.RunSnapshot.RoomsHash"/>).
/// 읽을 때 액트가 지금 사슬에 없거나 해시가 다르면 깊이만 비운다.
/// </summary>
public sealed record DepthData
{
    public required string Act { get; init; }
    public int ActNumber { get; init; }
    public int Room { get; init; }
    public string Kind { get; init; } = "";
    public string RoomsHash { get; init; } = "";
}

/// <summary>시작 액트 × 직업 하나의 최고 기록. <see cref="BestDepth"/> null = 비운 깊이(어떤 판보다도 얕음).</summary>
public sealed record RecordData
{
    public DepthData? BestDepth { get; init; }
    public bool Victory { get; init; }
    public float BestTime { get; init; }
    public int Level { get; init; }
    public int Kills { get; init; }
}

/// <summary>죽은 판 하나(2026-12-26). 이름은 바뀔 수 있으므로 ID 만 남긴다.</summary>
public sealed record FallenData
{
    /// <summary>몇 번째 죽음인가(1부터 — <c>SaveBook.RecordRunEnd</c> 가 매긴다).</summary>
    public int Nth { get; init; }
    /// <summary>죽을 때의 겉모습(<see cref="HeroLook"/> 키).</summary>
    public string Look { get; init; } = HeroLook.Start;
    /// <summary>주문 칸 순서대로. 빈 칸은 넣지 않는다.</summary>
    public IReadOnlyList<FallenSpell> Spells { get; init; } = [];
    /// <summary>죽인 적 ID. null = 적이 이미 사라졌거나 적이 아닌 것에 죽음.</summary>
    public string? Killer { get; init; }
    public string Act { get; init; } = "";
    public int Room { get; init; }
    public int Level { get; init; }

    /// <summary>주인공이 죽은 월드에서 한 줄을 만든다. 살아 있으면(승리·포기) null.</summary>
    public static FallenData? From(World world, string actId, int room, int level)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (!world.Hero.Dead) return null;
        var spells = new List<FallenSpell>();
        for (var i = 0; i < WeaponSlots.SlotCount; i++)
            if (world.Hero.Weapons[i] is { Def: { } def } slot) spells.Add(new FallenSpell(def.Id, slot.Level));
        return new FallenData
        {
            Look = HeroLook.Key(world.Hero.Equipment, world.Defs), Spells = spells, Killer = world.FatalEnemyId,
            Act = actId, Room = room, Level = level,
        };
    }
}

/// <summary>
/// 이야기에서 멈춘 자리(2026-12-28): 숲길이나 제사장 같은 길 스테이지와 거기서 있었던 일. 납골당 안에서 멈춘 판은 <c>run.json</c> 이 따로 있고, 그 판이 끝나면 여기로 돌아온다.
/// </summary>
public sealed record PlaceData
{
    /// <summary>길 스테이지 ID.</summary>
    public required string Stage { get; init; }
    /// <summary>숲길의 여는 컷신을 보았다.</summary>
    public bool Awake { get; init; }
    /// <summary>납골당에서 돌아와 관 곁에서 깨어났다.</summary>
    public bool Returned { get; init; }
    public int Leg { get; init; }
    public ulong Falls { get; init; }
    public bool Slowed { get; init; }
    /// <summary>쓰러뜨린 적과 깨어난 석상(구간, 자리). 순서대로 적는다.</summary>
    public IReadOnlyList<RoadMark> Fallen { get; init; } = [];
    public IReadOnlyList<RoadMark> Woken { get; init; } = [];

    public static PlaceData Of(string stage, RoadMemory road, bool awake) => new()
    {
        Stage = stage, Awake = awake, Returned = road.Returned, Leg = road.Leg, Falls = road.Falls, Slowed = road.Slowed,
        Fallen = Marks(road.Fallen), Woken = Marks(road.Woken),
    };

    public RoadMemory ToMemory()
    {
        var road = new RoadMemory { Returned = Returned, Leg = Math.Max(0, Leg), Falls = Falls, Slowed = Slowed };
        foreach (var m in Fallen) road.Fallen.Add((m.Leg, m.Folk));
        foreach (var m in Woken) road.Woken.Add((m.Leg, m.Folk));
        return road;
    }

    private static RoadMark[] Marks(IEnumerable<(int Leg, int Folk)> marks) => [.. marks.Order().Select(m => new RoadMark(m.Leg, m.Folk))];
}

/// <summary>길의 구간과 그 안의 자리.</summary>
public readonly record struct RoadMark(int Leg, int Folk);

/// <summary>죽은 판이 갖고 있던 주문 하나.</summary>
public sealed record FallenSpell(string Id, int Level);

/// <summary>판 끝 영구 재화 저장 결과(2026-11-18 — <c>SaveBook.RecordRunEnd</c>): 몇 번째 클리어(못 이겼으면 0)·클리어 파편 덩이·파일에 남았는가.</summary>
/// <remarks>2026-12-04: <paramref name="NewMilestones"/> = 이 판에서 처음 넘은 해금 이정표(결과 화면 "새로 열림"). 없으면 빈 목록.</remarks>
public readonly record struct RunEndSaved(int ClearNth, int ClearShards, bool Saved, IReadOnlyList<string>? NewMilestones = null, int BossShards = 0);

/// <summary>한 판 결과(게임 <c>RunResult</c> 와 같은 모양 — 8.3).</summary>
public sealed record RunResultData(string StartActId, string HeroClassId, bool Victory, RunDepth Reached, string ReachedActId, float RunTime, int Level, int Kills, int Gold);

/// <summary>최고 기록 보기(게임 <c>RunRecord</c> 와 같은 모양). <see cref="BestDepth"/> null = 비운 깊이.</summary>
public sealed record RecordView(RunDepth? BestDepth, bool Victory, float BestTime, int Level, int Kills);

/// <summary>기록 비교(8.3 v0.7.1): 키 = (깊이, 승리, −걸린 시간)의 사전순 — 시간은 둘 다 승리일 때만 본다. 비운 깊이는 어떤 판보다도 얕다.</summary>
public static class RecordCompare
{
    /// <summary><paramref name="candidate"/> 가 <paramref name="current"/> 보다 나은가(같으면 거짓 — 그대로 둠).</summary>
    public static bool IsBetter(RunDepth candidateDepth, bool candidateVictory, float candidateTime, RunDepth? currentDepth, bool currentVictory, float currentTime)
    {
        if (currentDepth is not { } cur) return true;
        var c = candidateDepth.CompareTo(cur);
        if (c != 0) return c > 0;
        if (candidateVictory != currentVictory) return candidateVictory;
        // 같은 깊이·같은 승패: 둘 다 승리면 짧은 시간, 둘 다 패배면 그대로(8.3 "그 밖은 그대로")
        return candidateVictory && candidateTime < currentTime;
    }
}
