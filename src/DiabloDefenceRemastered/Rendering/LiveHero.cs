using System.Runtime.InteropServices;
using DiabloDefenceRemastered.Core.Art;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Rectangle = Microsoft.Xna.Framework.Rectangle;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 실시간 3D 주인공. 보이는 방향(여덟)과 장은 스프라이트와 똑같이 끊고, 망토와 자락만 그 사이에도 쉬지 않고 물리로 푼다(<see cref="CapeCloth"/>).
/// 다른 동작으로 넘어갈 때만은 장을 갈아끼우지 않고 지금 자세에서 이어 간다(<see cref="HeroBlend"/>).
/// 칸 하나에 그려 스프라이트의 칸을 대신하므로 그림자·빛·테두리·가림은 스프라이트 때와 같다. 장이나 방향이 바뀔 때, 자세를 이어 가는 동안, 그리고 망토가 끊겨 보이지 않게 <see cref="Beat"/>마다 다시 그린다.
/// 메시(<see cref="HeroMesh"/>)가 없거나 메시에 없는 동작이면 스프라이트로 그린다.
/// </summary>
internal sealed class LiveHero : IDisposable
{
    private const string MeshFile = "own/heroes/crow.mesh", SkinFile = "own/heroes/crow_atlas.png";
    private const string Response = "response";                            // 맞는 장을 몸에서 본 쪽으로 고르는 동작
    private const int Width = 160, Height = 192, FootX = 80, FootY = 136;   // 칸(월드 px) — 스프라이트와 같다
    private const int Fine = 8;                                            // 월드 px 하나에 그리는 화소
    private const float Turn = 11f;                                        // 망토가 걸린 몸이 도는 빠르기
    private const float Skip = .05f;                                       // 같은 동작에서 장을 건너뛸 때 이어 가는 시간(초)
    private const float Beat = .05f;                                       // 같은 장이라도 망토를 다시 그리는 간격(초). 걷기 한 장과 같다
    private const float Struck = 45f;                                      // 맞은 상체가 젖혀지고 돌아오는 빠르기
    private const float AirDrag = .52f, TopWind = 240f;                    // 나아가는 빠르기 가운데 맞바람이 되는 몫. 더 크면 걷기만 해도 망토가 날개처럼 뜬다
    private const float Spring = 5.5f, Damp = 2f * .45f * Spring;          // 허리에서 늘어진 자락이 돌아오는 빠르기와 가라앉는 빠르기
    private const float Trail = .08f, MostTrail = 8f, MostSway = 9f;       // 맞바람에 뒤로 밀리는 몫과 그 끝, 출렁임의 끝
    private static readonly Vector3 Waist = new(0f, -9f, 14f);             // 자락이 따라 흔들리는 자리

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct Vertex : IVertexType
    {
        public XnaVector3 At;
        public uint Normal, Kind;
        public Vector2 UV;
        public static readonly VertexDeclaration Declaration = new(
            new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
            new VertexElement(12, VertexElementFormat.Color, VertexElementUsage.Color, 0),
            new VertexElement(16, VertexElementFormat.Color, VertexElementUsage.Color, 1),
            new VertexElement(20, VertexElementFormat.Vector2, VertexElementUsage.TextureCoordinate, 0));
        readonly VertexDeclaration IVertexType.VertexDeclaration => Declaration;
    }

    private readonly Effect _fx;
    private readonly Texture2D _skin;
    private readonly HeroMesh _mesh;
    private readonly CapeCloth _cape;
    private readonly DynamicVertexBuffer _vertices;
    private readonly DynamicIndexBuffer _indices;
    private readonly Vertex[] _build;
    private readonly Vector3[] _normal, _drift;
    private readonly RenderTargetBinding[] _targets = new RenderTargetBinding[2];
    private RenderTarget2D? _color, _data, _ink, _sheet, _relief;

