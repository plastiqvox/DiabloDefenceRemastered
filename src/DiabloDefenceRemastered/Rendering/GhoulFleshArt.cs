using System.Runtime.InteropServices;
using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Rectangle = Microsoft.Xna.Framework.Rectangle;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 구울의 실시간 3D 몸(2027-01-01). 몸은 여덟 방향으로 끊고 <see cref="GhoulBody"/> 의 장마다 자세 하나만 보이고, 허리의 자락은 <see cref="GhoulRags"/> 가 틱마다 풀어 이어서 움직인다.
/// 일반 적이라 한 방에 여럿이 나온다. 그래서 몸마다 판을 두지 않고 큰 판 하나에 모두 모아 그린 뒤 먹선과 줄이기를 한 번에 한다. 다 쓰러진 시체는 그림 한 장으로 굳혀 더 그리지 않는다.
/// </summary>
internal sealed class GhoulFleshArt : IDisposable
{
    private const int Fine = 2;                     // 판의 화소 하나에 가로세로로 그리는 수
    private const int Wide = 2048, Tall = 4096, Grain = 256;   // 판의 폭과 가장 큰 높이, 높이를 늘리는 단위
    private const float Gap = 7f;                   // 몸 사이의 틈(월드 px). 먹선과 그늘이 옆의 몸을 읽지 않을 만큼이다
    private const float Around = 120f;              // 화면 밖 이만큼까지 그린다
    private const int Catch = 6;                    // 한 프레임에 풀 틱의 끝. 멈췄다 돌아오면 그만큼만 따라잡는다
    private const float Ember = 1.32f;              // 살아 있을 때 몸에 얹던 은은한 빛(GhoulChargeArt.RestGlow)이 꺼져도 죽는 순간 어두워지지 않게 시체에 곱하는 밝기
    private const float Sky = .5f;                  // 덧칠은 선 몸에 얹은 것이라 배와 팔 아래가 그늘져 있다. 등으로 누우면 그 그늘이 위를 보므로 가슴이 하늘을 보는 만큼 밝힌다
    private const float Rest = .5f;                 // 다 쓰러진 뒤 자락이 가라앉기를 기다려 굳히는 시간

    /// <summary>파일에서 읽어 둔 것. 그래픽 장치 없이 작업 스레드에서 만든다.</summary>
    public sealed record Raw(IsellaRig Rig, GhoulRags Settled, byte[] Bones, byte[] Shader);

    // 몸의 점: 쉬는 자리, 뼈 둘과 몫과 종류, 여덟 방향의 색
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct Point : IVertexType
    {
        public Vector3 At;
        public byte A, B, Much, Kind;
        public uint P0, P1, P2, P3, P4, P5, P6, P7;
        public static readonly VertexDeclaration Declaration = new(
        [
            new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
            new VertexElement(12, VertexElementFormat.Byte4, VertexElementUsage.BlendIndices, 0),
            .. Enumerable.Range(0, IsellaRig.Directions).Select(d => new VertexElement(16 + d * 4, VertexElementFormat.Color, VertexElementUsage.Color, d)),
        ]);
        readonly VertexDeclaration IVertexType.VertexDeclaration => Declaration;
    }

    private sealed class Life(uint key, GhoulRags rags, int bones)
    {
        public readonly uint Key = key;
        public readonly GhoulRags Rags = rags;
        public readonly KnightBone[] Pose = new KnightBone[bones];
        public int Tick;                           // 여기까지 풀었다
        public float Per;                          // 몸의 px 하나에 드는 판의 화소
        public int X0, Y0, W, H;                   // 몸이 덮는 자리(발에서 잰 판의 화소)
        public int X, Y;                           // 판에서 놓인 자리
        public Vector3 Lean;                       // 맞아서 밀린 만큼(CryptCombatArt.Lean). 몸의 px
        public float Glare, Lit;                   // 눈빛(0~1)과 덧칠의 밝기
        public bool Seen, Drawn, Settling;         // Settling = 이번 프레임을 그림 한 장으로 굳힌다
        public RenderTarget2D? Still;              // 다 쓰러진 시체의 그림
        public float StillPer;
    }

