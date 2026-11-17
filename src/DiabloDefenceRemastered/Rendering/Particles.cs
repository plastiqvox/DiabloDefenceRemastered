using DiabloDefenceRemastered.Core.Art;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 입자 하나: 태어난 스테이지 시간(초)부터 자리 = <see cref="P0"/> + <see cref="V"/>·t + ½·<see cref="A"/>·t² (월드 px).
/// <see cref="Alpha"/> = 최대 알파, <see cref="Core"/> = 흰 심을 같이 그림(빛나는 것 — 불씨·얼음·빛점), 없으면 빛 색 번짐만(독 방울·먼지·바람).
/// <see cref="Arc"/> 면 전기 줄기 — <see cref="P0"/> 에서 <see cref="P0"/> + <see cref="V"/> 까지 지그재그(<see cref="Seed"/> 로 모양), 움직이지 않는다.
/// </summary>
public readonly record struct Particle(Vector2 P0, Vector2 V, Vector2 A, float Born, float Life, float Size, Rgb Color,
                                       float Alpha = 1f, bool Core = true, bool Arc = false, uint Seed = 0);

/// <summary>
/// 주문 입자(2026-11-17 사용자 요청 "투사체·포탈을 광원·파티클 효과로") — 그리기 전용, 시뮬레이션·월드 난수와 무관.
/// 종류는 정의의 <c>light.fx</c>(<see cref="LightFx"/>):
/// <list type="bullet">
/// <item>투사체 꼬리(<see cref="Trails"/>, 시뮬레이션 틱 단위 — 프레임률·캡처와 무관): 불씨(떠오름)·얼음 가루(떨어짐)·비전 빛점(둘레를 돎)·독 방울(떨어짐)·먼지·바람 줄.
/// 번개는 꼬리 없음(사용자 관찰 "흰 꼬리는 폭죽 같다") — 둘레 지지직은 <c>WorldRenderer</c> 가 틱마다 그린다.</item>
/// <item>장판(<c>Hazards</c>)의 불은 불씨가 계속 떠오른다.</item>
/// <item>이펙트가 생길 때(<see cref="Burst"/>): 불티·전기 줄기·얼음 조각·빛점 고리·독 튀김·먼지.</item>
/// <item>포탈 둘레 빛점은 저장 없이 시간으로 바로 그린다(<c>WorldRenderer.PortalMotes</c>).</item>
/// </list>
/// 자리는 나이로 바로 계산해(적분 없음) 보간 프레임에서도 매끄럽다. 풀은 고리(가득 차면 가장 오래된 것부터 덮음).
/// </summary>
public sealed class Particles
{
    public const int Capacity = 4096;

    private readonly Particle[] _items = new Particle[Capacity];
    private int _next, _count;
    private int _lastTrailTick = -1;
    private uint _rng = 0x9E3779B9u;

    private static readonly Vector2 Up = new(0f, -70f);

    public int Count => _count;

    public void Clear()
    {
        _next = 0;
        _count = 0;
        _lastTrailTick = -1;
    }

    /// <summary>
    /// 이번 프레임까지 지난 틱마다 투사체 꼬리·장판 불씨를 낸다(투사체 자리는 지금 자리에서 속도로 거꾸로 짚음). 처음 부르면 지금 틱부터.
    /// </summary>
    public void Trails(World world, int stageTick)
    {
        if (_lastTrailTick < 0 || stageTick < _lastTrailTick || stageTick - _lastTrailTick > World.TicksPerSecond) _lastTrailTick = stageTick - 1;
        for (var t = _lastTrailTick + 1; t <= stageTick; t++)
        {
            var back = (stageTick - t) * World.Dt;
            var born = t * World.Dt;
            foreach (var p in world.Projectiles.Items)
            {
                if (p.Removed || p.Def.Light is not { Fx: not LightFx.None } light) continue;
                var r = p.Def.Radius * (p.Scale > 0f ? p.Scale : 1f);
                var at = p.Pos - p.Vel * back;
                Trail(light.Fx, t, born, at, p.Vel, r, light.Color);
            }
            if (t % 4 != 0) continue;
            foreach (var hz in world.Hazards.Items)
            {
                if (hz.Removed || hz.Effect?.Light is not { Fx: LightFx.Embers } light) continue;
                var a = Unit() * MathF.Tau;
                var at = hz.Pos + new Vector2(MathF.Cos(a), MathF.Sin(a) * 0.6f) * hz.Radius * Unit();
                Add(new Particle(at, Jitter(10f), Up * 1.4f, born, 0.5f + 0.3f * Unit(), 2f + 1.5f * Unit(), light.Color));
            }
        }
        _lastTrailTick = stageTick;
    }

