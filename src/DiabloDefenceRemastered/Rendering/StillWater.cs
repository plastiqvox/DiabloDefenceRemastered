using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using Rectangle = Microsoft.Xna.Framework.Rectangle;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 바깥 방의 고인 물(<c>StillWater.fx</c>). 하늘 자료의 <see cref="RoomSky.WaterSheet"/> 가 웅덩이마다의 깊이와 물낯에 비치는 숲을 준다.
/// 빛을 곱한 월드의 사본을 비틀어 바닥을 비추고, 숲과 서 있는 것과 등불을 되비춘다. 디딘 발과 가지에서 떨어진 물방울은 고리로 번진다.
/// 표시 전용이며 시간은 스테이지 초다.
/// </summary>
public sealed class StillWater : IDisposable
{
    /// <summary>바닥 한 칸의 화면 폭·높이와 높이 한 칸(월드 px).</summary>
    private const float Wide = 45.2548f, Tall = 22.6274f, Rise = 39.1918f;
    private const int Slots = 8;
    /// <summary>물결 고리의 수명(초)과 퍼지는 빠르기(칸/초).</summary>
    private const float RingLife = 1.7f, RingSpeed = 0.95f;
    /// <summary>한 웅덩이에 발 물결이 잇따라 생기는 가장 짧은 사이(초).</summary>
    private const float StepGap = 0.15f;
    /// <summary>반사를 찾아 물 위로 훑는 높이(월드 px). 셰이더의 REFLECT_STEPS 와 맞춘다.</summary>
    private const int ReflectReach = 256;

    private readonly record struct Ring(Vector2 At, float Born, float Power);

    /// <summary>물에 뜬 낙엽 한 장: 자리(월드 px), 반지름(칸), 잎마다 다른 값.</summary>
    private readonly record struct Leaf(Vector2 At, float Size, float Turn, float Seed);

    private sealed class Pool(Vector2 at, Rectangle cut, Vector2 size, uint seed)
    {
        public readonly Vector2 At = at, Size = size;
        public readonly Rectangle Cut = cut;
        public readonly uint Seed = seed;
        public readonly Ring[] Rings = new Ring[Slots];
        public readonly List<Leaf> Leaves = [];
        public int Next, Drops;
        public float Stepped = -1e4f, NextDrop = float.NaN;
    }

    private readonly Effect _fx;
    private readonly Texture2D _dot;
    private readonly List<Pool> _pools = [];
    private RoomSky.WaterSheet? _sheet;
    private float _last = -1f;
    /// <summary>이번 화면에서 가지의 물방울이 만든 파문. 발걸음 물결은 제외한다.</summary>
    public Vector2? Drop { get; private set; }
    private readonly XnaVector4[] _a = new XnaVector4[2], _b = new XnaVector4[2], _c = new XnaVector4[2], _d = new XnaVector4[2], _e = new XnaVector4[2], _f = new XnaVector4[2], _g = new XnaVector4[2];

    private StillWater(GraphicsDevice device, Effect fx)
    {
        _fx = fx;
        _dot = new Texture2D(device, 1, 1);
        _dot.SetData([Color.White]);
    }

