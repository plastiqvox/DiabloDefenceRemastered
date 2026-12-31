using System.Runtime.InteropServices;
using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using Microsoft.Xna.Framework.Graphics;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 이셀라가 불티로 사라졌다가 머리 위에서 떨어지며 난타하는 공격(<see cref="CinderDrop"/>)의 그림.
/// 칼끝이 지나간 자리(<see cref="IsellaBody.CutPoint"/>)가 공중에 금으로 남아 달아오르다가 판정과 같은 틱에 한꺼번에 터진다.
/// 입자는 태어난 때와 씨앗에서 자리를 바로 구하므로 상태를 들고 다니지 않는다.
/// 무덤지기의 불붙은 삽이 바닥에 옮긴 불(<see cref="SeamEffect"/>)도 같은 금과 폭발로 그린다.
/// 1페이즈에는 불티와 빛을 절반쯤으로 줄이고 활도 빛나지 않는다(<see cref="Force"/>). 피할 자리를 알리는 금과 바닥 자국은 두 페이즈가 같다.
/// </summary>
internal sealed class CinderArt : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Vertex(Vector2 at, XnaVector4 a, XnaVector4 b, XnaVector4 c) : IVertexType
    {
        public XnaVector2 Position = new(at.X, at.Y);
        public XnaVector4 A = a, B = b, C = c;

        private static readonly VertexDeclaration Declaration = new(
            new VertexElement(0, VertexElementFormat.Vector2, VertexElementUsage.Position, 0),
            new VertexElement(8, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 0),
            new VertexElement(24, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 1),
            new VertexElement(40, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 2));
        readonly VertexDeclaration IVertexType.VertexDeclaration => Declaration;
    }

    private sealed class Sheet(string technique)
    {
        public readonly string Technique = technique;
        private Vertex[] _verts = new Vertex[512];
        private int[] _index = new int[1536];
        private int _v, _i;
        public bool Any => _i > 0;
        public void Clear() => _v = _i = 0;

        public int Add(in Vertex v)
        {
            if (_v == _verts.Length) Array.Resize(ref _verts, _v * 2);
            _verts[_v] = v;
            return _v++;
        }

        public void Quad(int a, int b, int c, int d)
        {
            if (_i + 6 > _index.Length) Array.Resize(ref _index, _index.Length * 2);
            foreach (int k in (ReadOnlySpan<int>)[a, b, c, c, b, d]) _index[_i++] = k;
        }

        public void Draw(GraphicsDevice device, Effect fx)
        {
            if (_i == 0) return;
            fx.CurrentTechnique = fx.Techniques[Technique];
            fx.CurrentTechnique.Passes[0].Apply();
            device.DrawUserIndexedPrimitives(PrimitiveType.TriangleList, _verts, 0, _v, _index, 0, _i / 3);
        }
    }

    /// <summary>내려오기 한 번. 시각은 모두 터지는 순간에서 잰다.</summary>
    private sealed class Flurry
    {
        public required EntityId Id;
        public required int Key;
        public Vector2 At, Facing, Point;
        public float Scale, Burst, Pace, Radius, Seed, Seen, Power;
        /// <summary>터지기 전에 끊기면 금이 터지지 않고 사그라진다.</summary>
        public bool Live, Popped;
    }

    /// <summary>터질 자리 하나. 불비의 화살이 꽂히는 곳과 저격이 지나간 길이 함께 쓴다. 시각은 모두 터지는 순간에서 잰다.</summary>
    private sealed class Pit
    {
        public required EntityId Id;
        public required Vector2 At;
        public required float Radius, Seed, Duration;
        /// <summary>화살이 꽂힌 채 머무는 시간. 음수면 화살 없이 바닥만 갈라진다.</summary>
        public required float Planted;
        public float Burst, Seen, Power = 1f;
        public bool Live, Popped;
        /// <summary>금이 끝나는 자리와 그 금을 따라 차례로 터질 자리들. 한자리에서 터지는 것은 비어 있다.</summary>
        public Vector2 End;
        public Pit[] Spots = [];
    }

    /// <summary>광란에 든 뒤 활 끝과 눈이 지나온 자리. 0 이 가장 새롭다.</summary>
    private sealed class Trace
    {
        public const int Length = 11;
        public required EntityId Id;
        public int Tick;
        public readonly Vector2[] High = new Vector2[Length], Low = new Vector2[Length], Eye = new Vector2[Length];

        public void Push(int tick, Vector2 high, Vector2 low, Vector2 eye)
        {
            // 순간이동한 자리까지 선을 긋지 않는다.
            bool jump = tick < Tick || tick - Tick > 4 || Vector2.DistanceSquared(eye, Eye[0]) > 60f * 60f;
            int by = jump ? Length : tick - Tick;
            if (by > 0) foreach (var line in (ReadOnlySpan<Vector2[]>)[High, Low, Eye])
                for (int i = Length - 1; i >= 0; i--) line[i] = i >= by ? line[i - by] : line == High ? high : line == Low ? low : eye;
            (High[0], Low[0], Eye[0], Tick) = (high, low, eye, tick);
        }
    }

    /// <summary>한자리에서 흩어지는 불티와 재.</summary>
    private readonly record struct Puff(EntityId Id, int Tick, Vector2 At, float Time, float Scale, float Rise, float Seed, bool Nova, bool Thin, float Power);

    private const float Lift = .8660254f, F = IsellaBody.F;
    private const float BurstLife = .42f, Keep = 2.6f, Ripple = .021f;   // Ripple = 여섯 자국이 차례로 터지는 간격
    private const float Outside = 46f, Inside = 66f;                          // 자국 둘레로 그리는 폭
    private const int Along = 28, Across = 9;
    // 단검이 자국 하나를 긋는 시간(그림의 시계), 지나간 바람이 남는 시간, 바람이 칼끝에서 안쪽과 바깥쪽으로 벌어지는 폭(px)
    private const float Swing = .066f, WindLife = .30f, WindIn = 28f, WindOut = 4.5f;
    private const float BlastLife = .66f, ScorchLife = 2.8f, OmenTime = .28f;   // OmenTime = 떨어질 자리가 그을리는 시간
    private const float Tighten = 5.1f * F, Tightest = .30f;                    // 베인 자리가 터지기 전에 오므라드는 시간(그림의 시계)과 정도
    private const string WakeEffect = "fx_ember_wake", SeamEffect = "fx_grave_fissure";

    /// <summary>화살이 떨어질 자리와 예고가 무르익은 정도(0~1). 그 자리에 남은 다른 불을 일찍 끄는 데 쓴다.</summary>
    internal IEnumerable<(Vector2 At, float Radius, float Level)> Omens
    {
        get { foreach (var p in _pits) if (p.Live && p.Planted >= 0f) yield return (p.At, p.Radius, Smooth((p.Duration - (p.Burst - _time)) / OmenTime)); }
    }

    /// <summary>폭발과 자국을 이 그림이 맡는 효과인지.</summary>
    public static bool Owns(EffectDef? def) => def is not null && (def.Procedural == AshRainArt.Burst || def.Id is WakeEffect or SeamEffect);

    private readonly Effect _fx;
    private readonly Texture3D? _ownedNoise;
    private readonly List<Flurry> _flurries = [];
    private readonly List<Puff> _puffs = [];
    private readonly List<Pit> _pits = [];
    private readonly List<Trace> _traces = [];
    private readonly List<BossMark> _marks = [];
    private readonly Sheet _scorch = new("Scorch"), _lane = new("Lane"), _blast = new("Blast"), _smoke = new("Smoke"), _trail = new("Trail"), _limb = new("Limb"), _cut = new("Cut"), _spark = new("Spark"),
        _cutBend = new("CutBend"), _blastBend = new("BlastBend");
    private readonly Vector2[] _line = new Vector2[Along + 1], _inner = new Vector2[Along + 1], _outer = new Vector2[Along + 1];
    private readonly float[] _fresh = new float[Along + 1], _lifts = new float[Along + 1], _powers = new float[Along + 1], _faces = new float[Along + 1];
    private float _time;
    private IsellaFleshArt? _isella;
    /// <summary>방의 불이 남은 정도. 2페이즈로 넘어가는 동안 횃불과 촛불이 잦아들었다가 터지는 순간 되살아난다.</summary>
    public float Hush { get; private set; } = 1f;

    private CinderArt(GraphicsDevice device, Texture3D? noise)
    {
        _fx = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "CinderCut.mgfxo")));
        _fx.Parameters["NoiseVolume"].SetValue(noise ?? (_ownedNoise = VolumeFireArt.NoiseTexture(device)));
        // 첫 난타에서 화면이 멈칫하지 않게 셰이더를 미리 번역시킨다(BladeWaveArt 와 같다).
        device.BlendState = BlendState.AlphaBlend;
        device.DepthStencilState = DepthStencilState.None;
        device.RasterizerState = RasterizerState.CullNone;
        foreach (var technique in _fx.Techniques)
        {
            technique.Passes[0].Apply();
            device.DrawUserPrimitives(PrimitiveType.TriangleList, new Vertex[3], 0, 1);
        }
    }

    public static CinderArt? TryLoad(GraphicsDevice device, Texture3D? noise, IAppLog log)
    {
        try
        {
            var art = new CinderArt(device, noise);
            log.Info("CINDER shader=on");
            return art;
        }
        catch (Exception e)
        {
            log.Info($"CINDER shader=off reason=\"{e.Message}\"");
            return null;
        }
    }

    public void Clear()
    {
        _flurries.Clear();
        _puffs.Clear();
        _pits.Clear();
        _traces.Clear();
        Wipe();
    }

    private void Wipe()
    {
        foreach (var sheet in (ReadOnlySpan<Sheet>)[_scorch, _lane, _smoke, _blast, _trail, _limb, _cut, _spark, _cutBend, _blastBend]) sheet.Clear();
    }

    private static float Unit(float seed, int i, int k) => StableHash.ToUnit(StableHash.Of((uint)(seed * 65536f), (uint)i, (uint)k));
    // 불티와 빛의 세기. 광란에 들기 전에는 아직 불이 붙지 않은 몸이라 재와 연기만 제대로 난다.
    private static float Force(Enemy? e) => e is { PhaseIdx: 0 } ? .5f : 1f;
    private static float Smooth(float x) { x = Math.Clamp(x, 0f, 1f); return x * x * (3f - 2f * x); }

    /// <summary>지금 화면에 그릴 것을 모은다. 빛은 <see cref="WorldFrame.ShortLights"/> 에, 단검이 가른 바람은 <paramref name="slash"/> 에 보탠다.</summary>
    public void Update(WorldFrame f, float interpolation, KnightSlash slash, IsellaFleshArt? isella, IReadOnlyList<Vector2> torches)
    {
        (_isella, Hush) = (isella, 1f);
        Wipe();
        _time = (f.StageTick + interpolation) * World.Dt;
        float lag = (1f - interpolation) * World.Dt;
        foreach (var flurry in _flurries) flurry.Live = false;
        foreach (var e in f.World.Enemies.Items)
        {
            if (e.Def.Id != "blackash" || !e.IsAlive) continue;
            var current = BossWarningArt.Current(e, includeRecovery: true);
            Arm(e, current, interpolation, f);
            if (current is not { } pattern) continue;
            if (BossWarningArt.Drawing(new(f.World, e), pattern, out _)) Lane(e, f);
            ref readonly var a = ref e.Action;
            var at = Vector2.Lerp(e.PrevPos, e.Pos, interpolation);
            float warning = pattern.Def.Telegraph?.Time ?? 0f;
            if (pattern.Def.Id == "fire_rain" && a is { Stage: > 0, ActionIndex: >= 0 } && pattern.Actions[0] is TelegraphedBlast volley)
                Launch(e, at, (f.World.Tick - a.BeginTick) * World.Dt - lag, 1 + volley.Params.Points.Around, f);
            if (pattern.Def.Id == "frenzy")
            {
                float since = a.Stage == 0 ? a.T - lag - warning : (f.World.Tick - a.BeginTick) * World.Dt - lag;
                Hush = since < 0f ? 1f - .84f * Smooth((a.T - lag) / .4f) : 1f + .45f * MathF.Exp(-since * 5f);
                if (a.Stage == 0) Rouse(e, at, a.T - lag, torches, f);
                if (since is > -.95f and < 0f) Gather(at, e.Def.Scale, 1f + since / .95f, StableHash.ToUnit(e.Id.Key), f);
                else if (a.Stage > 0 && a.ActionIndex >= 0) Scatter(e, a.BeginTick, at, 0f, nova: true);
                continue;
            }
            if (pattern.Actions is [.., CinderSnipe again] && a.Stage == 1)
            {
                // 불덩이가 바닥을 스치듯 건너가 다음에 쏠 자리를 먼저 알린다.
                float low = 44f * e.Def.Scale;
                if (a.Sub is CinderSnipe.Rising or CinderSnipe.Hidden) Scatter(e, a.BeginTick, a.From, 0f, nova: false);
                if (a.Sub == CinderSnipe.Hidden)
                    Comet(a.From, a.Point, e.Def.Scale, Math.Clamp((again.HiddenFor(e, f.World.Tick) - lag) / again.Params.Hide, 0f, 1f), StableHash.ToUnit(StableHash.Of(e.Id.Key, (uint)a.BeginTick)), low, low, f);
                else if (a.Sub == CinderSnipe.Drawing) Scatter(e, a.BeginTick, at, 0f, nova: false, thin: true);
                continue;
            }
            if (pattern.Actions is not [CinderDrop drop] || a.Stage != 1) continue;
            switch (a.Sub)
            {
                case CinderDrop.Rising:
                    Scatter(e, a.BeginTick, a.From, IsellaBody.GoneHeight(0f) * e.Def.Scale, nova: false);
                    break;
                case CinderDrop.Hidden:
                    Scatter(e, a.BeginTick, a.From, IsellaBody.GoneHeight(0f) * e.Def.Scale, nova: false);
                    float u = Math.Clamp((drop.HiddenFor(e, f.World.Tick) - lag) / drop.HideTime(a), 0f, 1f);
                    Comet(a.From, f.HeroDraw, e.Def.Scale, u, StableHash.ToUnit(StableHash.Of(e.Id.Key, (uint)a.BeginTick)),
                        IsellaBody.GoneHeight(0f) * e.Def.Scale + 46f * e.Def.Scale, IsellaBody.DropHeight(-IsellaBody.Lead) * e.Def.Scale + 40f * e.Def.Scale, f, Force(e));
                    break;
                case CinderDrop.Dropping:
                    Follow(e, drop, at, lag);
                    break;
            }
        }
        Track(f, interpolation);
        _flurries.RemoveAll(s => _time < s.Seen - 1f || _time - s.Burst > Keep || !s.Live && !s.Popped && _time - s.Seen > .3f);
        _puffs.RemoveAll(p => _time < p.Time - 1f || _time - p.Time > 1.6f);
        foreach (var s in _flurries) Emit(s, f, slash);
        foreach (var p in _puffs) Emit(p, f);
        foreach (var p in _pits) Emit(p, f);
    }

    private void Track(WorldFrame f, float interpolation)
    {
        foreach (var p in _pits) p.Live = false;
        foreach (var t in f.World.Telegraphs.Items)
        {
            if (t.Removed || !Owns(t.Blast.Effect?.Effect.Def)) continue;
            float left = t.TimeLeft - interpolation * World.Dt;
            var pit = _pits.Find(p => p.Id == t.Id && !p.Popped);
            if (pit is null && t.Blast.Effect!.Effect.Def.Id == SeamEffect) _pits.Add(pit = Seam(t, left));
            if (pit is null)
                _pits.Add(pit = new Pit { Id = t.Id, At = t.Pos, Radius = t.Blast.Radius + f.World.Hero.Radius, Seed = AshRainArt.SeedOf(t), Duration = MathF.Max(.05f, t.Duration),
                    Planted = t.Blast.Effect!.Effect.Def.Id == WakeEffect ? -1f : AshRainArt.Planted(t.Duration), Power = Force(f.World.Enemies.Get(t.Owner)) });
            (pit.Live, pit.Burst, pit.Seen) = (true, _time + left, _time);
        }
        // 예고가 제때 사라졌으면 터진 것이고, 일찍 사라졌으면 취소된 것이다.
        foreach (var p in _pits) if (!p.Live && !p.Popped && _time >= p.Burst - 2.5f * World.Dt) p.Popped = true;
        _pits.RemoveAll(p => _time < p.Seen - 1f || p.Popped ? _time - p.Burst > ScorchLife || _time < p.Burst - 1f : !p.Live && _time - p.Seen > .3f);
    }

    // 삽이 박힌 자리에서 앞으로 뻗은 금. 판정은 한 번에 난다. 불은 그 조금 전에 삽 쪽부터 솟아, 맞는 순간에 금 끝까지 닿는다.
    private Pit Seam(Telegraph t, float left)
    {
        float length = Vector2.Distance(t.Pos, t.End), seed = StableHash.ToUnit(StableHash.Of(t.Id.Key, 19u));
        var pit = new Pit { Id = t.Id, At = t.Pos, End = t.End, Radius = t.Size * .5f, Seed = seed, Duration = MathF.Max(.05f, t.Duration), Planted = -1f };
        pit.Spots = new Pit[Math.Max(2, (int)MathF.Round(length / 26f) + 1)];
        var side = MathX.NormalizeOr(new Vector2(t.Pos.Y - t.End.Y, t.End.X - t.Pos.X), Vector2.UnitX);
        for (int i = 0; i < pit.Spots.Length; i++)
        {
            float k = Unit(seed, i, 0), u = (i + (i == 0 || i == pit.Spots.Length - 1 ? 0f : .5f * (Unit(seed, i, 3) - .5f))) / (pit.Spots.Length - 1);
            pit.Spots[i] = new Pit { Id = t.Id, At = Vector2.Lerp(t.Pos, t.End, u) + side * (9f * (k - .5f)), Radius = t.Size * (.62f + .24f * Unit(seed, i, 1)), Seed = Unit(seed, i, 2), Duration = pit.Duration, Planted = -1f,
                Burst = _time + left - .075f * (1f - u), Power = .55f + .2f * k };
        }
        return pit;
    }

    private void Run(Pit p, WorldFrame f)
    {
        float t = _time - p.Burst, length = Vector2.Distance(p.At, p.End), u = Math.Clamp(1f + t / p.Duration, 0f, 1f);
        float fade = p.Popped ? MathF.Exp(-MathF.Max(0f, t) * 4.5f) : p.Live ? Smooth(u / .08f) : Math.Clamp(1f - (_time - p.Seen) / .25f, 0f, 1f);
        var dir = MathX.NormalizeOr(p.End - p.At, Vector2.UnitX);
        var side = new Vector2(-dir.Y, dir.X) * (p.Radius * 1.35f);
        // 금은 앞의 절반 동안 끝까지 달려 나가고, 나머지 동안 제자리에서 달아오른다.
        XnaVector4 b = new(length + 34f, p.Radius, fade, u < .72f ? 0f : (u - .72f) / .28f);
        float run = MathF.Min(1f, .30f + 1.5f * u);
        int Corner(float along, float v) => _lane.Add(new Vertex(p.At + dir * along + side * v, new(along + 14f, v * p.Radius * 1.35f, run, p.Seed), b, default));
        if (fade > .01f) _lane.Quad(Corner(-14f, -1f), Corner(-14f, 1f), Corner(length + 16f, -1f), Corner(length + 16f, 1f));
        if (!p.Popped)
        {
            var mid = Vector2.Lerp(p.At, p.End, .5f);
            f.ShortLights.Add(new PointLight(mid, 46f + length * .5f, new Rgb(255, 104, 34), (.18f + .62f * u * u) * fade, 8f));
            // 금 틈에서 불티가 샌다. 터질 때가 가까울수록 잦다.
            for (int i = 0; i < 12; i++)
            {
                float phase = _time * (1.2f + .8f * Unit(p.Seed, i, 3)) + Unit(p.Seed, i, 4), x = phase - MathF.Floor(phase), along = Unit(p.Seed, i, 5 + 40 * (int)MathF.Floor(phase));
                if (along > run * 1.1f - .1f || i > 3f + 9f * u) continue;
                var at = Vector2.Lerp(p.At, p.End, along) + side * ((Unit(p.Seed, i, 6) - .5f) * .8f) - new Vector2(0f, (16f + 22f * u) * x);
                Spark(at, new Vector2(6f * (Unit(p.Seed, i, 7) - .5f), -34f - 30f * u), .6f + .6f * Unit(p.Seed, i, 8), .86f - .5f * x, fade * MathF.Sin(MathF.PI * x), at.Y + 30f);
            }
        }
        foreach (var spot in p.Spots)
        {
            spot.Popped = (p.Popped || p.Live) && _time >= spot.Burst;
            if (spot.Popped) Emit(spot, f);
        }
    }

    private void Follow(Enemy e, CinderDrop drop, Vector2 at, float lag)
    {
        ref readonly var a = ref e.Action;
        var flurry = _flurries.Find(s => s.Id == e.Id && s.Key == e.Action.BeginTick);
        float t = a.T - lag - IsellaBody.Lead;
        if (flurry is null)
        {
            if (t > .1f) return;
            _flurries.Add(flurry = new Flurry { Id = e.Id, Key = a.BeginTick, At = at, Seed = StableHash.ToUnit(StableHash.Of(e.Id.Key, (uint)a.BeginTick)), Power = Force(e) });
            flurry.Burst = _time - t / drop.Params.Pace;
        }
        (flurry.Facing, flurry.Point, flurry.Scale, flurry.Pace, flurry.Radius) = (e.Facing, a.Point, e.Def.Scale, drop.Params.Pace, drop.Params.Radius);
        flurry.Live = true;
        flurry.Popped |= a.Hit;
        flurry.Seen = _time;
    }

    private void Scatter(Enemy e, int tick, Vector2 at, float rise, bool nova, bool thin = false)
    {
        foreach (var p in _puffs) if (p.Id == e.Id && p.Tick == tick) return;
        _puffs.Add(new Puff(e.Id, tick, at, _time, e.Def.Scale, rise, StableHash.ToUnit(StableHash.Of(e.Id.Key, (uint)tick, 7u)), nova, thin, Force(e)));
    }

    // ── 조각 ─────────────────────────────────────────────────

    private void Spark(Vector2 at, Vector2 vel, float width, float heat, float alpha, float floorY, float stretch = .017f)
    {
        float speed = vel.Length();
        var dir = speed > 1f ? vel / speed : new Vector2(0f, -1f);
        var side = new Vector2(-dir.Y, dir.X) * width;
        var half = dir * (width * 1.2f + speed * stretch);
        XnaVector4 b = new(floorY, 0f, 0f, 0f);
        int Corner(float u, float v) => _spark.Add(new Vertex(at + half * u + side * v, new(u, v, heat, alpha), b, default));
        _spark.Quad(Corner(-1f, -1f), Corner(-1f, 1f), Corner(1f, -1f), Corner(1f, 1f));
    }

    private void Smoke(Vector2 at, float size, float age, float seed, float density, float glow, float dust, float floorY, float squash = 1f)
    {
        XnaVector4 b = new(floorY, density, glow, dust);
        int Corner(float u, float v) => _smoke.Add(new Vertex(at + new Vector2(u, v * squash) * size, new(u, v, age, seed), b, default));
        _smoke.Quad(Corner(-1f, -1f), Corner(-1f, 1f), Corner(1f, -1f), Corner(1f, 1f));
    }

    // 머리에서 꼬리까지 불이 흐르는 띠
    private void Ribbon(ReadOnlySpan<Vector2> path, float width, float seed, float strength, float floorY, float frayed = 0f)
    {
        float length = 0f;
        for (int i = 1; i < path.Length; i++) length += Vector2.Distance(path[i - 1], path[i]);
        // 거의 멈춘 끝은 길이보다 폭이 넓은 네모가 되므로 폭의 두 배를 넘게 움직일 때부터 서서히 켠다.
        strength *= Smooth((length - 2f * width) / (3f * width));
        if (strength <= .01f) return;
        for (int i = 0; i < path.Length; i++)
        {
            var dir = MathX.NormalizeOr(path[Math.Min(i + 1, path.Length - 1)] - path[Math.Max(i - 1, 0)], new Vector2(0f, -1f));
            var side = new Vector2(-dir.Y, dir.X) * width;
            float u = (float)i / (path.Length - 1);
            XnaVector4 b = new(floorY, _time, strength, frayed);
            int l = _trail.Add(new Vertex(path[i] - side, new(u, -1f, length, seed), b, default));
            int r = _trail.Add(new Vertex(path[i] + side, new(u, 1f, length, seed), b, default));
            if (i > 0) _trail.Quad(l - 2, r - 2, l, r);
        }
    }

    // 활에 걸리는 첫 불줄기. 불길에서 뜯겨 머리 위로 휘어 와 활을 쥔 손에 감기고, 채일 때마다 팽팽해졌다가 몸이 서면 손으로 빨려 든다.
    private void Snare(Vector2 grip, Vector2 at, float s, float seed, float t, IReadOnlyList<Vector2> torches, float floorY, WorldFrame f)
    {
        const float leave = .10f, fade = .26f;
        float hooked = IsellaBody.Tugs[0] - .05f, gone = IsellaBody.LetGo + fade;
        if (t <= leave || t >= gone) return;
        var flame = at + new Vector2(260f, -200f);
        float best = 620f * 620f;
        foreach (var torch in torches)
            if (Vector2.DistanceSquared(torch - new Vector2(0f, 78f), at) is var far && far < best) (best, flame) = (far, torch - new Vector2(0f, 78f));
        float x = Math.Clamp((t - leave) / (hooked - leave), 0f, 1f), jerk = 0f;
        for (int k = 0; k < 2; k++) if (t > IsellaBody.Tugs[k] - .05f) jerk = MathF.Exp(-(t - IsellaBody.Tugs[k] + .05f) * 7f);
        // 늘어져 있을 때는 옆으로 처지고 채이면 곧게 선다.
        float slack = t < hooked ? 1f : .38f * (1f - jerk), side = MathF.Sign(flame.X - at.X) is var way && way != 0 ? way : 1f;
        var over = grip + new Vector2(side * (46f + 34f * slack), -(118f + 46f * (1f - slack))) * s;
        float head = x * x * (.45f + .55f * x), drawn = Smooth((t - IsellaBody.LetGo) / fade), tail = MathX.Lerp(MathF.Max(0f, head - .46f), 1f, drawn);
        const int steps = 22;
        Span<Vector2> path = stackalloc Vector2[steps];
        for (int i = 0; i < steps; i++)
        {
            float v = MathX.Lerp(head, tail, i / (steps - 1f)), loose = (1f - v) * v * 4f;
            path[i] = (1f - v) * (1f - v) * flame + 2f * v * (1f - v) * over + v * v * grip + new Vector2(MathF.Sin(v * 17f - t * 21f), MathF.Cos(v * 13f - t * 17f)) * (loose * (2f + 7f * slack) * s);
        }
        float lit = Smooth((t - leave) / .14f) * (1f - drawn * drawn);
        // 한 가닥이 뾰족하게 날아오면 탄으로 보인다. 앞이 풀린 불길의 혀 셋이 앞서거니 뒤서거니 오다가 활에 닿으며 한 줄로 꼬인다.
        Span<Vector2> lash = stackalloc Vector2[steps];
        float apart = 1f - Smooth((t - hooked + .06f) / .20f);
        for (int n = 0; n < 3; n++)
        {
            int late = (int)MathF.Round(apart * 2.6f * n);
            for (int i = 0; i < steps; i++)
            {
                float v = (float)i / (steps - 1), swing = MathF.Sin(v * (6f + 2f * n) - t * (11f + 3f * n) + n * 2.1f);
                lash[i] = path[Math.Min(steps - 1, i + late)] + new Vector2(swing, .7f * MathF.Cos(v * 7f - t * 13f + n * 1.7f)) * ((2.2f + 7f * apart * (1f - v)) * s);
            }
            Ribbon(lash, (4.2f - .7f * n + 1.6f * jerk) * s, seed + .83f + .29f * n, lit * (n == 0 ? .9f : .62f), floorY, frayed: 1f);
        }
        for (int i = 0; i < 16; i++)
        {
            float w = Unit(seed, i, 400), run = w + t * (.9f + .5f * Unit(seed, i, 401));
            run -= MathF.Floor(run);
            var p = path[1 + (int)((1f - run) * (steps - 2))];
            Spark(p + new Vector2(MathF.Sin(t * 9f + w * 40f), MathF.Cos(t * 8f + w * 57f)) * 4f * s, new Vector2(0f, 26f), .5f + .8f * Unit(seed, i, 402), .9f - .5f * run, lit * .8f, floorY, .012f);
        }
        float caught = t - hooked;
        if (caught <= 0f) return;
        f.ShortLights.Add(new PointLight(at + new Vector2(grip.X - at.X, 6f), 140f, new Rgb(255, 128, 46), (.75f + .75f * jerk) * lit, 46f));
        // 활을 감은 자리는 가장 밝다. 불길이 손아귀 위아래로 돌며 감긴다.
        Span<Vector2> coil = stackalloc Vector2[9];
        for (int n = 0; n < 2; n++)
        {
            for (int i = 0; i < coil.Length; i++)
            {
                float v = i / (coil.Length - 1f), a = t * 15f + n * MathF.PI - v * 4.4f;
                coil[i] = grip + new Vector2(MathF.Cos(a) * (5.5f + 1.5f * jerk), (n == 0 ? 1f : -1f) * (3f + 15f * v) + 2.4f * MathF.Sin(a)) * s;
            }
            Ribbon(coil, (3.4f + 1.2f * jerk) * s, seed + .47f + n * .19f, lit * Smooth(caught / .12f), floorY);
        }
        for (int i = 0; i < 9; i++)
        {
            float phase = t * (3.1f + 1.7f * Unit(seed, i, 417)) + Unit(seed, i, 418), up = phase - MathF.Floor(phase), high = (Unit(seed, i, 419) - .5f) * 30f;
            Spark(grip + new Vector2(MathF.Sin(phase * 6f) * 4f, high - 9f * up) * s, new Vector2(MathF.Cos(phase * 6f) * 30f, -36f), .8f + .7f * Unit(seed, i, 416), 1f - .25f * up, lit * MathF.Sin(MathF.PI * up), floorY, .012f);
        }
        // 감긴 데서 튀는 불티
        for (int i = 0; i < 34; i++)
        {
            // 한꺼번에 튀면 별 모양이 되므로 나는 때와 자리를 흩고 획을 짧게 둔다.
            float life = caught - .34f * Unit(seed, i, 410), end = .22f + .30f * Unit(seed, i, 411);
            if (life <= 0f || life >= end) continue;
            float along = Unit(seed, i, 415) - .5f, pace = (30f + 90f * Unit(seed, i, 413)) * s;
            var v = new Vector2((Unit(seed, i, 412) - .5f) * 2f * pace, -.55f * pace * Unit(seed, i, 416));
            Spark(grip + new Vector2(5f * along, 34f * along) * s + v * (life * (1f - .8f * life)) + new Vector2(0f, 170f * life * life), v + new Vector2(0f, 340f * life), .5f + .7f * Unit(seed, i, 414), .95f - .7f * life / end, (1f - life / end) * Smooth(life / .04f), floorY, .012f);
        }
    }

    // ── 사라지기와 모여들기 ───────────────────────────────────

    // 몸이 있던 기둥에서 불티가 감아 돌며 솟고, 재는 뒤처져 흩어진다. 광란의 폭발은 사방으로 뿌린다.
    private void Emit(Puff p, WorldFrame f)
    {
        float age = _time - p.Time, s = p.Scale;
        if (age < 0f) return;
        var core = p.At - new Vector2(0f, p.Rise * Lift);
        float glow = MathF.Exp(-age * 7f);
        if (glow > .03f) f.ShortLights.Add(new PointLight(p.At, p.Nova ? 260f : 170f, new Rgb(255, 128, 46), (p.Nova ? 1.5f : .9f) * glow * p.Power, 30f + p.Rise));
        int sparks = p.Nova ? 170 : (int)((p.Thin ? 54 : 96) * p.Power);
        for (int i = 0; i < sparks; i++)
        {
            float life = (p.Nova ? .35f : .30f) + .65f * Unit(p.Seed, i, 0);
            float x = age / life;
            if (x >= 1f) continue;
            float turn = MathF.Tau * Unit(p.Seed, i, 1), high = Unit(p.Seed, i, 2), pace = Unit(p.Seed, i, 3);
            Vector2 At(float t)
            {
                if (p.Nova)
                {
                    float far = (60f + 330f * pace) * (1f - MathF.Exp(-3.4f * t)) / 3.4f * 1.6f;
                    return core + new Vector2(MathF.Cos(turn) * far, MathF.Sin(turn) * far * .5f - (20f + 60f * high) * s * Lift - (120f * high * t - 190f * t * t));
                }
                float r = (4f + 17f * Unit(p.Seed, i, 4)) * s * (1f + 2.6f * t * pace) + 26f * t, a = turn + (3.4f + 3f * pace) * (1f - MathF.Exp(-2.4f * t));
                return core + new Vector2(MathF.Cos(a) * r, MathF.Sin(a) * r * .5f - (6f + 92f * high) * s * Lift - (40f + 120f * pace) * t + 60f * t * t);
            }
            var at = At(age);
            Spark(at, (at - At(age - .012f)) / .012f, .7f + 1.1f * Unit(p.Seed, i, 5), 1f - .72f * x, 1f - x * x, p.At.Y + 60f);
        }
        int smokes = p.Nova ? 11 : p.Thin ? 0 : 9;   // 나타날 때는 당기는 자세를 가리지 않는다
        for (int i = 0; i < smokes; i++)
        {
            float x = age / (.55f + .65f * Unit(p.Seed, i, 10));
            if (x >= 1f) continue;
            float grow = 1f - MathF.Exp(-4f * x), turn = MathF.Tau * Unit(p.Seed, i, 11), high = (i + .5f) / smokes;
            float r = (p.Nova ? 74f : 20f) * grow * (.4f + .6f * Unit(p.Seed, i, 12)) * s;
            var at = core + new Vector2(MathF.Cos(turn) * r, MathF.Sin(turn) * r * .5f - (p.Nova ? 18f + 34f * high : 12f + 82f * high) * s * Lift - 26f * x);
            Smoke(at, (15f + 23f * grow + (p.Nova ? 12f : 0f)) * s, x, Unit(p.Seed, i, 13), .78f * Smooth(x / .10f) * (1f - x) * (1f - x) * 1.25f, p.Power * MathF.Exp(-age * 6.5f), 0f, p.At.Y + 40f);
        }
    }

    // 2페이즈로 넘어가는 동안. 방의 불이 죽고, 가장 가까운 횃불에서 뜯긴 불줄기 하나가 활에 걸려 무너진 몸을 끌어 올린다. 고개를 드는 동안은 비워 두고, 그 뒤에 나머지 불길과 바닥의 불씨가 활로 끌려온다.
    // 몸이 채일 때마다 재가 떨어진다.
    private void Rouse(Enemy e, Vector2 at, float t, IReadOnlyList<Vector2> torches, WorldFrame f)
    {
        float s = e.Def.Scale, seed = StableHash.ToUnit(e.Id.Key), floorY = at.Y + 60f;
        int frame = IsellaBody.Frenzy.At(t - IsellaBody.Rouse);
        Vector2 grip = at + IsellaBody.Offset(e, frame, IsellaBody.Spot.Grip), low = at + IsellaBody.Offset(e, frame, IsellaBody.Spot.Low), top = at + IsellaBody.Offset(e, frame, IsellaBody.Spot.Top);
        f.ShortLights.Add(new PointLight(at + new Vector2(0f, 6f), 150f, new Rgb(255, 118, 44), .85f * Smooth((t - .7f) / 2.2f), 40f));
        float fell = t - IsellaBody.Kneel;
        if (fell is > 0f and < .9f)
            for (int i = 0; i < 10; i++)
            {
                float x = fell / (.5f + .4f * Unit(seed, i, 300)), turn = MathF.Tau * (i + Unit(seed, i, 301)) / 10f, far = (16f + 34f * (1f - MathF.Exp(-5f * x))) * s;
                if (x < 1f) Smoke(at + new Vector2(MathF.Cos(turn) * far, MathF.Sin(turn) * far * .5f - 6f * x), (9f + 15f * x) * s, x, Unit(seed, i, 302), .42f * Smooth(x / .1f) * (1f - x), 0f, 1f, floorY, .6f);
            }
        for (int k = 0; k < IsellaBody.Tugs.Length; k++)
        {
            float age = t - IsellaBody.Tugs[k];
            if (age is <= 0f or >= .8f) continue;
            for (int i = 0; i < 30; i++)
            {
                float u = Unit(seed, i, 310 + k), side = Unit(seed, i, 320 + k) - .5f, born = .16f * Unit(seed, i, 330 + k), life = age - born;
                if (life <= 0f) continue;
                var from = Vector2.Lerp(top, at - new Vector2(0f, 20f * s), u) + new Vector2(side * 24f * s, 0f);
                var v = new Vector2(side * 70f, -34f * (1f - u) + 260f * life);
                Spark(from + new Vector2(side * 70f * life, -34f * (1f - u) * life + 130f * life * life), v, .5f + .8f * Unit(seed, i, 340), .62f - .7f * life, MathF.Max(0f, 1f - life / .64f), floorY, .008f);
            }
        }
        Snare(grip, at, s, seed, t, torches, floorY, f);
        // 바닥을 기어 와 활을 타고 오른다.
        for (int i = 0; i < 150; i++)
        {
            float arrive = 1.95f + 1.55f * MathF.Sqrt(Unit(seed, i, 350)), span = .5f + .5f * Unit(seed, i, 351), x = 1f - (arrive - t) / span;
            if (x is <= 0f or >= 1f) continue;
            float turn = MathF.Tau * Unit(seed, i, 352), far = 80f + 250f * Unit(seed, i, 353), wave = Unit(seed, i, 354) * 9f;
            Vector2 At(float v)
            {
                v = Math.Clamp(v, 0f, 1f);
                float r = far * (1f - v * v), a = turn + .5f * v + .10f * MathF.Sin(wave + v * 11f);
                var floor = at + new Vector2(MathF.Cos(a) * r, MathF.Sin(a) * r * .5f - 5f * MathF.Abs(MathF.Sin(wave + v * 17f)));
                float climb = Smooth((v - .72f) / .28f);
                return Vector2.Lerp(floor, climb < .5f ? Vector2.Lerp(floor, low, climb * 2f) : Vector2.Lerp(low, grip, climb * 2f - 1f), Smooth(climb * 2f));
            }
            // 활에 닿을 즈음 빨라지므로 획의 길이를 눌러, 끝에 모여 별처럼 보이지 않게 한다
            var p = At(x);
            var v = (p - At(x - .02f)) / (.02f * span);
            Spark(p, v * MathF.Min(1f, 190f / MathF.Max(1f, v.Length())), .6f + 1.0f * Unit(seed, i, 355), .34f + .60f * x, Smooth(x * 5f) * Smooth((1f - x) * 9f) * (.55f + .45f * x), floorY, .02f);
        }
        // 횃불의 불이 뜯겨 끌려온다. 화살로 잘못 보이지 않게 먼 데서는 불티로만 흐르고 몸 가까이 와서야 가는 실로 엮인다.
        const int steps = 14;
        Span<Vector2> path = stackalloc Vector2[steps];
        for (int n = 0; n < torches.Count; n++)
        {
            var flame = torches[n] - new Vector2(0f, 78f);
            if (Vector2.DistanceSquared(flame, at) > 620f * 620f) continue;
            for (int k = 0; k < 3; k++)
            {
                // 셋째와 넷째 채임에 맞춰 닿는다.
                float start = IsellaBody.Tugs[2] - .92f + .40f * k + .16f * Unit(seed, n, 360 + k), x = (t - start) / .92f;
                if (x is <= 0f or >= 1.2f) continue;
                var bend = Vector2.Lerp(flame, grip, .45f) + new Vector2((Unit(seed, n, 370 + k) - .5f) * 120f, 46f - 40f * k);
                for (int i = 0; i < steps; i++)
                {
                    float v = Math.Clamp(x - .30f * i / (steps - 1), 0f, 1f);
                    v *= v * (.45f + .55f * v);
                    path[i] = (1f - v) * (1f - v) * flame + 2f * v * (1f - v) * bend + v * v * grip + new Vector2(0f, 5f * MathF.Sin(v * 21f + n + k * 2f));
                }
                float fade = Smooth(x * 4f) * Smooth((1.2f - x) / .2f), near = Smooth((250f - Vector2.Distance(path[0], at)) / 170f);
                if (near > 0f) Ribbon(path, 2.1f * s, seed + n * .31f + k * .13f, fade * near * .75f, floorY);
                for (int i = 0; i < 7; i++)
                {
                    float w = Unit(seed, i + n * 7, 380 + k);
                    int j = 1 + (int)(w * (steps - 2));
                    var drift = new Vector2(MathF.Sin(t * 5f + w * 40f), MathF.Cos(t * 4f + w * 57f)) * 9f * s;
                    Spark(path[j] + drift, (path[j - 1] - path[j]) * 14f, .6f + .9f * Unit(seed, i, 390 + n), .50f + .40f * x, fade * (.85f - .5f * near), floorY, .012f);
                }
            }
        }
    }

    // 광란에 들기 직전, 사방의 불티가 몸으로 빨려 든다.
    private void Gather(Vector2 at, float s, float u, float seed, WorldFrame f)
    {
        var chest = at - new Vector2(0f, 58f * s * Lift);
        // 빛은 넓게 깔렸다가 몸으로 졸아들며 세진다.
        f.ShortLights.Add(new PointLight(at, 240f - 110f * Smooth(u), new Rgb(255, 120, 42), .30f + 1.35f * u * u, 50f));
        // 둘레 바닥에서 굵은 불길이 감겨 들어온다. 주인공의 불과 섞여도 누가 불을 모으는지 보인다.
        const int streams = 9, steps = 12;
        Span<Vector2> path = stackalloc Vector2[steps];
        for (int i = 0; i < streams; i++)
        {
            float born = .50f * ((i * 4 % streams) + Unit(seed, i, 24)) / streams, x = (u - born) / (.96f - born);
            if (x is <= 0f or >= 1f) continue;
            float turn = MathF.Tau * (i + .5f * Unit(seed, i, 25)) / streams, far = 135f + 60f * Unit(seed, i, 26);
            for (int k = 0; k < steps; k++)
            {
                float v = MathF.Max(0f, x - (.16f + .22f * x) * k / (steps - 1)), near = v * v * (.4f + .6f * v), a = turn + 1.9f * near;
                path[k] = Vector2.Lerp(at, chest, near) + new Vector2(MathF.Cos(a), MathF.Sin(a) * .5f) * (far * (1f - near)) - new Vector2(0f, 26f * MathF.Sin(MathF.PI * near));
            }
            Ribbon(path, (5.5f + 4f * x) * s, seed + i * .37f, Smooth(x * 4f) * (.6f + .4f * u), at.Y + 60f);
        }
        for (int i = 0; i < 130; i++)
        {
            float phase = Unit(seed, i, 20) + u * (1.5f + 1.4f * u);
            float x = phase - MathF.Floor(phase), born = u - x * .32f;
            if (born < 0f || u > .97f) continue;
            float turn = MathF.Tau * Unit(seed, i, 21 + (int)phase), far = 80f + 130f * Unit(seed, i, 22);
            Vector2 At(float v)
            {
                float r = far * (1f - v) * (1f - v), a = turn + 1.6f * v * v;
                return chest + new Vector2(MathF.Cos(a) * r, MathF.Sin(a) * r * .62f + 20f * (1f - v));
            }
            var p = At(x);
            Spark(p, (p - At(x - .02f)) / .05f, .7f + 1.1f * Unit(seed, i, 23), .42f + .55f * x, Smooth(x * 4f) * (.5f + .5f * u), at.Y + 60f, .045f);
        }
    }

    // 불덩이가 된 몸이 다음 자리로 건너간다. 화면 밖에서 갑자기 나타나지 않게 길을 보여 준다. low·high 는 떠날 때와 닿을 때의 높이.
    private void Comet(Vector2 from, Vector2 to, float s, float u, float seed, float low, float high, WorldFrame f, float force = 1f)
    {
        float floorY = MathF.Max(from.Y, to.Y) + 60f;
        Vector2 At(float v)
        {
            float e = Smooth(v);
            return Vector2.Lerp(from, to, e) - new Vector2(0f, (low + (high - low) * e + 34f * MathF.Sin(MathF.PI * v)) * Lift);
        }
        const int steps = 14;
        Span<Vector2> path = stackalloc Vector2[steps];
        float tail = MathF.Min(.42f, u);
        for (int i = 0; i < steps; i++) path[i] = At(u - tail * i / (steps - 1));
        float power = Smooth(u / .14f);
        Ribbon(path, 15f * s * MathF.Sqrt(force), seed, power * (.4f + .6f * force), floorY);
        var ground = Vector2.Lerp(from, to, Smooth(u));
        f.ShortLights.Add(new PointLight(ground, 150f, new Rgb(255, 128, 46), .55f * power * force, 90f));
        // 지나온 길에서 떨어지는 불티
        for (int i = 0; i < 46f * force; i++)
        {
            float born = Unit(seed, i, 30) * .96f, age = (u - born) * .5f;
            if (age < 0f || age > .42f) continue;
            var v = new Vector2((Unit(seed, i, 31) - .5f) * 90f, -30f + 60f * Unit(seed, i, 32));
            var at = At(born) + v * age + new Vector2(0f, 230f * age * age);
            Spark(at, v + new Vector2(0f, 460f * age), .6f + .9f * Unit(seed, i, 33), .92f - 1.5f * age, 1f - age / .42f, floorY);
        }
    }

    // ── 활과 단검의 빛 ────────────────────────────────────────

    /// <summary>광란에 든 정도(0~1). 터지는 순간 옮겨붙어 죽을 때까지 꺼지지 않는다.</summary>
    public static float Rage(Enemy e, PatternAbility? pattern) =>
        e.PhaseIdx == 0 ? 0f : Rousing(e, pattern) ? .8f * Smooth((e.Action.T - 1f) / .5f) : 1f;

    private static bool Rousing(Enemy e, PatternAbility? pattern) => pattern?.Def.Id == "frenzy" && e.Action.Stage == 0;

    // 활을 당긴 정도. 놓으면 금세 가시고, 잇달아 쏘는 동안에는 발마다 다시 차오른다.
    private static float Pull(World w, Enemy e, PatternAbility? pattern, float lag)
    {
        ref readonly var a = ref e.Action;
        if (pattern is null || !a.Active || pattern.Actions is [CinderDrop] or [Summon, ..] || pattern.Def.Id == "frenzy" || a.Stage == RetreatShot.EscapeStage) return 0f;
        if (BossWarningArt.Drawing(new(w, e), pattern, out float drawn)) return drawn;
        if (a.Stage == 0) return Math.Clamp((a.T - lag) / MathF.Max(.05f, pattern.Def.Telegraph?.Time ?? .5f), 0f, 1f);
        if (IsellaBody.Faltered(a, pattern.Def.Telegraph?.Time ?? 0f) is >= 0f and var spent) return MathF.Exp(-spent * 9f);
        if (a.ActionIndex < 0 || pattern.Actions is [.., CinderSnipe] && a.Sub != CinderSnipe.Loosed) return 0f;
        if (pattern.Actions[0] is Barrage { Params.Waves: > 1 } rapid && BossWarningArt.NextWave(rapid, w.Tick, a, out float next) > 0) return .45f + .55f * next;
        return MathF.Exp(-MathF.Max(0f, (w.Tick - a.BeginTick) * World.Dt - lag) * 7f);
    }

    private void Arm(Enemy e, PatternAbility? pattern, float interpolation, WorldFrame f)
    {
        var w = f.World;
        float lag = (1f - interpolation) * World.Dt, warning = pattern?.Def.Telegraph?.Time ?? 0f;
        var foot = Vector2.Lerp(e.PrevPos, e.Pos, interpolation);
        float seen = e.Life == LifeState.Emerging ? 0f : IsellaBody.Solid(e, warning) * (f.Fog ? FogMath.EnemyAlpha(w, e, f.StageTick, f.HeroDraw, foot) : 1f);
        if (seen < .05f) return;
        float rage = Rage(e, pattern), pull = Pull(w, e, pattern, lag), seed = StableHash.ToUnit(e.Id.Key), s = e.Def.Scale;
        float level = MathF.Min(1f, .52f * rage + (.62f + .1f * rage) * pull * pull) * seen;
        int frame = IsellaBody.Frame(e, pattern, w.Tick - 1);
        var kick = IsellaBody.Kick(e, pattern, w.Tick - 1);
        var body = foot - new Vector2(0f, IsellaBody.Height(e, warning));
        // 몸 뒤로 넘어간 쪽은 옅어진다.
        Vector2 At(IsellaBody.Spot spot, out float front)
        {
            var at = body + IsellaBody.Offset(e, frame, spot, out float ahead, kick);
            front = Math.Clamp(1f + (ahead + 1f) / 11f, .12f, 1f);
            return at;
        }
        var high = At(IsellaBody.Spot.High, out float highFront);
        var low = At(IsellaBody.Spot.Low, out float lowFront);
        var grip = At(IsellaBody.Spot.Grip, out float gripFront);
        var blade = At(IsellaBody.Spot.Blade, out float bladeFront);
        // 고개는 물리로 흔들려 자리표와 다르다. 지난 프레임에 그린 머리의 눈을 쓴다.
        var eye = At(IsellaBody.Spot.Face, out float eyeFront);
        if (_isella?.Eye(e.Id.Key, s, out float eyeAhead) is { } seenEye) (eye, eyeFront) = (body + seenEye, Math.Clamp(1f + (eyeAhead + 1f) / 11f, .12f, 1f));
        float floorY = foot.Y + 6f, eyes = rage, flare = 0f;
        if (Rousing(e, pattern))
        {
            // 불은 불줄기가 감긴 손에서 아래로 번지고 위 끝은 나머지 불길이 닿을 때 붙는다. 눈은 고개를 든 다음에 켜진다.
            float t = e.Action.T - lag;
            (lowFront, gripFront, highFront) = (lowFront * Smooth((t - 1.0f) / .4f), gripFront * Smooth((t - IsellaBody.Tugs[0] + .05f) / .3f), highFront * Smooth((t - 2.2f) / .6f));
            eyes = Smooth((t - IsellaBody.Kindle) / .10f);
            flare = t < IsellaBody.Kindle ? 0f : MathF.Exp((IsellaBody.Kindle - t) * 3.2f);
        }
        if (rage > 0f)
        {
            var trace = _traces.Find(t => t.Id == e.Id);
            if (trace is null) _traces.Add(trace = new Trace { Id = e.Id, Tick = int.MinValue / 2 });
            trace.Push(f.StageTick, high, low, eye);
            bool stabbing = pattern?.Actions is [CinderDrop] && e.Action is { Stage: 1, Sub: CinderDrop.Dropping };
            Ribbon(trace.High, 8f * s, seed, .85f * rage * seen * highFront, floorY);
            Ribbon(trace.Low, 8f * s, seed + .37f, .85f * rage * seen * lowFront, floorY);
            if (stabbing)
            {
                // 휘두른 호를 따라 남고, 다음 장으로 넘어가기 전까지 꼬리부터 칼끝으로 거두어진다.
                float held = Math.Clamp((e.Action.T - lag) / F - (frame - IsellaBody.Struck(frame)), 0f, 1f), back = MathF.Min(1.9f - held, IsellaBody.SwingReach(frame, 2));
                if (back > .05f)
                {
                    Span<Vector2> arc = stackalloc Vector2[18];
                    for (int i = 0; i < arc.Length; i++) arc[i] = body + IsellaBody.Swing(e, frame, back * i / (arc.Length - 1) * .9999f);
                    Ribbon(arc, 8f * s, seed + .71f, rage * seen * bladeFront, floorY);
                }
            }
            if (eyeFront > .9f)
            {
                Ribbon(trace.Eye, 4.5f * s, seed + .53f, .9f * eyes * seen, floorY);
                // 두 불티를 맞대어 양끝이 가늘어지는 눈매로 만든다.
                Spark(eye - new Vector2(1.1f * s, 0f), new Vector2(-46f - 420f * flare, 9f), (.8f + 1.1f * flare) * s, .92f, (.62f + .38f * flare) * eyes * seen, floorY);
                Spark(eye + new Vector2(1.1f * s, 0f), new Vector2(46f + 420f * flare, -9f), (.8f + 1.1f * flare) * s, .92f, (.62f + .38f * flare) * eyes * seen, floorY);
            }
            if (stabbing) Beam(At(IsellaBody.Spot.Hand, out _), blade, blade, seed + .2f, rage * seen, bladeFront, bladeFront, bladeFront, 2f, floorY);
        }
        if (e.PhaseIdx == 0)
        {
            Span<IsellaFleshArt.ArrowTip> tips = stackalloc IsellaFleshArt.ArrowTip[IsellaRig.Arrows];
            int count = _isella?.Heads(frame, e.Facing, kick, s, tips) ?? 0;
            for (int i = 0; i < count; i++) tips[i] = new(body + tips[i].At, tips[i].Way, Math.Clamp(1f + (tips[i].Ahead + 1f) / 11f, .35f, 1f));
            Ember(e, pattern, pull, lag, seen, seed, s, foot, floorY, tips[..count], f);
            return;
        }
        if (level < .03f) return;
        Beam(high, grip, low, seed, level, highFront, gripFront, lowFront, 0f, floorY);
        float taut = MathF.Max(.55f * rage, pull) * seen;
        if (taut > .05f)
        {
            var nock = At(IsellaBody.Spot.Nock, out float nockFront);
            Beam(high, nock, nock, seed + .1f, taut, highFront, nockFront, nockFront, 1f, floorY);
            Beam(low, nock, nock, seed + .6f, taut, lowFront, nockFront, nockFront, 1f, floorY);
        }
        f.ShortLights.Add(new PointLight(foot + new Vector2(grip.X - foot.X, 4f), 120f + 90f * level, new Rgb(255, 128, 46), .95f * level * (.92f + .08f * MathF.Sin(_time * 19f)), 52f));
        // 활대에서 떨어져 나오는 불티
        var bend = 2f * grip - (high + low) * .5f;
        Vector2 Along(float u) => (1f - u) * (1f - u) * high + 2f * u * (1f - u) * bend + u * u * low;
        int motes = (int)(8f + 14f * level);
        for (int i = 0; i < motes; i++)
        {
            float phase = _time * (1.3f + 1.1f * Unit(seed, i, 200)) + Unit(seed, i, 201), x = phase - MathF.Floor(phase), u = Unit(seed, i, 202 + (int)MathF.Floor(phase) % 512);
            var at = Along(u) + new Vector2((Unit(seed, i, 203) - .5f) * 30f * x + 4f * MathF.Sin(phase * 5f), 6f * x - 30f * x * x);
            Spark(at, new Vector2((Unit(seed, i, 203) - .5f) * 60f, 14f - 80f * x), .5f + .8f * Unit(seed, i, 204), 1f - .62f * x, level * (1f - x) * (u < .5f ? highFront : lowFront), floorY);
        }
        if (pull < .25f || e.Action.Stage == 1 && pattern?.Actions is not [.., CinderSnipe]) return;
        // 당기는 동안 둘레의 불티가 화살촉으로 모여든다.
        var tip = At(IsellaBody.Spot.Tip, out float tipFront);
        float gather = (pull - .25f) / .75f;
        for (int i = 0; i < 26; i++)
        {
            float phase = _time * (1.7f + .9f * Unit(seed, i, 210)) + Unit(seed, i, 211), x = phase - MathF.Floor(phase);
            float turn = MathF.Tau * Unit(seed, i, 212 + (int)MathF.Floor(phase) % 512), far = (26f + 40f * Unit(seed, i, 213)) * s;
            Vector2 In(float v) => tip + new Vector2(MathF.Cos(turn + 1.9f * v), MathF.Sin(turn + 1.9f * v) * .8f) * (far * (1f - v) * (1f - v));
            var at = In(x);
            Spark(at, (at - In(x - .03f)) / .06f, .5f + .8f * Unit(seed, i, 214), .45f + .55f * x, Smooth(x * 4f) * gather * seen * tipFront, floorY, .03f);
        }
        f.ShortLights.Add(new PointLight(foot + new Vector2(tip.X - foot.X, 6f), 90f + 90f * gather, new Rgb(255, 146, 60), 1.1f * gather * gather * seen, 56f));
    }

    // 놓을 때까지 남은 시간(초). 쏘는 중이 아니면 음수.
    private static float Left(World w, Enemy e, PatternAbility? pattern, float lag)
    {
        ref readonly var a = ref e.Action;
        if (pattern is null || !a.Active || pattern.Actions is [CinderDrop] or [Summon, ..] || pattern.Def.Id == "frenzy") return -1f;
        float t = a.T - lag, warning = pattern.Def.Telegraph?.Time ?? 0f;
        if (a.Stage == RetreatShot.EscapeStage) return IsellaBody.LeapShot - t;
        if (pattern.Actions is [RetreatShot]) return a.Stage > 1 ? -1f : IsellaBody.LeapShot - t + (a.Stage == 0 ? warning : 0f);
        if (a.Stage == 0) return MathF.Max(0f, warning - t);
        return a.Stage == 1 && pattern.Actions[0] is Barrage { Params.Waves: > 1 } rapid && BossWarningArt.NextWave(rapid, w.Tick, a, out float next) > 0 ? (1f - next) * IsellaBody.VolleyBeat(e) : -1f;
    }

    // 1페이즈의 활은 빛나지 않는다. 당기는 동안 시위에 건 화살촉마다 불씨가 옅게 붙어 있다가, 놓기 0.36초 전부터 달아올라 곧 쏜다는 것을 알린다. 그만두면 사그라든다.
    private void Ember(Enemy e, PatternAbility? pattern, float pull, float lag, float seen, float seed, float s, Vector2 foot, float floorY, ReadOnlySpan<IsellaFleshArt.ArrowTip> tips, WorldFrame f)
    {
        float left = Left(f.World, e, pattern, lag);
        bool faltered = pattern is not null && IsellaBody.Faltered(e.Action, pattern.Def.Telegraph?.Time ?? 0f) >= 0f;
        if (tips.IsEmpty || left < 0f && !faltered) return;
        float hot = faltered ? pull : Smooth((.36f - left) / .16f), lit = MathF.Max(.30f * Smooth((pull - .35f) / .4f), hot) * seen;
        if (lit < .03f) return;
        float middle = 0f, shown = 0f;
        foreach (var (tip, way, front) in tips)
        {
            (middle, shown, seed) = (middle + tip.X / tips.Length, shown + front / tips.Length, seed + .137f);
            // 달군 촉: 끝으로 뾰족한 앞쪽과 살대를 따라 식어 가는 뒤쪽을 맞댄다. 거기서 불티가 떨어져 나온다.
            float beat = lit * front * (.9f + .1f * MathF.Sin(_time * 23f + seed * 40f)), wide = (.9f + .7f * hot) * s, warm = .56f + .20f * hot;
            Spark(tip - way * (1.6f * s), way * -110f, wide, warm, beat, floorY, .022f * s);
            Spark(tip - way * (6.5f * s), way * 200f, wide, warm - .10f, .8f * beat, floorY, .022f * s);
            for (int i = 0; i < 4; i++)
            {
                float phase = _time * (1.4f + .8f * Unit(seed, i, 220)) + Unit(seed, i, 221), x = phase - MathF.Floor(phase), side = Unit(seed, i, 222 + (int)MathF.Floor(phase) % 512) - .5f;
                Spark(tip + new Vector2(side * 9f * x + 1.5f * MathF.Sin(phase * 6f), -15f * x) * s, new Vector2(side * 22f, -34f), .5f + .5f * Unit(seed, i, 223), .80f - .50f * x, lit * front * (1f - x), floorY, .010f);
            }
        }
        f.ShortLights.Add(new PointLight(foot + new Vector2(middle - foot.X, 6f), 54f + 20f * hot, new Rgb(255, 120, 44), (.12f + .46f * hot) * seen * shown, 40f));
    }

    // 달아오른 무기의 선. kind 0 = 활대(가운데를 지나 휜다), 1 = 시위, 2 = 칼날.
    private void Beam(Vector2 from, Vector2 mid, Vector2 to, float seed, float level, float a0, float a1, float a2, float kind, float floorY)
    {
        bool arc = kind == 0f;
        int steps = arc ? 16 : 2;
        var bend = 2f * mid - (from + to) * .5f;
        float half = arc ? 26f : kind == 1f ? 12f : 18f, length = arc ? Vector2.Distance(from, mid) + Vector2.Distance(mid, to) : Vector2.Distance(from, to);
        if (length < 3f) return;
        XnaVector4 b = new(floorY, level, kind, 0f);
        Vector2 At(float u) => arc ? (1f - u) * (1f - u) * from + 2f * u * (1f - u) * bend + u * u * to : Vector2.Lerp(from, to, u);
        // 끝이 잘려 보이지 않게 조금 더 뻗는다.
        float spare = arc ? .05f : 0f;
        for (int i = 0; i <= steps; i++)
        {
            float u = -spare + (1f + 2f * spare) * i / steps;
            var dir = MathX.NormalizeOr(At(u + .02f) - At(u - .02f), new Vector2(0f, 1f));
            var side = new Vector2(-dir.Y, dir.X) * half;
            XnaVector4 c = new(arc ? u < .5f ? a0 + (a1 - a0) * Math.Clamp(u * 2f, 0f, 1f) : a1 + (a2 - a1) * Math.Clamp(u * 2f - 1f, 0f, 1f) : a0 + (a2 - a0) * u, 0f, 0f, 0f);
            int l = _limb.Add(new Vertex(At(u) - side, new(u, -half, length, seed), b, c)), r = _limb.Add(new Vertex(At(u) + side, new(u, half, length, seed), b, c));
            if (i > 0) _limb.Quad(l - 2, r - 2, l, r);
        }
    }

    // ── 불비와 저격이 지나간 길 ─────────────────────────────────

    // 저격선. 조준을 멈추는 순간(진행률 .8) 길 전체가 한 번 번쩍인다.
    private void Lane(Enemy e, WorldFrame f)
    {
        _marks.Clear();
        BossWarningArt.Collect(f.World, e, _marks);
        float fade = f.Fog ? FogMath.EnemyAlpha(f.World, e, f.StageTick, f.HeroDraw, e.Pos) : 1f;
        foreach (var m in _marks)
        {
            if (m.Kind != BossMarkKind.Lance) continue;
            float length = Vector2.Distance(m.From, m.To), half = m.Size * 1.35f, flash = m.Progress < .8f ? 0f : MathF.Exp(-(m.Progress - .8f) * 16f);
            var dir = (m.To - m.From) / MathF.Max(1f, length);
            var side = new Vector2(-dir.Y, dir.X) * half;
            XnaVector4 b = new(length, m.Size, fade * Smooth(m.Progress / .10f), flash);
            int Corner(float along, float v) => _lane.Add(new Vertex(m.From + dir * along + side * v, new(along, v * half, m.Progress, StableHash.ToUnit(e.Id.Key)), b, default));
            _lane.Quad(Corner(-6f, -1f), Corner(-6f, 1f), Corner(length + 6f, -1f), Corner(length + 6f, 1f));
        }
    }

    // 하늘로 겨눈 활에서 화살이 갈라져 치솟는다.
    private void Launch(Enemy e, Vector2 at, float since, int count, WorldFrame f)
    {
        if (since is < 0f or > .5f) return;
        float seed = StableHash.ToUnit(StableHash.Of(e.Id.Key, (uint)e.Action.BeginTick, 11u)), glow = MathF.Exp(-since * 13f), force = Force(e);
        var tip = at + IsellaBody.Offset(e, IsellaBody.Of(e).Rain.At(0f), IsellaBody.Spot.Tip);
        if (glow > .03f) f.ShortLights.Add(new PointLight(at, 210f, new Rgb(255, 140, 54), 1.5f * glow * force, 110f));
        Span<Vector2> path = stackalloc Vector2[8];
        for (int i = 0; i < count; i++)
        {
            float t = since - .010f * i, lean = (i - (count - 1) * .5f) / MathF.Max(1, count - 1) * .62f + .10f * (Unit(seed, i, 0) - .5f);
            if (t <= 0f) continue;
            var dir = new Vector2(MathF.Sin(lean) + e.Action.Dir.X * .16f, -MathF.Cos(lean));
            for (int k = 0; k < path.Length; k++) path[k] = tip + dir * (1350f * MathF.Max(0f, t - .0145f * k));
            Ribbon(path, 6.5f * MathF.Sqrt(force), Unit(seed, i, 1), Smooth(t / .02f) * Smooth((.5f - t) / .12f), at.Y + 60f);
        }
        for (int i = 0; i < 40f * force; i++)
        {
            float life = .14f + .34f * Unit(seed, i, 2);
            if (since > life) continue;
            float turn = -MathF.PI * .5f + (Unit(seed, i, 3) - .5f) * 2.3f, pace = 90f + 420f * Unit(seed, i, 4);
            var vel = MathX.FromAngle(turn) * pace;
            float ebb = MathF.Exp(-5f * since);
            Spark(tip + vel * (1f - ebb) / 5f + new Vector2(0f, 190f * since * since), vel * ebb + new Vector2(0f, 380f * since), .6f + .9f * Unit(seed, i, 5), 1.02f - .7f * since / life, 1f, at.Y + 60f);
        }
    }

    private void Emit(Pit p, WorldFrame f)
    {
        if (p.Spots.Length > 0)
        {
            Run(p, f);
            return;
        }
        float t = MathF.Min(_time - p.Burst, p.Popped ? 100f : -.0005f), ebb = p.Live || p.Popped ? 1f : Math.Clamp(1f - (_time - p.Seen) / .25f, 0f, 1f);
        if (p.Popped) t = MathF.Max(0f, t);
        float floorY = p.At.Y + 14f, open, heat, fade = ebb, soot;
        bool arrow = p.Planted >= 0f;
        if (t < 0f)
        {
            float u = arrow ? (t + p.Planted) / p.Planted : 1f + t / p.Duration;
            if (arrow) Descend(p, t + p.Planted, u, ebb, floorY, f);
            // 꽂힌 자리에서 금이 달려 나가고, 터지기 직전에 끝까지 벌어지며 희게 달아오른다.
            open = u <= 0f ? 0f : arrow ? .62f * (1f - MathF.Exp(-(t + p.Planted) * 16f)) + .38f * u * u : Smooth(u);
            // 내 주문의 불은 처음에 가장 밝고 식어 간다. 여기는 거꾸로 붉게 죽어 있다가 터지기 직전에 치솟는다.
            heat = u <= 0f ? 0f : arrow ? .34f + .30f * u + .56f * MathF.Pow(u, 4f) : .42f + .58f * u * u;
            float omen = Smooth((p.Duration + t) / .18f) * ebb;
            if (arrow) Draw(p, 1f + t / p.Duration, omen, f);
            // 바닥의 가장자리를 따라 재가 피어오른다.
            for (int i = 0; i < (arrow ? 7 : 16); i++)
            {
                float phase = _time * (1.1f + .7f * Unit(p.Seed, i, 0)) + Unit(p.Seed, i, 1), x = phase - MathF.Floor(phase);
                float turn = MathF.Tau * Unit(p.Seed, i, 2 + 40 * (int)MathF.Floor(phase)), far = p.Radius * (.80f + .18f * Unit(p.Seed, i, 3));
                var at = p.At + new Vector2(MathF.Cos(turn + .35f * x), MathF.Sin(turn + .35f * x)) * far - new Vector2(0f, 24f * x);
                Spark(at, new Vector2(-MathF.Sin(turn) * 22f, MathF.Cos(turn) * 22f - 24f), .7f + .7f * Unit(p.Seed, i, 4), .78f - .45f * x, omen * MathF.Sin(MathF.PI * x), at.Y + 30f);
            }
            if (heat > 0f) f.ShortLights.Add(new PointLight(p.At, p.Radius * 1.7f, new Rgb(255, 112, 36), (arrow ? 1.05f : .45f) * heat * heat * ebb, 12f));
            soot = arrow ? .85f * Smooth((p.Duration + t) / OmenTime) : 0f;
        }
        else
        {
            (open, heat, soot) = (1.15f, MathF.Exp(-t * 2.5f), p.Planted >= 0f ? 1f : Smooth(t / .05f));
            fade = Smooth((ScorchLife - t) / 1.2f);
            Erupt(p, t, floorY, f);
        }
        if (MathF.Max(open, soot) <= .01f || fade <= .01f) return;
        XnaVector4 b = new(heat, fade, soot, p.Radius);
        int Corner(float u, float v) => _scorch.Add(new Vertex(p.At + new Vector2(u, v) * p.Radius * 1.25f, new(u * 1.25f, v * 1.25f, open, p.Seed), b, default));
        _scorch.Quad(Corner(-1f, -1f), Corner(-1f, 1f), Corner(1f, -1f), Corner(1f, 1f));
    }

    // 둘레의 불티가 바닥을 훑으며 화살이 떨어질 한가운데로 빨려 든다. 때가 가까울수록 잦고 빠르다.
    private void Draw(Pit p, float k, float omen, WorldFrame f)
    {
        k = Math.Clamp(k, 0f, 1f);
        float run = 1.5f * k + 1.9f * k * k;
        for (int i = 0; i < 18; i++)
        {
            float phase = run * (.8f + .5f * Unit(p.Seed, i, 70)) + Unit(p.Seed, i, 71), x = phase - MathF.Floor(phase);
            int turnKey = 72 + 40 * (int)MathF.Floor(phase);
            // 가운데로 갈수록 빨라지고, 조금 휘어 든다.
            float far = p.Radius * (.96f - .90f * x * x), turn = MathF.Tau * Unit(p.Seed, i, turnKey) + .55f * x;
            Vector2 dir = new(MathF.Cos(turn), MathF.Sin(turn));
            var at = p.At + dir * far - new Vector2(0f, 7f * MathF.Sin(MathF.PI * x));
            var vel = (-dir * (1.8f * x) + new Vector2(-dir.Y, dir.X) * .30f) * (p.Radius * (.8f + 1.0f * k));
            Spark(at, vel, .6f + .5f * Unit(p.Seed, i, 73), .46f + .22f * x * k, omen * Smooth(x / .15f) * Smooth((1f - x) / .08f), at.Y + 30f);
        }
    }

    // 불꼬리를 끌고 내리꽂혀, 박힌 채로 타오른다.
    private void Descend(Pit p, float landed, float u, float ebb, float floorY, WorldFrame f)
    {
        if (landed < -AshRainArt.Flight) return;
        Span<Vector2> path = stackalloc Vector2[9];
        float left = MathF.Max(0f, -landed), reach = landed < 0f ? .150f : .150f * MathF.Exp(-landed * 15f);
        for (int i = 0; i < path.Length; i++)
        {
            var foot = AshRainArt.Path(p.At, p.Seed, left + .004f + reach * i / (path.Length - 1), out float lift);
            path[i] = foot - new Vector2(0f, lift);
        }
        Ribbon(path, 11f, p.Seed, Smooth((AshRainArt.Flight + landed) / .05f) * (landed < 0f ? 1f : MathF.Exp(-landed * 12f)) * ebb, floorY + 30f);
        if (landed < 0f) return;
        float glow = MathF.Exp(-landed * 15f);
        if (glow > .03f) f.ShortLights.Add(new PointLight(p.At, 130f, new Rgb(255, 150, 62), 1.3f * glow * p.Power, 10f));
        for (int i = 0; i < 20f * p.Power; i++)
        {
            float life = .12f + .24f * Unit(p.Seed, i, 10);
            if (landed > life) continue;
            float turn = MathF.Tau * Unit(p.Seed, i, 11), pace = 60f + 230f * Unit(p.Seed, i, 12), up = 90f + 210f * Unit(p.Seed, i, 13), drag = (1f - MathF.Exp(-5f * landed)) / 5f;
            var run = new Vector2(MathF.Cos(turn), MathF.Sin(turn) * .5f) * pace;
            Spark(p.At + run * drag - new Vector2(0f, MathF.Max(0f, up * landed - 420f * landed * landed)), run * MathF.Exp(-5f * landed) - new Vector2(0f, up - 840f * landed), .6f + .7f * Unit(p.Seed, i, 14), 1f - .6f * landed / life, ebb, floorY + 20f);
        }
        for (int i = 0; i < 5; i++)
        {
            float x = landed / (.34f + .22f * Unit(p.Seed, i, 15));
            if (x >= 1f) continue;
            float turn = MathF.Tau * (i + Unit(p.Seed, i, 16)) / 5f, r = 6f + 26f * (1f - MathF.Exp(-4f * x));
            Smoke(p.At + new Vector2(MathF.Cos(turn) * r, MathF.Sin(turn) * r * .5f - 4f - 8f * x), 8f + 11f * x, x, Unit(p.Seed, i, 17), .5f * Smooth(x / .1f) * (1f - x) * ebb, 0f, .9f, floorY + 20f, .7f);
        }
        // 박힌 화살을 타고 오르는 불. 터질 때가 가까울수록 세차다.
        for (int i = 0; i < 12; i++)
        {
            float phase = landed * (2.4f + 1.8f * Unit(p.Seed, i, 18)) + Unit(p.Seed, i, 19), x = phase - MathF.Floor(phase);
            if (phase - x < 1f && landed < .04f) continue;
            float sway = (Unit(p.Seed, i, 20) - .5f) * 16f;
            Spark(p.At + new Vector2(sway * (.4f + x), -4f - (26f + 40f * u) * x), new Vector2(sway * .6f, -110f - 90f * u), .7f + .8f * Unit(p.Seed, i, 21), .98f - .5f * x, ebb * (1f - x) * (.35f + .65f * u), floorY + 20f);
        }
    }

    // 바닥이 터져 오른다. 불길이 먼저 솟고, 불붙은 돌조각이 꼬리를 끌며 튀고, 늦게 검은 연기가 남는다.
    private void Erupt(Pit p, float t, float floorY, WorldFrame f)
    {
        float r = p.Radius, flash = MathF.Exp(-t * 8f);
        if (flash > .02f) f.ShortLights.Add(new PointLight(p.At, r * 3.6f, new Rgb(255, 146, 58), 1.7f * flash * p.Power, 34f));
        if (t < BlastLife)
        {
            XnaVector4 b = new(floorY + 24f, p.Power, 0f, 0f);
            const float left = 1.75f, top = 2.75f, low = 1.0f;
            int Corner(float u, float v) => _blast.Add(new Vertex(p.At + new Vector2(u, v) * r, new(u, v, t, p.Seed), b, default));
            _blast.Quad(Corner(-left, -top), Corner(-left, low), Corner(left, -top), Corner(left, low));
        }
        Span<Vector2> path = stackalloc Vector2[7];
        for (int i = 0; i < 9f * p.Power; i++)
        {
            float life = .34f + .34f * Unit(p.Seed, i, 30);
            if (t > life) continue;
            float turn = MathF.Tau * (i + .8f * Unit(p.Seed, i, 31)) / 9f, pace = r * (1.3f + 2.1f * Unit(p.Seed, i, 32)), up = 190f + 210f * Unit(p.Seed, i, 33);
            var run = new Vector2(MathF.Cos(turn), MathF.Sin(turn) * .5f) * pace;
            for (int k = 0; k < path.Length; k++)
            {
                float s = MathF.Max(0f, t - .017f * k);
                path[k] = p.At + run * s - new Vector2(0f, 6f + MathF.Max(0f, up * s - 480f * s * s));
            }
            Ribbon(path, 4.2f + 3.6f * Unit(p.Seed, i, 34), Unit(p.Seed, i, 35), 1.1f * Smooth((life - t) / (life * .6f)), floorY + 60f);
        }
        for (int i = 0; i < 52f * p.Power; i++)
        {
            float life = .24f + .62f * Unit(p.Seed, i, 40);
            if (t > life) continue;
            float turn = MathF.Tau * Unit(p.Seed, i, 41), pace = r * (.8f + 5.6f * Unit(p.Seed, i, 42) * Unit(p.Seed, i, 43)), up = 70f + 330f * Unit(p.Seed, i, 44), ebb = MathF.Exp(-3f * t), drag = (1f - ebb) / 3f;
            var run = new Vector2(MathF.Cos(turn), MathF.Sin(turn) * .5f) * pace;
            Spark(p.At + run * drag - new Vector2(0f, 8f + MathF.Max(-8f, up * drag - 210f * t * t)), run * ebb - new Vector2(0f, up * ebb - 420f * t), .7f + 1.1f * Unit(p.Seed, i, 45), 1.04f - .8f * t / life, 1f - MathF.Pow(t / life, 3f), floorY + 60f);
        }
        for (int i = 0; i < 8; i++)
        {
            bool dust = i >= 5;
            float x = (t - (dust ? 0f : .09f + .10f * Unit(p.Seed, i, 50))) / ((dust ? .5f : .75f) + .5f * Unit(p.Seed, i, 51));
            if (x is <= 0f or >= 1f) continue;
            float grow = 1f - MathF.Exp(-3.6f * x), turn = MathF.Tau * Unit(p.Seed, i, 52);
            var at = dust ? p.At + new Vector2(MathF.Cos(turn), MathF.Sin(turn) * .5f) * (r * (.25f + .85f * grow)) - new Vector2(0f, 6f + 8f * x)
                : p.At + new Vector2((Unit(p.Seed, i, 53) - .5f) * r * (.7f + .7f * grow), -r * (.25f + (.5f + .9f * Unit(p.Seed, i, 54)) * grow) - 22f * x);
            Smoke(at, r * (dust ? .22f + .26f * grow : .26f + .34f * grow), x, Unit(p.Seed, i, 55), (dust ? .36f : .50f) * Smooth(x / .12f) * (1f - x) * (1f - x), dust ? 0f : .95f * MathF.Exp(-t * 5f), dust ? .85f : 0f, floorY + 40f, dust ? .7f : 1f);
        }
        // 식어 가는 자리에서 오르는 잔불
        for (int i = 0; i < 12; i++)
        {
            float born = .25f + 1.3f * Unit(p.Seed, i, 60), x = (t - born) / (.5f + .5f * Unit(p.Seed, i, 61));
            if (x is <= 0f or >= 1f) continue;
            float turn = MathF.Tau * Unit(p.Seed, i, 62), far = r * .7f * Unit(p.Seed, i, 63), sway = 9f * MathF.Sin(x * 5f + i);
            Spark(p.At + new Vector2(MathF.Cos(turn) * far + sway, MathF.Sin(turn) * far * .6f - 46f * x), new Vector2(sway, -50f), .6f + .6f * Unit(p.Seed, i, 64), .80f - .5f * x, MathF.Sin(MathF.PI * x), floorY + 30f);
        }
        if (t >= .36f) return;
        float wide = r * 1.9f, power = 1.9f * p.Power * MathF.Exp(-t * 6f);
        int Edge(float u, float v) => _blastBend.Add(new Vertex(p.At + new Vector2(u, v * .5f) * wide, new(u, v, t, power), default, default));
        _blastBend.Quad(Edge(-1f, -1f), Edge(-1f, 1f), Edge(1f, -1f), Edge(1f, 1f));
    }

    // ── 난타 ─────────────────────────────────────────────────

    private void Emit(Flurry s, WorldFrame f, KnightSlash slash)
    {
        float since = _time - s.Burst, t = since < 0f ? since * s.Pace : since;   // 터지기 전은 그림의 시계로 잰다
        bool gone = !s.Popped && since > 0f;
        float ebb = s.Live || s.Popped ? 1f : Math.Clamp(1f - (_time - s.Seen) / .25f, 0f, 1f);
        if (gone) since = -.001f;
        Fall(s, t, f);
        float front = MathF.Max(s.At.Y, s.Point.Y) + 6f;
        float charge = MathF.Pow(Math.Clamp(1f + t / Tighten, 0f, 1f), 1.6f);
        if (since < 0f) Inhale(s, t, ebb, f);
        for (int cut = 0; cut < IsellaBody.Cuts; cut++) Slash(s, cut, t, since, charge, ebb, front, f, slash);
        if (s.Popped) Burst(s, since, f);
    }

    // 자국이 모두 그어지면 터질 자리 전체에서 불티가 빨려 든다. 자국만으로는 언제 어디까지 위험한지 알기 어렵다.
    private void Inhale(Flurry s, float t, float ebb, WorldFrame f)
    {
        float u = 1f + t / Tighten;
        if (u is <= 0f or >= 1f) return;
        var heart = s.At - new Vector2(0f, 40f * s.Scale * Lift);
        for (int i = 0; i < 84f * s.Power; i++)
        {
            // 늦게 떠날수록 빨라 터지는 순간에 함께 닿는다.
            float born = .62f * Unit(s.Seed, i, 141), x = (u - born) / (1f - born);
            if (x <= 0f) continue;
            float turn = MathF.Tau * Unit(s.Seed, i, 142), far = s.Radius * (.78f + .30f * Unit(s.Seed, i, 143)), high = 34f * Unit(s.Seed, i, 144);
            var from = s.Point + new Vector2(MathF.Cos(turn) * far, MathF.Sin(turn) * far * .5f - high);
            var way = heart - from;
            var bow = new Vector2(-way.Y, way.X) * (.10f + .14f * Unit(s.Seed, i, 145));
            float gone = x * x * (.35f + .65f * x);
            Spark(from + way * (.94f * gone) + bow * (4f * gone * (1f - gone)), way * (.7f + 3.6f * x) + bow * (1f - 2f * gone), .7f + 1.1f * Unit(s.Seed, i, 146), .42f + .55f * x, Smooth(x * 5f) * ebb,
                MathF.Max(s.At.Y, from.Y) + 40f, .032f);
        }
    }

    // 자국이 가운데로 오므라든 정도. 터지면 단숨에 제자리로 벌어진다.
    private static float Taut(float t, float since) => since < 0f ? Tightest * Smooth(1f + t / Tighten) : Tightest * MathF.Exp(-since * 26f);

    private Vector2 Mark(Flurry s, int cut, float along, out Vector2 floor)
    {
        var at = IsellaBody.Project(IsellaBody.CutPoint(cut, along), s.Facing, s.Scale, out floor);
        floor += s.At;
        return s.At + at;
    }

    private void Slash(Flurry s, int cut, float t, float since, float charge, float ebb, float floorY, WorldFrame f, KnightSlash slash)
    {
        float passed = t - IsellaBody.CutTimes[cut] + Swing * .5f;   // 칼이 이 자국을 긋기 시작한 뒤(그림의 시계)
        float popped = since < 0f ? -1f : since - cut * Ripple;
        if (passed <= 0f || popped >= BurstLife + .1f) return;
        Wind(s, cut, passed, ebb, floorY, slash);
        float length = 0f;
        for (int i = 0; i <= Along; i++)
        {
            _line[i] = Mark(s, cut, (float)i / Along, out _);
            if (i > 0) length += Vector2.Distance(_line[i - 1], _line[i]);
        }
        if (Taut(t, since) is > .001f and var taut)
        {
            // 당겨진 줄처럼 가늘게 떨며 가운데로 모인다.
            var core = s.At - new Vector2(0f, 40f * s.Scale * Lift);
            float shiver = since < 0f ? 1.5f * taut / Tightest * MathF.Sin(_time * 150f + cut * 2.1f) : 0f;
            for (int i = 0; i <= Along; i++) _line[i] += (core - _line[i]) * taut + new Vector2(0f, shiver * MathF.Sin(MathF.PI * i / Along));
        }
        float seed = Unit(s.Seed, cut, 40);
        var heart = Vector2.Lerp(s.At + IsellaBody.Project(IsellaBody.CutHeart(cut), s.Facing, s.Scale, out _), s.At - new Vector2(0f, 40f * s.Scale * Lift), Taut(t, since));
        var chord = _line[Along] - _line[0];
        var bulge = _line[Along / 2] - heart;
        float side = chord.X * bulge.Y - chord.Y * bulge.X > 0f ? 1f : -1f;
        for (int i = 0; i <= Along; i++)
        {
            float u = (float)i / Along, age = (passed - u * Swing) / s.Pace;
            var dir = MathX.NormalizeOr(_line[Math.Min(i + 1, Along)] - _line[Math.Max(i - 1, 0)], chord);
            var inward = new Vector2(dir.Y, -dir.X) * side;
            for (int k = 0; k <= Across; k++)
            {
                float d = -Outside + (Outside + Inside) * k / Across;
                var v = new Vertex(_line[i] + inward * d, new(u, d, length, seed), new(floorY, age, popped, charge), new(inward.X, inward.Y, ebb, s.Power));
                int at = _cut.Add(v), bend = _cutBend.Add(v);
                if (i == 0 || k == 0) continue;
                const int row = Across + 1;
                _cut.Quad(at - row - 1, at - 1, at - row, at);
                _cutBend.Quad(bend - row - 1, bend - 1, bend - row, bend);
            }
        }
        // 칼끝에서 튀는 불티. 긋는 쪽으로 날아간다.
        for (int i = 0; i < 13f * s.Power; i++)
        {
            float u = .15f + .8f * Unit(s.Seed, i, 50 + cut), age = (passed - u * Swing) / s.Pace, life = .12f + .26f * Unit(s.Seed, i, 60 + cut);
            if (age < 0f || age > life) continue;
            var from = Mark(s, cut, u, out _);
            var dir = MathX.NormalizeOr(Mark(s, cut, MathF.Min(1f, u + .05f), out _) - from, new Vector2(1f, 0f));
            var vel = dir * (150f + 330f * Unit(s.Seed, i, 70 + cut)) + new Vector2(0f, -70f * Unit(s.Seed, i, 80 + cut));
            var at = from + vel * age * (1f - .9f * age) + new Vector2(0f, 330f * age * age);
            Spark(at, vel * (1f - 1.8f * age) + new Vector2(0f, 660f * age), .6f + .8f * Unit(s.Seed, i, 90 + cut), 1f - .6f * age / life, ebb, floorY + 40f);
        }
        if (popped < 0f)
        {
            float flash = passed < .10f ? MathF.Exp(-passed / .03f) : 0f, held = .16f + .5f * charge;
            _ = Mark(s, cut, .5f, out var under);
            float power = (.7f * flash + (cut % 2 == 0 ? held * .5f : 0f)) * ebb * s.Power;
            if (power > .03f) f.ShortLights.Add(new PointLight(under, 120f, new Rgb(255, 128, 46), power, 60f));
        }
    }

    // 단검이 가른 바람. 문지기 기사의 검과 같은 유리 띠를 단검 크기로 얇게 쓴다. 자국이 오므라들어도 바람은 베인 자리에 머물다 사라진다.
    private void Wind(Flurry s, int cut, float passed, float ebb, float floorY, KnightSlash slash)
    {
        float head = MathF.Min(1f, passed / Swing);
        if ((passed - Swing) / s.Pace >= WindLife) return;
        var heart = s.At + IsellaBody.Project(IsellaBody.CutHeart(cut), s.Facing, s.Scale, out _);
        Vector2 first = Mark(s, cut, 0f, out _), chord = Mark(s, cut, 1f, out _) - first, bulge = Mark(s, cut, .5f, out _) - heart;
        float side = chord.X * bulge.Y - chord.Y * bulge.X > 0f ? 1f : -1f;
        for (int i = 0; i <= Along; i++)
        {
            float u = head * i / Along, age = Math.Clamp((passed - u * Swing) / s.Pace / WindLife, 0f, 1f);
            var at = Mark(s, cut, u, out _);
            var dir = MathX.NormalizeOr(Mark(s, cut, MathF.Min(1f, u + .03f), out _) - Mark(s, cut, MathF.Max(0f, u - .03f), out _), chord);
            // 양 끝은 뾰족하고, 오래된 자리는 안쪽부터 사그라든다.
            float wide = s.Scale * Smooth(u / .40f) * (1f - .85f * Smooth((u - .66f) / .34f)) * MathF.Pow(1f - age, .26f);
            var inward = new Vector2(dir.Y, -dir.X) * (side * wide);
            (_inner[i], _outer[i]) = (at + inward * WindIn, at - inward * WindOut);
            (_fresh[i], _lifts[i], _powers[i], _faces[i]) = (1f - age, floorY - at.Y, Smooth(u / .12f), 1f);
        }
        slash.Band(_inner, _outer, _fresh, _lifts, _powers, _faces, ebb, WindIn / (WindIn + WindOut), Unit(s.Seed, cut, 41) * 60f);
    }

    // 불꼬리를 끌고 떨어져 바닥을 찧는다.
    private void Fall(Flurry s, float t, WorldFrame f)
    {
        float falling = t + IsellaBody.Lead, landed = (falling - IsellaBody.Land) / s.Pace;
        if (falling < 0f || landed > .9f) return;
        float height = IsellaBody.DropHeight(t) * s.Scale, top = IsellaBody.DropHeight(-IsellaBody.Lead) * s.Scale;
        const int steps = 10;
        Span<Vector2> path = stackalloc Vector2[steps];
        float strength = landed < 0f ? Smooth(falling / (.7f * F)) : MathF.Exp(-landed * 13f);
        float reach = MathF.Max(24f, MathF.Min(120f * s.Scale, top - height + 26f * s.Scale)) * (landed < 0f ? 1f : MathF.Exp(-landed * 5f));
        for (int i = 0; i < steps; i++)
        {
            float u = (float)i / (steps - 1);
            // 곧은 기둥이 아니라 뒤로 휘어 흩날린다.
            float sway = MathF.Sin(u * 2.6f + s.Seed * 6f) * 15f * u * s.Scale;
            path[i] = s.At + new Vector2(-s.Facing.X * 26f * u * s.Scale + sway, -(height + 40f * s.Scale + reach * u) * Lift);
        }
        Ribbon(path, 24f * s.Scale * MathF.Sqrt(s.Power), s.Seed, strength * (.4f + .6f * s.Power), s.At.Y + 30f);
        if (landed < 0f)
        {
            f.ShortLights.Add(new PointLight(s.At, 170f, new Rgb(255, 128, 46), .9f * strength * s.Power, 20f + height));
            return;
        }
        float glow = MathF.Exp(-landed * 9f);
        if (glow > .03f) f.ShortLights.Add(new PointLight(s.At, 160f, new Rgb(255, 128, 46), 1f * glow * s.Power, 16f));
        for (int i = 0; i < 34f * s.Power; i++)
        {
            float life = .22f + .36f * Unit(s.Seed, i, 100);
            if (landed > life) continue;
            float turn = MathF.Tau * Unit(s.Seed, i, 101), pace = 90f + 250f * Unit(s.Seed, i, 102), up = 60f + 150f * Unit(s.Seed, i, 103);
            float drag = (1f - MathF.Exp(-4f * landed)) / 4f;
            var at = s.At + new Vector2(MathF.Cos(turn) * pace, MathF.Sin(turn) * pace * .5f) * drag - new Vector2(0f, MathF.Max(0f, up * landed - 330f * landed * landed));
            Spark(at, new Vector2(MathF.Cos(turn) * pace, MathF.Sin(turn) * pace * .5f) * MathF.Exp(-4f * landed) - new Vector2(0f, up - 660f * landed), .6f + .9f * Unit(s.Seed, i, 104),
                1f - .75f * landed / life, 1f, s.At.Y + 40f);
        }
        for (int i = 0; i < 9; i++)
        {
            float x = landed / (.5f + .4f * Unit(s.Seed, i, 110));
            if (x >= 1f) continue;
            float turn = MathF.Tau * (i + .6f * Unit(s.Seed, i, 111)) / 9f, r = (10f + 46f * (1f - MathF.Exp(-4.5f * x))) * s.Scale;
            Smoke(s.At + new Vector2(MathF.Cos(turn) * r, MathF.Sin(turn) * r * .5f - 5f - 12f * x), (10f + 17f * x) * s.Scale, x, Unit(s.Seed, i, 112),
                .62f * Smooth(x / .08f) * (1f - x) * (1f - x), .5f * MathF.Exp(-landed * 12f), .8f, s.At.Y + 20f, .72f);
        }
    }

    // 여섯 자국이 함께 터진다. 불티는 자국을 따라 날아가고, 늦게 검은 재가 오른다.
    private void Burst(Flurry s, float since, WorldFrame f)
    {
        if (since < 0f) return;
        float flash = MathF.Exp(-since * 8.5f), floorY = MathF.Max(s.At.Y, s.Point.Y) + 60f;
        if (flash > .02f)
        {
            f.ShortLights.Add(new PointLight(s.Point, 270f, new Rgb(255, 150, 62), 2.1f * flash * s.Power, 46f));
            f.ShortLights.Add(new PointLight(s.At, 170f, new Rgb(255, 112, 36), 1.0f * flash * s.Power, 60f));
        }
        for (int i = 0; i < 150f * s.Power; i++)
        {
            float life = .26f + .62f * Unit(s.Seed, i, 120);
            int cut = i % IsellaBody.Cuts;
            float age = since - cut * Ripple;
            if (age < 0f || age > life) continue;
            float u = Unit(s.Seed, i, 121);
            var from = Mark(s, cut, u, out _);
            var dir = MathX.NormalizeOr(Mark(s, cut, MathF.Min(1f, u + .05f), out _) - from, new Vector2(1f, 0f));
            var out0 = MathX.NormalizeOr(from - (s.At - new Vector2(0f, 46f * s.Scale)), dir);
            float pace = Unit(s.Seed, i, 122);
            var vel = dir * (90f + 420f * pace * pace) * (Unit(s.Seed, i, 123) < .8f ? 1f : -1f) + out0 * (60f + 210f * Unit(s.Seed, i, 124)) - new Vector2(0f, 60f);
            float ebb = MathF.Exp(-3.1f * age), run = (1f - ebb) / 3.1f;
            Spark(from + vel * run + new Vector2(0f, 150f * age * age), vel * ebb + new Vector2(0f, 300f * age), .7f + 1.2f * Unit(s.Seed, i, 125),
                1.02f - .80f * age / life, 1f - MathF.Pow(age / life, 3f), floorY);
        }
        for (int i = 0; i < 13; i++)
        {
            float x = (since - .05f - .10f * Unit(s.Seed, i, 130)) / (.75f + .7f * Unit(s.Seed, i, 131));
            if (x is <= 0f or >= 1f) continue;
            var from = Mark(s, i % IsellaBody.Cuts, .18f + .64f * Unit(s.Seed, i, 132), out _);
            float grow = 1f - MathF.Exp(-3.2f * x);
            Smoke(from + new Vector2((Unit(s.Seed, i, 133) - .5f) * 40f * grow, -34f * x), (13f + 27f * grow) * s.Scale, x, Unit(s.Seed, i, 134),
                .70f * Smooth(x / .12f) * (1f - x) * (1f - x), .9f * MathF.Exp(-since * 5.5f), 0f, floorY);
        }
        if (since < .36f)
        {
            var center = s.Point - new Vector2(0f, 10f);
            float reach = s.Radius * 2.1f, power = 3.0f * s.Power * MathF.Exp(-since * 6f);
            int Corner(float u, float v) => _blastBend.Add(new Vertex(center + new Vector2(u, v * .5f) * reach, new(u, v, since, power), default, default));
            _blastBend.Quad(Corner(-1f, -1f), Corner(-1f, 1f), Corner(1f, -1f), Corner(1f, 1f));
        }
    }

    // ── 그리기 ────────────────────────────────────────────────

    private void Setup(GraphicsDevice device, Matrix toClip, Texture2D ground, Vector2 camera, Vector2 viewSize, BlendState blend)
    {
        var p = _fx.Parameters;
        p["MatrixTransform"].SetValue(toClip);
        p["Camera"].SetValue(camera.ToXna());
        p["ViewSize"].SetValue(viewSize.ToXna());
        p["GroundTexture"].SetValue(ground);
        p["Time"].SetValue(_time);
        device.BlendState = blend;
        device.DepthStencilState = DepthStencilState.None;
        device.RasterizerState = RasterizerState.CullNone;
    }

    /// <summary>선형(HDR) 구간에서 그린다. 밝은 곳은 뒤이은 블룸이 번지게 한다.</summary>
    public void Draw(GraphicsDevice device, Matrix world, Int2 size, Texture2D? ground, Vector2 camera, Vector2 viewSize)
    {
        if (ground is null || !(_scorch.Any || _lane.Any || _smoke.Any || _blast.Any || _trail.Any || _limb.Any || _cut.Any || _spark.Any)) return;
        Setup(device, world * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1), ground, camera, viewSize, BlendState.AlphaBlend);
        _scorch.Draw(device, _fx);
        _lane.Draw(device, _fx);
        _smoke.Draw(device, _fx);
        _blast.Draw(device, _fx);
        _trail.Draw(device, _fx);
        _limb.Draw(device, _fx);
        _cut.Draw(device, _fx);
        _spark.Draw(device, _fx);
    }

    /// <summary>베인 자리와 폭발 너머로 비치는 것을 비튼다(<see cref="Distortion"/> 의 왜곡 지도).</summary>
    public bool DrawBend(GraphicsDevice device, Matrix toMap, Texture2D? ground, Vector2 camera, Vector2 viewSize)
    {
        if (ground is null || !(_cutBend.Any || _blastBend.Any)) return false;
        Setup(device, toMap, ground, camera, viewSize, Distortion.Add);
        _cutBend.Draw(device, _fx);
        _blastBend.Draw(device, _fx);
        return true;
    }

    public void Dispose()
    {
        _fx.Dispose();
        _ownedNoise?.Dispose();
    }
}
