using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>왕묘 중앙 문장에 맞춘 균열 지도. 혈관, 깨진 돌의 단면, 틈 그림자를 따로 저장한다.</summary>
internal static class RoyalVeins
{
    public static Texture2D Create(GraphicsDevice device)
    {
        const int size = 1024;
        var pixels = new Color[size * size];
        var rng = new Random(8173);
        float Next() => rng.NextSingle();
        for (int i = 0; i < 11; i++)
            Branch(new Vector2(size / 2f), (i + Next() * .74f) * MathF.Tau / 11, 310 + Next() * 173, 1.6f + Next() * 2.1f, 2);

        var texture = new Texture2D(device, size, size);
        texture.SetData(pixels);
        return texture;

        void Branch(Vector2 at, float angle, float length, float width, int forks)
        {
            float nextFork = 28 + Next() * 35;
            for (float travel = 0; travel < length;)
            {
                float t = travel / length;
                float radius = width * (1 - t * .88f) * (.73f + Next() * .54f);
                float step = 5 + Next() * 14;
                float a = angle + (Next() - .5f) * 1.25f;
                var dir = new Vector2(MathF.Cos(a), MathF.Sin(a));
                for (float j = 0; j < step; j += .85f)
                    Stamp(at + dir * j, radius);
                at += dir * step;
                travel += step;
                angle += (Next() - .5f) * .36f;
                if (forks > 0 && travel > nextFork)
                {
                    Branch(at, a + (Next() < .5f ? -1 : 1) * (.44f + Next()), (length - travel) * .45f, radius * .58f, forks - 1);
                    nextFork += 36 + Next() * 62;
                }
            }
        }

        void Stamp(Vector2 p, float r)
        {
            int reach = (int)(r * 2 + 2);
            for (int y = (int)p.Y - reach; y <= (int)p.Y + reach; y++)
            for (int x = (int)p.X - reach; x <= (int)p.X + reach; x++)
            {
                if (x < 1 || x >= size - 1 || y < 1 || y >= size - 1) continue;
                float d = Vector2.Distance(new Vector2(x, y), p);
                ref var texel = ref pixels[y * size + x];
                float groove = Math.Clamp(r * 1.6f + .9f - d, 0f, 1f);
                if (groove <= 0) continue;
                float core = Math.Clamp(r * .72f + .62f - d, 0f, 1f);
                float lip = y < p.Y ? Math.Clamp(1f - MathF.Abs(d - r * 1.6f), 0f, 1f) : 0;
                texel = new Color(Math.Max(texel.R, (int)(255 * core)), Math.Max(texel.G, (int)(255 * lip)),
                    Math.Max(texel.B, (int)(255 * groove)));
            }
        }
    }
}
