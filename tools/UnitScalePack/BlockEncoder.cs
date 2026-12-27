using System.Numerics;
using DiabloAssetImporter.Imaging;

// 4×4 픽셀 블록 압축(BC3). 스프라이트의 색은 알파를 곱한 값으로 맞춘다. 두 끝 색을 주축에서 잡고, 고른 단계에 맞춰 끝 색을 다시 풀고, 한 칸씩 움직여 오차가 줄지 않을 때까지 다듬는다.
internal static class BlockEncoder
{
    /// <summary>블록과, 비지 않은 블록의 채널당 제곱 오차 평균.</summary>
    /// <param name="straight">색에 알파를 곱하지 않는다(알파가 투명도가 아니거나 셰이더가 직접 뚫는 그림).</param>
    public static (byte[] Blocks, double Error) Encode(RgbaImage image, bool straight = false)
    {
        int across = image.Width / 4, down = image.Height / 4;
        var blocks = new byte[across * down * BlockImage.BlockBytes];
        var errors = new double[down];
        var filled = new long[down];
        Parallel.For(0, down, row =>
        {
            Span<Vector3> color = stackalloc Vector3[16];
            Span<byte> alpha = stackalloc byte[16];
            for (int column = 0; column < across; column++)
            {
                bool any = false;
                for (int i = 0; i < 16; i++)
                {
                    int p = ((row * 4 + i / 4) * image.Width + column * 4 + i % 4) * 4;
                    int a = image.Pixels[p + 3];
                    any |= a > 0;
                    alpha[i] = (byte)a;
                    if (straight)
                    {
                        any = true;
                        color[i] = new(image.Pixels[p], image.Pixels[p + 1], image.Pixels[p + 2]);
                        continue;
                    }
                    // TextureStore.Premultiply 와 같은 반올림
                    color[i] = new((image.Pixels[p] * a + 127) / 255, (image.Pixels[p + 1] * a + 127) / 255, (image.Pixels[p + 2] * a + 127) / 255);
                }
                if (!any) continue;
                var block = blocks.AsSpan((row * across + column) * BlockImage.BlockBytes, BlockImage.BlockBytes);
                errors[row] += Alpha(alpha, block) + Color(color, block[8..]);
                filled[row]++;
            }
        });
        return (blocks, errors.Sum() / Math.Max(1, filled.Sum() * 64));
    }

    private static float Alpha(ReadOnlySpan<byte> alpha, Span<byte> block)
    {
        int low = 255, high = 0, innerLow = 255, innerHigh = 0;
        foreach (byte a in alpha)
        {
            low = Math.Min(low, a);
            high = Math.Max(high, a);
            if (a is 0 or 255) continue;
            innerLow = Math.Min(innerLow, a);
            innerHigh = Math.Max(innerHigh, a);
        }
        if (low == high)
        {
            block[0] = block[1] = (byte)low;
            return 0f;
        }
        Span<byte> trial = stackalloc byte[8];
        float best = float.MaxValue;
        // 여덟 단계는 앞이 커야 하고, 여섯 단계는 0과 255를 따로 갖는 대신 앞이 작거나 같다.
        for (int a = high; a >= Math.Max(low + 1, high - 6); a--)
            for (int b = low; b <= Math.Min(a - 1, low + 6); b++) Try(alpha, a, b, trial, block, ref best);
        if (innerLow <= innerHigh) Try(alpha, innerLow, innerHigh, trial, block, ref best);
        return best;
    }

    private static void Try(ReadOnlySpan<byte> alpha, int first, int second, Span<byte> trial, Span<byte> block, ref float best)
    {
        Span<float> steps = stackalloc float[8];
        steps[0] = first;
        steps[1] = second;
        int between = first > second ? 6 : 4;
        for (int i = 1; i <= between; i++) steps[i + 1] = (first * (between + 1 - i) + second * i) / (float)(between + 1);
        if (between == 4) (steps[6], steps[7]) = (0f, 255f);
        ulong picks = 0;
        float error = 0f;
        for (int i = 0; i < 16; i++)
        {
            int pick = 0;
            float near = float.MaxValue;
            for (int s = 0; s < 8; s++)
            {
                float d = (alpha[i] - steps[s]) * (alpha[i] - steps[s]);
                if (d < near) (near, pick) = (d, s);
            }
            picks |= (ulong)pick << (i * 3);
            error += near;
        }
        if (error >= best) return;
        best = error;
        trial[0] = (byte)first;
        trial[1] = (byte)second;
        for (int i = 0; i < 6; i++) trial[2 + i] = (byte)(picks >> (i * 8));
        trial.CopyTo(block);
    }

