namespace DiabloDefenceRemastered.Core.Sim.Contracts;

/// <summary>--weapons / --passives 한 칸(<c>id:lv</c>).</summary>
public readonly record struct LoadoutEntry(string Id, int Level);

/// <summary>
/// 시뮬레이션에 걸리는 개발 옵션 (설계서 9절 중 월드에 적용하는 것). WP7 DevOptions 가 파싱해 이것으로 넘기고,
/// 적용은 <see cref="IRunSetup"/> 을 등록한 묶음이 한다(WP3: 주인공 쪽, WP4: 시각·부하·AI 멈춤, 11.3).
/// </summary>
public sealed record RunOptions
{
    public static RunOptions Default { get; } = new();

    public bool God { get; init; }
    public int? Level { get; init; }
    public IReadOnlyList<LoadoutEntry> Weapons { get; init; } = [];
    public IReadOnlyList<LoadoutEntry> Passives { get; init; } = [];
    /// <summary>--affix(2026-11-18): 우두머리 접두사 고정 + 방 시작에 우두머리 무리 하나(<c>EnemyRunSetup</c>·<c>DirectorSpawns.ElitePack</c>).</summary>
    public IReadOnlyList<string> Affixes { get; init; } = [];
    /// <summary>--start-at(v0.7): 판의 <b>첫 방</b> 방 시계 시작(<c>RoomStart.StartClockTicks</c>, 3.6). 둘째 방부터는 쓰지 않는다. 방 없는 월드는 v0.6 대로 스테이지 시각.</summary>
    public ClockTime? StartAt { get; init; }
    public int? StressEnemies { get; init; }
    public int? StressProjectiles { get; init; }
    public bool FreezeAi { get; init; }
    /// <summary>불변식 계측(--check).</summary>
    public bool Check { get; init; }
    /// <summary>
    /// --boss-hp(v0.9.4, 6.20 ⑩ — 계약): 정의 rank 가 miniboss·boss 인 적이 생길 때 체력 = 최대 × 값((0, 1]). 첫 틱의 페이즈 처리가 문턱대로 넘긴다(탄막 확인용).
    /// </summary>
    public float? BossHp { get; init; }
    /// <summary>영구 해금 단계(2026-11-15 — 저장 <c>meta_ranks</c>, 해금 ID → 단계). 첫 방에 효과를 적용하고(<c>MetaProgress.ApplyStart</c>), 방마다 잠긴 스킬 거르기에 쓴다.</summary>
    public IReadOnlyDictionary<string, int> MetaRanks { get; init; } = new Dictionary<string, int>(StringComparer.Ordinal);
    /// <summary>넘은 해금 이정표(2026-12-04 — 저장 <c>milestones</c>, gdd 74.5). 보상 후보의 주문 서클·잠긴 주문·패시브 거르기에 쓴다(<c>MetaProgress.CircleOpen</c>·<c>Unlocked</c>).</summary>
    public IReadOnlyCollection<string> Milestones { get; init; } = [];
    /// <summary>
    /// 처음 하는 판(2026-11-22 사용자 결정 "첫 판 개념 순서" — gdd 49.2): 저장에 끝난 판 기록이 없고 개발 옵션 실행이 아님(<c>GameFlow.CreateRunStart</c>).
    /// 참이면 액트 1 앞쪽 방에서 상인 문(<c>first_run_merchant_first_room</c>)·방 등불(<c>lamps.first_run_from_room</c>)을 늦춘다 — 개념이 하나씩 나오게.
    /// </summary>
    public bool FirstRun { get; init; }
    /// <summary>
    /// --room 과 함께 준 --map(2026-11-23 — 3D 방 확인): 시작 방의 맵을 이 맵 ID(거울판이면 끝에 <c>@m</c>)로 바꾼다. 문 이름은 성당 맵들이 같은 넷이라 그대로 쓴다.
    /// </summary>
    public string? ForceMap { get; init; }
    /// <summary>--reward(2026-11-28 — 상인 방 연출 확인): 시작 방의 보상을 이 보상 ID 로. 둘째 방부터는 쓰지 않는다.</summary>
    public string? ForceReward { get; init; }
}

/// <summary>개발 옵션 적용. 월드를 만들고 첫 틱 전에 등록 순서대로 부른다.</summary>
public interface IRunSetup
{
    void Apply(World world, RunOptions options);
}

