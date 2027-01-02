using DiabloDefenceRemastered.Core.Dev;
using DiabloDefenceRemastered.Rendering;
using DiabloDefenceRemastered.UI;

namespace DiabloDefenceRemastered.Scenes.Overlays;

/// <summary>
/// 치트 콘솔(2026-11-15 사용자 요청 "임시로 패턴보고 싶은데 치트키로 넘어가게", "`로 열려하는건? 퀘이크처럼") — 임시. 판에서 ` 로 열고 ` 나 Esc 로 닫는다.
/// 열린 동안 판은 멈춘다. 글자는 영문·숫자·띄어쓰기(<see cref="InputFrame.Typed"/>), Backspace 지우기, Enter 실행(Space 는 띄어쓰기만).
/// P 는 일시정지 대신 글자로 들어간다(Esc 는 Pause|Cancel 둘 다, P 는 Pause 만, Backspace 는 Cancel 만이라 셋을 가른다).
/// 명령은 <see cref="CheatCommands"/>. 방을 옮기거나 클리어하면 닫는다.
/// 2026-11-28: ↑/↓ 로 지난 명령 다시 불러오기(<see cref="PlayScene.ConsoleHistory"/>), Tab 자동 완성(명령 이름·<c>sight reset</c>·가진 무기 id·적 id — 후보가 여럿이면 기록 줄에 보임).
/// </summary>
public sealed class ConsoleOverlay(GameFlow flow, PlayScene play) : IScene
{
    public const int MaxLine = 40;
    public const int HistoryLines = 6;

    private SceneStack? _stack;
    private string _line = "";
    /// <summary>↑/↓ 기록 자리(−1 = 치던 줄)와 기록을 보기 전에 치던 줄.</summary>
    private int _recall = -1;
    private string _draft = "";
    /// <summary>지난 명령 기록 최대 수.</summary>
    public const int MaxHistory = 50;
    /// <summary>Tab 후보를 기록 줄에 보일 최대 수(2026-11-29 사용자 "후보가 길어서 잘리는데 아래 줄에 이어서" — 화면 폭에서 줄바꿈하므로 8 → 40).</summary>
    public const int MaxCandidates = 40;

    public bool PausesBelow => true;
    public bool DrawsBelow => true;
    public string Line => _line;

    public void Enter(SceneStack stack)
    {
        _stack = stack;
        flow.LogScene("Console");
        Input.ImeOff.Apply(flow.Log);   // 한글 입력기 상태여도 영문 자리로
    }

    public void Exit() { }

    public void FixedTick(in AppTick t, InputFrame input)
    {
        flow.Now = t;
        var pause = input.IsPressed(UiButtons.Pause);
        var cancel = input.IsPressed(UiButtons.Cancel);
        if (input.IsPressed(UiButtons.Console) || (pause && cancel))
        {
            _stack?.Pop();
            return;
        }
        if (cancel && _line.Length > 0) _line = _line[..^1];
        if (input.Typed.Length > 0) _line = (_line + input.Typed)[..Math.Min(MaxLine, _line.Length + input.Typed.Length)];
        if (input.IsPressed(UiButtons.Up)) Recall(-1);
        else if (input.IsPressed(UiButtons.Down)) Recall(+1);
        if (input.IsPressed(UiButtons.Minimap)) Complete();
        if (input.IsPressed(UiButtons.Confirm) && !input.IsPressed(UiButtons.Blink)) Submit();
    }

    /// <summary>↑/↓ 로 지난 명령(2026-11-28): 맨 처음 ↑ 는 가장 최근, ↓ 로 최근 쪽 — 끝을 넘으면 치던 줄로 돌아감. 지금 자리는 <see cref="RecallIndex"/>.</summary>
    public void Recall(int step)
    {
        var history = play.ConsoleHistory;
        if (history.Count == 0) return;
        if (_recall < 0)
        {
            if (step > 0) return;
            _draft = _line;
            _recall = history.Count;
        }
        _recall = Math.Clamp(_recall + step, 0, history.Count);
        if (_recall == history.Count)
        {
            _line = _draft;
            _recall = -1;
            return;
        }
        _line = history[_recall];
    }

