using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using Rectangle = Microsoft.Xna.Framework.Rectangle;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 횃불 불씨·연기(2026-11-29 사용자 "횃불에서 불씨가 튀어 오르고 연기가 천장으로 흐름"). 3D 방 벽 횃불(<c>WorldRenderer.DrawTorches</c>)이 프레임마다 불꽃 꼭대기를 알려 주면
/// 스테이지 틱이 넘어갈 때 새 알갱이를 낸다(자리는 생긴 때의 함수 — 멈추면 멈춤, 표시 전용 자체 난수).
/// <list type="bullet">
/// <item>불씨: 작은 주황 점이 흔들리며 튀어 올라(위로 빠르게 → 느려짐) 식으며 꺼진다. 빛 곱한 뒤 더하기 — 스스로 빛나고 블룸을 받는다.</item>
/// <item>연기: 구름 덩이가 불꽃 위에서 피어올라 부풀며 천장 쪽으로 흐르다 흩어진다(위로 갈수록 옆으로 퍼짐). 빛 곱한 뒤 알파 혼합, 색이 불꽃 가까이 따뜻한 회색 → 위로 어두운 회색.
/// 빛 곱하기 앞에 그리면 벽과 같은 비율로 밝아져 대비가 안 생겨(어두운 색·밝은 색 모두) 거의 안 보였다.</item>
/// </list>
/// 구름 무늬는 냉기 김과 같은 것(<see cref="FrostMist.CloudTexture"/>).
/// </summary>
public sealed class TorchFx : IDisposable
{
    public const int EmberCapacity = 512, SmokeCapacity = 384;
    /// <summary>횃불 하나에 틱마다 낼 확률(초당 약 60 × 값) — 불씨·연기.</summary>
    public const float EmberChance = 0.07f, SmokeChance = 0.16f;
    public const float EmberLife = 1.3f, SmokeLife = 3.2f;
    /// <summary>연기 처음 크기·부푸는 배율·최대 알파·오르는 거리(월드 px).</summary>
    public const float SmokeSize = 22f, SmokeGrow = 3.5f, SmokeAlpha = 1f, SmokeRise = 95f;
    /// <summary>연기 색: 불꽃 가까이(불빛 받은 따뜻한 회색) → 위(어두운 회색). 빛 곱한 뒤 그려 색이 그대로 보인다.</summary>
    public static readonly Rgb SmokeLit = new(120, 100, 82), SmokeDark = new(34, 31, 29);
    public static readonly Rgb EmberHot = new(255, 200, 110), EmberCool = new(220, 70, 20);

    private struct Ember { public Vector2 Origin, Vel; public float Born, Life, Size, Phase; }
    private struct Smoke { public Vector2 Origin; public float Born, Life, Size, Drift, Rot, Spin; public int Tex; }

    private readonly Ember[] _embers = new Ember[EmberCapacity];
    private readonly Smoke[] _smokes = new Smoke[SmokeCapacity];
    private int _emberCount, _emberNext, _smokeCount, _smokeNext;
    private readonly List<Vector2> _sources = new(32);
    private readonly Texture2D[] _cloud;
    private readonly Random _rng = new(0x70C4);
    private int _lastTick = -1;

    public TorchFx(GraphicsDevice device)
    {
        _cloud = new Texture2D[3];
        for (var v = 0; v < _cloud.Length; v++) _cloud[v] = FrostMist.CloudTexture(device, 301 + v * 53);
    }

    private float U() => (float)_rng.NextDouble();

    /// <summary>이번 프레임 프레임을 시작(지난 프레임 횃불 자리 비움).</summary>
    public void BeginFrame() => _sources.Clear();

    /// <summary>보이는 횃불 하나의 불꽃 꼭대기(월드 px).</summary>
    public void Source(Vector2 flameTop) => _sources.Add(flameTop);

