using System.Text.Json;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>화염 줄기의 각 발에 점화·성장·분열·소멸의 실제 연속 그림을 재생한다. 발사와 판정은 시뮬레이션을 따른다.</summary>
public sealed class InfernoArt : IDisposable
{
    public const string TextureFile = "own/effects/inferno/flame_life.png";
    public const string AnimationFile = "own/effects/inferno/flame_life.json";
    private readonly Effect _effect;
    private readonly int _columns, _rows;
    private readonly float _frameTime;
    private readonly List<Flame> _flames = new(128);
    private readonly Dictionary<EntityId, Vector2> _muzzles = new();
    private readonly List<EntityId> _expired = new(128);
    private World? _world;
    private SpriteSetDef? _heroSet;
    private Texture2D? _texture;
    private readonly record struct Flame(Vector2 Position, Vector2 Size, float Rotation, float Frame, float Alpha);
    private static readonly BlendState Emissive = new()
    {
        Name = "InfernoEmission",
        ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One,
        AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One,
    };

    private InfernoArt(Effect effect, int columns, int rows, float frameTime) =>
        (_effect, _columns, _rows, _frameTime) = (effect, columns, rows, frameTime);
    public bool Ready => _texture is not null;
    public static bool IsTarget(Projectile p) => p.Def.Id == "pj_inferno_flame";

