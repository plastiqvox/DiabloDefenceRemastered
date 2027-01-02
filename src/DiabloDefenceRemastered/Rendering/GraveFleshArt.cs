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
/// 무덤지기의 실시간 3D 몸(2026-12-31). 그리는 법은 이셀라(<see cref="IsellaFleshArt"/>)와 같다. 몸은 여덟 방향으로 끊고 <see cref="GraveBody"/> 의 장마다 자세 하나만 보이고,
/// 앞치마·치마·머리카락·사슬·등불·쇠고리는 <see cref="GraveRags"/> 가 틱마다 풀어 이어서 움직인다.
/// 가슴 등불이 다음 타격을 알리므로 빛의 세기는 장에 묶지 않고 시뮬레이션 시계를 그대로 따른다.
/// </summary>
internal sealed class GraveFleshArt : IDisposable
{
    internal const int Width = 240, Height = 224, RootX = 120, RootY = 172;  // 판의 크기와 발 자리(월드 px)
    private const int Fine = 2;                                              // 판의 화소 하나에 가로세로로 그리는 수
    private const float Around = 160f;                                       // 화면 밖 이만큼까지 그린다
    private const int Catch = 6;                                             // 한 프레임에 풀 틱의 끝. 멈췄다 돌아오면 그만큼만 따라잡는다

    /// <summary>파일에서 읽어 둔 것. 그래픽 장치 없이 작업 스레드에서 만든다. 그림은 앞치마, 치마, 머리카락, 쇠붙이 순서다. 덧칠은 방향마다 천과 머리카락을 한 장에 펼친 것이고, Calm 은 그 덧칠을 받은 자세의 밝기다.</summary>
    public sealed record Raw(IsellaRig Rig, IsellaWeave Weave, GraveRags Settled, FleshSkin[] Skins, FleshSkin[] Paint, float[][] Calm, byte[] Bones, byte[] Shader);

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

    private sealed class Life(uint key, GraveRags rags)
    {
        public readonly uint Key = key;
        public readonly GraveRags Rags = rags;
        public int Tick = int.MinValue;            // 여기까지 풀었다
        public RenderTarget2D? Plate;
        public float Per;                          // 칸의 월드 px 하나에 드는 판의 화소
        public RectI Bounds;                       // 몸이 덮은 자리(판의 화소)
        public Vector3 Lean;                       // 맞아서 밀린 만큼(CryptCombatArt.Lean). 몸의 px
        public GraveBody.Fire Fire = new(1f, 0f, 0f, 0f);
        public bool Broken;                        // 등불이 깨졌다. 시체가 된 뒤에도 남는다
        public Spot Lamp, Blade, Hand, Skull;      // 등불의 불꽃, 날 가운데, 맨손, 날에 담긴 해골
        public bool Seen, Drawn, Loaded;           // Loaded = 날에 해골이 얹혀 있다
    }

    private readonly Effect _bones, _fx;
    private readonly IsellaRig _rig;
    private readonly IsellaWeave _weave;
    private readonly GraveRags _settled;
    private readonly Texture2D[] _skins, _paint;
    private readonly float[][] _calm;
    private readonly VertexBuffer _points;
    private readonly DynamicVertexBuffer _corners;
    private readonly IndexBuffer _facets, _folds;
    private readonly IsellaWeave.Corner[] _build;
    private readonly KnightBone[] _pose;
    private readonly Vector3[] _threads;
    private readonly XnaVector4[] _palette;
    private readonly Vector3 _seat;            // 날에 얹은 해골의 가운데(쉬는 자리)
    private readonly RenderTargetBinding[] _targets = new RenderTargetBinding[2];
    private readonly List<Life> _lives = [];
    private RenderTarget2D? _color, _data, _ink;
    private World? _world;