    /// <summary>Tab 자동 완성(<see cref="CheatCommands.Complete"/>) — 후보가 여럿이면 기록 줄에 후보를 보여 줌.</summary>
    public void Complete()
    {
        var next = CheatCommands.Complete(_line, out var candidates, play.Session);
        if (next.Length <= MaxLine) _line = next;
        // 적 id 처럼 후보가 많으면 앞 MaxCandidates 개만(앞부분을 더 치면 좁혀진다) — 긴 줄은 Draw 가 화면 폭에서 줄바꿈
        if (candidates.Count > 1)
            play.ConsoleLog.Add(string.Join("  ", candidates.Take(MaxCandidates)) + (candidates.Count > MaxCandidates ? $"  … (+{candidates.Count - MaxCandidates})" : ""));
        _recall = -1;
    }

    private readonly List<(string Text, bool Input)> _visual = new(16);

    /// <summary>글자 폭 <paramref name="width"/> 안으로 띄어쓰기 자리에서 끊는다(띄어쓰기 없이 긴 낱말은 글자 단위로).</summary>
    private static IEnumerable<string> Wrap(Rendering.UiCanvas c, string text, float width, float size)
    {
        if (c.MeasureText(text, size).X <= width) { yield return text; yield break; }
        var line = "";
        foreach (var word in text.Split(' '))
        {
            var next = line.Length == 0 ? word : line + " " + word;
            if (c.MeasureText(next, size).X <= width) { line = next; continue; }
            if (line.Length > 0) yield return line.TrimEnd();
            line = word;
            while (line.Length > 1 && c.MeasureText(line, size).X > width)
            {
                var cut = line.Length - 1;
                while (cut > 1 && c.MeasureText(line[..cut], size).X > width) cut--;
                yield return line[..cut];
                line = line[cut..];
            }
        }
        if (line.TrimEnd().Length > 0) yield return line.TrimEnd();
    }

    /// <summary>↑/↓ 로 보고 있는 기록 자리(−1 = 치던 줄).</summary>
    public int RecallIndex => _recall;

    /// <summary>지금 줄을 실행(시험용으로 공개).</summary>
    public void Submit(string? line = null)
    {
        line ??= _line;
        _line = "";
        _recall = -1;
        if (line.Trim().Length == 0) return;
        // 지난 명령 기록(같은 명령이 연달아면 한 번만, 최대 MaxHistory)
        var history = play.ConsoleHistory;
        if (history.Count == 0 || history[^1] != line.Trim()) history.Add(line.Trim());
        if (history.Count > MaxHistory) history.RemoveAt(0);
        // shards N(2026-11-15 영구 성장 시험용): 저장 파일 재화에 바로 더함 — 판 상태가 아니라 저장이라 여기서
        var words = line.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        CheatResult result;
        var closeAfterRenderCommand = false;
        if (words[0].Equals("shards", StringComparison.OrdinalIgnoreCase))
        {
            var n = words.Length > 1 && int.TryParse(words[1], out var v) && v > 0 ? v : 100;
            flow.App.Save.AddMetaShards(n);
            result = new CheatResult($"어둠 파편 +{n} (보유 {flow.App.Save.MetaShards})");
        }
        // 그림 명령은 콘솔을 닫아 결과가 바로 보이게 한다.
        else if (RunPortal(play, line) is { } message)
        {
            result = new CheatResult(message);
            closeAfterRenderCommand = true;
        }
        else result = CheatCommands.Run(play.Session, line);
        play.ConsoleLog.Add("> " + line.Trim());
        if (result.Message.Length > 0) play.ConsoleLog.Add(result.Message);
        flow.Log.Info($"CHEAT \"{line.Trim()}\" → {result.Message}");
        if (result.WarpTo is { } index)
        {
            _stack?.Pop();
            play.CheatWarp(index, result.ShopReward);
        }
        else if (line.Trim().Equals("clear", StringComparison.OrdinalIgnoreCase) && result.Message == "방 클리어") _stack?.Pop();
        else if (closeAfterRenderCommand) _stack?.Pop();
        // pause·step(2026-12-03): 콘솔을 닫아야 멈춘 화면·한 틱 진행이 보인다
        else if (words[0].ToLowerInvariant() is "pause" or "step") _stack?.Pop();
    }

