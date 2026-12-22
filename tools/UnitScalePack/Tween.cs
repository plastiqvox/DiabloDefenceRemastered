using DiabloAssetImporter.Imaging;

// 같은 시트의 이웃한 두 자세 가운데를 만든다. 가운데 격자에서 양쪽으로 반씩 뻗는 움직임을 큰 그림부터 찾고,
// 두 그림이 맞는 곳은 섞는다. 팔다리가 크게 엇갈려 맞지 않는 짝은 앞 자세 한 장만 몸통을 따라 반 걸음 옮긴다(다리는 앞 자세를 유지).
// 어느 쪽이든 겹쳐 보이거나 끊어진 팔다리를 남기지 않는다.
internal static class Tween
{
    const int Channels = 4;

    // 이보다 많이 어긋나면 섞지 않는다(몸 넓이에 대한 비율). 25짝을 눈으로 가려 정했다.
    const double Torn = .01;

    // 동작 시트 패커에서도 관절 주변의 평균 이동을 읽는다. 출력 격자는 원본의 절반 크기다.
    internal static (float[] U, float[] V) Track(RgbaImage a, RgbaImage b)
    {
        int w = a.Width / 2, h = a.Height / 2;
        var pa = new List<(float[] P, int W, int H)> { (Planes(a, w, h), w, h) };
        var pb = new List<(float[] P, int W, int H)> { (Planes(b, w, h), w, h) };
        while (pa[^1].W > 24) { pa.Add(Half(pa[^1])); pb.Add(Half(pb[^1])); }
        float[] u = new float[pa[^1].W * pa[^1].H], v = new float[u.Length];
        for (int level = pa.Count - 1; level >= 0; level--)
        {
            var (ia, lw, lh) = pa[level];
            if (u.Length != lw * lh) (u, v) = (Grow(u, pa[level + 1].W, pa[level + 1].H, lw, lh), Grow(v, pa[level + 1].W, pa[level + 1].H, lw, lh));
            for (int warp = 0; warp < 6; warp++) Refine(ia, pb[level].P, lw, lh, u, v);
        }

        return (u, v);
    }

    public static RgbaImage Middle(RgbaImage a, RgbaImage b, string name)
    {
        int w = a.Width / 2, h = a.Height / 2;
        var (u, v) = Track(a, b);
        var ma = new RgbaImage(a.Width, a.Height); var mb = new RgbaImage(a.Width, a.Height);
        for (int y = 0; y < a.Height; y++)
            for (int x = 0; x < a.Width; x++)
            {
                double fx = Bilinear(u, w, h, x / 2.0 - .25, y / 2.0 - .25) * 2, fy = Bilinear(v, w, h, x / 2.0 - .25, y / 2.0 - .25) * 2;
                int o = (y * a.Width + x) * 4;
                IdlePack.Sample(a, x - fx, y - fy, ma.Pixels, o);
                IdlePack.Sample(b, x + fx, y + fy, mb.Pixels, o);
            }
        var differ = Differ(ma, mb);
        int body = 0, torn = 0;
        for (int i = 0; i < differ.Length; i++)
        {
            if (Math.Max(ma.Pixels[i * 4 + 3], mb.Pixels[i * 4 + 3]) > 40) body++;
            if (differ[i] > 60) torn++;
        }
        double ratio = (double)torn / body;
        Console.WriteLine($"{name} 어긋남 {ratio:P1}{(ratio > Torn ? " → 몸통만" : "")}");
        return ratio > Torn ? Carry(a, differ, u, v, w, h) : Merge(ma, mb, differ);
    }

