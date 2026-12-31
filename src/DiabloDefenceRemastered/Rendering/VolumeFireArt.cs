using DiabloDefenceRemastered.Core.Art;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// <c>VolumeFire.fx</c>에서 3D 잡음을 시선 깊이에 따라 쌓는다. 파이어 월은 시전당 하나의 연속된 불길로 그린다.
/// 벽·유닛의 가림은 바닥 y 버퍼로 판정하고 작은 불씨는 별도로 그린다.
/// <para>파이어 볼은 불붙은 용암 구체와 꼬리, 피격 시 분출하는 용암과 굳는 파편을 그린다.
/// 비행과 첫 섬광은 <see cref="FireballArt"/>가 비춘다.</para>
/// </summary>
public sealed class VolumeFireArt : IDisposable
{
    /// <summary>3D 잡음 한 변(칸) — 바둑판처럼 이어지는(타일) 값 잡음 세 겹(R·G·B = 4·8·16 격자).</summary>
    public const int NoiseSize = 32;
    public const string DetonationEffect = "burning_dead_burst";

    private readonly Effect _effect;
    private readonly Texture3D _noise;
    private readonly Texture2D _molten, _lash;
    internal Texture3D NoiseVolume => _noise;
    private RenderTarget2D? _hazeCopy;
    private readonly List<Flame> _flames = new(32);
    private enum FlameKind { Torch, Candle, Brazier, Cast }
    /// <summary>불길 하나. <paramref name="GroundY"/> = 가림 견주기의 바닥 y(바닥 y 버퍼), <paramref name="DepthY"/> = 방 깊이 견주기 y — 바닥 불은 둘 다 발 y, 벽 횃불은 벽 밑동.</summary>
    private readonly record struct Flame(Vector2 Foot, Vector2 Size, float Rise, float Alpha, float Seed, float GroundY, float DepthY, FlameKind Kind, float Lean = 0f, float Haze = 1f, bool Hearth = false);
    private readonly List<Ball> _balls = new(16);
    internal HydraArt Hydra { get; } = new();
    /// <summary>
    /// 진행 중인 터짐(처음 본 순간부터 <see cref="BurstLife"/> 동안 — 폭발 효과 자체 수명(빛 0.44초)이 짧아 효과 목록에서 빠져도 떨어지는 용암까지 그린다).
    /// 키 = 효과 틱·자리, 값 = 터진 스테이지 초.
    /// </summary>
    private readonly Dictionary<(int Tick, float X, float Y), (Burst Burst, float Start, float Quench)> _active = [];
    internal ClearingShade Shade;
    private readonly List<(int Tick, float X, float Y)> _expired = new(8);
    private readonly List<Burst> _bursts = new(8);
    /// <summary>날아가는 불덩이: 바닥 자리·띠 방향(라디안, 꼬리 쪽)·머리 반지름(px)·세기·씨앗.</summary>
    private readonly record struct Ball(Vector2 Foot, float Angle, float Radius, float Alpha, float Seed, Vector2 Vel, float Age, float Lift, bool Fireball = false, float Gravity = 0f);
    /// <summary>
    /// 불씨·연기(2026-12-02 사용자 — 레저렉션처럼 입체감: 작은 것들이 3D 로 날아감). 터짐마다 불똥 <see cref="Sparks"/> 개가 포물선으로 튀어 꼬리를 끌고 바닥에 한 번 튕겨 식고,
    /// 가라앉을 무렵 어두운 연기 <see cref="Smokes"/> 덩이가 피어오른다. 날아가는 불덩이 뒤로는 불씨가 흩날린다. 모두 터진 자리·투사체 나이의 해시라 프레임마다 같다.
    /// </summary>
    public const int Sparks = 36, Smokes = 6;   // 불똥 처음 26개·지름 1.6~3 은 실제 크기에서 거의 안 보였다
    public const float SmokeLife = 1.1f, TrailStep = 0.018f, TrailLife = 0.32f, SparkGravity = 520f;
    private static readonly Rgb SparkHot = new(255, 236, 170), SparkMid = new(255, 140, 40), SparkCool = new(190, 40, 8), SmokeColor = new(40, 34, 30);
    /// <summary>터짐: 바닥 자리·반지름(px)·나이(0..1)·씨앗.</summary>
    private enum BurstKind : byte { Fireball, Detonation, Rain, Acid }
    private readonly record struct Burst(Vector2 Foot, float Radius, float Age, float Seed, BurstKind Kind = BurstKind.Fireball);
    private static readonly Rgb LavaLight = new(255, 116, 27), LavaPoolLight = new(255, 65, 12);
    public const float BallRadius = 27f, BurstLife = 0.92f, BurstScale = 0.6f;
    public const float LavaDelay = 0.045f, LavaLife = 2.5f, LavaExtent = 2.4f;

    /// <summary>진행 중인 터짐을 버리는 나이(초) — 연기·바닥 용암 중 늦게 끝나는 쪽.</summary>
    private const float ActiveLife = LavaDelay + LavaLife > BurstLife + SmokeLife ? LavaDelay + LavaLife : BurstLife + SmokeLife;

    /// <summary>파이어볼 그림(스킬 아이콘 원화의 용암 구체 · 가로로 이어지는 불길 자락 — <c>OwnAssets/effects/fireball</c>).</summary>
    public const string MoltenFile = "own/effects/fireball/molten.png", LashFile = "own/effects/fireball/lash.png";

    private VolumeFireArt(Effect effect, Texture3D noise, Texture2D molten, Texture2D lash) => (_effect, _noise, _molten, _lash) = (effect, noise, molten, lash);

    public bool HasFlames => _flames.Count > 0 || _balls.Count > 0 || _active.Count > 0;   // _active 는 연기·바닥 용암이 끝날 때까지