[Flags]
public enum CommandButtons : uint
{
    None = 0,
    Pause = 1 << 0,
    Confirm = 1 << 1,
    Cancel = 1 << 2,
    Choice1 = 1 << 3,
    Choice2 = 1 << 4,
    Choice3 = 1 << 5,
    Reroll = 1 << 6,
    Skip = 1 << 7,
    Minimap = 1 << 8,
    /// <summary>
    /// 문 단계에서 <see cref="PlayerCommand.ExitIndex"/> 번째 출구로 나간다(v0.7.1 — 자동 조작 <c>DOOR_SKIP</c> 만, 3.6·9절). 깃발이 없으면 "안 나감" 이라
    /// 기본값(<c>default</c>·<see cref="PlayerCommand.None"/>)이 조용히 0번 출구로 나가는 일이 없다.
    /// </summary>
    Exit = 1 << 9,
    /// <summary>
    /// 물약 하나를 마신다(v0.9.1 V9, 6.19 "물약 칸" — 사람 <c>Q</c>, 자동 조작은 체력 &lt; <c>bot_threshold</c>). 판 명령이라 재생·자동 조작·사람이 같은 길이다.
    /// 못 마시면(창·회복 중·물약 0·체력 가득) <c>CueKind.PotionDenied</c>. 한 번만 일어나야 하는 버튼이라 프레임의 첫 틱에만 넣는다(3.2).
    /// 상인 창(6.19)은 <see cref="Choice1"/>~<see cref="Choice4"/>·<see cref="Reroll"/>·<see cref="Skip"/> 을 쓴다.
    /// </summary>
    Drink = 1 << 10,
    /// <summary>
    /// 순간이동(v0.9.4 V21, 6.20 ⑫ — 사람 <c>Space</c>, 자동 조작 <c>ShouldBlink</c>). 방향 = 같은 명령의 <see cref="PlayerCommand.Move"/>(길이 &gt; 1e-3 이면 정규화) 아니면 <c>Hero.Facing</c>.
    /// 못 하면(칸 0·시전 중·그 방향 24px 미만) <c>CueKind.BlinkDenied</c>. 한 번짜리 버튼이라 프레임의 첫 틱에만 넣는다(3.2). 사람 입력·자동 조작·재생이 같은 길이다.
    /// </summary>
    Blink = 1 << 11,
    /// <summary>주문 칸 1~4(2026-11-15 — 키로 쓰는 무기 <c>active</c>, 무기 칸 순서의 N 번째. 사람 1~4, 자동 조작은 대상이 있고 쓸 수 있을 때). 한 번짜리 버튼.</summary>
    Spell1 = 1 << 12,
    Spell2 = 1 << 13,
    Spell3 = 1 << 14,
    Spell4 = 1 << 15,
    /// <summary>
    /// 대상 잠그기·다음(2026-11-15 사람 F — 2026-11-29 소프트 타깃 + 잠금: 잠금이 없으면 지금 소프트 대상을 잠그고, 잠겨 있으면 다음 대상). 한 번짜리 버튼.
    /// </summary>
    TargetNext = 1u << 16,
    /// <summary>마나 물약 마시기(2026-11-15 — 사람 S, 없으면 회복 물약). 한 번짜리 버튼.</summary>
    DrinkMana = 1u << 17,
    /// <summary>회복 물약 마시기(2026-11-15 — 사람 D, 체력·마나 둘 다). 한 번짜리 버튼.</summary>
    DrinkRejuv = 1u << 18,
    /// <summary>창에서 넷째 고르기(2026-11-28 — 섞은 상인 창의 넷째 카드). 한 번짜리 버튼.</summary>
    Choice4 = 1u << 19,
    /// <summary>대상 잠금 해제(2026-11-29 — 사람 F 길게, 나중 게임패드 R3 길게). 한 번짜리 버튼.</summary>
    TargetUnlock = 1u << 20,
}

/// <summary>
/// 틱 하나의 명령 (설계서 2.1 명령 패턴): 이동 벡터(길이 ≤ 1) + 버튼 비트. 시뮬레이션은 입력 장치를 모른다.
/// 한 번만 일어나야 하는 버튼은 프레임의 첫 틱에만 넣는다(3.2).
/// <paramref name="ExitIndex"/>(v0.7.1)는 <see cref="CommandButtons.Exit"/> 가 있을 때만 뜻이 있다 — 문 단계에서 <c>Room.Exits[ExitIndex]</c> 로 나감.
/// </summary>
/// <paramref name="Aim"/>(2026-11-29 소프트 타깃): 조준 방향(화면 방향, 길이 0 = 없음 — 바라보는 방향으로 고름). 나중 게임패드 오른쪽 스틱, 자동 조작은 가장 가까운 적 쪽.
public readonly record struct PlayerCommand(Vector2 Move, CommandButtons Buttons = CommandButtons.None, byte ExitIndex = 0, Vector2 Aim = default)
{
    public static PlayerCommand None => default;
}

/// <summary>명령 출처: 키보드·마우스(WP6) / 자동 조작 봇. 봇은 틱마다 월드를 보고 만든다.</summary>
public interface IInputSource
{
    PlayerCommand Next(World world);
}