    private readonly Effect _bones, _fx;
    private readonly IsellaRig _rig;
    private readonly GhoulRags _settled;
    private readonly VertexBuffer _points;
    private readonly IndexBuffer _facets;
    private readonly XnaVector4[] _palette;
    private readonly RenderTargetBinding[] _targets = new RenderTargetBinding[2];
    private readonly Dictionary<uint, Life> _lives = [];
    private readonly List<Life> _shown = [];
    private readonly List<uint> _gone = [];
    private RenderTarget2D? _color, _data, _ink, _plate;
    private World? _world;

    public static Raw Read(string assets)
    {
        static byte[] Shader(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", name));
        using var file = File.OpenRead(Path.Combine(assets, GhoulBody.File));
        var rig = IsellaRig.Read(file);
        if (rig.Poses != GhoulBody.Frames) throw new InvalidDataException($"구울의 장 수가 다르다: {rig.Poses}");
        if (rig.Marks.Length != GhoulBody.Rags * 2 + 2) throw new InvalidDataException($"구울의 자락 {rig.Marks.Length}");
        return new Raw(rig, GhoulRags.Settled(rig), Shader("GhoulBones.mgfxo"), Shader("Flesh.mgfxo"));
    }

    /// <summary>읽어 둔 것을 그래픽 메모리에 올린다. 못 읽었으면 null 이고, 그때는 적 정의의 기본 그림으로 그린다.</summary>
    public static GhoulFleshArt? TryCreate(GraphicsDevice device, Task<Raw> reading, IAppLog log)
    {
        try
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var raw = reading.GetAwaiter().GetResult();
            var waited = clock.ElapsedMilliseconds;
            var made = new GhoulFleshArt(device, raw);
            log.Info($"GHOUL mesh=on points={raw.Rig.Points} faces={raw.Rig.Facets.Length / 3} poses={raw.Rig.Poses} wait_ms={waited} load_ms={clock.ElapsedMilliseconds}");
            return made;
        }
        catch (Exception e)
        {
            log.Info($"GHOUL mesh=off reason=\"{e.GetBaseException().Message}\"");
            return null;
        }
    }

    private GhoulFleshArt(GraphicsDevice device, Raw raw)
    {
        (_rig, _settled) = (raw.Rig, raw.Settled);
        (_bones, _fx) = (new Effect(device, raw.Bones), new Effect(device, raw.Shader));
        _palette = new XnaVector4[_rig.Bones * 4];
        var points = new Point[_rig.Points];
        for (int i = 0; i < points.Length; i++)
        {
            ref var p = ref points[i];
            (p.At, p.A, p.B, p.Much, p.Kind) = (_rig.At[i], _rig.BoneA[i], _rig.BoneB[i], _rig.Much[i], _rig.Kinds[i]);
            var paint = MemoryMarshal.CreateSpan(ref p.P0, IsellaRig.Directions);
            for (int d = 0; d < paint.Length; d++)
            {
                int at = d * 3 * points.Length + i;
                paint[d] = _rig.Colors[at] | (uint)_rig.Colors[at + points.Length] << 8 | (uint)_rig.Colors[at + points.Length * 2] << 16 | 0xFF000000u;
            }
        }
        _points = new VertexBuffer(device, Point.Declaration, points.Length, BufferUsage.WriteOnly);
        _points.SetData(points);
        _facets = new IndexBuffer(device, IndexElementSize.SixteenBits, _rig.Facets.Length, BufferUsage.WriteOnly);
        _facets.SetData(Array.ConvertAll(_rig.Facets, n => checked((ushort)n)));
    }

    /// <summary>살아 있는 구울이 방에 있는지.</summary>
    public static bool Present(World world)
    {
        foreach (var e in world.Enemies.Items)
            if (!e.Removed && e.Def.Id == GhoulBody.Id) return true;
        return false;
    }