    // 잘 맞은 자리의 움직임만 넓게 퍼뜨려 앞 자세를 통째로 옮긴다. 발은 제자리에 둔다.
    static RgbaImage Carry(RgbaImage a, float[] differ, float[] u, float[] v, int w, int h)
    {
        float[] weight = new float[w * h], su = new float[w * h], sv = new float[w * h];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            int i = y * w + x, o = y * 2 * a.Width + x * 2;
            weight[i] = a.Pixels[o * 4 + 3] / 255f * MathF.Exp(-differ[o] / 12) + 1e-5f;
            su[i] = u[i] * weight[i]; sv[i] = v[i] * weight[i];
        }
        for (int pass = 0; pass < 3; pass++) (weight, su, sv) = (Blur(weight, w, h, 22), Blur(su, w, h, 22), Blur(sv, w, h, 22));
        for (int i = 0; i < su.Length; i++) { su[i] /= weight[i]; sv[i] /= weight[i]; }
        var b = a.AlphaBounds()!.Value;
        return IdlePack.Warp(a, (x, y) =>
        {
            double up = Math.Clamp((b.Y + b.H - y) / (double)b.H / .45, 0, 1), k = up * up * (3 - 2 * up) * 2;
            return (Bilinear(su, w, h, x / 2 - .25, y / 2 - .25) * k, Bilinear(sv, w, h, x / 2 - .25, y / 2 - .25) * k);
        });
    }

    static float[] Differ(RgbaImage a, RgbaImage b)
    {
        int w = a.Width, h = a.Height;
        var differ = new float[w * h];
        for (int i = 0; i < differ.Length; i++)
        {
            float d = Math.Abs(a.Pixels[i * 4 + 3] - b.Pixels[i * 4 + 3]);
            for (int c = 0; c < 3; c++) d += Math.Abs(a.Pixels[i * 4 + c] * a.Pixels[i * 4 + 3] - b.Pixels[i * 4 + c] * b.Pixels[i * 4 + 3]) / 255f * .5f;
            differ[i] = d;
        }
        return Blur(Blur(differ, w, h, 7), w, h, 7);
    }

    static RgbaImage Merge(RgbaImage a, RgbaImage b, float[] differ)
    {
        int w = a.Width, h = a.Height;
        var result = new RgbaImage(w, h);
        for (int i = 0; i < differ.Length; i++)
        {
            // 0.5 = 반씩, 0 = 앞 자세만.
            float k = .5f * (1 - Math.Clamp((differ[i] - 14) / 22, 0, 1));
            float aa = a.Pixels[i * 4 + 3] * (1 - k), ba = b.Pixels[i * 4 + 3] * k, alpha = aa + ba;
            if (alpha < 2) continue;
            for (int c = 0; c < 3; c++) result.Pixels[i * 4 + c] = (byte)Math.Clamp((a.Pixels[i * 4 + c] * aa + b.Pixels[i * 4 + c] * ba) / alpha + .5f, 0, 255);
            result.Pixels[i * 4 + 3] = (byte)Math.Clamp(alpha + .5f, 0, 255);
        }
        return result;
    }

    // 밝기·색차·윤곽 네 면. 어두운 천의 결도 잡히게 밝기를 제곱근으로 편다.
    static float[] Planes(RgbaImage s, int w, int h)
    {
        var p = new float[w * h * Channels];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float r = 0, g = 0, b = 0, a = 0;
                for (int j = 0; j < 2; j++)
                    for (int i = 0; i < 2; i++)
                    {
                        int o = ((y * 2 + j) * s.Width + x * 2 + i) * 4; float k = s.Pixels[o + 3] / 255f;
                        r += s.Pixels[o] * k; g += s.Pixels[o + 1] * k; b += s.Pixels[o + 2] * k; a += k;
                    }
                int q = (y * w + x) * Channels;
                p[q] = MathF.Sqrt((r * .3f + g * .59f + b * .11f) / 1020f) * 1.2f;
                p[q + 1] = (r - g) / 1020f * 1.5f;
                p[q + 2] = (g - b) / 1020f * 1.5f;
                p[q + 3] = a / 4f * .8f;
            }
        return p;
    }

    static (float[], int, int) Half((float[] P, int W, int H) s)
    {
        int w = s.W / 2, h = s.H / 2; var p = new float[w * h * Channels];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) for (int c = 0; c < Channels; c++)
            p[(y * w + x) * Channels + c] = (At(s.P, s.W, s.H, x * 2, y * 2, c) + At(s.P, s.W, s.H, x * 2 + 1, y * 2, c) +
                                             At(s.P, s.W, s.H, x * 2, y * 2 + 1, c) + At(s.P, s.W, s.H, x * 2 + 1, y * 2 + 1, c)) / 4;
        return (p, w, h);
    }

    static float At(float[] p, int w, int h, int x, int y, int c) => p[(Math.Clamp(y, 0, h - 1) * w + Math.Clamp(x, 0, w - 1)) * Channels + c];

    static float Pick(float[] p, int w, int h, float x, float y, int c)
    {
        int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y); float fx = x - ix, fy = y - iy;
        return (At(p, w, h, ix, iy, c) * (1 - fx) + At(p, w, h, ix + 1, iy, c) * fx) * (1 - fy) +
               (At(p, w, h, ix, iy + 1, c) * (1 - fx) + At(p, w, h, ix + 1, iy + 1, c) * fx) * fy;
    }

    static double Bilinear(float[] f, int w, int h, double x, double y)
    {
        x = Math.Clamp(x, 0, w - 1); y = Math.Clamp(y, 0, h - 1);
        int ix = Math.Min((int)x, w - 2), iy = Math.Min((int)y, h - 2); double fx = x - ix, fy = y - iy;
        return (f[iy * w + ix] * (1 - fx) + f[iy * w + ix + 1] * fx) * (1 - fy) + (f[(iy + 1) * w + ix] * (1 - fx) + f[(iy + 1) * w + ix + 1] * fx) * fy;
    }

    static float[] Grow(float[] f, int w, int h, int nw, int nh)
    {
        var g = new float[nw * nh];
        for (int y = 0; y < nh; y++) for (int x = 0; x < nw; x++)
            g[y * nw + x] = (float)Bilinear(f, w, h, (x + .5) * w / nw - .5, (y + .5) * h / nh - .5) * nw / w;
        return g;
    }

    // 가운데 격자에서 A(p−f)와 B(p+f)를 맞추는 한 단계. 이웃과 비슷하게 움직이도록 누르고 튀는 값은 중앙값으로 없앤다.
    static void Refine(float[] a, float[] b, int w, int h, float[] u, float[] v)
    {
        const float Smoothness = .012f;
        int n = w * h; var sa = new float[n * Channels]; var sb = new float[n * Channels];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            int i = y * w + x;
            for (int c = 0; c < Channels; c++)
            {
                sa[i * Channels + c] = Pick(a, w, h, x - u[i], y - v[i], c);
                sb[i * Channels + c] = Pick(b, w, h, x + u[i], y + v[i], c);
            }
        }
        float[] xx = new float[n], xy = new float[n], yy = new float[n], xt = new float[n], yt = new float[n];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            int i = y * w + x;
            for (int c = 0; c < Channels; c++)
            {
                float gx = (At(sa, w, h, x + 1, y, c) - At(sa, w, h, x - 1, y, c) + At(sb, w, h, x + 1, y, c) - At(sb, w, h, x - 1, y, c)) / 2;
                float gy = (At(sa, w, h, x, y + 1, c) - At(sa, w, h, x, y - 1, c) + At(sb, w, h, x, y + 1, c) - At(sb, w, h, x, y - 1, c)) / 2;
                float t = sb[i * Channels + c] - sa[i * Channels + c], robust = 1 / MathF.Sqrt(t * t + .0025f) * .05f;
                xx[i] += gx * gx * robust; xy[i] += gx * gy * robust; yy[i] += gy * gy * robust; xt[i] += gx * t * robust; yt[i] += gy * t * robust;
            }
        }
        xx = Blur(xx, w, h, 2); xy = Blur(xy, w, h, 2); yy = Blur(yy, w, h, 2); xt = Blur(xt, w, h, 2); yt = Blur(yt, w, h, 2);
        float[] du = new float[n], dv = new float[n];
        for (int step = 0; step < 40; step++)
            for (int odd = 0; odd < 2; odd++)
                for (int y = 0; y < h; y++) for (int x = (y + odd) & 1; x < w; x += 2)
                {
                    int i = y * w + x, l = x > 0 ? i - 1 : i, r = x < w - 1 ? i + 1 : i, t = y > 0 ? i - w : i, d = y < h - 1 ? i + w : i;
                    float mu = (u[l] + du[l] + u[r] + du[r] + u[t] + du[t] + u[d] + du[d]) / 4 - u[i];
                    float mv = (v[l] + dv[l] + v[r] + dv[r] + v[t] + dv[t] + v[d] + dv[d]) / 4 - v[i];
                    float p = xx[i] + Smoothness, q = yy[i] + Smoothness, det = p * q - xy[i] * xy[i];
                    float ru = Smoothness * mu - xt[i], rv = Smoothness * mv - yt[i];
                    du[i] = (q * ru - xy[i] * rv) / det; dv[i] = (p * rv - xy[i] * ru) / det;
                }
        for (int i = 0; i < n; i++) { u[i] += Math.Clamp(du[i], -1.5f, 1.5f); v[i] += Math.Clamp(dv[i], -1.5f, 1.5f); }
        Median(u, w, h); Median(v, w, h);
    }

    static void Median(float[] f, int w, int h)
    {
        var s = (float[])f.Clone(); Span<float> k = stackalloc float[9];
        for (int y = 1; y < h - 1; y++) for (int x = 1; x < w - 1; x++)
        {
            for (int j = 0; j < 9; j++) k[j] = s[(y + j / 3 - 1) * w + x + j % 3 - 1];
            k.Sort(); f[y * w + x] = k[4];
        }
    }

    static float[] Blur(float[] f, int w, int h, int r)
    {
        float[] t = new float[f.Length], o = new float[f.Length];
        for (int y = 0; y < h; y++)
        {
            float s = 0; for (int x = -r; x <= r; x++) s += f[y * w + Math.Clamp(x, 0, w - 1)];
            for (int x = 0; x < w; x++) { t[y * w + x] = s / (2 * r + 1); s += f[y * w + Math.Min(x + r + 1, w - 1)] - f[y * w + Math.Max(x - r, 0)]; }
        }
        for (int x = 0; x < w; x++)
        {
            float s = 0; for (int y = -r; y <= r; y++) s += t[Math.Clamp(y, 0, h - 1) * w + x];
            for (int y = 0; y < h; y++) { o[y * w + x] = s / (2 * r + 1); s += t[Math.Min(y + r + 1, h - 1) * w + x] - t[Math.Max(y - r, 0) * w + x]; }
        }
        return o;
    }
}
