using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>메테오만의 낙하 암석·화염 꼬리·충돌·잔불. 시간과 판정은 기존 시뮬레이션 값을 읽는다.</summary>
public sealed class MeteorArt : IDisposable
{
    public const string Folder = "own/effects/meteor/";
    private readonly Effect _effect;
    private readonly List<Layer> _ground = new(16), _air = new(32);
    private Texture2D? _core, _tail, _impact, _residue, _pixel;
    private readonly record struct Layer(Texture2D Texture, Vector2 Position, Vector2 Size, Vector2 Origin, float Kind, float Age, float Progress, float Alpha, float Seed);
    private static readonly BlendState Emissive = new()
    {
        Name = "MeteorEmission",
        ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One,
        AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One,
    };

    private MeteorArt(Effect effect) => _effect = effect;
    public bool Ready => _core is not null && _tail is not null && _impact is not null && _residue is not null;
    public bool HasGround => _ground.Count > 0;
    public static bool IsTarget(Projectile p) => !p.Removed && p.Def.Id == "pj_meteor";

    public static MeteorArt? TryLoad(GraphicsDevice device, IAppLog log)
    {
        try
        {
            var effect = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "Meteor.mgfxo")));
            log.Info("METEOR shader=on");
            return new MeteorArt(effect);
        }
        catch (Exception e)
        {
            log.Info($"METEOR shader=off reason=\"{e.GetType().Name}: {e.Message}\"");
            return null;
        }
    }

    public void Begin(Texture2D? core, Texture2D? tail, Texture2D? impact, Texture2D? residue, Texture2D pixel)
    {
        (_core, _tail, _impact, _residue, _pixel) = (core, tail, impact, residue, pixel);
        _ground.Clear();
        _air.Clear();
    }

    public void AddProjectile(Projectile p, float interpolation)
    {
        if (!Ready || !IsTarget(p) || p.Def.Fall is not { } fall || p.Duration <= 0f || !float.IsFinite(p.Duration)) return;
        var age = Math.Max(0f, p.Age + interpolation * World.Dt);
        var progress = Math.Clamp(age / p.Duration, 0f, 1f);
        if (progress >= 1f) return;
        var foot = Vector2.Lerp(p.PrevPos, p.Pos, interpolation);
        var radius = p.ExplodeRadius > 0f ? p.ExplodeRadius : 70f;
        var seed = StableHash.ToUnit(StableHash.Of((uint)p.Id.Slot, (uint)p.Id.Gen));
        _ground.Add(new Layer(_pixel!, foot, new Vector2(radius * 2f, radius), new Vector2(0.5f), 4f, age, progress, 0.85f, seed));
        var point = foot - new Vector2(0f, fall.Height * (1f - progress));
        var scale = fall.Scale;
        var fade = Math.Clamp(age / 0.08f, 0f, 1f);
        _air.Add(new Layer(_tail!, point - new Vector2(0f, 48f * scale), new Vector2(136f, 260f) * scale,
            new Vector2(0.5f, 0.85f), 1f, age, progress, fade * 0.85f, seed));
        _air.Add(new Layer(_core!, point, new Vector2(104f) * scale,
            new Vector2(0.5f, 0.91f), 0f, age, progress, fade, seed));
    }

    public bool AddHazard(Hazard hazard, Vector2 pos, float age)
    {
        if (!Ready || hazard.Effect?.Id != "fx_meteor_fire") return false;
        var fade = Math.Clamp(age / 0.10f, 0f, 1f) * Math.Clamp(hazard.TimeLeft / 0.35f, 0f, 1f);
        var width = hazard.Radius * 2.8f;
        _ground.Add(new Layer(_residue!, pos, new Vector2(width, width * 2f / 3f), new Vector2(0.5f, 0.65f),
            3f, age, hazard.Progress, fade, StableHash.ToUnit(hazard.Id.Key)));
        return true;
    }

    public bool AddImpact(ActiveFx fx, float age)
    {
        if (!Ready || fx.Event.Def.Id != "fx_meteor_explode") return false;
        var progress = Math.Clamp(age / Math.Max(0.01f, fx.Life), 0f, 1f);
        var radius = fx.Event.Radius > 0f ? fx.Event.Radius : 90f * fx.Scale;
        var rise = Math.Clamp(age / 0.16f, 0f, 1f);
        var expand = 0.55f + 0.45f * (1f - (1f - rise) * (1f - rise));
        var alpha = Math.Clamp(age / 0.025f, 0f, 1f) * (1f - progress * progress);
        _air.Add(new Layer(_impact!, fx.Event.Pos, new Vector2(radius * 2.8f, radius * 2.8f * 2f / 3f) * expand,
            new Vector2(0.5f, 0.88f), 2f, age, progress, alpha, StableHash.ToUnit((uint)fx.Event.Tick)));
        return true;
    }

    public void DrawGround(SpriteBatch batch, Matrix world, Int2 size) => Draw(batch, world, size, _ground);
    public void DrawAir(SpriteBatch batch, Matrix world, Int2 size) => Draw(batch, world, size, _air);

    private void Draw(SpriteBatch batch, Matrix world, Int2 size, List<Layer> layers)
    {
        if (layers.Count == 0) return;
        _effect.Parameters["MatrixTransform"]?.SetValue(world * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1));
        for (var pass = 0; pass < 2; pass++)
        {
            _effect.Parameters["Emission"]?.SetValue(pass == 0 ? 0f : 1f);
            batch.Begin(SpriteSortMode.Immediate, pass == 0 ? BlendState.AlphaBlend : Emissive, SamplerState.LinearClamp, null, null, _effect);
            foreach (var layer in layers)
            {
                _effect.Parameters["Kind"]?.SetValue(layer.Kind);
                _effect.Parameters["Age"]?.SetValue(layer.Age);
                _effect.Parameters["Progress"]?.SetValue(layer.Progress);
                _effect.Parameters["Seed"]?.SetValue(layer.Seed * 67f);
                var texSize = new Vector2(layer.Texture.Width, layer.Texture.Height);
                batch.Draw(layer.Texture, new XnaVector2(layer.Position.X, layer.Position.Y), null, Color.White * layer.Alpha, 0f,
                    new XnaVector2(layer.Origin.X * texSize.X, layer.Origin.Y * texSize.Y),
                    new XnaVector2(layer.Size.X / texSize.X, layer.Size.Y / texSize.Y), SpriteEffects.None, 0f);
            }
            batch.End();
        }
    }

    public void Dispose() => _effect.Dispose();
}
