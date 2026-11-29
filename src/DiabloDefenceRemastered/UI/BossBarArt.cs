using System.Runtime.CompilerServices;
using DiabloDefenceRemastered.Loading;
using DiabloDefenceRemastered.Rendering;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;

namespace DiabloDefenceRemastered.UI;

/// <summary>
/// 구슬과 같은 철·백랍·낡은 황동의 보스 체력바 틀. <c>own/ui/boss-bar-reliquary.png</c>의 유효 영역을
/// 왼쪽 끝 / 늘어나는 가운데 / 오른쪽 끝 세 조각으로 그린다. 그림의 홈(<see cref="Channel"/>)이 화면의 막대 자리에 맞도록 배율 = 막대 높이 ÷ 홈 높이.
/// 홈은 투명이라 채움·피해 꼬리·음영은 <c>Hud</c> 가 먼저 그리고 틀을 위에 얹는다. 그림이 없으면 코드 테로 되돌아간다.
/// 원화는 imagegen으로 제작했다. 투명 여백은 제외하며, 이름과 다음 줄 간격도 실제 틀 높이에 맞춘다.
/// </summary>
public static class BossBarArt
{
    public const string FrameFile = "own/ui/boss-bar-reliquary.png";
    /// <summary>1983×793 원화의 틀과 투명 홈. 원본은 자르지 않고 등록 좌표로만 읽는다.</summary>
    public static readonly RectI Bounds = new(37, 341, 1946, 464);
    public static readonly RectI Channel = new(178, 380, 1805, 427);
    public const float Above = 39f / 47f, Below = 37f / 47f;
    /// <summary>가로로 늘려도 되는 고른 띠(이 밖은 장식 — 늘리지 않음).</summary>
    private const int StretchX0 = 320, StretchX1 = 1663;
    private const int LayerWidth = 2048, LayerHeight = 96;
    private static readonly RectI Whole = new(0, 0, LayerWidth, LayerHeight);
    private static readonly ConditionalWeakTable<Texture2D, Layers> Cache = new();
    private sealed record Layers(Texture2D Blood, Texture2D Trail, Texture2D Empty, Texture2D Glass);

    public static Texture2D? Frame(AppServices app) => app.Art is ArtServices art ? art.Store.Load(FrameFile) : null;

    /// <summary>막대 <paramref name="bar"/>(가상 좌표 — 채움이 그려진 홈 자리)에 틀을 맞춰 그린다.</summary>
    public static void Draw(UiCanvas c, Texture2D frame, RectF bar, float alpha = 1f)
    {
        var s = bar.Height / Channel.Height;
        var top = bar.Y0 - (Channel.Y0 - Bounds.Y0) * s;
        var bottom = top + Bounds.Height * s;
        var left = bar.X0 - (Channel.X0 - Bounds.X0) * s;
        var right = bar.X1 + (Bounds.X1 - Channel.X1) * s;
        var leftEnd = bar.X0 + (StretchX0 - Channel.X0) * s;
        var rightStart = bar.X1 - (Channel.X1 - StretchX1) * s;
        if (rightStart < leftEnd) rightStart = leftEnd = (bar.X0 + bar.X1) / 2f;   // 아주 짧은 막대 — 가운데 없이 두 끝만
        c.Texture(frame, new RectI(Bounds.X0, Bounds.Y0, StretchX0, Bounds.Y1), new RectF(left, top, leftEnd, bottom), Rgb.White, alpha);
        if (rightStart > leftEnd)
            c.Texture(frame, new RectI(StretchX0, Bounds.Y0, StretchX1, Bounds.Y1), new RectF(leftEnd, top, rightStart, bottom), Rgb.White, alpha);
        c.Texture(frame, new RectI(StretchX1, Bounds.Y0, Bounds.X1, Bounds.Y1), new RectF(rightStart, top, right, bottom), Rgb.White, alpha);
    }

    /// <summary>구슬과 같은 깊은 빈 유리 홈. 액체가 줄어도 명암 위치는 고정한다.</summary>
    public static void Well(UiCanvas c, Texture2D frame, RectF bar) =>
        c.Texture(Cache.GetValue(frame, Bake).Empty, Whole, bar, Rgb.White);

