using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 모르덴의 3D 몸(<c>own/bosses/morden.flesh</c>, 2026-12-27). <see cref="MordenBody"/> 의 장마다 자세 하나를 주성분의 합으로 줄여 담고, 그림의 여덟 방향마다 원화 윤곽에 맞춘 밀림과 자세마다의 밝기를 따로 둔다.
/// 여기에는 변하지 않는 자료만 있다. 지금 자세는 <see cref="FleshPose"/> 가 푼다. 굽는 법은 tools/UnitScalePack README "모르덴의 3D 몸".
/// </summary>
public sealed class FleshMesh
{
    public const string File = "own/bosses/morden.flesh";
    public const int Directions = 8;
    /// <summary>몸의 한 단위가 월드 px 로 몇인지.</summary>
    public const float Size = .97f;
    /// <summary>밝기를 바이트로 적을 때의 끝.</summary>
    public const float Bright = 1.75f;
    private const uint Magic = 0x314C464D;   // MFL1

    internal sealed class Part
    {
        public int Start, Count, Wide, Terms;
        public short[] Coarse = [];
        public sbyte[] Fine = [];
        public float[] Weights = [];
    }

    internal sealed class Side
    {
        public short[] Push = [];
        public sbyte[] Face = [], Glow = [];
        public byte[] Mean = [];
        public float[] Weights = [];
    }

    /// <summary>푸는 점, 그리는 점(그림이 갈라지는 자리에서 겹친다), 구운 자세, 밝기 성분의 수.</summary>
    public int Points { get; private init; }
    public int Shown { get; private init; }
    public int Poses { get; private init; }
    internal int GlowTerms { get; private init; }
    /// <summary>몸, 뿔, 수염, 허리천의 면 꼭짓점 수.</summary>
    public IReadOnlyList<int> Corners { get; private init; } = [];
    public ushort[] Facets { get; private init; } = [];
    /// <summary>그리는 점이 가리키는 푸는 점, 그림 자리(u/16000, v/60000), 부품 번호(1 몸, 2 뿔, 3 수염, 4 허리천).</summary>
    public ushort[] Source { get; private init; } = [];
    public ushort[] Pictures { get; private init; } = [];
    public byte[] Parts { get; private init; } = [];
    /// <summary>대기 자세의 자리(1/100 단위). 살 위를 흐르는 물기를 여기에 붙인다.</summary>
    public short[] Rest { get; private init; } = [];
    internal byte[] Belly { get; private init; } = [];
    internal ushort[] Near { get; private init; } = [];
    internal ushort[] Proxy { get; private init; } = [];
    internal int[] Faces { get; private init; } = [];
    internal int[] FacesAt { get; private init; } = [];
    internal short[] Mean { get; private init; } = [];
    internal Part[] Bodies { get; private init; } = [];
    internal Side[] Sides { get; private init; } = [];
    internal Vector3[] Views { get; private init; } = [];

