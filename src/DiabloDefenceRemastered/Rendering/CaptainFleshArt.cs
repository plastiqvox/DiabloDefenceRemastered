using System.Runtime.InteropServices;
using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Rectangle = Microsoft.Xna.Framework.Rectangle;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 해골 대장의 실시간 3D 몸(2027-01-01). 그리는 법은 무덤지기(<see cref="GraveFleshArt"/>)와 같다. 몸은 여덟 방향으로 끊고 <see cref="CaptainBody"/> 의 장마다 자세 하나만 보이고,
/// 명부 가죽·외투·머리카락·사슬·종·턱·못은 <see cref="CaptainRags"/> 가 틱마다 풀어 이어서 움직인다.
/// 입 안과 명부의 빛은 다음 타격을 알리므로 장에 묶지 않고 시뮬레이션 시계를 그대로 따른다.
/// 깃대를 뽑으면 명부 가죽은 종 속으로 말려 들어가고, 미늘창과 큰 사슬, 못과 턱은 그 자리의 바닥에 남는다(<see cref="Relics"/>).
/// </summary>
internal sealed class CaptainFleshArt : IDisposable
{
    private const int Fine = 2;                                              // 판의 화소 하나에 가로세로로 그리는 수
    private const float Around = 180f;                                       // 화면 밖 이만큼까지 그린다
    private const float Kneeling = 29f, Seated = 16f;                        // 골반이 이보다 낮으면 꿇은 몸, 주저앉은 몸이다
    private const int Catch = 6;                                             // 한 프레임에 풀 틱의 끝. 멈췄다 돌아오면 그만큼만 따라잡는다

    /// <summary>파일에서 읽어 둔 것. 그래픽 장치 없이 작업 스레드에서 만든다. 그림은 명부 가죽, 외투, 머리카락, 쇠붙이 순서다. Calm 은 덧칠을 받은 자세의 밝기다.</summary>
    public sealed record Raw(IsellaRig Rig, IsellaWeave Weave, CaptainRags Settled, FleshSkin[] Skins, FleshSkin[] Paint, float[][] Calm, byte[] Bones, byte[] Shader);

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

    private static readonly VertexDeclaration Woven = new(
        new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
        new VertexElement(12, VertexElementFormat.Vector2, VertexElementUsage.TextureCoordinate, 0),
        new VertexElement(20, VertexElementFormat.Vector2, VertexElementUsage.TextureCoordinate, 1),
        new VertexElement(28, VertexElementFormat.Vector3, VertexElementUsage.TextureCoordinate, 2));

    /// <summary>바닥에 남은 미늘창 한 벌: 판과 그 판에서 쓰는 자리, 떨어뜨릴 때의 발 자리(월드 px)와 배율.</summary>
    public readonly record struct Relic(uint Key, Texture2D Plate, RectI Source, RectF Dest, Vector2 At);

    private sealed class Life(uint key, CaptainRags rags)
    {
        public readonly uint Key = key;
        public readonly CaptainRags Rags = rags;
        public int Tick = int.MinValue;            // 여기까지 풀었다
        public RenderTarget2D? Plate, Left;        // 몸이 든 판, 바닥에 남은 것이 든 판
        public float Per, LeftPer, Zoom;           // 칸의 월드 px 하나에 드는 판의 화소, 그림 배율
        public RectI Bounds, LeftBounds;           // 몸이 덮은 자리(판의 화소)
        public Vector3 Lean;                       // 맞아서 밀린 만큼(CryptCombatArt.Lean). 몸의 px
        public Vector2 Foot, LeftAt;               // 마지막으로 푼 틱의 발, 미늘창을 떨어뜨린 발
        public CaptainBody.Signs Signs;
        public float Edge, Lift;                   // 날이 되비추는 빛(휘두르는 동안), 발밑에서 바닥까지의 깊이
        public bool Seen, Drawn, Late, Open, Lasting;
        public Spot Mouth, Roll, Fist;             // 입과 명부의 가운데, 사슬을 쥔 왼손
        public MordenBody.Clip? Fall;              // 쓰러지는 동작. 죽을 때의 자세로 한 번 고른다
        public readonly Spot[] Rings = new Spot[Captain.Chains];
    }

