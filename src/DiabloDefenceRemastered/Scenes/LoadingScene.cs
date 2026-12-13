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
        if (flow.App.Art is ArtServices art) LoadingArt.Prefetch(art.Store);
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
        LoadingArt.Draw(c, flow.App, job.Progress, flow.Now.Value / 60d);
        c.End();
    }
}
