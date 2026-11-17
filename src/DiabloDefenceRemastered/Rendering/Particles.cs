using DiabloDefenceRemastered.Core.Art;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 입자 하나: 태어난 스테이지 시간(초)부터 자리 = <see cref="P0"/> + <see cref="V"/>·t + ½·<see cref="A"/>·t² (월드 px).
/// <see cref="Arc"/> 면 불씨가 아니라 전기 줄기 — <see cref="P0"/> 에서 <see cref="P0"/> + <see cref="V"/> 까지 지그재그(<see cref="Seed"/> 로 모양), 움직이지 않는다.
/// </summary>
public readonly record struct Particle(Vector2 P0, Vector2 V, Vector2 A, float Born, float Life, float Size, Rgb Color, bool Arc = false, uint Seed = 0);

/// <summary>
/// 주문 입자(2026-11-17 사용자 요청 "투사체를 광원·파티클 효과로 그래픽 향상") — 그리기 전용, 시뮬레이션·월드 난수와 무관.
/// 빛 색으로 두 갈래(<see cref="Warm"/>):
/// <list type="bullet">
/// <item>불(따뜻한 색): 빛 있는 투사체가 시뮬레이션 틱 <see cref="TrailEvery"/> 마다 지나간 자리에 불씨 하나(위로 떠오름), 이펙트가 생길 때 불티를 사방으로.</item>
/// <item>번개(차가운 색): 꼬리 없음(사용자 관찰 "하얀 폭죽 같다, 번개 계열은 꼬리 없어도 됨") — 투사체 둘레 지지직은 <c>WorldRenderer</c> 가 틱마다 그리고,
/// 이펙트가 생길 때 사방으로 갈라지는 짧은 전기 줄기(<see cref="Particle.Arc"/>).</item>
/// </list>
/// 자리는 나이로 바로 계산해(적분 없음) 보간 프레임에서도 매끄럽다. 풀은 고리(가득 차면 가장 오래된 것부터 덮음).
/// </summary>
public sealed class Particles
{
    public const int Capacity = 4096;
    /// <summary>꼬리 입자 간격(시뮬레이션 틱).</summary>
    public const int TrailEvery = 2;

    private readonly Particle[] _items = new Particle[Capacity];
    private int _next, _count;
    private int _lastTrailTick = -1;
    private uint _rng = 0x9E3779B9u;

    public int Count => _count;

    /// <summary>불 쪽 빛인가(빨강이 파랑보다 확실히 셈). 아니면 번개·비전 쪽.</summary>
    public static bool Warm(Rgb c) => c.R > c.B + 30;

    public void Clear()
    {
        _next = 0;
        _count = 0;
        _lastTrailTick = -1;
    }

    /// <summary>
    /// 이번 프레임까지 지난 틱마다 불 투사체의 꼬리 불씨를 낸다(투사체 자리는 지금 자리에서 속도로 거꾸로 짚음). 처음 부르면 지금 틱부터.
    /// </summary>
    public void Trails(World world, int stageTick)
    {
        if (_lastTrailTick < 0 || stageTick < _lastTrailTick || stageTick - _lastTrailTick > World.TicksPerSecond) _lastTrailTick = stageTick - 1;
        for (var t = _lastTrailTick + 1; t <= stageTick; t++)
        {
            if (t % TrailEvery != 0) continue;
            var back = (stageTick - t) * World.Dt;
            foreach (var p in world.Projectiles.Items)
            {
                if (p.Removed || p.Def.Light is not { } light || !Warm(light.Color)) continue;
                // 크기 상한 — 인페르노처럼 큰 탄이 한곳에 몰리면 겹쳐 덩어리가 됐다
                var size = Math.Clamp(p.Def.Radius * 0.5f, 2.5f, 5f) * (p.Scale > 0f ? p.Scale : 1f);
                var pos = p.Pos - p.Vel * back + Jitter(p.Def.Radius * 0.6f);
                var drift = -p.Vel * 0.08f + Jitter(18f);
                Add(new Particle(pos, drift, new Vector2(0f, -70f), t * World.Dt, 0.3f + 0.2f * Unit(), size, light.Color));
            }
        }
        _lastTrailTick = stageTick;
    }

    /// <summary>표시 이펙트가 생긴 자리: 불이면 불티(수 = 반경에 비례, 8..28), 번개면 갈라지는 전기 줄기(4..7).</summary>
    public void Burst(in FxEvent e, float radius)
    {
        if (e.Def.Light is not { } light) return;
        var born = e.Tick * World.Dt;
        if (!Warm(light.Color))
        {
            var arcs = Math.Clamp(4 + (int)(radius / 20f), 4, 7);
            for (var i = 0; i < arcs; i++)
            {
                var a = (i + Unit() * 0.6f) / arcs * MathF.Tau;
                var len = MathF.Max(14f, radius) * (0.8f + 0.7f * Unit());
                var v = new Vector2(MathF.Cos(a), MathF.Sin(a) * 0.6f) * len;
                Add(new Particle(e.Pos, v, Vector2.Zero, born, 0.12f + 0.08f * Unit(), 1f, light.Color, Arc: true, Seed: Next()));
            }
            return;
        }
        var n = Math.Clamp(8 + (int)(radius / 5f), 8, 28);
        var speed = 40f + radius * 1.6f;
        for (var i = 0; i < n; i++)
        {
            var a = Unit() * MathF.Tau;
            var v = new Vector2(MathF.Cos(a), MathF.Sin(a) * 0.6f) * speed * (0.4f + 0.6f * Unit());   // 바닥이 비스듬해 세로는 납작하게
            Add(new Particle(e.Pos + Jitter(radius * 0.3f), v, new Vector2(0f, -70f) - v * 1.2f, born, 0.4f + 0.35f * Unit(), 2.5f + 2.5f * Unit(), light.Color));
        }
    }

    /// <summary>살아 있는 입자를 돈다(<paramref name="now"/> = 스테이지 시간, 보간 포함). 불씨는 자리·크기·알파(0..1), 전기 줄기는 입자 그대로와 알파.</summary>
    public void ForEach(float now, Action<Vector2, float, Rgb, float> ember, Action<Particle, float> arc)
    {
        for (var i = 0; i < _count; i++)
        {
            ref readonly var p = ref _items[i];
            var t = now - p.Born;
            if (t < 0f || t >= p.Life) continue;
            var k = t / p.Life;
            if (p.Arc) { arc(p, 1f - k); continue; }
            var pos = p.P0 + p.V * t + 0.5f * p.A * t * t;
            ember(pos, p.Size * (1f - 0.7f * k), p.Color, 1f - k * k);
        }
    }

    private void Add(in Particle p)
    {
        _items[_next] = p;
        _next = (_next + 1) % Capacity;
        if (_count < Capacity) _count++;
    }

    private Vector2 Jitter(float r) => new((Unit() * 2f - 1f) * r, (Unit() * 2f - 1f) * r);

    /// <summary>표시 전용 난수(xorshift — 월드 난수를 쓰지 않는다).</summary>
    private uint Next()
    {
        _rng ^= _rng << 13;
        _rng ^= _rng >> 17;
        _rng ^= _rng << 5;
        return _rng;
    }

    private float Unit() => (Next() >> 8) * (1f / (1 << 24));
}
