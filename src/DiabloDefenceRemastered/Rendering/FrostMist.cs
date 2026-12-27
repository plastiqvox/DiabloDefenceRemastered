using DiabloDefenceRemastered.Core.Sim.Projectiles;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using Rectangle = Microsoft.Xna.Framework.Rectangle;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 냉기 김(2026-11-29 사용자 "빙결 마법 궤적 주변에 김이 나도록 — 잔상이 광원보다 김이 나게"). 빛이 아니라 반투명 구름 덩이(알파 혼합)로 그린다.
/// <list type="bullet">
/// <item>원천(정의의 <c>light.fx: "frost"</c>): 날아가는 탄은 지나간 길을 따라 <see cref="TrailSpacing"/> 마다 한 덩이, 생긴 이펙트는 둘레로 퍼지는 고리,
/// 냉기 장판(블리자드 등)은 범위 안에서 계속 피어오름.
/// 아이스 블라스트·글레이셜 스파이크의 폭발과 프로스트 노바는 바닥에 깔리는 안개(<see cref="ColdFog"/>)가 맡는다(2026-12-24).</item>
/// <item>덩이: 생긴 자리에서 천천히 밀려나며 부풀고(× <see cref="Grow"/>), 찬 공기라 바닥으로 가라앉으며 흐려진다. 자리는 생긴 때(스테이지 시간)의 함수라 멈추면 멈춘다.
/// 새 덩이는 스테이지 틱이 넘어갈 때만 낸다(일시정지 중엔 안 생김).</item>
/// <item>그림은 미리 만든 김 무늬 <see cref="Variants"/> 장(한쪽으로 흐르는 결 × 타원 감쇠)을 겹친다. 탄 꼬리는 나는 쪽으로 늘이고 돌리지 않아 동그란 점이 줄지어 보이지 않는다(2026-12-24).</item>
/// </list>
/// 빛 곱하기 뒤에 회청색 반투명(<see cref="MistColor"/>)으로 그려 어둠 속에서도 보이되 블룸 문턱(0.62) 아래라 스스로 빛나 보이지 않는다
/// (곱하기 앞에 그리면 빙결 탄 빛 반경 밖인 꼬리 대부분이 어두워 보이지 않았다).
/// 그리기 전용 — 시뮬레이션과 무관(자체 난수).
/// </summary>
public sealed class FrostMist : IDisposable
{
    /// <summary>덩이 수 상한.</summary>
    public const int Capacity = 1400;
    /// <summary>탄 꼬리 간격(월드 px)·덩이 수명(초)·처음 크기(월드 px)·부푸는 배율·최대 알파.</summary>
    public const float TrailSpacing = 7f, TrailLife = 0.85f, TrailSize = 20f, Grow = 2.2f, TrailAlpha = 0.27f;
    /// <summary>탄 꼬리 덩이의 길이 배율.</summary>
    public const float TrailStretch = 2.6f;
    /// <summary>폭발 고리(반경 비례 수, 수명·알파), 장판(틱마다 낼 확률 — 반경 100 기준).</summary>
    public const float BurstLife = 1.4f, BurstAlpha = 0.5f, HazardChance = 0.55f, HazardLife = 1.8f, HazardAlpha = 0.35f;
    public const int Variants = 4, TextureSize = 64, WispSize = 128;
    /// <summary>시전 중 양옆으로 흘러내리는 김: 차가운 하늘색 몸에 서늘한 푸른빛을 한 겹 더한다(가산 — 블룸 문턱 아래).</summary>
    public static readonly Rgb CastFogColor = new(146, 196, 220), CastGlowColor = new(55, 130, 165);
    /// <summary>김 색(회청색 — 흰색이면 겹친 자리가 블룸을 받아 빛났다).</summary>
    public static readonly Rgb MistColor = new(146, 178, 198);

    private struct Puff
    {
        public Vector2 Ground, Drift;
        public float Height, Sink, Born, Life, Size, Spin, Rot, Alpha;
        public int Tex;
        public Rgb Color;
        /// <summary>세로 납작함(가로 대비)·가산 푸른빛 세기(0 = 없음)·길이 배율.</summary>
        public float Squash, Glow, Stretch;
    }

    private readonly Puff[] _puffs = new Puff[Capacity];
    private int _count, _next;
    private readonly Dictionary<EntityId, Vector2> _last = [];
    private readonly HashSet<EntityId> _seen = [];
    private readonly Texture2D[] _tex;
    private readonly Random _rng = new(0x3157);   // 그리기 전용 — 시뮬레이션 씨앗과 무관
    private int _lastTick = -1, _fxTick = -1;

    public FrostMist(GraphicsDevice device)
    {
        _tex = new Texture2D[Variants];
        for (var v = 0; v < Variants; v++) _tex[v] = WispTexture(device, 101 + v * 37);
    }