    // 망토가 걸린 몸: 보이는 장에서 다음 장으로 이어 가는 자세
    private CapeBody _was = new(), _now = new();
    private readonly CapeBody _held = new(), _aim = new();
    private int _cell = -1, _drawnCell = -1, _drawnDir = -1, _scale;
    private float _since, _mix, _over = Skip, _yaw, _owed, _phase;
    private int _hit = -1;                                                 // 상체에 겹친 맞은 자세의 장
    private float _struck;
    private bool _moving;                                                  // 지난번에 그린 뒤로 자세가 움직였나
    private double _drawnAt;
    private Vector2 _pos, _speed;
    private Vector3 _sway, _swaySpeed, _waist, _waistSpeed;
    private double _last = double.NaN;

    private LiveHero(GraphicsDevice device, Effect fx, Texture2D skin, HeroMesh mesh)
    {
        (_fx, _skin, _mesh) = (fx, skin, mesh);
        _cape = new CapeCloth(mesh.Cape, mesh.CapeRows, mesh.CapeColumns, mesh.CapePinned);
        _drift = new Vector3[mesh.Cape.Length];
        (_build, _normal) = (new Vertex[mesh.MostPoints], new Vector3[mesh.MostPoints]);
        _vertices = new DynamicVertexBuffer(device, Vertex.Declaration, mesh.MostPoints, BufferUsage.WriteOnly);
        _indices = new DynamicIndexBuffer(device, IndexElementSize.ThirtyTwoBits, mesh.MostCorners, BufferUsage.WriteOnly);
    }

