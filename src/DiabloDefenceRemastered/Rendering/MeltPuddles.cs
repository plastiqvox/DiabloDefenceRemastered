using DiabloDefenceRemastered.Core.Art;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 녹은 얼음 물웅덩이(2026-12-01 사용자 "얼음 알갱이가 녹고 나면 픽셀 셰이더로 물웅덩이", "블리자드뿐 아니라 얼음 알갱이가 녹으면 모두",
/// "검은 얼룩 말고 투명한 물웅덩이 — 10초쯤 유지"·"조금 더 길게", "지나가면 피웅덩이처럼 물결").
/// 얼음 조각을 그리는 쪽이 조각이 녹을 무렵 <see cref="Add"/> 로 자리·크기를 넣는다 — 블리자드 결정 착지(<see cref="BlizzardArt"/>), 얼어 죽은 적의 깨진 조각(WorldRenderer.DrawShatter).
/// 웅덩이는 <see cref="GrowTime"/> 동안 번지고 <see cref="Life"/> 끝 <see cref="FadeTime"/> 동안 말라 사라진다.
/// 빛 곱한 뒤에 화면 사본을 떠서 <c>Puddle.fx</c> 가 그 바닥을 잔물결만큼 비틀어 비친다(투명한 물 — 굴절·빛 맺힘·물 테두리). 처음엔 빛 곱하기 앞에 짙은 색을 덮어 검은 얼룩 같았다.
/// 웅덩이마다 물 양을 반정밀 대상에 더한 뒤 문턱을 넘는 곳만 물로 그려 겹친 웅덩이가 한 덩이로 이어진다(따로 그리면 겹친 테두리가 그물처럼 보였다).
/// 걷는 주인공·적의 발이 웅덩이 안에서 움직이면 핏웅덩이(<see cref="BloodRipples"/>)와 같은 간격·수명으로 물결 고리를 만든다. 표시 전용 — 시간은 스테이지 초.
/// </summary>
public sealed class MeltPuddles : IDisposable
{
    public const int Capacity = 160;
    /// <summary>번지는 시간·전체 수명(처음 4.5 → 사용자 "10초 정도 유지" → "조금 더 길게" 15)·끝에 마르는 시간(초).</summary>
    public const float GrowTime = 0.7f, Life = 15f, FadeTime = 3.5f;
    /// <summary>굴절 세기(잔물결 기울기 1 = 월드 px).</summary>
    public const float RefractPx = 3f;
    /// <summary>발이 이 거리(웅덩이 −1..1 공간, 번진 크기 배) 안이어야 밟은 것.</summary>
    public const float StepInside = 0.75f;

    private readonly Effect _fx;
    private readonly GraphicsDevice _device;
    private readonly List<Puddle> _items = new(Capacity);
    private readonly XnaVector4[] _ripples = new XnaVector4[BloodRipples.PerPool];
    private RenderTarget2D? _copy, _field;
    private float _lastNow = -1f;

    private sealed class Puddle(ulong key, Vector2 pos, float born, float radius, byte seed)
    {
        public readonly ulong Key = key;
        public readonly Vector2 Pos = pos;
        public readonly float Born = born, Radius = radius;
        public readonly byte Seed = seed;
        public readonly XnaVector4[] Ripples = [new(0, 0, -1e4f, 0), new(0, 0, -1e4f, 0), new(0, 0, -1e4f, 0), new(0, 0, -1e4f, 0)];
        public int Next;
        public float LastRipple = -1e4f;
    }

    private MeltPuddles(GraphicsDevice device, Effect fx) => (_device, _fx) = (device, fx);

    public bool HasAny => _items.Count > 0;
    public Texture2D? WaterField { get; private set; }

    public static MeltPuddles? TryLoad(GraphicsDevice device, IAppLog log)
    {
        try
        {
            var fx = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "Puddle.mgfxo")));
            log.Info("PUDDLE shader=on");
            return new MeltPuddles(device, fx);
        }
        catch (Exception e)
        {
            log.Info($"PUDDLE shader=off reason=\"{e.GetType().Name}: {e.Message}\"");
            return null;
        }
    }

    /// <summary>
    /// 웅덩이 하나. <paramref name="key"/> 가 같으면 한 번만(프레임마다 불러도 됨), <paramref name="born"/> = 번지기 시작하는 스테이지 초,
    /// <paramref name="radius"/> = 가로 반지름(월드 px — 세로는 절반, 바닥 2:1). 가득 차면 가장 오래된 것을 밀어낸다.
    /// </summary>
    public void Add(ulong key, Vector2 pos, float born, float radius)
    {
        foreach (var p in _items) if (p.Key == key) return;
        if (_items.Count >= Capacity) _items.RemoveAt(0);
        _items.Add(new Puddle(key, pos, born, radius, (byte)(StableHash.Of((uint)key, (uint)(key >> 32)) & 0xFF)));
    }

    public void Clear()
    {
        _items.Clear();
        WaterField = null;
    }

    private static float Grow(float age)
    {
        var g = Math.Clamp(age / GrowTime, 0f, 1f);
        return 0.35f + 0.65f * (1f - (1f - g) * (1f - g));
    }

    private static float Strength(float age) => Math.Clamp((Life - age) / FadeTime, 0f, 1f) * Math.Clamp(age / 0.25f, 0f, 1f);

    private static float Extent(Puddle p, float age) => p.Radius * (0.85f + 0.15f * Strength(age));

    public bool Contains(Vector2 pos, float now)
    {
        foreach (var p in _items)
            if (Inside(p, pos, now, out _)) return true;
        return false;
    }

    // 발소리와 물결은 같은 경계를 쓰되 물결의 재생 간격은 발소리에 적용하지 않는다.
    private static bool Inside(Puddle p, Vector2 pos, float now, out Vector2 local)
    {
        local = default;
        var age = now - p.Born;
        if (age <= 0f || age >= Life) return false;
        var r = Extent(p, age);
        local = new Vector2((pos.X - p.Pos.X) / r, (pos.Y - p.Pos.Y) / (r * 0.5f));
        return local.Length() <= StepInside * Grow(age);
    }

    /// <summary>걷는 것 하나(이번 틱 자리·지난 틱 자리) — 웅덩이 안에서 움직이면 그 웅덩이에 물결(웅덩이마다 <see cref="BloodRipples.Interval"/> 초에 하나).</summary>
    public void Observe(float now, Vector2 pos, Vector2 prev)
    {
        if (_items.Count == 0 || Vector2.DistanceSquared(pos, prev) < BloodRipples.MinMove * BloodRipples.MinMove) return;
        foreach (var p in _items)
        {
            if (now - p.LastRipple < BloodRipples.Interval || !Inside(p, pos, now, out var local)) continue;
            var variation = StableHash.ToUnit(StableHash.Of(p.Seed, (uint)(now * World.TicksPerSecond)));
            p.Ripples[p.Next] = new XnaVector4(local.X, local.Y, now, variation);
            p.Next = (p.Next + 1) % p.Ripples.Length;
            p.LastRipple = now;
        }
    }

    /// <summary>
    /// 빛 곱한 뒤(7층) 그린다 — <paramref name="world"/>(지금 그리는 대상)의 사본을 떠 바닥을 비친다. <paramref name="now"/> = 스테이지 초(보간 포함).
    /// <paramref name="ground"/> = 바닥 y 버퍼(없으면 안 가림). 시간이 거꾸로 가면(방 이동·새 판) 비운다.
    /// </summary>
    public void Draw(SpriteBatch batch, Texture2D pixel, RenderTarget2D world, Matrix toTarget, Texture2D? ground, Vector2 camera, Vector2 viewSize, float now)
    {
        WaterField = null;
        if (now < _lastNow - 0.5f) _items.Clear();
        _lastNow = now;
        _items.RemoveAll(p => now - p.Born > Life);
        if (_items.Count == 0) return;
        var any = false;
        foreach (var p in _items) if (now > p.Born) { any = true; break; }
        if (!any) return;

        // 화면 사본(빛 곱한 바닥·유닛·벽 — 굴절해 비칠 것)
        if (_copy is null || _copy.Width != world.Width || _copy.Height != world.Height)
        {
            _copy?.Dispose();
            _copy = new RenderTarget2D(_device, world.Width, world.Height, false, world.Format, DepthFormat.None, 0, RenderTargetUsage.DiscardContents);
        }
        var full = new Microsoft.Xna.Framework.Rectangle(0, 0, world.Width, world.Height);
        _device.SetRenderTarget(_copy);
        batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.PointClamp);
        batch.Draw(world, full, Color.White);
        batch.End();
        _device.SetRenderTarget(world);

        // ① 물 양(반정밀, 더하기): 웅덩이마다 물 양·밟기 물결 — 겹친 웅덩이는 합쳐져 한 덩이
        int fw = Math.Max(1, world.Width / 2), fh = Math.Max(1, world.Height / 2);
        if (_field is null || _field.Width != fw || _field.Height != fh)
        {
            _field?.Dispose();
            _field = new RenderTarget2D(_device, fw, fh, false, SurfaceFormat.HalfVector4, DepthFormat.None, 0, RenderTargetUsage.DiscardContents);
        }
        var prm = _fx.Parameters;
        prm["MatrixTransform"]?.SetValue(toTarget * Matrix.CreateOrthographicOffCenter(0, world.Width, world.Height, 0, 0, -1));
        prm["Time"]?.SetValue(now);
        _device.SetRenderTarget(_field);
        _device.Clear(Color.Transparent);
        _fx.CurrentTechnique = _fx.Techniques["Field"];
        batch.Begin(SpriteSortMode.Immediate, FieldAdd, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone, _fx);
        float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
        foreach (var p in _items)
        {
            var age = now - p.Born;
            if (age <= 0f) continue;
            var strength = Strength(age);
            if (strength <= 0.01f) continue;
            var r = Extent(p, age);
            for (var k = 0; k < _ripples.Length; k++) _ripples[k] = p.Ripples[k];
            prm["Ripples"]?.SetValue(_ripples);
            var rect = new Microsoft.Xna.Framework.Rectangle((int)MathF.Floor(p.Pos.X - r), (int)MathF.Floor(p.Pos.Y - r * 0.5f), (int)MathF.Ceiling(2f * r), (int)MathF.Ceiling(r));
            batch.Draw(pixel, rect, new Color(p.Seed, (byte)(Grow(age) * 255f), (byte)0, (byte)(strength * 255f)));
            (x0, y0, x1, y1) = (MathF.Min(x0, rect.Left), MathF.Min(y0, rect.Top), MathF.Max(x1, rect.Right), MathF.Max(y1, rect.Bottom));
        }
        batch.End();
        _device.SetRenderTarget(world);
        if (x1 <= x0) return;
        WaterField = _field;

        // ② 물: 웅덩이들을 덮는 사각형 하나 — 물 양이 문턱을 넘는 곳만, 사본을 굴절해 비춤
        prm["Camera"]?.SetValue(camera.ToXna());
        prm["ViewSize"]?.SetValue(viewSize.ToXna());
        prm["Occlude"]?.SetValue(ground is null ? 0f : 1f);
        if (ground is not null) prm["GroundTexture"]?.SetValue(ground);
        prm["SceneTexture"]?.SetValue(_copy);
        prm["FieldTexture"]?.SetValue(_field);
        prm["FieldTexel"]?.SetValue(new XnaVector2(1f / fw, 1f / fh));
        prm["RefractUv"]?.SetValue(new XnaVector2(RefractPx / viewSize.X, RefractPx / viewSize.Y));
        _fx.CurrentTechnique = _fx.Techniques["Water"];
        batch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone, _fx);
        batch.Draw(pixel, new Microsoft.Xna.Framework.Rectangle((int)x0, (int)y0, (int)(x1 - x0), (int)(y1 - y0)), Color.White);
        batch.End();
    }

    private static readonly BlendState FieldAdd = new()
    {
        Name = "PuddleField",
        ColorBlendFunction = BlendFunction.Add, ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One,
        AlphaBlendFunction = BlendFunction.Add, AlphaSourceBlend = Blend.One, AlphaDestinationBlend = Blend.One,
    };

    public void Dispose()
    {
        _fx.Dispose();
        _copy?.Dispose();
        _field?.Dispose();
    }
}