    public int Count => _count;

    private float U() => (float)_rng.NextDouble();

    /// <summary>스테이지 틱이 넘어갔으면 원천마다 새 덩이를 낸다. 틱이 거꾸로 가면(새 월드) 모두 비운다.</summary>
    public void Update(World world, ReadOnlySpan<ActiveFx> effects, int stageTick)
    {
        if (stageTick < _lastTick)
        {
            _count = _next = 0;
            _last.Clear();
            _fxTick = -1;
        }
        if (stageTick == _lastTick) return;
        var steps = _lastTick < 0 ? 1 : Math.Clamp(stageTick - _lastTick, 1, 4);
        _lastTick = stageTick;
        var now = stageTick * World.Dt;

        // 시전 중 양옆에서 차가운 김이 흘러내린다. 틱마다 한 번만 생성해 멈춘 화면에서는 쌓이지 않는다.
        if (world.Hero is { Dead: false, SpellCast: > 0f, SpellCastTotal: > 0f } hero && Particles.CastElement(hero) == Element.Cold)
        {
            var charge = 1f - hero.SpellCast / hero.SpellCastTotal;
            for (var t = stageTick - steps + 1; t <= stageTick; t++)
            {
                if (t % 2 != 0) continue;
                var side = t % 4 == 0 ? 1f : -1f;
                var at = hero.Pos + new Vector2(side * (10f + 9f * U()), 6f * U());
                Spawn(at, 7f + charge * (12f + 19f * U()), new Vector2(side * 18f, 4f), t * World.Dt,
                      0.42f, 29f + 10f * U(), 0.5f, CastFogColor, glow: 0.36f);
            }
        }

        // 탄: 지난 자리 → 지금 자리 사이에 간격마다
        _seen.Clear();
        foreach (var p in world.Projectiles.Items)
        {
            if (p.Removed || p.Motion == MotionKind.HoverBolt || p.Def.Light is not { Fx: LightFx.Frost } light) continue;
            if (NovaWave.IsTarget(p)) continue;
            _seen.Add(p.Id);
            var size = MathF.Max(TrailSize, p.Def.Radius * 1.6f);
            if (_last.TryGetValue(p.Id, out var prev))
            {
                var d = p.Pos - prev;
                // 오브가 흩뿌리는 조각은 수가 많아 짧고 옅게 — 그대로 두면 방사형 줄무늬가 화면을 덮는다
                var splinter = p.Def.Id == "pj_frozen_bolt";
                var n = Math.Clamp((int)(d.Length() / (splinter ? 2f * TrailSpacing : TrailSpacing)), 1, 8);
                for (var i = 0; i < n; i++)
                {
                    var at = prev + d * ((i + U()) / n);
                    var side = new Vector2(-d.Y, d.X);
                    side = side.LengthSquared() > 1e-4f ? Vector2.Normalize(side) : Vector2.UnitX;
                    var height = p.BoltDelay > 0f ? IceCrystalArt.BoltHeight(p, p.Age)
                        : p.Motion == MotionKind.IceLob ? IceCrystalArt.LobHeight(p, p.Age) : light.Height;
                    Spawn(at + side * ((U() * 2f - 1f) * size * 0.35f), height * (0.78f + 0.32f * U()),
                          side * ((U() * 2f - 1f) * 10f) - Vector2.Normalize(d.LengthSquared() > 1e-4f ? d : Vector2.UnitX) * 6f,
                          now, TrailLife * (splinter ? 0.5f : 1f) * (0.75f + 0.5f * U()), size * (splinter ? 0.55f : 1f) * (0.6f + 0.6f * U()),
                          TrailAlpha * (splinter ? 0.5f : 1f), squash: 0.62f, along: d);
                }
            }
            _last[p.Id] = p.Pos;
        }
        if (_last.Count > _seen.Count)
            foreach (var id in _last.Keys.Where(k => !_seen.Contains(k)).ToList()) _last.Remove(id);

        // 생긴 이펙트: 둘레로 퍼지는 고리 한 번
        var maxTick = _fxTick;
        foreach (var fx in effects)
        {
            var ev = fx.Event;
            if (ev.Tick <= _fxTick) continue;
            maxTick = Math.Max(maxTick, ev.Tick);
            if (ev.Def.Light is not { Fx: LightFx.Frost } || ev.Def.Id is "fx_glacial_explode" or FrostBlade.BurstId || ev.Def.Procedural == FrostNovaArt.Impact) continue;
            var radius = ev.Radius > 0f ? ev.Radius : 48f * fx.Scale;
            var n = ev.ProjectileId == "pj_frozen_bolt" ? 3 : Math.Clamp(10 + (int)(radius / 6f), 10, 40);
            for (var i = 0; i < n; i++)
            {
                var a = (i + U() * 0.7f) / n * MathF.Tau;
                var dir = new Vector2(MathF.Cos(a), MathF.Sin(a) * 0.5f);
                var r = radius * (0.2f + 0.6f * U());
                Spawn(ev.Pos + dir * r, 8f + 22f * U(), dir * (radius * 0.6f * (0.5f + 0.5f * U())), now,
                      BurstLife * (0.7f + 0.5f * U()), MathF.Max(TrailSize, radius * 0.35f) * (0.7f + 0.6f * U()), BurstAlpha);
            }
        }
        _fxTick = maxTick;

        // 냉기 장판: 범위 안 아무 자리에서 낮게 피어오름
        foreach (var hz in world.Hazards.Items)
        {
            if (hz.Removed || hz.Effect?.Light is not { Fx: LightFx.Frost }) continue;
            var chance = HazardChance * steps * Math.Clamp(hz.Radius / 100f, 0.3f, 2.5f);
            for (; chance > 0f; chance -= 1f)
            {
                if (U() > chance) continue;
                var a = U() * MathF.Tau;
                var r = MathF.Sqrt(U()) * hz.Radius;
                var dir = new Vector2(MathF.Cos(a), MathF.Sin(a) * 0.5f);
                Spawn(hz.Pos + dir * r, 4f + 10f * U(), dir * 8f, now, HazardLife * (0.7f + 0.5f * U()), TrailSize * (1.2f + 0.8f * U()), HazardAlpha);
            }
        }
    }