    public static FleshMesh Read(Stream packed)
    {
        using var brotli = new BrotliStream(packed, CompressionMode.Decompress);
        using var memory = new MemoryStream(48 << 20);
        brotli.CopyTo(memory);
        ReadOnlySpan<byte> rest = memory.GetBuffer().AsSpan(0, (int)memory.Length);
        if (MemoryMarshal.Read<uint>(rest) != Magic) throw new InvalidDataException("모르덴의 몸 파일이 아니다");
        rest = rest[4..];
        var head = Take<int>(ref rest, 14);
        int points = head[0], hard = head[1], shown = head[2], poses = head[3], glow = head[6], wide = head[7];
        var mean = Take<short>(ref rest, points * 3);
        var bodies = new Part[2];
        for (int i = 0; i < 2; i++)
        {
            int terms = head[4 + i], count = (i == 0 ? hard : points - hard) * 3;
            bodies[i] = new Part
            {
                Start = i == 0 ? 0 : hard * 3, Count = count, Wide = wide, Terms = terms,
                Coarse = Take<short>(ref rest, wide * count), Fine = Take<sbyte>(ref rest, (terms - wide) * count), Weights = Take<float>(ref rest, poses * terms),
            };
        }
        var near = Take<ushort>(ref rest, points);
        var proxy = Take<ushort>(ref rest, points);
        var source = Take<ushort>(ref rest, shown);
        var pictures = Take<ushort>(ref rest, shown * 2);
        int corners = head[8] + head[9] + head[10] + head[11];
        var facets = Take<ushort>(ref rest, corners);
        var parts = Take<byte>(ref rest, shown);
        var belly = Take<byte>(ref rest, points);
        var idle = Take<short>(ref rest, points * 3);
        var views = Take<Vector3>(ref rest, Directions * 3);
        var sides = new Side[Directions];
        for (int d = 0; d < Directions; d++)
            sides[d] = new Side
            {
                Push = Take<short>(ref rest, points * 3), Face = Take<sbyte>(ref rest, points * 3), Mean = Take<byte>(ref rest, points),
                Glow = Take<sbyte>(ref rest, glow * points), Weights = Take<float>(ref rest, poses * glow),
            };
        if (rest.Length != 0) throw new InvalidDataException($"모르덴의 몸 파일이 {rest.Length}바이트 남는다");

        // 점마다 닿은 면의 목록. 법선을 여러 줄기에서 한꺼번에 모은다.
        var at = new int[points + 1];
        foreach (ushort c in facets) at[source[c] + 1]++;
        for (int i = 0; i < points; i++) at[i + 1] += at[i];
        var fill = at.AsSpan(0, points).ToArray();
        var faces = new int[corners];
        for (int i = 0; i < corners; i++) faces[fill[source[facets[i]]]++] = i / 3;
        return new FleshMesh
        {
            Points = points, Shown = shown, Poses = poses, GlowTerms = glow, Corners = [head[8], head[9], head[10], head[11]], Facets = facets, Source = source, Pictures = pictures,
            Parts = parts, Rest = idle, Belly = belly, Near = near, Proxy = proxy, Faces = faces, FacesAt = at, Mean = mean, Bodies = bodies, Sides = sides, Views = views,
        };

        static T[] Take<T>(ref ReadOnlySpan<byte> from, int count) where T : unmanaged
        {
            int size = count * Marshal.SizeOf<T>();
            var taken = new T[count];
            from[..size].CopyTo(MemoryMarshal.AsBytes(taken.AsSpan()));
            from = from[size..];
            return taken;
        }
    }

    /// <summary>대기 자세에서 <paramref name="rest"/>(몸의 틀)에 가장 가까운 점.</summary>
    public int Closest(Vector3 rest)
    {
        int best = 0;
        float least = float.MaxValue;
        for (int i = 0; i < Points; i++)
        {
            float far = Vector3.DistanceSquared(new Vector3(Rest[i * 3], Rest[i * 3 + 1], Rest[i * 3 + 2]) * .01f, rest);
            if (far < least) (best, least) = (i, far);
        }
        return best;
    }

    /// <summary>한 자세에서 점 하나의 자리(몸의 틀: 오른쪽, 앞, 위).</summary>
    public Vector3 At(int frame, int point)
    {
        var body = Bodies[point * 3 < Bodies[1].Start ? 0 : 1];
        int by = frame * body.Terms, at = point * 3 - body.Start;
        var p = new Vector3(Mean[point * 3], Mean[point * 3 + 1], Mean[point * 3 + 2]) * .005f;
        for (int k = 0; k < body.Terms; k++)
        {
            int i = (k < body.Wide ? k : k - body.Wide) * body.Count + at;
            p += (k < body.Wide ? new Vector3(body.Coarse[i], body.Coarse[i + 1], body.Coarse[i + 2]) : new Vector3(body.Fine[i], body.Fine[i + 1], body.Fine[i + 2])) * body.Weights[by + k];
        }
        return p;
    }

