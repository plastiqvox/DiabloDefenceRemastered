using Microsoft.Xna.Framework.Graphics;
using Matrix = Microsoft.Xna.Framework.Matrix;
using Rectangle = Microsoft.Xna.Framework.Rectangle;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 충격 때 천장 먼지·돌 부스러기(2026-11-30 사용자 "그래픽 향상 — 2 적용"). 화면 흔들림이 갑자기 <see cref="MinShake"/> px 넘게 세지거나 그만큼 흔들림이 붙은 이펙트가 터진 순간(메테오·폭발·보스 쿵)
/// 보이는 바닥 곳곳에 천장(<see cref="CeilingHeight"/>)에서 작은 돌이 떨어져 튀고 잠깐 머물다 사라지고, 흙먼지 줄기가 흘러내려 바닥에서 퍼진다. 셀수록 많이.
/// 자리는 생긴 때의 함수(TorchFx 와 같은 방식 — 멈추면 멈춤, 표시 전용 자체 난수). 빛 곱하기 앞에 그려 횃불·주문 빛이 닿는 곳에서만 보인다(어둠 속 돌은 어둡게).
/// </summary>
public sealed class CeilingDebris
{
    public const int StoneCapacity = 384, DustCapacity = 160;
    /// <summary>이만큼(px) 넘는 흔들림이 새로 걸려야 떨어짐. 흔들림 px 당 돌·먼지 줄기 수.</summary>
    public const float MinShake = 2.5f, StonesPerPx = 12f, DustPerPx = 5f;
    /// <summary>충격 자리 둘레 반경(월드 px — 쏟아지는 것의 절반이 여기).</summary>
    public const float NearRadius = 240f;
    /// <summary>천장 높이(월드 px — 벽 높이 160 위)·중력(px/s²)·한 번에 떨어지기 시작하는 시차(초).</summary>
    public const float CeilingHeight = 175f, Gravity = 900f, Spread = 0.45f;
    /// <summary>돌이 바닥에 머무는 시간·사라지는 시간(초).</summary>
    public const float StoneRest = 0.7f, StoneFade = 0.4f;
    /// <summary>먼지 줄기 떨어지는 속도(px/s)·줄기 길이(px)·바닥에서 퍼지는 시간(초).</summary>
    public const float DustSpeed = 200f, DustLength = 90f, PuffTime = 0.8f;
    private static readonly Rgb StoneLight = new(120, 110, 98), StoneDark = new(58, 52, 46), DustColor = new(168, 152, 128);

    private struct Stone { public Vector2 Ground; public float Born, Size, Bounce; public Rgb Color; }
    private struct Dust { public Vector2 Ground; public float Born, Width, Alpha; }

    private readonly Stone[] _stones = new Stone[StoneCapacity];
    private readonly Dust[] _dusts = new Dust[DustCapacity];
    private int _stoneCount, _stoneNext, _dustCount, _dustNext;
    private readonly Random _rng = new(0xDEB5);
    private int _lastTick = -1;
    private float _prevShake;

    private float U() => (float)_rng.NextDouble();

    /// <summary>
    /// 스테이지 틱마다 흔들림 세기를 보고 새로 세진 순간 쏟아낸다. <paramref name="impactPx"/> = 이번에 새로 터진 이펙트의 흔들림(<c>EffectDef.Shake</c> — 화면 흔들림 신호와 따로 온다).
    /// 틱이 거꾸로 가면(새 월드) 비운다. <paramref name="floor"/> = 돌이 떨어질 수 있는 자리(맵 안).
    /// </summary>
    public void Update(int stageTick, float shakePx, float impactPx, Vector2? impactPos, RectF view, Func<Vector2, bool> floor)
    {
        if (stageTick < _lastTick) { _stoneCount = _stoneNext = _dustCount = _dustNext = 0; _prevShake = 0f; }
        if (stageTick == _lastTick) return;
        _lastTick = stageTick;
        var px = MathF.Max(impactPx, shakePx > _prevShake + 0.8f ? shakePx : 0f);
        if (px >= MinShake) Burst(stageTick * World.Dt, px, impactPx >= MinShake ? impactPos : null, view, floor);
        _prevShake = shakePx;
    }