    /// <summary>혈액과 피격 잔량을 같은 입체 명암으로 그린다. 전체 홈의 층을 잘라 채워 광원이 늘어나거나 이동하지 않는다.</summary>
    public static void Liquid(UiCanvas c, Texture2D? frame, RectF bar, float start, float end, bool trail = false, float alpha = 1f)
    {
        if (end <= start) return;
        if (frame is not null)
        {
            var layers = Cache.GetValue(frame, Bake);
            var x0 = Math.Clamp((int)MathF.Round((start - bar.X0) / bar.Width * LayerWidth), 0, LayerWidth - 1);
            var x1 = Math.Clamp((int)MathF.Round((end - bar.X0) / bar.Width * LayerWidth), x0 + 1, LayerWidth);
            c.Texture(trail ? layers.Trail : layers.Blood, new RectI(x0, 0, x1, LayerHeight),
                new RectF(start, bar.Y0, end, bar.Y1), Rgb.White, alpha);
            return;
        }
        // 틀 원화를 못 읽는 문맥에서는 기존 세로 그라데이션을 사용한다.
        var bands = Math.Max(8, (int)MathF.Ceiling(bar.Height * 2f));
        for (var i = 0; i < bands; i++)
        {
            var t = (i + 0.5f) / bands;
            var light = MathF.Pow(MathF.Sin(t * MathF.PI), 0.65f);
            var color = trail
                ? new Rgb((byte)(60f + 151f * light), (byte)(28f + 129f * light), (byte)(9f + 70f * light))
                : new Rgb((byte)(63f + 104f * light), (byte)(12f + 24f * light), (byte)(21f + 27f * light));
            c.Fill(new RectF(start, bar.Y0 + bar.Height * i / bands, end, bar.Y0 + bar.Height * (i + 1) / bands), color, alpha);
        }
    }

    /// <summary>
    /// 홈 전체의 넓고 부드러운 유리 반사. 채움 위, 금속 틀 아래에 그린다.
    /// </summary>
    public static void Glass(UiCanvas c, Texture2D frame, RectF bar) =>
        c.Texture(Cache.GetValue(frame, Bake).Glass, Whole, bar, Rgb.White);

    private static Layers Bake(Texture2D frame)
    {
        var blood = new Color[LayerWidth * LayerHeight];
        var trail = new Color[blood.Length];
        var empty = new Color[blood.Length];
        var glass = new Color[blood.Length];
        for (var y = 0; y < LayerHeight; y++)
        for (var x = 0; x < LayerWidth; x++)
        {
            var u = (x + 0.5f) / LayerWidth;
            var v = (y + 0.5f) / LayerHeight;
            var ny = v * 2f - 1f;
            var z = MathF.Sqrt(MathF.Max(0f, 1f - ny * ny));
            var edge = 0.64f + 0.36f * Math.Clamp(MathF.Min(u, 1f - u) / 0.035f, 0f, 1f);
            var well = MathF.Exp(-((u - 0.38f) * (u - 0.38f) / 0.16f + (v - 0.59f) * (v - 0.59f) / 0.13f));
            var mist = MathF.Sin(u * 23f + v * 7f + MathF.Sin(u * 13f)) * MathF.Sin(v * 12f - u * 9f) * 0.035f * z;
            var light = Math.Clamp((0.08f + 0.63f * z + 0.23f * well + mist) * edge, 0f, 1f);
            var lower = MathF.Exp(-MathF.Pow((v - 0.86f) * 16f, 2f)) * z;
            var i = y * LayerWidth + x;
            blood[i] = Pixel(18f + 171f * light + 28f * lower, 3f + 22f * light, 8f + 29f * light, 1f);
            trail[i] = Pixel(36f + 193f * light + 16f * lower, 15f + 143f * light, 4f + 57f * light, 1f);
            empty[i] = Pixel(5f + 8f * z * edge, 6f + 9f * z * edge, 10f + 14f * z * edge, 1f);

            // 왼쪽 위에 넓은 반사를 모아, 가느다란 흰 선처럼 평평한 광택이 되지 않게 한다.
            var spot = MathF.Exp(-((u - 0.17f) * (u - 0.17f) / 0.008f + (v - 0.25f) * (v - 0.25f) / 0.018f));
            var sheen = MathF.Exp(-((u - 0.30f) * (u - 0.30f) / 0.20f + (v - 0.34f) * (v - 0.34f) / 0.07f));
            glass[i] = Pixel(205f, 221f, 231f, Math.Clamp(spot * 0.43f + sheen * 0.055f, 0f, 0.48f));
        }

        var result = new Layers(Make(blood), Make(trail), Make(empty), Make(glass));
        frame.Disposing += (_, _) =>
        {
            result.Blood.Dispose();
            result.Trail.Dispose();
            result.Empty.Dispose();
            result.Glass.Dispose();
        };
        return result;

        Texture2D Make(Color[] pixels)
        {
            var texture = new Texture2D(frame.GraphicsDevice, LayerWidth, LayerHeight);
            texture.SetData(pixels);
            return texture;
        }
    }

    private static Color Pixel(float r, float g, float b, float alpha) =>
        new((byte)Math.Clamp(r * alpha, 0f, 255f), (byte)Math.Clamp(g * alpha, 0f, 255f),
            (byte)Math.Clamp(b * alpha, 0f, 255f), (byte)Math.Clamp(255f * alpha, 0f, 255f));
}