    public static Raw Read(string assets)
    {
        string At(string rel) => Path.Combine(assets, rel);
        static byte[] Shader(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", name));
        var skins = Task.Run(() => FleshSkin.Read(File.ReadAllBytes(At(GraveBody.SkinFile))));
        var paint = Task.Run(() => FleshSkin.Read(File.ReadAllBytes(At(GraveBody.PaintFile))));
        using var file = File.OpenRead(At(GraveBody.File));
        var rig = IsellaRig.Read(file);
        if (rig.Poses != GraveBody.Frames) throw new InvalidDataException($"무덤지기의 장 수가 다르다: {rig.Poses}");
        if (skins.Result.Length != IsellaRig.Skins) throw new InvalidDataException($"무덤지기의 그림 {skins.Result.Length}장");
        if (paint.Result.Length != IsellaRig.Directions) throw new InvalidDataException($"무덤지기의 덧칠 {paint.Result.Length}장");
        var (weave, settled) = (new IsellaWeave(rig, 1f), GraveRags.Settled(rig));
        return new Raw(rig, weave, settled, skins.Result, paint.Result, Calm(rig, weave, settled), Shader("GraveBones.mgfxo"), Shader("Flesh.mgfxo"));
    }

    // 방향마다, 가만히 서서 늘어진 천과 머리카락의 밝기. GPT 덧칠을 받은 자세다.
    private static float[][] Calm(IsellaRig rig, IsellaWeave weave, GraveRags settled)
    {
        var (pose, threads, build) = (new KnightBone[rig.Bones], new Vector3[rig.Threads.Length], new IsellaWeave.Corner[weave.Points]);
        weave.Dress(build);
        return [.. Enumerable.Range(0, IsellaRig.Directions).Select(d =>
        {
            var rags = new GraveRags(rig);
            rags.Take(settled, d);
            for (int i = 0; i < 60; i++) rags.Step(GraveBody.Idle.Start, d, default);
            rags.Pose(1f, false, pose);
            rags.Hang(1f, pose, threads);
            weave.Fill(threads, default, build);
            return build.Select(c => c.Glow).ToArray();
        })];
    }

    /// <summary>읽어 둔 것을 그래픽 메모리에 올린다. 못 읽었으면 null 이고, 그때는 적 정의의 기본 그림으로 그린다.</summary>
    public static GraveFleshArt? TryCreate(GraphicsDevice device, Task<Raw> reading, IAppLog log)
    {
        try
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var raw = reading.GetAwaiter().GetResult();
            var waited = clock.ElapsedMilliseconds;
            var made = new GraveFleshArt(device, raw);
            log.Info($"GRAVE mesh=on points={raw.Rig.Points}+{raw.Weave.Points} faces={(raw.Rig.Facets.Length + raw.Weave.Facets.Length) / 3} poses={raw.Rig.Poses} threads={raw.Rig.Threads.Length} wait_ms={waited} load_ms={clock.ElapsedMilliseconds}");
            return made;
        }
        catch (Exception e)
        {
            log.Info($"GRAVE mesh=off reason=\"{e.GetBaseException().Message}\"");
            return null;
        }
    }

    private GraveFleshArt(GraphicsDevice device, Raw raw)
    {
        (_rig, _weave, _settled) = (raw.Rig, raw.Weave, raw.Settled);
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
        _seat = (_rig.Boxes[GraveBody.Bone].Low + _rig.Boxes[GraveBody.Bone].High) * .5f;
        var blade = _rig.Rest[GraveBody.Blade];
        _bones.Parameters["Edge"].SetValue(new XnaVector4(blade.Z.X, blade.Z.Y, blade.Z.Z, Vector3.Dot(blade.At(GraveBody.Tip), blade.Z)));
    }

    /// <summary>살아 있는 무덤지기가 방에 있는지.</summary>
    public static bool Present(World world)
    {
        foreach (var e in world.Enemies.Items)
            if (!e.Removed && Gravedigger.Is(e)) return true;
        return false;
    }

