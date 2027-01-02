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
/// 모르덴의 실시간 3D 몸(2026-12-27). 스프라이트처럼 여덟 방향으로 서고 <see cref="MordenBody"/> 의 장마다 자세 하나만 보인다(<see cref="FleshPose"/>). 돌 때만 사이 각도를 몇 장 거친다(<see cref="BodyTurn"/>). 온몸의 살은 틱마다 출렁이고(<see cref="FleshJelly"/>) 젖어 번들거린다. 수염은 굵은 덩어리로 모여 따로 흔들린다(<see cref="FleshBeard"/>).
/// 화면의 화소와 1:1 인 판에 그려 유닛 그림으로 쓰므로 그림자·빛·테두리·가림은 다른 적과 같다. <see cref="Loading.ArtServices.Morden"/> 이 그가 나오는 층에서만 들고 있다.
/// </summary>
internal sealed class MordenFleshArt : IDisposable
{
    public const string Boss = "rotfeast";
    private const int Width = 184, Height = 172, RootX = 92, RootY = 138;   // 판의 크기와 몸의 원점(월드 px)
    private const float Sunk = 4f;                                          // 발 자리는 몸의 원점보다 이만큼 아래다
    private const int Fine = 2;                                             // 판의 화소 하나에 가로세로로 그리는 수
    private const float Rest = 4f;                                          // 시체의 살이 가라앉기를 기다리는 시간(초)
    private const float Around = 320f;                                      // 화면 밖 이만큼까지 그린다. 높이 뛰어도 발 자리는 바닥에 남는다

