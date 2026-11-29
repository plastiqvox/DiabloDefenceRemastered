using System.Runtime.CompilerServices;
using DiabloDefenceRemastered.Loading;
using DiabloDefenceRemastered.Rendering;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;

namespace DiabloDefenceRemastered.UI;

/// <summary>철·황동 성물함 테와 별도 액체·유리 층. 수위가 바뀌어도 테와 반사는 그대로 남는다.</summary>
public static class ReliquaryOrbArt
{
    public const string FrameFile = "own/ui/orb-reliquary.png";
    private const int Size = 512;
    // 생성 원화 1254×1254의 구멍 중심·반경. 액체 가장자리는 금속 테 안으로 조금 겹친다.
    private static readonly Vector2 Center = new(620f / 1254f * Size, 620f / 1254f * Size);
    private const float Radius = 394f / 1254f * Size;
    private static readonly RectI Whole = new(0, 0, Size, Size);
    private static readonly ConditionalWeakTable<Texture2D, Layers> Cache = new();
    private sealed record Layers(Texture2D Health, Texture2D Mana, Texture2D Empty, Texture2D Glass);
    private static readonly Rgb BloodSurface = new(246, 116, 105);
    private static readonly Rgb ManaSurface = new(122, 210, 235);

    public static bool TryDraw(UiCanvas c, AppServices app, RectF box, bool mana, float ratio, float target, int tick)
    {
        if (app.Art is not ArtServices art || art.Store.Load(FrameFile) is not { } frame) return false;
        var layers = Cache.GetValue(frame, Bake);
        ratio = Math.Clamp(ratio, 0f, 1f);
        var dest = new RectF(box.X0 - 4f, box.Y0 - 4f, box.X1 + 4f, box.Y1 + 4f);
        var scale = dest.Height / Size;
        var center = dest.Min + Center * scale;
        var radius = Radius * scale;
        var full = mana ? layers.Mana : layers.Health;
        var line = Level(ratio);

        c.Disc(center + new Vector2(0f, 2f), radius + 8f, Rgb.Black, 0.45f);
        c.Texture(layers.Empty, Whole, dest, Rgb.White);
        Slice(full, line, Size, 1f);
        // 회복 예정량은 옅은 액체 층으로 표시해 현재 수위와 구분한다.
        if (target > ratio)
        {
            var pulse = 0.22f + 0.06f * MathF.Sin(tick * MathF.Tau / World.TicksPerSecond);
            Slice(full, Level(Math.Clamp(target, 0f, 1f)), line, pulse);
        }

        if (ratio is > 0f and < 1f)
        {
            var surface = dest.Y0 + line * scale;
            var dy = surface - center.Y;
            var half = MathF.Sqrt(MathF.Max(0f, radius * radius - dy * dy)) - 0.6f;
            if (half > 0f)
            {
                var color = mana ? ManaSurface : BloodSurface;
                c.Fill(new RectF(center.X - half, surface - 0.35f, center.X + half, surface + 0.35f), color, 0.8f);
                c.Fill(new RectF(center.X - half * 0.7f, surface + 0.6f, center.X + half * 0.7f, surface + 1.1f), color, 0.15f);
            }
        }

        c.Texture(layers.Glass, Whole, dest, Rgb.White);
        c.Texture(frame, new RectI(0, 0, frame.Width, frame.Height), dest, Rgb.White);
        return true;

        void Slice(Texture2D texture, int top, int bottom, float alpha)
        {
            if (bottom <= top) return;
            c.Texture(texture, new RectI(0, top, Size, bottom),
                new RectF(dest.X0, dest.Y0 + top * scale, dest.X1, dest.Y0 + bottom * scale), Rgb.White, alpha);
        }
    }

    private static int Level(float ratio) => (int)MathF.Round(Center.Y + Radius * (1f - 2f * ratio));

    private static Layers Bake(Texture2D frame)
    {
        var health = new Color[Size * Size];
        var mana = new Color[health.Length];
        var empty = new Color[health.Length];
        var glass = new Color[health.Length];
        for (var y = 0; y < Size; y++)
        for (var x = 0; x < Size; x++)
        {
            var nx = (x + 0.5f - Center.X) / Radius;
            var ny = (y + 0.5f - Center.Y) / Radius;
            var rr = nx * nx + ny * ny;
            var cover = Math.Clamp((1f - MathF.Sqrt(rr)) * Radius + 0.5f, 0f, 1f);
            if (cover <= 0f) continue;
            var z = MathF.Sqrt(MathF.Max(0f, 1f - rr));
            var well = MathF.Exp(-2.4f * (nx * nx + (ny - 0.25f) * (ny - 0.25f)));
            var mist = MathF.Sin(nx * 7f + ny * 5f + MathF.Sin(ny * 8f)) *
                       MathF.Sin(ny * 10f - nx * 3f) * 0.045f * z;
            var light = Math.Clamp(0.10f + 0.62f * z + 0.20f * well + mist, 0f, 1f);
            var rim = MathF.Pow(1f - z, 3f);
            var lower = MathF.Exp(-MathF.Pow((MathF.Sqrt(rr) - 0.87f) * 12f, 2f)) * MathF.Max(0f, ny);
            var i = y * Size + x;
            health[i] = Pixel(19f + 165f * light + 26f * lower, 4f + 20f * light, 9f + 28f * light, cover);
            mana[i] = Pixel(5f + 24f * light, 12f + 82f * light + 20f * lower, 27f + 151f * light, cover);
            empty[i] = Pixel(7f + 8f * z, 9f + 10f * z, 14f + 13f * z, cover);

            // 둥근 유리의 넓은 반사와 가장자리. 액체색과 분리해 빈 부분에도 유리가 남는다.
            var spot = MathF.Exp(-((nx + 0.34f) * (nx + 0.34f) / 0.075f +
                                  (ny + 0.48f) * (ny + 0.48f) / 0.025f));
            var sheen = MathF.Exp(-((nx + 0.48f) * (nx + 0.48f) / 0.035f +
                                   (ny + 0.08f) * (ny + 0.08f) / 0.40f));
            var fresnel = rim * (0.035f + 0.09f * MathF.Max(0f, -nx - ny));
            glass[i] = Pixel(205f, 221f, 231f, cover * Math.Clamp(spot * 0.43f + sheen * 0.08f + fresnel, 0f, 0.55f));
        }

        var result = new Layers(Make(health), Make(mana), Make(empty), Make(glass));
        // TextureStore가 액트·해상도 변경이나 종료로 원화를 내릴 때 파생 텍스처도 함께 내린다.
        frame.Disposing += (_, _) =>
        {
            result.Health.Dispose();
            result.Mana.Dispose();
            result.Empty.Dispose();
            result.Glass.Dispose();
        };
        return result;

        Texture2D Make(Color[] pixels)
        {
            var texture = new Texture2D(frame.GraphicsDevice, Size, Size);
            texture.SetData(pixels);
            return texture;
        }
    }

    private static Color Pixel(float r, float g, float b, float alpha) =>
        new((byte)Math.Clamp(r * alpha, 0f, 255f), (byte)Math.Clamp(g * alpha, 0f, 255f),
            (byte)Math.Clamp(b * alpha, 0f, 255f), (byte)Math.Clamp(255f * alpha, 0f, 255f));
}
