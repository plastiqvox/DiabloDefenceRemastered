using DiabloDefenceRemastered.Loading;
using DiabloDefenceRemastered.UI;

namespace DiabloDefenceRemastered.Scenes;

/// <summary>
/// 로딩 화면(2026-11-23 — 4배 리마스터 그림으로 액트 미리 읽기가 길어짐): <see cref="PreloadJob"/> 을 앱 틱마다 <see cref="Budget"/> 만큼 읽고 진행 막대를 그린다.
/// 끝나면 <paramref name="next"/> 가 있으면 그 씬으로 바꾸고(시작), 없으면 내려와 <paramref name="then"/> 을 부른다(판 위 — 아래 씬은 멈추고 그리지 않음).
/// 자동 조작·캡처·끝 시각이 있는 실행은 화면 없이 한 번에 읽는다(<see cref="Instant"/> — 앱 틱이 밀리면 캡처 시각·로그가 달라짐).
/// </summary>
public sealed class LoadingScene(GameFlow flow, PreloadJob job, IScene? next = null, Action? then = null) : IScene
{
    /// <summary>앱 틱 하나에 읽는 시간(그 사이에 화면을 다시 그림).</summary>
    public static readonly TimeSpan Budget = TimeSpan.FromMilliseconds(30);

    private SceneStack? _stack;
    private bool _done;

    public bool PausesBelow => true;
    public bool DrawsBelow => false;

    /// <summary>로딩 화면 없이 바로 읽을 실행인가.</summary>
    public static bool Instant(AppServices app) => app.Options.InstantLoad;

    /// <summary>
    /// 판 위에서 읽기: 읽을 것이 없거나 바로 읽는 실행이면 지금 <paramref name="then"/>, 아니면 로딩 화면을 올리고 끝난 뒤.
    /// </summary>
    public static void Run(GameFlow flow, SceneStack? stack, PreloadJob? job, Action then)
    {
        if (job is null) { then(); return; }
        if (stack is null || Instant(flow.App)) { job.RunToEnd(); then(); return; }
        stack.Push(new LoadingScene(flow, job, then: then));
    }

    public void Enter(SceneStack stack)
    {
        _stack = stack;
        flow.LogScene("Loading");
    }

    public void Exit() { }

    public void FixedTick(in AppTick t, InputFrame input)
    {
        flow.Now = t;
        if (_done || !job.Step(Budget)) return;
        _done = true;
        if (next is not null) _stack?.Replace(next);
        else
        {
            _stack?.Pop();
            then?.Invoke();
        }
    }

    public void Draw(RenderContext rc, float alpha)
    {
        if (flow.Canvas is not { } c) return;
        c.Begin(rc);
        c.Fill(new RectF(0, 0, Theme.Width, Theme.Height), Theme.Black, 1f);
        var y = Theme.Height / 2;
        Ui.Centered(c, "불러오는 중", Theme.Width / 2, y - 40, Theme.MenuText, Theme.Gold);
        var bar = new RectF(Theme.Width / 2 - 160, y, Theme.Width / 2 + 160, y + 10);
        c.Fill(new RectF(bar.X0 - 1, bar.Y0 - 1, bar.X1 + 1, bar.Y1 + 1), Theme.PanelEdge, 1f);
        Ui.Bar(c, bar, job.Progress, Theme.Gold, Theme.Panel);
        Ui.Centered(c, $"{(int)(job.Progress * 100)}%", Theme.Width / 2, y + 18, Theme.SmallText, Theme.TextDim);
        c.End();
    }
}
