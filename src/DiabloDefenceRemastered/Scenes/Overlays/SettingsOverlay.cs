using DiabloDefenceRemastered.UI;

namespace DiabloDefenceRemastered.Scenes.Overlays;

/// <summary>
/// 설정 (설계서 8.1·8.3, 기획 12.3). 두 쪽:
/// <list type="bullet">
/// <item>설정: 그래픽…(아래 쪽을 엶), 화면 흔들림, 미니맵, 피해 숫자, 가린 벽(윤곽만·반투명), 음량 넷(전체·효과음·대사·음악, 0~100% 10% 단위).</item>
/// <item>그래픽(2026-11-29 사용자 "그래픽 옵션 넣을 만한 것" — 한 쪽에 다 두면 화면 아래가 넘쳐 나눔): 전체 화면, 해상도(자동 + 모니터에 들어가는 16:9 — <see cref="App.WindowControl.ResolutionChoices"/>),
/// 수직 동기화, 프레임 제한, 밝기(−3~+3), 조명(주변광 가림·부드러운 그림자 네 가지를 한 줄로 돎), 빛 번짐(끔·약하게·보통), 가장자리 흐림(틸트 시프트·비네트), 계단 줄이기(FXAA), 필름 그레인, 리마스터 그림(재시작).</item>
/// </list>
/// ←→ 로 값 바꾸기(켬/끔은 Enter 도), 바뀔 때마다 저장(<c>SaveSettings</c>)·음량 적용(<c>Audio.SetVolumes</c>)·<see cref="GameFlow.SettingsChanged"/>(창·수직 동기화·프레임 제한은 창 쪽 WP7).
/// 음량이 저장에 없으면 <c>rules.audio.defaults</c> 를 보이고, 처음 바꿀 때 그 값에서 시작한다(8.3 — 기본값은 rules 한 곳).
/// </summary>
public sealed class SettingsOverlay(GameFlow flow, SettingsOverlay.Page page = SettingsOverlay.Page.Main) : IScene
{
    public enum Page { Main, Graphics }

    // 2026-11-28 줄이 11개라 150·34px 로는 안내 줄·배경이 화면(540) 아래로 넘쳤다 — 위로 올리고 줄 간격 31
    private readonly MenuList _menu = new(Theme.Width / 2, 108, 31f, 420f);
    private SceneStack? _stack;
    private GameSettings _settings = new();

    private enum Row { Graphics, Fullscreen, Resolution, Vsync, FrameLimit, Brightness, Lighting, Bloom, TiltShift, Fxaa, FilmGrain, Remaster, Shake, Minimap, Damage, Walls, Master, Sfx, Voice, Music, Back }
    private static readonly Row[] MainRows = [Row.Graphics, Row.Shake, Row.Minimap, Row.Damage, Row.Walls, Row.Master, Row.Sfx, Row.Voice, Row.Music, Row.Back];
    private static readonly Row[] GraphicsRows = [Row.Fullscreen, Row.Resolution, Row.Vsync, Row.FrameLimit, Row.Brightness, Row.Lighting, Row.Bloom, Row.TiltShift, Row.Fxaa, Row.FilmGrain, Row.Remaster, Row.Back];
    private Row[] Rows => page == Page.Graphics ? GraphicsRows : MainRows;

    /// <summary>프레임 제한 후보(0 = 제한 없음).</summary>
    public static readonly int[] FrameLimits = [0, 30, 60, 120, 144];
    /// <summary>밝기 범위(0 = 기본).</summary>
    public const int MinBrightness = -3, MaxBrightness = 3;

    public bool PausesBelow => true;
    public bool DrawsBelow => true;
    public GameSettings Settings => _settings;
    public MenuList Menu => _menu;

    public void Enter(SceneStack stack)
    {
        _stack = stack;
        _settings = flow.App.Save.Settings;
        Refresh();
        flow.LogScene(page == Page.Graphics ? "Settings.Graphics" : "Settings");
    }

    public void Exit() { }

