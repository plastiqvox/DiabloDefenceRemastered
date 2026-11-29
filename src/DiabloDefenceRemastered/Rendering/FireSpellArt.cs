using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>파이어볼트의 실제 경로와 파이어볼트·메테오·파이어월의 시전 몸 둘레에 화염 재질을 입힌다. 판정과 이동은 시뮬레이션이 맡는다.</summary>
public sealed class FireSpellArt : IDisposable
{
    public const string BoltFile = "own/effects/fire/firebolt.png";
    public const string CastFile = "own/effects/fire/cast_fire.png";
    private readonly Effect _effect;
    private readonly List<Flame> _flames = new(32);
    private Texture2D? _bolt, _castFlame;

    private readonly record struct Flame(Texture2D Texture, Vector2 Position, Vector2 Size, Vector2 Origin, float Rotation, float Alpha, float Time, float Seed, float Turbulence, bool Casting = false);
    private static readonly BlendState Emissive = new()
    {
        Name = "FireSpellEmission",
        ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One,
        AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One,
    };

    private FireSpellArt(Effect effect) => _effect = effect;

    public static FireSpellArt? TryLoad(GraphicsDevice device, IAppLog log)
    {
        try
        {
            var effect = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "FireSpell.mgfxo")));
            log.Info("FIRESPELL shader=on");
            return new FireSpellArt(effect);
        }
        catch (Exception e)
        {
            log.Info($"FIRESPELL shader=off reason=\"{e.GetType().Name}: {e.Message}\"");
            return null;
        }
    }

    public bool Ready => _bolt is not null && _castFlame is not null;
    public static bool IsTarget(string id) => id == "pj_firebolt";

    public void Begin(Texture2D? bolt, Texture2D? castFlame)
    {
        _bolt = bolt;
        _castFlame = castFlame;
        _flames.Clear();
    }

    /// <summary>한 시뮬레이션 프레임의 위치를 보간하고 진행 방향으로 꼬리를 붙인다. 프레임 선택이나 방향 열 전환은 없다.</summary>
    public bool AddProjectile(Projectile projectile, float interpolation)
    {
        if (!Ready || !IsTarget(projectile.Def.Id) || _flames.Count >= 512) return false;
        var direction = projectile.Vel.LengthSquared() > 1e-6f ? Vector2.Normalize(projectile.Vel) : Vector2.UnitX;
        var scale = projectile.Scale > 0f ? projectile.Scale : 1f;
        var age = Math.Max(0f, projectile.Age + interpolation * World.Dt);
        var fade = Math.Clamp(age / 0.04f, 0f, 1f) * Math.Clamp(projectile.TimeLeft / 0.08f, 0f, 1f);
        var position = Vector2.Lerp(projectile.PrevPos, projectile.Pos, interpolation) - new Vector2(0f, 16f);
        var seed = StableHash.ToUnit(StableHash.Of((uint)projectile.Id.Slot, (uint)projectile.Id.Gen));
        _flames.Add(new Flame(_bolt!, position, new Vector2(100f, 32f) * scale,
            new Vector2(0.84f, 0.5f), MathF.Atan2(direction.Y, direction.X),
            fade * 0.95f, age, seed, 0.65f));
        return true;
    }

    public void AddCast(Vector2 foot, float strength, float time, bool broadFlame)
    {
        if (!Ready || strength <= 0f) return;
        // 발 기준의 고정된 몸 둘레에서 여러 불길을 올린다. 양옆은 선명하게, 얼굴·몸통 앞은 옅게 남긴다.
        // 각 줄기의 크기는 고정하고 원래 시전 곡선으로 알파만 올렸다 내린다. 방향에 따른 확대·축소는 없다.
        ReadOnlySpan<(float X, float Y, float Length, float Width, float Alpha, float Tilt, float Seed)> parts =
        [
            (-14f, -3f, 74f, 18f, 0.48f, -0.08f, 0.11f),
            (14f, -1f, 70f, 18f, 0.46f, 0.08f, 0.39f),
            (-9f, -22f, 44f, 14f, 0.24f, -0.12f, 0.63f),
            (10f, -23f, 46f, 14f, 0.24f, 0.12f, 0.87f),
            (0f, -4f, 54f, 16f, 0.16f, 0f, 0.26f),
            (-1f, -34f, 32f, 11f, 0.10f, 0f, 0.72f),
        ];
        foreach (var part in parts)
            _flames.Add(new Flame(broadFlame ? _castFlame! : _bolt!, foot + new Vector2(part.X, part.Y),
                new Vector2(part.Length, part.Width), new Vector2(0.84f, 0.5f), MathF.PI * 0.5f + part.Tilt,
                strength * part.Alpha, time, part.Seed, 0.8f, Casting: true));
    }

    /// <summary>어두운 저온부를 남기는 일반 합성 위에 가는 고온부만 가산한다.</summary>
    public void Draw(SpriteBatch batch, Matrix world, Int2 size)
    {
        if (_flames.Count == 0) return;
        _effect.Parameters["MatrixTransform"]?.SetValue(world * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1));
        for (var pass = 0; pass < 2; pass++)
        {
            _effect.Parameters["Emission"]?.SetValue(pass == 0 ? 0f : 1f);
            batch.Begin(SpriteSortMode.Immediate, pass == 0 ? BlendState.AlphaBlend : Emissive, SamplerState.LinearClamp, null, null, _effect);
            foreach (var flame in _flames)
            {
                _effect.Parameters["FlowTime"]?.SetValue(flame.Time);
                _effect.Parameters["Seed"]?.SetValue(flame.Seed * 71f);
                _effect.Parameters["Turbulence"]?.SetValue(flame.Turbulence);
                _effect.Parameters["Casting"]?.SetValue(flame.Casting ? 1f : 0f);
                var textureSize = new Vector2(flame.Texture.Width, flame.Texture.Height);
                batch.Draw(flame.Texture, new XnaVector2(flame.Position.X, flame.Position.Y), null, Color.White * flame.Alpha, flame.Rotation,
                    new XnaVector2(flame.Origin.X * textureSize.X, flame.Origin.Y * textureSize.Y),
                    new XnaVector2(flame.Size.X / textureSize.X, flame.Size.Y / textureSize.Y), SpriteEffects.None, 0f);
            }
            batch.End();
        }
    }

    public void Dispose() => _effect.Dispose();
}
