using System.Globalization;
using DiabloDefenceRemastered.Core.Sim.Run;

namespace DiabloDefenceRemastered.Core.Dev;

/// <summary>콘솔 명령 결과: 보일 줄, 옮겨 갈 방 자리(0 부터 — 있으면 부르는 쪽이 방 넘김 화면 처리와 함께 <see cref="RunSession.Warp"/>).</summary>
public readonly record struct CheatResult(string Message, int? WarpTo = null);

/// <summary>
/// 치트 콘솔 명령(2026-11-15 사용자 요청 "임시로 패턴보고 싶은데 치트키로 넘어가게", "`로 열려하는건? 퀘이크처럼") — 임시. 판 안에서 ` 로 연다.
/// <list type="bullet">
/// <item><c>help</c> — 명령 목록</item>
/// <item><c>clear</c> — 지금 방 적을 모두 무너뜨리고 보상·포탈 단계로(<see cref="RoomFlow.CheatClear"/>)</item>
/// <item><c>next</c> — 다음 방으로 바로, <c>room N</c> — 이 액트의 N 번째 방으로(1 부터), <c>boss</c> — 이 액트 마지막(보스) 방으로</item>
/// <item><c>god</c> — 무적 켜고 끄기(다음 방에도 이어짐)</item>
/// <item><c>rooms</c> — 이 액트 방 목록(번호·종류·맵)</item>
/// <item><c>sight</c> — 시야(주인공 빛) 반경 보기, <c>sight N</c>·<c>sight +N</c>·<c>sight -N</c> — 정하기·늘리기·줄이기(px, <see cref="SightMin"/>~<see cref="SightMax"/>),
/// <c>sight reset</c> — 정의 값으로(2026-11-28 사용자 "캐릭터 시야를 콘솔로 조절"). 조명 바꾸기 이벤트보다 우선하고 다음 방에도 이어짐</item>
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
                return new CheatResult("clear · next · room N · boss · rooms · god · sight [N|+N|-N|reset] · shards N · help");
            case "sight":
                return Sight(session, parts.Length > 1 ? parts[1] : null);
            case "clear":
                return new CheatResult(RoomFlow.CheatClear(world) ? "방 클리어" : "지금은 클리어할 수 없다(이미 보상·포탈 단계이거나 판 끝)");
            case "next":
                return here + 1 < rooms.Count ? Warp(here + 1, rooms.Count) : new CheatResult("마지막 방이다 — clear 로 끝내기");
            case "boss":
                return Warp(rooms.Count - 1, rooms.Count);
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
            default:
                return new CheatResult($"모르는 명령 '{parts[0]}' — help");
        }
    }

    /// <summary>명령 이름(Tab 자동 완성 — 2026-11-28). <c>shards</c> 는 콘솔 창이 직접 처리하지만 완성 목록에는 넣는다.</summary>
    public static readonly string[] Names = ["boss", "clear", "god", "help", "next", "room", "rooms", "shards", "sight"];
    /// <summary>뒤에 값을 받는 명령(완성하면 띄어쓰기까지 붙임).</summary>
    private static readonly string[] TakesArg = ["room", "shards", "sight"];
    /// <summary>명령별 둘째 낱말 후보.</summary>
    private static readonly Dictionary<string, string[]> Args = new() { ["sight"] = ["reset"] };

    /// <summary>
    /// Tab 자동 완성: 첫 낱말이면 명령 이름, <c>sight </c> 뒤면 둘째 낱말. 후보가 하나면 끝까지(값을 받는 명령은 띄어쓰기까지),
    /// 여럿이면 공통 앞부분까지 늘리고 <paramref name="candidates"/> 에 후보를 돌려준다(부르는 쪽이 보여 줌). 줄은 소문자로 본다.
    /// </summary>
    public static string Complete(string line, out IReadOnlyList<string> candidates)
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
            if (!Args.TryGetValue(cmd, out var args) || rest.Contains(' ')) return line;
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

    private static CheatResult Warp(int index, int count) =>
        new($"방 {index + 1}/{count} 로", index);
}