    /// <summary>이번 프레임에 보일 구울들을 판 하나에 모아 그린다. 월드 타깃을 걸기 전에 부른다.</summary>
    public void Prepare(GraphicsDevice device, SpriteBatch batch, WorldFrame f, FxSystem fx, float alpha, int scale)
    {
        if (!ReferenceEquals(_world, f.World))
        {
            _world = f.World;
            Clear();
        }
        foreach (var life in _lives.Values) (life.Seen, life.Drawn, life.Settling) = (false, false, false);
        _shown.Clear();
        foreach (var e in f.World.Enemies.Items)
        {
            if (e.Removed || e.Dead || e.Def.Id != GhoulBody.Id) continue;
            var life = Of(e.Id.Key);
            var charge = GhoulChargeArt.Sample(e);
            (life.Glare, life.Lit) = (Glare(charge.BodyGlow), 1f);
            Show(life, GhoulBody.Frame(e), GhoulBody.Facing(e), e.Pos, Vector2.Lerp(e.PrevPos, e.Pos, alpha), e.Def.Scale, charge.Height, CryptCombatArt.Lean(e, f.World.Tick - 1), still: e.FrozenTime > 0f);
            life.Lit += Sky * Math.Clamp(_rig.Skin(GhoulBody.Chest, life.Pose[GhoulBody.Chest]).Y.Z, 0f, 1f);
        }
        for (var i = 0; i < fx.CorpseCount; i++)
        {
            ref readonly var c = ref fx.CorpseAt(i);
            if (c.Enemy.Id != GhoulBody.Id) continue;
            if (c.Vanish || c.Mark == DeathMark.Shatter)
            {
                // 사라지는 동안 마지막 모습을 그대로 쓴다(WorldRenderer.LastLook).
                if (WorldRenderer.Fading(c, f.StageTick) && _lives.TryGetValue(c.Id.Key, out var last) && last.Rags.Frame >= 0)
                {
                    last.Seen = true;
                    Show(last, last.Rags.Frame, c.Facing, c.Pos, c.Pos, c.Scale, 0f, still: true);
                }
                continue;
            }
            var life = Of(c.Id.Key);
            if (life.Still is not null && life.StillPer == c.Scale * GhoulBody.Size * scale) continue;
            float age = (f.StageTick - c.Tick + alpha) * World.Dt, pace = CorpsePace.Of(c.Id.Key);
            (life.Glare, life.Lit) = (0f, Ember);
            life.Settling = age > CorpsePace.End(FallTime, pace) + Rest;
            Show(life, GhoulBody.Fall(c.Id.Key).At(CorpsePace.At(age, FallTime, pace)), c.Facing, c.Pos, c.Pos, c.Scale, 0f);
        }
        _gone.Clear();
        foreach (var life in _lives.Values)
            if (!life.Seen) _gone.Add(life.Key);
        foreach (var key in _gone)
        {
            _lives[key].Still?.Dispose();
            _lives.Remove(key);
        }
        if (_shown.Count > 0) Draw(device, batch);

        Life Of(uint key)
        {
            if (!_lives.TryGetValue(key, out var life))
            {
                _lives.Add(key, life = new Life(key, new GhoulRags(_rig), _rig.Bones) { Tick = f.StageTick - 1 });
                life.Rags.Take(_settled);
            }
            life.Seen = true;
            return life;
        }

        void Show(Life life, int frame, Vector2 facing, Vector2 at, Vector2 drawn, float zoom, float height, Vector3 lean = default, bool still = false)
        {
            zoom *= GhoulBody.Size;
            int column = FacingMath.ToColumn(facing, IsellaRig.Directions), now = f.StageTick;
            // 언 몸은 자락까지 굳는다.
            if (still && life.Rags.Frame >= 0) life.Tick = now;
            for (life.Tick = Math.Clamp(life.Tick, now - Catch, now); life.Tick < now; life.Tick++) life.Rags.Step(frame, column, at / zoom, height / zoom);
            if (life.Rags.Frame < 0) life.Rags.Step(frame, column, at / zoom, height / zoom);
            if (!f.View.Inflate(Around).Contains(drawn)) { life.Settling = false; return; }
            life.Lean = lean * new Vector3(1f / zoom, 1f / zoom, 1f);
            life.Per = zoom * scale;
            life.Rags.Pose(still ? 1f : alpha, life.Pose);
            Measure(life);
            _shown.Add(life);
        }
    }

