using DiabloDefenceRemastered.Loading;
using DiabloDefenceRemastered.Rendering;
using Microsoft.Xna.Framework.Graphics;

namespace DiabloDefenceRemastered.UI;

/// <summary>
/// 보스 체력바 틀(2026-11-28 사용자 "그 틀을 그래픽 에셋으로 — 가로형 유지, 유리관 느낌, 고딕 장식"): <c>own/ui/boss-bar-frame.png</c>(2048×192)를
/// 왼쪽 끝 / 늘어나는 가운데 / 오른쪽 끝 세 조각으로 그린다. 그림의 홈(<see cref="Channel"/>)이 화면의 막대 자리에 맞도록 배율 = 막대 높이 ÷ 홈 높이.
/// 홈은 투명이라 채움·피해 꼬리·유리관 음영은 <c>Hud</c> 가 먼저 그리고 틀을 위에 얹는다. 그림이 없으면 false(코드 테로 되돌아감).
/// 그림은 <c>OwnAssets/ui/boss-bar-frame.ps1</c> 이 그린다 — 홈 좌표만 지키면 다른 그림(생성 원화)으로 바꿔 끼울 수 있다.
/// </summary>
public static class BossBarArt
{
    public const string FrameFile = "own/ui/boss-bar-frame.png";
    /// <summary>그림 안 투명 홈(x 208..1840, y 72..120).</summary>
    public static readonly RectI Channel = new(208, 72, 1840, 120);
    /// <summary>가로로 늘려도 되는 고른 띠(이 밖은 장식 — 늘리지 않음).</summary>
    private const int StretchX0 = 440, StretchX1 = 1608;

    public static Texture2D? Frame(AppServices app) => app.Art is ArtServices art ? art.Store.Load(FrameFile) : null;

    /// <summary>막대 <paramref name="bar"/>(가상 좌표 — 채움이 그려진 홈 자리)에 틀을 맞춰 그린다.</summary>
    public static void Draw(UiCanvas c, Texture2D frame, RectF bar, float alpha = 1f)
    {
        var s = bar.Height / Channel.Height;
        var top = bar.Y0 - Channel.Y0 * s;
        var bottom = top + frame.Height * s;
        var left = bar.X0 - Channel.X0 * s;
        var right = bar.X1 + (frame.Width - Channel.X1) * s;
        var leftEnd = bar.X0 + (StretchX0 - Channel.X0) * s;
        var rightStart = bar.X1 - (Channel.X1 - StretchX1) * s;
        if (rightStart < leftEnd) rightStart = leftEnd = (bar.X0 + bar.X1) / 2f;   // 아주 짧은 막대 — 가운데 없이 두 끝만
        c.Texture(frame, new RectI(0, 0, StretchX0, frame.Height), new RectF(left, top, leftEnd, bottom), Rgb.White, alpha);
        if (rightStart > leftEnd)
            c.Texture(frame, new RectI(StretchX0, 0, StretchX1, frame.Height), new RectF(leftEnd, top, rightStart, bottom), Rgb.White, alpha);
        c.Texture(frame, new RectI(StretchX1, 0, frame.Width, frame.Height), new RectF(rightStart, top, right, bottom), Rgb.White, alpha);
    }

    /// <summary>
    /// 유리관 음영(홈 전체 — 채움 위, 틀 아래): 위아래 가장자리를 어둡게 하고 가운데 위쪽에 가는 반사광, 아래쪽에 옅은 되비침 — 원통 유리 안의 액체처럼.
    /// </summary>
    public static void Glass(UiCanvas c, RectF bar)
    {
        var h = bar.Height;
        Band(c, bar, 0f, 0.18f, Theme.Black, 0.45f);
        Band(c, bar, 0.18f, 0.3f, Theme.Black, 0.15f);
        Band(c, bar, 0.24f, 0.36f, Rgb.White, 0.32f);   // 반사광 줄
        Band(c, bar, 0.36f, 0.44f, Rgb.White, 0.1f);
        Band(c, bar, 0.72f, 1f, Theme.Black, 0.35f);
        Band(c, bar, 0.82f, 0.88f, Rgb.White, 0.08f);   // 아래 되비침
        if (h >= 8f) c.Fill(new RectF(bar.X0 + h * 0.6f, bar.Y0 + h * 0.26f, bar.X0 + h * 2.4f, bar.Y0 + h * 0.34f), Rgb.White, 0.35f);   // 왼쪽 끝 짧은 하이라이트
    }

    private static void Band(UiCanvas c, RectF r, float t0, float t1, Rgb color, float alpha) =>
        c.Fill(new RectF(r.X0, r.Y0 + r.Height * t0, r.X1, r.Y0 + r.Height * t1), color, alpha);
}
