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
/// 이셀라의 실시간 3D 몸(2026-12-28). 모르덴(<see cref="MordenFleshArt"/>)처럼 여덟 방향으로 끊고 <see cref="IsellaBody"/> 의 장마다 자세 하나만 보인다(<see cref="IsellaPose"/>).
/// 장이나 방향이 바뀔 때만 화면의 화소와 1:1 인 판에 다시 그려 유닛 그림으로 쓴다. 그림자·빛·테두리·가림은 다른 적과 같다. <see cref="Loading.ArtServices.Isella"/> 가 그녀가 나오는 층에서만 들고 있다.
/// </summary>
internal sealed class IsellaFleshArt : IDisposable
{
    public const string Boss = "blackash";
    private const int Width = 140, Height = 168, RootX = 70, RootY = 130;   // 판의 크기와 발 자리(월드 px)
    private const int Fine = 2;                                             // 판의 화소 하나에 가로세로로 그리는 수
    private const float Around = 320f;                                      // 화면 밖 이만큼까지 그린다. 높이 뛰어도 발 자리는 바닥에 남는다

    /// <summary>파일에서 읽어 둔 것. 그래픽 장치 없이 작업 스레드에서 만든다. 그림은 방향별 살결, 방향별 오린 그림, 함께 쓰는 그림 순서다.</summary>
    public sealed record Raw(IsellaMesh Mesh, FleshSkin[] Skins, byte[] Shader);

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct Corner : IVertexType
    {
        public Vector3 At;
        public Vector2 UV;
        public float Glow, Part;
        public static readonly VertexDeclaration Declaration = new(
            new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
            new VertexElement(12, VertexElementFormat.Vector2, VertexElementUsage.TextureCoordinate, 0),
            new VertexElement(20, VertexElementFormat.Vector2, VertexElementUsage.TextureCoordinate, 1));
        readonly VertexDeclaration IVertexType.VertexDeclaration => Declaration;
    }

    private sealed class Life(uint key, IsellaPose pose)
    {
        public readonly uint Key = key;
        public readonly IsellaPose Pose = pose;
        public RenderTarget2D? Plate;
        public float Per;                          // 칸의 월드 px 하나에 드는 판의 화소
        public RectI Bounds;                       // 몸이 덮은 자리(판의 화소)
        public Vector3 Lean;                       // 맞아서 밀린 만큼(CryptCombatArt.Lean). 몸의 px
        public bool Seen, Drawn;
    }

    private readonly Effect _fx;
    private readonly IsellaMesh _mesh;
    private readonly Texture2D[] _skins;
    private readonly DynamicVertexBuffer _corners;
    private readonly IndexBuffer _facets;
    private readonly Corner[] _build;
    private readonly RenderTargetBinding[] _targets = new RenderTargetBinding[2];
    private readonly List<Life> _lives = [];
    private RenderTarget2D? _color, _data, _ink;
    private World? _world;