    private void Refresh()
    {
        var (m, s, mu, v) = flow.Volumes(_settings);
        static string OnOff(bool v) => v ? "켬" : "끔";
        _menu.SetItems(Rows.Select(r => new MenuItem(r switch
        {
            Row.Graphics => "그래픽…",
            Row.Fullscreen => $"전체 화면  {OnOff(_settings.Fullscreen)}",
            Row.Resolution => $"해상도  {ResolutionLabel(_settings)}",
            Row.Vsync => $"수직 동기화  {OnOff(_settings.Vsync)}",
            Row.FrameLimit => $"프레임 제한  {(_settings.FrameLimit > 0 ? $"{_settings.FrameLimit}" : "없음")}",
            Row.Brightness => $"밝기  {(_settings.Brightness == 0 ? "기본" : _settings.Brightness.ToString("+0;-0", System.Globalization.CultureInfo.InvariantCulture))}",
            Row.Lighting => $"조명  {LightingLabel(_settings)}",
            Row.Bloom => $"빛 번짐  {_settings.Bloom switch { 0 => "끔", 1 => "약하게", _ => "보통" }}",
            Row.TiltShift => $"가장자리 흐림  {OnOff(_settings.TiltShift)}",
            Row.Fxaa => $"계단 현상 줄이기 (FXAA)  {OnOff(_settings.Fxaa)}",
            Row.FilmGrain => $"필름 그레인  {OnOff(_settings.FilmGrain)}",
            Row.Remaster => $"리마스터 그림  {OnOff(_settings.RemasterSprites)}  (재시작 시 적용)",
            Row.Shake => $"화면 흔들림  {OnOff(_settings.ScreenShake)}",
            Row.Minimap => $"미니맵  {OnOff(_settings.ShowMinimap)}",
            Row.Damage => $"피해 숫자  {OnOff(_settings.ShowDamageNumbers)}",
            Row.Walls => $"가리는 벽  {(_settings.SeeThroughWalls ? "반투명" : "윤곽만")}",
            Row.Master => $"전체 음량  {RunText.Percent(m)}",
            Row.Sfx => $"효과음  {RunText.Percent(s)}",
            Row.Voice => $"대사  {RunText.Percent(v)}",
            Row.Music => $"음악  {RunText.Percent(mu)}",
            _ => "돌아가기",
        })));
    }

    public void FixedTick(in AppTick t, InputFrame input)
    {
        flow.Now = t;
        if (input.IsPressed(UiButtons.Cancel) || input.IsPressed(UiButtons.Pause))
        {
            _stack?.Pop();
            return;
        }
        // 그래픽 쪽에서 돌아오면 그 사이 바뀐 설정을 다시 읽는다(옛 값으로 덮어쓰지 않게)
        if (_settings != flow.App.Save.Settings)
        {
            _settings = flow.App.Save.Settings;
            Refresh();
        }
        var pick = _menu.Update(input, flow.MouseVirtual(input), out var moved);
        if (moved) flow.App.Audio?.PlayUi("menu_move");
        var row = Rows[_menu.Focus];
        if (row == Row.Graphics)
        {
            if (pick >= 0 || input.IsPressed(UiButtons.Right)) OpenGraphics();
        }
        else if (input.IsPressed(UiButtons.Left)) Change(row, -1);
        else if (input.IsPressed(UiButtons.Right)) Change(row, +1);
        else if (pick >= 0)
        {
            if (Rows[pick] == Row.Back) _stack?.Pop();
            else if (Rows[pick] == Row.Graphics) OpenGraphics();
            else Change(Rows[pick], +1);
        }
    }

    private void OpenGraphics()
    {
        flow.App.Audio?.PlayUi("menu_select");
        _stack?.Push(new SettingsOverlay(flow, Page.Graphics));
    }

    /// <summary>한 줄 값 바꾸기(켬/끔은 뒤집기, 음량은 ±10% — 0~100% 안에서 멈춤).</summary>
    public void Change(int rowIndex, int step) => Change(Rows[rowIndex], step);

