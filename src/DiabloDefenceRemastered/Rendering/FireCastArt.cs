using System.Text.Json;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using Rectangle = Microsoft.Xna.Framework.Rectangle;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>불 주문의 시전 시작·남은 시간을 읽어 발밑 연소 원화를 한 번 재생한다. 바닥 자리는 시전 때 고정한다.</summary>
public sealed class FireCastArt : IDisposable
{
    public const string TextureFile = "own/effects/fire/cast_floor.png";
    public const string AnimationFile = "own/effects/fire/cast_floor.json";
    private readonly Effect? _effect;
    private readonly int _columns, _rows, _frames;
    private readonly Vector2 _origin, _size;
    private readonly Vector2[] _origins;
    private readonly float _release;
    private readonly List<Flare> _flares = new(8);
    private Texture2D? _texture;
    private World? _world;
    private int _lastTick, _lastSlot = -1;
    private float _remaining, _animTime, _now, _activeBorn;
    private bool _charging, _animActive;
    private WeaponDef? _spell;
    private readonly record struct Flare(Vector2 Foot, float Born, float Duration, float End = float.PositiveInfinity);
    private static readonly BlendState Emissive = new()
    {
        Name = "FireCastEmission", ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One,
        AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One,
    };

    private FireCastArt(Effect? effect, int columns, int rows, int frames, Vector2 origin, Vector2[] origins, Vector2 size, float release) =>
        (_effect, _columns, _rows, _frames, _origin, _origins, _size, _release) = (effect, columns, rows, frames, origin, origins, size, release);

    public bool Ready => _texture is not null;
    public bool HasFlames => Ready && _flares.Count > 0;