    private readonly Effect _bones, _fx;
    private readonly IsellaRig _rig;
    private readonly IsellaWeave _weave;
    private readonly CaptainRags _settled;
    private readonly Texture2D[] _skins, _paint;
    private readonly float[][] _calm;
    private readonly (int From, int Count) _big;    // 앞에 늘어진 큰 사슬의 면
    private readonly VertexBuffer _points;
    private readonly DynamicVertexBuffer _corners;
    private readonly IndexBuffer _facets, _folds;
    private readonly IsellaWeave.Corner[] _build;
    private readonly KnightBone[] _pose;
    private readonly Vector3[] _threads;
    private readonly XnaVector4[] _palette;
    private readonly RenderTargetBinding[] _targets = new RenderTargetBinding[2];
    private readonly List<Life> _lives = [];
    private RenderTarget2D? _color, _data, _ink;
    private World? _world;

    public static Raw Read(string assets)
    {
        string At(string rel) => Path.Combine(assets, rel);
        static byte[] Shader(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", name));
        var skins = Task.Run(() => FleshSkin.Read(File.ReadAllBytes(At(CaptainBody.SkinFile))));
        var paint = Task.Run(() => FleshSkin.Read(File.ReadAllBytes(At(CaptainBody.PaintFile))));
        using var file = File.OpenRead(At(CaptainBody.File));
        var rig = IsellaRig.Read(file);
        if (rig.Poses != CaptainBody.Frames || rig.Bones != CaptainBody.Bones) throw new InvalidDataException($"해골 대장의 장과 뼈 수가 다르다: {rig.Poses}, {rig.Bones}");
        if (skins.Result.Length != IsellaRig.Skins) throw new InvalidDataException($"해골 대장의 그림 {skins.Result.Length}장");
        if (paint.Result.Length != IsellaRig.Directions) throw new InvalidDataException($"해골 대장의 덧칠 {paint.Result.Length}장");
        var (weave, settled) = (new IsellaWeave(rig, 1f), CaptainRags.Settled(rig, CaptainBody.Idle.Start));
        return new Raw(rig, weave, settled, skins.Result, paint.Result, Calm(rig, weave, settled), Shader("CaptainBones.mgfxo"), Shader("Flesh.mgfxo"));
    }

    // 방향마다, 가만히 서서 늘어진 천과 머리카락의 밝기. GPT 덧칠을 받은 자세다.
    private static float[][] Calm(IsellaRig rig, IsellaWeave weave, CaptainRags settled)
    {
        var (pose, threads, build) = (new KnightBone[rig.Bones], new Vector3[rig.Threads.Length], new IsellaWeave.Corner[weave.Points]);
        weave.Dress(build);
        return [.. Enumerable.Range(0, IsellaRig.Directions).Select(d =>
        {
            var rags = new CaptainRags(rig);
            rags.Take(settled, d);
            for (int i = 0; i < 60; i++) rags.Step(CaptainBody.Idle.Start, d, default, 0f, 1, 0, false);
            rags.Pose(1f, false, false, true, pose);
            rags.Hang(1f, pose, threads);
            weave.Fill(threads, default, build);
            return build.Select(c => c.Glow).ToArray();
        })];
    }

    /// <summary>읽어 둔 것을 그래픽 메모리에 올린다. 못 읽었으면 null 이고, 그때는 적 정의의 기본 그림으로 그린다.</summary>
    public static CaptainFleshArt? TryCreate(GraphicsDevice device, Task<Raw> reading, IAppLog log)
    {
        try
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var raw = reading.GetAwaiter().GetResult();
            var waited = clock.ElapsedMilliseconds;
            var made = new CaptainFleshArt(device, raw);
            log.Info($"CAPTAIN mesh=on points={raw.Rig.Points}+{raw.Weave.Points} faces={(raw.Rig.Facets.Length + raw.Weave.Facets.Length) / 3} poses={raw.Rig.Poses} threads={raw.Rig.Threads.Length} wait_ms={waited} load_ms={clock.ElapsedMilliseconds}");
            return made;
        }
        catch (Exception e)
        {
            log.Info($"CAPTAIN mesh=off reason=\"{e.GetBaseException().Message}\"");
            return null;
        }
    }