    private static float Color(ReadOnlySpan<Vector3> color, Span<byte> block)
    {
        var mean = Vector3.Zero;
        foreach (var c in color) mean += c / 16f;
        Vector3 xx = default, yy = default, zz = default;
        foreach (var c in color)
        {
            var d = c - mean;
            xx += d * d.X;
            yy += d * d.Y;
            zz += d * d.Z;
        }
        var axis = new Vector3(1f, 1f, 1f);
        for (int i = 0; i < 8; i++)
        {
            var next = new Vector3(Vector3.Dot(xx, axis), Vector3.Dot(yy, axis), Vector3.Dot(zz, axis));
            if (next.LengthSquared() < 1e-6f) break;
            axis = Vector3.Normalize(next);
        }
        float from = float.MaxValue, to = float.MinValue;
        foreach (var c in color)
        {
            float t = Vector3.Dot(c - mean, axis);
            from = MathF.Min(from, t);
            to = MathF.Max(to, t);
        }
        Fit best = Measure(color, Quantize(mean + axis * to), Quantize(mean + axis * from));
        Refine(color, ref best);
        // 양 끝이 튀는 점에 끌려간 블록을 위해 조금 안쪽에서도 시작해 본다.
        var inner = Measure(color, Quantize(mean + axis * (to - (to - from) / 10f)), Quantize(mean + axis * (from + (to - from) / 10f)));
        Refine(color, ref inner);
        if (inner.Error < best.Error) best = inner;

        int first = Pack(best.A), second = Pack(best.B);
        uint picks = best.Picks;
        if (first < second)
        {
            (first, second) = (second, first);
            picks ^= 0x55555555u;   // 0↔1, 2↔3
        }
        else if (first == second) picks = 0;
        BitConverter.TryWriteBytes(block, (ushort)first);
        BitConverter.TryWriteBytes(block[2..], (ushort)second);
        BitConverter.TryWriteBytes(block[4..], picks);
        return best.Error;
    }

    private readonly record struct Fit((int R, int G, int B) A, (int R, int G, int B) B, uint Picks, float Error);

    private static void Refine(ReadOnlySpan<Vector3> color, ref Fit best)
    {
        for (int i = 0; i < 6; i++)
        {
            if (!Solve(color, best.Picks, out var a, out var b)) break;
            var next = Measure(color, Quantize(a), Quantize(b));
            if (next.Error >= best.Error) break;
            best = next;
        }
        for (bool better = true; better;)
        {
            better = false;
            for (int k = 0; k < 12; k++)
            {
                int step = (k & 1) * 2 - 1;
                var (a, b) = (best.A, best.B);
                switch (k >> 1)
                {
                    case 0: a.R = Math.Clamp(a.R + step, 0, 31); break;
                    case 1: a.G = Math.Clamp(a.G + step, 0, 63); break;
                    case 2: a.B = Math.Clamp(a.B + step, 0, 31); break;
                    case 3: b.R = Math.Clamp(b.R + step, 0, 31); break;
                    case 4: b.G = Math.Clamp(b.G + step, 0, 63); break;
                    default: b.B = Math.Clamp(b.B + step, 0, 31); break;
                }
                var next = Measure(color, a, b);
                if (next.Error >= best.Error - 1e-3f) continue;
                best = next;
                better = true;
            }
        }
    }

    // 고른 단계를 그대로 두고 두 끝 색을 최소제곱으로 푼다.
    private static bool Solve(ReadOnlySpan<Vector3> color, uint picks, out Vector3 a, out Vector3 b)
    {
        float aa = 0f, bb = 0f, ab = 0f;
        Vector3 ca = default, cb = default;
        for (int i = 0; i < 16; i++)
        {
            float w = (picks >> (i * 2) & 3) switch { 0 => 1f, 1 => 0f, 2 => 2f / 3f, _ => 1f / 3f };
            aa += w * w;
            bb += (1f - w) * (1f - w);
            ab += w * (1f - w);
            ca += color[i] * w;
            cb += color[i] * (1f - w);
        }
        float det = aa * bb - ab * ab;
        (a, b) = (default, default);
        if (MathF.Abs(det) < 1e-4f) return false;
        a = (ca * bb - cb * ab) / det;
        b = (cb * aa - ca * ab) / det;
        return true;
    }

    private static Fit Measure(ReadOnlySpan<Vector3> color, (int R, int G, int B) a, (int R, int G, int B) b)
    {
        Vector3 first = Expand(a), second = Expand(b), third = (first * 2f + second) / 3f, fourth = (first + second * 2f) / 3f;
        uint picks = 0;
        float error = 0f;
        for (int i = 0; i < 16; i++)
        {
            uint pick = 0;
            float near = Vector3.DistanceSquared(color[i], first), d = Vector3.DistanceSquared(color[i], second);
            if (d < near) (near, pick) = (d, 1);
            if ((d = Vector3.DistanceSquared(color[i], third)) < near) (near, pick) = (d, 2);
            if ((d = Vector3.DistanceSquared(color[i], fourth)) < near) (near, pick) = (d, 3);
            picks |= pick << (i * 2);
            error += near;
        }
        return new(a, b, picks, error);
    }

    private static (int, int, int) Quantize(Vector3 c) => (Level(c.X, 31), Level(c.Y, 63), Level(c.Z, 31));
    private static int Level(float value, int top) => (int)MathF.Round(Math.Clamp(value / 255f, 0f, 1f) * top);
    private static int Pack((int R, int G, int B) c) => c.R << 11 | c.G << 5 | c.B;
    private static Vector3 Expand((int R, int G, int B) c) => new(c.R << 3 | c.R >> 2, c.G << 2 | c.G >> 4, c.B << 3 | c.B >> 2);
}
