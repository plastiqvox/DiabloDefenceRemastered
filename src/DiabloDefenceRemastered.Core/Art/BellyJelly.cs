namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 모르덴의 배 살(2026-12-27). 배에 붙은 15×15 점이 저마다 제자리로 돌아가려는 용수철과 이웃에 이어진 용수철에 매달려 있고, 배가 달린 자리가 움직인 만큼 뒤처졌다가 따라온다.
/// 그림만 휘고 판정에는 쓰지 않는다. 틱마다 <see cref="Advance"/> 로 풀고, 두 틱 사이를 이어 <see cref="Warp"/> 로 읽는다.
/// </summary>
public sealed class BellyJelly(BellyMap map)
{
    private const int Grid = 15;
    private const float Span = 1.45f;                 // 점들이 덮는 폭(배 반지름의 배수)
    private const int Slices = 4;                     // 한 틱을 나눈 수
    private const float Omega = MathF.Tau * 2.5f;     // 초당 2.5번 흔들린다
    private const float Damp = .3f * Omega, Tie = 1.6f * Omega * Omega, Rub = 2.2f;
    private const float Sway = 2f;                    // 흔드는 세기
    private const float Shove = 1500f;                // 아무리 세게 움직여도 이보다 세게 밀지 않는다(px/s²)
    private const float Thick = 110f;                 // 이 빠르기(px/s)에서 저항이 두 배가 된다. 큰 충격은 금방 가라앉고 잔물결은 남는다
    private const float Stretch = .25f;               // 가장 멀리 밀리는 거리(배 반지름의 배수)
    private const float Heave = .06f;                 // 걸음이 몸에 실리는 시간(초)
    private const float Density = 3f, Leap = 40f;

    /// <summary>휜 자리를 읽는 점의 수(한 변)와, 배 가운데에서 끝까지의 거리(배 반지름의 배수). 끝에서는 밀림이 0 이다.</summary>
    public const int Points = 33;
    public const float Edge = 1.9f;

    private static readonly float[] Stiff = Springs();
    private static readonly (int At, Vector4 Weight)[] Threads = Weave();

    private readonly Vector3[] _now = new Vector3[Grid * Grid], _was = new Vector3[Grid * Grid], _speed = new Vector3[Grid * Grid], _force = new Vector3[Grid * Grid];
    private readonly Vector3[] _rows = new Vector3[Grid * Points], _fine = new Vector3[Points * Points];
    private int _tick = -1, _frame = -1, _age, _last;
    private Vector2 _at;
    private Vector3 _carry;
    private float _height;

    // 가장자리일수록 단단하고 아랫배가 더 무르다.
    private static float[] Springs()
    {
        var k = new float[Grid * Grid];
        for (int i = 0; i < k.Length; i++)
        {
            float x = (i % Grid * 2f / (Grid - 1) - 1f) * Span, y = (i / Grid * 2f / (Grid - 1) - 1f) * Span;
            k[i] = Omega * Omega * (1f + .9f * (x * x + y * y)) * (1f - .22f * y / Span);
        }
        return k;
    }

    // 성긴 점들 사이를 매끄럽게 잇는 무게(3차 B-스플라인). 점들이 덮는 폭 밖에서는 끝의 값을 그대로 쓴다.
    private static (int, Vector4)[] Weave()
    {
        var threads = new (int, Vector4)[Points];
        for (int i = 0; i < Points; i++)
        {
            float u = Math.Clamp(((i * 2f / (Points - 1) - 1f) * Edge / Span + 1f) * .5f * (Grid - 1), 0f, Grid - 1.001f);
            int at = (int)u;
            float t = u - at, s = 1f - t;
            threads[i] = (at - 1, new Vector4(s * s * s, 3f * t * t * t - 6f * t * t + 4f, 3f * s * s * s - 6f * s * s + 4f, t * t * t) / 6f);
        }
        return threads;
    }

    /// <summary>스테이지 시계 <paramref name="tick"/> 까지 푼다.</summary>
    /// <param name="frame">지금 보이는 장(<see cref="MordenBody.Frame"/>).</param>
    /// <param name="column">그림의 여덟 방향.</param>
    /// <param name="at">발 자리(월드 px).</param>
    /// <param name="height">뛰어오른 높이(월드 px).</param>
    /// <param name="still">얼어붙은 동안에는 살도 굳는다.</param>
    public void Advance(int tick, int frame, int column, Vector2 at, float height, bool still)
    {
        int ticks = tick - _tick;
        if (_tick < 0 || ticks is < 0 or > 30)
        {
            Array.Clear(_now);
            Array.Clear(_was);
            Array.Clear(_speed);
            (_tick, _frame, _age, _last, _at, _height, _carry) = (tick, frame, 0, 0, at, height, Vector3.Zero);
            return;
        }
        if (ticks == 0) return;
        var moved = at - _at;
        // 늪으로 들어갔다 다른 데서 나온 자리는 걸어간 것이 아니다.
        if (moved.LengthSquared() > Leap * Leap * ticks * ticks) moved = Vector2.Zero;
        var going = new Vector3(moved.X, moved.Y - (height - _height), 0f) * (Density / (ticks * World.Dt));
        (_tick, _at, _height) = (tick, at, height);
        if (still)
        {
            _now.CopyTo(_was, 0);
            Array.Clear(_speed);
            _carry = Vector3.Zero;
            return;
        }
        if (frame != _frame)
        {
            // 앞 장이 보인 틱 수로 지금 동작이 얼마나 빠른지 안다. 다른 동작으로 넘어가면 그 동작의 제 빠르기로 시작한다.
            _last = frame == _frame + 1 ? Math.Clamp(_age, 2, 12) : 0;
            (_frame, _age) = (frame, 0);
        }
        for (int i = 0; i < ticks; i++, _age++)
        {
            _now.CopyTo(_was, 0);
            var carry = Vector3.Lerp(_carry, going, 1f - MathF.Exp(-World.Dt / Heave));
            var pull = (carry - _carry) / World.Dt;
            _carry = carry;
            float length = map.Step(frame) / World.Dt, shown = _last > 0 ? _last : length;
            int beat = (int)((_age + .5f) * BellyMap.Beats / shown);
            if (beat < BellyMap.Beats) pull += map.Pull(column, frame, beat) * (length * length / (shown * shown));
            float force = pull.Length();
            if (force > 1e-3f) pull *= MathF.Tanh(force / Shove) * Shove / force * Sway;
            for (int s = 0; s < Slices; s++) Solve(pull, World.Dt / Slices);
        }
    }

