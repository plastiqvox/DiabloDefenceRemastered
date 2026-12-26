using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using Rectangle = Microsoft.Xna.Framework.Rectangle;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>바깥 방의 달빛(<c>Moonlight.fx</c>): 빛 지도에 더하는 전체 화면 한 번과, 1/4 해상도의 옅은 빛줄기.</summary>
public sealed class Moonlight : IDisposable
{
    private const int AirDiv = 4;
    private readonly GraphicsDevice _device;
    private readonly Effect _fx;
    private RenderTarget2D? _air;

    private static readonly BlendState Add = new()
    {
        Name = "MoonlightAdd",
        ColorBlendFunction = BlendFunction.Add, ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One,
        AlphaBlendFunction = BlendFunction.Add, AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One,
    };

    private Moonlight(GraphicsDevice device, Effect fx) => (_device, _fx) = (device, fx);

    public static Moonlight? TryLoad(GraphicsDevice device, IAppLog log)
    {
        try
        {
            return new Moonlight(device, new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "Moonlight.mgfxo"))));
        }
        catch (Exception e)
        {
            log.Info($"MOONLIGHT shader=off reason=\"{e.GetType().Name}: {e.Message}\"");
            return null;
        }
    }

    private void Prepare(RoomMesh room, IsoMath iso, Vector2 camera, Vector2 viewSize, Texture2D ground, Texture2D normals, int width, int height, float time)
    {
        var sky = room.Sky!;
        var p = _fx.Parameters;
        p["MatrixTransform"]?.SetValue(Matrix.CreateOrthographicOffCenter(0, width, height, 0, 0, -1));
        p["Camera"]?.SetValue(new XnaVector2(camera.X, camera.Y));
        p["ViewSize"]?.SetValue(new XnaVector2(viewSize.X, viewSize.Y));
        p["Iso"]?.SetValue(new XnaVector4(32f * iso.N, iso.H + 16f, iso.N, room.HeightCells));
        p["Moon"]?.SetValue(sky.Moon);
        p["MoonColor"]?.SetValue(sky.MoonColor);
        p["Fill"]?.SetValue(sky.Fill);
        p["Under"]?.SetValue(sky.Under);
        p["Span"]?.SetValue(new XnaVector2((iso.N - 1) * 0.5f, sky.Span));
        p["MaxZ"]?.SetValue(room.HeightMax);
        p["Canopy"]?.SetValue(sky.Air > 0f ? 1f : 0f);
        p["Time"]?.SetValue(time);
        p["Air"]?.SetValue(sky.Air);
        p["Sink"]?.SetValue(sky.Sink);
        p["GroundTexture"]?.SetValue(ground);
        p["NormalTexture"]?.SetValue(normals);
        p["OccTexture"]?.SetValue(room.Heights);
        p["MaskTexture"]?.SetValue(sky.Mask);
    }

    /// <summary><paramref name="light"/> 에 달빛을, <paramref name="specular"/> 에 젖은 면의 반짝임을 더한다. 끝나면 <paramref name="light"/> 가 걸려 있다.</summary>
    public void Light(SpriteBatch batch, Texture2D pixel, RenderTarget2D light, RenderTarget2D? specular, RoomMesh room, IsoMath iso,
                      Vector2 camera, Vector2 viewSize, Texture2D ground, Texture2D normals, float time)
    {
        Prepare(room, iso, camera, viewSize, ground, normals, light.Width, light.Height, time);
        if (specular is not null) _device.SetRenderTargets(light, specular);
        _fx.CurrentTechnique = _fx.Techniques["Surface"];
        batch.Begin(SpriteSortMode.Immediate, Add, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone, _fx);
        batch.Draw(pixel, new Rectangle(0, 0, light.Width, light.Height), Color.White);
        batch.End();
        if (specular is not null) _device.SetRenderTarget(light);
    }

    /// <summary>가지 사이로 떨어지는 빛줄기를 <paramref name="world"/>(선형)에 더한다.</summary>
    public void Air(SpriteBatch batch, Texture2D pixel, RenderTarget2D world, RoomMesh room, IsoMath iso, Vector2 camera, Vector2 viewSize,
                    Texture2D ground, Texture2D normals, float time)
    {
        if (room.Sky is not { Air: > 0f }) return;
        int w = Math.Max(1, world.Width / AirDiv), h = Math.Max(1, world.Height / AirDiv);
        if (_air is null || _air.Width != w || _air.Height != h)
        {
            _air?.Dispose();
            _air = new RenderTarget2D(_device, w, h, false, SurfaceFormat.HalfVector4, DepthFormat.None, 0, RenderTargetUsage.DiscardContents);
        }
        Prepare(room, iso, camera, viewSize, ground, normals, w, h, time);
        _device.SetRenderTarget(_air);
        _fx.CurrentTechnique = _fx.Techniques["AirLight"];
        batch.Begin(SpriteSortMode.Immediate, BlendState.Opaque, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone, _fx);
        batch.Draw(pixel, new Rectangle(0, 0, w, h), Color.White);
        batch.End();
        _device.SetRenderTarget(world);
        batch.Begin(SpriteSortMode.Deferred, Add, SamplerState.LinearClamp);
        batch.Draw(_air, new Rectangle(0, 0, world.Width, world.Height), Color.White);
        batch.End();
    }

    public void Dispose()
    {
        _air?.Dispose();
        _fx.Dispose();
    }
}