    /// <summary>방향의 자리 <paramref name="turn"/>(0~8, 45도가 1)에서 화면의 오른쪽과 위, 보는 이 쪽.</summary>
    internal (Vector3 Right, Vector3 Up, Vector3 Near) View(float turn)
    {
        int at = (int)turn;
        if (at == turn) return (Views[at % Directions * 3], Views[at % Directions * 3 + 1], Views[at % Directions * 3 + 2]);
        var (s, c) = MathF.SinCos(turn * MathF.Tau / Directions);
        return (Spin(Views[0], s, c), Spin(Views[1], s, c), Spin(Views[2], s, c));
    }

    internal static Vector3 Spin(Vector3 v, float s, float c) => new(v.X * c - v.Y * s, v.X * s + v.Y * c, v.Z);

    internal static void Add(Span<float> to, ReadOnlySpan<sbyte> from, float by)
    {
        int i = 0;
        if (Vector256.IsHardwareAccelerated)
        {
            ref float t = ref MemoryMarshal.GetReference(to);
            ref sbyte f = ref MemoryMarshal.GetReference(from);
            var m = Vector256.Create(by);
            for (; i <= to.Length - 32; i += 32)
            {
                var (low, high) = Vector256.Widen(Vector256.LoadUnsafe(ref f, (nuint)i));
                Four(ref t, i, low, m);
                Four(ref t, i + 16, high, m);
            }
        }
        for (; i < to.Length; i++) to[i] += from[i] * by;
    }

    internal static void Add(Span<float> to, ReadOnlySpan<short> from, float by)
    {
        int i = 0;
        if (Vector256.IsHardwareAccelerated)
        {
            ref float t = ref MemoryMarshal.GetReference(to);
            ref short f = ref MemoryMarshal.GetReference(from);
            var m = Vector256.Create(by);
            for (; i <= to.Length - 16; i += 16) Four(ref t, i, Vector256.LoadUnsafe(ref f, (nuint)i), m);
        }
        for (; i < to.Length; i++) to[i] += from[i] * by;
    }

    private static void Four(ref float to, int at, Vector256<short> from, Vector256<float> by)
    {
        var (low, high) = Vector256.Widen(from);
        (Vector256.LoadUnsafe(ref to, (nuint)at) + Vector256.ConvertToSingle(low) * by).StoreUnsafe(ref to, (nuint)at);
        (Vector256.LoadUnsafe(ref to, (nuint)at + 8) + Vector256.ConvertToSingle(high) * by).StoreUnsafe(ref to, (nuint)at + 8);
    }
}

/// <summary>지금 보이는 자세 하나. 장이나 방향이 바뀔 때 <see cref="Solve"/> 가 몸을 풀고, 그림을 그릴 때마다 <see cref="Shake"/> 가 살의 밀림을 얹는다.</summary>
public sealed class FleshPose(FleshMesh mesh)
{
    private const int Block = 6144;           // 한 줄기가 한 번에 푸는 수(셋의 배수)
    private const float Bend = 1.35f, Catch = .8f, Under = 9f;   // 휜 살이 보는 쪽을 조금 더 기울이고, 그만큼 밝기를 바꾼다. 그늘이 지는 높이
    private static readonly Vector3 Sun = new(-.374f, .366f, .852f);   // Flesh.fx 의 SunAt
    private readonly float[] _at = new float[mesh.Points * 3], _glow = new float[mesh.Points];
    private readonly Vector3[] _face = new Vector3[mesh.Facets.Length / 3], _out = new Vector3[mesh.Points], _along = new Vector3[mesh.Points];
    private readonly Vector3[] _shape = new Vector3[mesh.Points], _calm = new Vector3[mesh.Points], _place = new Vector3[mesh.Points], _normal = new Vector3[mesh.Points];
    private readonly float[] _shine = new float[mesh.Points];
    private int _frame = -1;
    private BodyStance _stance;

    /// <summary>푸는 점의 자리(발에서 잰 월드 px: 화면 오른쪽, 위, 보는 이 쪽)와 같은 틀의 법선, 밝기(<see cref="FleshMesh.Bright"/> 가 1).</summary>
    public ReadOnlySpan<Vector3> Place => _place;
    public ReadOnlySpan<Vector3> Normal => _normal;
    public ReadOnlySpan<float> Glow => _shine;
    /// <summary>방향의 밀림을 얹기 전의 자리(몸의 틀).</summary>
    internal ReadOnlySpan<float> Bare => _at;

