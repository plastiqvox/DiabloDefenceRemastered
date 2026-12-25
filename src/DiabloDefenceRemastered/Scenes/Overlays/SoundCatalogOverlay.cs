using System.Text.Json;
using DiabloDefenceRemastered.Audio;
using DiabloDefenceRemastered.Rendering;
using DiabloDefenceRemastered.UI;
using Microsoft.Xna.Framework.Audio;

namespace DiabloDefenceRemastered.Scenes.Overlays;

/// <summary>임시 사운드 표. 무작위 변형이나 전투 중의 거리·높낮이 보정 없이 선택한 WAV만 재생한다.</summary>
public sealed class SoundCatalogOverlay(GameFlow flow) : IScene
{
    private const int PageSize = 8;
    private const string Ideas = "추가 제안";
    private bool ShowingIdeas => _providers.Length > 0 && _providers[_provider] == Ideas;
    private static readonly RectF Back = new(33, 16, 155, 55);
    private static readonly RectF Search = new(679, 65, 915, 98);
    private static readonly RectF Clear = new(880, 65, 914, 98);
    private static readonly RectF Prev = new(685, 399, 755, 429);
    private static readonly RectF Next = new(834, 399, 904, 429);
    private static readonly RectF Sequence = new(247, 399, 380, 429);
    private RectF Tab(int i)
    {
        // 미확인 탭이 생겨도 검색창을 침범하지 않게 하고 긴 영문 이름에는 여백을 더 준다.
        var width = (Search.X0 - 45 - 30) / _providers.Length;
        var x = 45 + i * width + (i > 1 ? 30 : 0);
        return new RectF(x, 65, x + width + (i == 1 ? 30 : 0), 98);
    }
    private static RectF Category(int i) => new(52, 116 + i * 25, 216, 141 + i * 25);
    private static RectF Row(int i) => new(242, 140 + i * 32, 906, 172 + i * 32);

    private SceneStack? _stack;
    private Vector2? _mouse;
    private readonly CancellationTokenSource _cancel = new();
    private Task<CatalogSound[]>? _loading;
    private CatalogSound[] _sounds = [];
    private SoundProposal[] _ideas = [];
    private CatalogEntry[] _rows = [];
    private string[] _providers = [], _categories = [];
    private int _provider, _category, _index;
    private int[] _counts = [], _totals = [];
    private string _query = "";
    private bool _editing, _sequence;
    private string? _error;
    private SoundEffect? _effect;
    private SoundEffectInstance? _voice;
    private long _started;
    private string Root => flow.App.AssetRoot ?? Path.Combine(AppContext.BaseDirectory, "Assets");
    private int Page => _index / PageSize;
    private int Pages => (_rows.Length + PageSize - 1) / PageSize;
    private bool Hover(RectF box) => _mouse is { } p && box.Contains(p);
    public bool PausesBelow => true;
    public bool DrawsBelow => false;