    /// <summary>파일에서 읽어 둔 것. 그래픽 장치 없이 작업 스레드에서 만든다.</summary>
    public sealed record Raw(FleshMesh Mesh, FleshSkin[] Skins, FatMap Fat, Vector3[] Path, Vector3[] Hairs, byte[] Shader);

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct Moving : IVertexType
    {
        public Vector3 At;
        public uint Normal;
        public static readonly VertexDeclaration Declaration = new(
            new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
            new VertexElement(12, VertexElementFormat.Color, VertexElementUsage.Color, 0));
        readonly VertexDeclaration IVertexType.VertexDeclaration => Declaration;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct Still : IVertexType
    {
        public Vector2 UV;
        public Vector4 Rest;
        public static readonly VertexDeclaration Declaration = new(
            new VertexElement(0, VertexElementFormat.Vector2, VertexElementUsage.TextureCoordinate, 0),
            new VertexElement(8, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 1));
        readonly VertexDeclaration IVertexType.VertexDeclaration => Declaration;
    }

    private sealed class Life(uint key, FleshPose pose, FleshJelly jelly, FleshBeard beard)
    {
        public readonly uint Key = key;
        public readonly FleshPose Pose = pose;
        public readonly FleshJelly Jelly = jelly;
        public readonly FleshBeard Beard = beard;
        public RenderTarget2D? Plate, Relief;
        public float Per;                          // 칸의 월드 px 하나에 드는 판의 화소. 판의 화소는 화면의 화소와 1:1 이다
        public RectI Bounds;                       // 몸이 덮은 자리(판의 화소)
        public bool Seen, Drawn, Still;            // Still: 더 움직이지 않을 시체를 다 그렸다
        public Vector3 Lean;                       // 맞아서 밀린 만큼(CryptCombatArt.Lean). 몸의 px
        public int Struck = -1;                    // 살을 흔든 마지막 움찔의 틱
    }

    private readonly Effect _fx;
    private readonly FleshMesh _mesh;
    private readonly FatMap _map;
    private readonly Vector3[] _path, _hairs;
    private readonly Texture2D[] _skins = new Texture2D[FleshMesh.Directions];
    private readonly Texture2D _beard, _cloth, _noise;
    private readonly DynamicVertexBuffer _moving;
    private readonly VertexBuffer _still;
    private readonly IndexBuffer _facets;
    private readonly Moving[] _build;
    private readonly RenderTargetBinding[] _targets = new RenderTargetBinding[2];
    private readonly MordenBile.Lump[] _bile = new MordenBile.Lump[MordenBile.Count];
    private readonly XnaVector4[] _lumps = new XnaVector4[MordenBile.Count];
    private readonly Microsoft.Xna.Framework.Vector2[] _looks = new Microsoft.Xna.Framework.Vector2[MordenBile.Count];
    private readonly int _upper, _lower;       // 윗입술과 아랫입술의 가운데 점
    private readonly List<Life> _lives = [];
    private RenderTarget2D? _color, _data, _ink;
    private World? _world;

    public static Raw Read(string assets)
    {
        string At(string rel) => Path.Combine(assets, rel);
        var skins = Task.Run(() => FleshSkin.Read(File.ReadAllBytes(At(FleshSkin.File))));
        var fat = FatMap.Read(File.ReadAllBytes(At(FatMap.File)));
        using var file = File.OpenRead(At(FleshMesh.File));
        var mesh = FleshMesh.Read(file);
        if (mesh.Poses != MordenBody.Frames) throw new InvalidDataException($"모르덴의 장 수가 다르다: {mesh.Poses}");
        return new Raw(mesh, skins.Result, fat, FleshJelly.Trace(mesh, fat), FleshBeard.Trace(mesh), File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "Flesh.mgfxo")));
    }

    /// <summary>읽어 둔 것을 그래픽 메모리에 올린다. 못 읽었으면 null 이고, 그때는 적 정의의 기본 그림으로 그린다.</summary>
    public static MordenFleshArt? TryCreate(GraphicsDevice device, Task<Raw> reading, IAppLog log)
    {
        try
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var raw = reading.GetAwaiter().GetResult();
            var waited = clock.ElapsedMilliseconds;
            var made = new MordenFleshArt(device, raw);
            log.Info($"FLESH mesh=on points={raw.Mesh.Points} faces={raw.Mesh.Facets.Length / 3} poses={raw.Mesh.Poses} wait_ms={waited} load_ms={clock.ElapsedMilliseconds}");
            return made;
        }
        catch (Exception e)
        {
            log.Info($"FLESH mesh=off reason=\"{e.GetBaseException().Message}\"");
            return null;
        }
    }

    private MordenFleshArt(GraphicsDevice device, Raw raw)
    {
        (_mesh, _map, _path, _hairs) = (raw.Mesh, raw.Fat, raw.Path, raw.Hairs);
        (_upper, _lower) = (_mesh.Closest(new(0f, 24.6f, 61.4f)), _mesh.Closest(new(0f, 23.8f, 60.3f)));
        _fx = new Effect(device, raw.Shader);
        for (int d = 0; d < _skins.Length; d++) _skins[d] = Picture(device, raw.Skins[d]);
        _beard = Picture(device, raw.Skins[FleshMesh.Directions]);
        _cloth = Picture(device, raw.Skins[FleshMesh.Directions + 1]);
        _noise = Drops(device);

        _build = new Moving[_mesh.Shown];
        _moving = new DynamicVertexBuffer(device, Moving.Declaration, _mesh.Shown, BufferUsage.WriteOnly);
        _still = new VertexBuffer(device, Still.Declaration, _mesh.Shown, BufferUsage.WriteOnly);
        var still = new Still[_mesh.Shown];
        for (int i = 0; i < still.Length; i++)
        {
            int p = _mesh.Source[i] * 3;
            var uv = new Vector2(_mesh.Pictures[i * 2] / 16000f, _mesh.Pictures[i * 2 + 1] / 60000f);
            if (_mesh.Parts[i] == FleshBeard.Part) uv = FleshBeard.Picture(uv);
            still[i] = new Still { UV = new(uv.X, uv.Y), Rest = new(_mesh.Rest[p], _mesh.Rest[p + 1], _mesh.Rest[p + 2], _mesh.Parts[i]) };
        }
        _still.SetData(still);
        _facets = new IndexBuffer(device, IndexElementSize.SixteenBits, _mesh.Facets.Length, BufferUsage.WriteOnly);
        _facets.SetData(_mesh.Facets);
    }

    internal static Texture2D Picture(GraphicsDevice device, FleshSkin skin)
    {
        var made = new Texture2D(device, skin.Width, skin.Height, true, SurfaceFormat.Dxt5);
        for (int level = 0; level < made.LevelCount; level++) made.SetData(level, null, skin.Levels[level], 0, skin.Levels[level].Length);
        return made;
    }

    /// <summary>살에 맺힌 물기의 무늬. 가로세로로 이어진다.</summary>
    private static Texture2D Drops(GraphicsDevice device)
    {
        const int n = 128;
        var made = new Texture2D(device, n, n, true, SurfaceFormat.Color);
        for (int level = 0, size = n; level < made.LevelCount; level++, size = Math.Max(1, size / 2))
        {
            var to = new Color[size * size];
            for (int i = 0; i < to.Length; i++)
            {
                float x = (i % size + .5f) / size, y = (i / size + .5f) / size;
                to[i] = new Color(Cloud(x, y, 5, 3), Cloud(x, y, 9, 71), 0f, 1f);
            }
            made.SetData(level, null, to, 0, to.Length);
        }
        return made;

        static float Cloud(float x, float y, int cells, uint seed)
        {
            float sum = 0f, most = 0f, by = 1f;
            for (int o = 0; o < 4; o++, cells *= 2, by *= .55f)
            {
                float u = x * cells, v = y * cells * .5f;
                int i = (int)u, j = (int)v;
                int down = Math.Max(1, cells / 2);
                float s = u - i, t = v - j;
                (s, t) = (s * s * (3f - 2f * s), t * t * (3f - 2f * t));
                float a = Hash(i, j), b = Hash(i + 1, j), c = Hash(i, j + 1), d = Hash(i + 1, j + 1);
                sum += by * (a + (b - a) * s + (c - a) * t + (a - b - c + d) * s * t);
                most += by;
                float Hash(int p, int q) => StableHash.ToUnit(StableHash.Of(seed + (uint)o, (uint)(p % cells), (uint)(q % down)));
            }
            float k = Math.Clamp((sum / most - .3f) / .4f, 0f, 1f);
            return k * k * (3f - 2f * k);
        }
    }

    /// <summary>살아 있는 모르덴이 방에 있는지.</summary>
    public static bool Present(World world)
    {
        foreach (var e in world.Enemies.Items)
            if (!e.Removed && e.Def.Id == Boss) return true;
        return false;
    }

    /// <summary>이번 프레임에 보일 모르덴을 판에 그린다. 월드 타깃을 걸기 전에 부른다.</summary>
    public void Prepare(GraphicsDevice device, SpriteBatch batch, WorldFrame f, FxSystem fx, float alpha, int scale)
    {
        if (!ReferenceEquals(_world, f.World))
        {
            _world = f.World;
            Clear();
        }
        foreach (var life in _lives) (life.Seen, life.Drawn) = (false, false);
        float now = (float)((f.StageTick + (double)alpha) * World.Dt % 600d);
        foreach (var e in f.World.Enemies.Items)
        {
            if (e.Removed || e.Dead || e.Def.Id != Boss) continue;
            var pose = CryptCombatArt.Sample(e, e.Action.Active ? BossWarningArt.Current(e, includeRecovery: true) : null, f.World.Tick - 1);
            if (pose.Sheet == CryptSheet.Morden) Show(e.Id.Key, pose.Index, e.Turn.Stance, e.Pos, e.Def.Scale, MordenBody.Height(e), e.FrozenTime > 0f, done: false, e);
        }
        for (var i = 0; i < fx.CorpseCount; i++)
        {
            ref readonly var c = ref fx.CorpseAt(i);
            float age = (f.StageTick - c.Tick + alpha) * World.Dt;
            if (c.Enemy.Id != Boss) continue;
            if (c.Vanish || c.Mark == DeathMark.Shatter)
            {
                // 사라지는 동안 마지막 모습을 그대로 쓴다(WorldRenderer.LastLook).
                uint gone = c.Id.Key;
                if (WorldRenderer.Fading(c, f.StageTick) && _lives.Find(l => l.Key == gone) is { Plate: not null } last) last.Seen = last.Drawn = true;
                continue;
            }
            bool done = age > MordenBody.Die.Count * MordenBody.Die.Step + Rest;
            Show(c.Id.Key, MordenBody.Die.At(age), new(FacingMath.ToColumn(c.Facing, FleshMesh.Directions)), c.Pos, c.Scale, 0f, still: done, done);
        }
        for (int i = _lives.Count - 1; i >= 0; i--)
            if (!_lives[i].Seen)
            {
                Drop(_lives[i]);
                _lives.RemoveAt(i);
            }

        void Show(uint key, int frame, BodyStance stance, Vector2 at, float zoom, float height, bool still, bool done, Enemy? self = null)
        {
            var life = _lives.Find(l => l.Key == key);
            if (life is null) _lives.Add(life = new Life(key, new FleshPose(_mesh), new FleshJelly(_mesh, _map, _path), new FleshBeard(_mesh, _hairs)));
            life.Seen = true;
            life.Jelly.Advance(f.StageTick, frame, stance.At, at / zoom, height / zoom, still);
            life.Beard.Advance(f.StageTick, frame, stance, at / zoom, height / zoom, still);
            if (self is not null && self.FlinchTick > life.Struck)
            {
                life.Struck = self.FlinchTick;
                if (f.World.Tick - self.FlinchTick <= 2)
                {
                    life.Jelly.Jolt(self.FlinchPush / zoom);
                    life.Beard.Jolt(self.FlinchPush / zoom);
                }
            }
            life.Lean = self is null ? default : CryptCombatArt.Lean(self, f.World.Tick - 1) * new Vector3(1f / zoom, 1f / zoom, 1f);
            if (!f.View.Inflate(Around).Contains(at)) return;
            life.Drawn = true;
            if (done && life.Still && life.Per == zoom * scale) return;
            life.Pose.Solve(frame, stance);
            life.Pose.Shake(life.Jelly, alpha, life.Beard);
            life.Per = zoom * scale;
            Fill(life);
            if (self is null || !MordenBile.Fill(f.World, self, alpha, _bile)) Array.Clear(_bile);
            Draw(device, batch, life, stance.At, now);
            life.Still = done;
        }
    }

    private void Fill(Life life)
    {
        var (pose, mesh, build) = (life.Pose, _mesh, _build);
        const int step = 8192;
        Parallel.For(0, (build.Length + step - 1) / step, n =>
        {
            ReadOnlySpan<Vector3> place = pose.Place, normal = pose.Normal;
            var glow = pose.Glow;
            for (int i = n * step; i < Math.Min((n + 1) * step, build.Length); i++)
            {
                int p = mesh.Source[i];
                var v = normal[p] * 127.5f + new Vector3(127.5f);
                build[i] = new Moving { At = place[p], Normal = (uint)v.X | (uint)v.Y << 8 | (uint)v.Z << 16 | (uint)Math.Clamp(glow[p] * (255f / FleshMesh.Bright), 0f, 255f) << 24 };
            }
        });
        var (least, most) = (new Vector3(1e9f), new Vector3(-1e9f));
        foreach (var p in pose.Place) (least, most) = (Vector3.Min(least, p), Vector3.Max(most, p));
        var (low, high) = CryptCombatArt.Reach(life.Lean, new(least.X, least.Y), new(most.X, most.Y));
        var (w, h) = Size(life.Per);
        life.Bounds = new RectI(Math.Max(0, (int)((RootX + low.X) * life.Per) - 2), Math.Max(0, (int)((RootY - high.Y) * life.Per) - 2),
            Math.Min(w, (int)((RootX + high.X) * life.Per) + 3), Math.Min(h, (int)((RootY - low.Y) * life.Per) + 3));
    }

    private static (int W, int H) Size(float per) => ((int)MathF.Ceiling(Width * per), (int)MathF.Ceiling(Height * per));

    private void Draw(GraphicsDevice device, SpriteBatch batch, Life life, float turn, float clock)
    {
        var (pw, ph) = Size(life.Per);
        if (life.Plate?.Width != pw || life.Plate.Height != ph)
        {
            Drop(life);
            life.Plate = new RenderTarget2D(device, pw, ph, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
            life.Relief = new RenderTarget2D(device, pw, ph, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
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

        _moving.SetData(_build, 0, _build.Length, SetDataOptions.Discard);
        // 둘을 함께 걸고 지우면 첫째만 지워져 앞 장의 몸이 먹선에 섞인다.
        device.SetRenderTarget(_data);
        device.Clear(Color.Transparent);
        (_targets[0], _targets[1]) = (new RenderTargetBinding(_color), new RenderTargetBinding(_data));
        device.SetRenderTargets(_targets);
        device.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, Color.Transparent, 1f, 0);
        device.BlendState = BlendState.Opaque;
        device.DepthStencilState = DepthStencilState.Default;
        device.RasterizerState = RasterizerState.CullNone;
        device.SetVertexBuffers(new VertexBufferBinding(_moving), new VertexBufferBinding(_still));
        device.Indices = _facets;
        _fx.Parameters["Frame"].SetValue(new XnaVector4(RootX, RootY, pw / life.Per, ph / life.Per));
        _fx.Parameters["Lean"].SetValue(new XnaVector3(life.Lean.X, life.Lean.Y, life.Lean.Z));
        _fx.Parameters["Time"].SetValue(clock);
        _fx.Parameters["Noise"].SetValue(_noise);
        for (int i = 0; i < _bile.Length; i++)
        {
            var lump = _bile[i];
            (_lumps[i], _looks[i]) = (new XnaVector4(lump.At.X, lump.At.Y, lump.At.Z, lump.Height), new(lump.Radius, lump.Glow));
        }
        _fx.Parameters["Lumps"].SetValue(_lumps);
        _fx.Parameters["Looks"].SetValue(_looks);
        var corners = _mesh.Corners;
        int flesh = corners[0] + corners[1];
        // 바닥에 눌린 발에서 발바닥이 비치지 않게 몸은 뒷면을 버린다. 뿔은 면이 도는 쪽이 몸과 달라 버리지 않는다
        device.RasterizerState = RasterizerState.CullClockwise;
        // 여덟 방향의 살결은 같은 자리표를 쓴다. 도는 동안에는 이웃한 두 방향을 섞는다
        int whole = (int)turn;
        Texture2D skin = _skins[whole % FleshMesh.Directions], next = _skins[(whole + 1) % FleshMesh.Directions];
        _fx.Parameters["Mix"].SetValue(turn - whole);
        Part("Body", skin, next, 0, corners[0]);
        device.RasterizerState = RasterizerState.CullNone;
        Part("Body", skin, next, corners[0], corners[1]);
        Part("Trim", _beard, _beard, flesh, corners[2]);
        Part("Trim", _cloth, _cloth, flesh + corners[2], corners[3]);
        device.SetVertexBuffer(null);

        _fx.Parameters["Texel"].SetValue(new XnaVector4(1f / w, 1f / h, life.Per / pw, life.Per / ph));
        _fx.Parameters["Data"].SetValue(_data);
        _fx.Parameters["Spread"].SetValue(Fine / 4f);
        Pass(_data!, life.Relief!, "Relief", SamplerState.PointClamp);
        Pass(_color!, _ink!, "Ink", SamplerState.PointClamp);
        Pass(_ink!, life.Plate!, "Down", SamplerState.LinearClamp);

        void Part(string technique, Texture2D skin, Texture2D next, int from, int count)
        {
            _fx.CurrentTechnique = _fx.Techniques[technique];
            _fx.Parameters["Skin"].SetValue(skin);
            _fx.Parameters["Next"].SetValue(next);
            _fx.CurrentTechnique.Passes[0].Apply();
            device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, from, count / 3);
        }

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
    /// <param name="foot">발 자리(월드 px). <paramref name="relief"/> 는 면이 보는 쪽과 젖은 정도(<see cref="ShaderLight.AddGround"/> 의 normal).</param>
    public void Apply(uint key, Vector2 foot, float zoom, ref Texture2D tex, ref RectI src, ref RectF dest, ref Texture2D? relief)
    {
        if (_lives.Find(l => l.Key == key) is not { Drawn: true, Plate: { } plate } life) return;
        float left = foot.X - RootX * zoom, top = foot.Y - (RootY + Sunk) * zoom, pixel = zoom / life.Per;
        src = life.Bounds;
        dest = new RectF(left + src.X0 * pixel, top + src.Y0 * pixel, left + src.X1 * pixel, top + src.Y1 * pixel);
        (tex, relief) = (plate, life.Relief);
    }

    /// <summary>지금 그려진 몸의 벌린 입 가운데와 아랫입술. <see cref="Apply"/> 의 발 자리에서 잰 월드 px 다. 그리지 않았으면 거짓이다.</summary>
    public bool Mouth(uint key, float zoom, out Vector2 middle, out Vector2 lip)
    {
        (middle, lip) = (default, default);
        if (_lives.Find(l => l.Key == key) is not { Drawn: true } life) return false;
        var place = life.Pose.Place;
        lip = On(place[_lower]);
        middle = (lip + On(place[_upper])) * .5f;
        return true;

        // 맞아서 밀린 몫은 Flesh.fx 의 Leant 와 같다.
        Vector2 On(Vector3 at)
        {
            float high = MathF.Max(at.Y, 0f), up = high / 100f;
            var lean = new Vector2(life.Lean.X, life.Lean.Y) * (up * (.45f + .55f * MathF.Min(up, 1.2f)));
            return new Vector2(at.X + lean.X, high * life.Lean.Z - at.Y - lean.Y - Sunk) * zoom;
        }
    }

    private static void Drop(Life life)
    {
        life.Plate?.Dispose();
        life.Relief?.Dispose();
        (life.Plate, life.Relief) = (null, null);
    }

    private void Clear()
    {
        foreach (var life in _lives) Drop(life);
        _lives.Clear();
    }

    public void Dispose()
    {
        Clear();
        foreach (var skin in _skins) skin.Dispose();
        _beard.Dispose();
        _cloth.Dispose();
        _noise.Dispose();
        _color?.Dispose();
        _data?.Dispose();
        _ink?.Dispose();
        _moving.Dispose();
        _still.Dispose();
        _facets.Dispose();
        _fx.Dispose();
    }
}
