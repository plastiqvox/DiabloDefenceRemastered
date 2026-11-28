using DiabloDefenceRemastered.UI;

namespace DiabloDefenceRemastered.Scenes.Overlays;

/// <summary>
/// 설정 (설계서 8.1·8.3, 기획 12.3): 전체 화면, 해상도(자동 + 모니터에 들어가는 16:9 — <see cref="App.WindowControl.ResolutionChoices"/>, 바로 적용), 화면 흔들림, 미니맵, 피해 숫자, 가린 벽(윤곽만·반투명), 음량 셋(전체·효과음·음악, 0~100% 10% 단위).
/// ←→ 로 값 바꾸기(켬/끔은 Enter 도), 바뀔 때마다 저장(<c>SaveSettings</c>)·음량 적용(<c>Audio.SetVolumes</c>)·<see cref="GameFlow.SettingsChanged"/>(전체 화면은 창 쪽 WP7).
/// 음량이 저장에 없으면 <c>rules.audio.defaults</c> 를 보이고, 처음 바꿀 때 그 값에서 시작한다(8.3 — 기본값은 rules 한 곳).
/// </summary>
public sealed class SettingsOverlay(GameFlow flow) : IScene
{
    // 2026-11-28 줄이 11개라 150·34px 로는 안내 줄·배경이 화면(540) 아래로 넘쳤다 — 위로 올리고 줄 간격 31
    private readonly MenuList _menu = new(Theme.Width / 2, 108, 31f, 420f);
    private SceneStack? _stack;
    private GameSettings _settings = new();

    private enum Row { Fullscreen, Resolution, Shake, Minimap, Damage, Walls, Remaster, Master, Sfx, Music, Back }
    private static readonly Row[] Rows = [Row.Fullscreen, Row.Resolution, Row.Shake, Row.Minimap, Row.Damage, Row.Walls, Row.Remaster, Row.Master, Row.Sfx, Row.Music, Row.Back];

    public bool PausesBelow => true;
    public bool DrawsBelow => true;
    public GameSettings Settings => _settings;
    public MenuList Menu => _menu;

    public void Enter(SceneStack stack)
    {
        _stack = stack;
        _settings = flow.App.Save.Settings;
        Refresh();
        flow.LogScene("Settings");
    }

    public void Exit() { }

    private void Refresh()
    {
        var (m, s, mu) = flow.Volumes(_settings);
        static string OnOff(bool v) => v ? "켬" : "끔";
        _menu.SetItems(Rows.Select(r => new MenuItem(r switch
        {
            Row.Fullscreen => $"전체 화면  {OnOff(_settings.Fullscreen)}",
            Row.Resolution => $"해상도  {ResolutionLabel(_settings)}",
            Row.Shake => $"화면 흔들림  {OnOff(_settings.ScreenShake)}",
            Row.Minimap => $"미니맵  {OnOff(_settings.ShowMinimap)}",
            Row.Damage => $"피해 숫자  {OnOff(_settings.ShowDamageNumbers)}",
            Row.Walls => $"가린 벽  {(_settings.SeeThroughWalls ? "반투명" : "윤곽만")}",
            Row.Remaster => $"리마스터 그림  {OnOff(_settings.RemasterSprites)}  (재시작 시 적용)",
            Row.Master => $"전체 음량  {RunText.Percent(m)}",
            Row.Sfx => $"효과음  {RunText.Percent(s)}",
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
        var pick = _menu.Update(input, flow.MouseVirtual(input), out var moved);
        if (moved) flow.App.Audio?.PlayUi("menu_move");
        var row = Rows[_menu.Focus];
        if (input.IsPressed(UiButtons.Left)) Change(row, -1);
        else if (input.IsPressed(UiButtons.Right)) Change(row, +1);
        else if (pick >= 0)
        {
            if (Rows[pick] == Row.Back) _stack?.Pop();
            else Change(Rows[pick], +1);
        }
    }

    /// <summary>한 줄 값 바꾸기(켬/끔은 뒤집기, 음량은 ±10% — 0~100% 안에서 멈춤).</summary>
    public void Change(int rowIndex, int step) => Change(Rows[rowIndex], step);

    private void Change(Row row, int step)
    {
        var (m, s, mu) = flow.Volumes(_settings);
        static float Step(float v, int d) => Math.Clamp(MathF.Round(v * 10f + d) / 10f, 0f, 1f);
        var next = row switch
        {
            Row.Fullscreen => _settings with { Fullscreen = !_settings.Fullscreen },
            Row.Resolution => _settings with { Resolution = NextResolution(_settings.Resolution, step) },
            Row.Shake => _settings with { ScreenShake = !_settings.ScreenShake },
            Row.Minimap => _settings with { ShowMinimap = !_settings.ShowMinimap },
            Row.Damage => _settings with { ShowDamageNumbers = !_settings.ShowDamageNumbers },
            Row.Walls => _settings with { SeeThroughWalls = !_settings.SeeThroughWalls },
            Row.Remaster => _settings with { RemasterSprites = !_settings.RemasterSprites },
            Row.Master => _settings with { MasterVolume = Step(m, step) },
            Row.Sfx => _settings with { SfxVolume = Step(s, step) },
            Row.Music => _settings with { MusicVolume = Step(mu, step) },
            _ => _settings,
        };
        if (next == _settings) return;
        _settings = next;
        flow.ApplySettings(_settings);
        flow.App.Audio?.PlayUi("menu_select");
        Refresh();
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
        c.Begin(rc);
        var hintY = _menu.Top + Rows.Length * _menu.Spacing + 6f;
        Ui.Backdrop(c, new RectF(Theme.Width / 2 - 240, 52, Theme.Width / 2 + 240, hintY + 28), 0.75f);
        Ui.Centered(c, "설정", Theme.Width / 2, 64, Theme.TitleText, Theme.Gold);
        _menu.Draw(c);
        Ui.Centered(c, "←→ 바꾸기 · Esc 돌아가기", Theme.Width / 2, hintY, Theme.SmallText, Theme.TextDim);
        c.End();
    }
}
