using System.Globalization;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using Rectangle = Microsoft.Xna.Framework.Rectangle;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// FXAA(2026-11-29 사용자 "FXAA(가장자리 매끈하게) 반영" — <c>Fxaa.fx</c>, 그래픽 설정 "계단 줄이기"). 월드 그림 마지막(블룸·가장자리 흐림 뒤)에
/// 한 번 걸러 쓴다 — UI 는 이 뒤에 그려 글자는 흐려지지 않는다. 셰이더를 못 읽으면 null.
/// </summary>
public sealed class FxaaRenderer : IDisposable
{
    private readonly GraphicsDevice _device;
    private readonly Effect _effect;
    private RenderTarget2D? _copy;

    private FxaaRenderer(GraphicsDevice device, Effect effect)
    {
        _device = device;
        _effect = effect;
    }

    public static FxaaRenderer? TryLoad(GraphicsDevice device, IAppLog log)
    {
        try
        {
            var effect = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "Fxaa.mgfxo")));
            log.Info("FXAA shader=on");
            return new FxaaRenderer(device, effect);
        }
        catch (Exception e)
        {
            log.Info(string.Create(CultureInfo.InvariantCulture, $"FXAA shader=off reason=\"{e.GetType().Name}: {e.Message}\""));
            return null;
        }
    }

    /// <summary><paramref name="source"/> 를 걸러 <paramref name="world"/> 에 쓴다(끝나면 <paramref name="world"/> 가 걸린 채). 둘이 같으면 사본을 뜬다.</summary>
    public void Apply(SpriteBatch batch, RenderTarget2D source, RenderTarget2D world)
    {
        var full = new Rectangle(0, 0, world.Width, world.Height);
        if (source == world) source = Copy(batch, world, full);

        _device.SetRenderTarget(world);
        var p = _effect.Parameters;
        p["MatrixTransform"]?.SetValue(Matrix.CreateOrthographicOffCenter(0, world.Width, world.Height, 0, 0, -1));
        p["InvSize"]?.SetValue(new XnaVector2(1f / world.Width, 1f / world.Height));
        _effect.CurrentTechnique = _effect.Techniques["Fxaa"];
        batch.Begin(SpriteSortMode.Immediate, BlendState.Opaque, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, _effect);
        batch.Draw(source, full, Color.White);
        batch.End();
    }

    private RenderTarget2D Copy(SpriteBatch batch, RenderTarget2D world, Rectangle full)
    {
        if (_copy is null || _copy.Width != world.Width || _copy.Height != world.Height)
        {
            _copy?.Dispose();
            _copy = new RenderTarget2D(_device, world.Width, world.Height, false, world.Format, DepthFormat.None, 0, RenderTargetUsage.DiscardContents);
        }
        _device.SetRenderTarget(_copy);
        batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.PointClamp);
        batch.Draw(world, full, Color.White);
        batch.End();
        return _copy;
    }

    public void Dispose()
    {
        _copy?.Dispose();
        _effect.Dispose();
    }
}