    private CaptainFleshArt(GraphicsDevice device, Raw raw)
    {
        (_rig, _weave, _settled) = (raw.Rig, raw.Weave, raw.Settled);
        (_bones, _fx) = (new Effect(device, raw.Bones), new Effect(device, raw.Shader));
        _skins = [.. raw.Skins.Select(s => MordenFleshArt.Picture(device, s))];
        (_paint, _calm) = ([.. raw.Paint.Select(s => MordenFleshArt.Picture(device, s))], raw.Calm);
        (_pose, _threads, _palette) = (new KnightBone[_rig.Bones], new Vector3[_rig.Threads.Length], new XnaVector4[_rig.Bones * 4]);
        _big = _weave.Links(0);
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
        _facets = new IndexBuffer(device, IndexElementSize.ThirtyTwoBits, _rig.Facets.Length, BufferUsage.WriteOnly);
        _facets.SetData(_rig.Facets);
        _build = new IsellaWeave.Corner[_weave.Points];
        _weave.Dress(_build);
        _corners = new DynamicVertexBuffer(device, Woven, _build.Length, BufferUsage.WriteOnly);
        _folds = new IndexBuffer(device, IndexElementSize.SixteenBits, _weave.Facets.Length, BufferUsage.WriteOnly);
        _folds.SetData(_weave.Facets);
    }

    /// <summary>살아 있는 해골 대장이 방에 있는지.</summary>
    public static bool Present(World world)
    {
        foreach (var e in world.Enemies.Items)
            if (!e.Removed && Captain.Is(e)) return true;
        return false;
    }

