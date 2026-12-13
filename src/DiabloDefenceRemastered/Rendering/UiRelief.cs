using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>구슬의 묵은 황동과 같은 계열의 홈·모서리 장식. 작은 칸은 한 장, 큰 판은 모서리를 보존한 아홉 조각으로 그린다.</summary>
internal static class UiRelief
{
    private const int PanelSize = 320, SlotSize = 128, Cap = 32;
    private const int Width = PanelSize + SlotSize;

    public static Texture2D Bake(GraphicsDevice device)
    {
        var pixels = new Color[Width * PanelSize];
        for (var y = 0; y < PanelSize; y++)
        for (var x = 0; x < Width; x++)
        {
            var panel = x < PanelSize;
            var size = panel ? PanelSize : SlotSize;
            if (!panel && y >= size * 2) continue;
            var u = panel ? x : x - PanelSize;
            var v = y % size;
            var dx = Math.Min(u, size - 1 - u);
            var dy = Math.Min(v, size - 1 - v);
            var d = Math.Min(dx, dy);
            var grain = StableHash.ToUnit(StableHash.Of((uint)x, (uint)y)) - 0.5f;
            var bevel = (dy <= dx ? v : u) < size / 2 ? 1f : 0.68f;
            var gold = d switch
            {
                0 => 0.08f, 1 => 0.25f, 2 => 0.90f, 3 => 0.72f, 4 => 0.38f, 5 => 0.17f,
                6 => 0.08f, 7 => 0.42f, 8 => 0.27f, _ => 0f,
            };
            // 첨두 아치의 사선과 모서리에 박힌 작은 마름모 머리못
            var cut = dx + dy;
            if (cut < 11) gold = 0.06f;
            else if (cut < 18) gold = cut switch { 11 or 15 => 0.96f, 12 or 13 => 0.54f, _ => 0.14f };
            if (panel && d >= 8 && cut < 42)
            {
                var stud = Math.Abs(dx - 14) + Math.Abs(dy - 14);
                if (stud <= 6) gold = stud switch { 6 => 0.08f, 5 => 0.58f, 4 => 0.17f, _ => dy < 14 ? 1f : 0.48f };
                else if (cut is 36 or 37) gold = 0.38f;
            }
            Color color;
            if (gold > 0f)
            {
                var k = gold * (bevel + grain * 0.36f);
                color = new Color(k * 0.91f, k * 0.73f, k * 0.46f);
            }
            else
            {
                var edge = Math.Clamp((d - 9f) / 20f, 0f, 1f);
                var tone = (panel ? 15f + 11f * (1f - v / (float)size) : 17f + 8f * v / size) * (0.45f + 0.55f * edge);
                tone += grain * (panel ? 4f : 8f);
                if (!panel && y >= size)
                {
                    // 빈 슬롯 안에만 얕은 각인. 아이콘 위에는 남지 않는다.
                    var a = MathF.Abs(u - 63.5f);
                    var b = MathF.Abs(v - 63.5f);
                    var diamond = a * 1.35f + b;
                    if (Math.Abs(diamond - 18f) < 1.7f || diamond < 7f || (a < 1.5f && b < 27f)) tone += 22f;
                    else if (Math.Abs(diamond - 21f) < 1.5f) tone -= 9f;
                }
                color = new Color(tone / 255f, tone * 0.86f / 255f, tone * 0.76f / 255f);
            }
            pixels[y * Width + x] = color;
        }
        var texture = new Texture2D(device, Width, PanelSize);
        texture.SetData(pixels);
        return texture;
    }

    public static void Slot(UiCanvas c, RectF box, bool empty, float alpha)
    {
        if (c.Relief is not { } texture)
        {
            c.Fill(box, new Rgb(24, 20, 17), alpha);
            return;
        }
        var y = empty ? SlotSize : 0;
        c.Texture(texture, new RectI(PanelSize, y, Width, y + SlotSize), box, Rgb.White, alpha);
    }

    public static void Panel(UiCanvas c, RectF r, float alpha)
    {
        if (c.Relief is not { } texture)
        {
            c.Fill(r, new Rgb(24, 20, 17), alpha);
            return;
        }
        var cap = MathF.Min(13f, MathF.Min(r.Width, r.Height) * 0.45f);
        ReadOnlySpan<float> x = [r.X0, r.X0 + cap, r.X1 - cap, r.X1];
        ReadOnlySpan<float> y = [r.Y0, r.Y0 + cap, r.Y1 - cap, r.Y1];
        ReadOnlySpan<int> src = [0, Cap, PanelSize - Cap, PanelSize];
        for (var j = 0; j < 3; j++)
        for (var i = 0; i < 3; i++)
            c.Texture(texture, new RectI(src[i], src[j], src[i + 1], src[j + 1]),
                new RectF(x[i], y[j], x[i + 1], y[j + 1]), Rgb.White, alpha);
    }
}
