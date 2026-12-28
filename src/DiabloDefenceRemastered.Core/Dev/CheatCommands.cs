using System.Globalization;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Core.Sim.Heroes;
using DiabloDefenceRemastered.Core.Sim.Progression;
using DiabloDefenceRemastered.Core.Sim.Run;
using DiabloDefenceRemastered.Core.Sim.Weapons;

namespace DiabloDefenceRemastered.Core.Dev;

/// <summary>콘솔 명령 결과: 보일 줄, 옮겨 갈 방 자리(0 부터 — 있으면 부르는 쪽이 방 넘김 화면 처리와 함께 <see cref="RunSession.Warp"/>).</summary>
public readonly record struct CheatResult(string Message, int? WarpTo = null, RewardDef? ShopReward = null);

/// <summary>
/// 치트 콘솔 명령(2026-11-15 사용자 요청 "임시로 패턴보고 싶은데 치트키로 넘어가게", "`로 열려하는건? 퀘이크처럼") — 임시. 판 안에서 ` 로 연다.
/// <list type="bullet">
/// <item><c>help</c> — 명령 목록</item>
/// <item><c>clear</c> — 지금 방 적을 모두 무너뜨리고 보상·포탈 단계로(<see cref="RoomFlow.CheatClear"/>)</item>
/// <item><c>next</c> — 다음 방으로 바로, <c>room N</c> — 이 액트의 N 번째 방으로(1 부터), <c>boss</c> — 이 액트 마지막(보스) 방으로</item>
/// <item><c>shop</c> — 같은 액트의 일반 방을 정리한 뒤 상인 앞으로</item>
/// <item><c>god</c> — 무적 켜고 끄기(다음 방에도 이어짐)</item>
/// <item><c>fog [on|off]</c> — 바닥 안개를 전환하거나 지정한 상태로 설정(콘솔 창에서 처리)</item>
    /// <item><c>fps [on|off]</c> — 초당 프레임 표시를 켜거나 끔(콘솔 창에서 처리)</item>