    /// <summary>이번 프레임에 보일 대장들을 저마다의 판에 그린다. 월드 타깃을 걸기 전에 부른다.</summary>
    public void Prepare(GraphicsDevice device, SpriteBatch batch, WorldFrame f, FxSystem fx, float alpha, int scale)
    {
        if (!ReferenceEquals(_world, f.World))
        {
            _world = f.World;
            Clear();
        }
        foreach (var life in _lives) (life.Seen, life.Drawn) = (false, false);
        Bake(device, batch);
        foreach (var e in f.World.Enemies.Items)
        {
            if (e.Removed || e.Dead || !Captain.Is(e)) continue;
            var pose = CryptCombatArt.Sample(e, null, f.World.Tick - 1);
            if (pose.Sheet != CryptSheet.Captain) continue;
            var s = Captain.Slot(e);
            var life = Of(e.Id.Key, pose.Direction);
            if (s.Late && !life.Late)
            {
                // 깃대를 뽑고 일어서는 순간의 모습 그대로 미늘창을 바닥에 남긴다. 그 순간을 못 봤으면 남길 것이 없다.
                if (life.Rags.Frame >= CaptainBody.Answer.Start && life.Rags.Frame < CaptainBody.Answer.Start + CaptainBody.Answer.Count) Leave(device, batch, life, scale);
                life.Late = true;
                life.Rags.Leave();
            }
            bool acting = Captain.Acting(e, out var stage);
            float time = e.Action.T + (alpha - 1f) * World.Dt;
            life.Signs = acting ? CaptainBody.Signal(e.Action, time) : default;
            life.Edge = acting && !s.Late && stage is Captain.Cut or Captain.Nail ? Math.Clamp(1f - MathF.Abs(time - Captain.Windup(e.Action) + .05f) / .14f, 0f, 1f) : 0f;
            (life.Open, life.Lasting) = (CaptainBody.Gapes(e), acting && stage == Captain.Answer);
            Show(life, pose.Index, pose.Direction, e.Pos, Vector2.Lerp(e.PrevPos, e.Pos, alpha), e.Def.Scale, CryptCombatArt.Lean(e, f.World.Tick - 1), acting ? CaptainBody.Aloft(e.Action, e.Action.T) : 0f,
                s.Late || acting && stage == Captain.Answer && e.Action.Hit ? 0 : s.Jaws, CaptainBody.Pulled(e), s.Late || acting && stage == Captain.Answer && e.Action.Hit, still: e.FrozenTime > 0f);
        }
        for (var i = 0; i < fx.CorpseCount; i++)
        {
            ref readonly var c = ref fx.CorpseAt(i);
            if (c.Enemy.Id != Captain.Id) continue;
            if (c.Vanish || c.Mark == DeathMark.Shatter)
            {
                // 사라지는 동안 마지막 모습을 그대로 쓴다(WorldRenderer.LastLook).
                uint gone = c.Id.Key;
                if (WorldRenderer.Fading(c, f.StageTick) && _lives.Find(l => l.Key == gone) is { Plate: not null } last) last.Seen = last.Drawn = true;
                continue;
            }
            float age = (f.StageTick - c.Tick + alpha) * World.Dt;
            var life = Of(c.Id.Key, c.Facing);
            (life.Signs, life.Edge, life.Open, life.Lasting) = (default, 0f, true, true);
            // 무릎 꿇고 벌어진 채 죽으면 일어서지 않고 그 자리에서 엎어진다.
            life.Fall ??= !life.Late ? CaptainBody.Die : (life.Rags.Frame < 0 ? Kneeling : _rig.Frame(life.Rags.Frame)[CaptainBody.Hip].T.Z) switch { < Seated => CaptainBody.Die4, < Kneeling => CaptainBody.Die3, _ => CaptainBody.Die2 };
            Show(life, life.Fall.Value.At(age), c.Facing, c.Pos, c.Pos, c.Scale, default, 0f, 0, life.Late ? 3 : 0, life.Rags.Dropped);
        }
        for (int i = _lives.Count - 1; i >= 0; i--)
            if (!_lives[i].Seen)
            {
                _lives[i].Plate?.Dispose();
                _lives[i].Left?.Dispose();
                _lives.RemoveAt(i);
            }

        Life Of(uint key, Vector2 facing)
        {
            var life = _lives.Find(l => l.Key == key);
            if (life is null)
            {
                _lives.Add(life = new Life(key, new CaptainRags(_rig, (int)key)) { Tick = f.StageTick - 1 });
                life.Rags.Take(_settled, FacingMath.ToColumn(facing, IsellaRig.Directions));
            }
            life.Seen = true;
            return life;
        }

        void Show(Life life, int frame, Vector2 facing, Vector2 at, Vector2 drawn, float zoom, Vector3 lean, float lift, int jaws, int pulled, bool dropped, bool still = false)
        {
            int column = FacingMath.ToColumn(facing, IsellaRig.Directions), now = f.StageTick;
            // 언 몸은 자락과 종까지 굳는다.
            if (still && life.Rags.Frame >= 0) life.Tick = now;
            for (life.Tick = Math.Clamp(life.Tick, now - Catch, now); life.Tick < now; life.Tick++) life.Rags.Step(frame, column, at / zoom, lift, jaws, pulled, dropped);
            if (life.Rags.Frame < 0) life.Rags.Step(frame, column, at / zoom, lift, jaws, pulled, dropped);
            (life.Foot, life.Zoom) = (at, zoom);
            if (!f.View.Inflate(Around).Contains(drawn)) return;
            life.Drawn = true;
            life.Lean = lean * new Vector3(1f / zoom, 1f / zoom, 1f);
            life.Lift = lift / (.8660254f * zoom);
            life.Per = zoom * scale;
            Draw(device, batch, life, still ? 1f : alpha, (f.StageTick + alpha) * World.Dt);
        }
    }

