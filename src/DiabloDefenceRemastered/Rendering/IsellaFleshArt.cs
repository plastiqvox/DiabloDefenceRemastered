using System.Runtime.InteropServices;
using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Audio;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Rectangle = Microsoft.Xna.Framework.Rectangle;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 이셀라의 실시간 3D 몸(2026-12-31). 몸은 모르덴(<see cref="MordenFleshArt"/>)처럼 여덟 방향으로 끊고 <see cref="IsellaBody"/> 의 장마다 자세 하나만 보이고, 고개·턱·반가면·망토·치마·머리카락·사슬은 <see cref="IsellaRags"/> 가 틱마다 풀어 이어서 움직인다.
/// 화면의 화소와 1:1 인 판에 프레임마다 그려 유닛 그림으로 쓴다. 그림자·빛·테두리·가림은 다른 적과 같다. <see cref="Loading.ArtServices.Isella"/> 가 그녀가 나오는 층에서만 들고 있다.
/// </summary>
internal sealed class IsellaFleshArt : IDisposable
{
    public const string Boss = "blackash";
    internal const int Width = 164, Height = 176, RootX = 82, RootY = 132;  // 판의 크기와 발 자리(월드 px)
    private const int Fine = 2;                                             // 판의 화소 하나에 가로세로로 그리는 수
    private const float Around = 320f;                                      // 화면 밖 이만큼까지 그린다. 높이 뛰어도 발 자리는 바닥에 남는다
    private const int Catch = 6;                                            // 한 프레임에 풀 틱의 끝. 멈췄다 돌아오면 그만큼만 따라잡는다

    /// <summary>파일에서 읽어 둔 것. 그래픽 장치 없이 작업 스레드에서 만든다. 그림은 망토, 치마, 머리카락, 쇠붙이 순서다. 덧칠은 방향마다 천과 머리카락을 한 장에 펼친 것이고, Calm 은 그 덧칠을 받은 자세의 밝기다.</summary>
    public sealed record Raw(IsellaRig Rig, IsellaWeave Weave, IsellaRags Settled, FleshSkin[] Skins, FleshSkin[] Paint, float[][] Calm, IsellaSpeech Phase, IsellaSpeech Death, byte[] Bones, byte[] Shader);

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

    private sealed class Life(uint key, IsellaRags rags)
    {
        public readonly uint Key = key;
        public readonly IsellaRags Rags = rags;
        public int Tick = int.MinValue;            // 여기까지 풀었다
        public RenderTarget2D? Plate;
        public float Per;                          // 칸의 월드 px 하나에 드는 판의 화소
        public RectI Bounds;                       // 몸이 덮은 자리(판의 화소)
        public Vector3 Lean;                       // 맞아서 밀린 만큼(CryptCombatArt.Lean). 몸의 px
        public Vector2 Eye;                        // 반가면 뒤의 눈(발에서 잰 월드 px, 아래가 +)과 몸보다 앞에 있는 정도
        public float EyeAhead;
        public int Phase, Spoke = int.MaxValue / 2; // 지난 페이즈와 그 한마디를 시작한 틱(아직이면 먼 뒤)
        public bool Seen, Drawn;
    }

    private readonly Effect _bones, _fx;
    private readonly IsellaRig _rig;
    private readonly IsellaWeave _weave;
    private readonly IsellaRags _settled;
    private readonly IsellaSpeech _phase, _death;
    private readonly Texture2D[] _skins, _paint;
    private readonly float[][] _calm;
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
        IsellaSpeech Speech(string file) => new((File.Exists(At(file)) ? LevelEnvelope.FromWav(File.ReadAllBytes(At(file))) : null) ?? new LevelEnvelope([]));
        static byte[] Shader(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", name));
        var skins = Task.Run(() => FleshSkin.Read(File.ReadAllBytes(At(IsellaRig.SkinFile))));
        var paint = Task.Run(() => FleshSkin.Read(File.ReadAllBytes(At(IsellaRig.PaintFile))));
        using var file = File.OpenRead(At(IsellaRig.File));
        var rig = IsellaRig.Read(file);
        if (rig.Poses != IsellaBody.Frames) throw new InvalidDataException($"이셀라의 장 수가 다르다: {rig.Poses}");
        if (skins.Result.Length != IsellaRig.Skins) throw new InvalidDataException($"이셀라의 그림 {skins.Result.Length}장");
        if (paint.Result.Length != IsellaRig.Directions) throw new InvalidDataException($"이셀라의 덧칠 {paint.Result.Length}장");
        var (weave, settled) = (new IsellaWeave(rig), IsellaRags.Settled(rig));
        return new Raw(rig, weave, settled, skins.Result, paint.Result, Calm(rig, weave, settled), Speech(IsellaSpeech.Phase), Speech(IsellaSpeech.Death), Shader("IsellaBones.mgfxo"), Shader("Flesh.mgfxo"));
    }

