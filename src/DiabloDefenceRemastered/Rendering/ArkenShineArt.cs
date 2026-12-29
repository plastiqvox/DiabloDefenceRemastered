using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Contracts;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>아르켄의 문빛: 가슴에서 바닥까지 드리운 빛의 막. 각과 밝기는 규칙(<see cref="ArkenBody.Beam"/>)에서 그대로 읽어 보이는 자리와 맞는 자리가 같다.</summary>
internal sealed class ArkenShineArt(GraphicsDevice device) : IDisposable
{
    private const float Chest = 112f, Top = 176f, Far = 760f;

    private static readonly BlendState Add = new()
    {
        Name = "ArkenShineAdd",
        ColorBlendFunction = BlendFunction.Add, ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One,
        AlphaBlendFunction = BlendFunction.Add, AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One,
    };

    private readonly Effect _fx = new(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "ArkenShine.mgfxo")));
    private readonly float[] _reach = new float[4];
    private Vector2 _king, _aim, _dir;
    private float _turn, _much, _live, _warm;
    private int _sweep;
    private bool _first;

    /// <summary>지금 비추는 것을 적는다. 문빛이 아닌 동안에는 <see cref="Rest"/> 를 부른다.</summary>
    public void Aim(World world, Enemy king, Vector2 foot, float t)
    {
        (_turn, _much, _sweep) = ArkenBody.Beam(t);
        (_king, _dir, _first) = (foot, king.Action.Dir, t < ArkenBody.ShineBack);
        // 바닥에 남은 빛은 막이 멎은 뒤에도 잠시 식어 간다
        _live = _sweep >= 0 ? 1f : t > ArkenBody.ShineEnd ? _much : t > ArkenBody.ShineTo ? 1f - GateKnightBody.Ease(ArkenBody.ShineTo, ArkenBody.ShineTo + .16f, t) : 0f;
        _warm = _sweep >= 0 ? 1f : t > ArkenBody.ShineTo ? 1f - GateKnightBody.Ease(ArkenBody.ShineTo, ArkenBody.ShineTo + .42f, t) : 0f;
        var to = ArkenBody.Bearing(_turn, 100f, _dir);
        _aim = Vector2.Normalize(new(to.X, to.Y * FacingMath.IsoYScale));
        if (_much <= 0f) return;
        // 기둥과 벽에 막히는 거리. 땅에서의 각은 화면에서 뒤집히므로 셰이더가 재는 옆쪽의 순서로 적는다
        for (var i = 0; i < 4; i++)
        {
            float aside = (i / 1.5f - 1f) * ArkenBody.ShineWide;
            var (s, c) = MathF.SinCos(aside);
            var way = new Vector2(_aim.X * c - _aim.Y * s, _aim.X * s + _aim.Y * c);
            float low = 20f, high = Far;
            if (Open(high)) low = high;
            else
                for (var k = 0; k < 8; k++)
                    if (Open((low + high) * .5f)) low = (low + high) * .5f;
                    else high = (low + high) * .5f;
            _reach[i] = low;

            bool Open(float far) => world.Nav.ProjectileLineClear(king.Pos, king.Pos + new Vector2(way.X, way.Y / FacingMath.IsoYScale) * far);
        }
    }

    public void Rest() => _much = 0f;

    /// <summary>막이 닿은 바닥과 가슴에서 번지는 빛.</summary>
    public void Lights(List<PointLight> lights)
    {
        if (_much <= .02f) return;
        lights.Add(new PointLight(_king + new Vector2(0f, 6f), 190f, new Rgb(255, 190, 104), .52f * _much, Chest));
        for (var i = 0; i < 3; i++)
        {
            float far = 175f + 135f * i;
            if (far > _reach[1] - 14f) break;
            lights.Add(new PointLight(_king + new Vector2(_aim.X, _aim.Y / FacingMath.IsoYScale) * far, 108f, new Rgb(255, 176, 92), (.36f + .5f * _live) * _much, 34f));
        }
    }

    public void Draw(SpriteBatch batch, Matrix toTarget, Int2 size, Vector2 camera, Vector2 view, RenderTarget2D ground, Texture2D pixel, float time)
    {
        if (_much <= .01f) return;
        var p = _fx.Parameters;
        p["MatrixTransform"].SetValue(toTarget * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1));
        p["Camera"].SetValue(new XnaVector2(camera.X, camera.Y));
        p["ViewSize"].SetValue(new XnaVector2(view.X, view.Y));
        p["GroundTexture"].SetValue(ground);
        p["King"].SetValue(new XnaVector2(_king.X, _king.Y));
        p["Aim"].SetValue(new XnaVector2(_aim.X, _aim.Y));
        p["Reach"].SetValue(new XnaVector4(_reach[0], _reach[1], _reach[2], _reach[3]));
        p["Beam"].SetValue(new XnaVector4(_much, _live, ArkenBody.ShineWide, ArkenBody.ShineNear));
        // 훑는 쪽: 규칙의 각이 커지는 쪽이 화면의 땅에서 어느 쪽인가
        var next = ArkenBody.Bearing(_turn + (_first ? -.05f : .05f), 100f, _dir);
        float way = _aim.X * next.Y * FacingMath.IsoYScale - _aim.Y * next.X;
        p["Sweep"].SetValue(new XnaVector2(way < 0f ? -1f : 1f, _first ? .52f : .80f));
        p["Warm"].SetValue(_warm);
        p["Chest"].SetValue(Chest);
        p["Top"].SetValue(Top);
        p["Time"].SetValue(time);
        p["Turn"].SetValue(_turn);
        batch.Begin(SpriteSortMode.Immediate, Add, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone, _fx);
        BatchX.Blit(batch, pixel, new RectF(camera.X, camera.Y, camera.X + view.X, camera.Y + view.Y), new Microsoft.Xna.Framework.Rectangle(0, 0, 1, 1), Color.White);
        batch.End();
    }

    public void Dispose() => _fx.Dispose();
}
