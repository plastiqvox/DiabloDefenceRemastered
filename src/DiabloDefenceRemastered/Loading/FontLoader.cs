using FontStashSharp;

namespace DiabloDefenceRemastered.Loading;

/// <summary>
/// 글꼴 (설계서 8.2 "글꼴", 소유 WP5).
/// 게임 글꼴(<see cref="Create"/>, 2026-11-28 사용자 "폰트가 촌스러워 고딕 다크 판타지 분위기에 맞게" — 견본 비교에서 함렛을 고름): 저장소에 둔 함렛(<c>OwnAssets\fonts</c> → 출력 <c>Assets\own\fonts</c>,
/// SIL OFL 1.1, SemiBold — 가변 글꼴은 가장 가는 기본 굵기로 그려져 작은 글자가 흐렸다)을 먼저, 그 글꼴에 없는 글자(화살표·기호 등)는 시스템 글꼴로 이어 그린다(FontStashSharp 는 넣은 순서대로 글자를 찾는다).
/// 시스템 글꼴(<see cref="CreateSystem"/>): <c>C:\Windows\Fonts\malgun.ttf</c> → <c>malgunbd.ttf</c> 순으로 찾고, 모두 없으면 <c>arial.ttf</c> + 로그 경고(한글이 네모로 보임) — 타이틀 화면이 그대로 쓴다.
/// 글꼴 묶음(.ttc)은 <c>FontSystem.AddFont(byte[])</c> 에 몇 번째 글꼴인지 고를 인자가 없어 쓰지 않는다. 크기는 부르는 쪽이 가상 크기 × 배율로 요청한다(늘 선명 — 7.3).
/// </summary>
public static class FontLoader
{
    public static readonly string[] Preferred = ["malgun.ttf", "malgunbd.ttf"];
    public const string Fallback = "arial.ttf";
    /// <summary>게임 글꼴(출력 자원 폴더 기준 상대 경로).</summary>
    public const string GameFont = "own/fonts/Hahmlet-SemiBold.ttf";
    /// <summary>게임 글꼴 크기 배율: 함렛은 같은 px 에서 맑은 고딕보다 글자 몸이 작아(낮은 x 높이) 화면 배치는 그대로 두고 글자만 키운다.</summary>
    public const float GameFontScale = 1.1f;

    /// <summary>게임 글꼴: 함렛 + 시스템 글꼴(빠진 글자). 함렛이 없으면 시스템 글꼴만.</summary>
    /// <param name="loaded">글꼴이 하나라도 들어갔나(FontStashSharp 는 빈 FontSystem 에서 글자를 그리면 던진다 — 부르는 쪽이 그리기를 건너뛴다).</param>
    /// <param name="scale">요청 크기에 곱할 배율(함렛이면 <see cref="GameFontScale"/>, 시스템 글꼴만이면 1).</param>
    public static FontSystem Create(string assetRoot, IAppLog? log, out bool loaded, out float scale)
    {
        var system = new FontSystem();
        var game = Path.Combine(assetRoot, GameFont);
        var hasGame = File.Exists(game);
        scale = hasGame ? GameFontScale : 1f;
        if (hasGame) system.AddFont(File.ReadAllBytes(game));
        else log?.Warn($"FONT {GameFont} 가 없어 시스템 글꼴을 쓴다");
        AddSystem(system, hasGame ? null : log, out var hasSystem);
        loaded = hasGame || hasSystem;
        return system;
    }

    /// <summary>시스템 글꼴만(맑은 고딕 → arial).</summary>
    public static FontSystem CreateSystem(IAppLog? log, out bool loaded)
    {
        var system = new FontSystem();
        AddSystem(system, log, out loaded);
        return system;
    }

    private static void AddSystem(FontSystem system, IAppLog? log, out bool loaded)
    {
        loaded = true;
        var dir = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        foreach (var name in Preferred)
        {
            var path = Path.Combine(dir, name);
            if (!File.Exists(path)) continue;
            system.AddFont(File.ReadAllBytes(path));
            return;
        }
        var fallback = Path.Combine(dir, Fallback);
        if (File.Exists(fallback))
        {
            log?.Warn($"FONT {string.Join("·", Preferred)} 가 없어 {Fallback} 를 쓴다 — 한글이 네모로 보인다");
            system.AddFont(File.ReadAllBytes(fallback));
        }
        else
        {
            log?.Warn("FONT 쓸 글꼴이 없다 — 글자를 그리지 않는다");
            loaded = false;
        }
    }
}