    public static InfernoArt? TryLoad(GraphicsDevice device, IAppLog log)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Assets", AnimationFile.Replace('/', Path.DirectorySeparatorChar))));
            var animation = document.RootElement;
            var columns = animation.GetProperty("columns").GetInt32();
            var rows = animation.GetProperty("rows").GetInt32();
            var frameTime = animation.GetProperty("frame_time").GetSingle();
            if (columns <= 0 || rows <= 0 || columns > 16 || rows > 16 || columns * rows < 2 || !float.IsFinite(frameTime) || frameTime <= 0f)
                throw new InvalidDataException("인페르노 연속 프레임 규격이 잘못되었습니다");
            var effect = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "Inferno.mgfxo")));
            log.Info($"INFERNO shader=on frames={columns * rows}");
            return new InfernoArt(effect, columns, rows, frameTime);
        }
        catch (Exception e)
        {
            log.Info($"INFERNO shader=off reason=\"{e.GetType().Name}: {e.Message}\"");
            return null;
        }
    }

    public void Begin(Texture2D? texture, World world, SpriteSetDef? heroSet)
    {
        _texture = texture;
        _flames.Clear();
        if (!ReferenceEquals(_world, world)) _muzzles.Clear();
        _world = world;
        _heroSet = heroSet;
        _expired.Clear();
        foreach (var id in _muzzles.Keys)
            if (world.Projectiles.Get(id) is not { Removed: false }) _expired.Add(id);
        foreach (var id in _expired) _muzzles.Remove(id);
    }

    public bool AddProjectile(Projectile p, float interpolation)
    {
        if (!Ready || p.Removed || !IsTarget(p)) return false;
        var age = Math.Max(0f, p.Age + interpolation * World.Dt);
        var speed = p.Vel.Length();
        var duration = p.Def.Range is > 0f && speed > 0f ? p.Def.Range.Value / speed
            : p.Duration > 0f && float.IsFinite(p.Duration) ? p.Duration : (_columns * _rows - 1) * _frameTime;
        var progress = Math.Clamp(age / duration, 0f, 1f);
        var direction = p.Vel.LengthSquared() > 1e-6f ? Vector2.Normalize(p.Vel) : Vector2.UnitX;
        var scale = p.Def.Scale * (p.Scale > 0f ? p.Scale : 1f);
        if (!_muzzles.TryGetValue(p.Id, out var muzzle))
        {
            // 첫 푸른 그림의 뒤쪽 끝이 손에 닿게 한다. 칸 가운데를 손에 놓으면 투명 여백·반쪽 길이만큼 몸 안에서 시작한다.
            muzzle = HandOffset(_world!.Hero, _heroSet) + direction * (18f * scale)
                - new Vector2(-direction.Y, direction.X) * (4f * scale);
            _muzzles.Add(p.Id, muzzle);
        }
        // 크기 변화는 원화의 한 번의 연소 과정만 따른다. 사인 확대·축소나 UV 왜곡으로 움직임을 대신하지 않는다.
        _flames.Add(new Flame(Vector2.Lerp(p.PrevPos, p.Pos, interpolation) + muzzle,
            new Vector2(96f, 72f) * scale, MathF.Atan2(direction.Y, direction.X), progress * (_columns * _rows - 1),
            Math.Clamp(age / 0.025f, 0f, 1f) * Math.Clamp(p.TimeLeft / 0.05f, 0f, 1f) * 0.85f));
        return true;
    }

    /// <summary>발 기준의 손 위치. 발사 순간의 값을 탄마다 보존해 이동·회전이 이미 날아간 불길을 끌어당기지 않게 한다.</summary>
    private static Vector2 HandOffset(Hero hero, SpriteSetDef? set)
    {
        // 지팡이 끝 좌표가 있는 그림이면 그 자리(2026-12-03 지팡이 주인공 — 아래 손 자리 표 대신)
        if (StaffLaunch.TipOffset is { } tip) return tip;
        // 직접 제작 주인공의 8방향 공통 발 (80,136)에서 잰 논리 좌표. 남·남서·서·북서·북·북동·동·남동 순서다.
        ReadOnlySpan<Vector2> resting =
        [new(-9f,-29f), new(-12f,-30f), new(-8f,-31f), new(-11f,-32f),
         new(9f,-30f), new(11f,-32f), new(8f,-31f), new(12f,-30f)];
        ReadOnlySpan<Vector2> raised =
        [new(-10f,-50f), new(-17f,-53f), new(-18f,-49f), new(-16f,-64f),
         new(13f,-61f), new(16f,-64f), new(18f,-49f), new(17f,-53f)];
        var direction = FacingMath.ToColumn(hero.Facing, 8);
        var hand = resting[direction];
        if (hero.Anim.Clip != ClipKind.CastFire || set?.Clips.Get(ClipKind.CastFire) is not { } cast) return hand;
        var frames = cast.Sprite.Def.Frames;
        var frame = hero.Anim.Frame(cast.FrameTime ?? set.FrameTime, frames);
        var peak = (frames - 1) * 0.5f;
        var lift = frame <= peak ? frame / Math.Max(1f, peak) : (frames - 1 - frame) / Math.Max(1f, frames - 1 - peak);
        return Vector2.Lerp(hand, raised[direction], Math.Clamp(lift, 0f, 1f));
    }

    /// <summary>손 가까이의 푸른 가스불에서 먼 쪽의 따뜻한 불꽃으로 빛도 함께 바뀐다.</summary>
    public static Rgb LightColor(Rgb warm, float age)
    {
        var t = Math.Clamp((age - 0.10f) / 0.13f, 0f, 1f);
        return new Rgb((byte)(70 + (warm.R - 70) * t), (byte)(150 + (warm.G - 150) * t), (byte)(255 + (warm.B - 255) * t));
    }

    public void Draw(SpriteBatch batch, Matrix world, Int2 size)
    {
        if (_texture is not { } texture || _flames.Count == 0) return;
        _effect.Parameters["MatrixTransform"]?.SetValue(world * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1));
        for (var pass = 0; pass < 2; pass++)
        {
            _effect.Parameters["Emission"]?.SetValue(pass == 0 ? 0f : 1f);
            batch.Begin(SpriteSortMode.Immediate, pass == 0 ? BlendState.AlphaBlend : Emissive, SamplerState.LinearClamp, null, null, _effect);
            foreach (var flame in _flames)
            {
                var frame = (int)flame.Frame;
                _effect.Parameters["FrameRect"]?.SetValue(FrameRect(texture, frame));
                _effect.Parameters["NextFrameRect"]?.SetValue(FrameRect(texture, Math.Min(frame + 1, _columns * _rows - 1)));
                _effect.Parameters["FrameBlend"]?.SetValue(flame.Frame - frame);
                batch.Draw(texture, new XnaVector2(flame.Position.X, flame.Position.Y), null, Color.White * flame.Alpha, flame.Rotation,
                    new XnaVector2(texture.Width * 0.5f, texture.Height * 0.5f),
                    new XnaVector2(flame.Size.X / texture.Width, flame.Size.Y / texture.Height), SpriteEffects.None, 0f);
            }
            batch.End();
        }
    }

    private Microsoft.Xna.Framework.Vector4 FrameRect(Texture2D texture, int frame) => new(
        (frame % _columns) / (float)_columns + 0.5f / texture.Width,
        (frame / _columns) / (float)_rows + 0.5f / texture.Height,
        1f / _columns - 1f / texture.Width,
        1f / _rows - 1f / texture.Height);

    public void Dispose() => _effect.Dispose();
}