    /// <summary>
    /// 그림 쪽 명령이면 처리해 결과 문구, 아니면 null(콘솔 창·<c>--cheat</c> 가 같이 씀): <c>portal [open|close] [red]</c> — 시험 포탈,
    /// <c>perf [on|off|gpu]</c>(<c>fps</c> 도 같음) — 성능 표시(<c>gpu</c> 는 그리기 단계별 시간), <c>fog [on|off]</c> — 바닥 안개 전환, <c>view [ao|light|normal|ground|height|marks|off]</c> — 디버그 화면, <c>reload room</c> — 방 메시 다시 읽기.
    /// </summary>
    public static string? RunPortal(PlayScene play, string line)
    {
        var words = line.Trim().ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words is ["perf" or "fps", ..])
        {
            if (words is not ([_] or [_, "on" or "off" or "gpu"])) return "perf [on|off|gpu] — FPS·CPU·GPU·VRAM 표시, gpu 는 그리기 단계별 GPU 시간";
            if (words is [_, "gpu"])
            {
                play.ShowStages = !play.ShowStages;
                play.ShowPerf |= play.ShowStages;
                return play.ShowStages ? "단계별 GPU 시간 켬" : "단계별 GPU 시간 끔";
            }
            play.ShowPerf = words.Length == 1 ? !play.ShowPerf : words[1] == "on";
            play.ShowStages &= play.ShowPerf;
            return play.ShowPerf ? "성능 표시 켬" : "성능 표시 끔";
        }
        if (words is ["fog", ..])
        {
            if (words is not (["fog"] or ["fog", "on" or "off"])) return "fog [on|off] — 바닥 안개 전환";
            return play.Renderer?.DebugGroundFog(words.Length == 1 ? null : words[1] == "on") ?? "그림이 없는 판이다";
        }
        if (words is ["reload", ..])
            return words.Length > 1 && words[1] == "room" ? play.Renderer?.DebugReloadRoom() ?? "그림이 없는 판이다" : "reload room — 방 메시·질감·횃불 자리 다시 읽기";
        if (words.Length > 0 && words[0] == "view") return play.Renderer?.DebugView(words.Length > 1 ? words[1] : null) ?? "그림이 없는 판이다";
        if (words.Length == 0 || words[0] != "portal") return null;
        return play.Renderer?.DebugPortal(words.Contains("close") ? "close" : "open", words.Contains("red")) ?? "그림이 없는 판이다";
    }

    public void Draw(RenderContext rc, float alpha)
    {
        if (flow.Canvas is not { } c) return;
        c.Begin(rc);
        const float top = 0f, height = 150f, x = 16f;
        c.Fill(new RectF(0, top, Theme.Width, top + height), Theme.Black, 0.82f);
        c.Fill(new RectF(0, top + height - 2, Theme.Width, top + height), Theme.DarkRed, 1f);
        // 기록 줄은 화면 폭에서 줄바꿈해 아래 줄로 잇고(2026-11-29 — 긴 후보 목록이 잘렸다), 보이는 줄 수는 그대로 마지막 HistoryLines 줄
        var log = play.ConsoleLog;
        _visual.Clear();
        for (var i = Math.Max(0, log.Count - HistoryLines); i < log.Count; i++)
            foreach (var part in Wrap(c, log[i], Theme.Width - 2f * x, Theme.BodyText)) _visual.Add((part, log[i].StartsWith('>')));
        var y = top + 10f;
        for (var i = Math.Max(0, _visual.Count - HistoryLines); i < _visual.Count; i++)
        {
            c.Text(_visual[i].Text, new Vector2(x, y), Theme.BodyText, _visual[i].Input ? Theme.TextDim : Theme.Text);
            y += 18f;
        }
        var caret = (flow.Now.Value / 30) % 2 == 0 ? "_" : " ";
        c.Text("> " + _line + caret, new Vector2(x, top + height - 26f), Theme.BodyText, Theme.Gold);
        c.End();
    }
}
