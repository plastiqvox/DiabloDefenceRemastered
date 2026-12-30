using System.Runtime.CompilerServices;

/// <summary>칸 하나를 배율 하나에서 칠한다. 대상 채널은 밝기순위 재질 결각도 가장자리.</summary>
sealed class Painter
{
    public const int Levels = 4;
    private const int Channels = 4, Kind = 1, Grain = 2;
    private const int Reach = 2;                        // 견주는 둘레의 반지름
    private const float LightWeight = 2.2f * 0.35f;     // 밝기 순위가 색에 견주어 갖는 무게
    private const float CrowdWeight = 0.3f;             // 같은 본보기 자리를 거듭 쓸 때의 벌점
    private const float Better = 0.7f;                  // 흩뿌려 찾은 자리는 이만큼 나아야 옮긴다
    private const float Follow = 1.15f;                 // 이웃과 이어지는 자리는 조금 못해도 따른다
    private const int Rows = 16;                        // 한 가지가 맡는 줄 수

    private readonly Sample _sample;
    private readonly Picture _target;
    private readonly Picture? _given;
    private readonly ParallelOptions _threads;
    private readonly int _level, _w, _h;
    private readonly byte[] _kinds;
    private readonly bool[] _open;
    private readonly int[] _match, _used;               // 점마다 고른 본보기 자리(−1 = 빈 점), 본보기 자리마다 쓰인 횟수
    private readonly float[] _cost;
    private readonly float _light, _crowd;
    private float[] _color;

    public static void Paint(Sample[] samples, string target, string result, string? given, ParallelOptions threads)
    {
        var targets = new Picture[Levels];
        var givens = new Picture?[Levels];
        for (int l = 0; l < Levels; l++)
        {
            targets[l] = l == 0 ? Picture.Read(target) : targets[l - 1].Half(Kind, Grain);
            givens[l] = l > 0 ? givens[l - 1]?.HalfGiven() : given is null ? null : Picture.Read(given);
        }
        Painter? last = null;
        for (int l = Levels - 1; l >= 0; l--)
        {
            var now = new Painter(samples[l], targets[l], givens[l], l, threads);
            now.Start(last);
            now.Search(coarsest: last is null);
            last = now;
        }
        new Picture(last!._w, last._h, 3, last._color).Write(result);
    }

    private Painter(Sample sample, Picture target, Picture? given, int level, ParallelOptions threads)
    {
        (_sample, _target, _given, _level, _threads) = (sample, target, given, level, threads);
        (_w, _h) = (target.W, target.H);
        int n = _w * _h;
        _kinds = new byte[n];
        for (int i = 0; i < n; i++) _kinds[i] = (byte)target.Data[i * Channels + Kind];
        _light = LightWeight * (level == 3 ? 1f : level == 2 ? 0.5f : level == 1 ? 0.22f : 0.1f);
        _crowd = MathF.Max(0.5f, _kinds.Count(k => k > 0 && sample.Pools[k].Length > 0) / (float)Math.Max(1, sample.Filled));
        _open = Open();
        _match = new int[n];
        _cost = new float[n];
        _color = new float[n * 3];
        _used = new int[sample.W * sample.H];
    }

    private bool Has(int p) => _given is not null && _given.Data[p * 4 + 3] > 0.5f;

    /// <summary>손댈 자리 = 아직 색이 없는 점과 그 둘레 세 칸. 나머지는 물려받은 색 그대로라 찾지 않는다.</summary>
    private bool[] Open()
    {
        var o = new bool[_w * _h];
        if (_given is null)
        {
            Array.Fill(o, true);
            return o;
        }
        for (int y = 0; y < _h; y++)
            for (int x = 0; x < _w; x++)
            {
                if (_kinds[y * _w + x] == 0 || Has(y * _w + x)) continue;
                for (int v = Math.Max(0, y - 3); v <= Math.Min(_h - 1, y + 3); v++)
                    for (int u = Math.Max(0, x - 3); u <= Math.Min(_w - 1, x + 3); u++) o[v * _w + u] = true;
            }
        return o;
    }

    private static uint Hash(uint x)
    {
        x ^= x >> 16;
        x *= 0x7feb352d;
        x ^= x >> 15;
        x *= 0x846ca68b;
        return x ^ x >> 16;
    }

    /// <summary>같은 재질에서 밝기 순위가 비슷한 본보기 자리 하나.</summary>
    private int Alike(int[] pool, int p, float jitter) => pool[(int)(Math.Clamp(_target.Data[p * Channels] + jitter, 0, 0.9999f) * pool.Length)];

