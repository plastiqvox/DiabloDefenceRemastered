namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 모르덴의 수염과 옆머리(2027-01-01). 몸에 구워 둔 가는 가닥 열넷을 젖어 엉긴 굵은 덩어리 다섯(턱 셋, 두 귀 앞)으로 모으고, 덩어리마다 용수철로 뿌리에 매달아 틱마다 푼다.
/// 몸은 1/15초마다 끊겨 보이고 뿌리는 그 얼굴에 붙어 있지만, 끝은 늦게 따라와 이어서 출렁인다. 점의 수와 면은 몸 파일의 것을 그대로 쓰고 <see cref="FleshPose.Shake"/> 가 푼 자리와 법선, 밝기만 고쳐 적는다.
/// </summary>
public sealed class FleshBeard
{
    public const byte Part = 3;                                    // 몸 파일의 부품 번호
    public const int Locks = 14, Rings = 18, Round = 8;            // 가닥의 수, 가닥 하나의 고리와 고리의 점. 모형 도구 parts.py 의 LOCKS, LN, LA
    public const int Nodes = 7;                                    // 덩어리 하나를 푸는 마디. 첫 마디가 뿌리다
    private const float Spring = 94f, Drag = 8.1f;                 // 끝 마디의 용수철과 저항(무게로 나눈 값): 강성 75, 감쇠 6.5, 무게 .8
    private const float Stiff = 6f;                                // 뿌리 쪽 용수철은 끝의 몇 배인지
    private const int Slices = 2;                                  // 한 틱을 나눈 수
    private const float Loose = .06f;                              // 마디 사이가 늘거나 줄 수 있는 몫
    private const float Reach = .8f;                               // 제자리에서 벗어날 수 있는 거리(뿌리에서 잰 길이의 몫)
    private const float Leap = 40f;                                // 한 틱에 이보다 멀리 옮겨 갔으면 걸어간 것이 아니다
    private const float Fling = 9f;                                // 맞아서 밀릴 때 끝이 튀는 빠르기(밀린 거리의 배수)
    private const float Tilt = .5f, Rise = .8660254f;              // 위에서 30도로 내려다본다
    private static readonly Vector3 Sun = new(-.374f, .366f, .852f);   // Flesh.fx 의 SunAt

    // 덩어리마다 모이는 가닥(첫째가 심)과 굵기(몸의 단위)
    private static readonly (int[] Of, float Width)[] Clumps = [([1, 0, 2], 3.1f), ([4, 3], 2.4f), ([6, 7, 5], 3.1f), ([8, 9, 10], 2.6f), ([11, 12, 13], 2.6f)];
    public static int Count => Clumps.Length;

    private readonly FleshMesh _mesh;
    private readonly Vector3[] _path;
    private readonly int _first;
    private readonly int[] _skin;                                  // 덩어리가 파고들지 않게 살피는 얼굴과 가슴의 점
    private readonly Vector3[] _from, _to, _now, _was, _speed;     // 몸의 원점에서 잰 자리. 몸이 돌아도 돌지 않는 틀이다
    private readonly Vector3[] _spine = new Vector3[Rings], _way = new Vector3[Rings], _side = new Vector3[Rings];
    private readonly float[] _along = new float[Rings], _lit = new float[Rings];
    private int _tick = -1, _frame, _age, _span;
    private BodyStance _stance;
    private Vector2 _at;
    private float _height;

    /// <summary>모든 장에서 마디의 자리(몸의 틀)를 미리 뽑아 둔 것. 몸마다 새로 만들지 않도록 한 번만 부른다.</summary>
    public static Vector3[] Trace(FleshMesh mesh)
    {
        int first = First(mesh);
        var path = new Vector3[mesh.Poses * Clumps.Length * Nodes];
        Parallel.For(0, mesh.Poses, frame =>
        {
            Span<Vector3> middle = stackalloc Vector3[Rings];
            for (int c = 0; c < Clumps.Length; c++)
            {
                for (int k = 0; k < Rings; k++)
                {
                    middle[k] = Gather(c, i =>
                    {
                        int p = first + (i * Rings + k) * Round;
                        return (mesh.At(frame, p) + mesh.At(frame, p + Round / 2)) * .5f;
                    });
                }
                for (int m = 0; m < Nodes; m++) path[(frame * Clumps.Length + c) * Nodes + m] = On(middle, (float)m / (Nodes - 1));
            }
        });
        return path;
    }

    // 심을 따르되 엉겨 붙은 가닥들 쪽으로 반쯤 끌린다.
    private static Vector3 Gather(int clump, Func<int, Vector3> at)
    {
        var of = Clumps[clump].Of;
        var sum = Vector3.Zero;
        foreach (int i in of) sum += at(i) / of.Length;
        return Vector3.Lerp(at(of[0]), sum, .5f);
    }