    private void Trail(LightFx fx, int t, float born, Vector2 at, Vector2 vel, float r, Rgb color)
    {
        switch (fx)
        {
            case LightFx.Embers when t % 2 == 0:
                // 크기 상한 — 인페르노처럼 큰 탄이 한곳에 몰리면 겹쳐 덩어리가 됐다
                Add(new Particle(at + Jitter(r * 0.6f), -vel * 0.08f + Jitter(18f), Up, born, 0.3f + 0.2f * Unit(), Math.Clamp(r * 0.5f, 2.5f, 5f), color));
                break;
            case LightFx.Frost when t % 2 == 0:
                Add(new Particle(at + Jitter(r * 0.8f), -vel * 0.05f + Jitter(25f), new Vector2(0f, 40f), born, 0.45f + 0.2f * Unit(), 1.5f + Unit(), Pale(color)));
                break;
            case LightFx.Arcane when t % 2 == 0:
            {
                // 둘레를 도는 자리에 하나씩 — 이어 보면 나선 꼬리
                var a = t * 0.55f;
                var off = new Vector2(MathF.Cos(a), MathF.Sin(a) * 0.6f) * MathF.Max(6f, r * 1.4f);
                var tangent = new Vector2(-MathF.Sin(a), MathF.Cos(a) * 0.6f) * 30f;
                Add(new Particle(at + off, tangent - vel * 0.05f, Vector2.Zero, born, 0.35f + 0.1f * Unit(), 2f + Unit(), color));
                break;
            }
            case LightFx.Poison when t % 3 == 0:
                Add(new Particle(at + Jitter(r * 0.5f), new Vector2((Unit() * 2f - 1f) * 15f, 10f), new Vector2(0f, 180f), born, 0.4f, 2.5f + Unit(), color, 0.8f, Core: false));
                break;
            case LightFx.Dust when t % 3 == 0:
                Add(new Particle(at + Jitter(r * 0.6f), Jitter(15f) - vel * 0.03f, Vector2.Zero, born, 0.6f + 0.3f * Unit(), 3f + 2f * Unit(), color, 0.35f, Core: false));
                break;
            case LightFx.Wind:
                Add(new Particle(at, -vel * 0.15f, Vector2.Zero, born, 0.12f, 1.5f, color, 0.45f, Core: false));
                break;
        }
    }

