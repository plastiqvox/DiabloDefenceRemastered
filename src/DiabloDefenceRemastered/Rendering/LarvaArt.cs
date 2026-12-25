using System.IO.Compression;
using System.Runtime.InteropServices;
using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Rectangle = Microsoft.Xna.Framework.Rectangle;
using Viewport = Microsoft.Xna.Framework.Graphics.Viewport;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 부패 기생체와 알을 프레임마다 3D로 그려 유닛 그림의 칸을 대신한다. 칸을 바꿔 끼울 뿐이라 가림 순서·그림자·빛·테두리는 다른 적과 같다.
/// 몸이 도는 각도와 걸음, 물집의 박자는 마리마다 따로 간다. 다 쓰러진 몸과 빈 껍질은 한 번만 그려 따로 둔 칸에 옮기고 다시 그리지 않는다.
/// 메시와 자세는 <c>tools/Larva3D</c> 가 굽는다.
/// </summary>
internal sealed class LarvaArt : IDisposable
{
    public const string EnemyId = "rot_larva";
    /// <summary>죽는 동작의 길이(초).</summary>
    public const float DeathTime = .9f;

    private const string File = "own/monsters/rot_larva.mesh";
    private const int Width = 72, Height = 64, FootX = 36, FootY = 41;   // 칸(월드 px)
    private const int Columns = 6, Rows = 6, KeptColumns = 8, KeptRows = 8;
    private const float Unit = 10.5f;                  // 모델 단위 1 의 크기(월드 px, 적 배율 0.65 기준)
    private const float Road = 4f * .44f / .58f;       // 걷기 한 바퀴에 나아가는 거리(모델 단위)
    private const float Idle = .32f;                   // 서 있을 때도 꿈틀거리는 속도(바퀴/초)
    private const float Turn = 11f, Cross = .09f;      // 도는 빠르기, 동작이 바뀔 때 앞 자세에서 넘어오는 시간(초)
    private const float BurstTime = .28f;              // 터진 알이 찢어지는 시간(초)
    // 틈에서 기어 나오기: 머리끝이 바닥에 닿기 직전과 꼬리까지 나온 뒤의 거리, 틈의 가운데(모두 입술에서 잰 모델 단위)
    private const float Under = -4.05f, Out = 1.72f, Mouth = Out - CrawlClock.Reach / Unit;
    private const float CorpseLife = 20f, HuskLife = 12f, FadeTime = 3f;

    // rot_larva.mesh 안의 동작 차례
    private const int Walk = 0, Attack = 1, Spit = 2, Death = 3, Hatch = 4;
    private const int Fly = 0, Squash = 1, Rest = 2, Open = 3;

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private readonly struct Fixed : IVertexType
    {
        private readonly uint _color; private readonly ulong _swell; private readonly uint _kind;
        public static readonly VertexDeclaration Declaration = new(
            new VertexElement(0, VertexElementFormat.Color, VertexElementUsage.Color, 0),
            new VertexElement(4, VertexElementFormat.HalfVector4, VertexElementUsage.TextureCoordinate, 0),
            new VertexElement(12, VertexElementFormat.HalfVector2, VertexElementUsage.TextureCoordinate, 1));
        VertexDeclaration IVertexType.VertexDeclaration => Declaration;
    }

    /// <summary>이웃한 두 자세와 뒤 자세의 몫.</summary>
    private readonly record struct Pose(int A, int B, float W)
    {
        public int Nearest => W < .5f ? A : B;
    }

    private sealed class Mesh : IDisposable
    {
        public readonly int Vertices, Triangles, Poses;
        public readonly IndexBuffer Indices;
        private readonly int[] _start, _count;
        private readonly VertexBuffer _fixed;
        private readonly VertexBuffer[] _poses = new VertexBuffer[3];
        private readonly VertexBufferBinding[] _bound = new VertexBufferBinding[4];