    // 방향마다, 가만히 서서 늘어진 천과 머리카락의 밝기. GPT 덧칠을 받은 자세다.
    private static float[][] Calm(IsellaRig rig, IsellaWeave weave, IsellaRags settled)
    {
        var (pose, threads, build) = (new KnightBone[rig.Bones], new Vector3[rig.Threads.Length], new IsellaWeave.Corner[weave.Points]);
        weave.Dress(build);
        return [.. Enumerable.Range(0, IsellaRig.Directions).Select(d =>
        {
            var rags = new IsellaRags(rig);
            rags.Take(settled, d);
            for (int i = 0; i < 60; i++) rags.Step(IsellaBody.Idle.Start, d, default, default, 0f);
            rags.Pose(1f, pose);
            rags.Hang(1f, pose, threads);
            weave.Fill(threads, rags.String(1f, pose), build);
            return build.Select(c => c.Glow).ToArray();
        })];
    }

    /// <summary>읽어 둔 것을 그래픽 메모리에 올린다. 못 읽었으면 null 이고, 그때는 적 정의의 기본 그림으로 그린다.</summary>
    public static IsellaFleshArt? TryCreate(GraphicsDevice device, Task<Raw> reading, IAppLog log)
    {
        try
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var raw = reading.GetAwaiter().GetResult();
            var waited = clock.ElapsedMilliseconds;
            var made = new IsellaFleshArt(device, raw);
            log.Info($"ISELLA mesh=on points={raw.Rig.Points}+{raw.Weave.Points} faces={(raw.Rig.Facets.Length + raw.Weave.Facets.Length) / 3} poses={raw.Rig.Poses} threads={raw.Rig.Threads.Length} wait_ms={waited} load_ms={clock.ElapsedMilliseconds}");
            return made;
        }
        catch (Exception e)
        {
            log.Info($"ISELLA mesh=off reason=\"{e.GetBaseException().Message}\"");
            return null;
        }
    }

    private IsellaFleshArt(GraphicsDevice device, Raw raw)
    {
        (_rig, _weave, _settled, _phase, _death) = (raw.Rig, raw.Weave, raw.Settled, raw.Phase, raw.Death);
        (_bones, _fx) = (new Effect(device, raw.Bones), new Effect(device, raw.Shader));
        _skins = [.. raw.Skins.Select(s => MordenFleshArt.Picture(device, s))];
        (_paint, _calm) = ([.. raw.Paint.Select(s => MordenFleshArt.Picture(device, s))], raw.Calm);
        (_pose, _threads, _palette) = (new KnightBone[_rig.Bones], new Vector3[_rig.Threads.Length], new XnaVector4[_rig.Bones * 4]);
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

    /// <summary>살아 있는 이셀라가 방에 있는지.</summary>
    public static bool Present(World world)
    {
        foreach (var e in world.Enemies.Items)
            if (!e.Removed && e.Def.Id == Boss) return true;
        return false;
    }

    /// <summary>숨진 지 <paramref name="elapsed"/> 초 된 몸에 남은 빛(0~1). 쓰러질 때까지 그대로 있다가 말을 마칠 때 꺼진다.</summary>
    public float Fading(float elapsed)
    {
        float fall = IsellaBody.Die.Count * IsellaBody.F, u = Math.Clamp((elapsed - fall) / MathF.Max(.5f, _death.End - fall), 0f, 1f);
        return 1f - u * u * (3f - 2f * u);
    }

    /// <summary>이번 프레임에 보일 이셀라를 판에 그린다. 월드 타깃을 걸기 전에 부른다.</summary>
    public void Prepare(GraphicsDevice device, SpriteBatch batch, WorldFrame f, FxSystem fx, float alpha, int scale)
    {
        if (!ReferenceEquals(_world, f.World))
        {
            _world = f.World;
            Clear();
        }
        foreach (var life in _lives) (life.Seen, life.Drawn) = (false, false);
        foreach (var e in f.World.Enemies.Items)
        {
            if (e.Removed || e.Dead || e.Def.Id != Boss) continue;
            var pattern = e.Action.Active ? BossWarningArt.Current(e, includeRecovery: true) : null;
            var pose = CryptCombatArt.Sample(e, pattern, f.World.Tick - 1);
            if (pose.Sheet == CryptSheet.Isella)
                Show(e.Id.Key, pose.Index, pose.Direction, e.Pos, e.Def.Scale, IsellaBody.Height(e, (e.Action.Active ? BossWarningArt.Current(e, includeRecovery: true)?.Def.Telegraph?.Time : null) ?? 0f),
                    IsellaBody.Kick(e, pattern, f.World.Tick - 1), CryptCombatArt.Lean(e, f.World.Tick - 1), e.PhaseIdx);
        }
        for (var i = 0; i < fx.CorpseCount; i++)
        {
            ref readonly var c = ref fx.CorpseAt(i);
            if (c.Enemy.Id != Boss) continue;
            if (c.Vanish || c.Mark == DeathMark.Shatter)
            {
                // 사라지는 동안 마지막 모습을 그대로 쓴다(WorldRenderer.LastLook).
                uint gone = c.Id.Key;
                if (WorldRenderer.Fading(c, f.StageTick) && _lives.Find(l => l.Key == gone) is { Plate: not null } last) last.Seen = last.Drawn = true;
                continue;
            }
            Show(c.Id.Key, IsellaBody.Die.At((f.StageTick - c.Tick + alpha) * World.Dt), c.Facing, c.Pos, c.Scale, 0f, died: c.Tick);
        }
        for (int i = _lives.Count - 1; i >= 0; i--)
            if (!_lives[i].Seen)
            {
                _lives[i].Plate?.Dispose();
                _lives.RemoveAt(i);
            }

        void Show(uint key, int frame, Vector2 facing, Vector2 at, float zoom, float height, IsellaBody.Sway kick = default, Vector3 lean = default, int phase = 0, int died = -1)
        {
            int column = FacingMath.ToColumn(facing, IsellaRig.Directions), now = f.StageTick;
            var life = _lives.Find(l => l.Key == key);
            if (life is null)
            {
                _lives.Add(life = new Life(key, new IsellaRags(_rig)) { Tick = now - 1 });
                life.Rags.Take(_settled, column);
            }
            life.Seen = true;
            if (phase > life.Phase) (life.Phase, life.Spoke) = (phase, now);
            for (life.Tick = Math.Clamp(life.Tick, now - Catch, now); life.Tick < now; life.Tick++)
                if (died >= 0) life.Rags.Step(frame, column, kick, at / zoom, height / zoom, say: _death.Say(life.Tick - died));
                else life.Rags.Step(frame, column, kick, at / zoom, height / zoom, _phase.Lift(life.Tick - life.Spoke), _phase.Say(life.Tick - life.Spoke));
            if (!f.View.Inflate(Around).Contains(at)) return;
            life.Drawn = true;
            life.Lean = lean * new Vector3(1f / zoom, 1f / zoom, 1f);
            life.Per = zoom * scale;
            Draw(device, batch, life, alpha);
        }
    }

    private void Draw(GraphicsDevice device, SpriteBatch batch, Life life, float mix)
    {
        var rags = life.Rags;
        rags.Pose(mix, _pose);
        rags.Hang(mix, _pose, _threads);
        _weave.Fill(_threads, rags.String(mix, _pose), _build);
        var calm = _calm[rags.Column];
        for (int i = 0; i < _build.Length; i++) _build[i].Calm = calm[i];
        _corners.SetData(_build, 0, _build.Length, SetDataOptions.Discard);
        var turn = KnightBone.Yaw(rags.Column * -MathF.PI / 4f);
        var (low, high) = (new Vector2(float.MaxValue), new Vector2(float.MinValue));
        foreach (ref readonly var corner in _build.AsSpan()) Cover(corner.At);
        for (int b = 0; b < _rig.Bones; b++)
        {
            var skin = _rig.Skin(b, _pose[b]);
            _palette[b * 4] = new(skin.X.X, skin.Y.X, skin.Z.X, skin.T.X);
            _palette[b * 4 + 1] = new(skin.X.Y, skin.Y.Y, skin.Z.Y, skin.T.Y);
            _palette[b * 4 + 2] = new(skin.X.Z, skin.Y.Z, skin.Z.Z, skin.T.Z);
            _palette[b * 4 + 3] = new(IsellaRags.Twist(skin) * (-4f / MathF.PI), _rig.Parts[b], 0f, 0f);
            var (from, to) = _rig.Boxes[b];
            if (from.X > to.X || skin.X.LengthSquared() < .01f) continue;
            for (int k = 0; k < 8; k++)
            {
                var p = skin.At(new((k & 1) == 0 ? from.X : to.X, (k & 2) == 0 ? from.Y : to.Y, (k & 4) == 0 ? from.Z : to.Z));
                Cover(IsellaWeave.Turn(turn.Turn(p + IsellaBody.Recoil(p, rags.Kick))) * IsellaRig.Size);
            }
        }
        var eye = _rig.Skin(IsellaRig.Head, _pose[IsellaRig.Head]).At(new(-1.48f, 4.6f, 88.8f));
        eye = turn.Turn(eye + IsellaBody.Recoil(eye, rags.Kick));
        var (seen, middle) = (IsellaWeave.Turn(eye) * IsellaRig.Size, turn.Turn(_pose[IsellaRig.Head].T));
        (life.Eye, life.EyeAhead) = (new(seen.X, -seen.Y), (eye.Y - middle.Y) * IsellaRig.Size);

        int pw = (int)MathF.Ceiling(Width * life.Per), ph = (int)MathF.Ceiling(Height * life.Per);
        (low, high) = CryptCombatArt.Reach(life.Lean, low, high);
        life.Bounds = new RectI(Math.Max(0, (int)((RootX + low.X) * life.Per) - 2), Math.Max(0, (int)((RootY - high.Y) * life.Per) - 2),
            Math.Min(pw, (int)((RootX + high.X) * life.Per) + 3), Math.Min(ph, (int)((RootY - low.Y) * life.Per) + 3));
        if (life.Plate?.Width != pw || life.Plate.Height != ph)
        {
            life.Plate?.Dispose();
            life.Plate = new RenderTarget2D(device, pw, ph, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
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
        var frame = new XnaVector4(RootX, RootY, pw / life.Per, ph / life.Per);
        var lean = new XnaVector3(life.Lean.X, life.Lean.Y, life.Lean.Z);
        _bones.Parameters["Frame"].SetValue(frame);
        _bones.Parameters["Lean"].SetValue(lean);
        _bones.Parameters["Body"].SetValue(new XnaVector4(turn.X.X, turn.X.Y, rags.Column, rags.Glow * (rags.Limp ? .3f : 1f)));      // 1페이즈의 눈불은 꺼져 가는 불씨다
        _bones.Parameters["Kick"].SetValue(new XnaVector4(rags.Kick.Kick, rags.Kick.Pull, IsellaRig.Size, 0f));
        _bones.Parameters["Bones"].SetValue(_palette);
        _bones.CurrentTechnique.Passes[0].Apply();
        device.SetVertexBuffer(_points);
        device.Indices = _facets;
        device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, _rig.Facets.Length / 3);

        device.SetVertexBuffer(_corners);
        device.Indices = _folds;
        _fx.Parameters["Frame"].SetValue(frame);
        _fx.Parameters["Lean"].SetValue(lean);
        _fx.CurrentTechnique = _fx.Techniques["Paint"];
        _fx.Parameters["Painted"].SetValue(_paint[rags.Column]);
        for (int skin = 0; skin < IsellaRig.Skins; skin++)
        {
            _fx.Parameters["Skin"].SetValue(_skins[skin]);
            _fx.CurrentTechnique.Passes[0].Apply();
            device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, _weave.Parts[skin].From, _weave.Parts[skin].Count / 3);
        }
        device.SetVertexBuffer(null);

        _fx.Parameters["Texel"].SetValue(new XnaVector4(1f / w, 1f / h, life.Per / pw, life.Per / ph));
        _fx.Parameters["Data"].SetValue(_data);
        Pass(_color!, _ink!, "PaintInk", SamplerState.PointClamp);
        Pass(_ink!, life.Plate!, "Down", SamplerState.LinearClamp);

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
    /// <param name="foot">발 자리(월드 px).</param>
    public void Apply(uint key, Vector2 foot, float zoom, ref Texture2D tex, ref RectI src, ref RectF dest)
    {
        if (_lives.Find(l => l.Key == key) is not { Drawn: true, Plate: { } plate } life) return;
        float left = foot.X - RootX * zoom, top = foot.Y - RootY * zoom, pixel = zoom / life.Per;
        src = life.Bounds;
        dest = new RectF(left + src.X0 * pixel, top + src.Y0 * pixel, left + src.X1 * pixel, top + src.Y1 * pixel);
        tex = plate;
    }

    /// <summary>반가면 뒤 눈불의 자리(발에서 잰 월드 px)와 몸보다 앞에 있는 정도. 고개가 물리로 흔들려 자리표에 없다.</summary>
    public Vector2? Eye(uint key, float zoom, out float ahead)
    {
        var life = _lives.Find(l => l.Key == key);
        ahead = (life?.EyeAhead ?? 0f) * zoom;
        return life is { Drawn: true } ? life.Eye * zoom : null;
    }

    /// <summary>시위에 건 화살의 촉: 발에서 잰 자리(월드 px)와 화면에서 가리키는 쪽(누운 만큼 짧다), 몸보다 앞에 있는 정도.</summary>
    public readonly record struct ArrowTip(Vector2 At, Vector2 Way, float Ahead);

    /// <summary>이 장에서 시위에 건 화살촉들. 건 화살의 수를 돌려준다.</summary>
    public int Heads(int frame, Vector2 facing, IsellaBody.Sway kick, float zoom, Span<ArrowTip> at)
    {
        var turn = KnightBone.Yaw(FacingMath.ToColumn(facing, IsellaRig.Directions) * -MathF.PI / 4f);
        int count = 0;
        foreach (ref readonly var arrow in _rig.Frame(frame).Slice(IsellaRig.Arrow, IsellaRig.Arrows))
        {
            if (arrow.Z.LengthSquared() < .01f) continue;      // 없는 화살은 틀의 크기가 0 이다
            var tip = arrow.At(new(0f, 0f, IsellaRig.ArrowHead));
            tip = turn.Turn(tip + IsellaBody.Recoil(tip, kick));
            var (seen, way) = (IsellaWeave.Turn(tip) * (IsellaRig.Size * zoom), IsellaWeave.Turn(turn.Turn(arrow.Z)));
            at[count++] = new(new(seen.X, -seen.Y), new(way.X, -way.Y), tip.Y * .5f * IsellaRig.Size * zoom);
        }
        return count;
    }

    private void Clear()
    {
        foreach (var life in _lives) life.Plate?.Dispose();
        _lives.Clear();
    }

    public void Dispose()
    {
        Clear();
        foreach (var picture in _skins.Concat(_paint)) picture.Dispose();
        _color?.Dispose();
        _data?.Dispose();
        _ink?.Dispose();
        _points.Dispose();
        _corners.Dispose();
        _facets.Dispose();
        _folds.Dispose();
        _bones.Dispose();
        _fx.Dispose();
    }
}