    public static VolumeFireArt? TryLoad(GraphicsDevice device, IAppLog log)
    {
        try
        {
            var effect = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "VolumeFire.mgfxo")));
            var art = new VolumeFireArt(effect, NoiseTexture(device), Load(MoltenFile), Load(LashFile));
            log.Info("VOLUMEFIRE shader=on");
            return art;
        }
        catch (Exception e)
        {
            log.Info($"VOLUMEFIRE shader=off reason=\"{e.GetType().Name}: {e.Message}\"");
            return null;
        }

        Texture2D Load(string rel) => RoomMesh.LoadMipmapped(device, Path.Combine(AppContext.BaseDirectory, "Assets", rel.Replace('/', Path.DirectorySeparatorChar)));
    }

    public void Begin()
    {
        _flames.Clear();
        Hydra.Clear();
        _bursts.Clear();
        _balls.Clear();
        _extraHaze.Clear();
        _falls.Clear();
        _meteorSparks.Clear();
    }

    internal void AddSkull(in GraveArt.Skull shot)
    {
        var v = shot.Velocity;
        // 불꼬리와 별개로 두개골 윗부분에서 불이 피어난다. 정점에서 속도가 줄어도 얼굴 뒤로 보인다.
        var crown = shot.Foot - new Vector2(0f, shot.Lift + 9f);
        var lean = Math.Clamp(-v.X / 260f, -1f, 1f);
        _flames.Add(new Flame(crown, new Vector2(32f, 27f), 1f, .95f, shot.Seed,
            shot.Foot.Y, shot.Foot.Y, FlameKind.Torch, lean));
        _balls.Add(new Ball(shot.Foot, MathF.Atan2(-v.Y - 55f, -v.X), 17f, 1f, shot.Seed,
            v, shot.Age, shot.Lift, Gravity: shot.Gravity));
    }

    /// <summary>무덤지기의 삽날이나 거기 얹은 해골에 붙은 불. <paramref name="at"/> 은 불의 밑동(화면), <paramref name="alarm"/> 은 치기 직전에 치솟는 몫이다.</summary>
    internal void AddShovel(Vector2 at, float footY, float size, float power, float alarm, float seed)
    {
        if (power > .04f) _flames.Add(new Flame(at, new Vector2(1f + .25f * alarm, 1.05f + .55f * alarm) * size, 1f, MathF.Min(1f, power), seed, footY, footY, FlameKind.Torch));
    }

    public void AddHydraBolt(WorldFrame frame, Projectile p, float interpolation, CarriedLightDef light)
    {
        var age = Math.Max(0f, p.Age + interpolation * World.Dt);
        var offset = HydraPose.BoltOffset(p.Vel, age);
        var foot = StaffLaunch.Pos(p, interpolation) + new Vector2(offset.X, 0f);
        var seed = StableHash.ToUnit(StableHash.Of(p.Id.Key, (uint)p.SpawnTick));
        _balls.Add(new Ball(foot, MathF.Atan2(-p.Vel.Y, -p.Vel.X), 10f, Math.Clamp(p.TimeLeft / 0.05f, 0f, 1f),
            seed, p.Vel, age, -offset.Y));
        frame.ShortLights.Add(new PointLight(foot, light.Radius, light.Color, light.Intensity, -offset.Y / HydraPose.Projection));
    }

    /// <summary>파이어볼 투사체면 모아 두고 참(3D 화염 메시를 그리지 않게).</summary>
    public bool AddFireball(Projectile p, float interpolation)
    {
        if (!FireballArt.IsTarget(p)) return false;
        var age = FireballArt.FlightAge(p, interpolation);
        var fade = Math.Clamp(age / 0.04f, 0f, 1f) * Math.Clamp(p.TimeLeft / 0.06f, 0f, 1f);
        var scale = p.Scale > 0f ? p.Scale / 0.7f : 1f;   // 데이터 크기 0.7 이 기준
        var angle = MathF.Atan2(-p.Vel.Y, -p.Vel.X);
        _balls.Add(new Ball(StaffLaunch.Pos(p, interpolation), angle, BallRadius * scale, fade,
            StableHash.ToUnit(StableHash.Of((uint)p.Id.Slot, (uint)p.Id.Gen)), p.Vel, age, p.Def.Light?.Height ?? StaffLaunch.HandHeight, Fireball: true));
        return true;
    }

    /// <summary>파이어볼·불타는 해골·불비의 폭발. <paramref name="age"/> = 효과 나이(초, 보간 포함).</summary>
    public bool AddExplosion(ActiveFx fx, float age)
    {
        if (fx.Event.Def.Procedural is DetonationEffect or AshRainArt.Burst or GraveArt.SkullImpact)
        {
            // 파이어볼과 달리 바닥에 용암이 남지 않는다. 표시 이벤트의 수명만큼만 그린다.
            var seed = StableHash.Of((uint)fx.Event.Tick, BitConverter.SingleToUInt32Bits(fx.Event.Pos.X), BitConverter.SingleToUInt32Bits(fx.Event.Pos.Y));
            var kind = fx.Event.Def.Procedural == DetonationEffect ? BurstKind.Detonation : BurstKind.Rain;
            _bursts.Add(new Burst(fx.Event.Pos, fx.Event.Radius, age / fx.Life, StableHash.ToUnit(seed), kind));
            return true;
        }
        if (fx.Event.Def.Id != FireballArt.ImpactId) return false;
        var key = (fx.Event.Tick, fx.Event.Pos.X, fx.Event.Pos.Y);
        if (!_active.ContainsKey(key))
        {
            var radius = (fx.Event.Radius > 0f ? fx.Event.Radius : 50f * fx.Scale) * BurstScale;
            _active[key] = (new Burst(fx.Event.Pos, radius, 0f,
                StableHash.ToUnit(StableHash.Of((uint)fx.Event.Tick, BitConverter.SingleToUInt32Bits(fx.Event.Pos.X), BitConverter.SingleToUInt32Bits(fx.Event.Pos.Y)))), fx.Event.Tick * World.Dt, 0f);
        }
        return true;
    }

    /// <summary>적의 폭발 예고가 깔린 자리에 남은 파이어볼의 용암과 연기를 일찍 끈다. 한 번 꺼진 것은 다시 살아나지 않는다.</summary>
    internal void Quench(Vector2 at, float radius, float level)
    {
        foreach (var key in _active.Keys)
        {
            ref var it = ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrNullRef(_active, key);
            if (level > it.Quench && Vector2.DistanceSquared(it.Burst.Foot, at) < MathF.Pow(radius + it.Burst.Radius, 2f)) it.Quench = level;
        }
    }

    public void AddCandle(Vector2 wick, Vector2 size, float lean, float seed, float groundY, float depthY, float alpha) =>
        _flames.Add(new Flame(wick, size, 1f, alpha, seed, groundY, depthY, FlameKind.Candle, lean));

    public void AddBrazier(Vector2 bed, Vector2 size, float lean, float seed, float groundY, float depthY, float haze = 1f, bool hearth = false) =>
        _flames.Add(new Flame(bed, size, 1f, 1f, seed, groundY, depthY, FlameKind.Brazier, lean, haze, hearth));

    // TitleArt의 손불과 같은 씨앗, 흐르는 속도와 기울기. 컷신에서 문 뒤에 합성할 투명 판 한 장만 그린다.
    internal void DrawShrineFire(SpriteBatch batch, Texture2D pixel, RenderTarget2D target, float time)
    {
        Common(Matrix.Identity, new Int2(target.Width, target.Height), null, null, Vector2.Zero, Vector2.One, time * .76f);
        _effect.CurrentTechnique = _effect.Techniques["Brazier"];
        int tilt = 128 + (int)(28 * MathF.Sin(time * 2.1f));
        batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, _effect);
        batch.Draw(pixel, target.Bounds, new Color(141, 255, tilt, 255));
        batch.End();
    }

    /// <summary>벽 횃불은 밑동이 하나인 불길. 기울기(-1~1)를 꼭짓점의 파란 채널로 보낸다.</summary>
    public void AddWallTorch(Vector2 foot, float height, float lean, float seed, float groundY, float depthY) =>
        _flames.Add(new Flame(foot, new Vector2(24f, height), 1f, 1f, seed, groundY, depthY, FlameKind.Torch, lean));

    /// <summary>시전 불길 판(월드 px). 폭은 셰이더의 CAST_W 와 같아야 한다.</summary>
    private static readonly Vector2 CastSize = new(96f, 82f);

    /// <summary>발 둘레의 불길은 앞쪽 바닥까지 덮는다. 방 깊이는 앞 가장자리로, 유닛 가림은 셰이더에서 가닥별로 비교한다.</summary>
    public void AddCast(Vector2 foot, float rise, float alpha, float seed) =>
        _flames.Add(new Flame(foot, CastSize, rise, alpha, seed, foot.Y, foot.Y + 16f, FlameKind.Cast));

    /// <summary>
    /// 파이어 월과 개별 화염(빛 곱한 뒤, 장판 층 다음). <paramref name="iso"/>·<paramref name="depth"/> = 3D 방 깊이(없으면 안 가림), <paramref name="ground"/> = 바닥 y 버퍼.
    /// </summary>
    /// <param name="scene">지금 그리는 대상(열 아지랑이가 사본을 떠 비춤 — 없으면 아지랑이 없음).</param>
    public void Draw(SpriteBatch batch, Texture2D pixel, Matrix world, Int2 size, DepthStencilState? depth, IsoMath? iso,
                     Texture2D? ground, Vector2 camera, Vector2 viewSize, float time, FireWallArt fireWall, RenderTarget2D? scene = null)
    {
        DrawLava(batch, pixel, world, size, ground, camera, viewSize, time);
        var p = Common(world, size, iso, ground, camera, viewSize, time);
        fireWall.Draw(batch, pixel, _effect);
        Hydra.Draw(batch, pixel, _effect, depth);
        if (_flames.Count == 0) return;
        _flames.Sort(static (a, b) => a.Foot.Y.CompareTo(b.Foot.Y));
        var torch = _effect.Techniques["Torch"];
        var candle = _effect.Techniques["Candle"];
        var brazier = _effect.Techniques["Brazier"];
        var cast = _effect.Techniques["Cast"];
        batch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.LinearClamp, depth, RasterizerState.CullNone, _effect);
        foreach (var f in _flames)
        {
            if (f.Alpha <= 0.01f) continue;
            _effect.CurrentTechnique = f.Kind switch
            {
                FlameKind.Torch => torch,
                FlameKind.Candle => candle,
                FlameKind.Brazier => brazier,
                FlameKind.Cast => cast,
                _ => throw new ArgumentOutOfRangeException(nameof(f.Kind)),
            };
            var tilt = f.Kind == FlameKind.Cast ? (byte)0 : (byte)((f.Lean + 1f) * 127.5f);
            p["FootY"]?.SetValue(f.GroundY);
            // 시전은 발 앞쪽으로도 불이 돌아서 아래 여백을 더 둔다.
            var w = f.Size.X;
            var h = f.Size.Y;
            batch.Draw(pixel, new XnaVector2(f.Foot.X - w * 0.5f, f.Foot.Y - h * (f.Kind == FlameKind.Cast ? 0.74f : 0.9f)), null,
                new Color((byte)(f.Seed * 255f), (byte)(f.Hearth ? 0f : f.Rise * 255f), tilt, (byte)(f.Alpha * 255f)), 0f, XnaVector2.Zero,
                new XnaVector2(w / pixel.Width, h / pixel.Height), SpriteEffects.None,
                depth is null ? 0f : Math.Clamp(f.DepthY / 4096f, 1e-5f, 1f));
        }
        batch.End();
        if (scene is not null)
        {
            _haze.Clear();
            foreach (var f in _flames)
                if (f.Kind is not (FlameKind.Cast or FlameKind.Candle) && f.Alpha > 0.01f)
                    _haze.Add(new HazeItem(f.Foot, f.Size.X * HazeWidthMul, f.Size.Y * 0.9f * HazeHeightMul, f.Seed,
                        f.Rise * f.Alpha * f.Haze * (f.Kind == FlameKind.Torch ? 0.28f : f.Kind == FlameKind.Brazier ? 0.45f : 1f)));
            if (_haze.Count > 0) DrawHaze(batch, pixel, scene, p);
        }
    }

    /// <summary>
    /// 열 아지랑이(2026-12-02 사용자 "파이어월 주변도 열기에 의한 왜곡"): 불기둥을 그린 화면을 떠, 불기둥보다 가로 <see cref="HazeWidthMul"/> 배·
    /// 위로 <see cref="HazeHeightMul"/> 배 판에서 위로 흐르는 잡음만큼 어긋나게 비춘다(셰이더 Haze). 발 아래로 <see cref="HazeBelow"/>(판 높이 비) 조금 내려감.
    /// </summary>
    public const float HazeWidthMul = 1.15f, HazeHeightMul = 1.35f, HazeBelow = 0.06f;
    /// <summary>
    /// 파이어볼 터진 자리 불 둘레 아지랑이(2026-12-02 사용자 "파이어볼 피격 시 생기는 불 주변도 아지랑이"): 판 폭·높이(터짐 반지름 배),
    /// 세기 = 터지고 0.08초에 차올라 0.5초부터 <see cref="HazeBurstLife"/> 초까지 잦아듦(불길이 가라앉고 용암이 식는 동안).
    /// </summary>
    public const float HazeBurstWidth = 4.2f, HazeBurstHeight = 3.4f, HazeBurstLife = 2.0f;
    private readonly record struct HazeItem(Vector2 Foot, float Width, float Height, float Seed, float Strength);
    private readonly List<HazeItem> _haze = new(16);
    /// <summary>다른 불(인페르노 불길 — 2026-12-02 사용자 "인페르노도 파이어월처럼 열기 왜곡")이 이 프레임에 맡긴 아지랑이 판(<see cref="AddHaze"/>, 터짐 아지랑이와 같이 그림).</summary>
    private readonly List<HazeItem> _extraHaze = new(64);
    /// <summary>메테오 본체의 가속 궤도를 따라가는 불씨와 열기.</summary>
    private readonly record struct MeteorFall(Vector2 Foot, float FallHeight, float Lift, float Duration, float Radius, float Scale, float Age, float Alpha, float Seed);
    private readonly List<MeteorFall> _falls = new(8);
    private readonly List<Burst> _meteorSparks = new(4);

    public void AddMeteorSparks(Vector2 foot, float radius, float age, float seed) =>
        _meteorSparks.Add(new Burst(foot, radius * 0.75f, age, seed));
    public void AddAcidSparks(Vector2 foot, float radius, float age, float seed) =>
        _meteorSparks.Add(new Burst(foot, radius * 0.64f, age, seed, BurstKind.Acid));
    /// <summary>메테오 꼬리 불씨: 간격·수명(초), 아지랑이 판 폭(바위 반지름 배)·높이(px, 낙하 배율 1).</summary>
    public const float MeteorEmberStep = 0.015f, MeteorEmberLife = 0.55f, MeteorHazeWidth = 3.2f, MeteorHazeHeight = 220f;

    /// <summary>떨어지는 메테오 투사체를 모은다(꼬리 불씨·아지랑이). 바위 자리는 <see cref="MeteorArt"/> 와 같은 식.</summary>
    public void AddMeteor(Projectile p, float interpolation)
    {
        if (!MeteorArt.IsTarget(p) || p.Def.Fall is not { } fall || p.Duration <= 0f || !float.IsFinite(p.Duration)) return;
        var age = Math.Max(0f, p.Age + interpolation * World.Dt);
        if (age >= p.Duration) return;
        var scale = fall.Scale;
        var m = new MeteorFall(Vector2.Lerp(p.PrevPos, p.Pos, interpolation), fall.Height, MeteorArt.RockLift * scale, p.Duration, MeteorArt.RockRadius * scale,
            scale, age, Math.Clamp(age / 0.08f, 0f, 1f), StableHash.ToUnit(StableHash.Of((uint)p.Id.Slot, (uint)p.Id.Gen, 13u)));
        _falls.Add(m);
        _extraHaze.Add(new HazeItem(FallCenter(m, age), m.Radius * MeteorHazeWidth, MeteorHazeHeight * scale, m.Seed, 0.85f * m.Alpha));
    }

    private static Vector2 FallCenter(MeteorFall m, float age) =>
        m.Foot + MeteorArt.FallOffset(m.FallHeight, age / m.Duration) - Vector2.UnitY * m.Lift;

    /// <summary>인페르노 불길 한 발의 아지랑이 판 폭·높이(px, 배율 1)·세기.</summary>
    public const float InfernoHazeWidth = 70f, InfernoHazeHeight = 90f, InfernoHazeStrength = 0.8f;

    /// <summary>
    /// 인페르노 불길 한 발 둘레 아지랑이(발 = 투사체 바닥 자리). 나오자마자 차오르고 사거리 끝으로 갈수록 잦아든다. 7층 모으기에서 부른다(<see cref="DrawAir"/> 가 그림).
    /// </summary>
    public void AddHaze(Projectile p, float interpolation)
    {
        if (p.Removed) return;
        var age = Math.Max(0f, p.Age + interpolation * World.Dt);
        var speed = p.Vel.Length();
        var life = p.Def.Range is > 0f && speed > 0f ? p.Def.Range.Value / speed : 0.7f;
        var k = Math.Clamp(age / 0.05f, 0f, 1f) * (1f - Math.Clamp(age / life, 0f, 1f));
        if (k <= 0.01f) return;
        var scale = p.Def.Scale * (p.Scale > 0f ? p.Scale : 1f) / 0.7f;
        _extraHaze.Add(new HazeItem(Vector2.Lerp(p.PrevPos, p.Pos, interpolation), InfernoHazeWidth * scale, InfernoHazeHeight * scale,
            StableHash.ToUnit(StableHash.Of((uint)p.Id.Slot, (uint)p.Id.Gen)), InfernoHazeStrength * k));
    }

    private void DrawHaze(SpriteBatch batch, Texture2D pixel, RenderTarget2D scene, EffectParameterCollection p)
    {
        var device = batch.GraphicsDevice;
        if (_hazeCopy is null || _hazeCopy.Width != scene.Width || _hazeCopy.Height != scene.Height || _hazeCopy.Format != scene.Format)
        {
            _hazeCopy?.Dispose();
            _hazeCopy = new RenderTarget2D(device, scene.Width, scene.Height, false, scene.Format, DepthFormat.None, 0, RenderTargetUsage.DiscardContents);
        }
        device.SetRenderTarget(_hazeCopy);
        batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.PointClamp);
        batch.Draw(scene, new Microsoft.Xna.Framework.Rectangle(0, 0, scene.Width, scene.Height), Color.White);
        batch.End();
        device.SetRenderTarget(scene);
        p["SceneTexture"]?.SetValue(_hazeCopy);
        _effect.CurrentTechnique = _effect.Techniques["Haze"];
        batch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, _effect);
        foreach (var it in _haze)
        {
            if (it.Strength <= 0.01f) continue;
            p["FootY"]?.SetValue(it.Foot.Y);
            batch.Draw(pixel, new XnaVector2(it.Foot.X - it.Width * 0.5f, it.Foot.Y - it.Height), null,
                new Color((byte)(it.Seed * 255f), (byte)255, (byte)0, (byte)(Math.Clamp(it.Strength, 0f, 1f) * 255f)), 0f, XnaVector2.Zero,
                new XnaVector2(it.Width / pixel.Width, it.Height * (1f + HazeBelow) / pixel.Height), SpriteEffects.None, 0f);
        }
        batch.End();
    }

    /// <summary>
    /// 파이어볼 바닥 용암(바닥 판 — 방 깊이 대신 바닥 y 버퍼로만 가림, 웅덩이처럼). 파이어 월과 같은 차례(빛 곱한 뒤·표시 색 구간)라 유닛 몸 뒤 바닥에 깔린다.
    /// </summary>
    private void DrawLava(SpriteBatch batch, Texture2D pixel, Matrix world, Int2 size, Texture2D? ground, Vector2 camera, Vector2 viewSize, float time)
    {
        EffectParameterCollection? p = null;
        foreach (var (_, (burst, start, quench)) in _active)
        {
            var a = (time - start - LavaDelay) / LavaLife;
            if (a <= 0f || a >= 1f) continue;
            if (p is null)
            {
                p = Common(world, size, null, ground, camera, viewSize, time);
                _effect.CurrentTechnique = _effect.Techniques["Lava"];
                batch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, _effect);
            }
            var ext = burst.Radius * LavaExtent;
            // 꼭짓점 색: r = 씨앗, g = 나이(상수 Age 는 이 기법에서 갱신되지 않았다)
            batch.Draw(pixel, new XnaVector2(burst.Foot.X - ext, burst.Foot.Y - ext * 0.5f), null,
                new Color((byte)(burst.Seed * 255f), (byte)(a * 255f), (byte)0, (byte)(255f * (1f - quench))), 0f, XnaVector2.Zero,
                new XnaVector2(ext * 2f / pixel.Width, ext / pixel.Height), SpriteEffects.None, 0f);
        }
        if (p is not null) batch.End();
    }

    /// <summary>불똥(더하기 — 움직임 방향으로 늘인 점, 스스로 빛남)·불덩이 꼬리 불씨·연기(알파 — 어두운 덩이). 표시 색 구간 안.</summary>
    private void DrawParticles(SpriteBatch batch, Texture2D dot, Matrix world, float time)
    {
        if (_active.Count == 0 && _balls.Count == 0 && _falls.Count == 0 && _meteorSparks.Count == 0) return;
        var origin = new XnaVector2(dot.Width * 0.5f, dot.Height * 0.5f);
        batch.Begin(SpriteSortMode.Deferred, BlendState.Additive, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, null, world);
        foreach (var (_, (burst, start, _)) in _active) DrawSparks(burst, time - start);
        foreach (var burst in _meteorSparks) DrawSparks(burst, burst.Age);

        void DrawSparks(Burst burst, float age)
        {
            var scale = burst.Radius / 30f;
            var bseed = (uint)(burst.Seed * 1_000_000f);
            var count = burst.Kind == BurstKind.Acid ? 10 : Sparks;
            for (var i = 0; i < count; i++)
            {
                var key = StableHash.Of(bseed, (uint)i, 91u);
                float R(uint salt) => StableHash.ToUnit(StableHash.Of(key, salt));
                var t = age - R(1) * 0.08f;
                var life = 0.35f + 0.45f * R(2);
                if (t <= 0f || t >= life) continue;
                var ang = R(3) * MathF.Tau;
                var hs = (60f + 150f * R(4)) * scale;
                var vu = (90f + 210f * R(5)) * scale;
                var drag = MathF.Exp(-2.5f * t);
                var dist = hs * (1f - drag) / 2.5f;
                var land = 2f * vu / SparkGravity;
                float up, vUp;
                if (t < land) { up = vu * t - 0.5f * SparkGravity * t * t; vUp = vu - SparkGravity * t; }
                else
                {
                    var t2 = t - land;
                    var v2 = vu * 0.3f;
                    up = MathF.Max(0f, v2 * t2 - 0.5f * SparkGravity * t2 * t2);
                    vUp = up > 0f ? v2 - SparkGravity * t2 : 0f;
                }
                var pos = burst.Foot + new Vector2(MathF.Cos(ang) * dist, MathF.Sin(ang) * dist * 0.5f - up);
                var vel = new Vector2(MathF.Cos(ang) * hs * drag, MathF.Sin(ang) * hs * drag * 0.5f - vUp);
                var k = t / life;
                var color = k < 0.4f ? Lerp(SparkHot, SparkMid, k / 0.4f) : Lerp(SparkMid, SparkCool, (k - 0.4f) / 0.6f);
                var a = MathF.Pow(1f - k, 1.2f);
                var s = (1.4f + 1.5f * R(6)) * MathF.Sqrt(scale);
                var len = Math.Clamp(vel.Length() * 0.045f, 0f, 22f);
                batch.Draw(dot, pos.ToXna(), null, color.ToXna(a), MathF.Atan2(vel.Y, vel.X), origin,
                    new XnaVector2((s * 2f + len) / dot.Width, s * 2f / dot.Height), SpriteEffects.None, 0f);
            }
        }
        // 떨어지는 메테오 꼬리 불씨(2026-12-02): 바위가 지나온 자리에서 생겨 옆·위로 흩날리며 식음
        foreach (var m in _falls)
        {
            var mseed = (uint)(m.Seed * 1_000_000f);
            var last = (int)(m.Age / MeteorEmberStep);
            var first = Math.Max(0, last - (int)MathF.Ceiling(MeteorEmberLife / MeteorEmberStep));
            for (var i = first; i <= last; i++)
            {
                var te = m.Age - i * MeteorEmberStep;
                if (te < 0f || te >= MeteorEmberLife) continue;
                var key = StableHash.Of(mseed, (uint)i, 95u);
                float R(uint salt) => StableHash.ToUnit(StableHash.Of(key, salt));
                var side = new Vector2(R(1) - 0.5f, (R(2) - 0.5f) * 0.6f) * m.Radius * 1.6f;
                var drift = new Vector2((R(3) - 0.5f) * 70f, -(25f + 55f * R(4))) * te;
                var pos = FallCenter(m, m.Age - te) + side + drift;
                var k = te / MeteorEmberLife;
                var color = k < 0.3f ? Lerp(SparkHot, SparkMid, k / 0.3f) : Lerp(SparkMid, SparkCool, (k - 0.3f) / 0.7f);
                var s = (1.4f + 1.7f * R(5)) * MathF.Sqrt(m.Scale);
                batch.Draw(dot, pos.ToXna(), null, color.ToXna(MathF.Pow(1f - k, 1.3f) * m.Alpha), 0f, origin,
                    new XnaVector2(s * 2f / dot.Width, s * 2f / dot.Height), SpriteEffects.None, 0f);
            }
        }
        // 날아가는 불덩이 꼬리 불씨: 지나온 자리에서 생겨 살짝 떠오르며 흩어져 식음
        foreach (var b in _balls)
        {
            var bseed = (uint)(b.Seed * 1_000_000f);
            var last = (int)(b.Age / TrailStep);
            var first = Math.Max(0, last - (int)MathF.Ceiling(TrailLife / TrailStep));
            for (var i = first; i <= last; i++)
            {
                var te = b.Age - i * TrailStep;
                if (te < 0f || te >= TrailLife) continue;
                var key = StableHash.Of(bseed, (uint)i, 93u);
                float R(uint salt) => StableHash.ToUnit(StableHash.Of(key, salt));
                var side = new Vector2(R(1) - 0.5f, R(2) - 0.5f) * b.Radius * 0.9f;
                var drift = new Vector2((R(3) - 0.5f) * 40f, -(18f + 30f * R(4))) * te;
                var pos = b.Foot - b.Vel * te + side + drift - new Vector2(0f, b.Lift);
                // 포물선 투사체의 불티는 현재 접선 대신 실제로 지나온 자리에 남긴다.
                pos.Y += .5f * b.Gravity * te * te;
                var k = te / TrailLife;
                var color = Lerp(SparkHot, SparkCool, k);
                var s = 1.1f + 1.2f * R(5);
                batch.Draw(dot, pos.ToXna(), null, color.ToXna(MathF.Pow(1f - k, 1.4f) * b.Alpha * 0.9f), 0f, origin,
                    new XnaVector2(s * 2f / dot.Width, s * 2f / dot.Height), SpriteEffects.None, 0f);
            }
        }
        batch.End();
        // 연기: 가라앉을 무렵 어두운 덩이가 피어올라 퍼지며 옅어짐
        batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, null, world);
        foreach (var (_, (burst, start, quench)) in _active)
        {
            var age = time - start;
            var scale = burst.Radius / 30f;
            var bseed = (uint)(burst.Seed * 1_000_000f);
            for (var j = 0; j < Smokes; j++)
            {
                var key = StableHash.Of(bseed, (uint)j, 97u);
                float R(uint salt) => StableHash.ToUnit(StableHash.Of(key, salt));
                var t = age - (0.25f + 0.25f * R(1));
                if (t <= 0f || t >= SmokeLife) continue;
                var k = t / SmokeLife;
                var pos = burst.Foot + new Vector2((R(2) - 0.5f) * 40f * scale + (R(3) - 0.5f) * 30f * t, -(20f + 55f * t) * scale);
                var s = (12f + 26f * k) * scale;
                var a = 0.38f * MathF.Sin(MathF.PI * k) * (0.7f + 0.3f * R(4)) * (1f - quench) * Shade.Hero.Keep(pos) * Shade.Fallen.Keep(pos);
                batch.Draw(dot, pos.ToXna(), null, SmokeColor.ToXna(a), R(5) * MathF.Tau, origin,
                    new XnaVector2(s * 2f / dot.Width, s * 2f / dot.Height), SpriteEffects.None, 0f);
            }
        }
        batch.End();
    }

    private static Rgb Lerp(Rgb a, Rgb b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return new((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
    }

    // 반경과 분출 높이(터짐 반지름 단위). 첫 순간엔 공중에서 터지고, 용암이 퍼지면서 바닥으로 가라앉는다.
    private static XnaVector2 Eruption(float age)
    {
        var open = 1f - MathF.Pow(1f - Math.Clamp(age / 0.32f, 0f, 1f), 3f);
        var sink = Math.Clamp((age - 0.19f) / 0.63f, 0f, 1f);
        sink *= sink * (3f - 2f * sink);
        return new(0.39f + 0.82f * open + 0.23f * sink, (0.95f + 0.92f * open) * (1f - 0.90f * sink));
    }

    public void AddLights(WorldFrame frame, float time)
    {
        foreach (var (_, (burst, start, quench)) in _active)
        {
            var age = time - start;
            var cool = (age - LavaDelay) / LavaLife;
            if (cool > 0f && cool < 0.42f)
            {
                var heat = Math.Clamp(cool / 0.09f, 0f, 1f) * MathF.Pow(1f - cool / 0.42f, 1.7f);
                frame.ShortLights.Add(new PointLight(burst.Foot, burst.Radius * 2.65f,
                    Lerp(LavaLight, LavaPoolLight, cool * 2f), 0.39f * heat * (1f - quench), 6f));
            }
            var a = age / BurstLife;
            if (a <= 0f || a >= 1f) continue;
            var shape = Eruption(a);
            var intensity = 0.46f * shape.Y * Math.Clamp(a / 0.12f, 0f, 1f) * (1f - a);
            frame.ShortLights.Add(new PointLight(burst.Foot, burst.Radius * (1.9f + shape.X),
                Lerp(SparkMid, LavaPoolLight, a), intensity, shape.Y * burst.Radius * 0.48f));
        }
    }

    // 한 번 튄 용암은 포물선으로 날아가다가 바닥에 떨어져 납작하게 굳는다.
    private void DrawSpatter(SpriteBatch batch, Texture2D pixel, DepthStencilState? depth)
    {
        var origin = new XnaVector2(pixel.Width, pixel.Height) * 0.5f;
        _effect.CurrentTechnique = _effect.Techniques["Spatter"];
        foreach (var b in _bursts)
        {
            if (b.Kind != BurstKind.Fireball) continue;
            _effect.Parameters["FootY"]?.SetValue(b.Foot.Y);
            var seed = (uint)(b.Seed * 1_000_000f);
            for (uint k = 0; k < 17; k++)
            {
                float R(uint salt) => StableHash.ToUnit(StableHash.Of(seed, k, salt));
                var t = b.Age * BurstLife - R(0) * 0.095f;
                var flight = 0.31f + 0.38f * R(1);
                if (t <= 0f || t > flight + 0.21f) continue;
                var u = Math.Min(1f, t / flight);
                var angle = R(2) * MathF.Tau;
                var dir = new Vector2(MathF.Cos(angle), MathF.Sin(angle) * 0.5f);
                var travel = b.Radius * (0.8f + R(3) * 1.15f);
                var at = b.Foot + dir * (travel * u);
                var lift = b.Radius * (0.38f * (1f - u) + 16f * t * Math.Max(0f, flight - t));
                var vel = dir * (travel / flight) + Vector2.UnitY * b.Radius * (0.38f / flight + 16f * (2f * t - flight));
                var wide = b.Radius * (0.105f + R(4) * 0.19f);
                var landed = Math.Clamp((t - flight) / 0.05f, 0f, 1f);
                var length = wide * (1.1f + landed) + Math.Min(b.Radius * 0.54f, vel.Length() * 0.035f) * (1f - landed);
                var tilt = MathF.Atan2(vel.Y, vel.X);
                var flat = vel.X < 0f ? MathF.PI : 0f;
                var alpha = Math.Clamp((flight + 0.21f - t) / 0.17f, 0f, 1f);
                batch.Draw(pixel, new XnaVector2(at.X, at.Y - lift), null,
                    new Color((byte)(R(5) * 255f), (byte)(u * 255f), (byte)0, (byte)(alpha * 255f)),
                    tilt + (flat - tilt) * landed, origin,
                    new XnaVector2(length / pixel.Width, wide * (1f - 0.46f * landed) / pixel.Height), SpriteEffects.None,
                    depth is null ? 0f : Math.Clamp(at.Y / 4096f, 1e-5f, 1f));
            }
        }
    }

    private EffectParameterCollection Common(Matrix world, Int2 size, IsoMath? iso, Texture2D? ground, Vector2 camera, Vector2 viewSize, float time)
    {
        var p = _effect.Parameters;
        p["MatrixTransform"]?.SetValue(world * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1));
        p["Time"]?.SetValue(time);
        p["Depth3D"]?.SetValue(iso is null ? 0f : 1f);
        p["IsoN"]?.SetValue((float)(iso?.N ?? 1));
        p["IsoH16"]?.SetValue((iso?.H ?? 0) + 16f);
        p["Camera"]?.SetValue(camera.ToXna());
        p["ViewSize"]?.SetValue(viewSize.ToXna());
        Shade.Apply(p);
        p["Occlude"]?.SetValue(ground is null ? 0f : 1f);
        if (ground is not null) p["GroundTexture"]?.SetValue(ground);
        p["NoiseVolume"]?.SetValue(_noise);
        p["MoltenTexture"]?.SetValue(_molten);
        p["LashTexture"]?.SetValue(_lash);
        return p;
    }

    /// <summary>파이어볼 불덩이·터짐(7층에서 모은 뒤 — 표시 색 구간 안). 인자는 <see cref="Draw"/> 와 같다.</summary>
    /// <param name="scene">지금 그리는 대상(터진 자리 아지랑이 사본 — 없으면 아지랑이 없음).</param>
    public void DrawAir(SpriteBatch batch, Texture2D pixel, Texture2D dot, Matrix world, Int2 size, DepthStencilState? depth, IsoMath? iso,
                        Texture2D? ground, Vector2 camera, Vector2 viewSize, Vector2 heroFoot, float time, RenderTarget2D? scene = null)
    {
        // 진행 중인 터짐: 연기까지 끝났거나 시간이 거꾸로 가면(방 이동·새 판) 버림. 불길(셰이더)은 BurstLife 동안만
        _expired.Clear();
        foreach (var (key, (burst, start, _)) in _active)
        {
            var age = time - start;
            if (age >= ActiveLife || age < -1f) _expired.Add(key);
            else if (age >= 0f && age < BurstLife) _bursts.Add(burst with { Age = age / BurstLife });
        }
        foreach (var key in _expired) _active.Remove(key);
        DrawParticles(batch, dot, world, time);
        _haze.Clear();
        if (scene is not null)
            foreach (var (_, (burst, start, _)) in _active)
            {
                var t = time - start;
                if (t <= 0f || t >= HazeBurstLife) continue;
                var k = Math.Clamp(t / 0.08f, 0f, 1f) * (1f - Math.Clamp((t - 0.5f) / (HazeBurstLife - 0.5f), 0f, 1f));
                _haze.Add(new HazeItem(burst.Foot, burst.Radius * HazeBurstWidth, burst.Radius * HazeBurstHeight, burst.Seed, k));
            }
        if (scene is not null) _haze.AddRange(_extraHaze);
        if (_balls.Count == 0 && _bursts.Count == 0 && _haze.Count == 0) return;
        var p = Common(world, size, iso, ground, camera, viewSize, time);
        if (_bursts.Count > 0)
        {
            var eruption = _effect.Techniques["Burst"];
            var detonation = _effect.Techniques["Detonation"];
            p["HeroFoot"]?.SetValue(new XnaVector2(heroFoot.X, heroFoot.Y));
            batch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.LinearClamp, depth, RasterizerState.CullNone, _effect);
            foreach (var b in _bursts)
            {
                var compact = b.Kind != BurstKind.Fireball;
                _effect.CurrentTechnique = compact ? detonation : eruption;
                p["FootY"]?.SetValue(b.Foot.Y);
                p["Age"]?.SetValue(b.Age);
                if (!compact) p["Eruption"]?.SetValue(Eruption(b.Age));
                // 터지는 순간의 섬광은 두고, 뒤이어 남는 불과 재만 걷는다.
                var settle = Math.Clamp((b.Age - 0.06f) / 0.20f, 0f, 1f);
                p["ClearAmount"]?.SetValue(new XnaVector2(Shade.Hero.Amount, Shade.Fallen.Amount) * settle);
                // 반지름 단위의 폭·높이·발 위치를 각 셰이더의 광선 시작면과 맞춘다.
                var w = b.Radius * (compact ? 2.6f : 4.8f);
                var h = b.Radius * (compact ? 2.5f : 3.4f);
                batch.Draw(pixel, new XnaVector2(b.Foot.X - w * 0.5f, b.Foot.Y - b.Radius * (compact ? 1.85f : 2.45f)), null,
                    new Color((byte)(b.Seed * 255f), (byte)(b.Kind == BurstKind.Rain ? 0 : 255), (byte)0, (byte)255), 0f, XnaVector2.Zero,
                    new XnaVector2(w / pixel.Width, h / pixel.Height), SpriteEffects.None,
                    depth is null ? 0f : Math.Clamp(b.Foot.Y / 4096f, 1e-5f, 1f));
            }
            DrawSpatter(batch, pixel, depth);
            batch.End();
        }
        if (_balls.Count > 0)
        {
            var fireball = _effect.Techniques["Fireball"];
            var hydra = _effect.Techniques["Ball"];
            batch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.LinearClamp, depth, RasterizerState.CullNone, _effect);
            foreach (var b in _balls)
            {
                if (b.Alpha <= 0.01f) continue;
                _effect.CurrentTechnique = b.Fireball ? fireball : hydra;
                p["FootY"]?.SetValue(b.Foot.Y);
                // 두 기법 모두 앞에서 반지름 1.3배 지점이 머리 중심이다.
                var width = b.Fireball ? 6f : 4.2f;
                var travel = b.Fireball ? Math.Min(1f, b.Age * b.Vel.Length() / (b.Radius * (width - 1.3f))) : 1f;
                batch.Draw(pixel, new XnaVector2(b.Foot.X, b.Foot.Y - b.Lift), null,
                    new Color((byte)(b.Seed * 255f), (byte)(travel * 255f), (byte)0, (byte)(b.Alpha * 255f)), b.Angle,
                    new XnaVector2(pixel.Width * 1.3f / width, pixel.Height * 0.5f),
                    new XnaVector2(b.Radius * width / pixel.Width, b.Radius * 2.6f / pixel.Height), SpriteEffects.None,
                    depth is null ? 0f : Math.Clamp(b.Foot.Y / 4096f, 1e-5f, 1f));
            }
            batch.End();
        }
        if (_haze.Count > 0) DrawHaze(batch, pixel, scene!, p);
    }

    /// <summary>
    /// 타일 3D 값 잡음(<see cref="NoiseSize"/>³): R·G·B 에 격자 4·8·16 짜리 한 겹씩(경계에서 이어져 Wrap 으로 끝없이 흐름). 시뮬레이션 난수와 무관한 고정 해시.
    /// </summary>
    internal static Texture3D NoiseTexture(GraphicsDevice device)   // 입체 회오리(WindVolumeArt)도 같은 잡음을 씀(2026-12-04)
    {
        const int n = NoiseSize;
        var data = new Color[n * n * n];
        ReadOnlySpan<int> cells = [4, 8, 16];
        var values = new float[3][];
        for (var o = 0; o < 3; o++)
        {
            var c = cells[o];
            var lattice = new float[c * c * c];
            for (var i = 0; i < lattice.Length; i++) lattice[i] = StableHash.ToUnit(StableHash.Of((uint)i, (uint)(o + 1), 911u));
            var v = new float[n * n * n];
            for (var z = 0; z < n; z++)
            for (var y = 0; y < n; y++)
            for (var x = 0; x < n; x++)
            {
                float fx = x * c / (float)n, fy = y * c / (float)n, fz = z * c / (float)n;
                int x0 = (int)fx, y0 = (int)fy, z0 = (int)fz;
                float tx = S(fx - x0), ty = S(fy - y0), tz = S(fz - z0);
                int x1 = (x0 + 1) % c, y1 = (y0 + 1) % c, z1 = (z0 + 1) % c;
                float L(int a, int b, int d) => lattice[(d * c + b) * c + a];
                var a0 = Lerp(Lerp(L(x0, y0, z0), L(x1, y0, z0), tx), Lerp(L(x0, y1, z0), L(x1, y1, z0), tx), ty);
                var a1 = Lerp(Lerp(L(x0, y0, z1), L(x1, y0, z1), tx), Lerp(L(x0, y1, z1), L(x1, y1, z1), tx), ty);
                v[(z * n + y) * n + x] = Lerp(a0, a1, tz);
            }
            values[o] = v;
        }
        for (var i = 0; i < data.Length; i++)
            data[i] = new Color((byte)(values[0][i] * 255f), (byte)(values[1][i] * 255f), (byte)(values[2][i] * 255f), (byte)255);
        var texture = new Texture3D(device, n, n, n, false, SurfaceFormat.Color);
        texture.SetData(data);
        return texture;

        static float S(float t) => t * t * (3f - 2f * t);
        static float Lerp(float a, float b, float t) => a + (b - a) * t;
    }

    public void Dispose()
    {
        _effect.Dispose();
        _noise.Dispose();
        _molten.Dispose();
        _lash.Dispose();
        _hazeCopy?.Dispose();
    }
}
