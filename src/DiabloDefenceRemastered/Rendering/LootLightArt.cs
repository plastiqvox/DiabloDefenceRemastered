using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 바닥에 떨어진 전리품이 내는 빛(2026-12-23): 마법서·엘릭서가 떨어진 자리에서 솟는 빛기둥과, 물약·엘릭서의 약액이 스스로 내는 빛.
/// 물건 그림은 다른 획득물과 같은 길로 그리고 여기서는 빛만 더한다.
/// 방의 빛을 곱한 뒤 그려 스스로 빛나고, 바닥 y 버퍼로 앞에 선 유닛과 벽에 가린다.
/// </summary>
internal sealed class LootLightArt : IDisposable
{
    /// <summary>기둥 높이와 그리는 폭(월드 px). 주인공 키(63px)의 두 배 남짓.</summary>
    public const float Height = 148f, Width = 148f, Below = 40f;

    private readonly record struct Beam(Vector2 Foot, Rgb Color, float Alpha, float Age, float Seed);

    private readonly record struct Liquid(Texture2D Texture, Microsoft.Xna.Framework.Rectangle Source, RectF Dest, Vector2 Foot, float Strength, float Alpha, float Seed);

    private readonly List<Beam> _beams = [];
    private readonly List<Liquid> _liquids = [];
    private Effect? _shader;

    public void Load(GraphicsDevice device, IAppLog log, Texture3D? noise)
    {
        if (noise is null) return;
        try
        {
            _shader = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "LootLight.mgfxo")));
            _shader.Parameters["NoiseVolume"].SetValue(noise);
            // 처음 떨어지는 순간 드라이버가 셰이더를 번역하느라 멈칫하지 않게 미리 한 번 그린다.
            device.BlendState = BlendState.AlphaBlend;
            device.DepthStencilState = DepthStencilState.None;
            device.RasterizerState = RasterizerState.CullNone;
            foreach (var technique in _shader.Techniques)
            {
                technique.Passes[0].Apply();
                device.DrawUserPrimitives(PrimitiveType.TriangleList, new VertexPositionColorTexture[3], 0, 1);
            }
            log.Info("LOOTLIGHT shader=on");
        }
        catch (Exception e)
        {
            Dispose();
            log.Info($"LOOTLIGHT shader=off reason=\"{e.Message}\"");
        }
    }

    public void Begin()
    {
        _beams.Clear();
        _liquids.Clear();
    }

    /// <summary>약액의 빛. <paramref name="source"/>·<paramref name="dest"/> 는 물건 그림과 같은 프레임의 빛 그림(<c>PickupGlowDef.Light</c>).</summary>
    public void AddLiquid(Texture2D texture, RectI source, RectF dest, Vector2 foot, float strength, float alpha, uint key) =>
        _liquids.Add(new Liquid(texture, new Microsoft.Xna.Framework.Rectangle(source.X0, source.Y0, source.Width, source.Height), dest, foot, strength, alpha, StableHash.ToUnit(StableHash.Of(key, 67u))));

    /// <param name="age">바닥에 닿은 뒤 지난 시간(초).</param>
    public void AddBeam(Vector2 foot, Rgb color, float alpha, float age, uint key) =>
        _beams.Add(new Beam(foot, color, alpha, age, StableHash.ToUnit(StableHash.Of(key, 61u))));

    public void Draw(SpriteBatch batch, Primitives prim, Matrix world, Int2 size, Texture2D? ground, Vector2 camera, Vector2 view, float time)
    {
        if (_beams.Count == 0 && _liquids.Count == 0) return;
        if (_shader is null)
        {
            // 셰이더를 못 쓰는 환경에서는 둥근 빛을 세로로 늘여 자리만 알린다.
            batch.Begin(SpriteSortMode.Deferred, BlendState.Additive, SamplerState.LinearClamp, transformMatrix: world);
            foreach (var b in _beams)
                batch.Draw(prim.Light, (b.Foot - new Vector2(0f, 46f)).ToXna(), null, b.Color.ToXna(0.7f * b.Alpha * Math.Clamp(b.Age * 5f, 0f, 1f)), 0f,
                    new XnaVector2(Primitives.LightSize * 0.5f), new XnaVector2(18f, 120f) / Primitives.LightSize, SpriteEffects.None, 0f);
            foreach (var l in _liquids) BatchX.Blit(batch, l.Texture, l.Dest, l.Source, Rgb.White.ToXna(Math.Clamp(l.Strength, 0f, 1f) * l.Alpha));
            batch.End();
            return;
        }
        var p = _shader.Parameters;
        p["MatrixTransform"].SetValue(world * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1));
        p["Camera"].SetValue(camera.ToXna());
        p["ViewSize"].SetValue(view.ToXna());
        p["Time"].SetValue(time);
        p["Height"].SetValue(Height);
        p["Occlude"].SetValue(ground is null ? 0f : 1f);
        if (ground is not null) p["GroundTexture"].SetValue(ground);
        _shader.CurrentTechnique = _shader.Techniques["Liquid"];
        foreach (var l in _liquids)
        {
            p["Foot"].SetValue(l.Foot.ToXna());
            p["Seed"].SetValue(l.Seed);
            p["Strength"].SetValue(l.Strength);
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, RasterizerState.CullNone, _shader);
            BatchX.Blit(batch, l.Texture, l.Dest, l.Source, new Color((byte)255, (byte)255, (byte)255, (byte)(255f * Math.Clamp(l.Alpha, 0f, 1f))));
            batch.End();
        }
        _shader.CurrentTechnique = _shader.Techniques["Beam"];
        foreach (var b in _beams)
        {
            p["Foot"].SetValue(b.Foot.ToXna());
            p["Age"].SetValue(b.Age);
            p["Seed"].SetValue(b.Seed);
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, RasterizerState.CullNone, _shader);
            batch.Draw(prim.Pixel, b.Foot.ToXna(), null, new Color(b.Color.R, b.Color.G, b.Color.B, (byte)(255f * Math.Clamp(b.Alpha, 0f, 1f))), 0f,
                new XnaVector2(0.5f, Height / (Height + Below)), new XnaVector2(Width, Height + Below), SpriteEffects.None, 0f);
            batch.End();
        }
    }

    public void Dispose()
    {
        _shader?.Dispose();
        _shader = null;
    }
}
