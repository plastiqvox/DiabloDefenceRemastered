using DiabloDefenceRemastered.Loading;
using DiabloDefenceRemastered.Rendering;

namespace DiabloDefenceRemastered.UI;

/// <summary>로딩과 결과 화면에서 같은 원화 좌표에 촛불을 밝힌다.</summary>
internal static class OssuaryBackdrop
{
    internal const string File = "own/ui/ossuary-vigil.png";

    public static void Draw(UiCanvas c, AppServices app, float seconds)
    {
        c.Fill(Ui.Screen, new Rgb(12, 10, 10));
        if (app.Art is ArtServices art && art.Store.Load(File) is { } bg)
        {
            var scale = MathF.Max(Theme.Width / bg.Width, Theme.Height / bg.Height);
            var w = bg.Width * scale / 2;
            var h = bg.Height * scale / 2;
            var dest = new RectF(480 - w, 270 - h, 480 + w, 270 + h);
            c.Texture(bg, new RectI(0, 0, bg.Width, bg.Height), dest, Rgb.White);
            if (app.Render is GameRenderContext render)
                Candlelight(c, render, dest.Min, scale, seconds);
        }
    }

    // ossuary-vigil.png 원화의 촛불 위치. 글자와 메달은 밝기가 변하지 않도록 배경에만 그린다.
    private static void Candlelight(UiCanvas c, GameRenderContext render, Vector2 origin, float scale, float seconds)
    {
        ReadOnlySpan<Vector2> flames = [new(279, 341), new(18, 657), new(220, 759), new(256, 772),
            new(1357, 751), new(1397, 686), new(1417, 721), new(1445, 582), new(1472, 493), new(1493, 636)];
        var light = render.Primitives.Light;
        var source = new RectI(0, 0, light.Width, light.Height);
        for (var i = 0; i < flames.Length; i++)
        {
            var at = origin + flames[i] * scale;
            var pulse = 0.78f + 0.15f * MathF.Sin(seconds * 4.7f + i * 2.1f) + 0.07f * MathF.Sin(seconds * 11 + i);
            var r = (i == 0 ? 68 : 44) * scale * pulse;
            c.Texture(light, source, new RectF(at.X - r, at.Y - r, at.X + r, at.Y + r), new Rgb(255, 159, 65), 0.21f * pulse);
        }
    }
}