    /// <summary>쓰러지는 데 걸리는 시간.</summary>
    public static float FallTime => GhoulBody.Die.Count * GhoulBody.F;

    // 예고와 돌진 때만 눈에 불이 든다. 몸빛(GhoulChargeArt)이 오르는 만큼이다.
    private static float Glare(float glow) => Math.Clamp((glow - .2f) / .4f, 0f, 1f);

    // 몸이 덮는 자리. 뼈마다 붙은 살의 상자로 잰다.
    private void Measure(Life life)
    {
        var turn = KnightBone.Yaw(life.Rags.Column * -MathF.PI / 4f);
        var (low, high) = (new Vector2(float.MaxValue), new Vector2(float.MinValue));
        for (int b = 0; b < _rig.Bones; b++)
        {
            var (from, to) = _rig.Boxes[b];
            if (from.X > to.X) continue;
            var skin = turn * _rig.Skin(b, life.Pose[b]);
            var (middle, half) = (IsellaWeave.Turn(skin.At((from + to) * .5f)), (to - from) * .5f);
            var (x, y, z) = (IsellaWeave.Turn(skin.X) * half.X, IsellaWeave.Turn(skin.Y) * half.Y, IsellaWeave.Turn(skin.Z) * half.Z);
            var reach = new Vector2(MathF.Abs(x.X) + MathF.Abs(y.X) + MathF.Abs(z.X), MathF.Abs(x.Y) + MathF.Abs(y.Y) + MathF.Abs(z.Y));
            var at = new Vector2(middle.X, middle.Y);
            (low, high) = (Vector2.Min(low, at - reach), Vector2.Max(high, at + reach));
        }
        (low, high) = CryptCombatArt.Reach(life.Lean, low, high);
        (life.X0, life.Y0) = ((int)MathF.Floor(low.X * life.Per) - 1, (int)MathF.Floor(-high.Y * life.Per) - 1);
        (life.W, life.H) = ((int)MathF.Ceiling(high.X * life.Per) + 1 - life.X0, (int)MathF.Ceiling(-low.Y * life.Per) + 1 - life.Y0);
    }

    private void Draw(GraphicsDevice device, SpriteBatch batch)
    {
        // 키가 큰 것부터 줄을 세워 담는다. 판에 다 못 담으면 남은 것은 기본 그림으로 그린다.
        _shown.Sort((a, b) => b.H != a.H ? b.H.CompareTo(a.H) : a.Key.CompareTo(b.Key));
        int x = 0, y = 0, row = 0, count = 0;
        foreach (var life in _shown)
        {
            int gap = (int)MathF.Ceiling(Gap * life.Per);
            if (x > 0 && x + life.W > Wide) (x, y, row) = (0, y + row, 0);
            if (life.W > Wide || y + life.H > Tall) break;
            (life.X, life.Y, life.Drawn) = (x, y, true);
            (x, row) = (x + life.W + gap, Math.Max(row, life.H + gap));
            count++;
        }
        if (count == 0) return;
        Fit(device, Math.Min(Tall, (y + row + Grain - 1) / Grain * Grain));
        var (color, data, ink, plate) = (_color!, _data!, _ink!, _plate!);

        // 둘을 함께 걸고 지우면 첫째만 지워져 앞 장의 몸이 먹선에 섞인다.
        device.SetRenderTarget(data);
        device.Clear(Color.Transparent);
        (_targets[0], _targets[1]) = (new RenderTargetBinding(color), new RenderTargetBinding(data));
        device.SetRenderTargets(_targets);
        device.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, Color.Transparent, 1f, 0);
        device.BlendState = BlendState.Opaque;
        device.DepthStencilState = DepthStencilState.Default;
        device.RasterizerState = RasterizerState.CullNone;
        device.SetVertexBuffer(_points);
        device.Indices = _facets;
        for (int i = 0; i < count; i++) Body(device, _shown[i], plate);
        device.SetVertexBuffer(null);