    /// <summary>자세를 풀고 법선을 세우고 보는 방향의 밀림과 밝기를 얹는다. 장과 방향이 그대로면 아무것도 하지 않는다.</summary>
    /// <param name="frame">몇 번째 장(<see cref="MordenBody.Frame"/>).</param>
    /// <param name="stance">보이는 방향과 두 발. 여덟 방향의 사이에서는 이웃한 두 방향의 밀림과 밝기를 섞는다.</param>
    public void Solve(int frame, BodyStance stance)
    {
        if (frame == _frame && stance == _stance) return;
        (_frame, _stance) = (frame, stance);
        float turn = stance.At;
        bool square = stance.Square;
        int whole = (int)turn;
        float mix = turn - whole;
        FleshMesh.Side side = mesh.Sides[whole % FleshMesh.Directions], next = mesh.Sides[(whole + 1) % FleshMesh.Directions];
        for (int b = 0; b < mesh.Bodies.Length; b++)
        {
            var body = mesh.Bodies[b];
            int by = frame * body.Terms;
            Parallel.For(0, (body.Count + Block - 1) / Block, n =>
            {
                int from = n * Block, count = Math.Min(Block, body.Count - from);
                var to = _at.AsSpan(body.Start + from, count);
                var mean = mesh.Mean.AsSpan(body.Start + from, count);
                for (int i = 0; i < count; i++) to[i] = mean[i] * .005f;
                for (int k = 0; k < body.Terms; k++)
                    if (k < body.Wide) FleshMesh.Add(to, body.Coarse.AsSpan(k * body.Count + from, count), body.Weights[by + k]);
                    else FleshMesh.Add(to, body.Fine.AsSpan((k - body.Wide) * body.Count + from, count), body.Weights[by + k]);
            });
        }
        const int step = 4096;
        Parallel.For(0, (_glow.Length + step - 1) / step, n =>
        {
            int from = n * step, count = Math.Min(step, _glow.Length - from);
            var to = _glow.AsSpan(from, count);
            for (int i = 0; i < count; i++) to[i] = (side.Mean[from + i] + (next.Mean[from + i] - side.Mean[from + i]) * mix) * (FleshMesh.Bright / 255f);
            for (int k = 0; k < mesh.GlowTerms; k++)
            {
                FleshMesh.Add(to, side.Glow.AsSpan(k * _glow.Length + from, count), side.Weights[frame * mesh.GlowTerms + k] * (1f - mix));
                if (mix > 0f) FleshMesh.Add(to, next.Glow.AsSpan(k * _glow.Length + from, count), next.Weights[frame * mesh.GlowTerms + k] * mix);
            }
        });
        Parallel.For(0, (_face.Length + step - 1) / step, n =>
        {
            var at = MemoryMarshal.Cast<float, Vector3>(_at);
            for (int f = n * step; f < Math.Min((n + 1) * step, _face.Length); f++)
            {
                var a = at[mesh.Source[mesh.Facets[f * 3]]];
                _face[f] = Vector3.Cross(at[mesh.Source[mesh.Facets[f * 3 + 1]]] - a, at[mesh.Source[mesh.Facets[f * 3 + 2]]] - a);
            }
        });
        int blocks = (_out.Length + step - 1) / step;
        Parallel.For(0, blocks, n =>
        {
            var at = MemoryMarshal.Cast<float, Vector3>(_at);
            for (int v = n * step; v < Math.Min((n + 1) * step, _out.Length); v++)
            {
                var sum = Vector3.Zero;
                for (int j = mesh.FacesAt[v]; j < mesh.FacesAt[v + 1]; j++) sum += _face[mesh.Faces[j]];
                sum = _out[v] = Unit(sum);
                var edge = at[mesh.Near[v]] - at[v];
                _along[v] = Unit(edge - sum * Vector3.Dot(edge, sum));
            }
        });
        var (right, up, near) = mesh.View(turn);
        Parallel.For(0, blocks, n =>
        {
            var at = MemoryMarshal.Cast<float, Vector3>(_at);
            for (int v = n * step; v < Math.Min((n + 1) * step, _out.Length); v++)
            {
                int p = mesh.Proxy[v];
                Vector3 o = _out[p], t = _along[p], c = Vector3.Cross(o, t);
                Vector3 push = Three(side.Push, v), face = Three(side.Face, v);
                if (mix > 0f) (push, face) = (Vector3.Lerp(push, Three(next.Push, v), mix), Vector3.Lerp(face, Three(next.Face, v), mix));
                var place = at[v] + (o * push.X + t * push.Y + c * push.Z) * .005f;
                var normal = o * face.X + t * face.Y + c * face.Z;
                if (!square)
                {
                    var (s, k) = MathF.SinCos(-stance.Twist(place) * MathF.Tau / FleshMesh.Directions);
                    place.Z += stance.Rise(place);
                    (place, normal) = (FleshMesh.Spin(place, s, k), FleshMesh.Spin(normal, s, k));
                }
                _shape[v] = new Vector3(Vector3.Dot(place, right), Vector3.Dot(place, up), Vector3.Dot(place, near)) * FleshMesh.Size;
                _calm[v] = Unit(new Vector3(Vector3.Dot(normal, right), Vector3.Dot(normal, up), Vector3.Dot(normal, near)));
            }
        });
    }

