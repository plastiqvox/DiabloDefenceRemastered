using System.Text.Json;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 메테오만의 낙하 암석·화염 꼬리·충돌·잔불. 시간과 판정은 기존 시뮬레이션 값을 읽는다.
/// 2026-12-02 사용자 "메테오 돌을 3D 로, 텍스처도 어울리게": 3D 방이면 떨어지는 돌을 원화 대신 코드로 지은 바위(<see cref="MeteorRockMesh"/> — 현무암 + 빛나는 용암 틈,
/// 구르며 떨어지고 땅에 가까울수록 틈이 달아오름)로 그린다. 3D 방이 없거나 셰이더를 못 읽으면 원화 돌.
/// </summary>
public sealed class MeteorArt : IDisposable
{
    public const string Folder = "own/effects/meteor/";
    public const string GroundBaseFile = Folder + "meteor_ground_base.png";
    public const string GroundFlameFile = Folder + "meteor_ground_loop.png";
    public const string GroundAnimationFile = Folder + "meteor_ground_loop.json";
    public const string ImpactFile = Folder + "meteor_impact_life.png";
    public const string ImpactAnimationFile = Folder + "meteor_impact_life.json";
    private readonly Effect _effect;
    private readonly GroundAnimation? _groundAnimation;
    private readonly ImpactAnimation? _impactAnimation;
    private readonly List<Layer> _ground = new(16), _air = new(32);
    private readonly MeteorRockMesh? _rockMesh;
    /// <summary>떨어지는 돌(바닥 자리·바닥 위 가운데 높이 px·반지름 px·세기·열·나이·씨앗) — 3D 바위로, 아니면 원화 돌 층으로 그린다.</summary>
    private readonly List<Rock> _rocks = new(8);
    private readonly record struct Rock(Vector2 Foot, Vector2 Point, float Height, float Radius, float Scale, float Alpha, float Heat, float Age, float Progress, float Seed, uint Key);
    /// <summary>바위 반지름(px, 낙하 배율 1)·가운데의 원화 바닥점 위 높이(px)·구르는 빠르기(라디안/초 — 최소·폭).</summary>
    public const float RockRadius = 34f, RockLift = 40f, SpinMin = 3f, SpinSpread = 2.5f;
    private Texture2D? _core, _tail, _impact, _groundBase, _groundFlames, _pixel;
    private sealed record GroundAnimation(int Columns, int Rows, float FrameTime, Vector2 Origin, Vector2 BaseOrigin);
    private sealed record ImpactAnimation(int Columns, int Rows, float FrameTime, Vector2 Origin);
    private readonly record struct Layer(Texture2D Texture, Vector2 Position, Vector2 Size, Vector2 Origin, float Kind, float Age, float Progress, float Alpha, float Seed);
    private static readonly BlendState Emissive = new()
    {
        Name = "MeteorEmission",
        ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One,
        AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One,
    };

    private MeteorArt(Effect effect, GroundAnimation? groundAnimation, ImpactAnimation? impactAnimation, MeteorRockMesh? rockMesh) =>
        (_effect, _groundAnimation, _impactAnimation, _rockMesh) = (effect, groundAnimation, impactAnimation, rockMesh);
    public bool Ready => _core is not null && _tail is not null;
    private bool GroundReady => Ready && _groundBase is not null && _groundFlames is not null && _groundAnimation is not null;
    private bool ImpactReady => Ready && _impact is not null && _impactAnimation is not null;
    public bool HasGround => _ground.Count > 0;
    public static bool IsTarget(Projectile p) => !p.Removed && p.Def.Id == "pj_meteor";