    public static LiveHero? TryLoad(GraphicsDevice device, string assets, IAppLog log)
    {
        var mesh = Path.Combine(assets, MeshFile);
        if (!File.Exists(mesh)) return null;
        try
        {
            var body = HeroMesh.Read(File.OpenRead(mesh));
            var fx = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "Hero.mgfxo")));
            using var picture = File.OpenRead(Path.Combine(assets, SkinFile));
            var skin = Texture2D.FromStream(device, picture);
            log.Info($"HERO mesh=on motions={string.Join(',', body.Motions.Select(m => m.Name))} parts={body.Parts} vertices={body.MostPoints} skin={skin.Width}x{skin.Height}");
            return new LiveHero(device, fx, skin, body);
        }
        catch (Exception e)
        {
            log.Info($"HERO mesh=off reason=\"{e.Message}\"");
            return null;
        }
    }

    /// <summary>이번 프레임의 몸을 칸에 그린다. 월드 타깃을 걸기 전에 부른다.</summary>
    /// <param name="action">스프라이트의 동작 이름.</param>
    /// <param name="frame">보일 장(1부터).</param>
    /// <param name="at">발 자리(월드 px).</param>
    /// <param name="now">판의 시각(초).</param>
    /// <param name="hit">움직이다 맞았을 때 상체에만 겹칠 <see cref="HeroResponse"/>의 장. 없으면 0.</param>
    public void Prepare(GraphicsDevice device, SpriteBatch batch, string? action, int dir, int frame, Vector2 at, double now, int scale, int hit = 0)
    {
        Shown = false;
        if (_mesh.Find(action) is not { } motion) { _cell = -1; return; }
        int cell = Cell(motion, dir, frame);
        float dt = (float)(now - _last);
        bool fresh = _cell < 0 || !(dt is >= -.25f and < .5f);
        dt = fresh ? 0f : Math.Clamp(dt, 0f, .1f);
        _last = now;
        Move(motion, cell, frame, dir, at, dt, fresh, (float)(now % 600d));
        Hit(hit, dir, dt, fresh);
        _moving |= _mix > 0f || _struck > 0f;
        _mesh.Follow(cell, 1f - Ease(_mix), _hit, _struck);
        if (_drawnCell != cell || _drawnDir != dir || _scale != scale || fresh || _moving || now - _drawnAt is < 0d or >= Beat - .001f || _sheet is null)
        {
            Draw(device, batch, cell, dir, scale);
            (_drawnAt, _moving) = (now, _mix > 0f || _struck > 0f);
        }
        Shown = true;
    }

    /// <summary>상체에 겹친 맞은 자세. 갑자기 젖혀지거나 돌아오지 않게 따라간다.</summary>
    private void Hit(int frame, int dir, float dt, bool fresh)
    {
        if (fresh) (_hit, _struck) = (-1, 0f);
        float goal = 0f;
        if (frame >= HeroResponse.Recoil && _mesh.Find(Response) is { } motion)
        {
            int body = HeroResponse.OnBody(frame, dir) - HeroResponse.Recoil;
            _hit = motion.First + HeroResponse.Recoil + body / HeroResponse.Steps * HeroResponse.Steps;     // 가장 크게 젖힌 둘째 장(1부터 센 번호라 하나를 빼고 하나를 더한다)
            goal = HeroBlend.HitShare(frame);
        }
        _struck += (goal - _struck) * (1f - MathF.Exp(-Struck * dt));
        if (goal == 0f && _struck < .01f) _struck = 0f;
    }

    public bool Shown { get; private set; }

    /// <summary>칸과 크기가 같은, 면이 보는 쪽의 그림(<see cref="ShaderLight.AddGround"/>의 normal). 그리지 않았으면 null.</summary>
    public Texture2D? Relief => Shown ? _relief : null;

    private static int Cell(HeroMesh.Motion motion, int dir, int frame) =>
        motion.First + Math.Clamp((motion.Name == Response ? HeroResponse.OnBody(frame, dir) : frame) - 1, 0, motion.Frames - 1);

    /// <summary>주인공의 그림을 칸으로 바꾼다.</summary>
    public void Apply(Vector2 foot, ref Texture2D tex, ref RectI src, ref RectF dest)
    {
        if (!Shown || _sheet is null) return;
        tex = _sheet;
        src = new RectI(0, 0, _sheet.Width, _sheet.Height);
        dest = new RectF(foot.X - FootX, foot.Y - FootY, foot.X - FootX + Width, foot.Y - FootY + Height);
    }

    /// <summary>지팡이 끝 수정의 자리(발에서 잰 월드 px). 메시에 없는 동작이면 null.</summary>
    public Vector2? Tip(string? action, int dir, int frame)
    {
        if (_mesh.Find(action) is not { } motion) return null;
        int cell = Cell(motion, dir, frame);
        var at = _mesh.ToScreen(Shown && cell == _cell ? _mesh.LiveGem : _mesh.Gem(cell), dir);
        return new Vector2(at.X, -at.Y);
    }

    // ── 망토 ────────────────────────────────────────────────

    private static float Ease(float x) { x = Math.Clamp(x, 0f, 1f); return x * x * (3f - 2f * x); }
    private static Vector3 Limit(Vector3 v, float most) => v.Length() is var n && n > most ? v * (most / n) : v;

    private void Move(HeroMesh.Motion motion, int cell, int frame, int dir, Vector2 at, float dt, bool fresh, float clock)
    {
        bool posed = motion.Step <= 0f;      // 차례가 없는 자세 모음. 다음 장을 미리 알 수 없어 바뀔 때마다 이어 간다
        if (fresh)
        {
            _held.Blend(_mesh.Body(cell), _mesh.Body(cell), 0f);
            _now.Blend(_held, _held, 0f);
            _cape.Reset(_now);
            (_yaw, _speed, _pos, _mix, _since, _owed, _phase) = (HeroMesh.Yaw(dir), default, at, 0f, 0f, 0f, 0f);
            (_sway, _swaySpeed, _waist, _waistSpeed) = (default, default, _now.Carry(Waist), default);
            _cell = cell;
        }
        else if (cell != _cell)
        {
            // 다른 동작으로 넘어가거나 장을 건너뛰면 지금 자세에서 이어 간다
            bool other = posed || _cell < motion.First || _cell >= motion.First + motion.Frames;
            int step = cell - _cell;
            if (other || step != 1 && !(motion.Loop && step == 1 - motion.Frames))
            {
                _held.Blend(_now, _now, 0f);
                _mesh.Hold();
                (_mix, _over) = (1f, other ? HeroBlend.Time(motion.Name, frame) : Skip);
            }
            _cell = cell;
            _since = 0f;
        }
        if (dt <= 0f) return;
        var moved = at - _pos;
        _pos = at;
        // 바닥은 위아래로 반만 보이지만 판은 어느 쪽으로든 화면에서 같은 빠르기로 걷는다. 방향만 땅에서 재야 위아래로 걸을 때 망토가 두 배로 뜨지 않는다.
        // 순간 이동은 바람이 되지 않는다
        var way = new Vector2(moved.X, 2f * moved.Y);
        var speed = moved.Length() is > 60f or < 1e-4f ? default : way * (moved.Length() / (way.Length() * dt * _mesh.Size));
        _speed += (speed - _speed) * (1f - MathF.Exp(-14f * dt));

        _owed = MathF.Min(_owed + dt, .1f);
        while (_owed >= CapeCloth.Dt)
        {
            _owed -= CapeCloth.Dt;
            _since += CapeCloth.Dt;
            _mix = MathF.Max(0f, _mix - CapeCloth.Dt / _over);
            int next = _cell - motion.First + 1;
            next = posed ? _cell : motion.First + (next < motion.Frames ? next : motion.Loop ? 0 : motion.Frames - 1);
            _aim.Blend(_mesh.Body(_cell), _mesh.Body(next), posed ? 0f : Math.Clamp(_since / motion.Step, 0f, 1f));
            (_was, _now) = (_now, _was);
            _now.Blend(_aim, _held, Ease(_mix));

            float turn = MathF.IEEERemainder(HeroMesh.Yaw(dir) - _yaw, MathF.Tau) * (1f - MathF.Exp(-Turn * CapeCloth.Dt));
            _yaw += turn;
            _cape.Turn(turn);
            var (sin, cos) = MathF.SinCos(_yaw);
            // 화면 오른쪽과 아래쪽이 몸에서 보면 어느 쪽인가
            var wind = -AirDrag * (_speed.X * new Vector2(cos, sin) + _speed.Y * new Vector2(sin, -cos));
            if (wind.Length() > TopWind) wind *= TopWind / wind.Length();
            float gust = .5f * MathF.Sin(1.7f * clock) + .3f * MathF.Sin(3.1f * clock + 1.1f) + .2f * MathF.Sin(6.3f * clock), calm = 1f - .7f * Math.Clamp(_speed.Length() / 115f, 0f, 1f);
            _cape.Step(_was, _now, new Vector3(wind.X - 7f - 26f * calm * gust, wind.Y - 5f * calm - 9f * MathF.Sin(2.3f * clock + .7f), 7f * MathF.Sin(2.9f * clock)));
            _phase = (_phase + MathF.Tau * motion.Rate * CapeCloth.Dt) % MathF.Tau;
            Swing(turn, wind);
        }
    }

    /// <summary>허리에서 늘어진 자락. 어깨에 매달린 용수철처럼 몸보다 늦게 따라온다.</summary>
    private void Swing(float turn, Vector2 wind)
    {
        var (sin, cos) = MathF.SinCos(-turn);
        (_sway, _swaySpeed) = (new(_sway.X * cos - _sway.Y * sin, _sway.X * sin + _sway.Y * cos, _sway.Z), new(_swaySpeed.X * cos - _swaySpeed.Y * sin, _swaySpeed.X * sin + _swaySpeed.Y * cos, _swaySpeed.Z));
        var waist = _now.Carry(Waist);
        var speed = Limit((waist - _waist) / CapeCloth.Dt, 160f);
        var goal = Limit(new Vector3(wind * Trail, 0f), MostTrail);
        _swaySpeed += (-Spring * Spring * (_sway - goal) - Damp * (_swaySpeed + .8f * speed)) * CapeCloth.Dt - .55f * (speed - _waistSpeed);
        _sway = Limit(_sway + _swaySpeed * CapeCloth.Dt, MostSway);
        (_waist, _waistSpeed) = (waist, speed);
    }

    // ── 그리기 ──────────────────────────────────────────────

    /// <summary>보이는 부품의 점에 바깥 방향을 붙여 담는다.</summary>
    private (int Vertices, int Indices) Build(int cell, int dir)
    {
        var points = _cape.Points;
        var rest = _cape.Rest;
        for (int i = 0; i < _drift.Length; i++) _drift[i] = points[i] - _now.Carry(rest[i]);
        var (count, corners) = _mesh.Pose(cell, dir, _drift, _sway, _phase, live: true);
        var place = _mesh.Points[..count];
        var uv = _mesh.Pictures;
        var kind = _mesh.Kinds;
        var order = _mesh.Corners.AsSpan(0, corners);
        var normal = _normal.AsSpan(0, count);
        normal.Clear();
        for (int i = 0; i < order.Length; i += 3)
        {
            int a = order[i], b = order[i + 1], c = order[i + 2];
            var n = Vector3.Cross(place[b] - place[a], place[c] - place[a]);
            normal[a] += n;
            normal[b] += n;
            normal[c] += n;
        }
        for (int i = 0; i < count; i++)
        {
            var n = normal[i] / (normal[i].Length() + 1e-9f) * 127.5f + new Vector3(127.5f);
            _build[i] = new Vertex
            {
                At = new XnaVector3(place[i].X, place[i].Y, place[i].Z),
                Normal = (uint)n.X | (uint)n.Y << 8 | (uint)n.Z << 16 | 0xFF000000u,
                Kind = kind[i],
                UV = uv[i],
            };
        }
        return (count, corners);
    }

    private void Draw(GraphicsDevice device, SpriteBatch batch, int cell, int dir, int scale)
    {
        if (_scale != scale || _sheet is null)
        {
            _sheet?.Dispose();
            _relief?.Dispose();
            _sheet = new RenderTarget2D(device, Width * scale, Height * scale, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
            _relief = new RenderTarget2D(device, Width * scale, Height * scale, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        }
        const int w = Width * Fine, h = Height * Fine;
        _color ??= new RenderTarget2D(device, w, h, false, SurfaceFormat.Color, DepthFormat.Depth24, 0, RenderTargetUsage.DiscardContents);
        _data ??= new RenderTarget2D(device, w, h, false, SurfaceFormat.Vector4, DepthFormat.None, 0, RenderTargetUsage.DiscardContents);
        _ink ??= new RenderTarget2D(device, w, h, false, SurfaceFormat.HalfVector4, DepthFormat.None, 0, RenderTargetUsage.DiscardContents);
        (_drawnCell, _drawnDir, _scale) = (cell, dir, scale);

        var (vertices, indices) = Build(cell, dir);
        _vertices.SetData(_build, 0, vertices, SetDataOptions.Discard);
        _indices.SetData(_mesh.Corners, 0, indices, SetDataOptions.Discard);
        (_targets[0], _targets[1]) = (new RenderTargetBinding(_color), new RenderTargetBinding(_data));
        device.SetRenderTargets(_targets);
        device.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, Color.Transparent, 1f, 0);
        device.BlendState = BlendState.Opaque;
        device.DepthStencilState = DepthStencilState.Default;
        device.RasterizerState = RasterizerState.CullNone;
        device.SetVertexBuffer(_vertices);
        device.Indices = _indices;
        _fx.CurrentTechnique = _fx.Techniques["Body"];
        _fx.Parameters["Frame"].SetValue(new XnaVector4(FootX, FootY, Width, Height));
        _fx.Parameters["Skin"].SetValue(_skin);
        _fx.CurrentTechnique.Passes[0].Apply();
        device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, indices / 3);

        _fx.Parameters["Texel"].SetValue(new XnaVector4(1f / w, 1f / h, 1f / Width, 1f / Height));
        _fx.Parameters["Data"].SetValue(_data);
        _fx.Parameters["Spread"].SetValue(Fine / (4f * scale));
        Pass(device, batch, _data, _relief!, "Relief", SamplerState.PointClamp);
        Pass(device, batch, _color, _ink, "Ink", SamplerState.PointClamp);
        Pass(device, batch, _ink, _sheet, scale >= 4 ? "Fine" : scale >= 2 ? "Half" : "Small", SamplerState.LinearClamp);
    }

    private void Pass(GraphicsDevice device, SpriteBatch batch, Texture2D from, RenderTarget2D to, string technique, SamplerState sampler)
    {
        device.SetRenderTarget(to);
        _fx.CurrentTechnique = _fx.Techniques[technique];
        batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, sampler, DepthStencilState.None, RasterizerState.CullNone, _fx);
        batch.Draw(from, new Rectangle(0, 0, to.Width, to.Height), Color.White);
        batch.End();
    }

    public void Dispose()
    {
        _color?.Dispose();
        _data?.Dispose();
        _ink?.Dispose();
        _sheet?.Dispose();
        _relief?.Dispose();
        _vertices.Dispose();
        _indices.Dispose();
        _skin.Dispose();
        _fx.Dispose();
    }
}
