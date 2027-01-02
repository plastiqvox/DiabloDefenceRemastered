using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Graphics.PackedVector;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using Rectangle = Microsoft.Xna.Framework.Rectangle;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>월드 색을 FP16 리니어로 합성하고 Dual Kawase 블룸 뒤 한 번만 표시 색으로 변환한다.</summary>
public sealed class HdrScene : IDisposable
{
    private readonly Effect _scene, _kawase;
    private readonly IAppLog _log;
    private readonly bool _inspect;
    private bool _probed;
    private static readonly BlendState Emission = new()
    {
        ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One,
        AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One,
    };
    private RenderTarget2D? _copy;
    /// <summary>톤매핑 노출(ACES 앞 배율) — <see cref="ToneMap"/>·<see cref="ToDisplay"/>·<see cref="FromDisplay"/> 가 같은 값을 써야 왕복이 맞는다.</summary>
    public const float Exposure = 0.65f;
    private readonly RenderTarget2D?[] _down = new RenderTarget2D?[4], _up = new RenderTarget2D?[4];
    private HdrScene(Effect scene, Effect kawase, IAppLog log, bool inspect) => (_scene, _kawase, _log, _inspect) = (scene, kawase, log, inspect);

    public static HdrScene? TryLoad(GraphicsDevice device, IAppLog log, bool inspect = false)
    {
        Effect? scene = null;
        try
        {
            var shaders = Path.Combine(AppContext.BaseDirectory, "Shaders");
            scene = new Effect(device, File.ReadAllBytes(Path.Combine(shaders, "HdrScene.mgfxo")));
            var kawase = new Effect(device, File.ReadAllBytes(Path.Combine(shaders, "DualKawase.mgfxo")));
            log.Info("HDR scene=HalfVector4 lighting=linear bloom=dual_kawase tone=aces");
            return new HdrScene(scene, kawase, log, inspect);
        }
        catch (Exception e) { scene?.Dispose(); log.Info($"HDR scene=off reason=\"{e.Message}\""); return null; }
    }

    /// <summary>불투명 색 패스는 sRGB 알베도 자료다. 조명 곱셈 전에 선형화한다.</summary>
    public void DecodeAlbedo(SpriteBatch batch, RenderTarget2D world)
    {
        Ensure(batch.GraphicsDevice, world.Width, world.Height);
        _scene.CurrentTechnique = _scene.Techniques["Decode"];
        Pass(batch, world, _copy!, _scene);
        Pass(batch, _copy!, world, null);
    }