        public Mesh(GraphicsDevice device, BinaryReader r)
        {
            Vertices = r.ReadInt32();
            int count = r.ReadInt32();
            Poses = r.ReadInt32();
            _count = new int[r.ReadInt32()];
            _start = new int[_count.Length];
            for (int i = 0, at = 0; i < _count.Length; at += _count[i++]) (_start[i], _count[i]) = (at, r.ReadInt32());
            Triangles = count / 3;
            Indices = new IndexBuffer(device, IndexElementSize.SixteenBits, count, BufferUsage.WriteOnly);
            Indices.SetData(r.ReadBytes(count * 2));
            _fixed = new VertexBuffer(device, Fixed.Declaration, Vertices, BufferUsage.WriteOnly);
            _fixed.SetData(MemoryMarshal.Cast<byte, Fixed>(r.ReadBytes(Vertices * 16)).ToArray());
            // 같은 자세 묶음을 이름만 달리해 세 번 건다. 섞을 자세는 시작 정점만 바꿔 읽는다.
            var poses = Unpack(r.ReadBytes(Vertices * Poses * 12), Vertices, Poses);
            for (int i = 0; i < _poses.Length; i++)
            {
                _poses[i] = new VertexBuffer(device, new VertexDeclaration(
                    new VertexElement(0, VertexElementFormat.NormalizedShort4, VertexElementUsage.Position, i),
                    new VertexElement(8, VertexElementFormat.NormalizedShort4, VertexElementUsage.Normal, i)), Vertices * Poses, BufferUsage.WriteOnly);
                _poses[i].SetData(poses);
            }
        }

        /// <summary>자세는 성분마다 하위 바이트와 상위 바이트를 나눠, 앞 자세와의 차이로 적혀 있다. 자리 셋과 법선 셋을 네 칸씩 편다.</summary>
        private static byte[] Unpack(byte[] raw, int vertices, int poses)
        {
            var data = new short[vertices * poses * 8];
            for (int p = 0; p < poses; p++)
                for (int c = 0; c < 6; c++)
                {
                    int from = (p * 6 + c) * 2 * vertices, to = p * vertices * 8 + (c < 3 ? c : c + 1);
                    for (int v = 0; v < vertices; v++, to += 8)
                    {
                        int step = raw[from + v] | raw[from + vertices + v] << 8;
                        data[to] = unchecked((short)(step + (p > 0 ? data[to - vertices * 8] : 0)));
                    }
                }
            return MemoryMarshal.AsBytes<short>(data).ToArray();
        }

        /// <summary>동작의 <paramref name="t"/>(0~1) 자리.</summary>
        public Pose At(int clip, float t)
        {
            int last = _count[clip] - 1;
            float at = Math.Clamp(t, 0f, 1f) * last;
            int a = Math.Min((int)at, last);
            return new(_start[clip] + a, _start[clip] + Math.Min(a + 1, last), at - a);
        }

        /// <summary>처음과 끝이 이어지는 동작의 자리.</summary>
        public Pose Loop(int clip, float phase)
        {
            float at = phase * _count[clip];
            int a = (int)at % _count[clip];
            return new(_start[clip] + a, _start[clip] + (a + 1) % _count[clip], at - (int)at);
        }

        public Pose Between(int a, int b, float w) => new(_start[a], _start[b], w);

        public void Bind(GraphicsDevice device, Pose pose, int held)
        {
            _bound[0] = new VertexBufferBinding(_fixed);
            _bound[1] = new VertexBufferBinding(_poses[0], pose.A * Vertices);
            _bound[2] = new VertexBufferBinding(_poses[1], pose.B * Vertices);
            _bound[3] = new VertexBufferBinding(_poses[2], Math.Max(0, held) * Vertices);
            device.SetVertexBuffers(_bound);
            device.Indices = Indices;
        }

        public void Dispose()
        {
            Indices.Dispose();
            _fixed.Dispose();
            foreach (var b in _poses) b.Dispose();
        }
    }

    /// <summary>칸 하나에 그릴 모습.</summary>
    private struct Look
    {
        public bool Body, Husk;
        public float Size, Tilt, Pivot, Seed;
        public Pose Pose;
        public int Held;                               // 넘어오는 중인 앞 자세와 남은 몫
        public float Mix, Angle, Bend, Clock, Pulse;
        public Pose Shell;
        public float ShellAngle, Beat, Throb, Cover, Glow;
        public XnaVector4 Crawl;
    }

