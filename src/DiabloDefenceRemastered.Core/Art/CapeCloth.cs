namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 어깨에 걸린 깃 망토의 천 풀이(XPBD). 줄(위 → 끝단) × 칸(둘레) 격자이고 맨 위 몇 줄은 몸을 따라간다. 자리는 몸 좌표(x 오른쪽, y 앞, z 위, 월드 px)이다.
/// 그림에만 쓰고 판의 규칙에는 쓰지 않는다. 난수가 없어 같은 움직임에는 같은 결과가 나온다. 원본은 <c>tools/PilgrimSprites/cloth.py</c>.
/// </summary>
public sealed class CapeCloth
{
    /// <summary>한 번에 나아가는 시간(초).</summary>
    public const float Dt = 1f / 60f;

    private const float Gravity = 520f, Drag = 3.4f, Light = .84f;             // Light: 깃이라 가벼워 중력에서 덜어 내는 몫
    private const float Stretch = 2e-6f, Shear = 8e-5f, Bend = 4e-5f;          // 잡아당김·비틀림·접힘의 무름
    private const float Thick = .7f, Floor = .35f, TopSpeed = 300f;
    private const float Hem = 34f;                                             // 이 아래를 끝단으로 본다
    private const float Loose = .6f, Rear = .9f;                               // 등 한가운데 긴 깃이 제 모양으로 돌아가려는 힘과 몸을 따라가는 몫에서 덜어 내는 몫
    private const float Catch = 14f, Kick = 70f;                               // 들리는 뒤꿈치에 걸린 자락이 올라가는 세기와, 그 뒤꿈치 빠르기의 끝(px/초)
    private const float MostTwist = .8f;                                       // 그림 속 몸이 먼저 돌았을 때 끝단이 남는 각의 끝(라디안)
    private const int Sub = 8;

    private readonly record struct Link(int A, int B, float Length, float Soft);

    private readonly int _rows, _cols, _pinned;
    private readonly Vector3[] _rest, _x, _v, _old, _pull, _from;
    private readonly float[] _reach, _hold, _ride;
    private readonly Link[] _links;

    /// <param name="rest">펼친 모양. 이은 길이의 기준이다.</param>
    /// <param name="pinned">몸에 붙은 줄 수.</param>
    public CapeCloth(Vector3[] rest, int rows, int cols, int pinned)
    {
        if (rest.Length != rows * cols || pinned < 1 || pinned >= rows) throw new ArgumentException("망토 격자의 크기가 맞지 않다");
        (_rest, _rows, _cols, _pinned) = (rest, rows, cols, pinned);
        int n = rest.Length;
        (_x, _v, _old, _pull, _from) = ((Vector3[])rest.Clone(), new Vector3[n], new Vector3[n], new Vector3[n], new Vector3[cols * pinned]);
        (_reach, _hold, _ride) = (new float[n], new float[n], new float[n]);
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
            {
                int i = r * cols + c;
                _reach[i] = r < pinned ? 0f : _reach[i - cols] + 1.02f * Vector3.Distance(rest[i], rest[i - cols]);
                // 깃대가 있어 접히지 않고 제 모양으로 돌아가려 한다. 위쪽은 어깨를 거의 따라가고 끝단은 늦게 온다
                _hold[i] = 6f + 9f * Smooth(20f, 58f, rest[i].Z);
                _ride[i] = .25f + .6f * Smooth(30f, 62f, rest[i].Z);
                // 등 한가운데의 긴 깃은 양옆보다 헐거워 늦게 오르내린다
                float mid = MathF.Cos(MathF.PI * Math.Clamp((c / (cols - 1f) - .5f) * 2.6f, -.5f, .5f)) * Smooth(58f, 22f, rest[i].Z);
                (_hold[i], _ride[i]) = (_hold[i] * (1f - Loose * mid), _ride[i] * (1f - Rear * mid));
            }
        var links = new List<Link>();
        // 이웃한 이음을 잇따라 풀면 한쪽으로 쏠리므로 하나씩 걸러 두 번에 나눈다
        void Join(int step, int down, float soft)
        {
            for (int part = 0; part < 2; part++)
                for (int r = 0; r + down < rows; r++)
                    for (int c = Math.Max(0, -step); c + Math.Max(0, step) < cols; c++)
                    {
                        if ((down > 0 ? r / down : c / step) % 2 != part || r + down < pinned) continue;
                        int a = r * cols + c, b = (r + down) * cols + c + step;
                        links.Add(new Link(a, b, Vector3.Distance(rest[a], rest[b]), soft));
                    }
        }
        Join(1, 0, Stretch);
        Join(0, 1, Stretch);
        Join(1, 1, Shear);
        Join(-1, 1, Shear);
        Join(2, 0, Bend);
        Join(0, 2, Bend);
        _links = [.. links];
    }