    // 바닥에 남을 것만 따로 판에 굽는다.
    private void Leave(GraphicsDevice device, SpriteBatch batch, Life life, int scale)
    {
        (life.LeftAt, life.LeftPer) = (life.Foot, life.Zoom * scale);
        (life.Per, life.Lean, life.Signs, life.Edge, life.Lasting) = (life.LeftPer, default, default, 0f, true);
        Draw(device, batch, life, 1f, 0f, left: true);
    }

    private static bool Dropped(int bone) => bone is CaptainBody.Halberd or CaptainBody.Bell or >= CaptainBody.Nail0 and < CaptainBody.Hung0 + Captain.MostJaws;

    private void Draw(GraphicsDevice device, SpriteBatch batch, Life life, float mix, float time, bool left = false)
    {
        var rags = life.Rags;
        rags.Pose(mix, life.Open, life.Late, life.Lasting, _pose);
        rags.Hang(mix, _pose, _threads);
        _weave.Fill(_threads, default, _build);
        var calm = _calm[rags.Column];
        for (int i = 0; i < _build.Length; i++) _build[i].Calm = calm[i];
        _corners.SetData(_build, 0, _build.Length, SetDataOptions.Discard);
        var turn = KnightBone.Yaw(rags.Column * -MathF.PI / 4f);
        var (low, high) = (new Vector2(float.MaxValue), new Vector2(float.MinValue));
        if (!left) foreach (ref readonly var corner in _build.AsSpan()) Cover(corner.At);
        else for (int i = 0; i < _big.Count; i++) Cover(_build[_weave.Facets[_big.From + i]].At);
        for (int b = 0; b < _rig.Bones; b++)
        {
            var skin = _rig.Skin(b, _pose[b]);
            var (from, to) = _rig.Boxes[b];
            bool shown = from.X <= to.X && skin.X.LengthSquared() >= .01f && (!left || Dropped(b));
            if (!shown) skin = default;
            _palette[b * 4] = new(skin.X.X, skin.Y.X, skin.Z.X, skin.T.X);
            _palette[b * 4 + 1] = new(skin.X.Y, skin.Y.Y, skin.Z.Y, skin.T.Y);
            _palette[b * 4 + 2] = new(skin.X.Z, skin.Y.Z, skin.Z.Z, skin.T.Z);
            _palette[b * 4 + 3] = new(shown ? IsellaRags.Twist(skin) * (-4f / MathF.PI) : 0f, _rig.Parts[b], 0f, 0f);
            if (!shown) continue;
            for (int k = 0; k < 8; k++)
                Cover(IsellaWeave.Turn(turn.Turn(skin.At(new((k & 1) == 0 ? from.X : to.X, (k & 2) == 0 ? from.Y : to.Y, (k & 4) == 0 ? from.Z : to.Z)))));
        }
        if (!left)
        {
            (life.Mouth, life.Roll) = (Place(_pose[CaptainBody.Head], CaptainBody.Mouth, rags.Column), Place(_pose[CaptainBody.Pole], CaptainBody.Bar - new Vector3(0f, 0f, 9f), rags.Column));
            life.Fist = Place(_pose[CaptainBody.HandL], new(0f, 0f, -3.4f), rags.Column);
            for (int i = 0; i < life.Rings.Length; i++) life.Rings[i] = Place(_pose[CaptainBody.Chest], CaptainBody.Rings[i], rags.Column);
        }

        int pw = (int)MathF.Ceiling(CaptainBody.Width * life.Per), ph = (int)MathF.Ceiling(CaptainBody.Height * life.Per);
        (low, high) = CryptCombatArt.Reach(life.Lean, low, high);
        var bounds = new RectI(Math.Max(0, (int)((CaptainBody.RootX + low.X) * life.Per) - 2), Math.Max(0, (int)((CaptainBody.RootY - high.Y) * life.Per) - 2),
            Math.Min(pw, (int)((CaptainBody.RootX + high.X) * life.Per) + 3), Math.Min(ph, (int)((CaptainBody.RootY - low.Y) * life.Per) + 3));
        ref var plate = ref left ? ref life.Left : ref life.Plate;
        if (left) life.LeftBounds = bounds;
        else life.Bounds = bounds;
        if (plate?.Width != pw || plate.Height != ph)
        {
            plate?.Dispose();
            plate = new RenderTarget2D(device, pw, ph, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        }
        int w = pw * Fine, h = ph * Fine;
        if (_color?.Width != w || _color.Height != h)
        {
            _color?.Dispose();
            _data?.Dispose();
            _ink?.Dispose();
            _color = new RenderTarget2D(device, w, h, false, SurfaceFormat.Color, DepthFormat.Depth24, 0, RenderTargetUsage.DiscardContents);
            _data = new RenderTarget2D(device, w, h, false, SurfaceFormat.HalfVector4, DepthFormat.None, 0, RenderTargetUsage.DiscardContents);
            _ink = new RenderTarget2D(device, w, h, false, SurfaceFormat.HalfVector4, DepthFormat.None, 0, RenderTargetUsage.DiscardContents);
        }

        // 둘을 함께 걸고 지우면 첫째만 지워져 앞 장의 몸이 먹선에 섞인다.
        device.SetRenderTarget(_data);
        device.Clear(Color.Transparent);
        (_targets[0], _targets[1]) = (new RenderTargetBinding(_color), new RenderTargetBinding(_data));
        device.SetRenderTargets(_targets);
        device.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, Color.Transparent, 1f, 0);
        device.BlendState = BlendState.Opaque;
        device.DepthStencilState = DepthStencilState.Default;
        device.RasterizerState = RasterizerState.CullNone;
        var frame = new XnaVector4(CaptainBody.RootX, CaptainBody.RootY, pw / life.Per, ph / life.Per);
        var lean = new XnaVector3(life.Lean.X, life.Lean.Y, life.Lean.Z);
        _bones.Parameters["Frame"].SetValue(frame);
        _bones.Parameters["Lean"].SetValue(lean);
        _bones.Parameters["Body"].SetValue(new XnaVector4(turn.X.X, turn.X.Y, rags.Column, 1f));
        _bones.Parameters["Call"].SetValue(new XnaVector4(life.Signs.Mouth, time % 64f, life.Edge, left ? 99f : life.Lift));
        _bones.Parameters["Bones"].SetValue(_palette);
        _bones.CurrentTechnique.Passes[0].Apply();
        device.SetVertexBuffer(_points);
        device.Indices = _facets;
        device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, _rig.Facets.Length / 3);