    private sealed class Motion
    {
        public Vector2 At, Ground;
        public float Lift, Phase;
        public int Action = Walk, Cell = -1;
        public bool Egg, Hidden;
        public double Seen;
        public Look Look;
    }

    private enum End { Fall, Burst, Still, Husk }

    /// <summary>시체, 터진 알, 새끼가 나간 껍질.</summary>
    private sealed class Remains
    {
        public End End;
        public Vector2 Ground;
        public float Lift, Age;
        public int Tick, Cell = -1, Kept = -1;
        public bool Hidden, Gone;
        public double Seen;
        public Look Look;
        public float Fade => End == End.Still ? 1f : 1f - Math.Clamp((Age - (End == End.Husk ? HuskLife : CorpseLife)) / FadeTime, 0f, 1f);
    }

    private readonly Effect _fx;
    private readonly EffectParameter _heading, _blend, _tilt, _frame, _life, _membrane, _crawl;
    private readonly float _span;
    private readonly Mesh _larva, _egg;
    private readonly Dictionary<uint, Motion> _motions = [];
    private readonly Dictionary<uint, Remains> _corpses = [];
    private readonly List<Remains> _husks = [];
    private readonly Remains?[] _slots = new Remains?[KeptColumns * KeptRows];
    private readonly List<Remains> _keep = [];
    private readonly List<uint> _gone = [];
    private RenderTarget2D? _sheet, _rest;
    private World? _world;
    private double _last = double.NaN;
    private int _scale, _cells;

    private LarvaArt(GraphicsDevice device, Effect fx, BinaryReader r)
    {
        _fx = fx;
        _heading = fx.Parameters["Heading"];
        _blend = fx.Parameters["Blend"];
        _tilt = fx.Parameters["Tilt"];
        _frame = fx.Parameters["Frame"];
        _life = fx.Parameters["Life"];
        _membrane = fx.Parameters["Membrane"];
        _crawl = fx.Parameters["Crawl"];
        if (r.ReadUInt32() != 0x3256524Cu) throw new InvalidDataException("rot_larva.mesh 머리글이 다르다");
        _span = r.ReadSingle();
        _larva = new Mesh(device, r);
        _egg = new Mesh(device, r);
    }

