using System.Runtime.CompilerServices;
using DiabloDefenceRemastered.Rendering;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;

namespace DiabloDefenceRemastered.UI;

public enum MinimapSymbol { Dot, Player, Chest, Lantern, Merchant, Stairs, Door, Book, Potion, Shrine, Shards, Boss, Elite }

/// <summary>
/// 미니맵 전용 실루엣. 작은 물체 그림을 줄이는 대신 굵은 형태·빈 공간을 쓰고, 검은 외곽선으로 벽 선과 구분한다.
/// 기기마다 4배 아틀라스를 한 번만 구워 FHD·QHD·4K 모두 같은 가상 크기로 그린다.
/// </summary>
public static class MinimapIconArt
{
    private const int Cell = 56;
    private const int Supersample = 4;
    private static readonly MinimapSymbol[] Symbols = Enum.GetValues<MinimapSymbol>();
    private static readonly ConditionalWeakTable<GraphicsDevice, Texture2D> Atlases = new();

    internal static void Prepare(GraphicsDevice device) => Atlases.GetValue(device, Bake);

    public static void Draw(UiCanvas c, RenderContext rc, MinimapSymbol symbol, Vector2 at, float size, Rgb color, Vector2 playerFacing = default)
    {
        if (symbol == MinimapSymbol.Dot)
        {
            c.Disc(at, size / 2 + 0.7f, Rgb.Black);
            c.Disc(at, size / 2, color);
            return;
        }
        var atlas = Atlases.GetValue(rc.Device, Bake);
        var half = size / 2;
        var x = (int)symbol * Cell;
        if (symbol == MinimapSymbol.Player && playerFacing.LengthSquared() > 1e-6f)
        {
            // 원화의 위쪽이 0도다. 방향은 이미 화면 좌표이므로 등각 보정을 다시 하지 않는다.
            var angle = MathF.Atan2(playerFacing.X, -playerFacing.Y);
            rc.Batch.Draw(atlas, c.ToScreen(at).ToXna(), new Microsoft.Xna.Framework.Rectangle(x, 0, Cell, Cell),
                color.ToXna(), angle, new Microsoft.Xna.Framework.Vector2(Cell * 0.5f), size * c.Scale / Cell, SpriteEffects.None, 0f);
            return;
        }
        c.Texture(atlas, new RectI(x, 0, x + Cell, Cell), new RectF(at.X - half, at.Y - half, at.X + half, at.Y + half), color);
    }

    private static Texture2D Bake(GraphicsDevice device)
    {
        var width = Cell * Symbols.Length;
        var pixels = new Color[width * Cell];
        var mask = new bool[Cell * Cell];
        foreach (var symbol in Symbols)
        {
            for (var y = 0; y < Cell; y++)
                for (var x = 0; x < Cell; x++)
                    mask[y * Cell + x] = Inside(symbol, (x + 0.5f) / Supersample - 7f, (y + 0.5f) / Supersample - 7f);
            for (var y = 0; y < Cell; y++)
                for (var x = 0; x < Cell; x++)
                {
                    var ink = mask[y * Cell + x];
                    var outline = false;
                    // 0.75 가상 px 테. 구멍 안쪽에도 같은 테가 생겨 눈·손잡이가 벽 위에서 묻히지 않는다.
                    for (var dy = -3; dy <= 3 && !ink && !outline; dy++)
                        for (var dx = -3; dx <= 3 && !outline; dx++)
                            if (dx * dx + dy * dy <= 9 && x + dx >= 0 && x + dx < Cell && y + dy >= 0 && y + dy < Cell)
                                outline = mask[(y + dy) * Cell + x + dx];
                    // 위쪽 금속 면을 밝히고 아래는 그늘지게 한다. 표식마다 원래의 보상 색을 곱한다.
                    var level = y < Supersample || !mask[(y - Supersample) * Cell + x] ? 255 : 232 - y;
                    var face = symbol == MinimapSymbol.Player ? new Color(255, 248, 215) : new Color(level, level, level);
                    pixels[y * width + (int)symbol * Cell + x] = ink ? face : outline ? new Color(9, 8, 10) : Color.Transparent;
                }
        }
        var atlas = new Texture2D(device, width, Cell);
        atlas.SetData(pixels);
        device.Disposing += (_, _) => atlas.Dispose();
        return atlas;
    }