    public static FireCastArt? TryLoad(GraphicsDevice device, IAppLog log)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Assets", AnimationFile.Replace('/', Path.DirectorySeparatorChar))));
            var a = document.RootElement;
            int columns = a.GetProperty("columns").GetInt32(), rows = a.GetProperty("rows").GetInt32(), frames = a.GetProperty("frames").GetInt32();
            var origin = new Vector2(a.GetProperty("origin")[0].GetSingle(), a.GetProperty("origin")[1].GetSingle());
            var origins = a.GetProperty("origins").EnumerateArray().Select(o => new Vector2(o[0].GetSingle(), o[1].GetSingle())).ToArray();
            var size = new Vector2(a.GetProperty("size")[0].GetSingle(), a.GetProperty("size")[1].GetSingle());
            var release = a.GetProperty("release").GetSingle();
            if (columns <= 0 || rows <= 0 || columns > 16 || rows > 16 || frames < 2 || frames > columns * rows
                || !float.IsFinite(origin.X + origin.Y + size.X + size.Y + release) || size.X <= 0 || size.Y <= 0 || release <= 0
                || origin.X is < 0 or > 1 || origin.Y is < 0 or > 1 || origins.Length != frames
                || origins.Any(o => !float.IsFinite(o.X + o.Y) || o.X is < 0 or > 1 || o.Y is < 0 or > 1))
                throw new InvalidDataException("발밑 연속 프레임 규격이 잘못되었습니다");
            Effect? effect = null;
            try { effect = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "FireWall.mgfxo"))); }
            catch (Exception e) { log.Info($"FIRECAST shader=off fallback=native_frames reason=\"{e.Message}\""); }
            log.Info($"FIRECAST frames={frames} shader={(effect is null ? "off" : "on")} placement=ground");
            return new FireCastArt(effect, columns, rows, frames, origin, origins, size, release);
        }
        catch (Exception e) { log.Info($"FIRECAST disabled reason=\"{e.Message}\""); return null; }
    }

    public void Update(World world, Texture2D? texture, Vector2 foot, float interpolation)
    {
        _texture = texture;
        if (!ReferenceEquals(_world, world) || world.Tick < _lastTick)
        {
            _flares.Clear(); _charging = _animActive = false; _remaining = _animTime = 0f; _spell = null;
        }
        _world = world; _lastTick = world.Tick;
        _now = Math.Max(0f, (world.Tick - 1 + interpolation) * World.Dt);
        for (var i = _flares.Count - 1; i >= 0; i--)
            if (_now >= Math.Min(_flares[i].Born + _flares[i].Duration, _flares[i].End)) _flares.RemoveAt(i);
        var hero = world.Hero;
        var slot = hero.SpellCastSlot;
        var spell = slot is >= 0 and < WeaponSlots.SlotCount ? hero.Weapons[slot].Def : hero.CastAnimSpell;
        var charging = !hero.Dead && spell?.Element == Element.Fire && hero.SpellCast > 0f && hero.SpellCastTotal > 0f && slot >= 0;
        var animActive = !hero.Dead && !hero.Anim.Done && hero.Anim.Clip is ClipKind.CastFire or ClipKind.CastLightning or ClipKind.CastMagic
            && Particles.CastElement(hero) == Element.Fire;
        if (charging && (!_charging || slot != _lastSlot || !ReferenceEquals(spell, _spell) || hero.SpellCast > _remaining + World.Dt * 1.5f))
            Add(foot, Math.Max(0f, hero.SpellCastTotal - hero.SpellCast), hero.SpellCastTotal);
        else if (!charging && (spell is null || spell.CastTime <= 0f) && animActive && (!_animActive || hero.Anim.Time + World.Dt < _animTime))
        {
            var set = world.HeroClass?.Sprites.Def;
            var clip = set?.Clips.Get(hero.Anim.Clip);
            var duration = clip is null ? 0.6f : clip.Sprite.Def.Frames * (clip.FrameTime ?? set!.FrameTime);
            Add(foot, hero.Anim.Time, duration);
        }
        // 순간이동·취소 때 남은 불만 짧게 소멸시킨다. 정상 발사 뒤에는 원래 소멸 프레임을 끝까지 재생한다.
        if (_charging && !charging && _remaining > World.Dt * 2f)
            for (var i = 0; i < _flares.Count; i++)
                if (_flares[i].Born == _activeBorn) _flares[i] = _flares[i] with { End = _now + _release };
        _charging = charging; _remaining = hero.SpellCast; _lastSlot = slot; _spell = spell;
        _animActive = animActive; _animTime = hero.Anim.Time;
    }

    private void Add(Vector2 foot, float elapsed, float duration)
    {
        if (_flares.Count == 8) _flares.RemoveAt(0);
        _activeBorn = _now - elapsed;
        _flares.Add(new Flare(foot, _activeBorn, Math.Max(World.Dt, duration) + _release));
    }

    public void AddLights(WorldFrame frame)
    {
        if (!Ready) return;
        foreach (var flare in _flares)
        {
            var p = Math.Clamp((_now - flare.Born) / flare.Duration, 0f, 1f);
            var energy = Math.Clamp(p / 0.12f, 0f, 1f) * Math.Clamp((0.84f - p) / 0.48f, 0f, 1f) * Alpha(flare);
            if (energy > 0f) frame.ShortLights.Add(new PointLight(flare.Foot, 48f, Particles.CastColor(Element.Fire), 0.4f * energy, 8f));
        }
    }

    private float Alpha(Flare flare) => Math.Clamp((flare.End - _now) / _release, 0f, 1f);

    public void Draw(SpriteBatch batch, Matrix world, Int2 size, DepthStencilState? depth)
    {
        if (_texture is not { } texture || _flares.Count == 0) return;
        if (_effect is null)
        {
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, depth, null, null, world);
            foreach (var flare in _flares)
            {
                var frame = (int)MathF.Round(Math.Clamp((_now - flare.Born) / flare.Duration, 0f, 1f) * (_frames - 1));
                if (frame == _frames - 1) continue;
                int x = (int)MathF.Round(frame % _columns * texture.Width / (float)_columns), y = (int)MathF.Round(frame / _columns * texture.Height / (float)_rows);
                int right = (int)MathF.Round((frame % _columns + 1) * texture.Width / (float)_columns), bottom = (int)MathF.Round((frame / _columns + 1) * texture.Height / (float)_rows);
                batch.Draw(texture, flare.Foot.ToXna(), new Rectangle(x, y, right - x, bottom - y), Color.White * (0.82f * Alpha(flare)), 0f,
                    new XnaVector2((right - x) * _origins[frame].X, (bottom - y) * _origins[frame].Y),
                    new XnaVector2(_size.X / (right - x), _size.Y / (bottom - y)), SpriteEffects.None, Depth(flare, depth));
            }
            batch.End(); return;
        }
        _effect.Parameters["MatrixTransform"]?.SetValue(world * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1));
        _effect.Parameters["Reveal"]?.SetValue(1f);
        for (var pass = 0; pass < 2; pass++)
        {
            _effect.Parameters["Emission"]?.SetValue(pass == 0 ? 0f : 1f);
            batch.Begin(SpriteSortMode.Immediate, pass == 0 ? BlendState.AlphaBlend : Emissive, SamplerState.LinearClamp, depth, null, _effect);
            foreach (var flare in _flares)
            {
                var t = Math.Clamp((_now - flare.Born) / flare.Duration, 0f, 1f) * (_frames - 1);
                var frame = (int)t;
                _effect.Parameters["FrameRect"]?.SetValue(Rect(texture, frame));
                _effect.Parameters["NextFrameRect"]?.SetValue(Rect(texture, Math.Min(frame + 1, _frames - 1)));
                // 행별 원화의 바닥 위치 차이만 등록한다. 실루엣 크기나 프레임마다 중심을 다시 맞추지 않는다.
                _effect.Parameters["FrameOffset"]?.SetValue((_origins[frame] - _origin).ToXna());
                _effect.Parameters["NextFrameOffset"]?.SetValue((_origins[Math.Min(frame + 1, _frames - 1)] - _origin).ToXna());
                _effect.Parameters["FrameBlend"]?.SetValue(t - frame);
                batch.Draw(texture, flare.Foot.ToXna(), null, Color.White * (0.82f * Alpha(flare)), 0f,
                    new XnaVector2(texture.Width * _origin.X, texture.Height * _origin.Y),
                    new XnaVector2(_size.X / texture.Width, _size.Y / texture.Height), SpriteEffects.None, Depth(flare, depth));
            }
            batch.End();
        }
    }

    private static float Depth(Flare flare, DepthStencilState? depth) => depth is null ? 0f : Math.Clamp(flare.Foot.Y / 4096f, 1e-5f, 1f);
    private Microsoft.Xna.Framework.Vector4 Rect(Texture2D texture, int frame) => new(
        frame % _columns / (float)_columns + 0.5f / texture.Width, frame / _columns / (float)_rows + 0.5f / texture.Height,
        1f / _columns - 1f / texture.Width, 1f / _rows - 1f / texture.Height);
    public void Dispose() => _effect?.Dispose();
}