    private static Vector3 On(ReadOnlySpan<Vector3> line, float along)
    {
        float at = along * (line.Length - 1);
        int i = Math.Min((int)at, line.Length - 2);
        return Vector3.Lerp(line[i], line[i + 1], at - i);
    }

    private static int First(FleshMesh mesh)
    {
        int first = int.MaxValue, last = -1;
        for (int i = 0; i < mesh.Shown; i++)
            if (mesh.Parts[i] == Part) (first, last) = (Math.Min(first, mesh.Source[i]), Math.Max(last, mesh.Source[i]));
        if (last - first + 1 != Locks * Rings * Round) throw new InvalidDataException($"수염의 점이 {last - first + 1}개다");
        return first;
    }

    /// <summary>그림의 가닥에서 결이 촘촘한 데만 덩어리에 두른다.</summary>
    public static Vector2 Picture(Vector2 uv)
    {
        float middle = (MathF.Floor(uv.X * 10f) + .5f) / 10f;
        return new(middle + (uv.X - middle) * .8f, uv.Y * .5f);
    }

    public FleshBeard(FleshMesh mesh, Vector3[] path)
    {
        (_mesh, _path, _first) = (mesh, path, First(mesh));
        int n = Clumps.Length * Nodes;
        (_from, _to, _now, _was, _speed) = (new Vector3[n], new Vector3[n], new Vector3[n], new Vector3[n], new Vector3[n]);
        var skin = new List<int>();
        for (int i = 0; i < _first; i += 7)
            if (mesh.Rest[i * 3 + 2] is > 3000 and < 6600 && mesh.Rest[i * 3 + 1] > 0 && Math.Abs((int)mesh.Rest[i * 3]) < 1500) skin.Add(i);
        _skin = [.. skin];
    }

    /// <summary>두 틱 사이 <paramref name="alpha"/> 에서 마디가 얼굴에 붙은 제자리에서 벗어난 거리(몸의 단위).</summary>
    public float Stray(int clump, int node, float alpha = 1f)
    {
        int i = clump * Nodes + node;
        return Vector3.Distance(Vector3.Lerp(_was[i], _now[i], alpha), _to[i]);
    }

    /// <summary>스테이지 시계 <paramref name="tick"/> 까지 푼다. 인수는 <see cref="FleshJelly.Advance"/> 와 같다.</summary>
    public void Advance(int tick, int frame, BodyStance stance, Vector2 at, float height, bool still)
    {
        int ticks = tick - _tick;
        if (_tick < 0 || ticks is < 0 or > 30)
        {
            Stand(frame, stance);
            _to.CopyTo(_from, 0);
            _to.CopyTo(_now, 0);
            _to.CopyTo(_was, 0);
            Array.Clear(_speed);
            (_tick, _frame, _stance, _age, _span, _at, _height) = (tick, frame, stance, 0, 4, at, height);
            return;
        }
        if (ticks == 0) return;
        var moved = at - _at;
        if (moved.LengthSquared() > Leap * Leap * ticks * ticks) moved = Vector2.Zero;
        var step = Floor(moved, height - _height) / ticks;
        (_tick, _at, _height) = (tick, at, height);
        if (still)
        {
            _now.CopyTo(_was, 0);
            Array.Clear(_speed);
            return;
        }
        if (frame != _frame || stance != _stance)
        {
            // 앞 장이 보인 틱 수만큼에 걸쳐 새 자리로 끌려간다. 얼굴이 한 장에 뛴 거리가 채찍질이 되지 않는다.
            float u = Math.Min(1f, (float)_age / _span);
            for (int i = 0; i < _to.Length; i++) _from[i] = Vector3.Lerp(_from[i], _to[i], u);
            _span = _age is >= 2 and <= 12 ? _age : 4;
            (_frame, _stance, _age) = (frame, stance, 0);
            Stand(frame, stance);
        }
        for (int t = 0; t < ticks; t++)
        {
            _now.CopyTo(_was, 0);
            float u = Math.Min(1f, ++_age / (float)_span);
            for (int s = 1; s <= Slices; s++) Solve(u, step / Slices, World.Dt / Slices);
        }
    }

    /// <summary>맞아서 몸이 <paramref name="push"/>(월드 px) 밀렸다. 끝이 그쪽으로 튄다.</summary>
    public void Jolt(Vector2 push)
    {
        var to = Floor(push, 0f) * Fling;
        for (int i = 0; i < _speed.Length; i++) _speed[i] += to * ((float)(i % Nodes) / (Nodes - 1));
    }