    /// <summary>바깥 원천이 덩이 하나를 넣는다(2026-12-01 블리자드 원화 조각 — <see cref="BlizzardArt.EmitMist"/>). 인자는 <see cref="Spawn"/> 와 같다.</summary>
    public void Emit(Vector2 ground, float height, Vector2 drift, float born, float life, float size, float alpha, Vector2 along = default) =>
        Spawn(ground, height, drift, born, life, size, alpha, squash: along == default ? 0.75f : 0.62f, along: along);

    private void Spawn(Vector2 ground, float height, Vector2 drift, float born, float life, float size, float alpha, Rgb? color = null,
                       float squash = 0.75f, float glow = 0f, Vector2 along = default)
    {
        var streak = along.LengthSquared() > 1e-4f;   // 화면에서 흐르는 쪽 — 있으면 그쪽으로 늘이고 돌리지 않는다
        ref var p = ref _puffs[_next];
        p = new Puff
        {
            Ground = ground, Drift = drift, Height = height, Sink = height * (0.5f + 0.4f * U()), Born = born, Life = life, Size = size,
            Spin = streak ? 0f : (U() * 2f - 1f) * 0.6f, Rot = streak ? MathF.Atan2(along.Y, along.X) + (U() * 2f - 1f) * 0.16f : U() * MathF.Tau, Alpha = alpha, Tex = _rng.Next(Variants), Color = color ?? MistColor,
            Squash = squash, Glow = glow, Stretch = streak ? TrailStretch : 1f,
        };
        _next = (_next + 1) % Capacity;
        if (_count < Capacity) _count++;
    }

    /// <summary>지금 걸린 타깃(<c>WorldRT</c>)에 그린다. <paramref name="toTarget"/> = 월드 → 타깃 px, <paramref name="time"/> = 스테이지 시간(초, 보간 포함).</summary>
    public void Draw(SpriteBatch batch, Matrix toTarget, float time)
    {
        if (_count == 0) return;
        DrawPass(batch, toTarget, time, glowPass: false);
        DrawPass(batch, toTarget, time, glowPass: true);   // 시전 김만 푸른빛 한 겹(가산)
    }

    private void DrawPass(SpriteBatch batch, Matrix toTarget, float time, bool glowPass)
    {
        var any = false;
        var origin = new XnaVector2(WispSize / 2f, WispSize / 2f);
        var src = new Rectangle(0, 0, WispSize, WispSize);
        for (var i = 0; i < _count; i++)
        {
            ref readonly var p = ref _puffs[i];
            if (glowPass && p.Glow <= 0f) continue;
            var age = time - p.Born;
            if (age < 0f || age >= p.Life) continue;
            var k = age / p.Life;
            // 빨리 차오르고(앞 15%) 천천히 사라짐, 퍼지는 속도는 점점 줄어듦
            var a = p.Alpha * Math.Clamp(k / 0.15f, 0f, 1f) * MathF.Pow(1f - k, 1.5f);
            if (a < 0.01f) continue;
            if (!any)
            {
                batch.Begin(SpriteSortMode.Deferred, glowPass ? BlendState.Additive : BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, null, toTarget);
                any = true;
            }
            var ease = 1f - (1f - k) * (1f - k);
            var ground = p.Ground + p.Drift * (p.Life * ease);
            var h = MathF.Max(0f, p.Height - p.Sink * ease);
            var size = p.Size * (1f + (Grow - 1f) * ease);
            var c = glowPass ? CastGlowColor.ToXna(a * p.Glow) : p.Color.ToXna(a);
            batch.Draw(_tex[p.Tex], new XnaVector2(ground.X, ground.Y - h), src, c, p.Rot + p.Spin * age, origin,
                       new XnaVector2(size * p.Stretch / WispSize, size * p.Squash / WispSize), SpriteEffects.None, 0f);
        }
        if (any) batch.End();
    }