    /// <summary>첫 자리: 굵은 배율에서 고른 자리를 두 배로 늘려 받고, 없으면 밝기가 비슷한 자리.</summary>
    private void Start(Painter? coarse)
    {
        Parallel.For(0, _h, _threads, y =>
        {
            for (int x = 0; x < _w; x++)
            {
                int p = y * _w + x, kind = _kinds[p];
                var pool = _sample.Pools[kind];
                if (kind == 0 || pool.Length == 0)
                {
                    _match[p] = -1;
                    continue;
                }
                int s = -1;
                if (coarse is not null)
                {
                    int c = coarse._match[Math.Min(y / 2, coarse._h - 1) * coarse._w + Math.Min(x / 2, coarse._w - 1)];
                    if (c >= 0)
                    {
                        int cx = c % coarse._sample.W * 2 + (x & 1), cy = c / coarse._sample.W * 2 + (y & 1);
                        if (cx < _sample.W && cy < _sample.H && _sample.Kinds[cy * _sample.W + cx] == kind) s = cy * _sample.W + cx;
                    }
                }
                if (s < 0) s = Alike(pool, p, ((Hash((uint)(p * 7 + _level * 131)) & 1023) / 1023f - 0.5f) * 0.12f);
                _match[p] = s;
            }
        });
        if (coarse is not null) Blend(9f);
    }

    private void Search(bool coarsest)
    {
        int rounds = _level == 0 ? 3 : _level == 1 ? 4 : 6;
        for (int round = 0; round < rounds; round++)
        {
            bool color = !(coarsest && round == 0);     // 맨 처음에는 견줄 색이 없다
            Array.Clear(_used);
            foreach (int s in _match)
                if (s >= 0) _used[s]++;
            Parallel.For(0, _h, _threads, y =>
            {
                for (int p = y * _w; p < (y + 1) * _w; p++)
                    if (_match[p] >= 0 && _open[p]) _cost[p] = Cost(p, _match[p], color);
            });
            for (int sweep = 0; sweep < 3; sweep++)
            {
                int dir = (sweep & 1) == 0 ? 1 : -1, seed = sweep + round * 7 + _level * 77;
                Parallel.For(0, (_h + Rows - 1) / Rows, _threads, block =>
                {
                    int y0 = block * Rows, y1 = Math.Min(_h, y0 + Rows);
                    for (int i = 0; i < y1 - y0; i++)
                        for (int j = 0; j < _w; j++)
                            Improve(dir > 0 ? j : _w - 1 - j, dir > 0 ? y0 + i : y1 - 1 - i, dir, seed, color);
                });
            }
            Blend(_level == 0 && round == rounds - 1 ? 20f : round < 1 ? 4f : 9f);
        }
    }

    /// <summary>점 하나의 본보기 자리를 더 닮은 곳으로 옮긴다.</summary>
    private void Improve(int x, int y, int dir, int seed, bool color)
    {
        int p = y * _w + x;
        if (_match[p] < 0 || !_open[p]) return;
        int best = _match[p], kind = _kinds[p], sw = _sample.W, sh = _sample.H;
        float cost = _cost[p];
        // 방금 지나온 이웃의 답을 결을 따라 한두 걸음 옮겨 본다
        for (int m = 0; m < 4; m++)
        {
            int ox = m == 0 ? -dir : m == 2 ? -dir * 3 : 0, oy = m == 1 ? -dir : m == 3 ? -dir * 3 : 0;
            int qx = x + ox, qy = y + oy;
            if ((uint)qx >= _w || (uint)qy >= _h) continue;
            int q = qy * _w + qx, near = _match[q];
            if (near < 0 || _kinds[q] != kind) continue;
            Turn(q, near, out float cos, out float sin);
            Try(near % sw + (int)MathF.Round(cos * -ox - sin * -oy), near / sw + (int)MathF.Round(sin * -ox + cos * -oy), Follow);
        }
        uint h = Hash((uint)(p * 31 + seed * 1009));
        bool wide = _level >= 2;
        if (wide)
        {
            int c = Alike(_sample.Pools[kind], p, ((h & 2047) / 2047f - 0.5f) * 0.2f);
            float d = Cost(p, c, color);
            if (d < cost * Better) (cost, best) = (d, c);
        }
        for (int r = wide ? sw / 8 : _level == 1 ? 6 : 3; r >= 1; r /= 3)
        {
            h = Hash(h + 17);
            uint span = (uint)(2 * r + 1);
            Try(best % sw + (int)(h % span) - r, best / sw + (int)((h >> 12) % span) - r, Better, again: true);
        }
        _match[p] = best;
        _cost[p] = cost;

        void Try(int cx, int cy, float ratio, bool again = false)
        {
            if ((uint)cx >= sw || (uint)cy >= sh) return;
            int c = cy * sw + cx;
            if ((c == best && !again) || _sample.Kinds[c] != kind) return;
            float d = Cost(p, c, color);
            if (d < cost * ratio) (cost, best) = (d, c);
        }
    }

