using System.Globalization;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using Rectangle = Microsoft.Xna.Framework.Rectangle;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 바닥 안개(2026-11-29 사용자 "바닥 안개 층 적용하자" — <c>VolumeLight.fx</c> GroundFog 기법). 빛줄기가 공중 공기라면 이건 바닥에 낮게 깔려 천천히 흐르는 안개다.
/// 안개 짙기만 1/<see cref="Div"/> 타깃의 RGBA에 높이별로 담는다(네 층에 두 번씩 표본).
/// <c>WorldRT</c> 해상도에서 보이는 높이와 빛 지도를 읽어 합성한다. 횃불 둘레는 따뜻하게 물들고 어둠 속에서는 거의 안 보인다.
/// 2026-12-22 부터 기본은 끔(사용자 "바닥의 안개 없는게 나아보임") — 콘솔 <c>fog on</c> 으로만 켠다.
/// 벽은 밑동만, 유닛은 발목까지 잠긴다(바닥 y 버퍼의 보이는 면 높이). 빛 지도를 곱한 뒤·빛줄기와 블룸 앞. 셰이더 빛일 때만, 못 읽으면 null.
/// </summary>
public sealed class GroundFog : IDisposable
{
    public const int Div = 4;
    /// <summary>안개 두께(월드 px)·짙기·색(빛 지도에 곱함 — 조금 푸른 회색).</summary>
    public const float Height = 60f, Density = 0.05f;
    public static readonly Microsoft.Xna.Framework.Vector3 Color3 = new(0.56f, 0.6f, 0.68f);
    /// <summary>
    /// 빛 지도에 더하는 바닥값 — 어두운 곳에서도 아주 옅게 보이게. 2026-11-29 사용자 "바닥 안개가 잘 안 보임": 짙기 0.032·두께 48·빛만으로는 거의 안 보여
    /// 짙기 0.05·두께 60·얼룩 덮는 면적을 넓히고 이 값을 더함(처음 0.075 는 화면 전체가 뿌옇게 덮였다).
    /// </summary>
    public const float Ambient = 0.06f;

    private readonly GraphicsDevice _device;
    private readonly Effect _effect;
    private RenderTarget2D? _rt, _flow;
    private readonly BlendState _add = new()
    {
        ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One,
        AlphaSourceBlend = Blend.One, AlphaDestinationBlend = Blend.One,
    };

    private GroundFog(GraphicsDevice device, Effect effect)
    {
        _device = device;
        _effect = effect;
    }

