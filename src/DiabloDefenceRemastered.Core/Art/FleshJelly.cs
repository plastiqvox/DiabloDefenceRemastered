namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 모르덴의 온몸에 붙은 살(2026-12-31). 마디(<see cref="FatMap"/>)마다 제자리로 돌아가려는 용수철과 이웃에 이어진 용수철에 매달려, 뼈가 움직인 만큼 뒤처졌다가 따라오고 그 물결이 옆 살로 번진다.
/// 몸은 1/15초마다 끊겨 보이지만 살은 틱마다 풀린다. 몸의 틀(오른쪽, 앞, 위)에서 풀므로 보는 방향과 상관없다. 그림만 휘고 판정에는 쓰지 않는다.
/// </summary>
public sealed class FleshJelly
{
    private const int Slices = 4;             // 한 틱을 나눈 수
    private const float Damp = .22f;          // 저항(각진동수의 배수). 감쇠비 0.11
    private const float Tie = .85f;           // 이웃이 당기는 세기(각진동수 제곱의 배수). 셀수록 덩어리째 흔들리고 여릴수록 물결이 느리게 번진다
    private const float Rub = .9f;            // 이웃과 스치는 저항
    private const float Sway = 2.1f;          // 흔드는 세기
    private const float Shove = 520f;         // 아무리 세게 움직여도 이보다 세게 밀지 않는다(px/s²)
    private const float Thick = 60f;          // 이 빠르기(px/s)에서 저항이 두 배가 된다. 큰 충격은 금방 가라앉고 잔물결은 남는다
    private const float Hush = 1.2f;          // 조금만 흔들릴 때 더해지는 저항. 몸이 선 뒤의 잔동작을 일찍 재운다
    private const float Heave = .05f;         // 뼈의 움직임이 살에 실리는 시간(초)
    private const float Swing = .09f;         // 여덟 방향으로 끊겨 도는 몸을 고르게 편 시간(초)
    private const float Leap = 40f;           // 한 틱에 이보다 멀리 옮겨 갔으면 걸어간 것이 아니다
    private const float Spill = .55f;         // 배가 처진 만큼 옆으로 퍼지는 몫
    private const float Sole = 1f;            // 바닥에 눌린 살의 높이
    private const float Tilt = .5f, Rise = .8660254f;   // 위에서 30도로 내려다본다

    private readonly FatMap _map;
    private readonly Vector3[] _path;         // 장마다 마디의 자리
    private readonly Vector3[] _now, _was, _speed, _force, _carry, _pull;
    private readonly (float Spring, float Damp)[] _stiff;
    private readonly Vector3[] _right, _near; // 방향마다 화면의 오른쪽과 보는 이 쪽(바닥에서)
    private readonly float[] _yaw;
    private readonly Vector3[] _slope;        // 마디의 이웃마다: 자리가 바뀔 때 밀림이 얼마나 달라지는지 재는 자
    private readonly Vector3[] _field;        // 마디마다 넷: 밀림, 화면의 오른쪽·위·보는 이 쪽으로 옮겨 갈 때의 밀림 변화
    private readonly Vector3 _middle;
    private readonly float _gut;
    private int _tick = -1, _frame = -1, _from, _age, _span, _direction, _sloped = -1;
    private Vector2 _at;
    private float _height, _turned;

    public FatMap Map => _map;
    public ReadOnlySpan<Vector3> Field => _field;

    /// <summary>모든 장에서 마디의 자리를 미리 뽑아 둔 것. 몸마다 새로 만들지 않도록 한 번만 부른다.</summary>
    public static Vector3[] Trace(FleshMesh mesh, FatMap map)
    {
        if (map.Points != mesh.Points) throw new InvalidDataException($"살 지도의 점 {map.Points} 이 몸의 점 {mesh.Points} 과 다르다");
        var path = new Vector3[mesh.Poses * map.Nodes];
        Parallel.For(0, mesh.Poses, frame =>
        {
            for (int i = 0; i < map.Nodes; i++) path[frame * map.Nodes + i] = mesh.At(frame, map.Seats[i]);
        });
        return path;
    }

    public FleshJelly(FleshMesh mesh, FatMap map, Vector3[] path)
    {
        (_map, _path) = (map, path);
        int n = map.Nodes;
        (_now, _was, _speed, _force, _carry, _pull) = (new Vector3[n], new Vector3[n], new Vector3[n], new Vector3[n], new Vector3[n], new Vector3[n]);
        _stiff = [.. map.Flesh.Select(f => (f.Beat * MathF.Tau * f.Beat * MathF.Tau, Damp * f.Beat * MathF.Tau))];
        (_slope, _field) = (new Vector3[n * map.Ties], new Vector3[n * 4]);
        _gut = MathF.Max(1e-3f, map.Flesh.Sum(f => f.Gut));
        for (int i = 0; i < n; i++) _middle += path[i] / n;
        (_right, _near, _yaw) = (new Vector3[FleshMesh.Directions], new Vector3[FleshMesh.Directions], new float[FleshMesh.Directions]);
        for (int d = 0; d < FleshMesh.Directions; d++)
        {
            _right[d] = mesh.Views[d * 3];
            var toward = mesh.Views[d * 3 + 2] with { Z = 0f };
            _near[d] = Vector3.Normalize(toward);
            _yaw[d] = -MathF.Atan2(toward.Y, toward.X);
        }
    }

