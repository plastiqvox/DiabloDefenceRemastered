using System.Globalization;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using Rectangle = Microsoft.Xna.Framework.Rectangle;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 열 왜곡·충격파(2026-11-29 사용자 "열 왜곡·충격파 넣자" — <c>Distortion.fx</c>). 블룸 뒤·틸트 시프트 앞에서 <c>WorldRT</c> 를 한 번 비튼다(빛 번짐도 함께 일렁임).
/// <list type="number">
/// <item>열 왜곡: 불 마법 빛(<see cref="WorldFrame.HeatLights"/> — 장판·폭발 같은 이펙트·날아가는 탄·떨어지는 돌 가운데 따뜻한 색, 2026-11-29 사용자 "불 마법 위주로, 포션은 빼고")마다
/// 빛 자리 위로 아지랑이. 처음엔 고른 빛 전부에서 따뜻한 색을 골라 포션·횃불까지 일렁였다.</item>
/// <item>충격파: 흔들림이 붙은 이펙트(불 폭발·메테오·시체 폭발·감전 — 데이터 <c>shake</c>)마다 바닥에 누운 고리가 <see cref="WaveTime"/> 동안 퍼진다.
/// 노바는 실제 전기 고리의 반경과 벽 가림을 따른다. <see cref="SpellSurface"/>가 안개와 굴절에 같은 고리를 넘긴다.</item>
/// </list>
/// 둘을 <see cref="Div"/> 배 줄인 왜곡 지도에 더한 뒤, 사본을 그만큼 비틀어 다시 그린다. 원천이 없으면 아무것도 안 한다. 셰이더를 못 읽으면 null.
/// </summary>
public sealed class Distortion : IDisposable
{
    public const int Div = 4;
    /// <summary>왜곡 지도 채널 1 = 이만큼 밀림(월드 px).</summary>
    public const float MaxPx = 10f;
    // 아래 세기들은 1 = 6px 로 맞춰 둔 값이다(안개도 같은 값을 읽는다). 지도에 쓸 때만 바꾼다.
    private const float Unit = 6f / MaxPx;
    /// <summary>열 왜곡 세기(채널 값)·크기(빛 반경 배율, 월드 px 범위)·위로 뻗는 높이 배율.</summary>
    public const float HeatStrength = 0.9f, HeatSizeMul = 0.22f, HeatMinSize = 18f, HeatMaxSize = 64f, HeatTall = 2.2f;
    /// <summary>충격파 시간(초)·기본 반지름·띠 두께(월드 px)·세기(흔들림 px 당 채널 값, 최대).</summary>
    public const float WaveTime = 0.45f, WaveBaseRadius = 70f, WaveWidth = 16f, WavePerShakePx = 0.4f, WaveMaxStrength = 1.5f;
    /// <summary>충격파 퍼지는 반지름 배율(이펙트 반경보다 조금 멀리).</summary>
    public const float WaveReach = 2f;

    private readonly GraphicsDevice _device;
    private readonly Effect _effect;
    private RenderTarget2D? _map, _copy;

    internal static readonly BlendState Add = new()
    {
        Name = "DistortionAdd",
        ColorBlendFunction = BlendFunction.Add, ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One,
        AlphaBlendFunction = BlendFunction.Add, AlphaSourceBlend = Blend.One, AlphaDestinationBlend = Blend.One,
    };

    private Distortion(GraphicsDevice device, Effect effect)
    {
        _device = device;
        _effect = effect;
    }

