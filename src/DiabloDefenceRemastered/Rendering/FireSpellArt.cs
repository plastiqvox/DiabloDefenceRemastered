using System.Text.Json;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>파이어볼트의 실제 경로에 화염 재질을 입힌다. 시전 발밑의 연소는 FireCastArt가 맡는다.</summary>
public sealed class FireSpellArt : IDisposable
{
    public const string BoltFile = "own/effects/fire/firebolt.png";
    public const string LoopFile = "own/effects/fire/firebolt_loop.png";
    private const string AnimationFile = "own/effects/fire/firebolt_loop.json";
    private readonly Effect _effect;
    private readonly int _columns, _rows, _frames;
    private readonly float _frameTime;
    private readonly List<Flame> _flames = new(32);
    private Texture2D? _bolt, _loop;

    private readonly record struct Flame(Texture2D Texture, Vector2 Position, Vector2 Size, Vector2 Origin, float Rotation, float Alpha, float Frame);
    private static readonly BlendState Emissive = new()
    {
        Name = "FireSpellEmission",
        ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One,
        AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One,
    };

    private FireSpellArt(Effect effect, int columns, int rows, int frames, float frameTime) =>
        (_effect, _columns, _rows, _frames, _frameTime) = (effect, columns, rows, frames, frameTime);

    public static FireSpellArt? TryLoad(GraphicsDevice device, IAppLog log)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Assets", AnimationFile)));
            var animation = document.RootElement;
            var columns = animation.GetProperty("columns").GetInt32();
            var rows = animation.GetProperty("rows").GetInt32();
            var frames = animation.GetProperty("frames").GetInt32();
            var frameTime = animation.GetProperty("frame_time").GetSingle();
            if (columns is <= 0 or > 16 || rows is <= 0 or > 16 || frames < 2 || frames > columns * rows || !float.IsFinite(frameTime) || frameTime <= 0f)
                throw new InvalidDataException("파이어볼트 연속 프레임 규격이 잘못되었습니다");
            var effect = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "FireSpell.mgfxo")));
            log.Info($"FIRESPELL shader=on frames={frames}");
            return new FireSpellArt(effect, columns, rows, frames, frameTime);
        }
        catch (Exception e)
        {
            log.Info($"FIRESPELL shader=off reason=\"{e.GetType().Name}: {e.Message}\"");
            return null;
        }
    }

    public bool Ready => _bolt is not null;
    public static bool IsTarget(string id) => id == "pj_firebolt";

    public void Begin(Texture2D? bolt, Texture2D? loop)
    {
        _bolt = bolt;
        _loop = loop;
        _flames.Clear();
    }

    /// <summary>실제 위치를 보간하고 진행 방향으로 꼬리의 연속 그림을 재생한다. 머리 원점과 크기는 고정한다.</summary>
    public bool AddProjectile(Projectile projectile, float interpolation)
    {
        if (!Ready || !IsTarget(projectile.Def.Id) || _flames.Count >= 512) return false;
        var direction = projectile.Vel.LengthSquared() > 1e-6f ? Vector2.Normalize(projectile.Vel) : Vector2.UnitX;
        var scale = projectile.Scale > 0f ? projectile.Scale : 1f;
        var age = Math.Max(0f, projectile.Age + interpolation * World.Dt);
        var fade = Math.Clamp(age / 0.04f, 0f, 1f) * Math.Clamp(projectile.TimeLeft / 0.08f, 0f, 1f);
        var position = StaffLaunch.Pos(projectile, interpolation) - new Vector2(0f, 16f + StaffLaunch.Rise(projectile, 16f));   // 주인공 탄은 손 높이에서 곧게(2026-12-03 — StaffLaunch)
        var seed = StableHash.ToUnit(StableHash.Of((uint)projectile.Id.Slot, (uint)projectile.Id.Gen));
        _flames.Add(new Flame(_bolt!, position, new Vector2(100f, 32f) * scale,
            new Vector2(0.84f, 0.5f), MathF.Atan2(direction.Y, direction.X),
            fade * 0.95f, (age / _frameTime + seed * _frames) % _frames));
        return true;
    }

    /// <summary>어두운 저온부를 남기는 일반 합성 위에 가는 고온부만 가산한다.</summary>
    public void Draw(SpriteBatch batch, Matrix world, Int2 size)
    {
        if (_flames.Count == 0) return;
        _effect.Parameters["MatrixTransform"]?.SetValue(world * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1));
        _effect.Parameters["AnimationTexture"]?.SetValue(_loop ?? _bolt!);
        _effect.Parameters["Animated"]?.SetValue(_loop is null ? 0f : 1f);
        for (var pass = 0; pass < 2; pass++)
        {
            _effect.Parameters["Emission"]?.SetValue(pass == 0 ? 0f : 1f);
            batch.Begin(SpriteSortMode.Immediate, pass == 0 ? BlendState.AlphaBlend : Emissive, SamplerState.LinearClamp, null, null, _effect);
            foreach (var flame in _flames)
            {
                if (_loop is { } loop)
                {
                    var frame = (int)flame.Frame;
                    _effect.Parameters["FrameRect"]?.SetValue(FrameRect(loop, frame));
                    _effect.Parameters["NextFrameRect"]?.SetValue(FrameRect(loop, (frame + 1) % _frames));
                    _effect.Parameters["FrameBlend"]?.SetValue(flame.Frame - frame);
                }
                var textureSize = new Vector2(flame.Texture.Width, flame.Texture.Height);
                batch.Draw(flame.Texture, new XnaVector2(flame.Position.X, flame.Position.Y), null, Color.White * flame.Alpha, flame.Rotation,
                    new XnaVector2(flame.Origin.X * textureSize.X, flame.Origin.Y * textureSize.Y),
                    new XnaVector2(flame.Size.X / textureSize.X, flame.Size.Y / textureSize.Y), SpriteEffects.None, 0f);
            }
            batch.End();
        }
    }

    private Microsoft.Xna.Framework.Vector4 FrameRect(Texture2D texture, int frame) => new(
        frame % _columns / (float)_columns + 0.5f / texture.Width,
        frame / _columns / (float)_rows + 0.5f / texture.Height,
        1f / _columns - 1f / texture.Width,
        1f / _rows - 1f / texture.Height);

    public void Dispose() => _effect.Dispose();
}