        float per = _shown[0].Per;
        _fx.Parameters["Texel"].SetValue(new XnaVector4(1f / color.Width, 1f / color.Height, per / plate.Width, per / plate.Height));
        _fx.Parameters["Data"].SetValue(data);
        Pass(color, ink, "PaintInk", SamplerState.PointClamp, Fine, Fine);
        Pass(ink, plate, "Down", SamplerState.LinearClamp, Fine, 1);

        for (int i = 0; i < count; i++)
            if (_shown[i] is { Settling: true } life) Settle(device, batch, life, plate);

        // 몸이 놓인 자리만 그린다.
        void Pass(Texture2D from, RenderTarget2D to, string technique, SamplerState sampler, int read, int write)
        {
            device.SetRenderTarget(to);
            device.Clear(Color.Transparent);
            _fx.CurrentTechnique = _fx.Techniques[technique];
            batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, sampler, DepthStencilState.None, RasterizerState.CullNone, _fx);
            for (int i = 0; i < count; i++)
            {
                var l = _shown[i];
                batch.Draw(from, new Rectangle(l.X * write, l.Y * write, l.W * write, l.H * write), new Rectangle(l.X * read, l.Y * read, l.W * read, l.H * read), Color.White);
            }
            batch.End();
        }
    }

    private void Fit(GraphicsDevice device, int height)
    {
        if (_plate is { } now && now.Height >= height) return;
        Release();
        _plate = new RenderTarget2D(device, Wide, height, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        _color = new RenderTarget2D(device, Wide * Fine, height * Fine, false, SurfaceFormat.Color, DepthFormat.Depth24, 0, RenderTargetUsage.DiscardContents);
        _data = new RenderTarget2D(device, Wide * Fine, height * Fine, false, SurfaceFormat.HalfVector4, DepthFormat.None, 0, RenderTargetUsage.DiscardContents);
        _ink = new RenderTarget2D(device, Wide * Fine, height * Fine, false, SurfaceFormat.HalfVector4, DepthFormat.None, 0, RenderTargetUsage.DiscardContents);
    }

    private void Body(GraphicsDevice device, Life life, RenderTarget2D plate)
    {
        for (int b = 0; b < _rig.Bones; b++)
        {
            var skin = _rig.Skin(b, life.Pose[b]);
            _palette[b * 4] = new(skin.X.X, skin.Y.X, skin.Z.X, skin.T.X);
            _palette[b * 4 + 1] = new(skin.X.Y, skin.Y.Y, skin.Z.Y, skin.T.Y);
            _palette[b * 4 + 2] = new(skin.X.Z, skin.Y.Z, skin.Z.Z, skin.T.Z);
            _palette[b * 4 + 3] = new(IsellaRags.Twist(skin) * (-4f / MathF.PI), _rig.Parts[b], 0f, 0f);
        }
        int column = life.Rags.Column;
        var turn = KnightBone.Yaw(column * -MathF.PI / 4f);
        _bones.Parameters["Frame"].SetValue(new XnaVector4((life.X - life.X0) / life.Per, (life.Y - life.Y0) / life.Per, plate.Width / life.Per, plate.Height / life.Per));
        _bones.Parameters["Lean"].SetValue(new XnaVector3(life.Lean.X, life.Lean.Y, life.Lean.Z));
        _bones.Parameters["Body"].SetValue(new XnaVector4(turn.X.X, turn.X.Y, column, life.Glare));
        _bones.Parameters["Lit"].SetValue(life.Lit);
        _bones.Parameters["Bones"].SetValue(_palette);
        _bones.CurrentTechnique.Passes[0].Apply();
        device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, _rig.Facets.Length / 3);
    }

    // 다 쓰러져 움직이지 않는 시체를 제 그림 한 장으로 옮긴다.
    private static void Settle(GraphicsDevice device, SpriteBatch batch, Life life, Texture2D plate)
    {
        life.Still?.Dispose();
        life.Still = new RenderTarget2D(device, life.W, life.H, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        life.StillPer = life.Per;
        device.SetRenderTarget(life.Still);
        batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone);
        batch.Draw(plate, new Rectangle(0, 0, life.W, life.H), new Rectangle(life.X, life.Y, life.W, life.H), Color.White);
        batch.End();
    }

    /// <summary>몸이 그려진 그림과 그 그림이 놓일 자리. 화면 밖이라 그리지 않았으면 아무것도 바꾸지 않는다.</summary>
    /// <param name="foot">발 자리(월드 px).</param>
    public bool Apply(uint key, Vector2 foot, float zoom, ref Texture2D tex, ref RectI src, ref RectF dest)
    {
        if (!_lives.TryGetValue(key, out var life)) return false;
        if (life.Still is { } still) (tex, src) = (still, new RectI(0, 0, life.W, life.H));
        else if (life.Drawn && _plate is { } plate) (tex, src) = (plate, new RectI(life.X, life.Y, life.X + life.W, life.Y + life.H));
        else return false;
        float pixel = zoom * GhoulBody.Size / life.Per;
        float left = foot.X + life.X0 * pixel, top = foot.Y + life.Y0 * pixel;
        dest = new RectF(left, top, left + life.W * pixel, top + life.H * pixel);
        return true;
    }

    /// <summary>가슴 가운데의 화면 자리(발에서 잰 월드 px). 상처를 얹는 데 쓴다.</summary>
    public Vector2 Chest(uint key, float zoom)
    {
        if (!_lives.TryGetValue(key, out var life)) return Vector2.Zero;
        var p = IsellaWeave.Turn(KnightBone.Yaw(life.Rags.Column * -MathF.PI / 4f).At((life.Pose[GhoulBody.Chest].T + life.Pose[GhoulBody.Neck].T) * .5f));
        return new Vector2(p.X, -p.Y) * (zoom * GhoulBody.Size);
    }

    /// <summary>두 눈의 자리(발에서 잰 화면 자리, 월드 px)와 보이는 몫. 얼굴이 저쪽을 보면 0 이다.</summary>
    public readonly record struct Eyes(Vector2 Right, float RightSeen, Vector2 Left, float LeftSeen, Vector2 Ahead);

    public Eyes? Look(uint key, float zoom)
    {
        if (!_lives.TryGetValue(key, out var life) || !life.Drawn) return null;
        var turn = KnightBone.Yaw(life.Rags.Column * -MathF.PI / 4f);
        var head = turn * life.Pose[GhoulBody.Head];
        float size = zoom * GhoulBody.Size;
        var (right, left) = (One(GhoulBody.Rags * 2, 1f), One(GhoulBody.Rags * 2 + 1, -1f));
        var ahead = IsellaWeave.Turn(head.Y);
        return new(right.At, right.Seen, left.At, left.Seen, new Vector2(ahead.X, -ahead.Y));

        (Vector2 At, float Seen) One(int mark, float side)
        {
            var p = IsellaWeave.Turn(head.At(_rig.Marks[mark].At));
            // 눈두덩이 덮으므로 눈은 앞과 조금 아래, 제 옆을 본다.
            float seen = Vector3.Normalize(IsellaWeave.Turn(head.Y + head.X * (.45f * side) - head.Z * .15f)).Z;
            return (new Vector2(p.X, -p.Y) * size, Math.Clamp((seen - .05f) / .35f, 0f, 1f));
        }
    }

    private void Release()
    {
        _plate?.Dispose();
        _color?.Dispose();
        _data?.Dispose();
        _ink?.Dispose();
    }

    private void Clear()
    {
        foreach (var life in _lives.Values) life.Still?.Dispose();
        _lives.Clear();
    }

    public void Dispose()
    {
        Clear();
        Release();
        _points.Dispose();
        _facets.Dispose();
        _bones.Dispose();
        _fx.Dispose();
    }
}
