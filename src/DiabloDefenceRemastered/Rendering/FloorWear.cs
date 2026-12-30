using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>방 표면의 반복 마스크. R은 균열, G는 오래된 혈흔, B는 습기와 먼지를 가르는 얼룩이다.</summary>
internal static class FloorWear
{
    private const int Size = 1024;

    /// <summary>바깥 돌과 자갈의 잔결. RG는 기울기, B는 입자 밝기, A는 팬 깊이. 밉으로 먼 돌의 깜박임을 줄인다.</summary>
    public static Texture2D StoneGrain(GraphicsDevice device)
    {
        const int side = 512;
        static int At(int x, int y) => (y & (side - 1)) * side + (x & (side - 1));
        var rng = new Random(0x47e1);
        var pits = new float[side * side];
        var grain = new float[pits.Length];
        for (int i = 0; i < grain.Length; i++) grain[i] = rng.NextSingle();
        // 작은 홈이 한데 모여 깎인 자리. 타일 경계까지 이어지는 높이장에서 기울기를 구한다.
        for (int i = 0; i < 900; i++)
        {
            int x = rng.Next(side), y = rng.Next(side);
            for (int j = 0; j < 5; j++)
            {
                int cx = x + rng.Next(-8, 9), cy = y + rng.Next(-8, 9);
                float r = 1.1f + 2.6f * rng.NextSingle();
                float depth = 0.35f + 0.65f * rng.NextSingle();
                for (int v = -4; v <= 4; v++)
                    for (int u = -4; u <= 4; u++)
                    {
                        ref float pit = ref pits[At(cx + u, cy + v)];
                        pit = MathF.Max(pit, (1f - (u*u + v*v) / (r*r)) * depth);
                    }
            }
        }
        float Height(int x, int y) => 0.42f * grain[At(x, y)] - pits[At(x, y)];
        var pixels = new Color[pits.Length];
        for (int y = 0; y < side; y++)
            for (int x = 0; x < side; x++)
            {
                int i = At(x, y);
                float dx = Height(x - 1, y) - Height(x + 1, y);
                float dy = Height(x, y - 1) - Height(x, y + 1);
                pixels[i] = new Color(0.5f + 0.4f * dx, 0.5f + 0.4f * dy, grain[i], pits[i]);
            }
        return RoomMesh.WithMips(device, pixels, side, side);
    }

    public static Texture2D Create(GraphicsDevice device)
    {
        var rng = new Random(0x5a17);
        var pixels = new Color[Size * Size];
        float Rand(float min, float max) => min + rng.NextSingle() * (max - min);
        Vector2 Point() => new(Rand(0, Size), Rand(0, Size));
        static Vector2 Dir(float angle) => new(MathF.Cos(angle), MathF.Sin(angle));

        // 가장자리 밖으로 나간 자국도 반대편에 이어 놓는다. 얇은 선은 거리로 덮인 비율을 구한다.
        void Dab(Vector2 center, float radius, float strength, bool blood)
        {
            for (var y = (int)MathF.Floor(center.Y - radius); y <= center.Y + radius + 1; y++)
                for (var x = (int)MathF.Floor(center.X - radius); x <= center.X + radius + 1; x++)
                {
                    var amount = Math.Clamp(radius + 0.5f - Vector2.Distance(center, new Vector2(x, y)), 0f, 1f);
                    var v = (byte)(amount * strength * 255f);
                    ref var p = ref pixels[(y & (Size - 1)) * Size + (x & (Size - 1))];
                    if (blood) p.G = Math.Max(p.G, v);
                    else p.R = Math.Max(p.R, v);
                }
        }

        void Crack(Vector2 start, float angle, int steps, float width)
        {
            for (var i = 0; i < steps; i++)
            {
                angle += Rand(-0.65f, 0.65f);
                var delta = Dir(angle) * Rand(2f, 9f);
                var count = (int)MathF.Ceiling(delta.Length() * 1.5f);
                var fade = 1f - i / (float)steps;
                for (var j = 0; j < count; j++)
                    Dab(start + delta * (j / (float)count), width * fade, 0.9f, false);
                start += delta;
                if (width > 1f && rng.Next(6) == 0)
                    Crack(start, angle + (rng.Next(2) == 0 ? 1f : -1f), rng.Next(3, 10), 0.75f * fade);
            }
        }

        for (var i = 0; i < 27; i++)
            Crack(Point(), Rand(0, MathF.Tau), rng.Next(9, 30), Rand(1.05f, 1.65f));
        for (var i = 0; i < 7; i++)
        {
            var origin = Point();
            var angle = Rand(0, MathF.Tau);
            for (var j = 0; j < 48; j++)
            {
                var t = rng.NextSingle();
                var pos = origin + Dir(angle + Rand(-0.6f, 0.6f)) * (t * t * 85f) + new Vector2(Rand(-9f, 9f), Rand(-9f, 9f));
                Dab(pos, Rand(0.8f, 7.5f) * (1f - 0.85f * t), Rand(0.42f, 0.92f), true);
            }
        }

        // 서로 다른 크기의 잡음을 겹친다. 격자도 끝에서 감아 이음새를 없앤다.
        for (var n = 8; n <= Size; n *= 2)
        {
            var grid = new byte[n * n];
            rng.NextBytes(grid);
            var weight = n switch { 8 => 0.34f, 16 => 0.2f, 32 => 0.14f, _ => 0.064f };
            for (var y = 0; y < Size; y++)
            {
                var v = y * n / (float)Size;
                var row = (int)v * n;
                var next = (row + n) % grid.Length;
                for (var x = 0; x < Size; x++)
                {
                    var u = x * n / (float)Size;
                    var l = (int)u;
                    var r = (l + 1) % n;
                    var a = MathX.Lerp(grid[row + l], grid[row + r], u - l);
                    var b = MathX.Lerp(grid[next + l], grid[next + r], u - l);
                    pixels[y * Size + x].B += (byte)MathF.Round(MathX.Lerp(a, b, v - (int)v) * weight);
                }
            }
        }
        return RoomMesh.WithMips(device, pixels, Size, Size);
    }
}