    public static GroundFog? TryLoad(GraphicsDevice device, IAppLog log)
    {
        try
        {
            var effect = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "VolumeLight.mgfxo")));
            log.Info("GROUNDFOG shader=on");
            return new GroundFog(device, effect);
        }
        catch (Exception e)
        {
            log.Info(string.Create(CultureInfo.InvariantCulture, $"GROUNDFOG shader=off reason=\"{e.GetType().Name}: {e.Message}\""));
            return null;
        }
    }

    /// <summary><paramref name="world"/> 에 안개를 덮는다(끝나면 <paramref name="world"/> 가 걸린 채). <paramref name="light"/> = 빛 지도(같은 화면 크기).</summary>
    public void Draw(SpriteBatch batch, RenderTarget2D world, Texture2D light, Vector2 camera, Vector2 viewSize, RenderTarget2D ground, Texture2D pixel, float time, SpellSurface surface)
    {
        int w = Math.Max(1, world.Width / Div), h = Math.Max(1, world.Height / Div);
        if (_rt is null || _rt.Width != w || _rt.Height != h)
        {
            _rt?.Dispose();
            _flow?.Dispose();
            _flow = null;
            _rt = new RenderTarget2D(_device, w, h, false, SurfaceFormat.HalfVector4, DepthFormat.None, 0, RenderTargetUsage.DiscardContents);
        }
        var p = _effect.Parameters;
        p["MatrixTransform"]?.SetValue(Matrix.CreateTranslation(-camera.X, -camera.Y, 0f) * Matrix.CreateScale(w / viewSize.X, h / viewSize.Y, 1f)
                                       * Matrix.CreateOrthographicOffCenter(0, w, h, 0, 0, -1));
        p["RectMin"]?.SetValue(new XnaVector2(camera.X, camera.Y));
        p["RectSize"]?.SetValue(new XnaVector2(viewSize.X, viewSize.Y));
        p["Camera"]?.SetValue(new XnaVector2(camera.X, camera.Y));
        p["ViewSize"]?.SetValue(new XnaVector2(viewSize.X, viewSize.Y));
        p["Time"]?.SetValue(time);
        p["GroundTexture"]?.SetValue(ground);
        p["LightTexture"]?.SetValue(light);
        p["GroundFogHeight"]?.SetValue(Height);
        p["GroundFogDensity"]?.SetValue(Density);
        p["GroundFogColor"]?.SetValue(Color3);
        p["GroundFogAmbient"]?.SetValue(Ambient);
        if (surface.HasFlow)
        {
            _flow ??= new RenderTarget2D(_device, w, h, false, SurfaceFormat.HalfVector4, DepthFormat.None);
            DrawFlow(batch, pixel, surface, time, _flow);
        }
        _effect.CurrentTechnique = _effect.Techniques["GroundFog"];

        _device.SetRenderTarget(_rt);
        _device.Clear(Color.Transparent);
        batch.Begin(SpriteSortMode.Immediate, BlendState.Opaque, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone, _effect);
        BatchX.Blit(batch, pixel, new RectF(camera.X, camera.Y, camera.X + viewSize.X, camera.Y + viewSize.Y), new Rectangle(0, 0, 1, 1), Color.White);
        batch.End();

        _device.SetRenderTarget(world);
        p["HasFlow"]?.SetValue(surface.HasFlow ? 1f : 0f);
        p["FlowTexture"]?.SetValue(surface.HasFlow ? (Texture2D)_flow! : pixel);
        p["MatrixTransform"]?.SetValue(Matrix.CreateOrthographicOffCenter(0, world.Width, world.Height, 0, 0, -1));
        _effect.CurrentTechnique = _effect.Techniques["GroundFogComposite"];
        batch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, _effect);
        batch.Draw(_rt, new Rectangle(0, 0, world.Width, world.Height), Color.White);
        batch.End();
    }

    // 안개와 같은 해상도에서 영향이 닿는 사각형만 더한다. XY는 이동량, Z는 밀도 변화, W는 먼지.
    private void DrawFlow(SpriteBatch batch, Texture2D pixel, SpellSurface surface, float time, RenderTarget2D flow)
    {
        _device.SetRenderTarget(flow);
        _device.Clear(Color.Transparent);
        _effect.CurrentTechnique = _effect.Techniques["Flow"];
        var src = new Rectangle(0, 0, 1, 1);
        batch.Begin(SpriteSortMode.Deferred, _add, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone, _effect);
        foreach (var wake in surface.Wakes)
        {
            var t = Math.Clamp((time - wake.Born) / SpellSurface.WakeLife, 0f, 1f);
            var c = wake.Pos;
            var r = wake.Radius * (0.7f + t);
            BatchX.Blit(batch, pixel, new RectF(c.X - r, c.Y - r * 0.5f, c.X + r, c.Y + r * 0.5f), src,
                new Color(0.5f + wake.Dir.X * 0.5f, 0.5f + wake.Dir.Y * 0.5f, t * 0.45f, 1f - t));
        }
        foreach (var draft in surface.Drafts)
        {
            var age = Math.Clamp((time - draft.Born) / SpellSurface.DraftLife, 0f, 1f);
            var fade = 1f - age * age * (3f - 2f * age);
            var burst = draft.Dir == Vector2.Zero;
            var spread = burst ? 1f - MathF.Pow(1f - age, 8f) : 0.76f + 0.76f * age;
            var r = draft.Radius * spread;
            var c = draft.Pos;
            // 폭발은 기존 충격파 뒤에 천천히 걷히는 밀도 변화만 더한다.
            var color = burst
                ? new Color(0.69f, 0.31f, 0.5f, draft.Strength * fade * Math.Min(1f, age * 5f))
                : new Color(0.5f + draft.Dir.X * 0.5f, 0.5f + draft.Dir.Y * 0.5f, age * 0.45f, draft.Strength * fade);
            BatchX.Blit(batch, pixel, new RectF(c.X - r, c.Y - r * 0.5f, c.X + r, c.Y + r * 0.5f), src, color);
        }
        for (var i = 0; i < surface.Waves.Count; i++)
        {
            var wave = surface.Waves[i];
            var c = wave.Pos;
            var r = wave.Radius + wave.Width;
            var mask = wave.Mask ?? pixel;
            BatchX.Blit(batch, mask, new RectF(c.X - r, c.Y - r * 0.5f, c.X + r, c.Y + r * 0.5f), mask.Bounds,
                new Color(wave.Radius / r, wave.Width / r, 0.5f + 0.5f * wave.Dust, Math.Min(1f, wave.Strength)));
        }
        batch.End();
    }

    public void Dispose()
    {
        _rt?.Dispose();
        _flow?.Dispose();
        _add.Dispose();
        _effect.Dispose();
    }
}