    public void Enter(SceneStack stack)
    {
        _stack = stack;
        flow.LogScene("SoundCatalog");
        var (master, sfx, _, voice) = flow.Volumes(flow.App.Save.Settings);
        flow.App.Audio?.SetVolumes(master, sfx, 0, voice);
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "SoundCatalog", "audio-proposals.json");
            _ideas = JsonSerializer.Deserialize<SoundProposal[]>(File.ReadAllBytes(path), JsonSerializerOptions.Web) ?? [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            flow.Log.Warn($"사운드 추가 제안: {ex.Message}");
        }
        _loading = CatalogSound.LoadAsync(flow.Defs, Root, _cancel.Token);
    }

    public void Exit()
    {
        _cancel.Cancel();
        _cancel.Dispose();
        Stop();
        var (master, sfx, music, voice) = flow.Volumes(flow.App.Save.Settings);
        flow.App.Audio?.SetVolumes(master, sfx, music, voice);
    }

    private void ChooseTab(int index)
    {
        var before = ShowingIdeas;
        _provider = index;
        if (before != ShowingIdeas || _categories.Length == 0)
        {
            _category = 0;
            _query = "";
            CatalogEntry[] set = ShowingIdeas ? _ideas : _sounds;
            _categories = ["전체", .. set.Select(s => s.Category).Distinct().Order()];
        }
        Filter();
    }

    private void Filter()
    {
        Stop();
        _index = 0;
        _error = null;
        // 제안에는 재생할 파일이 없으며 실제 음원 합계와 출처별 집계에도 포함하지 않는다.
        CatalogEntry[] matches = ShowingIdeas
            ? _ideas.Where(p => p.Id.Contains(_query, StringComparison.OrdinalIgnoreCase)).ToArray()
            : _sounds.Where(s => (_provider == 0 || _providers[_provider] == s.Provider)
                && (_query.Length == 0 || s.File.Contains(_query, StringComparison.OrdinalIgnoreCase)
                    || s.Ids.Contains(_query, StringComparison.OrdinalIgnoreCase))).ToArray();
        _counts = _categories.Select((name, i) => i == 0 ? matches.Length : matches.Count(s => s.Category == name)).ToArray();
        _rows = _category == 0 ? matches : matches.Where(s => s.Category == _categories[_category]).ToArray();
    }

    private void Stop()
    {
        if (_voice is not null)
        {
            AudioTape.Active?.Stop(_voice);
            _voice.Stop();
            _voice.Dispose();
            _voice = null;
        }
        _effect?.Dispose();
        _effect = null;
    }

    private void Select(int index, bool play)
    {
        if (_rows.Length == 0) return;
        var toggleOff = _index == index && _voice is not null;
        Stop();
        _error = null;
        _index = index;
        if (!play || toggleOff || _rows[index] is not CatalogSound sound) return;
        var (master, sfx, music, _) = flow.Volumes(flow.App.Save.Settings);
        var volume = Math.Clamp(master * (sound.Music ? music : sfx), 0f, 1f);
        if (flow.App.Audio is not { Muted: false } || volume == 0)
        {
            _error = "소리가 꺼져 있습니다. 음량 설정을 확인하세요.";
            return;
        }
        try
        {
            var file = Path.Combine(Root, sound.File);
            _effect = SoundEffect.FromFile(file);
            _voice = _effect.CreateInstance();
            _voice.Volume = volume;
            _voice.Play();
            DeviceSource.Prepare(_voice);
            AudioTape.Active?.Start(_voice, file, 0, volume, 0, 0, looped: false);
            _started = flow.Now.Value;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException
            or InvalidOperationException or ArgumentException or NotSupportedException or NoAudioHardwareException or InstancePlayLimitException)
        {
            Stop();
            flow.Log.Warn($"청음 실패 {sound.File}: {ex.Message}");
            _error = "이 파일을 재생할 수 없습니다.";
        }
    }

    public void FixedTick(in AppTick t, InputFrame input)
    {
        flow.Now = t;
        _mouse = flow.MouseVirtual(input);
        var click = input.IsPressed(UiButtons.Click);
        if (click) _editing = _sounds.Length > 0 && Hover(Search);
        if (_query.Length > 0 && click && Hover(Clear))
        {
            _query = "";
            _editing = false;
            Filter();
            return;
        }
        if (_editing && !click)
        {
            if (input.IsPressed(UiButtons.Pause | UiButtons.Confirm)) _editing = false;
            else
            {
                var old = _query;
                if (input.IsPressed(UiButtons.Cancel) && old.Length > 0) _query = old[..^1];
                else if (old.Length < 25) _query += input.Typed;
                if (old != _query) Filter();
            }
            return;
        }
        if (input.IsPressed(UiButtons.Cancel | UiButtons.Pause) || click && Hover(Back))
        {
            _stack?.Pop();
            return;
        }
        if (_loading is { IsCompleted: true } task)
        {
            _loading = null;
            if (task.IsCompletedSuccessfully)
            {
                _sounds = task.Result;
                _providers = ["전체", "ElevenLabs", .. (_ideas.Length > 0 ? new[] { Ideas } : Array.Empty<string>()), .. _sounds.Select(s => s.Provider)
                    .Where(p => p != "ElevenLabs").Distinct().OrderBy(p => p switch
                    {
                        "원작" => 0, "기타 제작" => 1, _ => 2
                    })];
                _totals = _providers.Select(tab => tab switch
                {
                    "전체" => _sounds.Length, Ideas => _ideas.Length, _ => _sounds.Count(s => s.Provider == tab)
                }).ToArray();
                ChooseTab(0);
            }
            else
            {
                flow.Log.Warn($"사운드 표: {task.Exception?.GetBaseException().Message}");
                _error = "사운드 표를 불러올 수 없습니다.";
            }
        }
        if (_sounds.Length == 0) return;
        if (_voice?.State == SoundState.Stopped)
        {
            Stop();
            if (_sequence && input.Pressed == UiButtons.None && _index + 1 < _rows.Length) Select(_index + 1, true);
        }
        if (click)
        {
            for (var i = 0; i < _providers.Length; i++)
                if (Hover(Tab(i))) { ChooseTab(i); return; }
            for (var i = 0; i < _categories.Length; i++)
                if (Hover(Category(i))) { _category = i; Filter(); return; }
            for (var i = 0; i < PageSize && Page * PageSize + i < _rows.Length; i++)
                if (Hover(Row(i))) { Select(Page * PageSize + i, true); return; }
        }
        if (input.IsPressed(UiButtons.Minimap)) ChooseTab((_provider + 1) % _providers.Length);
        else if (input.IsPressed(UiButtons.TargetNext)) { _category = (_category + 1) % _categories.Length; Filter(); }
        else if (!ShowingIdeas && (input.IsPressed(UiButtons.Reroll) || click && Hover(Sequence))) _sequence = !_sequence;
        else if (input.IsPressed(UiButtons.Confirm)) Select(_index, true);
        else if (_rows.Length > 0)
        {
            if (input.IsPressed(UiButtons.Up)) Select((_index + _rows.Length - 1) % _rows.Length, false);
            if (input.IsPressed(UiButtons.Down)) Select((_index + 1) % _rows.Length, false);
            if (input.IsPressed(UiButtons.Left) || click && Hover(Prev)) Select((Page + Pages - 1) % Pages * PageSize, false);
            if (input.IsPressed(UiButtons.Right) || click && Hover(Next)) Select((Page + 1) % Pages * PageSize, false);
        }
    }

    public void Draw(RenderContext rc, float alpha)
    {
        if (flow.Canvas is not { } c) return;
        c.Begin(rc);
        OssuaryBackdrop.Draw(c, flow.App, (float)flow.Now.Value / World.TicksPerSecond);
        Ui.Dim(c, .35f);
        Ui.HintCentered(c, "[Esc] 돌아가기", Back.Center.X, 29, 13, Hover(Back) ? Theme.Focus : Theme.TextDim);
        Ui.Rule(c, 236, 376, 36, Theme.Brass);
        Ui.Stud(c, 376, 36, Theme.Gold);
        Ui.Centered(c, "사운드 표", 480, 18, 28, Theme.Focus);
        Ui.Stud(c, 584, 36, Theme.Gold);
        Ui.Rule(c, 584, 724, 36, Theme.Brass);
        if (_sounds.Length == 0) Ui.Centered(c, _error ?? "소리 목록을 읽는 중…", 480, 260, 16, Theme.Text);
        else DrawTable(c);
        c.End();
    }

    private void DrawTable(UiCanvas c)
    {
        if (ShowingIdeas)
            Ui.Right(c, "ElevenLabs 추가 제안", 904, 29, 13, Theme.Brass);
        Ui.Rule(c, 45, 915, 98, Theme.Brass);
        for (var i = 0; i < _providers.Length; i++)
        {
            var box = Tab(i);
            if (i == _provider)
            {
                c.Fill(box, Theme.DarkRed, .38f);
                Ui.Rule(c, box.X0, box.X1, box.Y1, Theme.Gold);
                Ui.Stud(c, box.Center.X, box.Y1, Theme.Focus);
            }
            Ui.Centered(c, $"{_providers[i]}  {_totals[i]}", box.Center.X, 73, 13, i == _provider || Hover(box) ? Theme.Focus : Theme.TextDim);
        }
        Ui.Panel(c, Search);
        var term = _query.Length == 0 && !_editing ? (ShowingIdeas ? "제안 ID 검색" : "파일명 · ID 검색") : _query + (_editing ? "|" : "");
        c.Text(Fit(c, term, 182, 13), new(Search.X0 + 12, 73), 13, _editing || Hover(Search) ? Theme.Focus : Theme.TextDim);

        if (_query.Length > 0) Ui.Centered(c, "지움", Clear.Center.X - 3, 74, 12, Hover(Clear) ? Theme.Focus : Theme.Brass);
        Ui.Panel(c, new RectF(43, 107, 225, 486));
        for (var i = 0; i < _categories.Length; i++)
        {
            var box = Category(i);
            if (_category == i) c.Fill(box, Theme.DarkRed, .45f);
            var color = _category == i || Hover(box) ? Theme.Focus : _counts[i] == 0 ? Theme.TextDim : Theme.Text;
            c.Text(_categories[i], new(box.X0 + 10, box.Y0 + 4), 13, color);
            Ui.Right(c, _counts[i].ToString(), box.X1 - 10, box.Y0 + 4, 13, Theme.Brass);
        }
        Ui.Panel(c, new RectF(233, 107, 915, 486));
        c.Text(ShowingIdeas ? "장면" : "소리", new(299, 115), 14, Theme.Gold);
        c.Text(ShowingIdeas ? "재생 시점" : "파일명", new(535, 115), 14, Theme.Gold);
        c.Text(ShowingIdeas ? "우선순위" : "출처", new(793, 115), 14, Theme.Gold);
        Ui.Rule(c, 251, 896, 139, Theme.Brass);
        for (var i = 0; i < PageSize && Page * PageSize + i < _rows.Length; i++)
        {
            var index = Page * PageSize + i;
            var entry = _rows[index];
            var box = Row(i);
            var active = index == _index;
            if (active || Hover(box)) c.Fill(box, Theme.DarkRed, active ? .46f : .23f);
            var y = box.Y0 + 7;
            c.Text(Fit(c, entry.Name, 230, 14), new(299, y), 14, active || Hover(box) ? Theme.Focus : Theme.Text);
            if (entry is SoundProposal idea)
            {
                c.Text($"{index + 1:00}", new(257, y + 1), 12, Theme.Brass);
                c.Text(Fit(c, idea.Trigger, 248, 13), new(535, y + 1), 13, Theme.TextDim);
                c.Text(idea.Priority, new(793, y + 1), 13, idea.Priority == "높음" ? Theme.Gold : Theme.Text);
            }
            else if (entry is CatalogSound sound)
            {
                c.Text(active && _voice != null ? "정지" : "듣기", new(253, y + 1), 12, active || Hover(box) ? Theme.Gold : Theme.Brass);
                c.Text(Fit(c, Path.GetFileName(sound.File), 248, 13), new(535, y + 1), 13, Theme.TextDim);
                c.Text(sound.Provider, new(793, y + 1), 13, active ? Theme.Focus : Theme.Text);
            }
        }
        if (_rows.Length == 0) Ui.Centered(c, "조건에 맞는 항목이 없습니다.", 574, 254, 14, Theme.TextDim);
        Ui.Rule(c, 251, 896, 397, Theme.Brass);
        if (ShowingIdeas) c.Text("미제작  ·  항목을 선택하면 아래에 연출 설명이 표시됩니다.", new(255, 405), 13, Theme.Brass);
        else Ui.HintCentered(c, _sequence ? "[R] 연속 재생 켬" : "[R] 연속 재생 끔", Sequence.Center.X, 405, 13,
            _sequence || Hover(Sequence) ? Theme.Focus : Theme.TextDim);
        if (_rows.Length > 0)
        {
            Ui.Centered(c, "이전", Prev.Center.X, 405, 13, Hover(Prev) ? Theme.Focus : Theme.Brass);
            Ui.Centered(c, $"{Page + 1} / {Pages}", 795, 405, 13, Theme.Text);
            Ui.Centered(c, "다음", Next.Center.X, 405, 13, Hover(Next) ? Theme.Focus : Theme.Brass);
            var selected = _rows[_index];
            Ui.Rule(c, 251, 896, 431, Theme.Brass);
            if (_effect is not null)
            {
                var elapsed = (flow.Now.Value - _started) / (double)World.TicksPerSecond;
                var duration = _effect.Duration.TotalSeconds;
                Ui.Rule(c, 251, 251 + 645 * (float)Math.Min(1, elapsed / duration), 431, Theme.Focus);
                Ui.Centered(c, $"{Math.Min(elapsed, duration):0.0} / {duration:0.0}초", 537, 405, 13, Theme.Gold);
            }
            if (selected is SoundProposal idea)
            {
                c.Text(Fit(c, idea.Design, 640, 13), new(255, 437), 13, Theme.Focus);
                c.Text($"{idea.Category}   ·   {idea.Id}", new(255, 458), 12, Theme.TextDim);
            }
            else if (selected is CatalogSound sound)
            {
                c.Text(Fit(c, _error ?? $"{sound.Category}   ·   {sound.Name}   ·   {sound.Model}", 640, 13), new(255, 437), 13, Theme.Focus);
                c.Text(Fit(c, sound.Ids, 640, 12), new(255, 458), 12, Theme.TextDim);
            }
        }
        Ui.HintCentered(c, _editing ? "[Enter] 검색 마침       [Esc] 입력 닫기"
            : ShowingIdeas ? "[Tab] 목록       [F] 분류       [↑] [↓] 선택       [←] [→] 페이지"
            : "[Tab] 목록       [F] 분류       [↑] [↓] 선택       [←] [→] 페이지       [Enter] 재생 · 정지", 480, 502, 13, Theme.Text);
    }

    private static string Fit(UiCanvas c, string text, float width, float size)
    {
        if (c.MeasureText(text, size).X <= width) return text;
        while (text.Length > 0 && c.MeasureText(text + "…", size).X > width) text = text[..^1];
        return text + "…";
    }
}