    private void Change(Row row, int step)
    {
        var (m, s, mu, v) = flow.Volumes(_settings);
        static float Step(float v, int d) => Math.Clamp(MathF.Round(v * 10f + d) / 10f, 0f, 1f);
        var next = row switch
        {
            Row.Fullscreen => _settings with { Fullscreen = !_settings.Fullscreen },
            Row.Resolution => _settings with { Resolution = NextResolution(_settings.Resolution, step) },
            Row.Vsync => _settings with { Vsync = !_settings.Vsync },
            Row.FrameLimit => _settings with { FrameLimit = Cycle(FrameLimits, _settings.FrameLimit, step) },
            Row.Brightness => _settings with { Brightness = Math.Clamp(_settings.Brightness + step, MinBrightness, MaxBrightness) },
            Row.Lighting => NextLighting(_settings, step),
            Row.Bloom => _settings with { Bloom = Cycle([0, 1, 2], _settings.Bloom, step) },
            Row.TiltShift => _settings with { TiltShift = !_settings.TiltShift },
            Row.Fxaa => _settings with { Fxaa = !_settings.Fxaa },
            Row.FilmGrain => _settings with { FilmGrain = !_settings.FilmGrain },
            Row.Remaster => _settings with { RemasterSprites = !_settings.RemasterSprites },
            Row.Shake => _settings with { ScreenShake = !_settings.ScreenShake },
            Row.Minimap => _settings with { ShowMinimap = !_settings.ShowMinimap },
            Row.Damage => _settings with { ShowDamageNumbers = !_settings.ShowDamageNumbers },
            Row.Walls => _settings with { SeeThroughWalls = !_settings.SeeThroughWalls },
            Row.Master => _settings with { MasterVolume = Step(m, step) },
            Row.Sfx => _settings with { SfxVolume = Step(s, step), VoiceVolume = v },   // 대사 값이 없던 저장은 여기서 갈라진다
            Row.Voice => _settings with { VoiceVolume = Step(v, step) },
            Row.Music => _settings with { MusicVolume = Step(mu, step) },
            _ => _settings,
        };
        if (next == _settings) return;
        _settings = next;
        flow.ApplySettings(_settings);
        flow.App.Audio?.PlayUi("menu_select");
        Refresh();
    }

    /// <summary>목록에서 다음 값(지금 값이 목록에 없으면 첫 값부터 — ←→ 둘 다 돈다).</summary>
    private static int Cycle(int[] values, int current, int step)
    {
        var i = Math.Max(0, Array.IndexOf(values, current));
        return values[((i + step) % values.Length + values.Length) % values.Length];
    }

    /// <summary>조명 네 가지(주변광 가림 × 부드러운 그림자) — 기본 → 주변광 가림 → 부드러운 그림자 → 둘 다 → 기본.</summary>
    private static readonly (bool Ao, bool Soft)[] Lightings = [(false, false), (true, false), (false, true), (true, true)];

    private static string LightingLabel(GameSettings s) => (s.AmbientOcclusion, s.SoftShadows) switch
    {
        (true, true) => "주변광 가림 + 부드러운 그림자",
        (true, false) => "주변광 가림",
        (false, true) => "부드러운 그림자",
        _ => "기본",
    };

    private static GameSettings NextLighting(GameSettings s, int step)
    {
        var i = Array.IndexOf(Lightings, (s.AmbientOcclusion, s.SoftShadows));
        var (ao, soft) = Lightings[((i + step) % Lightings.Length + Lightings.Length) % Lightings.Length];
        return s with { AmbientOcclusion = ao, SoftShadows = soft };
    }

    /// <summary>자동이면 지금 쓰는 크기도 같이 보인다.</summary>
    private static string ResolutionLabel(GameSettings s)
    {
        var size = App.WindowControl.WindowSize(s);
        var text = $"{size.X}×{size.Y}";
        return App.WindowControl.ParseResolution(s.Resolution) == size ? text : $"자동 ({text})";
    }

    /// <summary>자동 → 후보들 → 자동 순으로 돈다(←→ 둘 다).</summary>
    private static string? NextResolution(string? current, int step)
    {
        var list = new List<string?> { null };
        list.AddRange(App.WindowControl.ResolutionChoices(App.WindowControl.Display).Select(App.WindowControl.ResolutionText));
        var i = Math.Max(0, list.IndexOf(current));
        return list[((i + step) % list.Count + list.Count) % list.Count];
    }

    public void Draw(RenderContext rc, float alpha)
    {
        if (flow.Canvas is not { } c) return;
        if (_stack?.Top is SettingsOverlay top && top != this) return;   // 그래픽 쪽이 위에 있으면 겹쳐 비치지 않게 숨는다
        c.Begin(rc);
        var hintY = _menu.Top + Rows.Length * _menu.Spacing + 6f;
        Ui.Backdrop(c, new RectF(Theme.Width / 2 - 240, 52, Theme.Width / 2 + 240, hintY + 28), 0.75f);
        Ui.Centered(c, page == Page.Graphics ? "그래픽" : "설정", Theme.Width / 2, 64, Theme.TitleText, Theme.Gold);
        _menu.Draw(c);
        Ui.HintCentered(c, "[←] [→] 바꾸기   [Esc] 돌아가기", Theme.Width / 2, hintY, Theme.SmallText, Theme.TextDim);
        c.End();
    }
}