        device.SetVertexBuffer(_corners);
        device.Indices = _folds;
        _fx.Parameters["Frame"].SetValue(frame);
        _fx.Parameters["Lean"].SetValue(lean);
        _fx.Parameters["Painted"].SetValue(_paint[rags.Column]);
        _fx.Parameters["Tally"].SetValue(new XnaVector4(life.Signs.Lines, life.Signs.Line, CaptainBody.LineFirst, CaptainBody.LineStep));
        for (int skin = 0; skin < IsellaRig.Skins; skin++)
        {
            _fx.CurrentTechnique = _fx.Techniques[skin == 0 ? "Roster" : "Paint"];
            _fx.Parameters["Skin"].SetValue(_skins[skin]);
            _fx.CurrentTechnique.Passes[0].Apply();
            var (from, count) = _weave.Parts[skin];
            if (left)
            {
                if (skin == IsellaRig.MetalSkin) Facets(_big.From, _big.Count);
            }
            else if (skin == IsellaRig.MetalSkin && life.Late)
            {
                Facets(from, _big.From - from);
                Facets(_big.From + _big.Count, from + count - _big.From - _big.Count);
            }
            else Facets(from, count);
        }
        device.SetVertexBuffer(null);

        _fx.Parameters["Texel"].SetValue(new XnaVector4(1f / w, 1f / h, life.Per / pw, life.Per / ph));
        _fx.Parameters["Data"].SetValue(_data);
        Pass(_color!, _ink!, "PaintInk", SamplerState.PointClamp);
        Pass(_ink!, plate, "Down", SamplerState.LinearClamp);

