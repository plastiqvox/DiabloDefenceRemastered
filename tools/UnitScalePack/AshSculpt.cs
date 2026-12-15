using DiabloAssetImporter.Imaging;
using V = System.Numerics.Vector3;
using static System.MathF;

// 블랙애시 전용 직교 투영. 각 부품의 실제 앞면 깊이로 가림과 접촉 음영을 정한다.
internal sealed class AshSculpt(int direction)
{
    const int Size = 640;
    readonly float[] depth = new float[Size * Size];
    readonly RgbaImage image = new(Size, Size);
    readonly float c = Cos(direction * PI / 4), s = Sin(direction * PI / 4);
    const float Tilt = .42f, Up = .907524f;
    public const int Ember = 0xff4b09, Brass = 0xce9250, Iron = 0x786052;

    V Project(V a)
    {
        float y = s * a.X + c * a.Y;
        return new(c * a.X - s * a.Y, Tilt * y - Up * a.Z, Up * y + Tilt * a.Z);
    }

    // 타원체로 두개골, 근육, 장식 등을 빚는다. 역투영한 광선과 표면의 교점에서 법선을 구한다.
    public void Oval(V a, float rx, float ry, float rz, int color)
    {
        const float scale = 3.76f;
        V p = Project(a) * scale + new V(320, 544, 512);
        V inv = new V(1 / rx, 1 / ry, 1 / rz) / scale;
        V dx = new V(c, -s, 0) * inv, dy = new V(s * Tilt, c * Tilt, -Up) * inv;
        V ray = new V(s * Up, c * Up, Tilt) * inv;
        float k = 1 / ray.LengthSquared();
        int w = (int)Ceiling(Max(rx, ry) * 4), h = (int)Ceiling(Max(Max(rx, ry), rz) * 4);
        for (int y = (int)p.Y - h; y <= p.Y + h; y++)
        {
            V row = dy * (y + .5f - p.Y);
            for (int x = (int)p.X - w; x <= p.X + w; x++)
            {
                V v = row + dx * (x + .5f - p.X);
                float t = -V.Dot(v, ray) * k;
                V q = v + t * ray;
                float d = 1 - q.LengthSquared();
                if (d <= 0) continue;
                if ((uint)x >= Size || (uint)y >= Size) throw new InvalidDataException($"논리 칸 초과 {a}");
                int i = y * Size + x;
                float front = Sqrt(d * k);
                if (depth[i] >= p.Z + t + front) continue;
                depth[i] = p.Z + t + front;
                V local = q + front * ray;
                V n = Project(V.Normalize(local * inv));
                float light = Max(0, -.52f * n.X - .79f * n.Y + .32f * n.Z);
                float shine = Max(0, -.32f * n.X - .48f * n.Y + .815f * n.Z);
                V grainPos = local / inv;
                float grain = Noise(grainPos) * .66f + Noise(grainPos * .43f) * .34f;
                float rim = (1 - n.Z) * (.2f + .19f * n.X);
                float value = (.40f + .69f * light + rim) * (.67f + .53f * grain);
                float glint = color is Brass or Iron ? 115 * Pow(shine, 9) : 19 * Pow(shine, 6);
                if (color == Ember) { value = 1.55f; glint = 40; }
                image.Pixels[4 * i] = (byte)Min(255, (color >> 16) * value + glint);
                image.Pixels[4 * i + 1] = (byte)Min(255, ((color >> 8) & 255) * value + glint * .88f);
                image.Pixels[4 * i + 2] = (byte)Min(255, (color & 255) * value + glint * .69f);
                image.Pixels[4 * i + 3] = 255;
            }
        }
    }

    static float Noise(V v)
    {
        uint seed = (uint)((int)Floor(v.X) * 73856093 ^ (int)Floor(v.Y) * 19349663 ^ (int)Floor(v.Z) * 83492791);
        seed = (seed ^ (seed >> 16)) * 0x7feb352du;
        return (seed & 255) / 255f;
    }

    public void Line(V a, V b, float from, float to, int color)
    {
        int count = Math.Max(1, (int)Ceiling(V.Distance(a, b) * 3.5f));
        for (int j = 0; j <= count; j++)
        {
            float t = (float)j / count, r = from + (to - from) * t;
            Oval(V.Lerp(a, b, t), r, r, r, color);
        }
    }

    public RgbaImage Finish()
    {
        ReadOnlySpan<int> offsets = [-5, 5, -5 * Size, 5 * Size, -9 * Size - 9, -9 * Size + 9, 9 * Size - 9, 9 * Size + 9];
        for (int i = 0; i < depth.Length; i++)
        {
            if (depth[i] == 0) continue;
            float shade = 1;
            foreach (int offset in offsets)
            {
                if ((uint)(i + offset) >= depth.Length) continue;
                float diff = depth[i + offset] - depth[i];
                if (diff > 2) shade -= .078f * Min(1, (diff - 2) / 6);
            }
            for (int j = 0; j < 3; j++) image.Pixels[4 * i + j] = (byte)(image.Pixels[4 * i + j] * shade);
        }
        return image;
    }
}