    /// <summary>맞아서 몸이 <paramref name="push"/>(월드 px) 밀렸다. 살은 뒤에 남았다가 출렁이며 따라온다.</summary>
    public void Jolt(Vector2 push)
    {
        var lag = new Vector3(push.X, push.Y, 0f) * (Density * Omega);
        for (int i = 0; i < _speed.Length; i++) _speed[i] -= lag;
    }

    private void Solve(Vector3 pull, float dt)
    {
        for (int y = 0, i = 0; y < Grid; y++)
            for (int x = 0; x < Grid; x++, i++)
            {
                Vector3 near = default, drag = default;
                int count = 0;
                if (x > 0) (near, drag, count) = (near + _now[i - 1], drag + _speed[i - 1], count + 1);
                if (x < Grid - 1) (near, drag, count) = (near + _now[i + 1], drag + _speed[i + 1], count + 1);
                if (y > 0) (near, drag, count) = (near + _now[i - Grid], drag + _speed[i - Grid], count + 1);
                if (y < Grid - 1) (near, drag, count) = (near + _now[i + Grid], drag + _speed[i + Grid], count + 1);
                Vector3 p = _now[i], v = _speed[i];
                _force[i] = -Stiff[i] * p - Damp * (1f + v.Length() / Thick) * v + Tie * (near - count * p) + Rub * (drag - count * v) - pull;
            }
        for (int i = 0; i < _now.Length; i++)
        {
            _speed[i] += _force[i] * dt;
            _now[i] += _speed[i] * dt;
        }
    }

    /// <summary>
    /// 두 틱 사이 <paramref name="alpha"/> 에서 배 둘레의 <see cref="Points"/>×<see cref="Points"/> 점이 밀린 거리(px). 점은 배 가운데에서 가로세로 ±<see cref="Edge"/> 까지 고르게 놓인다.
    /// 밀린 자리에 놓일 그림은 그만큼 되짚은 자리에 있다.
    /// </summary>
    public void Warp(int column, int frame, float alpha, Span<Vector2> warp)
    {
        for (int y = 0; y < Grid; y++)
            for (int x = 0; x < Points; x++)
            {
                var (at, w) = Threads[x];
                _rows[y * Points + x] = Mid(y, at) * w.X + Mid(y, at + 1) * w.Y + Mid(y, at + 2) * w.Z + Mid(y, at + 3) * w.W;
            }
        for (int y = 0; y < Points; y++)
        {
            var (at, w) = Threads[y];
            for (int x = 0; x < Points; x++) _fine[y * Points + x] = Row(at, x) * w.X + Row(at + 1, x) * w.Y + Row(at + 2, x) * w.Z + Row(at + 3, x) * w.W;
        }
        float radius = map.Radius(frame), most = radius * Stretch;
        var centre = map.Centre(column, frame);
        for (int y = 0, i = 0; y < Points; y++)
            for (int x = 0; x < Points; x++, i++)
            {
                float u = (x * 2f / (Points - 1) - 1f) * Edge, v = (y * 2f / (Points - 1) - 1f) * Edge;
                float loose = map.Loose(column, frame, centre.X + u * radius, centre.Y + v * radius) * Fade(u) * Fade(v);
                if (loose <= 0f) { warp[i] = Vector2.Zero; continue; }
                var p = _fine[i];
                // 몸 쪽으로 눌린 살은 옆으로 퍼지고, 보는 이 쪽으로 늘어난 살은 오므라든다.
                var push = new Vector2(p.X, p.Y) - new Vector2(Math.Clamp(u, -Span, Span), Math.Clamp(v, -Span, Span)) * (.45f * radius * MathF.Tanh(p.Z / radius));
                float far = push.Length();
                warp[i] = far < 1e-4f ? Vector2.Zero : push * (MathF.Tanh(far / most) * most / far * loose);
            }

        Vector3 Mid(int y, int x)
        {
            int i = y * Grid + Math.Clamp(x, 0, Grid - 1);
            return Vector3.Lerp(_was[i], _now[i], alpha);
        }
        Vector3 Row(int y, int x) => _rows[Math.Clamp(y, 0, Grid - 1) * Points + x];
        static float Fade(float u)
        {
            float k = Math.Clamp((Edge - MathF.Abs(u)) / (Edge - 1.55f), 0f, 1f);
            return k * k * (3f - 2f * k);
        }
    }
}