    // 화면에서 옮겨 간 거리를 푸는 틀(방향 0 의 몸)로 옮긴다.
    private Vector3 Floor(Vector2 moved, float up) => (_mesh.Views[0] * moved.X + Vector3.Normalize(_mesh.Views[2] with { Z = 0f }) * (moved.Y / Tilt) + new Vector3(0f, 0f, up / Rise)) / FleshMesh.Size;

    // 그 장의 얼굴에 붙은 제자리를 적는다. 비틀린 몸은 FleshPose.Solve 와 같게 돌린다.
    private void Stand(int frame, BodyStance stance)
    {
        for (int i = 0; i < _to.Length; i++)
        {
            var p = _path[frame * _to.Length + i];
            float twist = stance.Square ? 0f : stance.Twist(p);
            if (!stance.Square) p.Z += stance.Rise(p);
            var (s, c) = MathF.SinCos(-(stance.At + twist) * MathF.Tau / FleshMesh.Directions);
            _to[i] = FleshMesh.Spin(p, s, c);
        }
    }

    private void Solve(float u, Vector3 step, float dt)
    {
        for (int c = 0; c < Clumps.Length; c++)
        {
            int root = c * Nodes;
            float far = 0f;
            var above = _now[root] = Vector3.Lerp(_from[root], _to[root], u);
            var before = above;
            for (int m = 1; m < Nodes; m++)
            {
                int i = root + m;
                var rest = Vector3.Lerp(_from[i], _to[i], u);
                float long_ = Vector3.Distance(rest, before), own = (float)(m - 1) / (Nodes - 2), k = Spring * float.Lerp(Stiff, 1f, own), drag = Drag * float.Lerp(MathF.Sqrt(Stiff) * 1.4f, 1f, own);
                (before, far) = (rest, far + long_);
                var from = _now[i] - step;                       // 몸이 옮겨 간 만큼 뒤에 남는다
                var v = _speed[i];
                v += (k * (rest - from) - drag * v) * dt;
                var p = from + v * dt;
                var bent = p;
                var off = p - rest;
                float stray = off.Length(), most = Reach * far;
                if (stray > 1e-4f) p = rest + off * (MathF.Tanh(stray / most) * most / stray);
                var link = p - above;
                float now = link.Length();
                if (now > 1e-4f) p = above + link * (Math.Clamp(now, long_ * (1f - Loose), long_ * (1f + Loose)) / now);
                _speed[i] = v + (p - bent) / dt * .25f;          // 끌려온 몫을 다 실으면 고무줄처럼 튄다
                _now[i] = above = p;
            }
        }
    }