    /// <summary>스테이지 시계 <paramref name="tick"/> 까지 푼다.</summary>
    /// <param name="frame">지금 보이는 장(<see cref="MordenBody.Frame"/>).</param>
    /// <param name="direction">그림의 여덟 방향.</param>
    /// <param name="at">발 자리(월드 px).</param>
    /// <param name="height">뛰어오른 높이(월드 px).</param>
    /// <param name="still">얼어붙은 동안에는 살도 굳는다.</param>
    public void Advance(int tick, int frame, int direction, Vector2 at, float height, bool still)
    {
        int ticks = tick - _tick;
        if (_tick < 0 || ticks is < 0 or > 30)
        {
            Array.Clear(_now);
            Array.Clear(_was);
            Array.Clear(_speed);
            Array.Clear(_carry);
            (_tick, _frame, _from, _age, _span, _at, _height, _direction, _turned) = (tick, frame, frame, 0, 4, at, height, direction, 0f);
            return;
        }
        if (ticks == 0) return;
        var moved = at - _at;
        if (moved.LengthSquared() > Leap * Leap * ticks * ticks) moved = Vector2.Zero;
        var going = (_right[direction] * moved.X + _near[direction] * (moved.Y / Tilt) + new Vector3(0f, 0f, (height - _height) / Rise)) / (ticks * World.Dt);
        // 45도씩 끊겨 도는 몸이라도 살은 그만큼을 고르게 돌아 뒤처진다.
        _turned += MathF.IEEERemainder(_yaw[direction] - _yaw[_direction], MathF.Tau);
        (_tick, _at, _height, _direction) = (tick, at, height, direction);
        if (still)
        {
            _now.CopyTo(_was, 0);
            Array.Clear(_speed);
            Array.Clear(_carry);
            _turned = 0f;
            return;
        }
        if (frame != _frame)
        {
            // 앞 장이 보인 틱 수로 지금 동작이 얼마나 빠른지 안다. 오래 멈췄다 움직이면 제 빠르기로 시작한다.
            _span = _age is >= 2 and <= 12 ? _age : 4;
            (_from, _frame, _age) = (_frame, frame, 0);
        }
        int n = _map.Nodes;
        Span<Vector3> now = _path.AsSpan(_frame * n, n), before = _path.AsSpan(_from * n, n);
        float soak = 1f - MathF.Exp(-World.Dt / Heave), ease = 1f - MathF.Exp(-World.Dt / Swing);
        for (int t = 0; t < ticks; t++, _age++)
        {
            _now.CopyTo(_was, 0);
            float turn = _turned * ease, pace = _age < _span ? 1f / (_span * World.Dt) : 0f;
            _turned -= turn;
            var spin = new Vector3(0f, 0f, turn / World.Dt);
            for (int i = 0; i < n; i++)
            {
                var p = now[i];
                var carry = Vector3.Lerp(_carry[i], going + (p - before[i]) * pace + Vector3.Cross(spin, p), soak);
                var pull = (carry - _carry[i]) / World.Dt;
                _carry[i] = carry;
                float force = pull.Length();
                _pull[i] = force > 1e-3f ? pull * (MathF.Tanh(force / Shove) * Shove / force * Sway * _map.Flesh[i].Give) : Vector3.Zero;
            }
            for (int s = 0; s < Slices; s++) Solve(World.Dt / Slices);
        }
    }

    /// <summary>맞아서 몸이 <paramref name="push"/>(월드 px) 밀렸다. 맞은 쪽 살이 움푹 들어갔다가 그 물결이 온몸으로 번진다.</summary>
    public void Jolt(Vector2 push)
    {
        var to = _right[_direction] * push.X + _near[_direction] * (push.Y / Tilt);
        float far = to.Length();
        if (far < 1e-3f) return;
        to /= far;
        int n = _map.Nodes;
        for (int i = 0; i < n; i++)
        {
            var from = _path[Math.Max(0, _frame) * n + i] - _middle;
            float side = MathF.Max(0f, -Vector3.Dot(from, to) / (from.Length() + 6f));
            var flesh = _map.Flesh[i];
            _speed[i] += to * (far * flesh.Beat * MathF.Tau * flesh.Give * (3.15f * side * side - .135f));
        }
    }

    private void Solve(float dt)
    {
        int n = _map.Nodes, ties = _map.Ties;
        for (int i = 0; i < n; i++)
        {
            Vector3 near = default, drag = default;
            foreach (ushort j in _map.Near.AsSpan(i * ties, ties)) (near, drag) = (near + _now[j], drag + _speed[j]);
            Vector3 p = _now[i], v = _speed[i];
            var (spring, damp) = _stiff[i];
            _force[i] = -spring * p - damp * (1f + v.Length() / Thick + Hush / (1f + p.LengthSquared())) * v + spring * Tie * (4f / ties) * (near - ties * p) + Rub * (4f / ties) * (drag - ties * v) - _pull[i];
        }
        for (int i = 0; i < n; i++)
        {
            _speed[i] += _force[i] * dt;
            _now[i] += _speed[i] * dt;
        }
    }

