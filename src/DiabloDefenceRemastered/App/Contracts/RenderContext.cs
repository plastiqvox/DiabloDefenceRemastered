using Microsoft.Xna.Framework.Graphics;
using Point = Microsoft.Xna.Framework.Point;

namespace DiabloDefenceRemastered.App.Contracts;

/// <summary>
/// 씬이 그릴 때 받는 것 (설계서 7·8). 가상 해상도 960×540, 결과는 PresentRT 에 모은다.
/// 화면 → 월드 변환(창 좌표 → 레터박스 → 가상 960×540 → 월드)은 <see cref="ScreenToWorld"/> 하나다 — 구현은 WP5, 사용은 WP6(마우스 이동).
/// </summary>
public abstract class RenderContext(GraphicsDevice device, SpriteBatch batch)
{
    public static readonly Point VirtualSize = new(960, 540);

    public GraphicsDevice Device { get; } = device;
    public SpriteBatch Batch { get; } = batch;

    /// <summary>PresentRT 크기(--window 가 있으면 그 크기로 고정, 7.1).</summary>
    public Point PresentSize { get; set; } = VirtualSize;

    public AppTick AppTick { get; set; }

    /// <summary>구역을 넘는 동안의 장(<c>PERF_CROSS</c>). 로딩 화면도 재야 해서 씬이 아니라 여기 둔다.</summary>
    public Core.Dev.PerfCrossing Crossing { get; } = new();

    /// <summary>GPU 시간과 그래픽 메모리(콘솔 <c>perf</c>·방별 성능 기록).</summary>
    public Rendering.GpuProbe? Gpu { get; set; }

    // 직전 화면 표시 뒤부터 지금까지의 Update 합과 이번 Draw의 시작 시각, 직전 화면을 표시하며 기다린 시간.
    // 직전 측정 뒤에 남아 있던 그리기 시간과, 화면을 표시한 뒤 첫 Update까지(창 이벤트·뒤에서 읽은 그림 올리기)의 시간.
    internal double UpdateMs { get; set; }
    internal long DrawStart { get; set; }
    internal double PreviousPresentMs { get; set; }
    internal long Measured { get; set; }
    internal double PreviousRestMs { get; set; }
    internal long Presented { get; set; }
    internal double BetweenMs { get; set; }

    /// <summary>캡처 프레임(alpha = 1, 커서 그리지 않음).</summary>
    public bool Capturing { get; set; }

    /// <summary>창 좌표 → 월드 좌표(마지막으로 그린 카메라 기준).</summary>
    public abstract Vector2 ScreenToWorld(Point screen);
}