    public ReadOnlySpan<Vector3> Points => _x;
    /// <summary>끝단이 공기를 가르는 빠르기(px/초). 아래쪽 자락의 평균이고 소리를 여기에 맞춘다(<see cref="Audio.CapeRustle"/>).</summary>
    public float Sweep { get; private set; }
    public ReadOnlySpan<Vector3> Rest => _rest;

    private static float Smooth(float a, float b, float x) { x = Math.Clamp((x - a) / (b - a), 0f, 1f); return x * x * (3f - 2f * x); }

    /// <summary>몸에 붙어 간 자리에서 다시 시작한다.</summary>
    public void Reset(CapeBody body)
    {
        for (int i = 0; i < _x.Length; i++) _x[i] = body.Carry(_rest[i]);
        Array.Clear(_v);
        Sweep = 0f;
    }

    /// <summary>몸이 <paramref name="angle"/>(라디안)만큼 돌았다. 천은 세상에 남으려 하므로 몸에서 보면 거꾸로 돈다.</summary>
    public void Turn(float angle)
    {
        var (sin, cos) = MathF.SinCos(-angle);
        for (int i = 0; i < _x.Length; i++)
        {
            var (p, v) = (_x[i], _v[i]);
            _x[i] = new(p.X * cos - p.Y * sin, p.X * sin + p.Y * cos, p.Z);
            _v[i] = new(v.X * cos - v.Y * sin, v.X * sin + v.Y * cos, v.Z);
        }
    }

    /// <summary>
    /// 그림 속 몸이 천을 푸는 몸보다 <paramref name="ahead"/>(라디안)만큼 먼저 돌아 있을 때 그 점을 그릴 자리(그림 속 몸에서 본 좌표).
    /// 어깨와 등의 깃은 몸을 따라가고, 아래쪽 끝단은 세상에 남은 채 늦게 따라온다. 그대로 얹으면 긴 깃까지 한 번에 돌아 튀어 보인다.
    /// </summary>
    public Vector3 Trailing(int point, float ahead, float dip = 0f)
    {
        var p = _x[point];
        // 돌아서며 몸을 낮출 때 발목이 보이도록 긴 깃만 모아 든다. 천의 속도와 어깨 고정점은 그대로 둔다.
        if (dip > 0f && point >= _pinned * _cols)
        {
            float lift = dip * Smooth(42f, 16f, _rest[point].Z);
            p.X *= 1f - .10f * lift;
            p.Z += 4.5f * lift;
        }
        float angle = Math.Clamp(ahead, -MostTwist, MostTwist) * Smooth(46f, 18f, _rest[point].Z);
        if (angle == 0f) return p;
        var (sin, cos) = MathF.SinCos(-angle);
        return new(p.X * cos - p.Y * sin, p.X * sin + p.Y * cos, p.Z);
    }

    /// <summary>
    /// 자세가 사이 없이 <paramref name="from"/> 에서 <paramref name="to"/> 로 갈아 끼워졌다. 어깨 쪽 천은 몸과 함께 옮기고 끝단은 조금만 옮긴다.
    /// 천이 뒤늦게 따라오게 두면 그동안 어깨와 등이 망토를 뚫고 나온다.
    /// </summary>
    public void Jump(CapeBody from, CapeBody to)
    {
        for (int i = 0; i < _x.Length; i++) _x[i] += (to.Carry(_rest[i]) - from.Carry(_rest[i])) * (.2f + .8f * Smooth(18f, 50f, _rest[i].Z));
    }