    /// <summary>두 틱 사이 <paramref name="alpha"/> 에서 마디마다의 밀림과 기울기를 화면의 틀로 <see cref="Field"/> 에 적는다.</summary>
    /// <param name="out">지금 자세에서 몸의 점마다 거죽이 보는 쪽(몸의 틀).</param>
    public void Shape(FleshMesh mesh, int frame, int direction, float alpha, ReadOnlySpan<Vector3> @out)
    {
        int n = _map.Nodes, ties = _map.Ties;
        var at = _path.AsSpan(frame * n, n);
        if (_sloped != frame)
        {
            _sloped = frame;
            for (int i = 0; i < n; i++) Lay(i, at, @out[_map.Seats[i]]);
        }
        float sag = 0f;
        for (int i = 0; i < n; i++)
        {
            var o = Vector3.Lerp(_was[i], _now[i], alpha);
            float far = o.Length(), most = _map.Flesh[i].Reach;
            _force[i] = far < 1e-4f ? Vector3.Zero : o * (MathF.Tanh(far / most) * most / far);
            sag += _force[i].Z * _map.Flesh[i].Gut;
        }
        sag /= _gut;
        Vector3 right = mesh.Views[direction * 3], up = mesh.Views[direction * 3 + 1], toward = mesh.Views[direction * 3 + 2];
        for (int i = 0; i < n; i++)
        {
            ref var u = ref _force[i];
            u.Z = MathF.Max(u.Z, MathF.Min(0f, Sole - at[i].Z));                               // 엎드린 배는 바닥에 눌린다
            u += @out[_map.Seats[i]] with { Z = 0f } * (-sag * Spill * _map.Flesh[i].Gut);     // 처진 배는 옆으로 퍼지고 치솟은 배는 홀쭉해진다
        }
        for (int i = 0; i < n; i++)
        {
            Vector3 u = _force[i], x = default, y = default, z = default;
            for (int k = i * ties; k < (i + 1) * ties; k++)
            {
                Vector3 by = _force[_map.Near[k]] - u, g = _slope[k];
                (x, y, z) = (x + by * g.X, y + by * g.Y, z + by * g.Z);
            }
            _field[i * 4] = Seen(u);
            _field[i * 4 + 1] = Seen(x * right.X + y * right.Y + z * right.Z);
            _field[i * 4 + 2] = Seen(x * up.X + y * up.Y + z * up.Z);
            _field[i * 4 + 3] = Seen(x * toward.X + y * toward.Y + z * toward.Z);
        }

        Vector3 Seen(Vector3 v) => new(Vector3.Dot(v, right), Vector3.Dot(v, up), Vector3.Dot(v, toward));
    }

    // 이웃까지의 거리로 거죽 위의 기울기를 재는 자를 만든다(최소제곱). 거죽에 수직인 쪽으로는 달라지지 않는 것으로 친다.
    private void Lay(int i, ReadOnlySpan<Vector3> at, Vector3 normal)
    {
        int ties = _map.Ties;
        float xx = 0f, xy = 0f, xz = 0f, yy = 0f, yz = 0f, zz = 0f;
        for (int k = i * ties; k < (i + 1) * ties; k++)
        {
            var d = at[_map.Near[k]] - at[i];
            d -= normal * Vector3.Dot(d, normal);
            (xx, xy, xz, yy, yz, zz) = (xx + d.X * d.X, xy + d.X * d.Y, xz + d.X * d.Z, yy + d.Y * d.Y, yz + d.Y * d.Z, zz + d.Z * d.Z);
        }
        float hold = (xx + yy + zz) * .5f + 1e-3f, soft = hold * .1f;
        (xx, yy, zz) = (xx + soft + hold * normal.X * normal.X, yy + soft + hold * normal.Y * normal.Y, zz + soft + hold * normal.Z * normal.Z);
        (xy, xz, yz) = (xy + hold * normal.X * normal.Y, xz + hold * normal.X * normal.Z, yz + hold * normal.Y * normal.Z);
        float a = yy * zz - yz * yz, b = xz * yz - xy * zz, c = xy * yz - xz * yy, by = 1f / (xx * a + xy * b + xz * c);
        float e = xx * zz - xz * xz, f = xy * xz - xx * yz, g = xx * yy - xy * xy;
        for (int k = i * ties; k < (i + 1) * ties; k++)
        {
            var d = at[_map.Near[k]] - at[i];
            d -= normal * Vector3.Dot(d, normal);
            _slope[k] = new Vector3(a * d.X + b * d.Y + c * d.Z, b * d.X + e * d.Y + f * d.Z, c * d.X + f * d.Y + g * d.Z) * by;
        }
    }
}