    /// <summary>스테이지 틱이 넘어갔으면 횃불마다 새 불씨·연기. 틱이 거꾸로 가면(새 월드) 모두 비운다.</summary>
    public void Update(int stageTick)
    {
        if (stageTick < _lastTick) _emberCount = _emberNext = _smokeCount = _smokeNext = 0;
        if (stageTick == _lastTick) return;
        var steps = _lastTick < 0 ? 1 : Math.Clamp(stageTick - _lastTick, 1, 4);
        _lastTick = stageTick;
        var now = stageTick * World.Dt;
        foreach (var top in _sources)
            for (var s = 0; s < steps; s++)
            {
                if (U() < EmberChance)
                {
                    _embers[_emberNext] = new Ember
                    {
                        Origin = top + new Vector2((U() * 2f - 1f) * 3f, U() * 3f),
                        Vel = new Vector2((U() * 2f - 1f) * 14f, -(38f + 40f * U())),
                        Born = now, Life = EmberLife * (0.6f + 0.6f * U()), Size = 1.2f + 1.3f * U(), Phase = U() * MathF.Tau,
                    };
                    _emberNext = (_emberNext + 1) % EmberCapacity;
                    if (_emberCount < EmberCapacity) _emberCount++;
                }
                if (U() < SmokeChance)
                {
                    _smokes[_smokeNext] = new Smoke
                    {
                        Origin = top + new Vector2((U() * 2f - 1f) * 2f, -2f),
                        Born = now, Life = SmokeLife * (0.75f + 0.5f * U()), Size = SmokeSize * (0.8f + 0.4f * U()),
                        Drift = (U() * 2f - 1f) * 22f, Rot = U() * MathF.Tau, Spin = (U() * 2f - 1f) * 0.5f, Tex = _rng.Next(_cloud.Length),
                    };
                    _smokeNext = (_smokeNext + 1) % SmokeCapacity;
                    if (_smokeCount < SmokeCapacity) _smokeCount++;
                }
            }
    }

    /// <summary>연기(빛 곱한 뒤, 알파 혼합). <paramref name="time"/> = 스테이지 초(보간 포함).</summary>
    public void DrawSmoke(SpriteBatch batch, Matrix toTarget, float time)
    {
        if (_smokeCount == 0) return;
        var src = new Rectangle(0, 0, FrostMist.TextureSize, FrostMist.TextureSize);
        var origin = new XnaVector2(FrostMist.TextureSize / 2f, FrostMist.TextureSize / 2f);
        var begun = false;
        for (var i = 0; i < _smokeCount; i++)
        {
            ref readonly var s = ref _smokes[i];
            var age = time - s.Born;
            if (age < 0f || age >= s.Life) continue;
            var k = age / s.Life;
            var a = SmokeAlpha * Math.Clamp(k / 0.12f, 0f, 1f) * (1f - k) * (1f - k);
            if (a < 0.01f) continue;
            if (!begun)
            {
                batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, null, toTarget);
                begun = true;
            }
            var rise = SmokeRise * (1f - (1f - k) * (1f - k));            // 빨리 오르다 느려짐(천장에 닿아 퍼지듯)
            var sway = MathF.Sin(age * 1.7f + s.Rot) * 3f + s.Drift * k * k;   // 위로 갈수록 옆으로
            var size = s.Size * (1f + (SmokeGrow - 1f) * k);
            batch.Draw(_cloud[s.Tex], new XnaVector2(s.Origin.X + sway, s.Origin.Y - rise), src, Lerp(SmokeLit, SmokeDark, MathF.Min(1f, k * 1.6f)).ToXna(a), s.Rot + s.Spin * age, origin,
                       new XnaVector2(size / FrostMist.TextureSize, size * 0.8f / FrostMist.TextureSize), SpriteEffects.None, 0f);
        }
        if (begun) batch.End();
    }

    /// <summary>불씨(빛 곱한 뒤, 더하기). <paramref name="dot"/> = 둥근 빛 점 그림.</summary>
    public void DrawEmbers(SpriteBatch batch, Matrix toTarget, Texture2D dot, float time)
    {
        if (_emberCount == 0) return;
        var src = new Rectangle(0, 0, dot.Width, dot.Height);
        var begun = false;
        for (var i = 0; i < _emberCount; i++)
        {
            ref readonly var e = ref _embers[i];
            var age = time - e.Born;
            if (age < 0f || age >= e.Life) continue;
            var k = age / e.Life;
            if (!begun)
            {
                batch.Begin(SpriteSortMode.Deferred, BlendState.Additive, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, null, toTarget);
                begun = true;
            }
            // 위로 튀었다 공기에 느려짐 + 옆으로 흔들림
            var drag = (1f - MathF.Exp(-age * 1.6f)) / 1.6f;
            var pos = e.Origin + e.Vel * drag + new Vector2(MathF.Sin(age * 9f + e.Phase) * 2.5f * k, 0f);
            var flicker = 0.75f + 0.25f * MathF.Sin(age * 23f + e.Phase * 3f);
            var a = (1f - k) * flicker;
            var c = Lerp(EmberHot, EmberCool, k);
            var r = e.Size * (1.6f - 0.6f * k);
            batch.Draw(dot, new Rectangle((int)MathF.Round(pos.X - r * 2f), (int)MathF.Round(pos.Y - r * 2f), (int)MathF.Ceiling(r * 4f), (int)MathF.Ceiling(r * 4f)),
                       src, new Color(c.R / 255f * a, c.G / 255f * a, c.B / 255f * a, 1f));
        }
        if (begun) batch.End();
    }

    private static Rgb Lerp(Rgb a, Rgb b, float t) =>
        new((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    public void Dispose()
    {
        foreach (var t in _cloud) t.Dispose();
    }
}