    /// <summary>몸이 갑자기 빨라지거나 멎었다. 천에 남은 빠르기를 몸에서 본 <paramref name="speed"/>(px/초)만큼 더한다. 몸에 붙은 줄은 그대로다.</summary>
    public void Nudge(Vector3 speed)
    {
        for (int i = _pinned * _cols; i < _v.Length; i++) _v[i] += speed * Smooth(58f, 24f, _rest[i].Z);
    }

    /// <summary>한 걸음(<see cref="Dt"/>). 몸은 <paramref name="from"/> 에서 <paramref name="to"/> 로 가고, <paramref name="wind"/> 는 몸에서 본 바람(px/초)이다.</summary>
    /// <param name="free">몸이 크게 도는 중이라 자락이 팔과 지팡이에 걸리지 않는다. 걸리면 끝이 어깨 위로 솟는다.</param>
    /// <param name="wrap">몸을 돌아 앞섶을 덮지 못하게 막는 몫(0~1).</param>
    /// <param name="aloft">등 뒤 끝단이 적어도 들려 있을 각(라디안). 곧게 드리우면 0이다.</param>
    public void Step(CapeBody from, CapeBody to, Vector3 wind, bool free = false, float wrap = 0f, float aloft = 0f)
    {
        const float h = Dt / Sub, damp = Drag * h;
        int pins = _pinned * _cols;
        _x.AsSpan(0, pins).CopyTo(_from);
        wind.Z += Gravity * Light / Drag;
        for (int i = pins; i < _x.Length; i++)
        {
            var goal = to.Carry(_rest[i]);
            _pull[i] = wind + (goal - from.Carry(_rest[i])) * (_ride[i] / Dt) + (goal - _x[i]) * _hold[i];
            if (_rest[i].Z < 34f) _pull[i].Z += Lifted(from, to, i);
        }
        for (int s = 0; s < Sub; s++)
        {
            float u = (s + 1f) / Sub;
            for (int i = 0; i < pins; i++)
            {
                _old[i] = _x[i];
                _x[i] = Vector3.Lerp(_from[i], to.Carry(_rest[i]), u);
            }
            for (int i = pins; i < _x.Length; i++)
            {
                var v = _v[i];
                v.Z -= Gravity * h;
                v += (_pull[i] - v) * damp;
                _old[i] = _x[i];
                _x[i] += v * h;
            }
            foreach (ref readonly var link in _links.AsSpan())
            {
                ref var a = ref _x[link.A];
                ref var b = ref _x[link.B];
                float wa = link.A < pins ? 0f : 1f, wb = link.B < pins ? 0f : 1f;
                var d = a - b;
                float n = d.Length() + 1e-9f;
                d *= (n - link.Length) / (n * (wa + wb + link.Soft / (h * h)));
                a -= d * wa;
                b += d * wb;
            }
            for (int i = pins; i < _x.Length; i++)
            {
                // 위에서부터 잰 길이보다 멀어지지 않는다
                var root = _x[(_pinned - 1) * _cols + i % _cols];
                var d = _x[i] - root;
                float far = d.LengthSquared();
                if (far > _reach[i] * _reach[i]) _x[i] = root + d * (_reach[i] / MathF.Sqrt(far));
            }
            Collide(from, to, u, h, pins, free);
        }
        if (wrap > 0f) Unwrap(to, wrap, pins);
        if (aloft > 0f) Hoist(to, aloft, pins);
        float sum = 0f;
        int low = 0;
        for (int i = pins; i < _x.Length; i++)
        {
            if (_rest[i].Z > Hem) continue;
            sum += _v[i].Length();
            low++;
        }
        Sweep = low > 0 ? sum / low : 0f;
    }

    // 뛰다 돌아서면 맞바람이 잠깐 멎어 날리던 망토가 골반과 두 다리를 덮으며 처진다. 위에서부터 마디마다 뒤로 들어 이어 붙이므로 길이는 그대로다. 이미 더 들린 마디는 돌리지 않는다
    private void Hoist(CapeBody to, float aloft, int pins)
    {
        for (int i = pins; i < _x.Length; i++)
        {
            var home = to.Carry(_rest[i]) - to.Carry(new Vector3(0f, 0f, _rest[i].Z));
            float least = aloft * Smooth(60f, 44f, _rest[i].Z) * Smooth(-.7f, .2f, -home.Y / MathF.Max(1f, MathF.Sqrt(home.X * home.X + home.Y * home.Y)));
            int up = i - _cols;
            var d = _x[i] - (up < pins ? _x[up] : _old[up]);
            _old[i] = _x[i];
            float now = MathF.Atan2(-d.Y, -d.Z);
            var (sin, cos) = now < least && now > -MathF.PI / 2f ? MathF.SinCos(least - now) : (0f, 1f);
            var v = _v[i];
            _x[i] = _x[up] + new Vector3(d.X, d.Y * cos + d.Z * sin, d.Z * cos - d.Y * sin);
            _v[i] = new(v.X, v.Y * cos + v.Z * sin, v.Z * cos - v.Y * sin);
        }
    }