    /// <summary>푼 자세에 출렁이는 살(<see cref="FleshJelly.Shape"/>)의 밀림을 얹어 <see cref="Place"/>·<see cref="Normal"/>·<see cref="Glow"/> 를 채운다. 살이 휘면 거죽이 보는 쪽과 받는 빛도 함께 바뀐다.</summary>
    /// <param name="alpha">두 틱 사이.</param>
    /// <param name="beard">따로 푼 수염. 없으면 구운 가닥 그대로다.</param>
    public void Shake(FleshJelly jelly, float alpha, FleshBeard? beard = null)
    {
        const int step = 4096;
        jelly.Shape(mesh, _frame, _stance.At, alpha, _out);
        var map = jelly.Map;
        Parallel.For(0, (_place.Length + step - 1) / step, k =>
        {
            var field = jelly.Field;
            int holds = map.Holds;
            for (int v = k * step; v < Math.Min((k + 1) * step, _place.Length); v++)
            {
                Vector3 by = default, x = default, y = default, z = default;
                for (int h = v * holds; h < (v + 1) * holds; h++)
                {
                    float w = map.Weight[h];
                    if (w == 0f) continue;
                    int at = map.Hold[h] * 4;
                    (by, x, y, z) = (by + field[at] * w, x + field[at + 1] * w, y + field[at + 2] * w, z + field[at + 3] * w);
                }
                var n = _calm[v];
                _place[v] = _shape[v] + by * (FleshMesh.Size / 255f);
                var lean = new Vector3(Vector3.Dot(n, x), Vector3.Dot(n, y), Vector3.Dot(n, z)) * (Bend / 255f);
                var bent = Unit(n - lean / (1f + lean.Length() * 1.2f));   // 많이 접힌 살이 뒤집힌 것처럼 번들거리지 않게 한다
                _normal[v] = bent;
                float pressed = Math.Clamp(1f - _at[v * 3 + 2] / Under, 0f, 1f) * MathF.Min(1f, by.Length() / (255f * 1.5f));   // 바닥 가까이 처진 살은 제 그늘에 든다
                _shine[v] = _glow[v] * Math.Clamp(1f + Vector3.Dot(bent - n, Sun) * Catch, .55f, 1.5f) * (1f - .65f * pressed);
            }
        });
        beard?.Shape(_place, _normal, _shine, alpha);
    }

    private static Vector3 Three(short[] from, int v) => new(from[v * 3], from[v * 3 + 1], from[v * 3 + 2]);
    private static Vector3 Three(sbyte[] from, int v) => new(from[v * 3], from[v * 3 + 1], from[v * 3 + 2]);
    private static Vector3 Unit(Vector3 v) => v / (v.Length() + 1e-9f);
}