    /// <summary>절반은 충격 자리 둘레(<see cref="NearRadius"/>), 나머지는 보이는 바닥 전체. 충격 자리가 없으면(보스 쿵 등 화면 흔들림) 모두 전체.</summary>
    private void Burst(float now, float px, Vector2? center, RectF view, Func<Vector2, bool> floor)
    {
        // 바닥 자리: 화면 위쪽 끝은 천장 높이만큼 아래부터(떨어지는 모습이 화면 안에서 시작하게)
        Vector2 Pick()
        {
            for (var tries = 0; tries < 6; tries++)
            {
                var near = center is { } c && U() < 0.5f;
                var angle = U() * MathF.Tau;
                var p = near ? center!.Value + new Vector2(MathF.Cos(angle), MathF.Sin(angle) * 0.5f) * (NearRadius * MathF.Sqrt(U()))
                             : new Vector2(view.X0 + U() * view.Width, view.Y0 + CeilingHeight * 0.5f + U() * (view.Height - CeilingHeight * 0.5f));
                if (floor(p)) return p;
            }
            return new Vector2(float.NaN, float.NaN);
        }
        var stones = (int)(px * StonesPerPx);
        for (var i = 0; i < stones; i++)
        {
            var g = Pick();
            if (float.IsNaN(g.X)) continue;
            var dark = U();
            _stones[_stoneNext] = new Stone
            {
                Ground = g, Born = now + U() * Spread, Size = 3f + 4f * U() * U(), Bounce = 4f + 7f * U(),
                Color = new Rgb((byte)(StoneLight.R + (StoneDark.R - StoneLight.R) * dark), (byte)(StoneLight.G + (StoneDark.G - StoneLight.G) * dark),
                                (byte)(StoneLight.B + (StoneDark.B - StoneLight.B) * dark)),
            };
            _stoneNext = (_stoneNext + 1) % StoneCapacity;
            if (_stoneCount < StoneCapacity) _stoneCount++;
        }
        var dusts = (int)(px * DustPerPx);
        for (var i = 0; i < dusts; i++)
        {
            var g = Pick();
            if (float.IsNaN(g.X)) continue;
            _dusts[_dustNext] = new Dust { Ground = g, Born = now + U() * Spread, Width = 6f + 7f * U(), Alpha = 0.65f + 0.3f * U() };
            _dustNext = (_dustNext + 1) % DustCapacity;
            if (_dustCount < DustCapacity) _dustCount++;
        }
    }

    /// <summary>월드 타깃에 그린다(빛 곱하기 앞, 알파). <paramref name="time"/> = 스테이지 초(보간 포함). <paramref name="dot"/> = 둥근 빛 점, <paramref name="shard"/> = 마름모.</summary>
    public void Draw(SpriteBatch batch, Matrix toTarget, Texture2D dot, Texture2D shard, float time)
    {
        if (_stoneCount == 0 && _dustCount == 0) return;
        var begun = false;
        void Begin()
        {
            if (begun) return;
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, null, toTarget);
            begun = true;
        }
        var dotSrc = new Rectangle(0, 0, dot.Width, dot.Height);
        var shardSrc = new Rectangle(0, 0, shard.Width, shard.Height);
        var fall = MathF.Sqrt(2f * CeilingHeight / Gravity);
        for (var i = 0; i < _dustCount; i++)
        {
            ref readonly var d = ref _dusts[i];
            var age = time - d.Born;
            var reach = CeilingHeight / DustSpeed;
            if (age < 0f || age >= reach + PuffTime) continue;
            Begin();
            if (age < reach)
            {
                // 흘러내리는 줄기: 머리가 바닥 쪽으로 내려오고 꼬리는 늘어나며 옅어짐
                var head = MathF.Min(CeilingHeight, age * DustSpeed);
                var len = MathF.Min(DustLength, head);
                var y1 = d.Ground.Y - (CeilingHeight - head);
                var a = d.Alpha * MathF.Min(1f, age / 0.08f);
                BatchX.Blit(batch, dot, new RectF(d.Ground.X - d.Width * 0.5f, y1 - len, d.Ground.X + d.Width * 0.5f, y1 + d.Width * 0.5f), dotSrc, DustColor.ToXna(a));
            }
            else
            {
                // 바닥에 닿아 납작하게 퍼지는 먼지
                var k = (age - reach) / PuffTime;
                var r = d.Width * (2f + 5f * k);
                BatchX.Blit(batch, dot, new RectF(d.Ground.X - r, d.Ground.Y - r * 0.45f, d.Ground.X + r, d.Ground.Y + r * 0.45f), dotSrc, DustColor.ToXna(d.Alpha * 0.8f * (1f - k) * (1f - k)));
            }
        }
        for (var i = 0; i < _stoneCount; i++)
        {
            ref readonly var s = ref _stones[i];
            var age = time - s.Born;
            if (age < 0f || age >= fall + StoneRest + StoneFade) continue;
            Begin();
            float h, a = 1f;
            if (age < fall) h = CeilingHeight - 0.5f * Gravity * age * age;
            else
            {
                // 한 번 작게 튀고 바닥에 머물다 흐려짐
                var land = age - fall;
                h = land < 0.18f ? s.Bounce * MathF.Sin(land / 0.18f * MathF.PI) : 0f;
                if (land > StoneRest) a = 1f - (land - StoneRest) / StoneFade;
                if (land < 0.25f)
                {
                    var k = land / 0.25f;
                    var r = s.Size * (2f + 3f * k);
                    BatchX.Blit(batch, dot, new RectF(s.Ground.X - r, s.Ground.Y - r * 0.4f, s.Ground.X + r, s.Ground.Y + r * 0.4f), dotSrc, DustColor.ToXna(0.45f * (1f - k)));
                }
            }
            var z = s.Size;
            var stretch = age < fall ? 1.5f : 1f;   // 떨어지는 동안 조금 길게(빠름)
            BatchX.Blit(batch, shard, new RectF(s.Ground.X - z * 0.5f, s.Ground.Y - h - z * 0.5f * stretch, s.Ground.X + z * 0.5f, s.Ground.Y - h + z * 0.5f * stretch), shardSrc, s.Color.ToXna(a));
        }
        if (begun) batch.End();
    }
}
