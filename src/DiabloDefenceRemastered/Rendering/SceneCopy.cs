using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Rectangle = Microsoft.Xna.Framework.Rectangle;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 지금 그리는 화면을 읽으면서 그릴 때 쓰는 사본. 창이 크면 한 장이 60MB 를 넘어 효과마다 갖지 않고 이 한 장을 돌려쓴다.
/// 다음에 베끼는 쪽이 덮으므로 베낀 바로 다음 그리기에서만 읽는다.
/// </summary>
public sealed class SceneCopy(GraphicsDevice device) : IDisposable
{
    private RenderTarget2D? _target;

    /// <summary>사본 자리. 안에 무엇이 있는지는 정해져 있지 않다.</summary>
    public RenderTarget2D Target(int width, int height)
    {
        if (_target?.Width == width && _target.Height == height) return _target;
        _target?.Dispose();
        return _target = new RenderTarget2D(device, width, height, false, SurfaceFormat.HalfVector4, DepthFormat.None);
    }

    /// <summary><paramref name="scene"/> 을 그대로 베낀다. <paramref name="area"/> 를 주면 그 자리만 베낀다. 끝나면 <paramref name="scene"/> 이 다시 걸려 있다.</summary>
    public RenderTarget2D Take(SpriteBatch batch, RenderTarget2D scene, Rectangle? area = null)
    {
        var target = Target(scene.Width, scene.Height);
        var part = area ?? scene.Bounds;
        device.SetRenderTarget(target);
        batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.PointClamp);
        if (!part.IsEmpty) batch.Draw(scene, part, part, Color.White);
        batch.End();
        device.SetRenderTarget(scene);
        return target;
    }

    public void Dispose() => _target?.Dispose();
}