    /// <summary>김 무늬 한 장(미리 곱한 알파). 가로로 긴 잡음을 휘어 결이 흐르고, 가장자리는 결을 따라 풀어진다.</summary>
    private static Texture2D WispTexture(GraphicsDevice device, int seed)
    {
        const int n = WispSize;
        float Lattice(int x, int y, uint octave) => StableHash.ToUnit(StableHash.Of((uint)seed, (uint)(x + 512), (uint)(y + 512), octave));
        float Noise(float x, float y, uint octave)
        {
            int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            return float.Lerp(float.Lerp(Lattice(x0, y0, octave), Lattice(x0 + 1, y0, octave), fx),
                              float.Lerp(Lattice(x0, y0 + 1, octave), Lattice(x0 + 1, y0 + 1, octave), fx), fy);
        }
        var px = new Color[n * n];
        for (var y = 0; y < n; y++)
            for (var x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n, v = (y + 0.5f) / n;
                var bend = Noise(u * 3f, v * 3f, 1u) - 0.5f;
                var lift = Noise(u * 2.5f + 7f, v * 2.5f, 2u) - 0.5f;
                float a = u * 3f + bend * 1.5f, b = v * 6f + lift * 3.4f;
                var body = 0.50f * Noise(a, b, 3u) + 0.29f * Noise(a * 2.1f, b * 2.2f, 4u) + 0.21f * Noise(a * 4.3f, b * 4.6f, 5u);
                var r = new Vector2(u - 0.5f + bend * 0.12f, v - 0.5f + lift * 0.14f).Length() * 2.15f;
                var fall = Math.Clamp(1f - r, 0f, 1f);
                fall = fall * fall * (3f - 2f * fall);
                var edge = new Vector2(u - 0.5f, v - 0.5f).Length() * 2f;   // 칸 밖으로 잘리지 않게
                var density = Math.Clamp((body - 0.30f) * 2.4f, 0f, 1f) * fall * Math.Clamp((1f - edge) * 6f, 0f, 1f);
                px[y * n + x] = new Color(density, density, density, density);
            }
        var tex = new Texture2D(device, n, n, false, SurfaceFormat.Color);
        tex.SetData(px);
        return tex;
    }

    /// <summary>구름 무늬 한 장(여러 겹 값 잡음 × 둥근 감쇠, 미리 곱한 알파). 횃불 연기(<see cref="TorchFx"/>)가 쓴다.</summary>
    internal static Texture2D CloudTexture(GraphicsDevice device, int seed)
    {
        const int n = TextureSize;
        var rng = new Random(seed);
        const int g = 8;
        var grid = new float[(g + 1) * (g + 1) * 3];
        for (var i = 0; i < grid.Length; i++) grid[i] = (float)rng.NextDouble();
        float Value(int layer, float x, float y)
        {
            var size = g >> layer;
            x *= size; y *= size;
            int x0 = (int)x, y0 = (int)y;
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            float At(int xx, int yy) => grid[layer * (g + 1) * (g + 1) + Math.Min(yy, size) * (g + 1) + Math.Min(xx, size)];
            return float.Lerp(float.Lerp(At(x0, y0), At(x0 + 1, y0), fx), float.Lerp(At(x0, y0 + 1), At(x0 + 1, y0 + 1), fx), fy);
        }
        var px = new Color[n * n];
        for (var y = 0; y < n; y++)
            for (var x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n, v = (y + 0.5f) / n;
                var noise = 0.55f * Value(0, u, v) + 0.3f * Value(1, u, v) + 0.15f * Value(2, u, v);
                var r = new Vector2(u - 0.5f, v - 0.5f).Length() * 2f;
                var fall = Math.Clamp(1f - r, 0f, 1f);
                fall = fall * fall * (3f - 2f * fall);
                var a = Math.Clamp((noise - 0.25f) * 1.6f, 0f, 1f) * fall;
                px[y * n + x] = new Color(a, a, a, a);
            }
        var tex = new Texture2D(device, n, n, false, SurfaceFormat.Color);
        tex.SetData(px);
        return tex;
    }

    public void Dispose()
    {
        foreach (var t in _tex) t.Dispose();
    }
}
