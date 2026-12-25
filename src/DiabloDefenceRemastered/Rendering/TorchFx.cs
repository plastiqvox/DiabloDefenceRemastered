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
/// 타는 적 몸(2026-11-30 사용자 "화염 마법 도트딜 들어갈 때 몸에 잔불과 연기") 도 같은 장치를 <see cref="Burning"/> 모양으로 따로 하나 둔다 — 몸 상자 안 아무 데서나 나온다.
/// </summary>
public sealed class TorchFx : IDisposable
{
    /// <summary>
    /// 내는 모양. 확률 = 내는 곳 하나에 틱마다(초당 약 60 × 값). 연기 크기·오르는 거리·불씨 속도는 월드 px.
    /// 연기 색은 불꽃 가까이(불빛 받은 따뜻한 회색) → 위(어두운 회색) — 빛 곱한 뒤 그려 색이 그대로 보인다.
    /// </summary>
    public sealed record Style(int EmberCapacity, int SmokeCapacity, float EmberChance, float SmokeChance, float EmberLife, float SmokeLife,
                               float EmberSize, float EmberRise, float EmberSide,
                               float SmokeSize, float SmokeGrow, float SmokeAlpha, float SmokeRise, Rgb SmokeLit, Rgb SmokeDark);

    /// <summary>3D 방 횃불과 화로의 불씨·연기. 벽 횃불은 불길 크기에 맞춰 작게 낸다.</summary>
    public static readonly Style Torch = new(512, 384, 0.07f, 0.16f, 1.3f, 3.2f, 1.2f, 38f, 14f, 22f, 3.5f, 1f, 95f, new(120, 100, 82), new(34, 31, 29));
    /// <summary>
    /// 타는 적: 몸 둘레에서 잔불이 자주 튀고(짧게) 옅고 짙은 연기가 머리 위로 조금 오른다. 적이 움직이면 연기가 뒤에 남아 꼬리가 된다.
    /// 탐은 한 번에 여럿 걸려 수가 많다 — 고리 버퍼라 넘치면 오래된 것부터 덮는다.
    /// </summary>
    public static readonly Style Burning = new(1024, 768, 0.3f, 0.15f, 1f, 1.8f, 1.3f, 28f, 18f, 22f, 2.6f, 0.9f, 70f, new(70, 58, 48), new(18, 17, 16));

    public static readonly Rgb EmberHot = new(255, 200, 110), EmberCool = new(220, 70, 20);
    private readonly Style _style;

    private struct Ember { public Vector2 Origin, Vel; public float Born, Life, Size, Phase; }
    private struct Smoke { public Vector2 Origin; public float Born, Life, Size, Drift, Rot, Spin; public int Tex; }

    private readonly Ember[] _embers;
    private readonly Smoke[] _smokes;
    private int _emberCount, _emberNext, _smokeCount, _smokeNext;
    private readonly List<(Vector2 At, Vector2 Spread, float Scale)> _sources = new(32);
    private readonly Texture2D[] _cloud;
    private readonly Random _rng = new(0x70C4);
    private int _lastTick = -1;

    public TorchFx(GraphicsDevice device, Style style)
    {
        _style = style;
        _embers = new Ember[style.EmberCapacity];
        _smokes = new Smoke[style.SmokeCapacity];
        _cloud = new Texture2D[3];
        for (var v = 0; v < _cloud.Length; v++) _cloud[v] = FrostMist.CloudTexture(device, 301 + v * 53);
    }

    private float U() => (float)_rng.NextDouble();

    /// <summary>이번 프레임 프레임을 시작(지난 프레임 횃불 자리 비움).</summary>
    public void BeginFrame() => _sources.Clear();

    /// <summary>보이는 내는 곳 하나(월드 px) — 횃불은 불꽃 꼭대기 한 점. <paramref name="spread"/> = 그 점 둘레 상자(가로 ±X, 위로 Y — 타는 몸).</summary>
    public void Source(Vector2 at, Vector2 spread = default, float scale = 1f) => _sources.Add((at, spread, scale));

    /// <summary>스테이지 틱이 넘어갔으면 횃불마다 새 불씨·연기. 틱이 거꾸로 가면(새 월드) 모두 비운다.</summary>
    public void Update(int stageTick)
    {
        if (stageTick < _lastTick) _emberCount = _emberNext = _smokeCount = _smokeNext = 0;
        if (stageTick == _lastTick) return;
        var steps = _lastTick < 0 ? 1 : Math.Clamp(stageTick - _lastTick, 1, 4);
        _lastTick = stageTick;
        var now = stageTick * World.Dt;
        var st = _style;
        foreach (var (top, spread, scale) in _sources)
            for (var s = 0; s < steps; s++)
            {
                if (U() < st.EmberChance * scale)
                {
                    _embers[_emberNext] = new Ember
                    {
                        Origin = top + new Vector2((U() * 2f - 1f) * (3f + spread.X), U() * 3f - U() * spread.Y),
                        Vel = new Vector2((U() * 2f - 1f) * st.EmberSide, -st.EmberRise * (1f + 1.05f * U())),
                        Born = now, Life = st.EmberLife * (0.6f + 0.6f * U()), Size = st.EmberSize * scale * (1f + 1.1f * U()), Phase = U() * MathF.Tau,
                    };
                    _emberNext = (_emberNext + 1) % _embers.Length;
                    if (_emberCount < _embers.Length) _emberCount++;
                }
                if (U() < st.SmokeChance)
                {
                    // 몸이면 위쪽 절반에서(어깨·머리 둘레) 피어오름
                    _smokes[_smokeNext] = new Smoke
                    {
                        Origin = top + new Vector2((U() * 2f - 1f) * (2f + spread.X * 0.7f), -2f - spread.Y * (0.5f + 0.5f * U())),
                        Born = now, Life = st.SmokeLife * (0.75f + 0.5f * U()), Size = st.SmokeSize * MathF.Sqrt(scale) * (0.8f + 0.4f * U()),
                        Drift = (U() * 2f - 1f) * 22f, Rot = U() * MathF.Tau, Spin = (U() * 2f - 1f) * 0.5f, Tex = _rng.Next(_cloud.Length),
                    };
                    _smokeNext = (_smokeNext + 1) % _smokes.Length;
                    if (_smokeCount < _smokes.Length) _smokeCount++;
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
            var a = _style.SmokeAlpha * Math.Clamp(k / 0.12f, 0f, 1f) * (1f - k) * (1f - k);
            if (a < 0.01f) continue;
            if (!begun)
            {
                batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, null, toTarget);
                begun = true;
            }
            var rise = _style.SmokeRise * (1f - (1f - k) * (1f - k));     // 빨리 오르다 느려짐(천장에 닿아 퍼지듯)
            var sway = MathF.Sin(age * 1.7f + s.Rot) * 3f + s.Drift * k * k;   // 위로 갈수록 옆으로
            var size = s.Size * (1f + (_style.SmokeGrow - 1f) * k);
            batch.Draw(_cloud[s.Tex], new XnaVector2(s.Origin.X + sway, s.Origin.Y - rise), src, Lerp(_style.SmokeLit, _style.SmokeDark, MathF.Min(1f, k * 1.6f)).ToXna(a), s.Rot + s.Spin * age, origin,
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
            // 작은 불씨가 식을 때 크기가 한 픽셀씩 튀지 않도록 소수점 좌표를 유지한다.
            var r = e.Size * (1.6f - 0.6f * k);
            BatchX.Blit(batch, dot, new RectF(pos.X - r, pos.Y - r, pos.X + r, pos.Y + r),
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