    /// <summary>푼 덩어리를 화면의 자리(<see cref="FleshPose.Place"/> 와 같은 틀)로 펴서 구운 가닥의 점을 고쳐 적는다.</summary>
    public void Shape(Span<Vector3> place, Span<Vector3> normal, Span<float> shine, float alpha)
    {
        Vector3 right = _mesh.Views[0], up = _mesh.Views[1], near = _mesh.Views[2];
        Span<Vector3> away = stackalloc Vector3[Nodes];
        for (int c = 0; c < Clumps.Length; c++)
        {
            var (of, wide) = Clumps[c];
            float width = wide * FleshMesh.Size;
            for (int k = 0; k < Rings; k++)
            {
                var sum = Vector3.Zero;
                float lit = 0f;
                foreach (int i in of)
                {
                    var at = Middle(place, shine, i, k, out float glow);
                    (sum, lit) = (sum + at / of.Length, lit + glow / of.Length);
                }
                (_spine[k], _lit[k]) = (Vector3.Lerp(Middle(place, shine, of[0], k, out _), sum, .5f), lit);
            }
            // 뿌리는 보이는 얼굴에 붙이고, 그 아래는 푼 자리로 늘어나지 않게 끌어 온다.
            int root = c * Nodes;
            away[0] = Vector3.Zero;
            Vector3 above = _to[root], held = above;
            for (int m = 1; m < Nodes; m++)
            {
                int i = root + m;
                float long_ = Vector3.Distance(_to[i], held);
                held = _to[i];
                var link = Vector3.Lerp(_was[i], _now[i], alpha) - above;
                float now = link.Length();
                above += now > 1e-4f ? link * (Math.Clamp(now, long_ * (1f - Loose), long_ * (1f + Loose)) / now) : Vector3.Zero;
                var off = above - held;
                away[m] = new Vector3(Vector3.Dot(off, right), Vector3.Dot(off, up), Vector3.Dot(off, near)) * FleshMesh.Size;
                away[m] += Clear(On(_spine, (float)m / (Nodes - 1)) + away[m], width * .42f, place, normal) * MathF.Min(1f, (m - 1) * .5f);
            }
            for (int k = 0; k < Rings; k++) _spine[k] += Soft(away, (float)k / (Rings - 1));
            var side = place[_first + of[0] * Rings * Round] - Middle(place, shine, of[0], 0, out _);
            for (int k = 0; k < Rings; k++)
            {
                var way = _way[k] = Vector3.Normalize(_spine[Math.Min(Rings - 1, k + 1)] - _spine[Math.Max(0, k - 1)] + new Vector3(0f, -1e-4f, 0f));
                side -= way * Vector3.Dot(side, way);
                _side[k] = side = Vector3.Normalize(side.LengthSquared() > 1e-6f ? side : Vector3.Cross(way, Vector3.UnitZ) + new Vector3(1e-4f, 0f, 0f));
                _along[k] = k == 0 ? 0f : _along[k - 1] + Vector3.Distance(_spine[k], _spine[k - 1]);
            }
            float shaded = MathF.Min(.4f * _along[Rings - 1], 1.3f * width);
            for (int s = 0; s < of.Length; s++)
            {
                var (reach, thick, off, turn) = IsellaWeave.Strings[s];
                for (int k = 0; k < Rings; k++)
                {
                    float own = (float)k / (Rings - 1), along = own * reach, at = along * (Rings - 1);
                    int i = Math.Min((int)at, Rings - 2);
                    Vector3 way = Vector3.Normalize(Vector3.Lerp(_way[i], _way[i + 1], at - i)), x = Vector3.Normalize(Vector3.Lerp(_side[i], _side[i + 1], at - i)), y = Vector3.Cross(way, x);
                    var (sin, cos) = MathF.SinCos(turn + along * 2.6f + c);
                    var middle = Vector3.Lerp(_spine[i], _spine[i + 1], at - i) + (x * cos + y * sin) * (width * off * (.5f + 1.3f * own * own));   // 엉긴 갈래가 끝에서 벌어진다
                    float half = width * thick * (.55f + .45f * MathF.Min(1f, own * 4f)) * MathF.Pow(1f - own * own, .85f) + .03f;
                    // 살에 묻힌 뿌리는 어둡다. 구운 밝기는 얼굴과 배가 드리운 그늘을 담고 있어 그대로 쓴다.
                    float down = float.Lerp(_along[i], _along[i + 1], at - i), lit = _lit[i] * float.Lerp(.5f, 1f, MathF.Min(1f, down / shaded));
                    for (int j = 0; j < Round; j++)
                    {
                        var (sine, cosine) = MathF.SinCos(j * MathF.Tau / Round);
                        var n = x * cosine + y * sine;
                        int p = _first + (of[s] * Rings + k) * Round + j;
                        (place[p], normal[p], shine[p]) = (middle + n * half, n, lit * (.72f + .5f * MathF.Max(0f, Vector3.Dot(n, Sun))));
                    }
                }
            }
        }
    }

    private Vector3 Middle(ReadOnlySpan<Vector3> place, ReadOnlySpan<float> shine, int lock_, int ring, out float glow)
    {
        int p = _first + (lock_ * Rings + ring) * Round;
        glow = 0f;
        for (int j = 0; j < Round; j++) glow += shine[p + j] / Round;
        return (place[p] + place[p + Round / 2]) * .5f;
    }

    // 마디 사이를 매끈하게 잇는다.
    private static Vector3 Soft(ReadOnlySpan<Vector3> nodes, float along)
    {
        float at = along * (nodes.Length - 1);
        int i = Math.Min((int)at, nodes.Length - 2);
        float u = at - i;
        Vector3 a = nodes[Math.Max(0, i - 1)], b = nodes[i], c = nodes[i + 1], d = nodes[Math.Min(nodes.Length - 1, i + 2)];
        return .5f * (2f * b + (c - a) * u + (2f * a - 5f * b + 4f * c - d) * (u * u) + (3f * b - a - 3f * c + d) * (u * u * u));
    }

    // 살을 파고든 만큼 거죽 밖으로 민다.
    private Vector3 Clear(Vector3 at, float room, ReadOnlySpan<Vector3> place, ReadOnlySpan<Vector3> normal)
    {
        int best = -1;
        float least = 12f * 12f;
        foreach (int i in _skin)
        {
            float far = Vector3.DistanceSquared(place[i], at);
            if (far < least) (best, least) = (i, far);
        }
        return best < 0 ? Vector3.Zero : normal[best] * MathF.Max(0f, room - Vector3.Dot(at - place[best], normal[best]));
    }
}