    public static Raw Read(string assets)
    {
        string At(string rel) => Path.Combine(assets, rel);
        var skins = Task.Run(() => FleshSkin.Read(File.ReadAllBytes(At(IsellaMesh.SkinFile))));
        using var file = File.OpenRead(At(IsellaMesh.File));
        var mesh = IsellaMesh.Read(file);
        if (mesh.Poses != IsellaBody.Frames) throw new InvalidDataException($"이셀라의 장 수가 다르다: {mesh.Poses}");
        if (skins.Result.Length != IsellaMesh.Directions * 2 + 1) throw new InvalidDataException($"이셀라의 그림 {skins.Result.Length}장");
        return new Raw(mesh, skins.Result, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "Flesh.mgfxo")));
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
            log.Info($"ISELLA mesh=on points={raw.Mesh.Points}+{raw.Mesh.CutPoints} faces={(raw.Mesh.Facets.Length + raw.Mesh.CutFacets.Length) / 3} poses={raw.Mesh.Poses} wait_ms={waited} load_ms={clock.ElapsedMilliseconds}");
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
        _mesh = raw.Mesh;
        _fx = new Effect(device, raw.Shader);
        _skins = [.. raw.Skins.Select(s => MordenFleshArt.Picture(device, s))];
        _build = new Corner[_mesh.Shown + _mesh.CutPoints];
        for (int i = 0; i < _build.Length; i++)
        {
            // 오린 그림은 겹마다, 몸은 통째로 한 부품이다. 부품이 바뀌는 자리의 먹선이 조금 또렷하다.
            int layer = i < _mesh.Shown ? -1 : Array.FindIndex(_mesh.Cuts, c => i - _mesh.Shown >= c.At && i - _mesh.Shown < c.At + c.Points) / IsellaMesh.Directions;
            _build[i] = new Corner { UV = new(_mesh.Pictures[i * 2] / 65535f, _mesh.Pictures[i * 2 + 1] / 65535f), Part = layer + 2 };
        }
        _corners = new DynamicVertexBuffer(device, Corner.Declaration, _build.Length, BufferUsage.WriteOnly);
        _facets = new IndexBuffer(device, IndexElementSize.SixteenBits, _mesh.Facets.Length + _mesh.CutFacets.Length, BufferUsage.WriteOnly);
        _facets.SetData([.. _mesh.Facets, .. _mesh.CutFacets]);
    }

    /// <summary>살아 있는 이셀라가 방에 있는지.</summary>
    public static bool Present(World world)
    {
        foreach (var e in world.Enemies.Items)
            if (!e.Removed && e.Def.Id == Boss) return true;
        return false;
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
            if (pose.Sheet == CryptSheet.Isella) Show(e.Id.Key, pose.Index, pose.Direction, e.Pos, e.Def.Scale, IsellaBody.Kick(e, pattern, f.World.Tick - 1), CryptCombatArt.Lean(e, f.World.Tick - 1));
        }
        for (var i = 0; i < fx.CorpseCount; i++)
        {
            ref readonly var c = ref fx.CorpseAt(i);
            if (c.Enemy.Id != Boss || c.Vanish || c.Mark == DeathMark.Shatter) continue;
            Show(c.Id.Key, IsellaBody.Die.At((f.StageTick - c.Tick + alpha) * World.Dt), c.Facing, c.Pos, c.Scale);
        }
        for (int i = _lives.Count - 1; i >= 0; i--)
            if (!_lives[i].Seen)
            {
                _lives[i].Plate?.Dispose();
                _lives.RemoveAt(i);
            }

        void Show(uint key, int frame, Vector2 facing, Vector2 at, float zoom, IsellaBody.Sway kick = default, Vector3 lean = default)
        {
            var life = _lives.Find(l => l.Key == key);
            if (life is null) _lives.Add(life = new Life(key, new IsellaPose(_mesh)));
            life.Seen = true;
            if (!f.View.Inflate(Around).Contains(at)) return;
            life.Drawn = true;
            int column = FacingMath.ToColumn(facing, IsellaMesh.Directions);
            lean *= new Vector3(1f / zoom, 1f / zoom, 1f);
            bool moved = life.Pose.Solve(frame, column, kick) | life.Lean != lean;
            life.Lean = lean;
            if (!moved && life.Plate is not null && life.Per == zoom * scale) return;
            life.Per = zoom * scale;
            Draw(device, batch, life, column);
        }
    }

    private void Draw(GraphicsDevice device, SpriteBatch batch, Life life, int column)
    {
        var place = life.Pose.Place;
        var glow = life.Pose.Glow;
        for (int i = 0; i < _build.Length; i++) (_build[i].At, _build[i].Glow) = (place[i], glow[i]);
        _corners.SetData(_build, 0, _build.Length, SetDataOptions.Discard);

        int pw = (int)MathF.Ceiling(Width * life.Per), ph = (int)MathF.Ceiling(Height * life.Per);
        var (low, high) = life.Pose.Bounds();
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
        device.SetVertexBuffer(_corners);
        device.Indices = _facets;
        _fx.Parameters["Frame"].SetValue(new XnaVector4(RootX, RootY, pw / life.Per, ph / life.Per));
        _fx.Parameters["Lean"].SetValue(new XnaVector3(life.Lean.X, life.Lean.Y, life.Lean.Z));
        _fx.CurrentTechnique = _fx.Techniques["Paint"];
        var shared = _skins[IsellaMesh.Directions * 2];
        Part(_skins[column], 0, _mesh.Corners[0]);
        Part(shared, _mesh.Corners[0], _mesh.Corners[1] + _mesh.Corners[2]);
        for (int layer = 0; layer < IsellaMesh.Layers; layer++)
            if (life.Pose.Picture(layer) is >= 0 and var side && _mesh.Cuts[layer * IsellaMesh.Directions + side] is { Corners: > 0 } cut)
                Part(layer < IsellaMesh.SharedFrom ? _skins[IsellaMesh.Directions + side] : shared, _mesh.Facets.Length + cut.From, cut.Corners);
        device.SetVertexBuffer(null);

        _fx.Parameters["Texel"].SetValue(new XnaVector4(1f / w, 1f / h, life.Per / pw, life.Per / ph));
        _fx.Parameters["Data"].SetValue(_data);
        Pass(_color!, _ink!, "PaintInk", SamplerState.PointClamp);
        Pass(_ink!, life.Plate!, "Down", SamplerState.LinearClamp);

        void Part(Texture2D skin, int from, int count)
        {
            if (count == 0) return;
            _fx.Parameters["Skin"].SetValue(skin);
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
    /// <param name="foot">발 자리(월드 px).</param>
    public void Apply(uint key, Vector2 foot, float zoom, ref Texture2D tex, ref RectI src, ref RectF dest)
    {
        if (_lives.Find(l => l.Key == key) is not { Drawn: true, Plate: { } plate } life) return;
        float left = foot.X - RootX * zoom, top = foot.Y - RootY * zoom, pixel = zoom / life.Per;
        src = life.Bounds;
        dest = new RectF(left + src.X0 * pixel, top + src.Y0 * pixel, left + src.X1 * pixel, top + src.Y1 * pixel);
        tex = plate;
    }

    private void Clear()
    {
        foreach (var life in _lives) life.Plate?.Dispose();
        _lives.Clear();
    }

    public void Dispose()
    {
        Clear();
        foreach (var skin in _skins) skin.Dispose();
        _color?.Dispose();
        _data?.Dispose();
        _ink?.Dispose();
        _corners.Dispose();
        _facets.Dispose();
        _fx.Dispose();
    }
}