    public static StillWater? TryLoad(GraphicsDevice device, IAppLog log)
    {
        try
        {
            return new StillWater(device, new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "StillWater.mgfxo"))));
        }
        catch (Exception e)
        {
            log.Info($"STILLWATER shader=off reason=\"{e.GetType().Name}: {e.Message}\"");
            return null;
        }
    }

    /// <summary>이 방의 웅덩이들. 물이 없는 방이면 비운다.</summary>
    public void Attach(RoomMesh? room, IsoMath iso)
    {
        if (ReferenceEquals(_sheet, room?.Sky?.Water)) return;
        _sheet = room?.Sky?.Water;
        _pools.Clear();
        _last = -1f;
        if (_sheet is not { } sheet) return;
        foreach (var (at, cut) in sheet.Pools)
            _pools.Add(new Pool(new(32f * iso.N + 32f * (at.X - at.Y), iso.H + 16f + 16f * (at.X + at.Y)), cut,
                new(cut.Width * sheet.Texel * Wide, cut.Height * sheet.Texel * Tall), (uint)_pools.Count));
        foreach (var pool in _pools) Strew(pool);
    }

    /// <summary>낙엽을 띄운다. 물에 뜬 잎은 바람에 밀려 물가에 모인다.</summary>
    private void Strew(Pool p)
    {
        float Roll(uint k, uint n) => StableHash.ToUnit(StableHash.Of(p.Seed, k, n));
        var want = 4 + (int)(5f * Roll(0x71u, 0u));
        for (var k = 0u; k < 90u && p.Leaves.Count < want; k++)
        {
            var (u, v) = (Roll(k, 11u), Roll(k, 12u));
            var depth = _sheet!.DepthAt(p.Cut.X + (int)(u * p.Cut.Width), p.Cut.Y + (int)(v * p.Cut.Height));
            if (depth < 0.006f || Roll(k, 13u) > (depth < 0.035f ? 0.9f : 0.12f)) continue;
            p.Leaves.Add(new Leaf(p.At + new Vector2(u * p.Size.X, v * p.Size.Y), 0.048f + 0.030f * Roll(k, 14u), Roll(k, 15u), Roll(k, 16u)));
        }
    }

    /// <summary>이 자리의 물 깊이(칸). 물 밖이면 0.</summary>
    public float DepthAt(Vector2 pos) => Find(pos, out _);

    private float Find(Vector2 pos, out Pool? pool)
    {
        foreach (var p in _pools)
        {
            var (u, v) = ((pos.X - p.At.X) / p.Size.X, (pos.Y - p.At.Y) / p.Size.Y);
            if (u is < 0f or >= 1f || v is < 0f or >= 1f) continue;
            var depth = _sheet!.DepthAt(p.Cut.X + (int)(u * p.Cut.Width), p.Cut.Y + (int)(v * p.Cut.Height));
            if (depth <= 0f) continue;
            pool = p;
            return depth;
        }
        pool = null;
        return 0f;
    }

    /// <summary>걷는 것 하나(이번 틱 자리·지난 틱 자리). 물속에서 움직이면 물결을 남긴다.</summary>
    public void Observe(float now, Vector2 pos, Vector2 prev)
    {
        if (_pools.Count == 0 || Vector2.DistanceSquared(pos, prev) < 0.04f) return;
        if (Find(pos, out var pool) <= 0f || now - pool!.Stepped < StepGap) return;
        pool.Stepped = now;
        Put(pool, new Ring(pos, now, 1f));
    }

    private static void Put(Pool pool, Ring ring)
    {
        pool.Rings[pool.Next] = ring;
        pool.Next = (pool.Next + 1) % Slots;
    }

    /// <summary>
    /// 빛을 곱한 <paramref name="world"/> 에 그린다. <paramref name="ground"/> = 바닥 y 버퍼, <paramref name="light"/> = 빛 지도, <paramref name="lights"/> = 이번 프레임의 점 빛.
    /// </summary>
    public void Draw(SpriteBatch batch, HdrScene hdr, RenderTarget2D world, Matrix toTarget, RoomMesh room, IsoMath iso, Texture2D ground, Texture2D light,
                     ReadOnlySpan<PointLight> lights, float flatHeight, Vector2 camera, Vector2 viewSize, float now)
    {
        Drop = null;
        if (_sheet is not { } sheet || room.Sky is not { } sky) return;
        if (now < _last - 0.5f)
            foreach (var pool in _pools)
            {
                Array.Clear(pool.Rings);
                (pool.NextDrop, pool.Stepped) = (float.NaN, -1e4f);
            }
        _last = now;
        var view = new RectF(camera.X, camera.Y, camera.X + viewSize.X, camera.Y + viewSize.Y);
        float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
        foreach (var p in _pools)
        {
            if (!Seen(p, view)) continue;
            Drip(p, now);
            (x0, y0, x1, y1) = (MathF.Min(x0, p.At.X), MathF.Min(y0, p.At.Y), MathF.Max(x1, p.At.X + p.Size.X), MathF.Max(y1, p.At.Y + p.Size.Y));
        }
        if (x1 <= x0) return;

        var scale = world.Width / viewSize.X;
        var area = Rectangle.Intersect(new Rectangle(0, 0, world.Width, world.Height),
            new Rectangle((int)((x0 - camera.X - 16f) * scale), (int)((y0 - camera.Y - ReflectReach) * scale), (int)((x1 - x0 + 32f) * scale), (int)((y1 - y0 + ReflectReach + 16f) * scale)));
        if (area.Width <= 0 || area.Height <= 0) return;
        var copy = hdr.Copy.Take(batch, world, area);

        var fx = _fx.Parameters;
        fx["MatrixTransform"]?.SetValue(toTarget * Matrix.CreateOrthographicOffCenter(0, world.Width, world.Height, 0, 0, -1));
        fx["Camera"]?.SetValue(camera.ToXna());
        fx["ViewSize"]?.SetValue(viewSize.ToXna());
        fx["Iso"]?.SetValue(new XnaVector3(32f * iso.N, iso.H + 16f, (iso.N - 1) * 0.5f));
        fx["Time"]?.SetValue(now);
        fx["Deep"]?.SetValue(sheet.Step);
        fx["Texel"]?.SetValue(new XnaVector2(1f / sheet.Map.Width, 1f / sheet.Map.Height));
        fx["Pitch"]?.SetValue(sheet.Texel);
        fx["Afar"]?.SetValue(sheet.Afar);
        fx["Fill"]?.SetValue(sky.Fill);
        fx["Span"]?.SetValue(sky.Span);
        fx["SceneTexture"]?.SetValue(copy);
        fx["GroundTexture"]?.SetValue(ground);
        fx["LightTexture"]?.SetValue(light);
        fx["SoilTexture"]?.SetValue(room.Soil);
        fx["MaskTexture"]?.SetValue(sky.Mask);
        _fx.CurrentTechnique = _fx.Techniques["Water"];
        // 고리와 빛은 웅덩이마다 다르다. Immediate 는 그릴 때마다 효과를 다시 적용한다
        batch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, _fx);
        foreach (var p in _pools)
        {
            if (!Seen(p, view)) continue;
            SetRings(p, now);
            SetLamps(p, lights, flatHeight);
            fx["Frame"]?.SetValue(new XnaVector4((p.Cut.X + 0.5f) / sheet.Map.Width, (p.Cut.Y + 0.5f) / sheet.Map.Height,
                (p.Cut.Right - 0.5f) / sheet.Map.Width, (p.Cut.Bottom - 0.5f) / sheet.Map.Height));
            batch.Draw(sheet.Map, p.At.ToXna(), p.Cut, Color.White, 0f, XnaVector2.Zero, new XnaVector2(p.Size.X / p.Cut.Width, p.Size.Y / p.Cut.Height), SpriteEffects.None, 0f);
        }
        batch.End();

        _fx.CurrentTechnique = _fx.Techniques["Leaf"];
        batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, _fx);
        foreach (var p in _pools)
        {
            if (!Seen(p, view)) continue;
            foreach (var l in p.Leaves)
            {
                // 잔물결을 타고 아주 천천히 떠다니며 돈다
                var (a, b) = (l.Seed * 40f + now * 0.21f, l.Seed * 71f + now * 0.17f);
                var at = l.At + new Vector2(MathF.Sin(a) * 1.6f, MathF.Cos(b) * 0.8f);
                var turn = l.Turn + 0.05f * MathF.Sin(b * 0.8f);
                batch.Draw(_dot, at.ToXna(), null, new Color((byte)((turn - MathF.Floor(turn)) * 255f), (byte)(l.Seed * 255f), (byte)0, (byte)255), 0f, new XnaVector2(0.5f), new XnaVector2(2.4f * l.Size * Wide, 2.4f * l.Size * Tall), SpriteEffects.None, 0f);
            }
        }
        batch.End();
    }

    private static bool Seen(Pool p, RectF view) => p.At.X < view.X1 && p.At.X + p.Size.X > view.X0 && p.At.Y < view.Y1 && p.At.Y + p.Size.Y > view.Y0;

    /// <summary>젖은 가지에서 이따금 물방울이 떨어진다.</summary>
    private void Drip(Pool p, float now)
    {
        if (float.IsNaN(p.NextDrop)) p.NextDrop = now + 2.5f * StableHash.ToUnit(StableHash.Of(p.Seed, 0x51u));
        if (now < p.NextDrop) return;
        var h = StableHash.Of(p.Seed, (uint)++p.Drops);
        p.NextDrop = now + 1.1f + 3.6f * StableHash.ToUnit(h);
        for (var t = 0u; t < 6u; t++)
        {
            var (u, v) = (StableHash.ToUnit(StableHash.Of(h, t, 1u)), StableHash.ToUnit(StableHash.Of(h, t, 2u)));
            if (_sheet!.DepthAt(p.Cut.X + (int)(u * p.Cut.Width), p.Cut.Y + (int)(v * p.Cut.Height)) < 0.012f) continue;
            var at = p.At + new Vector2(u * p.Size.X, v * p.Size.Y);
            Put(p, new Ring(at, now, 0.34f + 0.30f * StableHash.ToUnit(StableHash.Of(h, 3u))));
            Drop = at;
            return;
        }
    }

    private void SetRings(Pool p, float now)
    {
        for (var i = 0; i < Slots; i++)
        {
            var r = p.Rings[i];
            var age = now - r.Born;
            var on = r.Power > 0f && age is >= 0f and < RingLife;
            var life = on ? 1f - age / RingLife : 0f;
            Lane(_a, i, r.At.X / Wide);
            Lane(_b, i, r.At.Y / Tall);
            Lane(_c, i, age * RingSpeed);
            Lane(_d, i, 1f / (0.055f + 0.075f * MathF.Max(0f, age)));
            Lane(_e, i, on ? 0.34f * r.Power * life * life * MathF.Min(1f, age * 14f) / (1f + 1.6f * age) : 0f);
        }
        var fx = _fx.Parameters;
        fx["RingX"]?.SetValue(_a);
        fx["RingY"]?.SetValue(_b);
        fx["RingFront"]?.SetValue(_c);
        fx["RingTight"]?.SetValue(_d);
        fx["RingPower"]?.SetValue(_e);
    }

    /// <summary>이 웅덩이에 비칠 빛 여덟. 카메라가 30° 로 내려다보므로 높이 h 의 빛은 바닥 자리에서 화면 아래로 h 만큼 내려온 곳에 비친다.</summary>
    private void SetLamps(Pool p, ReadOnlySpan<PointLight> lights, float flatHeight)
    {
        Span<int> best = stackalloc int[Slots];
        Span<float> score = stackalloc float[Slots];
        score.Clear();
        for (var i = 0; i < lights.Length; i++)
        {
            ref readonly var l = ref lights[i];
            var h = l.Height > 0f ? l.Height : flatHeight;
            var dx = MathF.Max(0f, MathF.Max(p.At.X - l.Pos.X, l.Pos.X - p.At.X - p.Size.X));
            var dy = MathF.Max(0f, MathF.Max(p.At.Y - l.Pos.Y - h, l.Pos.Y + h - p.At.Y - p.Size.Y)) * 2f;
            var s = l.Intensity * MathF.Exp(-(dx * dx + dy * dy) / 16000f);
            if (s <= score[Slots - 1] || s < 0.004f) continue;
            var k = Slots - 1;
            for (; k > 0 && score[k - 1] < s; k--) (score[k], best[k]) = (score[k - 1], best[k - 1]);
            (score[k], best[k]) = (s, i);
        }
        for (var i = 0; i < Slots; i++)
        {
            var l = score[i] > 0f ? lights[best[i]] : default;
            var h = l.Height > 0f ? l.Height : flatHeight;
            Lane(_a, i, l.Pos.X / Wide);
            Lane(_b, i, l.Pos.Y / Tall);
            Lane(_c, i, h / Rise);
            Lane(_d, i, l.Radius > 0f ? Wide / l.Radius : 1e3f);
            var k = 2.6f * l.Intensity / 255f;
            Lane(_e, i, l.Color.R * k);
            Lane(_f, i, l.Color.G * k);
            Lane(_g, i, l.Color.B * k);
        }
        var fx = _fx.Parameters;
        fx["LampX"]?.SetValue(_a);
        fx["LampY"]?.SetValue(_b);
        fx["LampZ"]?.SetValue(_c);
        fx["LampNear"]?.SetValue(_d);
        fx["LampRed"]?.SetValue(_e);
        fx["LampGreen"]?.SetValue(_f);
        fx["LampBlue"]?.SetValue(_g);
    }

    private static void Lane(XnaVector4[] v, int i, float value)
    {
        ref var q = ref v[i >> 2];
        switch (i & 3)
        {
            case 0: q.X = value; break;
            case 1: q.Y = value; break;
            case 2: q.Z = value; break;
            default: q.W = value; break;
        }
    }

    public void Dispose()
    {
        _fx.Dispose();
        _dot.Dispose();
    }
}