    public static Distortion? TryLoad(GraphicsDevice device, IAppLog log)
    {
        try
        {
            var effect = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "Distortion.mgfxo")));
            log.Info("DISTORTION shader=on");
            return new Distortion(device, effect);
        }
        catch (Exception e)
        {
            log.Info(string.Create(CultureInfo.InvariantCulture, $"DISTORTION shader=off reason=\"{e.GetType().Name}: {e.Message}\""));
            return null;
        }
    }

    /// <summary>열 왜곡 원천으로 칠 최소 <see cref="Warmth"/>.</summary>
    public const float MinWarmth = 0.2f;

    /// <summary>따뜻한 빛인가(열 왜곡 원천) — 0..1.</summary>
    public static float Warmth(Rgb c) => Math.Clamp((c.R - c.B * 1.4f) / 160f, 0f, 1f) * Math.Clamp((c.R - 120f) / 100f, 0f, 1f);

    /// <summary>
    /// <paramref name="world"/> 를 비튼다(끝나면 <paramref name="world"/> 가 걸린 채). <paramref name="toWorldPx"/> = 월드 → <paramref name="world"/> px,
    /// <paramref name="waves"/> = 이번 프레임의 충격파, <paramref name="time"/> = 아지랑이 흐름(초),
    /// <paramref name="more"/> = 제 모양으로 비트는 것(아르켄의 궤적). 월드 → 왜곡 지도 행렬을 받아 <see cref="Add"/> 로 더하고, 그린 것이 있으면 참을 돌려준다.
    /// </summary>
    public void Apply(SpriteBatch batch, RenderTarget2D world, Matrix toWorldPx, Vector2 viewSize, ReadOnlySpan<PointLight> lights,
                      IReadOnlyList<SpellSurface.Wave> waves, float flatHeight, float time, Texture2D pixel, Func<Matrix, bool>? more = null)
    {
        int w = Math.Max(1, world.Width / Div), h = Math.Max(1, world.Height / Div);
        if (_map is null || _map.Width != w || _map.Height != h)
        {
            _map?.Dispose();
            _map = new RenderTarget2D(_device, w, h, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.DiscardContents);
        }
        var p = _effect.Parameters;
        var toMap = toWorldPx * Matrix.CreateScale((float)w / world.Width, (float)h / world.Height, 1f) * Matrix.CreateOrthographicOffCenter(0, w, h, 0, 0, -1);
        p["MatrixTransform"]?.SetValue(toMap);
        p["Time"]?.SetValue(time);
        var src = new Rectangle(0, 0, 1, 1);
        var any = false;

        _device.SetRenderTarget(_map);
        _device.Clear(Color.Transparent);

        // 1. 열 왜곡(빛마다 색 알파 = 세기 — 한 번에 모아 그림)
        _effect.CurrentTechnique = _effect.Techniques["Heat"];
        p["Strength"]?.SetValue(Unit);
        batch.Begin(SpriteSortMode.Deferred, Add, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone, _effect);
        foreach (var (pos, radius, color, k, height, lantern) in lights)
        {
            if (lantern) continue;
            var s = Warmth(color) * Math.Clamp(k, 0f, 1.5f) * HeatStrength;
            if (s < 0.02f) continue;
            var size = Math.Clamp(radius * HeatSizeMul, HeatMinSize, HeatMaxSize);
            var flame = new Vector2(pos.X, pos.Y - (height > 0f ? height : flatHeight * 0.3f));
            // 불꽃 자리를 아래쪽 1/4 에 두고 위로 길게
            var rect = new RectF(flame.X - size * 0.5f, flame.Y - size * HeatTall * 0.75f, flame.X + size * 0.5f, flame.Y + size * HeatTall * 0.25f);
            BatchX.Blit(batch, pixel, rect, src, new Color(1f, 1f, 1f, Math.Min(1f, s)));
            any = true;
        }
        batch.End();

        // 2. 충격파(이펙트마다 진행·크기가 달라 바로 그리기)
        _effect.CurrentTechnique = _effect.Techniques["Wave"];
        var began = false;
        for (var i = 0; i < waves.Count; i++)
        {
            var wave = waves[i];
            if (!began)
            {
                batch.Begin(SpriteSortMode.Immediate, Add, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone, _effect);
                began = true;
            }
            // 사각형 = 고리 끝까지(+ 띠 두께), y 는 바닥 타원이라 절반
            var rx = wave.Radius + wave.Width;
            var ry = rx * 0.5f;
            p["WaveRadius"]?.SetValue(wave.Radius);
            p["WaveSize"]?.SetValue(new XnaVector2(rx, ry));
            p["WaveWidth"]?.SetValue(wave.Width);
            p["Strength"]?.SetValue(wave.Strength * Unit);
            var mask = wave.Mask ?? pixel;
            BatchX.Blit(batch, mask, new RectF(wave.Pos.X - rx, wave.Pos.Y - ry, wave.Pos.X + rx, wave.Pos.Y + ry), mask.Bounds, Color.White);
            any = true;
        }
        if (began) batch.End();
        any |= more?.Invoke(toMap) == true;

        _device.SetRenderTarget(world);
        if (!any) return;

        // 3. 사본을 비틀어 다시 그림
        if (_copy is null || _copy.Width != world.Width || _copy.Height != world.Height)
        {
            _copy?.Dispose();
            _copy = new RenderTarget2D(_device, world.Width, world.Height, false, world.Format, DepthFormat.None, 0, RenderTargetUsage.DiscardContents);
        }
        var full = new Rectangle(0, 0, world.Width, world.Height);
        _device.SetRenderTarget(_copy);
        batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.PointClamp);
        batch.Draw(world, full, Color.White);
        batch.End();
        _device.SetRenderTarget(world);
        p["MatrixTransform"]?.SetValue(Matrix.CreateOrthographicOffCenter(0, world.Width, world.Height, 0, 0, -1));
        p["MaxUv"]?.SetValue(new XnaVector2(MaxPx / viewSize.X, MaxPx / viewSize.Y));
        p["DistortTexture"]?.SetValue(_map);
        _effect.CurrentTechnique = _effect.Techniques["Apply"];
        batch.Begin(SpriteSortMode.Immediate, BlendState.Opaque, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, _effect);
        batch.Draw(_copy, full, Color.White);
        batch.End();
    }

    public void Dispose()
    {
        _map?.Dispose();
        _copy?.Dispose();
        _effect.Dispose();
    }
}
