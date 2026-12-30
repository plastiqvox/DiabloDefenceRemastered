using System.Runtime.InteropServices;
using DiabloDefenceRemastered.Core.Art;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Rectangle = Microsoft.Xna.Framework.Rectangle;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 실시간 3D 주인공. 여덟 방향과 장은 스프라이트를 따르고, 망토와 자락은 그 사이에도 물리로 푼다(<see cref="CapeCloth"/>).
/// 걸을 때와 동작이 바뀔 때 뼈를 잇는다(<see cref="HeroBlend"/>). 프리징 스트라이크는 검의 시계와 방향을 쓴다(<see cref="HeroBlade"/>).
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
    private const float Whirl = 24f, Slew = 26f, Raise = 13f;              // 휘두를 때 망토가 걸린 몸이 도는 빠르기, 휘두르기 앞뒤로 몸이 남은 각을 도는 빠르기, 검을 든 상체로 바뀌는 빠르기
    private const float Half = MathF.PI / 8f, Pivot = .03f, PivotStep = .01f;  // 돌아설 때 사이에 보이는 방향(이웃한 두 방향의 가운데), 돌아서는 시간(초)과 그 각 하나마다 더 드는 시간
    private const float AirDrag = .52f, TopWind = 240f;                    // 나아가는 빠르기 가운데 맞바람이 되는 몫. 더 크면 걷기만 해도 망토가 날개처럼 뜬다
    private const float Carried = .4f, MostCarried = 60f;                 // 걸음이 빨라지거나 멎을 때 망토에 남는 빠르기의 몫과 그 끝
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
    private int _asked;                                                    // 지난번에 판이 정한 방향
    private float _pivot, _pivoted, _drawnTurn;                            // 돌아서기 시작할 때 남은 각, 그 뒤로 지난 시간
    private HeroBlend.Pivot _stepTurn;
    private float _since, _mix, _over = Skip, _yaw, _owed, _phase;
    private int _hit = -1;                                                 // 상체에 겹친 맞은 자세의 장
    private float _struck;
    private bool _moving;                                                  // 지난번에 그린 뒤로 자세가 움직였나
    private double _drawnAt;
    private Vector2 _pos, _speed, _walkExtra;
    private Vector3 _sway, _swaySpeed, _waist, _waistSpeed;
    private float _trail = 1f;                                             // 돌아설 때 끝단을 남기는 몫. 얼음 검을 휘두르는 동안에는 남기지 않는다
    private double _last = double.NaN;

    // 얼음 검
    private bool _cut;                                                     // 지난번에 휘두르는 중이었나
    private float _part, _slew, _face, _turn, _armed;                      // 다음 장과 섞은 몫, 보일 각까지 남은 각, 보인 각, 방향 열에서 더 돈 각, 검을 든 상체의 몫
    private int _wield = -1;
    private float _raise;                                                  // 검을 되돌리는 다음 장과 섞은 몫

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
    /// <param name="hit">움직이거나 쏘다 맞았을 때 상체에만 겹칠 <see cref="HeroResponse"/>의 장. 없으면 0.</param>
    /// <param name="hitShare">그 장을 겹치는 몫(<see cref="HeroBlend.HitShare"/>).</param>
    /// <param name="blade">프리징 스트라이크를 휘두르거나 얼음 검을 든 모습. 휘두르는 중이면 앞의 동작·방향·장 대신 이것을 따른다.</param>
    /// <param name="stairs">제사장의 등각 좌표와 발밑 비탈 높이.</param>
    /// <param name="walk">발밑 좌표와 같은 시점으로 보간한 걸음 시계(초), 이동 방향과 원본 걸음 속도.</param>
    /// <param name="thrust">허리 위에 얹는 발사 방향과 반동.</param>
    public void Prepare(GraphicsDevice device, SpriteBatch batch, string? action, int dir, int frame, Vector2 at, double now, int scale, int hit = 0, float hitShare = 0f, HeroBlade.Look? blade = null,
                        (IsoMath Iso, float Lift)? stairs = null, (float Time, Vector2 Direction, float Speed)? walk = null, HeroBlend.Thrust thrust = default)
    {
        Shown = false;
        var look = blade ?? HeroBlade.Look.None;
        if (_mesh.Find(look.Cut ?? action) is not { } motion) { _cell = -1; return; }
        bool cut = look.Cut is not null;
        float dt = (float)(now - _last);
        bool fresh = _cell < 0 || !(dt is >= -.25f and < .5f);
        dt = fresh ? 0f : Math.Clamp(dt, 0f, .1f);
        _last = now;

        // 휘두르기는 방향을 끊지 않는다. 앞뒤 동작과 각이 다르면 그 차이만 짧게 돌아 따라잡는다
        float face = cut ? look.Yaw : HeroMesh.Yaw(dir);
        bool turned = !cut && dir != _asked;
        if (fresh) _slew = 0f;
        else if (cut && (!_cut || _cell < motion.First || _cell >= motion.First + motion.Frames) || _cut && !cut || turned && _slew != 0f) _slew = MathF.IEEERemainder(_face - face, MathF.Tau);
        else _slew *= MathF.Exp(-Slew * dt);
        if (MathF.Abs(_slew) < .01f) _slew = 0f;
        // 걷는 중엔 방향 사이를 짧게 거친다. 멈춰서 크게 돌 때만 발을 바꿔 딛는다.
        if (fresh || cut || _slew != 0f) _pivot = 0f;
        else if (turned) (_pivot, _pivoted) = (MathF.IEEERemainder(_face - face, MathF.Tau), 0f);
        else _pivoted += dt;
        _asked = dir;
        bool plant = MathF.Abs(_pivot) >= MathF.PI / 2f - .001f && (motion.Name is "idle" or "cast" || motion.Name == "action" && frame >= HeroAction.Fire);
        _stepTurn = plant ? HeroBlend.Pivot.Sample(_pivot, _pivoted) : default;
        if (plant && _stepTurn == default) _pivot = 0f;
        _face = face + _slew + (plant ? _stepTurn.Remaining : Between());
        (int column, _turn) = cut || _face != face ? HeroMesh.Column(_face) : (dir, 0f);
        if (cut) dir = column;
        _cut = cut;

        int cell, next = -1;
        HeroBlend.Stride stride = default;
        if (cut)
        {
            float at30 = Math.Clamp(look.Frame, 0f, motion.Frames - 1);
            int i = Math.Min((int)at30, Math.Max(0, motion.Frames - 2));
            (cell, _part) = (motion.First + i, at30 - i);
            next = cell + 1;
        }
        else if (motion.Name == "walk" && motion.Step > 0f && walk is { } gait)
        {
            (cell, next, _part) = HeroBlend.Walk(motion, gait.Time);
            var extra = HeroBlend.WalkExtra(gait.Direction);
            bool starting = fresh || _cell < motion.First || _cell >= motion.First + motion.Frames;
            _walkExtra = starting || Vector2.DistanceSquared(_walkExtra, extra) < 1e-6f
                ? extra : Vector2.Lerp(_walkExtra, extra, 1f - MathF.Exp(-30f * dt));
            stride = HeroBlend.Plant(motion, cell - motion.First + _part, _walkExtra, gait.Speed / _mesh.Size);
        }
        else (cell, _part) = (Cell(motion, dir, frame), 0f);
        Carry(look, motion, frame, dt, fresh);
        Move(motion, cell, frame, _face, at, dt, fresh, (float)(now % 600d), thrust.RearTime, stride.Dip);
        Hit(hit, hitShare, dir, dt, fresh);
        bool still = _mix <= 0f && _struck <= 0f && next < 0 && _slew == 0f && thrust == default && _armed is 0f or 1f;
        _moving |= !still || _mesh.Iced != look.Form;
        _mesh.Iced = look.Form;
        float share = 1f - HeroBlend.Ease(_mix, thrust.RearTime > 0f, _stepTurn.Remaining);
        _mesh.Follow(cell, share, _hit, _struck, next, _part, _wield, HeroBlend.Ease(_armed), _wield + 1, _raise, look.Right / _mesh.Size, look.Left / _mesh.Size, thrust, stride);
        var previous = _stride;
        _stride = default;
        if (stairs is { } floor && motion.Name is "walk" or "run" or "idle")
        {
            var center = ShrineStairs.Floor(floor.Iso, at);
            _stride = Step(center, floor.Lift, at, fresh || turned ? default : previous, motion.Name != "idle");
        }
        if (_stride.Hips != previous.Hips || _stride.Right.Move != previous.Right.Move || _stride.Left.Move != previous.Left.Move) _moving = true;
        if (_drawnCell != cell || _drawnDir != column || _drawnTurn != _turn || _scale != scale || fresh || _moving || now - _drawnAt is < 0d or >= Beat - .001f || _sheet is null)
        {
            Draw(device, batch, cell, column, scale);
            (_drawnAt, _moving) = (now, !still);
        }
        Shown = true;
    }

    /// <summary>돌아서는 동안 새 방향까지 남겨 보일 각. 스프라이트의 장처럼 <see cref="Half"/> 단위로 끊는다.</summary>
    private float Between()
    {
        int parts = (int)MathF.Round(MathF.Abs(_pivot) / Half);
        float left = 1f - _pivoted / (Pivot + PivotStep * parts);
        if (parts < 2 || left <= 0f) return _pivot = 0f;
        return MathF.Sign(_pivot) * Half * Math.Clamp((int)MathF.Ceiling(parts * left), 1, parts - 1);
    }

    /// <summary>검을 들고 걷거나 서는 상체. 주문을 쏘는 동안에는 그 주문의 자세로 돌아간다.</summary>
    private void Carry(in HeroBlade.Look look, HeroMesh.Motion motion, int frame, float dt, bool fresh)
    {
        if (look.Arm is not null && _mesh.Find(look.Arm) is { } held)
        {
            // 막 벤 검을 마저 되돌리는 대목은 장 사이도 잇는다. 다 되돌린 장과 들고 있는 자세는 같다
            float at30 = Math.Clamp(look.ArmFrame, 0f, held.Frames - 1);
            int i = Math.Min((int)at30, Math.Max(0, held.Frames - 2));
            (_wield, _raise) = (held.First + i, at30 - i);
            _moving |= look.ArmFrame > 0f;
        }
        bool goal = look.Arm is not null && (motion.Name is "idle" or "walk" or "run" or "dash" or Response || motion.Name == "action" && frame <= HeroAction.Brake);
        // 막 벤 뒤에는 휘두른 자세에서 곧장 이어 오므로 몫을 따로 올리지 않는다
        if (look.Cut is not null) _armed = 1f;
        else if (fresh) _armed = goal ? 1f : 0f;
        else _armed = Math.Clamp(_armed + (goal ? Raise : -Raise) * .6f * dt, 0f, 1f);
    }

    /// <summary>얼음 검이 자랄 지팡이의 밑동과 향(몸 좌표)과, 지금 보인 각(<see cref="HeroMesh.Yaw(Vector2)"/>).</summary>
    public (Vector3 Butt, Vector3 Axis, float Yaw) Haft => (_mesh.LiveHaft.Butt, _mesh.LiveHaft.Axis, _face);

    public HeroMesh Mesh => _mesh;

    internal readonly record struct Footing(Vector2 Ground, float Weight, Vector3 Move, Vector2? Plant);
    private (Footing Right, Footing Left, float Hips) _stride;
    internal (Footing Right, Footing Left) Feet => (_stride.Right, _stride.Left);

    // 뒤꿈치에서 앞꿈치로 체중이 옮겨간다. 비탈을 타는 카메라는 그대로 두고 디딘 쪽에 골반을 싣는다.
    private (Footing Right, Footing Left, float Hips) Step(Vector2 center, float lift, Vector2 at,
        (Footing Right, Footing Left, float Hips) previous, bool walking)
    {
        var grade = ShrineStairs.At(center).Uphill.Length();
        var heels = _mesh.LiveFeet;
        var balls = _mesh.LiveBalls;
        var right = Foot(heels.Right, balls.Right, previous.Right);
        var left = Foot(heels.Left, balls.Left, previous.Left);
        var weight = right.Weight + left.Weight;
        var hips = Math.Clamp((right.Move.Z * right.Weight + left.Move.Z * left.Weight) / MathF.Max(1f, weight), -3.6f, 1.5f);
        float scale = _mesh.Size * _mesh.Tall * .8660254f;
        Footing Bend(Footing foot) => foot with { Move = foot.Move with { Z = (foot.Move.Z - hips) / scale } };
        return (Bend(right), Bend(left), hips);

        Footing Foot(Vector3 heel, Vector3 ball, Footing last)
        {
            var sole = Vector3.Lerp(heel, ball, Math.Clamp(.5f + (heel.Z - ball.Z) * .24f, 0f, 1f));
            var (offset, _) = _mesh.OnFloor(sole, _face);
            float contact = Math.Clamp(1f - MathF.Min(heel.Z, ball.Z) / 2f, 0f, 1f);
            Vector2 ground = at + offset;
            Vector2? plant = null;
            Vector2 shift = default;
            if (walking && grade > 0f && contact > .3f)
            {
                // 한 장을 유지하는 동안 바닥이 밀려가지 않게 붙잡되 방향 전환과 긴 이동은 따라가지 않는다.
                plant = last.Plant is { } mark && Vector2.DistanceSquared(mark, ground) < 64f ? mark : ground;
                var slide = (plant.Value - ground) * (grade * contact);
                ground += slide;
                var (sin, cos) = MathF.SinCos(_face);
                shift = new Vector2(slide.X * cos + 2f * slide.Y * sin, slide.X * sin - 2f * slide.Y * cos) / _mesh.Size;
            }
            var step = ShrineStairs.At(center + (ground - at) * new Vector2(1, 2) / 45.2548f);
            float floor = step.Height * RoomHeightMap.ZPx;
            float rise = step != default ? Math.Clamp(floor - lift, -5f, 7f) : 0f;
            // 들어 올린 발끝은 다음 단의 모서리를 넘는다.
            float bend = rise * MathF.Max(grade, step.Uphill.Length()) + (walking ? 2.6f * grade * (1f - contact) : 0f);
            return new(ground - new Vector2(0, lift + rise), contact, new Vector3(shift, bend), plant);
        }
    }

    /// <summary>몸이 보인 화소마다 부품 번호(x, 빈 곳은 0)와 카메라 쪽 거리(y, 월드 px). 칸은 <see cref="Cover"/> 자리에 놓인다.</summary>
    public Texture2D? Depths => Shown ? _data : null;

    /// <summary>발이 <paramref name="foot"/> 에 있을 때 칸이 놓이는 자리(월드 px).</summary>
    public static RectF Cover(Vector2 foot) => new(foot.X - FootX, foot.Y - FootY, foot.X - FootX + Width, foot.Y - FootY + Height);

    /// <summary>상체에 겹친 맞은 자세. 갑자기 젖혀지거나 돌아오지 않게 따라간다. 맞은 순간에는 화면이 멈춰 시간이 흐르지 않을 수 있어 절반쯤은 바로 젖힌다.</summary>
    private void Hit(int frame, float share, int dir, float dt, bool fresh)
    {
        if (fresh) (_hit, _struck) = (-1, 0f);
        float goal = 0f;
        if (frame >= HeroResponse.Recoil && _mesh.Find(Response) is { } motion)
        {
            int body = HeroResponse.OnBody(frame, dir) - HeroResponse.Recoil;
            _hit = motion.First + HeroResponse.Recoil + body / HeroResponse.Steps * HeroResponse.Steps;     // 가장 크게 젖힌 둘째 장(1부터 센 번호라 하나를 빼고 하나를 더한다)
            goal = share;
            if (body % HeroResponse.Steps == 0) _struck = MathF.Max(_struck, .55f * goal);
        }
        _struck += (goal - _struck) * (1f - MathF.Exp(-Struck * dt));
        if (goal == 0f && _struck < .01f) _struck = 0f;
    }

    public bool Shown { get; private set; }
    public float PivotWeight => Shown ? _stepTurn.Weight : 0f;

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
        dest = Cover(foot);
    }

    /// <summary>지팡이 끝 수정의 자리(발에서 잰 월드 px). 메시에 없는 동작이면 null.</summary>
    public Vector2? Tip(string? action, int dir, int frame, in HeroBlade.Look blade)
    {
        if (blade.Cut is not null && _mesh.Find(blade.Cut) is { } cut)
        {
            var (butt, axis) = _mesh.Haft(cut, blade.Frame);
            var end = _mesh.OnScreen(butt + axis * HeroBlade.Gem, blade.Yaw);
            return new Vector2(end.X, -end.Y);
        }
        if (_mesh.Find(action) is not { } motion) return null;
        int cell = Cell(motion, dir, frame);
        var at = _mesh.ToScreen(Shown && cell == _cell ? _mesh.LiveGem : _mesh.Gem(cell), dir);
        return new Vector2(at.X, -at.Y);
    }

    // ── 망토 ────────────────────────────────────────────────

    private static Vector3 Limit(Vector3 v, float most) => v.Length() is var n && n > most ? v * (most / n) : v;

    private void Move(HeroMesh.Motion motion, int cell, int frame, float yaw, Vector2 at, float dt, bool fresh, float clock, float rearTime, float dip)
    {
        bool posed = motion.Step <= 0f;      // 차례가 없는 자세 모음. 다음 장을 미리 알 수 없어 바뀔 때마다 이어 간다
        if (fresh)
        {
            _held.Blend(_mesh.Body(cell), _mesh.Body(cell), 0f);
            _now.Blend(_held, _held, 0f);
            _cape.Reset(_now);
            (_yaw, _speed, _pos, _mix, _since, _owed, _phase) = (yaw, default, at, 0f, 0f, 0f, 0f);
            (_sway, _swaySpeed, _waist, _waistSpeed) = (default, default, _now.Carry(Waist), default);
            _cell = cell;
        }
        else if (cell != _cell)
        {
            // 다른 동작으로 넘어가거나 장을 건너뛰면 지금 자세에서 이어 간다
            bool other = posed || _cell < motion.First || _cell >= motion.First + motion.Frames;
            int step = cell - _cell;
            if (other || !_cut && step != 1 && !(motion.Loop && step == 1 - motion.Frames))
            {
                _held.Blend(_now, _now, 0f);
                _mesh.Hold();
                (_mix, _over) = (1f, rearTime > 0f ? rearTime : other ? HeroBlend.Time(motion.Name, frame) : Skip);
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
        var change = (speed - _speed) * (1f - MathF.Exp(-14f * dt));
        _speed += change;
        // 멈추면 발이 먼저 서고 긴 깃은 가던 쪽으로 더 나갔다가 늦게 가라앉는다
        _cape.Nudge(Limit(new Vector3(-Carried * OnBody(change), 0f), MostCarried));

        _owed = MathF.Min(_owed + dt, .1f);
        while (_owed >= CapeCloth.Dt)
        {
            _owed -= CapeCloth.Dt;
            _since += CapeCloth.Dt;
            _mix = MathF.Max(0f, _mix - CapeCloth.Dt / _over);
            int next = _cell - motion.First + 1;
            next = posed ? _cell : motion.First + (next < motion.Frames ? next : motion.Loop ? 0 : motion.Frames - 1);
            _aim.Blend(_mesh.Body(_cell), _mesh.Body(next), posed ? 0f : _cut || motion.Name == "walk" ? _part : Math.Clamp(_since / motion.Step, 0f, 1f));
            if (dip > 0f)
            {
                _aim.At.Z -= dip;
                for (int i = 0; i < CapeBody.Capsules; i++)
                {
                    _aim.A[i].Z -= dip;
                    _aim.B[i].Z -= dip;
                }
            }
            (_was, _now) = (_now, _was);
            _now.Blend(_aim, _held, HeroBlend.Ease(_mix, rearTime > 0f, _stepTurn.Remaining));

            float turn = MathF.IEEERemainder(yaw - _yaw, MathF.Tau) * (1f - MathF.Exp(-(_cut ? Whirl : Turn) * CapeCloth.Dt));
            _yaw += turn;
            _cape.Turn(turn);
            _trail += ((_cut ? 0f : 1f) - _trail) * (1f - MathF.Exp(-Raise * CapeCloth.Dt));
            var wind = -AirDrag * OnBody(_speed);
            if (wind.Length() > TopWind) wind *= TopWind / wind.Length();
            float gust = .5f * MathF.Sin(1.7f * clock) + .3f * MathF.Sin(3.1f * clock + 1.1f) + .2f * MathF.Sin(6.3f * clock), calm = 1f - .7f * Math.Clamp(_speed.Length() / 115f, 0f, 1f);
            _cape.Step(_was, _now, new Vector3(wind.X - 7f - 26f * calm * gust, wind.Y - 5f * calm - 9f * MathF.Sin(2.3f * clock + .7f), 7f * MathF.Sin(2.9f * clock)));
            _phase = (_phase + MathF.Tau * motion.Rate * CapeCloth.Dt) % MathF.Tau;
            Swing(turn, wind);
        }
    }

    // 화면 오른쪽과 아래쪽으로 잰 빠르기를 몸에서 본 쪽으로 바꾼다
    private Vector2 OnBody(Vector2 speed)
    {
        var (sin, cos) = MathF.SinCos(_yaw);
        return speed.X * new Vector2(cos, sin) + speed.Y * new Vector2(sin, -cos);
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
        var rest = _cape.Rest;
        // 보이는 몸은 방향이 바뀌는 순간 돌아가지만 천이 걸린 몸은 늦게 따라간다. 그 차이만큼 끝단을 돌던 쪽에 남긴다
        float ahead = _trail * MathF.IEEERemainder(_face - _yaw, MathF.Tau);
        for (int i = 0; i < _drift.Length; i++) _drift[i] = _cape.Trailing(i, ahead, _stepTurn.Dip) - _now.Carry(rest[i]);
        var (count, corners) = _mesh.Pose(cell, dir, _drift, _sway, _phase, live: true, _turn, _stride.Right.Move, _stride.Left.Move, _stepTurn);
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
                At = new XnaVector3(place[i].X, place[i].Y + _stride.Hips, place[i].Z),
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
        (_drawnCell, _drawnDir, _drawnTurn, _scale) = (cell, dir, _turn, scale);

        var (vertices, indices) = Build(cell, dir);
        _vertices.SetData(_build, 0, vertices, SetDataOptions.Discard);
        _indices.SetData(_mesh.Corners, 0, indices, SetDataOptions.Discard);
        // 둘을 함께 걸고 지우면 첫째만 지워진다. 앞서 그린 몸과 지팡이가 남아 얼음 검을 가리고 먹선에 섞인다
        device.SetRenderTarget(_data);
        device.Clear(Color.Transparent);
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