    private static bool Inside(MinimapSymbol symbol, float x, float y) => symbol switch
    {
        MinimapSymbol.Player => Poly(x, y, [new(0, -5.8f), new(4.2f, 4.5f), new(0, 2), new(-4.2f, 4.5f)]),
        MinimapSymbol.Chest => (Box(x, y, -5, -1, 5, 4) || Poly(x, y, [new(-5, -2), new(-3, -5), new(3, -5), new(5, -2)]))
            && (!Box(x, y, -5, -0.5f, 5, 0.5f) || Box(x, y, -0.8f, -1, 0.8f, 2)),
        MinimapSymbol.Lantern => Poly(x, y, [new(0, -5.5f), new(4.5f, -1.8f), new(3.6f, -1.8f),
            new(2.8f, 3), new(3.8f, 4), new(0, 5), new(-3.8f, 4), new(-2.8f, 3), new(-3.6f, -1.8f), new(-4.5f, -1.8f)])
            && (!Box(x, y, -2.2f, -1.6f, 2.2f, 2.5f) || Disc(x, y - 0.7f, 1.1f)),
        MinimapSymbol.Merchant => Poly(x, y, [new(-3, -5), new(3, -5), new(2, -2), new(5, 1), new(4, 5), new(-4, 5), new(-5, 1), new(-2, -2)])
            && !Box(x, y, -3, -2.5f, 3, -1.5f) && !(Disc(x, y - 1.8f, 1.6f) && !Disc(x, y - 1.8f, 0.65f)),
        MinimapSymbol.Stairs => Box(x, y, -5, 3, 5, 4.5f) || Box(x, y, -2, 0, 5, 1.5f) || Box(x, y, 1, -3, 5, -1.5f)
            || Box(x, y, 3.5f, -5, 5, 4.5f),
        MinimapSymbol.Door => Poly(x, y, [new(-4.6f, 4.8f), new(-4.6f, -1), new(-3.6f, -3.4f), new(0, -6),
            new(3.6f, -3.4f), new(4.6f, -1), new(4.6f, 4.8f), new(2.7f, 4.8f), new(2.7f, -1),
            new(0, -3.8f), new(-2.7f, -1), new(-2.7f, 4.8f)])
            || Poly(x, y, [new(0, -1.9f), new(1.5f, 0.7f), new(0, 3.3f), new(-1.5f, 0.7f)]),
        MinimapSymbol.Book => Poly(x, y, [new(-5, -4), new(-1.5f, -5), new(0, -3.5f), new(1.5f, -5), new(5, -4), new(5, 4), new(1.5f, 3), new(0, 4.5f), new(-1.5f, 3), new(-5, 4)])
            && !Box(x, y, -0.5f, -3, 0.5f, 4.5f),
        MinimapSymbol.Potion => (Disc(x, y - 1.5f, 3.5f) || Box(x, y, -1.5f, -4, 1.5f, 0) || Box(x, y, -2.5f, -5, 2.5f, -3.5f))
            && !Box(x, y, -2.5f, 0.3f, 1.5f, 1.1f),
        MinimapSymbol.Shrine => Poly(x, y, [new(-5, -2), new(0, -5), new(5, -2)]) || Box(x, y, -4, -1, -2.5f, 3)
            || Box(x, y, 2.5f, -1, 4, 3) || Box(x, y, -5, 4, 5, 5) || Disc(x, y - 1, 1),
        MinimapSymbol.Shards => Poly(x, y, [new(1, -5.5f), new(4, -1), new(1, 5), new(-3, 3), new(-4, -1)])
            && !Poly(x, y, [new(0.2f, -3.5f), new(1.1f, -1), new(-0.4f, 3.5f), new(-1, 1)]),
        MinimapSymbol.Boss => ((Disc(x, y + 1.2f, 4.5f) && y < 2) || Box(x, y, -3, 1, 3, 4.5f))
            && !Disc(x + 1.8f, y + 1.3f, 1.1f) && !Disc(x - 1.8f, y + 1.3f, 1.1f)
            && !Box(x, y, -0.5f, 0.5f, 0.5f, 2) && !(y > 3 && (Box(x, y, -1.5f, 3, -0.7f, 5) || Box(x, y, 0.7f, 3, 1.5f, 5))),
        MinimapSymbol.Elite => Poly(x, y, [new(0, -5), new(4, 0), new(0, 5), new(-4, 0)]) && !Box(x, y, -0.6f, -2, 0.6f, 2),
        _ => Disc(x, y, 1.5f),
    };

    private static bool Box(float x, float y, float left, float top, float right, float bottom) => x >= left && x <= right && y >= top && y <= bottom;
    private static bool Disc(float x, float y, float r) => x * x + y * y <= r * r;
    private static bool Poly(float x, float y, ReadOnlySpan<Vector2> points)
    {
        var inside = false;
        for (int i = 0, j = points.Length - 1; i < points.Length; j = i++)
        {
            var a = points[i];
            var b = points[j];
            if ((a.Y > y) != (b.Y > y) && x < (b.X - a.X) * (y - a.Y) / (b.Y - a.Y) + a.X) inside = !inside;
        }
        return inside;
    }

    public static void Preview(UiCanvas c, RenderContext rc)
    {
        string[] names = ["일반 적", "내 위치", "보물 상자", "등불", "상인", "계단", "열린 출구", "마법서·강화", "물약·엘릭서", "성소", "어둠 파편", "보스", "정예"];
        Rgb[] colors = [Minimap.EnemyColor, Theme.White, Theme.Gold, Minimap.LampLitColor, Minimap.MerchantColor, Theme.White, Theme.WeaponBand, Theme.WeaponBand, Minimap.ElixirColor, new(130, 170, 255), new(190, 150, 255), new(250, 95, 80), new(110, 170, 255)];
        Ui.Centered(c, "미니맵 아이콘", Theme.Width / 2, 25, Theme.MenuText, Theme.Text);
        Ui.Centered(c, "왼쪽: 실제 표시 크기 / 오른쪽: 확대 견본", Theme.Width / 2, 58, Theme.SmallText, Theme.TextDim);
        for (var i = 0; i < Symbols.Length; i++)
        {
            var x = 115 + i / 7 * 395;
            var y = 112 + i % 7 * 53;
            c.Fill(new RectF(x - 16, y - 17, x + 135, y + 18), MinimapStyle.Floor);
            c.Fill(new RectF(x - 16, y + 1, x + 135, y + 2), MinimapStyle.Wall, 0.6f);
            var size = Symbols[i] switch
            {
                MinimapSymbol.Dot => 2.6f,
                MinimapSymbol.Door or MinimapSymbol.Stairs => 15,
                MinimapSymbol.Merchant or MinimapSymbol.Boss => 14,
                MinimapSymbol.Player => 13,
                MinimapSymbol.Elite => 10,
                _ => 12,
            };
            Draw(c, rc, Symbols[i], new Vector2(x, y), size, colors[i]);
            Draw(c, rc, Symbols[i], new Vector2(x + 85, y), size * 2, colors[i]);
            c.Text(names[i], new Vector2(x + 150, y - 8), Theme.BodyText, Theme.Text);
        }
    }
}