    /// <summary>선형 월드 한 조각의 사본. 표시 색 변환과 같은 대상을 쓰므로 바로 다음 그리기에서만 읽는다. 끝나면 <paramref name="world"/> 가 걸려 있다.</summary>
    public Texture2D Snapshot(SpriteBatch batch, RenderTarget2D world, Rectangle area)
    {
        Ensure(batch.GraphicsDevice, world.Width, world.Height);
        batch.GraphicsDevice.SetRenderTarget(_copy);
        batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone);
        batch.Draw(world, area, area, Color.White);
        batch.End();
        batch.GraphicsDevice.SetRenderTarget(world);
        return _copy!;
    }

    public Effect LightEffect(RenderTarget2D world)
    {
        _scene.CurrentTechnique = _scene.Techniques["Light"];
        _scene.Parameters["MatrixTransform"]?.SetValue(Matrix.CreateOrthographicOffCenter(0, world.Width, world.Height, 0, 0, -1));
        return _scene;
    }

    public void Bloom(SpriteBatch batch, RenderTarget2D world, float strength)
    {
        Ensure(batch.GraphicsDevice, world.Width, world.Height);
        _scene.CurrentTechnique = _scene.Techniques["Extract"];
        Pass(batch, world, _down[0]!, _scene);
        _kawase.CurrentTechnique = _kawase.Techniques["Down"];
        for (var i = 1; i < _down.Length; i++)
            Kawase(batch, _down[i - 1]!, _down[i]!, false);
        Texture2D source = _down[^1]!;
        _kawase.CurrentTechnique = _kawase.Techniques["Up"];
        for (var i = _down.Length - 2; i >= 0; i--)
        {
            _kawase.Parameters["DetailTexture"]?.SetValue(_down[i]);
            Kawase(batch, source, _up[i]!, true);
            source = _up[i]!;
        }
        batch.GraphicsDevice.SetRenderTarget(world);
        batch.Begin(SpriteSortMode.Deferred, Emission, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone);
        batch.Draw(source, new Rectangle(0, 0, world.Width, world.Height), Color.White * (0.075f * strength));
        batch.End();
    }

    /// <summary>
    /// 표시 색 구간 시작(2026-12-02): 월드를 마지막 톤매핑과 같은 식으로 표시 색으로 바꾼다. 빛 받은 뒤 그리는 효과(얼음·김·번개·디아2 효과 그림 등)는
    /// HDR 전 표시 색 기준으로 만들어져 선형 월드에 그대로 그리면 옅고 뿌옇게 보이고 블룸도 잃었다 — 이 구간 안에서 예전처럼 그린 뒤 <see cref="FromDisplay"/> 로 되돌린다.
    /// 안개·빛줄기처럼 선형으로 고친 것과 파이어볼(HDR 발광)은 구간 밖에서 그린다.
    /// </summary>
    public void ToDisplay(SpriteBatch batch, RenderTarget2D world, Texture2D? normals, Texture2D? ground, Vector2 viewSize,
        OssuaryVista? vista)
    {
        if (normals is null || ground is null)
        {
            Convert(batch, world, "ToDisplay");
            return;
        }
        _scene.Parameters["FloorNormals"].SetValue(normals);
        _scene.Parameters["GroundTexture"].SetValue(ground);
        _scene.Parameters["ViewSize"].SetValue(viewSize.ToXna());
        _scene.Parameters["Vista"].SetValue(vista?.Texture ?? normals);
        _scene.Parameters["Foundation"].SetValue(vista?.Stone ?? normals);
        _scene.Parameters["RoomEdge"].SetValue(vista?.Edge ?? Microsoft.Xna.Framework.Vector4.Zero);
        if (vista is { } background)
        {
            _scene.Parameters["VistaUV"].SetValue(background.UV);
            _scene.Parameters["VistaTime"].SetValue(background.Time);
        }
        Convert(batch, world, "WetDisplay");
    }

    /// <summary>절벽에서 내려다보는 호수. 먼 숲은 카메라 이동의 일부만 따라간다.</summary>
    public void ToValleyDisplay(SpriteBatch batch, RenderTarget2D world, Texture2D normals, Texture2D ground,
        Vector2 viewSize, Texture2D valley, Vector2 camera, IsoMath iso, float time)
    {
        var center = new Vector2(32f * iso.N, iso.H + 16f * iso.N);
        var offset = camera + viewSize * .5f - center;
        var span = new Vector2(16, 9) * MathF.Max(76, MathF.Max(viewSize.X / 16, viewSize.Y / 9));
        var start = Vector2.Clamp((span - viewSize) * .5f + offset * .13f, Vector2.Zero, span - viewSize);
        var p = _scene.Parameters;
        p["FloorNormals"].SetValue(normals);
        p["GroundTexture"].SetValue(ground);
        p["Vista"].SetValue(valley);
        p["ValleyOrigin"].SetValue((camera - center).ToXna());
        p["VistaUV"].SetValue(new Microsoft.Xna.Framework.Vector4(start.X / span.X, start.Y / span.Y, viewSize.X / span.X, viewSize.Y / span.Y));
        p["VistaTime"].SetValue(time);
        p["ViewSize"].SetValue(viewSize.ToXna());
        Convert(batch, world, "ValleyDisplay");
    }

    /// <summary>별자리 원경을 사용하는 방의 표시 색 구간.</summary>
    public void ToStarDisplay(SpriteBatch batch, RenderTarget2D world, Texture2D normals, Texture2D ground, Vector2 viewSize, StarSea sea, Vector2 camera, IsoMath iso, float time)
    {
        _scene.Parameters["FloorNormals"].SetValue(normals);
        _scene.Parameters["GroundTexture"].SetValue(ground);
        _scene.Parameters["ViewSize"].SetValue(viewSize.ToXna());
        sea.Apply(_scene.Parameters, camera, viewSize, iso, time, viewSize.X / world.Width);
        Convert(batch, world, "StarDisplay");
    }

    /// <summary>표시 색 구간 끝. 겹친 효과의 밝은 부분을 완만하게 눌러 색을 보존한 뒤 선형으로 되돌린다.</summary>
    public void FromDisplay(SpriteBatch batch, RenderTarget2D world) => Convert(batch, world, "FromDisplay");

    private void Convert(SpriteBatch batch, RenderTarget2D world, string technique)
    {
        Ensure(batch.GraphicsDevice, world.Width, world.Height);
        _scene.CurrentTechnique = _scene.Techniques[technique];
        _scene.Parameters["Exposure"]?.SetValue(Exposure);
        Pass(batch, world, _copy!, _scene);
        Pass(batch, _copy!, world, null);
    }

    /// <summary>표시 색으로 바꾼 그림을 돌려준다. <paramref name="world"/> 에는 되쓰지 않으므로 다음 단계가 바로 읽는다.</summary>
    public RenderTarget2D ToneMap(SpriteBatch batch, RenderTarget2D world, bool probe = false)
    {
        Ensure(batch.GraphicsDevice, world.Width, world.Height);
        _scene.CurrentTechnique = _scene.Techniques["Tone"];
        _scene.Parameters["Exposure"]?.SetValue(Exposure);
        Pass(batch, world, _copy!, _scene);
        if (_inspect && !_probed && probe)
        {
            _probed = true;
            var pixels = new HalfVector4[world.Width * world.Height];
            world.GetData(pixels);
            var peak = 0f; var hot = 0; var invalid = 0;
            foreach (var pixel in pixels)
            {
                var v = pixel.ToVector4();
                if (!float.IsFinite(v.X + v.Y + v.Z + v.W)) { invalid++; continue; }
                var value = Math.Max(v.X, Math.Max(v.Y, v.Z));
                peak = Math.Max(peak, value);
                if (value > 1f) hot++;
            }
            _log.Info(FormattableString.Invariant($"HDR_PROBE format={world.Format} max_rgb={peak} above_one={hot} invalid={invalid}"));
        }
        return _copy!;
    }

    private void Kawase(SpriteBatch batch, Texture2D source, RenderTarget2D target, bool up)
    {
        _kawase.Parameters["Texel"]?.SetValue(new XnaVector2(1f / source.Width, 1f / source.Height));
        _kawase.Parameters["DetailGain"]?.SetValue(up ? 0.5f : 0f);
        Pass(batch, source, target, _kawase);
    }

    private static void Pass(SpriteBatch batch, Texture2D source, RenderTarget2D target, Effect? effect)
    {
        batch.GraphicsDevice.SetRenderTarget(target);
        effect?.Parameters["MatrixTransform"]?.SetValue(Matrix.CreateOrthographicOffCenter(0, target.Width, target.Height, 0, 0, -1));
        batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, effect);
        batch.Draw(source, new Rectangle(0, 0, target.Width, target.Height), Color.White);
        batch.End();
    }

    private void Ensure(GraphicsDevice device, int w, int h)
    {
        if (_copy?.Width == w && _copy.Height == h) return;
        DisposeTargets();
        _copy = Target(device, w, h);
        for (var i = 0; i < _down.Length; i++)
        {
            _down[i] = Target(device, w >> (i + 1), h >> (i + 1));
            _up[i] = Target(device, w >> (i + 1), h >> (i + 1));
        }
    }

    private static RenderTarget2D Target(GraphicsDevice device, int w, int h) =>
        new(device, Math.Max(1, w), Math.Max(1, h), false, SurfaceFormat.HalfVector4, DepthFormat.None);
    private void DisposeTargets()
    {
        _copy?.Dispose(); _copy = null;
        for (var i = 0; i < _down.Length; i++) { _down[i]?.Dispose(); _up[i]?.Dispose(); _down[i] = _up[i] = null; }
    }
    public void Dispose() { DisposeTargets(); _scene.Dispose(); _kawase.Dispose(); }
}