    /// <summary>대상 점의 결을 본보기 자리의 결에 맞추는 회전.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Turn(int p, int s, out float cos, out float sin)
    {
        float a = _sample.Data[s * Sample.Channels + Sample.Grain] - _target.Data[p * Channels + Grain];
        a -= MathF.PI * MathF.Round(a / MathF.PI);
        cos = MathF.Cos(a);
        sin = MathF.Sin(a);
    }

    /// <summary>둘레가 얼마나 다른가: 밝기 순위와 지금 색의 차이. 재질이 다른 자리와 본보기 밖은 정해진 벌점.</summary>
    private float Cost(int p, int s, bool color)
    {
        int px = p % _w, py = p / _w, sw = _sample.W, sh = _sample.H, sx = s % sw, sy = s / sw;
        Turn(p, s, out float cos, out float sin);
        int kind = _kinds[p];
        float sum = 0, count = 0;
        var (from, kinds, want, now) = (_sample.Data, _sample.Kinds, _target.Data, _color);
        for (int dy = -Reach; dy <= Reach; dy++)
            for (int dx = -Reach; dx <= Reach; dx++)
            {
                int qx = px + dx, qy = py + dy;
                if ((uint)qx >= _w || (uint)qy >= _h) continue;
                int q = qy * _w + qx;
                if (_kinds[q] != kind) continue;
                int ux = sx + (int)MathF.Round(cos * dx - sin * dy), uy = sy + (int)MathF.Round(sin * dx + cos * dy);
                count++;
                if ((uint)ux >= sw || (uint)uy >= sh)
                {
                    sum += 0.5f;
                    continue;
                }
                int u = uy * sw + ux;
                if (kinds[u] != kind)
                {
                    sum += 0.35f;
                    continue;
                }
                float g = want[q * Channels] - from[u * Sample.Channels + Sample.Rank];
                sum += g * g * _light;
                if (!color) continue;
                float a = now[q * 3] - from[u * Sample.Channels], b = now[q * 3 + 1] - from[u * Sample.Channels + 1], c = now[q * 3 + 2] - from[u * Sample.Channels + 2];
                sum += a * a + b * b + c * c;
            }
        return sum / count + CrowdWeight * _used[s] / _crowd;
    }

    /// <summary>점마다 그 위에 겹친 조각들의 색을 섞는다. <paramref name="sharp"/> 가 클수록 가장 닮은 조각만 남는다. 물려받은 색은 그대로 둔다.</summary>
    private void Blend(float sharp)
    {
        var o = new float[_color.Length];
        Parallel.For(0, _h, _threads, y =>
        {
            for (int x = 0; x < _w; x++)
            {
                int q = y * _w + x;
                if (_match[q] < 0) continue;
                if (Has(q))
                {
                    for (int c = 0; c < 3; c++) o[q * 3 + c] = _given!.Data[q * 4 + c];
                    continue;
                }
                int kind = _kinds[q];
                float least = 1e9f;
                for (int dy = -Reach; dy <= Reach; dy++)
                    for (int dx = -Reach; dx <= Reach; dx++)
                    {
                        int px = x + dx, py = y + dy;
                        if ((uint)px >= _w || (uint)py >= _h) continue;
                        int p = py * _w + px;
                        if (_match[p] >= 0 && _kinds[p] == kind && _cost[p] < least) least = _cost[p];
                    }
                float r = 0, g = 0, b = 0, sum = 0;
                for (int dy = -Reach; dy <= Reach; dy++)
                    for (int dx = -Reach; dx <= Reach; dx++)
                    {
                        int px = x - dx, py = y - dy;
                        if ((uint)px >= _w || (uint)py >= _h) continue;
                        int p = py * _w + px, s = _match[p];
                        if (s < 0 || _kinds[p] != kind) continue;
                        Turn(p, s, out float cos, out float sin);
                        int ux = s % _sample.W + (int)MathF.Round(cos * dx - sin * dy), uy = s / _sample.W + (int)MathF.Round(sin * dx + cos * dy);
                        if ((uint)ux >= _sample.W || (uint)uy >= _sample.H) continue;
                        int u = uy * _sample.W + ux;
                        if (_sample.Kinds[u] != kind) continue;
                        float w = MathF.Exp(-sharp * (_cost[p] - least) / (least + 0.004f) - (dx * dx + dy * dy) * (sharp > 10 ? 0.9f : 0.1f));
                        sum += w;
                        r += w * _sample.Data[u * Sample.Channels];
                        g += w * _sample.Data[u * Sample.Channels + 1];
                        b += w * _sample.Data[u * Sample.Channels + 2];
                    }
                if (sum <= 0)
                {
                    int s = _match[q] * Sample.Channels;
                    (r, g, b, sum) = (_sample.Data[s], _sample.Data[s + 1], _sample.Data[s + 2], 1);
                }
                o[q * 3] = r / sum;
                o[q * 3 + 1] = g / sum;
                o[q * 3 + 2] = b / sum;
            }
        });
        _color = o;
    }
}