/// <item><c>rooms</c> — 이 액트 방 목록(번호·종류·맵)</item>
/// <item><c>sight</c> — 시야(주인공 빛) 반경 보기, <c>sight N</c>·<c>sight +N</c>·<c>sight -N</c> — 정하기·늘리기·줄이기(px, <see cref="SightMin"/>~<see cref="SightMax"/>),
/// <c>sight reset</c> — 정의 값으로(2026-11-28 사용자 "캐릭터 시야를 콘솔로 조절"). 조명 바꾸기 이벤트보다 우선하고 다음 방에도 이어짐</item>
/// <item>2026-11-28 사용자 "무기 레벨 올리는 명령", "디버깅을 위한 콘솔 명령어 — 몬스터 소환 같은 것도":
/// <c>weapon</c> — 가진 무기 목록, <c>weapon 대상 [N|+N|-N|max]</c> — 대상(<c>q</c>~<c>r</c>·<c>1</c>~<c>4</c>·무기 id·<c>all</c>)의 레벨(값이 없으면 +1, <c>weapon max</c> = 모두 만렙).
/// <c>spawn 적id [수] [elite|unique]</c> — 주인공 둘레에 적 소환(상한 검사 없음), <c>kill</c> — 살아 있는 적 모두 무너뜨림(방 단계는 그대로),
/// <c>heal</c> — 체력·마나 가득, <c>gold [N]</c> — 금화, <c>lvup [N]</c> — 레벨 N 번 오름(레벨업 창은 콘솔을 닫으면)</item>
/// <item>2026-11-29 사용자 "소울 샤드·포션도 소환하는 콘솔 키": <c>drop 획득물id [수]</c> — 주인공 둘레 고리에 획득물을 놓는다(물약·금화·보석·보상 물체).
/// 보상 물체(<c>obj_*</c>)는 보상 없이 놓여 보기용이다(주워도 효과 없음).</item>
/// <item>2026-11-29 사용자 "스펠 콘솔로 배우게, 패시브도": <c>learn id [레벨] [버릴 칸]</c> — 주문(무기)·패시브를 새로 배운다(레벨업 카드 고르기와 같은 <see cref="Build.Apply"/>).
/// 레벨이 없으면 1. 줄이 꽉 찼으면 버릴 칸(주문은 <c>q</c>~<c>r</c>·무기 id, 패시브는 패시브 id)을 버리고, 주지 않으면 게임 기본(그 줄에서 레벨이 가장 낮은 칸).
/// id 는 정확히, 아니면 앞부분이 하나만 맞을 때. 이미 가진 것·진화형은 거절(주문 레벨은 <c>weapon</c>).</item>
/// <item>2026-12-02 사용자 "콘솔에 타운 포탈 열고 닫게": <c>portal [open|close] [red]</c> — 주인공 뒤에 시험 포탈을 열고 닫는다(표시 전용 — 콘솔 창이 그림 쪽에 넘김)</item>
/// <item>2026-12-03 사용자 "디버깅이 쉽게": <c>kill fire|ice|hit [N]</c> — 가까운 적 N 마리(없으면 모두)를 타 죽음·얼어 깨짐·보통 죽음으로(피해로 죽은 것과 같은 길 — 시체·재·조각·경험치),
/// <c>burn [초]</c>·<c>freeze [초]</c> — 살아 있는 적 모두에 피해 없는 탐·얼음(기본 3초), <c>hold</c> — 자동 조작 주인공이 제자리에 서서 싸움(켜고 끄기, 다음 방에도 이어짐),
/// <c>spawn … at X Y</c> — 주인공 둘레 대신 하위 칸 (X, Y) 둘레에 소환. <c>mana</c> — 마나 무한(켜고 끄기, 다음 방에도 이어짐). 그림 쪽 <c>view</c>(디버그 화면)는 콘솔 창이 처리</item>
/// <item>2026-12-03 디버깅 도구: <c>pause</c> — 판 멈춤 켜고 끄기, <c>step [N]</c> — 멈춘 채 앱 틱 N 개(기본 1, 최대 <see cref="MaxSteps"/>)만 돌림, <c>slow X|off</c> — 판을 X 배 빠르기로(보스 처치 슬로모션 길).
/// 그림 쪽 <c>reload room</c>(방 메시·질감·횃불 자리 다시 읽기)은 콘솔 창이 처리</item>
/// <item>2026-11-29(기둥·석관 그림자 확인용): <c>tp X Y</c> — 주인공을 하위 칸(X, Y — 0 부터, 메가타일 하나 = 2칸) 바닥 가운데로 옮긴다. 걷기 막힘 칸이면 거절.
/// 2026-12-04(촛불 주술진 확인용): <c>tp lamp [N]</c> — N 번째(1 부터, 기본 1) 방 등불 가운데로. 방 첫 틱 전이면(<c>--cheat</c>) 등불을 먼저 놓는다(같은 자리 — 난수 없음)</item>
/// </list>
/// </summary>
public static class CheatCommands
{
    public static CheatResult Run(RunSession session, string line)
    {
        var parts = line.Trim().ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return new CheatResult("");
        var world = session.World;
        var rooms = session.Run.Act.Rooms;
        var here = session.Run.RoomIndex;
        switch (parts[0])
        {
            case "help":
                return new CheatResult("clear · next · room N · boss · shop · rooms · god · sight [N|+N|-N|reset] · weapon [대상 N|+N|max] · learn 주문·패시브 [레벨] [버릴 칸] · spawn 적 [수] [elite|unique] [at X Y] · drop 획득물 [수] · tp X Y|lamp [N] · kill [fire|ice|hit] [N] · burn [초] · freeze [초] · hold · mana · pause · step [N] · slow [X|off] · fog [on|off] · fps [on|off] · view [ao|light|normal|ground|height|marks|off] · reload room · heal · gold N · lvup N · shards N · portal [open|close] [red]");
            case "sight":
                return Sight(session, parts.Length > 1 ? parts[1] : null);
            case "clear":
                return new CheatResult(RoomFlow.CheatClear(world) ? "방 클리어" : "지금은 클리어할 수 없다(이미 보상·포탈 단계이거나 판 끝)");
            case "next":
                return here + 1 < rooms.Count ? Warp(here + 1, rooms.Count) : new CheatResult("마지막 방이다 — clear 로 끝내기");
            case "boss":
                return Warp(rooms.Count - 1, rooms.Count);
            case "shop":
                if (session.Concluded || session.Suspended || world.Outcome != RunOutcome.Running)
                    return new CheatResult("판이 끝나서 상인 방으로 갈 수 없다");
                if (world.Progression is { PendingRewards: > 0 } or { PendingLevelUps: > 0 } or { PendingChests: > 0 })
                    return new CheatResult("대기 중인 보상을 먼저 고르세요.");
                var shop = world.Defs.Rewards.All.FirstOrDefault(r => r.Kind == RewardKind.Merchant && r.Merchant is not null);
                if (shop is null) return new CheatResult("상인 보상이 없다");
                // 마지막 방 클리어는 승리, 정예 클리어는 칸 보상이다. 둘 다 건너뛴다.
                var normal = rooms.Take(rooms.Count - 1).Where(r => r.Kind == RoomKind.Normal);
                var target = normal.FirstOrDefault(r => r.Index > here) ?? normal.LastOrDefault();
                return target is null ? new CheatResult("이 액트에 상인을 만날 일반 방이 없다")
                    : new CheatResult($"상인 방 {target.Number}/{rooms.Count} — 전투 완료", target.Index, shop);
            case "room":
                if (parts.Length < 2 || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var n) || n < 1 || n > rooms.Count)
                    return new CheatResult($"room 1~{rooms.Count}");
                return Warp(n - 1, rooms.Count);
            case "rooms":
                return new CheatResult(string.Join("  ", rooms.Select((r, i) => $"{i + 1}:{r.Kind.ToString().ToLowerInvariant()}{(i == here ? "*" : "")}")));
            case "god":
                session.CheatGod = !session.CheatGod;
                world.Options = world.Options with { God = session.CheatGod };
                return new CheatResult(session.CheatGod ? "무적 켬" : "무적 끔");
            case "weapon":
                return Weapon(world, parts.Length > 1 ? parts[1] : null, parts.Length > 2 ? parts[2] : null);
            case "learn":
                return Learn(world, parts[1..]);
            case "spawn":
                return Spawn(world, parts[1..]);
            case "drop":
                return Drop(world, parts[1..]);
            case "tp":
                return Teleport(world, parts[1..]);
            case "kill":
            {
                if (parts.Length > 1) return Kill(world, parts[1..]);
                var alive = 0;
                foreach (var e in world.Enemies.Items) if (e.IsAlive) alive++;
                world.CollapseEnemies();
                return new CheatResult($"적 {alive} 마리 무너뜨림");
            }
            case "burn":
            case "freeze":
                return Status(world, parts[0] == "burn", parts.Length > 1 ? parts[1] : null);
            case "mana":
                session.CheatMana = !session.CheatMana;
                return new CheatResult(session.CheatMana ? "마나 무한 켬" : "마나 무한 끔");
            case "hold":
                session.CheatHold = !session.CheatHold;
                return new CheatResult(session.CheatHold ? "자동 조작 제자리 켬" : "자동 조작 제자리 끔");
            case "pause":
                session.CheatPaused = !session.CheatPaused;
                session.CheatSteps = 0;
                return new CheatResult(session.CheatPaused ? "멈춤 — step [N] 으로 한 틱씩, pause 로 풀기" : "멈춤 풂");
            case "step":
            {
                var ticks = Count(parts, 1, 1, MaxSteps);
                session.CheatPaused = true;
                session.CheatSteps = Math.Min(MaxSteps, session.CheatSteps + ticks);
                return new CheatResult($"{ticks} 틱 진행 후 멈춤");
            }
            case "slow":
                return Slow(session, parts.Length > 1 ? parts[1] : null);
            case "heal":
                world.Hero.ManaReady = false;   // 다음 계산에서 마나 가득(방 시작과 같은 길)
                HeroStats.Recompute(world);
                world.Hero.Hp = world.Hero.MaxHp;
                return new CheatResult(string.Create(CultureInfo.InvariantCulture, $"체력 {world.Hero.Hp:0} · 마나 {world.Hero.Mana:0}"));
            case "gold":
            {
                var gold = Count(parts, 1000, 1, 1_000_000);
                Wallet.Earn(world, gold);
                return new CheatResult($"금화 +{gold} (지갑 {world.Hero.Gold})");
            }
            case "lvup":
            {
                if (world.Progression is not ProgressionService p) return new CheatResult("레벨이 없는 판이다");
                var levels = Count(parts, 1, 1, 50);
                for (var i = 0; i < levels; i++) p.AddXp(Math.Max(1, p.XpToNext - p.Xp));
                return new CheatResult($"레벨 {p.Level} (레벨업 대기 {p.PendingLevelUps} — 콘솔을 닫으면 창)");
            }
            default:
                return new CheatResult($"모르는 명령 '{parts[0]}' — help");
        }
    }

    /// <summary>
    /// <c>kill fire|ice|hit [N]</c>: 주인공에 가까운 살아 있는 적부터 N 마리(없으면 모두)를 피해로 죽은 것처럼 — 죽을 때 몸 상태(<see cref="Contracts.DeathMark"/>)는
    /// fire = 탐(재로 부서짐·그을린 시체), ice = 얼음(깨져 흩어짐), hit = 둘 다 지움(보통 시체). 죽음 처리(시체·경험치·보스 처치)는 다음 틱 DeathHooks 가 한다.
    /// </summary>
    private static CheatResult Kill(World world, string[] args)
    {
        const string usage = "kill [fire|ice|hit] [N] — 인자 없으면 모두 무너뜨림";
        var how = args[0];
        if (how is not ("fire" or "ice" or "hit")) return new CheatResult(usage);
        var n = args.Length > 1 ? Count(args, int.MaxValue, 1, int.MaxValue) : int.MaxValue;
        var hero = world.Hero.Pos;
        var alive = new List<Enemy>();
        foreach (var e in world.Enemies.Items) if (e.IsAlive) alive.Add(e);
        var targets = alive.OrderBy(e => System.Numerics.Vector2.DistanceSquared(e.Pos, hero)).Take(n).ToList();
        foreach (var e in targets)
        {
            e.BurnTime = how == "fire" ? MathF.Max(e.BurnTime, 1f) : 0f;
            e.FrozenTime = how == "ice" ? MathF.Max(e.FrozenTime, 1f) : 0f;
            e.ShatterKill = false;
            e.Hp = 0f;
            if (ZombieMaul.TryTopple(world, e)) continue;   // 좀비는 두 번 쓰러져야 죽는다
            e.Dead = true;
            e.KillCause = KillCause.Damage;
            e.KilledBy = EntityId.None;
        }
        var name = how switch { "fire" => "타 죽음", "ice" => "얼어 깨짐", _ => "보통 죽음" };
        return new CheatResult($"적 {targets.Count} 마리 {name}");
    }

    /// <summary><c>burn [초]</c>·<c>freeze [초]</c>: 살아 있는 적 모두에 피해 없는 탐(주황 일렁임·잔불)·얼음(멈춤·하늘색) — 죽기 전 모습 확인용.</summary>
    private static CheatResult Status(World world, bool burn, string? arg)
    {
        var secs = arg is not null && float.TryParse(arg, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v > 0f ? MathF.Min(v, 60f) : 3f;
        var count = 0;
        foreach (var e in world.Enemies.Items)
        {
            if (!e.IsAlive) continue;
            if (burn)
            {
                e.BurnTime = secs;
                e.BurnDps = 0f;
            }
            else e.FrozenTime = secs;
            count++;
        }
        return new CheatResult(string.Create(CultureInfo.InvariantCulture, $"적 {count} 마리 {(burn ? "탐" : "얼음")} {secs:0.#}초"));
    }

    /// <summary>주인공을 하위 칸 (X, Y) 바닥 가운데로(클래스 설명 <c>tp</c>).</summary>
    private static CheatResult Teleport(World world, string[] args)
    {
        if (world.Arena is not { } grid) return new CheatResult("맵이 없는 판이다");
        if (args.Length > 0 && args[0] == "lamp") return TeleportLamp(world, args[1..]);
        if (args.Length < 2 || !int.TryParse(args[0], NumberStyles.None, CultureInfo.InvariantCulture, out var tx)
            || !int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out var ty))
            return new CheatResult($"tp X Y (0~{grid.Size - 1})");
        if (!grid.IsWalkable(tx, ty)) return new CheatResult($"({tx}, {ty}) 는 걸을 수 없는 칸이다");
        world.Hero.Pos = world.Hero.PrevPos = grid.Iso.CellCenter(tx, ty);
        return new CheatResult($"주인공 → ({tx}, {ty})");
    }

    /// <summary>주인공을 N 번째 방 등불 가운데로(클래스 설명 <c>tp lamp</c>). 방 첫 틱 전이면 <see cref="Lantern.Tick"/> 의 놓기 단계만 먼저(그 틱엔 놓기만 한다).</summary>
    private static CheatResult TeleportLamp(World world, string[] args)
    {
        if (!world.LampsPlaced) Lantern.Tick(world);
        if (world.Lamps.Count == 0) return new CheatResult("이 방에는 등불이 없다");
        var n = args.Length > 0 && int.TryParse(args[0], NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : 1;
        if (n < 1 || n > world.Lamps.Count) return new CheatResult($"tp lamp N (1~{world.Lamps.Count})");
        world.Hero.Pos = world.Hero.PrevPos = world.Lamps[n - 1].Pos;
        return new CheatResult($"주인공 → 등불 {n}/{world.Lamps.Count}");
    }

    /// <summary>명령 이름(Tab 자동 완성 — 2026-11-28). <c>shards</c>·<c>portal</c> 은 콘솔 창이 직접 처리하지만 완성 목록에는 넣는다.</summary>
    public static readonly string[] Names = ["boss", "burn", "clear", "drop", "fog", "fps", "freeze", "gold", "god", "heal", "help", "hold", "kill", "learn", "lvup", "mana", "next", "pause", "portal", "reload", "room", "rooms", "shards", "shop", "sight", "slow", "spawn", "step", "tp", "view", "weapon"];
    /// <summary>뒤에 값을 받는 명령(완성하면 띄어쓰기까지 붙임).</summary>
    private static readonly string[] TakesArg = ["burn", "drop", "fog", "fps", "freeze", "gold", "kill", "learn", "lvup", "portal", "reload", "room", "shards", "sight", "slow", "spawn", "step", "tp", "view", "weapon"];

    /// <summary>명령별 둘째 낱말 후보 — <c>weapon</c> 은 가진 무기 id, <c>spawn</c> 은 적 id(세션이 있을 때).</summary>
    private static string[] Args(string cmd, RunSession? session) => cmd switch
    {
        "sight" => ["reset"],
        "fog" or "fps" => ["off", "on"],
        "portal" => ["close", "open", "red"],
        "kill" => ["fire", "hit", "ice"],
        "slow" => ["off"],
        "tp" => ["lamp"],
        "reload" => ["room"],
        "view" => ["ao", "ground", "height", "light", "marks", "normal", "off"],
        "weapon" => session is null ? ["all", "max"]
            : ["all", "max", .. OwnedWeapons(session.World.Hero).Select(i => session.World.Hero.Weapons[i].Def!.Id).Order(StringComparer.Ordinal)],
        "spawn" => session is null ? [] : [.. session.World.Defs.Enemies.All.Select(e => e.Id).Order(StringComparer.Ordinal)],
        "learn" => session is null ? [] : LearnIds(session.World).Where(id => !Owned(session.World.Hero, id)).ToArray(),
        "drop" => session is null ? [] : [.. session.World.Defs.Pickups.All.Select(p => p.Id).Order(StringComparer.Ordinal)],
        _ => [],
    };

    /// <summary>
    /// Tab 자동 완성: 첫 낱말이면 명령 이름, 명령 뒤면 둘째 낱말(<see cref="Args"/>). 후보가 하나면 끝까지(값을 받는 명령은 띄어쓰기까지),
    /// 여럿이면 공통 앞부분까지 늘리고 <paramref name="candidates"/> 에 후보를 돌려준다(부르는 쪽이 보여 줌). 줄은 소문자로 본다.
    /// </summary>
    public static string Complete(string line, out IReadOnlyList<string> candidates, RunSession? session = null)
    {
        candidates = [];
        var text = line.TrimStart().ToLowerInvariant();
        var space = text.IndexOf(' ');
        string head, word;
        string[] pool;
        if (space < 0)
        {
            head = "";
            word = text;
            pool = Names;
        }
        else
        {
            var cmd = text[..space];
            var rest = text[(space + 1)..].TrimStart();
            var args = Args(cmd, session);
            if (args.Length == 0 || rest.Contains(' ')) return line;
            head = cmd + " ";
            word = rest;
            pool = args;
        }
        var match = pool.Where(n => n.StartsWith(word, StringComparison.Ordinal)).ToArray();
        if (match.Length == 0) return line;
        if (match.Length == 1)
            return head + match[0] + (space < 0 && TakesArg.Contains(match[0]) ? " " : "");
        candidates = match;
        var common = match[0];
        foreach (var m in match)
        {
            var k = 0;
            while (k < common.Length && k < m.Length && common[k] == m[k]) k++;
            common = common[..k];
        }
        return head + (common.Length > word.Length ? common : word);
    }

    /// <summary>시야 반경 범위(px) — 0 이면 시야가 꺼지고(안개 없음) 너무 크면 안개 계산 범위를 넘는다.</summary>
    public const float SightMin = 60f, SightMax = 2000f;

    private static CheatResult Sight(RunSession session, string? arg)
    {
        var lighting = session.World.Lighting;
        var basis = lighting.HeroLightRadiusBase;
        string Now() => string.Create(CultureInfo.InvariantCulture, $"시야 {lighting.HeroLightRadius:0} (기본 {basis:0}{(session.CheatSight is null ? "" : " — 콘솔 값")})");
        if (arg is null) return new CheatResult(Now());
        if (arg == "reset")
        {
            session.CheatSight = null;
            lighting.HeroLightRadiusOverride = null;
            return new CheatResult(Now());
        }
        var relative = arg[0] is '+' or '-';
        if (!float.TryParse(arg, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v))
            return new CheatResult("sight N · sight +N · sight -N · sight reset");
        var next = Math.Clamp(relative ? lighting.HeroLightRadius + v : v, SightMin, SightMax);
        session.CheatSight = next;
        lighting.HeroLightRadiusOverride = next;
        return new CheatResult(Now());
    }

    /// <summary>둘째 낱말 정수(없으면 <paramref name="fallback"/>, 범위로 자름).</summary>
    /// <summary><c>step N</c> 상한(앱 틱 — 10초).</summary>
    public const int MaxSteps = 600;
    /// <summary><c>slow X</c> 배율 범위.</summary>
    public const float SlowMin = 0.05f, SlowMax = 1f;

    /// <summary><c>slow</c> — 지금 배율, <c>slow X</c> — 판을 X 배 빠르기로(<see cref="SlowMin"/>~1), <c>slow off</c>·<c>slow 1</c> — 풀기.</summary>
    private static CheatResult Slow(RunSession session, string? arg)
    {
        if (arg is null) return new CheatResult(session.CheatSlow is { } s ? string.Create(CultureInfo.InvariantCulture, $"느리게 ×{s:0.##} — slow X|off") : "느리게 꺼짐 — slow X|off");
        if (arg == "off" || (float.TryParse(arg, NumberStyles.Float, CultureInfo.InvariantCulture, out var one) && one >= SlowMax))
        {
            session.CheatSlow = null;
            return new CheatResult("느리게 끔");
        }
        if (!float.TryParse(arg, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) || !(v > 0f))
            return new CheatResult($"모르는 값 '{arg}' — slow 0.25 · slow off");
        session.CheatSlow = Math.Clamp(v, SlowMin, SlowMax);
        return new CheatResult(string.Create(CultureInfo.InvariantCulture, $"느리게 ×{session.CheatSlow:0.##}"));
    }

    private static int Count(string[] parts, int fallback, int min, int max) =>
        parts.Length > 1 && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? Math.Clamp(v, min, max) : fallback;

    /// <summary>무기가 든 칸(그릇 순서 — 키 Q·W·E·R 순서와 같다).</summary>
    private static List<int> OwnedWeapons(Hero hero)
    {
        var list = new List<int>();
        for (var i = 0; i < WeaponSlots.SlotCount; i++) if (!hero.Weapons[i].IsEmpty) list.Add(i);
        return list;
    }

    private static string WeaponList(Hero hero, List<int> slots)
    {
        if (slots.Count == 0) return "무기 없음";
        return string.Join(" · ", slots.Select(i =>
        {
            var s = hero.Weapons[i];
            var key = WeaponsSystem.SpellIndex(hero, i);
            var k = key >= 0 ? "QWER"[key].ToString() : "-";
            return $"{k} {s.Def!.Id} {(s.Evolved ? "진화" : $"{s.Level}/{s.Def.MaxLevel}")}";
        }));
    }

    /// <summary>weapon: 대상 칸들의 레벨을 바꾼다(<see cref="Build.AddWeaponLevels"/> — 진화한 무기는 그대로).</summary>
    private static CheatResult Weapon(World world, string? target, string? amount)
    {
        var hero = world.Hero;
        var slots = OwnedWeapons(hero);
        if (target is null) return new CheatResult(WeaponList(hero, slots));
        if (target == "max") (target, amount) = ("all", "max");
        amount ??= "+1";
        List<int> picked;
        if (target == "all") picked = slots;
        else
        {
            var key = target.Length == 1 ? "qwer".IndexOf(target[0]) : -1;
            if (key < 0 && int.TryParse(target, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is >= 1 and <= 4) key = n - 1;
            var slot = key >= 0
                ? slots.FirstOrDefault(i => WeaponsSystem.SpellIndex(hero, i) == key, -1)
                : slots.FirstOrDefault(i => hero.Weapons[i].Def!.Id == target, -1);
            if (slot < 0) return new CheatResult($"무기 '{target}' 없음 — {WeaponList(hero, slots)}");
            picked = [slot];
        }
        var relative = amount[0] is '+' or '-';
        if (amount != "max" && !int.TryParse(amount, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _))
            return new CheatResult("weapon 대상 [N|+N|-N|max] — 대상 = q~r · 1~4 · 무기 id · all");
        foreach (var i in picked)
        {
            var s = hero.Weapons[i];
            var v = amount == "max" ? 0 : int.Parse(amount, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
            var delta = amount == "max" ? s.Def!.MaxLevel - s.Level : relative ? v : v - s.Level;
            if (delta != 0) Build.AddWeaponLevels(world, i, delta);
        }
        world.Combat.StatsDirty = true;
        HeroStats.Recompute(world);
        return new CheatResult(WeaponList(hero, picked));
    }

    /// <summary>배울 수 있는 id(진화형이 아닌 주문 + 패시브, 이름순 — 주문이 앞).</summary>
    private static IEnumerable<string> LearnIds(World world) =>
        world.Defs.Weapons.All.Where(w => w.BaseWeapon is null).Select(w => w.Id).Order(StringComparer.Ordinal)
            .Concat(world.Defs.Passives.All.Select(p => p.Id).Order(StringComparer.Ordinal));

    private static bool Owned(Hero hero, string id) => Build.WeaponSlotOf(hero, id) >= 0 || Build.PassiveSlotOf(hero, id) >= 0;

    /// <summary>learn: 주문·패시브 새로 배우기(클래스 설명).</summary>
    private static CheatResult Learn(World world, string[] args)
    {
        const string usage = "learn 주문·패시브id [레벨] [버릴 칸: q~r·무기 id·패시브 id] — Tab 으로 id 완성";
        if (args.Length == 0) return new CheatResult(usage);
        var hero = world.Hero;
        var id = args[0];
        if (!world.Defs.Weapons.TryGet(id, out _) && !world.Defs.Passives.TryGet(id, out _))
        {
            var match = LearnIds(world).Where(x => x.StartsWith(id, StringComparison.Ordinal)).ToArray();
            if (match.Length != 1)
                return new CheatResult(match.Length == 0 ? $"모르는 주문·패시브 '{id}' — {usage}" : $"여럿: {string.Join("  ", match.Take(10))}{(match.Length > 10 ? " …" : "")}");
            id = match[0];
        }
        var level = 1;
        string? dropArg = null;
        foreach (var a in args[1..])
        {
            if (int.TryParse(a, NumberStyles.None, CultureInfo.InvariantCulture, out var v)) level = Math.Max(1, v);
            else if (dropArg is null) dropArg = a;
            else return new CheatResult(usage);
        }
        if (Build.WeaponSlotOf(hero, id) >= 0) return new CheatResult($"이미 가진 '{id}' — 레벨은 weapon");
        if (Build.PassiveSlotOf(hero, id) >= 0) return new CheatResult($"이미 가진 패시브 '{id}'");
        var isWeapon = world.Defs.Weapons.TryGet(id, out var weapon);
        if (isWeapon && weapon!.BaseWeapon is not null) return new CheatResult($"'{id}' 는 진화형이라 배울 수 없다");
        var card = new LevelUpCard(isWeapon ? CardKind.NewWeapon : CardKind.NewPassive, id, id, null, 0, 1, []);

        // 줄이 꽉 찼으면 버릴 칸: 준 것(그 줄 칸이어야), 없으면 게임 기본
        ReplaceTarget? drop = null;
        if (Build.NeedsReplace(world, card))
        {
            var targets = Build.ReplaceTargets(world, card);
            if (dropArg is not null)
            {
                var key = dropArg.Length == 1 ? "qwer".IndexOf(dropArg[0]) : -1;
                drop = targets.Cast<ReplaceTarget?>().FirstOrDefault(t => t is { } r && (r.Passive
                    ? hero.Passives[r.Slot].Def?.Id == dropArg
                    : key >= 0 ? WeaponsSystem.SpellIndex(hero, r.Slot) == key : hero.Weapons[r.Slot].Def?.Id == dropArg));
                if (drop is null) return new CheatResult($"버릴 칸 '{dropArg}' 이 {(isWeapon ? "주문" : "패시브")} 줄에 없다");
            }
            drop ??= Build.DefaultReplace(world, card);
            if (drop is null) return new CheatResult($"{(isWeapon ? "주문" : "패시브")} 칸이 열려 있지 않다");
        }
        var dropped = drop is { } d ? (d.Passive ? hero.Passives[d.Slot].Def?.Id : hero.Weapons[d.Slot].Def?.Id) : null;
        Build.Apply(world, card, replace: drop);

        string got;
        if (isWeapon)
        {
            var slot = Build.WeaponSlotOf(hero, id);
            if (slot < 0) return new CheatResult($"'{id}' 를 배우지 못했다");
            if (level > 1) Build.AddWeaponLevels(world, slot, level - 1);
            got = WeaponList(hero, [slot]);
        }
        else
        {
            var slot = Build.PassiveSlotOf(hero, id);
            if (slot < 0) return new CheatResult($"'{id}' 를 배우지 못했다");
            ref var p = ref hero.Passives[slot];
            p.Level = Math.Clamp(level, 1, Math.Max(1, p.Def!.MaxLevel));
            got = $"패시브 {id} {p.Level}/{p.Def.MaxLevel}";
        }
        world.Combat.StatsDirty = true;
        HeroStats.Recompute(world);
        return new CheatResult(dropped is null ? $"배움: {got}" : $"배움: {got} (버림 {dropped})");
    }

    /// <summary>소환 한 번 최대 마리 수.</summary>
    public const int SpawnMax = 50;
    /// <summary>주인공에서 소환 자리까지 처음 반경(px) — 못 서면 줄여 본다.</summary>
    private const float SpawnRadius = 150f;
    /// <summary><c>spawn … at X Y</c> 로 여럿을 놓을 때 그 칸에서 고리 반경(px — 못 서면 30 까지 줄임).</summary>
    private const float SpawnAtRing = 50f;

    /// <summary>spawn: 주인공 둘레 고른 간격(출처 <see cref="SpawnSource.Stress"/> — 상한 검사 없음). id 는 정확히, 아니면 앞부분이 하나만 맞을 때.</summary>
    /// <summary>
    /// <c>drop 획득물id [수]</c>(2026-11-29): 주인공 둘레 <see cref="DropRadius"/> 고리에 고르게 놓는다(걸을 수 없는 자리는 안쪽으로 당김). id 는 앞부분만 맞아도 하나면 됨.
    /// </summary>
    private static CheatResult Drop(World world, string[] args)
    {
        const string usage = "drop 획득물id [수] — Tab 으로 id 완성";
        if (args.Length == 0) return new CheatResult(usage);
        var pickups = world.Defs.Pickups;
        if (!pickups.TryGet(args[0], out var def))
        {
            var match = pickups.All.Where(p => p.Id.StartsWith(args[0], StringComparison.Ordinal)).Select(p => p.Id).ToArray();
            if (match.Length != 1)
                return new CheatResult(match.Length == 0 ? $"모르는 획득물 '{args[0]}' — {usage}" : $"여럿: {string.Join("  ", match.Take(10))}{(match.Length > 10 ? " …" : "")}");
            def = pickups.Get(match[0]);
        }
        var count = 1;
        if (args.Length > 1 && !int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out count)) return new CheatResult(usage);
        count = Math.Clamp(count, 1, SpawnMax);
        var hero = world.Hero.Pos;
        var start = world.Rng.Spawn.Angle();
        var placed = 0;
        for (var k = 0; k < count; k++)
        {
            var dir = MathX.FromAngle(start + MathF.Tau * k / count);
            for (var rr = DropRadius; rr >= 24f; rr -= 12f)
            {
                var p = hero + dir * rr;
                if (!world.Nav.IsInsideMap(p) || world.Nav.Clearance(p) < 6f) continue;
                world.Spawner.SpawnPickup(new PickupSpawn(def, p));
                placed++;
                break;
            }
        }
        var note = def.Kind == PickupKind.Reward ? " — 보상 없는 보기용" : "";
        return new CheatResult(placed == count ? $"{def.Id} {placed} 개{note}" : $"{def.Id} {placed}/{count} 개(자리가 모자람){note}");
    }

    /// <summary>drop 이 놓는 고리 반경(px — 주인공 몸에 바로 닿지 않게).</summary>
    public const float DropRadius = 70f;

    private static CheatResult Spawn(World world, string[] args)
    {
        const string usage = "spawn 적id [수] [elite|unique] [at X Y] — Tab 으로 id 완성";
        if (args.Length == 0) return new CheatResult(usage);
        var enemies = world.Defs.Enemies;
        if (!enemies.TryGet(args[0], out var def))
        {
            var match = enemies.All.Where(e => e.Id.StartsWith(args[0], StringComparison.Ordinal)).Select(e => e.Id).ToArray();
            if (match.Length != 1)
                return new CheatResult(match.Length == 0 ? $"모르는 적 '{args[0]}' — {usage}" : $"여럿: {string.Join("  ", match.Take(10))}{(match.Length > 10 ? " …" : "")}");
            def = enemies.Get(match[0]);
        }
        var count = 1;
        var rank = EnemyRank.Normal;
        var hero = world.Hero.Pos;
        var ring = SpawnRadius;
        for (var i = 1; i < args.Length; i++)
        {
            var a = args[i];
            if (a == "at")
            {
                // at X Y(2026-12-03 디버깅): 하위 칸 (X, Y) 둘레 — 한 마리면 그 칸 가운데, 여럿이면 작은 고리
                if (world.Arena is not { } grid || i + 2 >= args.Length
                    || !int.TryParse(args[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out var tx)
                    || !int.TryParse(args[i + 2], NumberStyles.None, CultureInfo.InvariantCulture, out var ty)
                    || tx >= grid.Size || ty >= grid.Size)
                    return new CheatResult(usage);
                hero = grid.Iso.CellCenter(tx, ty);
                ring = SpawnAtRing;
                i += 2;
            }
            else if (int.TryParse(a, NumberStyles.None, CultureInfo.InvariantCulture, out var v)) count = Math.Clamp(v, 1, SpawnMax);
            else if (a == "elite") rank = EnemyRank.Elite;
            else if (a == "unique") rank = EnemyRank.Unique;
            else return new CheatResult(usage);
        }
        if (ring == SpawnAtRing && count == 1) ring = 0f;
        var r = EnemyFactory.BodyRadius(world, def, rank);
        var start = world.Rng.Spawn.Angle();
        var placed = 0;
        for (var k = 0; k < count; k++)
        {
            var dir = MathX.FromAngle(start + MathF.Tau * k / count);
            for (var rr = ring; rr >= MathF.Min(ring, 30f); rr -= 20f)
            {
                var p = hero + dir * rr;
                if (!world.Nav.IsInsideMap(p) || world.Nav.Clearance(p) < r + 4f) continue;
                EnemyFactory.Create(world, def, rank, [], p, new SpawnContext(SpawnSource.Stress, EntityId.None));
                placed++;
                break;
            }
        }
        var rankName = rank switch { EnemyRank.Elite => " 정예", EnemyRank.Unique => " 우두머리", _ => "" };
        return new CheatResult(placed == 0 ? $"'{def.Id}' 놓을 자리가 없다" : $"{def.Id}{rankName} {placed} 마리 소환");
    }

    private static CheatResult Warp(int index, int count) =>
        new($"방 {index + 1}/{count} 로", index);
}