    /// <summary>이번 프레임에 보일 무덤지기들을 저마다의 판에 그린다. 월드 타깃을 걸기 전에 부른다.</summary>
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
            if (e.Removed || e.Dead || !Gravedigger.Is(e)) continue;
            var pose = CryptCombatArt.Sample(e, null, f.World.Tick - 1);
            if (pose.Sheet != CryptSheet.Grave) continue;
            ref var slot = ref Gravedigger.Slot(e);
            var life = Of(e.Id.Key, pose.Direction);
            (life.Fire, life.Broken) = (GraveBody.Burning(e, _rig.Moments[pose.Index]), slot.Limp);
            Show(life, pose.Index, pose.Direction, e.Pos, Vector2.Lerp(e.PrevPos, e.Pos, alpha), e.Def.Scale, CryptCombatArt.Lean(e, f.World.Tick - 1), slot.JabsLeft, slot.Form == 2, still: e.FrozenTime > 0f);
        }
        for (var i = 0; i < fx.CorpseCount; i++)
        {
            ref readonly var c = ref fx.CorpseAt(i);
            if (c.Enemy.Id != Gravedigger.Id) continue;
            if (c.Vanish || c.Mark == DeathMark.Shatter)
            {
                // 사라지는 동안 마지막 모습을 그대로 쓴다(WorldRenderer.LastLook).
                uint gone = c.Id.Key;
                if (WorldRenderer.Fading(c, f.StageTick) && _lives.Find(l => l.Key == gone) is { Plate: not null } last) last.Seen = last.Drawn = true;
                continue;
            }
            float age = (f.StageTick - c.Tick + alpha) * World.Dt;
            int frame = GraveBody.Die.At(age);
            var life = Of(c.Id.Key, c.Facing);
            // 숨이 끊기면 등불이 한 번 크게 일었다가 사그라든다. 이미 깨졌으면 날의 불이 꺼진다.
            life.Fire = life.Broken ? new(0f, .5f * MathF.Max(0f, 1f - age / 1.6f), 0f, 0f) : new(_rig.Moments[frame].Glow, 0f, 0f, 0f);
            Show(life, frame, c.Facing, c.Pos, c.Pos, c.Scale);
        }
        for (int i = _lives.Count - 1; i >= 0; i--)
            if (!_lives[i].Seen)
            {
                _lives[i].Plate?.Dispose();
                _lives.RemoveAt(i);
            }

        Life Of(uint key, Vector2 facing)
        {
            var life = _lives.Find(l => l.Key == key);
            if (life is null)
            {
                _lives.Add(life = new Life(key, new GraveRags(_rig)) { Tick = f.StageTick - 1 });
                life.Rags.Take(_settled, FacingMath.ToColumn(facing, IsellaRig.Directions));
            }
            life.Seen = true;
            return life;
        }

        void Show(Life life, int frame, Vector2 facing, Vector2 at, Vector2 drawn, float zoom, Vector3 lean = default, int loose = 0, bool drops = false, bool still = false)
        {
            int column = FacingMath.ToColumn(facing, IsellaRig.Directions), now = f.StageTick;
            // 언 몸은 자락과 등불까지 굳는다.
            if (still && life.Rags.Frame >= 0) life.Tick = now;
            for (life.Tick = Math.Clamp(life.Tick, now - Catch, now); life.Tick < now; life.Tick++) life.Rags.Step(frame, column, at / zoom, loose, drops);
            if (life.Rags.Frame < 0) life.Rags.Step(frame, column, at / zoom, loose, drops);
            if (!f.View.Inflate(Around).Contains(drawn)) return;
            life.Drawn = true;
            life.Lean = lean * new Vector3(1f / zoom, 1f / zoom, 1f);
            life.Per = zoom * scale;
            Draw(device, batch, life, still ? 1f : alpha, (f.StageTick + alpha) * World.Dt);
        }
    }

    private void Draw(GraphicsDevice device, SpriteBatch batch, Life life, float mix, float time)
    {
        var rags = life.Rags;
        rags.Pose(mix, life.Broken, _pose);
        rags.Hang(mix, _pose, _threads);
        _weave.Fill(_threads, default, _build);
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
            var (from, to) = _rig.Boxes[b];
            bool shown = from.X <= to.X && skin.X.LengthSquared() >= .01f;
            // 날에 얹은 해골은 날아갈 때와 같은 그림(GraveArt.DrawSkull)으로 그린다. 모형은 자리만 알려 준다.
            if (b == GraveBody.Bone)
            {
                life.Loaded = shown;
                shown = false;
                _palette[b * 4] = _palette[b * 4 + 1] = _palette[b * 4 + 2] = default;
            }
            _palette[b * 4 + 3] = new(shown ? IsellaRags.Twist(skin) * (-4f / MathF.PI) : 0f, _rig.Parts[b], life.Fire.Blade, 0f);
            if (!shown) continue;
            for (int k = 0; k < 8; k++)
                Cover(IsellaWeave.Turn(turn.Turn(skin.At(new((k & 1) == 0 ? from.X : to.X, (k & 2) == 0 ? from.Y : to.Y, (k & 4) == 0 ? from.Z : to.Z)))));
        }
        (life.Lamp, life.Blade, life.Hand) = (Place(_pose[GraveBody.Lantern], GraveBody.Wick, rags.Column), Place(_pose[GraveBody.Blade], GraveBody.Tip * .6f, rags.Column), Place(_pose[GraveBody.HandL], GraveBody.Palm, rags.Column));
        life.Skull = Place(_rig.Skin(GraveBody.Bone, _pose[GraveBody.Blade]), _seat, rags.Column);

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
        _bones.Parameters["Body"].SetValue(new XnaVector4(turn.X.X, turn.X.Y, rags.Column, 1f));
        _bones.Parameters["Fire"].SetValue(new XnaVector4(life.Fire.Lamp * Flicker(time, life.Key), time % 64f, life.Fire.Alarm, 0f));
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

    // 촛불처럼 잘게 흔들린다. 신호로 꺼지고 켜지는 것과 헷갈리지 않게 폭을 작게 둔다.
    private static float Flicker(float time, uint key)
    {
        float t = time + key % 97;
        return 1f + .045f * MathF.Sin(t * 11.3f) + .03f * MathF.Sin(t * 23.7f + 1f);
    }

    /// <summary>몸이 든 판과 그 판이 놓일 자리. 화면 밖이라 그리지 않았으면 아무것도 바꾸지 않는다.</summary>
    /// <param name="foot">발 자리(월드 px).</param>
    public bool Apply(uint key, Vector2 foot, float zoom, ref Texture2D tex, ref RectI src, ref RectF dest)
    {
        if (_lives.Find(l => l.Key == key) is not { Drawn: true, Plate: { } plate } life) return false;
        float left = foot.X - RootX * zoom, top = foot.Y - RootY * zoom, pixel = zoom / life.Per;
        src = life.Bounds;
        dest = new RectF(left + src.X0 * pixel, top + src.Y0 * pixel, left + src.X1 * pixel, top + src.Y1 * pixel);
        tex = plate;
        return true;
    }

    /// <summary>몸의 한 점: 발에서 잰 화면 자리(월드 px, 아래가 +)와 바닥에서 뜬 높이.</summary>
    public readonly record struct Spot(Vector2 At, float Lift)
    {
        public static Spot operator *(Spot s, float zoom) => new(s.At * zoom, s.Lift * zoom);
    }

    /// <summary>몸에서 나는 불 하나: 자리, 세기(평소 1), 밝은 빨강의 몫.</summary>
    public readonly record struct Ember(Vector2 At, float Power, float Alarm);

    public IsellaRig Rig => _rig;

    /// <summary>뼈에 붙은 점을 화면에 놓는다.</summary>
    public static Spot Place(in KnightBone bone, Vector3 local, int column, float zoom = 1f)
    {
        var p = KnightBone.Yaw(column * -MathF.PI / 4f).Turn(bone.At(local));
        return new(new Vector2(-p.X, p.Y * .5f - p.Z * .8660254f) * zoom, p.Z * .8660254f * zoom);
    }

    private Spot? Find(uint key, float zoom, Func<Life, Spot> which) => _lives.Find(l => l.Key == key) is { Drawn: true } life ? which(life) * zoom : null;
    public Spot? Lamp(uint key, float zoom) => Find(key, zoom, l => l.Lamp);
    public Spot? Shovel(uint key, float zoom) => Find(key, zoom, l => l.Blade);
    public Spot? Hand(uint key, float zoom) => Find(key, zoom, l => l.Hand);
    /// <summary>날에 얹은 해골의 가운데. 얹은 것이 없으면 null.</summary>
    public Spot? Skull(uint key, float zoom) => _lives.Find(l => l.Key == key) is { Drawn: true, Loaded: true } life ? life.Skull * zoom : null;
    /// <summary>지금 보이는 불(등불, 삽날, 해골).</summary>
    public GraveBody.Fire? Burning(uint key) => _lives.Find(l => l.Key == key) is { Drawn: true } life ? life.Fire : null;

    /// <summary>방을 비추는 불. 등불이 성하면 등불이고, 깨진 뒤에는 삽날이다.</summary>
    public Ember? Light(uint key, float zoom)
    {
        if (_lives.Find(l => l.Key == key) is not { Drawn: true } life) return null;
        return life.Broken ? new(life.Blade.At * zoom, life.Fire.Blade * 1.6f, life.Fire.Alarm) : new(life.Lamp.At * zoom, life.Fire.Lamp, life.Fire.Alarm);
    }

    /// <summary>
    /// 높이 든 삽날에 되비치는 등불. 등불의 빛은 등 둘레까지만 닿아 멀리 뻗은 팔과 날이 까만 덩어리로 보였다. 바닥에 닿지 않을 만큼 떴을 때만 켠다.
    /// </summary>
    public (Spot At, float Power)? Glint(uint key, float zoom)
    {
        if (_lives.Find(l => l.Key == key) is not { Drawn: true, Broken: false } life) return null;
        Spot lamp = life.Lamp * zoom, blade = life.Blade * zoom;
        float much = Ease((Vector2.Distance(lamp.At, blade.At) - 40f) / 25f) * Ease((blade.Lift - GlintRadius + 2f) / 16f) * life.Fire.Lamp;
        return much > .02f ? (new Spot(Vector2.Lerp(lamp.At, blade.At, .8f), float.Lerp(lamp.Lift, blade.Lift, .8f)), much) : null;
        static float Ease(float t) => (t = Math.Clamp(t, 0f, 1f)) * t * (3f - 2f * t);
    }
    public const float GlintRadius = 58f;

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