    /// <summary>표시 이펙트가 생긴 자리에 종류대로 한 번 뿌림(수는 반경에 비례).</summary>
    public void Burst(in FxEvent e, float radius)
    {
        if (e.Def.Light is not { } light) return;
        var born = e.Tick * World.Dt;
        var c = light.Color;
        switch (light.Fx)
        {
            case LightFx.Embers:
            {
                var n = Math.Clamp(8 + (int)(radius / 5f), 8, 28);
                var speed = 40f + radius * 1.6f;
                for (var i = 0; i < n; i++)
                {
                    var v = Dir(Unit() * MathF.Tau) * speed * (0.4f + 0.6f * Unit());
                    Add(new Particle(e.Pos + Jitter(radius * 0.3f), v, Up - v * 1.2f, born, 0.4f + 0.35f * Unit(), 2.5f + 2.5f * Unit(), c));
                }
                break;
            }
            case LightFx.Arcs:
            {
                var n = Math.Clamp(4 + (int)(radius / 20f), 4, 7);
                for (var i = 0; i < n; i++)
                {
                    var v = Dir((i + Unit() * 0.6f) / n * MathF.Tau) * MathF.Max(14f, radius) * (0.8f + 0.7f * Unit());
                    Add(new Particle(e.Pos, v, Vector2.Zero, born, 0.12f + 0.08f * Unit(), 1f, c, Arc: true, Seed: Next()));
                }
                break;
            }
            case LightFx.Frost:
            {
                var n = Math.Clamp(10 + (int)(radius / 8f), 10, 18);
                for (var i = 0; i < n; i++)
                {
                    var v = Dir(Unit() * MathF.Tau) * (60f + radius * 1.5f) * (0.5f + 0.5f * Unit());
                    Add(new Particle(e.Pos, v, new Vector2(0f, 60f) - v * 1.4f, born, 0.35f + 0.15f * Unit(), 2f + Unit(), Pale(c)));
                }
                break;
            }
            case LightFx.Arcane:
            {
                const int N = 12;
                for (var i = 0; i < N; i++)
                {
                    var v = Dir(i / (float)N * MathF.Tau) * (50f + radius * 1.8f);
                    Add(new Particle(e.Pos, v, -v * 1.5f, born, 0.35f, 2.5f, c));
                }
                break;
            }
            case LightFx.Poison:
            {
                for (var i = 0; i < 10; i++)
                {
                    var a = Unit() * MathF.Tau;
                    var sp = 40f + radius * 1.2f * Unit();
                    Add(new Particle(e.Pos, new Vector2(MathF.Cos(a) * sp, -MathF.Abs(MathF.Sin(a)) * sp * 1.2f - 30f), new Vector2(0f, 320f), born, 0.45f, 2.5f + Unit(), c, 0.85f, Core: false));
                }
                break;
            }
            case LightFx.Dust:
            {
                for (var i = 0; i < 12; i++)
                {
                    var v = Dir(Unit() * MathF.Tau) * (25f + radius * 0.6f) * (0.5f + 0.5f * Unit());
                    Add(new Particle(e.Pos + Jitter(radius * 0.3f), v, -v * 0.8f, born, 0.7f + 0.2f * Unit(), 5f + 3f * Unit(), c, 0.35f, Core: false));
                }
                break;
            }
        }
    }

    /// <summary>살아 있는 입자를 돈다(<paramref name="now"/> = 스테이지 시간, 보간 포함). 빛점은 자리·크기·색·알파·심, 전기 줄기는 입자 그대로와 알파.</summary>
    public void ForEach(float now, Action<Vector2, float, Rgb, float, bool> mote, Action<Particle, float> arc)
    {
        for (var i = 0; i < _count; i++)
        {
            ref readonly var p = ref _items[i];
            var t = now - p.Born;
            if (t < 0f || t >= p.Life) continue;
            var k = t / p.Life;
            if (p.Arc) { arc(p, 1f - k); continue; }
            var pos = p.P0 + p.V * t + 0.5f * p.A * t * t;
            mote(pos, p.Size * (1f - 0.7f * k), p.Color, p.Alpha * (1f - k * k), p.Core);
        }
    }

    private void Add(in Particle p)
    {
        _items[_next] = p;
        _next = (_next + 1) % Capacity;
        if (_count < Capacity) _count++;
    }

    /// <summary>바닥이 비스듬해 세로는 납작하게(0.6).</summary>
    private static Vector2 Dir(float a) => new(MathF.Cos(a), MathF.Sin(a) * 0.6f);

    /// <summary>빛 색을 흰빛 쪽으로 반(얼음 가루).</summary>
    private static Rgb Pale(Rgb c) => new((byte)((c.R + 255) / 2), (byte)((c.G + 255) / 2), (byte)((c.B + 255) / 2));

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
