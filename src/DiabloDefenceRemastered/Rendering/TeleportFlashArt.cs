using System.Text.Json;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using Rectangle = Microsoft.Xna.Framework.Rectangle;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>같은 발 기준점에 등록한 16프레임 순간이동 원화. 실제 이벤트 위치·데이터 수명으로 한 번 재생한다.</summary>
public sealed class TeleportFlashArt : IDisposable
{
    public const string TextureFile = "own/effects/teleport/flash.png";
    public const string AnimationFile = "own/effects/teleport/flash.json";
    private readonly Effect? _effect;
    private readonly Vector2 _origin, _size;
    private readonly Vector2[] _origins;
    private static readonly BlendState Emission = new()
    {
        ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One,
        AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One,
    };

    private TeleportFlashArt(Effect? effect, Vector2 origin, Vector2 size, Vector2[] origins) =>
        (_effect, _origin, _size, _origins) = (effect, origin, size, origins);

    public static TeleportFlashArt? TryLoad(GraphicsDevice device, IAppLog log)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Assets", AnimationFile.Replace('/', Path.DirectorySeparatorChar))));
            var a = doc.RootElement;
            var origin = new Vector2(a.GetProperty("origin")[0].GetSingle(), a.GetProperty("origin")[1].GetSingle());
            var size = new Vector2(a.GetProperty("size")[0].GetSingle(), a.GetProperty("size")[1].GetSingle());
            var origins = a.GetProperty("origins").EnumerateArray().Select(o => new Vector2(o[0].GetSingle(), o[1].GetSingle())).ToArray();
            if (a.GetProperty("columns").GetInt32() != 4 || a.GetProperty("rows").GetInt32() != 4 || a.GetProperty("frames").GetInt32() != 16
                || origins.Length != 16 || !float.IsFinite(size.X + size.Y + origin.X + origin.Y) || size.X <= 0f || size.Y <= 0f
                || origin.X is < 0 or > 1 || origin.Y is < 0 or > 1
                || origins.Any(o => !float.IsFinite(o.X + o.Y) || o.X is < 0 or > 1 || o.Y is < 0 or > 1))
                throw new InvalidDataException("순간이동 16프레임 규격이 잘못되었습니다");
            Effect? effect = null;
            try { effect = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "FireWall.mgfxo"))); }
            catch (Exception e) { log.Info($"TELEPORTFLASH shader=off fallback=native_frames reason=\"{e.Message}\""); }
            log.Info($"TELEPORTFLASH frames=16 shader={(effect is null ? "off" : "on")} registration=fixed_foot");
            return new TeleportFlashArt(effect, origin, size, origins);
        }
        catch (Exception e) { log.Info($"TELEPORTFLASH disabled reason=\"{e.Message}\""); return null; }
    }

    public void Draw(SpriteBatch batch, Texture2D? texture, ReadOnlySpan<ActiveFx> effects, WorldFrame frame,
                     float interpolation, Matrix world, Int2 targetSize, DepthStencilState? depth)
    {
        if (texture is null) return;
        var active = false;
        foreach (ref readonly var fx in effects)
            if (TeleportArt.IsTarget(fx.Event.Def))
            {
                var age = TeleportArt.Age(frame, fx.Event, interpolation);
                if (age >= 0f && age < TeleportArt.Duration(fx.Event.Def)) { active = true; break; }
            }
        if (!active) return;
        _effect?.Parameters["MatrixTransform"]?.SetValue(world * Matrix.CreateOrthographicOffCenter(0, targetSize.X, targetSize.Y, 0, 0, -1));
        _effect?.Parameters["Reveal"]?.SetValue(1f);
        for (var pass = 0; pass < (_effect is null ? 1 : 2); pass++)
        {
            _effect?.Parameters["Emission"]?.SetValue(pass);
            batch.Begin(SpriteSortMode.Immediate, pass == 0 ? BlendState.AlphaBlend : Emission, SamplerState.LinearClamp, depth, null, _effect, _effect is null ? world : null);
            foreach (ref readonly var fx in effects)
            {
                if (!TeleportArt.IsTarget(fx.Event.Def)) continue;
                var duration = TeleportArt.Duration(fx.Event.Def);
                var age = TeleportArt.Age(frame, fx.Event, interpolation);
                if (age < 0f || age >= duration) continue;
                var t = age / duration * 15f;
                var index = (int)t;
                // 마지막 칸은 출력하지 않는다. 미세 알파 잔여와 무관하게 완전한 소멸을 보장한다.
                if (index >= 15) continue;
                var color = fx.Event.Tint.ToXna(fx.Event.Def.Alpha);   // 떠남·도착 세기는 각자 이펙트 정의(fx_hero_teleport·_arrive)의 alpha
                var z = depth is null ? 0f : Math.Clamp(fx.Event.Pos.Y / 4096f, 1e-5f, 1f);
                if (_effect is null)
                {
                    var x = (int)MathF.Round(index % 4 * texture.Width / 4f);
                    var y = (int)MathF.Round(index / 4 * texture.Height / 4f);
                    var right = (int)MathF.Round((index % 4 + 1) * texture.Width / 4f);
                    var bottom = (int)MathF.Round((index / 4 + 1) * texture.Height / 4f);
                    batch.Draw(texture, fx.Event.Pos.ToXna(), new Rectangle(x, y, right - x, bottom - y), color, 0f,
                        new XnaVector2((right - x) * _origins[index].X, (bottom - y) * _origins[index].Y),
                        new XnaVector2(_size.X * fx.Scale / (right - x), _size.Y * fx.Scale / (bottom - y)), SpriteEffects.None, z);
                    continue;
                }
                _effect.Parameters["FrameRect"]?.SetValue(Rect(texture, index));
                _effect.Parameters["NextFrameRect"]?.SetValue(Rect(texture, index + 1));
                _effect.Parameters["FrameBlend"]?.SetValue(t - index);
                _effect.Parameters["FrameOffset"]?.SetValue((_origins[index] - _origin).ToXna());
                _effect.Parameters["NextFrameOffset"]?.SetValue((_origins[index + 1] - _origin).ToXna());
                batch.Draw(texture, fx.Event.Pos.ToXna(), null, color, 0f,
                    new XnaVector2(texture.Width * _origin.X, texture.Height * _origin.Y),
                    new XnaVector2(_size.X * fx.Scale / texture.Width, _size.Y * fx.Scale / texture.Height), SpriteEffects.None, z);
            }
            batch.End();
        }
    }

    private static Microsoft.Xna.Framework.Vector4 Rect(Texture2D texture, int frame) => new(
        frame % 4 / 4f + 0.5f / texture.Width, frame / 4 / 4f + 0.5f / texture.Height,
        0.25f - 1f / texture.Width, 0.25f - 1f / texture.Height);

    public void Dispose() => _effect?.Dispose();
}