    // 몸이 휙 돌면 뒤에 남은 천이 옆구리를 돌아 가슴과 허리를 덮는다. 제 자리보다 앞섶 쪽으로 넘어온 깃은 몸과 함께 돌린다. 등 쪽으로는 막지 않는다
    private void Unwrap(CapeBody to, float wrap, int pins)
    {
        for (int i = pins; i < _x.Length; i++)
        {
            float z = _rest[i].Z;
            var axis = to.Carry(new Vector3(0f, 0f, z));
            var (home, d) = (to.Carry(_rest[i]) - axis, _x[i] - axis);
            if (home.X * home.X + home.Y * home.Y < 4f || d.X * d.X + d.Y * d.Y < 4f) continue;
            // 등 한가운데가 0이고 양옆으로 갈수록 크다. 앞섶의 한가운데를 넘어간 깃이 반대쪽에서 온 것으로 읽히지 않게 제 자리에서 돈 만큼으로 잰다
            float rest = MathF.Atan2(home.X, -home.Y), now = rest + MathF.IEEERemainder(MathF.Atan2(d.X, -d.Y) - rest, MathF.Tau);
            float side = Math.Clamp(rest / .5f, -1f, 1f), slack = .12f + .4f * Smooth(48f, 16f, z), wide = slack + .8f;
            float right = rest + slack + (wide - slack) * (1f - MathF.Max(0f, side)), left = rest - slack - (wide - slack) * (1f + MathF.Min(0f, side));
            right += (rest + MathF.PI - right) * (1f - wrap);
            left += (rest - MathF.PI - left) * (1f - wrap);
            float kept = Math.Clamp(now, left, right);
            if (kept == now) continue;
            var (sin, cos) = MathF.SinCos(kept - now);
            var v = _v[i];
            _x[i] = axis + new Vector3(d.X * cos - d.Y * sin, d.X * sin + d.Y * cos, d.Z);
            _v[i] = new(v.X * cos - v.Y * sin, v.X * sin + v.Y * cos, v.Z);
        }
    }

    // 뒤로 빠지며 들리는 발의 뒤꿈치에 그쪽 자락이 걸려 올라가 뒤꿈치가 드러난다. 발이 앞으로 가 버리면 놓여 늦게 내려온다
    private float Lifted(CapeBody from, CapeBody to, int i)
    {
        float lift = 0f;
        for (int k = 1; k <= 3; k += 2)
        {
            var heel = to.B[k];
            float rise = (heel.Z - from.B[k].Z) / Dt;
            if (rise > 0f && heel.Y < -4f && _x[i].Y < 0f) lift += MathF.Min(rise, Kick) * MathF.Max(0f, 1f - MathF.Abs(_x[i].X - heel.X) / 11f);
        }
        return Catch * lift * Smooth(34f, 14f, _rest[i].Z);
    }

