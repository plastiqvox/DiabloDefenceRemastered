using System.Diagnostics;

namespace DiabloDefenceRemastered.Loading;

/// <summary>
/// 나눠 읽는 미리 읽기 작업(2026-11-23 로딩 화면 — <see cref="ArtServices.BeginPreload"/>). 단계 = 그림 하나·맵 하나·마무리(내리기·로그).
/// 앞으로 읽을 파일을 <see cref="Lookahead"/> 개까지 작업 스레드에서 미리 풀어(<see cref="TextureStore.Prefetch"/>) 주 스레드는 GPU 올리기만 하게 한다.
/// 미리 푸는 양을 묶는 까닭: 4배 페이지 한 장이 풀면 최대 64MB 라 한꺼번에 풀면 메모리가 액트 전체(수 GB)만큼 찬다.
/// </summary>
public sealed class PreloadJob(TextureStore store, IReadOnlyList<(string Rel, Rgb? Key)> files, IReadOnlyList<Action> steps)
{
    public static readonly int Lookahead = Math.Clamp(Environment.ProcessorCount, 2, 16);

    private int _next;
    private int _fetched;

    public int Total => steps.Count;
    public int Done => _next;
    public float Progress => steps.Count == 0 ? 1f : (float)_next / steps.Count;
    public bool Finished => _next >= steps.Count;

    /// <summary><paramref name="budget"/> 동안(적어도 한 단계) 읽는다. 끝났으면 참.</summary>
    public bool Step(TimeSpan budget)
    {
        var clock = Stopwatch.StartNew();
        while (!Finished)
        {
            while (_fetched < files.Count && store.PendingCount < Lookahead)
            {
                var (rel, key) = files[_fetched++];
                store.Prefetch(rel, key);
            }
            steps[_next++]();
            if (clock.Elapsed >= budget) break;
        }
        return Finished;
    }

    public void RunToEnd() => Step(TimeSpan.MaxValue);
}