    public static MeteorArt? TryLoad(GraphicsDevice device, IAppLog log)
    {
        try
        {
            var effect = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "Meteor.mgfxo")));
            log.Info("METEOR shader=on");
            return new MeteorArt(effect, LoadGroundAnimation(log), LoadImpactAnimation(log), MeteorRockMesh.TryLoad(device, log));
        }
        catch (Exception e)
        {
            log.Info($"METEOR shader=off reason=\"{e.GetType().Name}: {e.Message}\"");
            return null;
        }
    }

    private static GroundAnimation? LoadGroundAnimation(IAppLog log)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Assets", GroundAnimationFile.Replace('/', Path.DirectorySeparatorChar))));
            var root = document.RootElement;
            var columns = root.GetProperty("columns").GetInt32();
            var rows = root.GetProperty("rows").GetInt32();
            var time = root.GetProperty("frame_time").GetSingle();
            var point = root.GetProperty("origin");
            var origin = new Vector2(point[0].GetSingle(), point[1].GetSingle());
            var basePoint = root.GetProperty("base_origin");
            var baseOrigin = new Vector2(basePoint[0].GetSingle(), basePoint[1].GetSingle());
            if (columns <= 0 || rows <= 0 || columns > 16 || rows > 16 || columns * rows < 2 || !float.IsFinite(time) || time <= 0f
                || !ValidOrigin(origin) || !ValidOrigin(baseOrigin))
                throw new InvalidDataException("메테오 잔불 연속 프레임 규격이 잘못되었습니다");
            log.Info($"METEOR ground_animation=on frames={columns * rows}");
            return new GroundAnimation(columns, rows, time, origin, baseOrigin);
        }
        catch (Exception e)
        {
            log.Info($"METEOR ground_animation=off reason=\"{e.GetType().Name}: {e.Message}\"");
            return null;
        }
    }

    private static bool ValidOrigin(Vector2 origin) => float.IsFinite(origin.X) && float.IsFinite(origin.Y)
        && origin.X >= 0f && origin.X <= 1f && origin.Y >= 0f && origin.Y <= 1f;

    private static ImpactAnimation? LoadImpactAnimation(IAppLog log)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Assets", ImpactAnimationFile.Replace('/', Path.DirectorySeparatorChar))));
            var root = document.RootElement;
            var columns = root.GetProperty("columns").GetInt32();
            var rows = root.GetProperty("rows").GetInt32();
            var time = root.GetProperty("frame_time").GetSingle();
            var point = root.GetProperty("origin");
            var origin = new Vector2(point[0].GetSingle(), point[1].GetSingle());
            if (columns <= 0 || rows <= 0 || columns > 16 || rows > 16 || columns * rows < 2 || !float.IsFinite(time) || time <= 0f || !ValidOrigin(origin))
                throw new InvalidDataException("메테오 폭발 연속 프레임 규격이 잘못되었습니다");
            log.Info($"METEOR impact_animation=on frames={columns * rows}");
            return new ImpactAnimation(columns, rows, time, origin);
        }
        catch (Exception e)
        {
            log.Info($"METEOR impact_animation=off reason=\"{e.GetType().Name}: {e.Message}\"");
            return null;
        }
    }

    public void Begin(Texture2D? core, Texture2D? tail, Texture2D? impact, Texture2D? groundBase, Texture2D? groundFlames, Texture2D pixel)
    {
        (_core, _tail, _impact, _groundBase, _groundFlames, _pixel) = (core, tail, impact, groundBase, groundFlames, pixel);
        _ground.Clear();
        _air.Clear();
        _rocks.Clear();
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
        // 꼬리 밝기는 바위 열을 따라(2026-12-02 — 땅에 가까울수록 달아오름)
        _air.Add(new Layer(_tail!, point - new Vector2(0f, 48f * scale), new Vector2(136f, 260f) * scale,
            new Vector2(0.5f, 0.85f), 1f, age, progress, fade * (0.7f + 0.3f * progress), seed));
        _rocks.Add(new Rock(foot, point, fall.Height * (1f - progress) + RockLift * scale, RockRadius * scale, scale, fade,
            0.45f + 0.55f * progress, age, progress, seed, StableHash.Of((uint)p.Id.Slot, (uint)p.Id.Gen, 77u)));
    }

    /// <summary>
    /// 불꽃은 입체 불(<see cref="VolumeFireArt"/> — 파이어 월과 같은 불기둥, 2026-12-02 사용자 "메테오 떨어진 뒤 불도 파이어월처럼")이 그린다:
    /// 참이면 탄 바닥 돌만 그리고 거짓을 돌려 입체 불이 이 장판을 이어 받는다.
    /// </summary>
    public bool VolumeFlames { get; set; }

    public bool AddHazard(Hazard hazard, Vector2 pos, float age)
    {
        if (!GroundReady || hazard.Effect?.Id != "fx_meteor_fire") return false;
        var fade = Math.Clamp(age / 0.10f, 0f, 1f) * Math.Clamp(hazard.TimeLeft / 0.35f, 0f, 1f);
        var width = hazard.Radius * 2.8f;
        var size = new Vector2(width, width * 2f / 3f);
        var seed = StableHash.ToUnit(hazard.Id.Key);
        // 바닥의 탄 돌은 고정하고, 불꽃만 실제 연속 원화로 교체한다. 두 층의 위치·칸 크기는 변하지 않는다.
        _ground.Add(new Layer(_groundBase!, pos, size, _groundAnimation!.BaseOrigin, 3f, age, hazard.Progress, fade, seed));
        if (VolumeFlames) return false;
        _ground.Add(new Layer(_groundFlames!, pos, size, _groundAnimation.Origin, 5f, age, hazard.Progress, fade, seed));
        return true;
    }

    public bool AddImpact(ActiveFx fx, float age)
    {
        if (!ImpactReady || fx.Event.Def.Id != "fx_meteor_explode") return false;
        var life = fx.Life > 0f ? fx.Life : _impactAnimation!.FrameTime * _impactAnimation.Columns * _impactAnimation.Rows;
        var progress = Math.Clamp(age / life, 0f, 1f);
        var radius = fx.Event.Radius > 0f ? fx.Event.Radius : 90f * fx.Scale;
        var alpha = Math.Clamp(age / 0.025f, 0f, 1f) * (1f - progress * progress);
        // 착탄점과 칸 크기를 고정한다. 성장·파편 이동·소멸은 한 번 재생하는 원화의 변화다.
        _air.Add(new Layer(_impact!, fx.Event.Pos, new Vector2(radius * 2.8f, radius * 2.8f * 2f / 3f),
            _impactAnimation!.Origin, 2f, age, progress, alpha, StableHash.ToUnit((uint)fx.Event.Tick)));
        return true;
    }

    public void DrawGround(SpriteBatch batch, Matrix world, Int2 size) => Draw(batch, world, size, _ground);
    /// <summary>공중(화염 꼬리·폭발) 다음 떨어지는 돌: <paramref name="iso"/>(3D 방)와 바위 셰이더가 있으면 3D 바위, 아니면 원화 돌.</summary>
    public void DrawAir(SpriteBatch batch, Matrix world, Int2 size, IsoMath? iso = null, DepthStencilState? depth = null, float time = 0f)
    {
        var rock3D = _rockMesh is not null && iso is not null;
        if (!rock3D)
            foreach (var r in _rocks)
                _air.Add(new Layer(_core!, r.Point, new Vector2(104f) * r.Scale, new Vector2(0.5f, 0.91f), 0f, r.Age, r.Progress, r.Alpha, r.Seed));
        Draw(batch, world, size, _air);
        if (!rock3D || _rocks.Count == 0) return;
        _rockMesh!.Clear();
        foreach (var r in _rocks)
        {
            var spin = r.Age * (SpinMin + SpinSpread * StableHash.ToUnit(StableHash.Of(r.Key, 3u)));
            _rockMesh.AddRock(IceShardMesh.ToIso(iso!.Value, r.Foot, r.Height), r.Radius / MeteorRockMesh.PxPerIsoUnit, r.Key, spin, r.Alpha, r.Heat);
        }
        _rockMesh.Draw(batch.GraphicsDevice, world * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1), iso!.Value, depth, time);
    }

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
                if (layer.Kind == 5f && _groundAnimation is { } animation)
                {
                    var time = Math.Max(0f, layer.Age) / animation.FrameTime + layer.Seed * animation.Columns * animation.Rows;
                    var whole = MathF.Floor(time);
                    var frame = (int)whole % (animation.Columns * animation.Rows);
                    var next = (frame + 1) % (animation.Columns * animation.Rows);
                    _effect.Parameters["GroundFrame"]?.SetValue(GroundFrame(layer.Texture, animation, frame));
                    _effect.Parameters["GroundNextFrame"]?.SetValue(GroundFrame(layer.Texture, animation, next));
                    _effect.Parameters["GroundFrameBlend"]?.SetValue(time - whole);
                }
                else if (layer.Kind == 2f && _impactAnimation is { } impact)
                {
                    var time = layer.Progress * (impact.Columns * impact.Rows - 1);
                    var frame = (int)time;
                    var next = Math.Min(frame + 1, impact.Columns * impact.Rows - 1);
                    _effect.Parameters["ImpactFrame"]?.SetValue(ImpactFrame(layer.Texture, impact, frame));
                    _effect.Parameters["ImpactNextFrame"]?.SetValue(ImpactFrame(layer.Texture, impact, next));
                    _effect.Parameters["ImpactFrameBlend"]?.SetValue(time - frame);
                }
                var texSize = new Vector2(layer.Texture.Width, layer.Texture.Height);
                batch.Draw(layer.Texture, new XnaVector2(layer.Position.X, layer.Position.Y), null, Color.White * layer.Alpha, 0f,
                    new XnaVector2(layer.Origin.X * texSize.X, layer.Origin.Y * texSize.Y),
                    new XnaVector2(layer.Size.X / texSize.X, layer.Size.Y / texSize.Y), SpriteEffects.None, 0f);
            }
            batch.End();
        }
    }

    private static Microsoft.Xna.Framework.Vector4 GroundFrame(Texture2D texture, GroundAnimation animation, int frame) => new(
        (frame % animation.Columns) / (float)animation.Columns + 0.5f / texture.Width,
        (frame / animation.Columns) / (float)animation.Rows + 0.5f / texture.Height,
        1f / animation.Columns - 1f / texture.Width,
        1f / animation.Rows - 1f / texture.Height);

    private static Microsoft.Xna.Framework.Vector4 ImpactFrame(Texture2D texture, ImpactAnimation animation, int frame) => new(
        (frame % animation.Columns) / (float)animation.Columns + 0.5f / texture.Width,
        (frame / animation.Columns) / (float)animation.Rows + 0.5f / texture.Height,
        1f / animation.Columns - 1f / texture.Width,
        1f / animation.Rows - 1f / texture.Height);

    public void Dispose()
    {
        _effect.Dispose();
        _rockMesh?.Dispose();
    }
}