    private void Collide(CapeBody from, CapeBody to, float u, float h, int pins, bool free)
    {
        Span<Vector3> root = stackalloc Vector3[CapeBody.Capsules], axis = stackalloc Vector3[CapeBody.Capsules];
        Span<float> square = stackalloc float[CapeBody.Capsules];
        for (int k = 0; k < CapeBody.Capsules; k++)
        {
            root[k] = Vector3.Lerp(from.A[k], to.A[k], u);
            axis[k] = Vector3.Lerp(from.B[k], to.B[k], u) - root[k];
            square[k] = 1f / MathF.Max(1e-6f, axis[k].LengthSquared());
        }
        for (int i = pins; i < _x.Length; i++)
        {
            var p = _x[i];
            bool touch = false;
            for (int k = 0; k < CapeBody.Capsules; k++)
            {
                if (free && to.Out[k] != default) continue;
                float t = Math.Clamp(Vector3.Dot(p - root[k], axis[k]) * square[k], 0f, 1f);
                var d = p - root[k] - axis[k] * t;
                float r = to.Ra[k] + (to.Rb[k] - to.Ra[k]) * t + Thick;
                if (d.LengthSquared() >= r * r) continue;
                // 팔과 지팡이 안쪽에 걸린 자락은 바깥으로 넘겨, 든 팔이 망토를 들어 올리게 한다
                var on = p - d;
                d += to.Out[k] * MathF.Max(0f, .12f * r - Vector3.Dot(d, to.Out[k]));
                p = on + d * (r / (d.Length() + 1e-9f));
                touch = true;
            }
            bool low = p.Z < Floor;
            if (low)
            {
                // 땅에 닿은 자락은 쉽게 끌리지 않는다
                p = new Vector3(p.X - .7f * (p.X - _old[i].X), p.Y - .7f * (p.Y - _old[i].Y), Floor);
            }
            _x[i] = p;
            var v = (p - _old[i]) / h;
            if (low) v *= new Vector3(.55f, .55f, 0f);
            if (touch) v *= .985f;
            float speed = v.LengthSquared();
            _v[i] = speed > TopSpeed * TopSpeed ? v * (TopSpeed / MathF.Sqrt(speed)) : v;
        }
    }
}

/// <summary>망토가 걸리고 부딪히는 몸의 한 자세. 펼친 자리를 어깨로 옮기는 변환과, 몸통·다리·팔·지팡이를 감싼 캡슐이다.</summary>
public sealed class CapeBody
{
    public const int Capsules = 13;

    /// <summary>펼친 자리 → 몸에 붙어 간 자리(열 벡터 셋과 옮김).</summary>
    public Vector3 X = Vector3.UnitX, Y = Vector3.UnitY, Z = Vector3.UnitZ, At;
    public readonly Vector3[] A = new Vector3[Capsules], B = new Vector3[Capsules];
    public readonly float[] Ra = new float[Capsules], Rb = new float[Capsules];
    /// <summary>캡슐에서 망토가 있어야 할 쪽. 팔과 지팡이에만 있고 몸통과 다리는 0이다.</summary>
    public readonly Vector3[] Out = new Vector3[Capsules];

    public Vector3 Carry(Vector3 p) => X * p.X + Y * p.Y + Z * p.Z + At;

    /// <summary>다리는 두고 허리 위를 <paramref name="waist"/> 둘레로 튼다(라디안, <see cref="HeroMesh.Follow"/>의 <c>aim</c>과 같은 쪽).</summary>
    public void Twist(Vector3 waist, float aim)
    {
        if (aim == 0f) return;
        var (sin, cos) = MathF.SinCos(aim);
        (X, Y, Z, At) = (Spin(X), Spin(Y), Spin(Z), waist + Spin(At - waist));
        for (int i = HeroMesh.Shanks; i < Capsules; i++) (A[i], B[i], Out[i]) = (waist + Spin(A[i] - waist), waist + Spin(B[i] - waist), Spin(Out[i]));

        Vector3 Spin(Vector3 v) => new(v.X * cos - v.Y * sin, v.X * sin + v.Y * cos, v.Z);
    }

    /// <summary>두 자세 사이.</summary>
    public void Blend(CapeBody a, CapeBody b, float t)
    {
        (X, Y, Z, At) = (Vector3.Lerp(a.X, b.X, t), Vector3.Lerp(a.Y, b.Y, t), Vector3.Lerp(a.Z, b.Z, t), Vector3.Lerp(a.At, b.At, t));
        for (int i = 0; i < Capsules; i++)
        {
            (A[i], B[i]) = (Vector3.Lerp(a.A[i], b.A[i], t), Vector3.Lerp(a.B[i], b.B[i], t));
            (Ra[i], Rb[i]) = (a.Ra[i] + (b.Ra[i] - a.Ra[i]) * t, a.Rb[i] + (b.Rb[i] - a.Rb[i]) * t);
            Out[i] = Vector3.Lerp(a.Out[i], b.Out[i], t);
        }
    }
}
