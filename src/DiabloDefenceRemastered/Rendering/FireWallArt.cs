using DiabloDefenceRemastered.Core.Art;
using System.Text.Json;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>파이어월 장판의 위치·반경·남은 시간을 읽어 이어지는 불길을 그린다. 전투 상태는 바꾸지 않는다.</summary>
public sealed class FireWallArt : IDisposable
{
    public const string TextureFile = "own/effects/fire_wall/flame_loop.png";
    public const string AnimationFile = "own/effects/fire_wall/flame_loop.json";
    private readonly Effect _effect;
    private readonly int _columns, _rows;
    private readonly float _frameTime;
    private readonly Vector2[] _origins;
    private readonly List<Flame> _flames = new(32);
    private Texture2D? _texture;
    private readonly record struct Flame(Vector2 Foot, Vector2 Size, float Age, float Reveal, float Alpha, float Seed);
    private static readonly BlendState Emissive = new()
    {
        Name = "FireWallEmission",
        ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One,
        AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One,
    };

    private FireWallArt(Effect effect, int columns, int rows, float frameTime, Vector2[] origins) =>
        (_effect, _columns, _rows, _frameTime, _origins) = (effect, columns, rows, frameTime, origins);
    public bool Ready => _texture is not null;
    public bool HasFlames => _flames.Count > 0;
    public static float Fade(Hazard hazard, float age) =>
        Math.Clamp(age / 0.08f, 0f, 1f) * Math.Clamp(hazard.TimeLeft / 0.45f, 0f, 1f);

    public static FireWallArt? TryLoad(GraphicsDevice device, IAppLog log)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Assets", AnimationFile.Replace('/', Path.DirectorySeparatorChar))));
            var animation = document.RootElement;
            var columns = animation.GetProperty("columns").GetInt32();
            var rows = animation.GetProperty("rows").GetInt32();
            var frameTime = animation.GetProperty("frame_time").GetSingle();
            var origins = animation.GetProperty("origins").EnumerateArray()
                .Select(a => new Vector2(a[0].GetSingle(), a[1].GetSingle())).ToArray();
            if (columns <= 0 || rows <= 0 || columns > 16 || rows > 16 || !float.IsFinite(frameTime) || frameTime <= 0f
                || origins.Length != columns * rows || origins.Any(o => !float.IsFinite(o.X) || !float.IsFinite(o.Y) || o.X < 0f || o.X > 1f || o.Y < 0f || o.Y > 1f))
                throw new InvalidDataException("파이어월 연속 프레임 규격이 잘못되었습니다");
            var effect = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "FireWall.mgfxo")));
            log.Info($"FIREWALL shader=on frames={origins.Length}");
            return new FireWallArt(effect, columns, rows, frameTime, origins);
        }
        catch (Exception e)
        {
            log.Info($"FIREWALL shader=off reason=\"{e.GetType().Name}: {e.Message}\"");
            return null;
        }
    }

    public void Begin(Texture2D? texture)
    {
        _texture = texture;
        _flames.Clear();
    }

    public bool Add(Hazard hazard, Vector2 pos, float age)
    {
        if (!Ready || hazard.Removed || hazard.Effect is not { Id: "fx_fire_wall" } def) return false;
        var intro = Math.Max(0.05f, EffectPlayback.IntroLength(def));
        var reveal = Math.Clamp(age / intro, 0f, 1f);
        var fade = Fade(hazard, age);
        var seed = StableHash.ToUnit(StableHash.Of(hazard.Id.Key, (uint)hazard.SpawnTick));
        // 줄기 높이는 생성할 때의 고정된 차이만 준다. 전체 벽을 주기적으로 확대·축소하지 않는다.
        _flames.Add(new Flame(pos, new Vector2(hazard.Radius * 2.8f, hazard.Radius * 3.5f * (0.92f + 0.16f * seed)), age, reveal, fade * 0.84f, seed));
        return true;
    }

    public void Draw(SpriteBatch batch, Matrix world, Int2 size, DepthStencilState? depth)
    {
        if (_texture is not { } texture || _flames.Count == 0) return;
        _flames.Sort(static (a,b) => a.Foot.Y.CompareTo(b.Foot.Y));
        _effect.Parameters["MatrixTransform"]?.SetValue(world * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1));
        for (var pass = 0; pass < 2; pass++)
        {
            _effect.Parameters["Emission"]?.SetValue(pass == 0 ? 0f : 1f);
            batch.Begin(SpriteSortMode.Immediate, pass == 0 ? BlendState.AlphaBlend : Emissive, SamplerState.LinearClamp, depth, null, _effect);
            foreach (var flame in _flames)
            {
                var time = Math.Max(0f, flame.Age) / _frameTime + flame.Seed * _origins.Length;
                var whole = MathF.Floor(time);
                var frame = (int)whole % _origins.Length;
                var next = (frame + 1) % _origins.Length;
                _effect.Parameters["FrameRect"]?.SetValue(FrameRect(texture, frame));
                _effect.Parameters["NextFrameRect"]?.SetValue(FrameRect(texture, next));
                _effect.Parameters["FrameOffset"]?.SetValue(new XnaVector2(_origins[frame].X - 0.5f, _origins[frame].Y - 0.90f));
                _effect.Parameters["NextFrameOffset"]?.SetValue(new XnaVector2(_origins[next].X - 0.5f, _origins[next].Y - 0.90f));
                _effect.Parameters["FrameBlend"]?.SetValue(time - whole);
                _effect.Parameters["Reveal"]?.SetValue(flame.Reveal);
                batch.Draw(texture, new XnaVector2(flame.Foot.X, flame.Foot.Y), null, Color.White * flame.Alpha, 0f,
                    new XnaVector2(texture.Width * 0.5f, texture.Height * 0.90f),
                    new XnaVector2(flame.Size.X / texture.Width, flame.Size.Y / texture.Height), SpriteEffects.None,
                    depth is null ? 0f : Math.Clamp(flame.Foot.Y / 4096f, 1e-5f, 1f));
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