    public static LarvaArt? TryLoad(GraphicsDevice device, string assets, IAppLog log)
    {
        try
        {
            var fx = new Effect(device, System.IO.File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "Larva.mgfxo")));
            using var zip = new GZipStream(System.IO.File.OpenRead(Path.Combine(assets, File)), CompressionMode.Decompress);
            var raw = new MemoryStream();
            zip.CopyTo(raw);
            raw.Position = 0;
            using var reader = new BinaryReader(raw);
            var art = new LarvaArt(device, fx, reader);
            log.Info($"LARVA mesh=on vertices={art._larva.Vertices}+{art._egg.Vertices} triangles={art._larva.Triangles}+{art._egg.Triangles} poses={art._larva.Poses}+{art._egg.Poses}");
            return art;
        }
        catch (Exception e)
        {
            log.Info($"LARVA mesh=off reason=\"{e.Message}\"");
            return null;
        }
    }

    // ── 움직임 ────────────────────────────────────────────────

    /// <summary>화면에 보이는 벌레·알·쓰러지는 몸을 칸에 하나씩 그린다. 월드 타깃을 걸기 전에 부른다.</summary>
    public void Prepare(GraphicsDevice device, SpriteBatch batch, WorldFrame f, FxSystem fx, float alpha, int scale)
    {
        double now = (f.StageTick + alpha) * World.Dt;
        // 보간값이 흔들려 시각이 한 틱 안에서 되돌아가는 일은 있다. 크게 되돌아가면 새 판이다.
        if (!ReferenceEquals(_world, f.World) || now < _last - .25) Clear();
        _world = f.World;
        float dt = double.IsNaN(_last) ? 0f : (float)Math.Clamp(now - _last, 0d, .25);
        _last = now;
        _cells = 0;
        _keep.Clear();
        // 두 배로 그려 줄인다. 4K에서는 다중 표본만으로 충분하다.
        int px = scale >= 4 ? scale : scale * 2;
        if (_scale != px) Resize(px);

        foreach (var e in f.World.Enemies.Items)
        {
            if (e.Removed || e.Dead || e.Def.Id != EnemyId) continue;
            if (!_motions.TryGetValue(e.Id.Key, out var m)) _motions[e.Id.Key] = m = Born(e);
            Move(e, m, f.StageTick, alpha, dt);
            m.Seen = now;
            m.Cell = !m.Hidden && Visible(f, m.Ground) ? Draw(device, m.Look) : -1;
        }
        for (int i = 0; i < fx.CorpseCount; i++)
        {
            ref readonly var c = ref fx.CorpseAt(i);
            if (c.Enemy.Id != EnemyId) continue;
            if (!_corpses.TryGetValue(c.Id.Key, out var r) || r.Tick != c.Tick) _corpses[c.Id.Key] = r = Fell(c);
            r.Seen = now;
            Settle(device, f, r, (float)(now - c.Tick * World.Dt));
        }
        foreach (var r in _husks) Settle(device, f, r, (float)(now - r.Tick * World.Dt));

        _gone.Clear();
        foreach (var (key, m) in _motions) if (m.Seen != now) _gone.Add(key);
        foreach (var key in _gone) _motions.Remove(key);
        _gone.Clear();
        foreach (var (key, r) in _corpses) if (r.Seen != now) _gone.Add(key);
        foreach (var key in _gone) { Drop(_corpses[key]); _corpses.Remove(key); }
        _husks.RemoveAll(r => r.Gone);
        Keep(device, batch);
    }

    private static bool Visible(WorldFrame f, Vector2 at) => f.View.Inflate(48).Contains(at);
    private static float Size(EnemyDef def) => def.Scale / .65f;
    private static float Heading(Vector2 facing) => MathF.Atan2(2f * facing.Y, facing.X);
    private static float Smooth(float a, float b, float x) { x = Math.Clamp((x - a) / (b - a), 0f, 1f); return x * x * (3f - 2f * x); }

    private static Motion Born(Enemy e)
    {
        float seed = StableHash.ToUnit(e.Id.Key);
        return new Motion
        {
            At = e.Pos, Ground = e.Pos, Phase = seed,
            Look = new Look { Body = true, Size = Size(e.Def), Angle = Heading(e.Facing), Seed = seed, Held = -1, Pulse = 1f, Clock = 40f * seed, ShellAngle = MathF.Tau * seed },
        };
    }

    private void Move(Enemy e, Motion m, int tick, float alpha, float dt)
    {
        // 얼거나 기절하면 걸음도 물집도 멎는다.
        bool stuck = e.FrozenTime > 0f || e.Stunned;
        if (stuck) dt = alpha = 0f;
        ref var k = ref m.Look;
        k.Clock += dt;
        if (e.InEgg) { Brood(e, m, tick + alpha, dt); return; }
        if (e.Crawling) { Climb(e, m, tick + alpha); return; }
        k.Crawl = default;
        if (m.Egg)
        {
            m.Egg = m.Hidden = false;
            _husks.Add(new Remains { End = End.Husk, Ground = m.Ground, Tick = tick, Look = k with { Body = false, Shell = _egg.At(Open, 1f), Throb = 0f, Glow = 0f, Tilt = 0f, Cover = .92f } });
            k.Husk = false;
            k.Tilt = k.Glow = m.Phase = 0f;
            k.Pulse = 1f;
            m.At = e.Pos;
        }
        var at = Vector2.Lerp(e.PrevPos, e.Pos, alpha);
        Face(ref k, e.Facing, dt);

        int action = e.Anim.Clip switch { ClipKind.Attack => Attack, ClipKind.Special => Spit, _ => Walk };
        float t = 0f;
        if (action != Walk && e.CurrentSprites.Clips.Get(e.Anim.Clip) is { } clip)
        {
            float length = clip.Sprite.Def.Frames * (clip.FrameTime ?? e.CurrentSprites.FrameTime);
            t = (e.Anim.Time + alpha * World.Dt * e.Anim.Rate) / length;
            if (t >= 1f) action = Walk;
        }
        if (action != m.Action)
        {
            // 물기·뱉기의 처음과 끝은 걷기의 첫 자세다.
            m.Action = action;
            (k.Held, k.Mix) = (k.Pose.Nearest, 1f);
            if (action == Walk) m.Phase = 0f;
        }
        if (action == Walk)
        {
            float moved = MathF.Min(Vector2.Distance(at, m.At), 12f);
            m.Phase = (m.Phase + MathF.Max(moved / (Road * Unit * k.Size), Idle * dt)) % 1f;
        }
        k.Mix = MathF.Max(0f, k.Mix - dt / Cross);
        k.Pose = action == Walk ? _larva.Loop(Walk, m.Phase) : _larva.At(action, t);
        m.At = m.Ground = at;
        m.Lift = 0f;
    }

    private static void Face(ref Look k, Vector2 facing, float dt)
    {
        float turn = MathF.IEEERemainder(Heading(facing) - k.Angle, MathF.Tau);
        k.Angle += turn * (1f - MathF.Exp(-Turn * dt));
        k.Bend += (Math.Clamp(-turn * .28f, -.24f, .24f) - k.Bend) * (1f - MathF.Exp(-9f * dt));
    }

    /// <summary>토해 낸 알의 처음 크기. 장판에 앉아 있는 동안 다 자란 알이 된다.</summary>
    private const float Fresh = .52f;

    /// <summary>알: 몸에서 뿜어 나와 구르며 떨어지고, 앉아서 점점 빠르게 맥동하다가, 막이 찢어지며 새끼가 나온다.</summary>
    private void Brood(Enemy e, Motion m, float tick, float dt)
    {
        var egg = e.Egg;
        ref var k = ref m.Look;
        m.Egg = k.Husk = k.Body = true;
        m.Hidden = tick < egg.LaunchTick;
        m.Ground = e.Pos;
        m.Lift = 0f;
        k.Size = Size(e.Def);
        k.Cover = .60f;
        k.Tilt = k.Pivot = k.Pulse = k.Bend = 0f;
        k.Pose = _larva.At(Hatch, 0f);
        if (tick < egg.LandTick)
        {
            float u = Math.Clamp((tick - egg.LaunchTick) / Math.Max(1, egg.LandTick - egg.LaunchTick), 0f, 1f);
            m.Ground = Vector2.Lerp(egg.From, e.Pos, u);
            float flight = (egg.LandTick - egg.LaunchTick) * World.Dt;
            m.Lift = egg.Height > 0f ? RotAcidMotion.Projection * VomitPath.Height(egg.Height, u * flight, flight) : 26f * (1f - u) + 132f * u * (1f - u);
            k.Size *= egg.Height > 0f ? Fresh * (.6f + .4f * Smooth(0f, .3f, u)) : .42f + .58f * Smooth(0f, .4f, u);
            k.Tilt = (1f - u) * (k.Seed < .5f ? -1f : 1f) * (6f + 4f * k.Seed);
            k.Pivot = .85f;
            k.Angle = k.ShellAngle;
            k.Shell = _egg.At(Fly, 0f);
            (k.Beat, k.Throb, k.Glow) = (0f, 0f, .55f);
        }
        else if (tick < egg.HatchTick)
        {
            float t = (tick - egg.LandTick) * World.Dt, near = t / ((egg.HatchTick - egg.LandTick) * World.Dt);
            float bounce = MathF.Cos(t * 24f) * MathF.Exp(-t * 9f);
            k.Shell = bounce >= 0f ? _egg.Between(Rest, Squash, bounce) : _egg.Between(Rest, Fly, -.7f * bounce);
            k.Beat = MathF.Tau * (1.1f * t + 1.4f * t * near) + MathF.Tau * k.Seed;
            // 토해 낸 알은 아직 덜 자랐다. 독물을 빨아들이며 맥동할 때마다 부푼다.
            if (egg.Height > 0f) k.Size *= Fresh + (1f - Fresh) * Smooth(.05f, .95f, near + .035f * MathF.Sin(k.Beat));
            float beat = MathF.Max(0f, MathF.Sin(k.Beat));
            k.Throb = .8f + 1.6f * near;
            k.Glow = .30f + (.25f + .45f * near) * beat;
            k.Tilt = (.03f + .12f * Smooth(.70f, 1f, near)) * MathF.Sin(t * 21f + 6f * k.Seed) * MathF.Pow(near, 1.5f) * (.4f + .6f * beat);
            k.Angle = k.ShellAngle;
            k.Pose = k.Pose with { W = .6f * near * beat };
        }
        else
        {
            float h = Math.Clamp((tick - egg.HatchTick) / Math.Max(1, e.WakeTick - egg.HatchTick), 0f, 1f);
            k.Shell = _egg.At(Open, h / .62f);
            k.Throb = 2.4f * (1f - Smooth(0f, .25f, h));
            k.Glow = .75f * (1f - Smooth(.1f, .7f, h));
            k.Cover = .60f + .32f * h;
            k.Pose = _larva.At(Hatch, h);
            k.Pulse = Smooth(.6f, 1f, h);
            if (h > .3f) Face(ref k, e.Facing, dt);
        }
    }

    /// <summary>틈: 머리부터 비집고 나와 앞다리로 바닥을 짚고, 세 번 용을 쓰며 몸을 끌어 올린다.</summary>
    private void Climb(Enemy e, Motion m, float tick)
    {
        var (dir, start) = e.Crawl;
        ref var k = ref m.Look;
        float u = Math.Clamp((tick - start) / Math.Max(1, e.WakeTick - start), 0f, 1f);
        float at = Under + (Out - Under) * (u - .75f * MathF.Sin(6f * MathF.PI * u) / (6f * MathF.PI)), center = MathF.Max(at, Mouth);
        m.Hidden = tick < start;
        m.Ground = m.At = e.Pos + new Vector2(dir.X, .5f * dir.Y) * ((center - Out) * Unit * Size(e.Def));
        m.Lift = 0f;
        m.Phase = (k.Seed + (at - Under) * 4f / Road / 3f) % 1f;
        k.Size = Size(e.Def);
        k.Pose = _larva.Loop(Walk, m.Phase);
        k.Angle = MathF.Atan2(dir.Y, dir.X);
        k.Bend = .10f * MathF.Sin(11f * u + 6f * k.Seed) * (1f - u);
        k.Pulse = Smooth(.3f, 1f, u);
        k.Crawl = new XnaVector4(at, center, .70f, MathF.Max(.001f, 1f - Smooth(.8f, 1f, u)));
    }

    private Remains Fell(in CorpseSpawned c)
    {
        var r = new Remains
        {
            Tick = c.Tick, Ground = c.Pos,
            End = c.Vanish || c.Mark == DeathMark.Shatter ? End.Still : c.Egg ? End.Burst : End.Fall,
            Look = new Look { Body = true, Size = Size(c.Enemy), Angle = Heading(c.Facing), Held = -1, Pose = _larva.At(Walk, 0f), Seed = StableHash.ToUnit(c.Id.Key) },
        };
        if (_motions.TryGetValue(c.Id.Key, out var m)) (r.Look, r.Ground, r.Lift, r.Hidden) = (m.Look, m.Ground, m.Lift, m.Hidden);
        if (r.End == End.Fall) (r.Look.Held, r.Look.Mix) = (r.Look.Pose.Nearest, 1f);
        return r;
    }

    private void Settle(GraphicsDevice device, WorldFrame f, Remains r, float age)
    {
        r.Age = age;
        r.Cell = -1;
        if (r.Gone || r.Hidden) return;
        if (r.Fade <= 0f || r.End == End.Still && age > 1f) { Drop(r); return; }
        if (r.Kept >= 0 || !Visible(f, r.Ground)) return;
        ref var k = ref r.Look;
        bool done = r.End == End.Husk;
        switch (r.End)
        {
            case End.Fall:
                k.Pose = _larva.At(Death, age / DeathTime);
                k.Mix = MathF.Max(0f, 1f - age / .07f);
                k.Pulse = MathF.Max(0f, 1f - age * 8f);
                done = age >= DeathTime;
                break;
            case End.Burst:
                // 막이 단번에 찢어지고, 덜 자란 새끼는 말린 채 남는다.
                float t = Math.Clamp(age / BurstTime, 0f, 1f);
                k.Shell = _egg.At(Open, 1f - (1f - t) * (1f - t));
                k.Pose = _larva.At(Hatch, 0f);
                k.Cover = .60f + .32f * t;
                k.Throb = k.Glow = k.Tilt = k.Pulse = 0f;
                k.Body = k.Husk = true;
                done = t >= 1f;
                break;
        }
        r.Cell = Draw(device, k);
        if (done && r.Cell >= 0) _keep.Add(r);
    }

    // ── 그리기 ────────────────────────────────────────────────

    private void Resize(int px)
    {
        _scale = px;
        _sheet?.Dispose();
        _rest?.Dispose();
        _sheet = _rest = null;
        foreach (var r in _slots) if (r is not null) r.Kept = -1;
        Array.Clear(_slots);
    }

    private void Begin(GraphicsDevice device)
    {
        _sheet ??= new RenderTarget2D(device, Columns * Width * _scale, Rows * Height * _scale, false, SurfaceFormat.Color, DepthFormat.Depth24, 4, RenderTargetUsage.DiscardContents);
        device.SetRenderTarget(_sheet);
        device.Clear(Color.Transparent);
        device.RasterizerState = RasterizerState.CullNone;
        _frame.SetValue(new XnaVector4(FootX, FootY, Width, Height));
    }

    private int Draw(GraphicsDevice device, in Look k)
    {
        if (_cells >= Columns * Rows) return -1;
        if (_cells == 0) Begin(device);
        int cell = _cells++;
        device.Viewport = new Viewport(cell % Columns * Width * _scale, cell / Columns * Height * _scale, Width * _scale, Height * _scale);
        var (sin, cos) = MathF.SinCos(k.Tilt);
        _tilt.SetValue(new XnaVector4(sin, cos, k.Pivot, 0f));
        _crawl.SetValue(k.Crawl);
        if (k.Body)
        {
            device.BlendState = BlendState.Opaque;
            device.DepthStencilState = DepthStencilState.Default;
            _life.SetValue(new XnaVector4(k.Clock % 600f, k.Seed * MathF.Tau, k.Pulse, 0f));
            Draw(device, _larva, "Body", k.Pose, k.Held, k.Mix, k.Angle, k.Bend, k.Size);
        }
        if (k.Husk)
        {
            device.BlendState = BlendState.AlphaBlend;
            _life.SetValue(new XnaVector4(0f, k.Beat, k.Throb, 0f));
            for (int side = -1; side <= 1; side += 2)
            {
                device.DepthStencilState = side < 0 ? DepthStencilState.DepthRead : DepthStencilState.Default;
                _membrane.SetValue(new XnaVector4(side, k.Cover, k.Glow, 0f));
                Draw(device, _egg, "Shell", k.Shell, -1, 0f, k.ShellAngle, 0f, k.Size);
            }
        }
        return cell;
    }

    private void Draw(GraphicsDevice device, Mesh mesh, string technique, Pose pose, int held, float mix, float angle, float bend, float size)
    {
        var (sin, cos) = MathF.SinCos(angle);
        float old = held < 0 ? 0f : Smooth(0f, 1f, mix);
        _heading.SetValue(new XnaVector4(cos, sin, bend, Unit * size));
        _blend.SetValue(new XnaVector4((1f - old) * (1f - pose.W), (1f - old) * pose.W, old, _span));
        mesh.Bind(device, pose, held);
        _fx.CurrentTechnique = _fx.Techniques[technique];
        _fx.CurrentTechnique.Passes[0].Apply();
        device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, mesh.Triangles);
    }

    /// <summary>다 쓰러진 모습을 따로 둔 칸으로 옮긴다. 자리가 없으면 가장 오래된 것을 치운다.</summary>
    private void Keep(GraphicsDevice device, SpriteBatch batch)
    {
        if (_keep.Count == 0) return;
        _rest ??= new RenderTarget2D(device, KeptColumns * Width * _scale, KeptRows * Height * _scale, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        device.SetRenderTarget(_rest);
        batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone);
        foreach (var r in _keep)
        {
            int slot = Array.IndexOf(_slots, null);
            if (slot < 0)
            {
                slot = 0;
                for (int i = 1; i < _slots.Length; i++) if (_slots[i]!.Tick < _slots[slot]!.Tick) slot = i;
                Drop(_slots[slot]!);
            }
            _slots[slot] = r;
            r.Kept = slot;
            batch.Draw(_sheet!, Cell(slot, KeptColumns), Cell(r.Cell, Columns), Color.White);
        }
        batch.End();
    }

    private void Drop(Remains r)
    {
        if (r.Kept >= 0) _slots[r.Kept] = null;
        r.Kept = -1;
        r.Gone = true;
    }

    private void Clear()
    {
        _motions.Clear();
        _corpses.Clear();
        _husks.Clear();
        Array.Clear(_slots);
        _last = double.NaN;
    }

    private Rectangle Cell(int cell, int columns) => new(cell % columns * Width * _scale, cell / columns * Height * _scale, Width * _scale, Height * _scale);

    private bool Show(Texture2D? sheet, int cell, int columns, Vector2 foot, ref Texture2D tex, ref RectI src, ref RectF dest)
    {
        if (sheet is null || cell < 0) return false;
        var r = Cell(cell, columns);
        tex = sheet;
        src = new RectI(r.X, r.Y, r.Right, r.Bottom);
        dest = new RectF(foot.X - FootX, foot.Y - FootY, foot.X - FootX + Width, foot.Y - FootY + Height);
        return true;
    }

    private bool Show(Remains r, Vector2 foot, ref Texture2D tex, ref RectI src, ref RectF dest) =>
        r.Cell >= 0 ? Show(_sheet, r.Cell, Columns, foot, ref tex, ref src, ref dest) : Show(_rest, r.Kept, KeptColumns, foot, ref tex, ref src, ref dest);

    // ── 끼워 넣기 ─────────────────────────────────────────────

    /// <summary>날아가는 알이나 기어 나오는 새끼의 바닥 자리와 높이. 아직 몸속이나 땅속에 있으면 false.</summary>
    public bool Place(Enemy e, ref Vector2 ground, ref float lift)
    {
        if (!_motions.TryGetValue(e.Id.Key, out var m)) return true;
        (ground, lift) = (m.Ground, m.Lift);
        return !m.Hidden;
    }

    /// <summary>이 적의 그림을 이번 프레임에 그린 칸으로 바꾼다. <paramref name="glow"/> 는 알 속에서 비치는 빛이다.</summary>
    public bool Apply(Enemy e, Vector2 foot, ref Texture2D tex, ref RectI src, ref RectF dest, out float glow)
    {
        glow = 0f;
        if (!_motions.TryGetValue(e.Id.Key, out var m) || !Show(_sheet, m.Cell, Columns, foot, ref tex, ref src, ref dest)) return false;
        glow = m.Look.Glow;
        return true;
    }

    /// <summary>시체의 그림을 바꾼다. <paramref name="alpha"/> 는 오래된 시체가 흐려지는 정도이고 0 이면 그리지 않는다.</summary>
    public bool Apply(in CorpseSpawned c, ref Texture2D tex, ref RectI src, ref RectF dest, out float alpha)
    {
        alpha = 1f;
        if (!_corpses.TryGetValue(c.Id.Key, out var r) || r.Tick != c.Tick) return false;
        alpha = r.Gone || r.Hidden ? 0f : r.Fade;
        return Show(r, r.Ground - new Vector2(0f, r.Lift), ref tex, ref src, ref dest);
    }

    /// <summary>새끼가 나가고 남은 껍질의 수.</summary>
    public int Husks => _husks.Count;

    public bool Husk(int index, out Vector2 pos, out float age, ref Texture2D tex, ref RectI src, ref RectF dest, out float alpha)
    {
        var r = _husks[index];
        (pos, age, alpha) = (r.Ground, r.Age, r.Fade);
        return Show(r, r.Ground, ref tex, ref src, ref dest);
    }

    /// <summary>누운 몸이 칸에서 차지하는 자리.</summary>
    public static RectF Body(RectF dest) => new(dest.X0 + FootX - 21f, dest.Y0 + FootY - 13f, dest.X0 + FootX + 21f, dest.Y0 + FootY + 8f);

    public void Dispose()
    {
        _sheet?.Dispose();
        _rest?.Dispose();
        _fx.Dispose();
        _larva.Dispose();
        _egg.Dispose();
    }
}