        void Facets(int from, int count)
        {
            if (count > 0) device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, from, count / 3);
        }

        void Cover(Vector3 p) => (low, high) = (Vector2.Min(low, new Vector2(p.X, p.Y)), Vector2.Max(high, new Vector2(p.X, p.Y)));

        void Pass(Texture2D from, RenderTarget2D to, string technique, SamplerState sampler)
        {
            device.SetRenderTarget(to);
            _fx.CurrentTechnique = _fx.Techniques[technique];
            batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, sampler, DepthStencilState.None, RasterizerState.CullNone, _fx);
            batch.Draw(from, new Rectangle(0, 0, to.Width, to.Height), Color.White);
            batch.End();
        }
    }

    /// <summary>몸이 든 판과 그 판이 놓일 자리. 화면 밖이라 그리지 않았으면 아무것도 바꾸지 않는다.</summary>
    /// <param name="foot">발 자리(월드 px). 뛰어올랐으면 그만큼 올린 자리다.</param>
    public bool Apply(uint key, Vector2 foot, float zoom, ref Texture2D tex, ref RectI src, ref RectF dest)
    {
        if (_lives.Find(l => l.Key == key) is not { Drawn: true, Plate: { } plate } life) return false;
        (tex, src, dest) = (plate, life.Bounds, Box(life.Bounds, foot, zoom, life.Per));
        return true;
    }

    private static RectF Box(RectI src, Vector2 foot, float zoom, float per)
    {
        float left = foot.X - CaptainBody.RootX * zoom, top = foot.Y - CaptainBody.RootY * zoom, pixel = zoom / per;
        return new RectF(left + src.X0 * pixel, top + src.Y0 * pixel, left + src.X1 * pixel, top + src.Y1 * pixel);
    }

    // ── 사슬에 들려 휘둘리는 부하 ────────────────────────────

    // 부하는 2D 그림이다. 돌린 모습을 작은 판에 미리 구워 몸, 테두리, 그림자, 불빛이 모두 같은 그림을 쓰게 한다. 그림과 각은 지난 프레임에 적어 둔 것이다.
    private sealed class Swung(uint key)
    {
        public readonly uint Key = key;
        public Texture2D? From;
        public RectI Source;
        public Vector2 Pivot;                      // 걸린 턱(그림의 화소)
        public float Turn;
        public bool Asked;
        public RenderTarget2D? Plate;
        public bool Baked;
    }

    private readonly List<Swung> _swung = [];

    private void Bake(GraphicsDevice device, SpriteBatch batch)
    {
        for (int i = _swung.Count - 1; i >= 0; i--)
        {
            var one = _swung[i];
            if (!one.Asked || one.From is null || one.From.IsDisposed)
            {
                one.Plate?.Dispose();
                _swung.RemoveAt(i);
                continue;
            }
            one.Asked = false;
            var far = Vector2.Max(one.Pivot, new Vector2(one.Source.Width, one.Source.Height) - one.Pivot);
            int side = Math.Min(1024, 2 * (int)MathF.Ceiling(far.Length()) + 4);
            if (one.Plate is null || one.Plate.Width < side)
            {
                one.Plate?.Dispose();
                one.Plate = new RenderTarget2D(device, side, side, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
            }
            device.SetRenderTarget(one.Plate);
            device.Clear(Color.Transparent);
            batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone);
            batch.Draw(one.From, new Microsoft.Xna.Framework.Vector2(one.Plate.Width * .5f), new Rectangle(one.Source.X0, one.Source.Y0, one.Source.Width, one.Source.Height), Color.White, one.Turn,
                new Microsoft.Xna.Framework.Vector2(one.Pivot.X, one.Pivot.Y), 1f, SpriteEffects.None, 0f);
            batch.End();
            one.Baked = true;
        }
    }

    /// <summary>턱이 걸린 자리를 축으로 돌린 부하의 그림으로 바꾼다. 처음 들린 프레임에는 아직 구운 것이 없어 그대로 둔다.</summary>
    public void Swing(uint key, Vector2 jaw, float turn, ref Texture2D tex, ref RectI src, ref RectF dest)
    {
        var one = _swung.Find(s => s.Key == key);
        if (one is null) _swung.Add(one = new(key));
        float zoom = dest.Width / src.Width;
        (one.From, one.Source, one.Pivot, one.Turn, one.Asked) = (tex, src, new((jaw.X - dest.X0) / zoom, (jaw.Y - dest.Y0) / zoom), turn, true);
        if (!one.Baked || one.Plate is not { } plate) return;
        float half = plate.Width * .5f * zoom;
        (tex, src, dest) = (plate, new RectI(0, 0, plate.Width, plate.Height), new RectF(jaw.X - half, jaw.Y - half, jaw.X + half, jaw.Y + half));
    }

    /// <summary>바닥에 남은 미늘창들. 시체와 같은 층에 그린다.</summary>
    public IEnumerable<Relic> Relics
    {
        get
        {
            foreach (var life in _lives)
                if (life.Left is { } plate) yield return new(life.Key, plate, life.LeftBounds, Box(life.LeftBounds, life.LeftAt, life.Zoom, life.LeftPer), life.LeftAt);
        }
    }

    /// <summary>몸의 한 점: 발에서 잰 화면 자리(월드 px, 아래가 +)와 바닥에서 뜬 높이.</summary>
    public readonly record struct Spot(Vector2 At, float Lift)
    {
        public static Spot operator *(Spot s, float zoom) => new(s.At * zoom, s.Lift * zoom);
    }

    public IsellaRig Rig => _rig;

    /// <summary>뼈에 붙은 점을 화면에 놓는다.</summary>
    public static Spot Place(in KnightBone bone, Vector3 local, int column, float zoom = 1f)
    {
        var p = KnightBone.Yaw(column * -MathF.PI / 4f).Turn(bone.At(local));
        return new(new Vector2(-p.X, p.Y * .5f - p.Z * .8660254f) * zoom, p.Z * .8660254f * zoom);
    }

    private Life? Find(uint key) => _lives.Find(l => l.Key == key) is { Drawn: true } life ? life : null;

    /// <summary>사슬이 걸린 갈비뼈의 고리.</summary>
    public Spot? Ring(uint key, int chain, float zoom) => Find(key) is { } life ? life.Rings[chain] * zoom : null;

    /// <summary>사슬을 쥐는 왼손.</summary>
    public Spot? Fist(uint key, float zoom) => Find(key) is { } life ? life.Fist * zoom : null;

    /// <summary>지금 보이는 장. 그리지 않았으면 −1.</summary>
    public int Shown(uint key) => Find(key) is { } life ? life.Rags.Frame : -1;

    /// <summary>다음 타격을 알리는 빛: 입과 명부의 자리(명부가 꺼져 있으면 null), 그 세기(0~1).</summary>
    public (Spot Mouth, Spot? Roll, float Power)? Call(uint key, float zoom) =>
        Find(key) is { } life && MathF.Max(life.Signs.Mouth, life.Signs.Line) is > .01f ? (life.Mouth * zoom, life.Signs.Lines > 0 ? life.Roll * zoom : null, life.Signs.Mouth) : null;

    private void Clear()
    {
        foreach (var life in _lives)
        {
            life.Plate?.Dispose();
            life.Left?.Dispose();
        }
        _lives.Clear();
        foreach (var one in _swung) one.Plate?.Dispose();
        _swung.Clear();
    }

    public void Dispose()
    {
        Clear();
        _bones.Dispose();
        _fx.Dispose();
        _points.Dispose();
        _corners.Dispose();
        _facets.Dispose();
        _folds.Dispose();
        _color?.Dispose();
        _data?.Dispose();
        _ink?.Dispose();
        foreach (var skin in _skins) skin.Dispose();
        foreach (var paint in _paint) paint.Dispose();
    }
}
