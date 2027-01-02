namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 서고 걷고 뛰고 쏘는 3D 주인공이 이번에 보일 장과 각. 이 동작들끼리는 자세를 섞지 않고 만들어 둔 장을 차례로 끊어 보인다(2026-12-30 사용자 "보간쓰지말고 모션를 개선").
/// 걸음은 <see cref="HeroGait"/>, 시전 앞뒤는 <see cref="HeroCast"/> 가 고르고, 여기서는 돌아서는 장을 끼우고 다리와 상체를 어느 장에서 가져올지 정한다.
/// 판의 방향·이동·시전 시계는 바꾸지 않는다.
/// </summary>
public sealed class HeroSteps
{
    /// <param name="Cell">보일 장. <paramref name="Over"/>가 있으면 골반과 다리만 여기서 가져온다.</param>
    /// <param name="Over">상체를 가져올 장. 없으면 -1.</param>
    /// <param name="Next">걷는 중에 이 장이 끝나면 올 장. 디딘 발과 망토가 여기까지 <paramref name="Part"/>만큼 간다.</param>
    /// <param name="Walks">발밑의 땅이 걸음의 시계대로 움직이는가.</param>
    /// <param name="Face">보일 각(<see cref="HeroMesh.Yaw(int)"/>).</param>
    /// <param name="Feet">방향별 보폭 보정(<see cref="HeroBlend.Plant(HeroMesh, HeroMesh.Motion, float, int, Vector2, float)"/>)과, 디딘 발을 땅의 제자리에 남길 거리.</param>
    /// <param name="Low">제자리에서 돌아서느라 몸을 낮춘 정도(0~1).</param>
    /// <param name="Aim">허리 위를 더 트는 각(라디안, <see cref="HeroCast.Shot.Aim"/>). 쏘고 돌아설 때는 다리가 먼저 돌고 어깨는 쏜 쪽에 잠깐 남는다.</param>
    public readonly record struct Shot(int Cell, int Over, int Next, float Part, bool Walks, float Face, HeroBlend.Stride Feet, float Low, float Aim = 0f);

    /// <summary>돌아서는 한 장(45도)의 시간(초). 제자리에서, 걷거나 뛰다가.</summary>
    public const float PivotStep = 2f * World.Dt, StrideStep = .042f;
    private const float Glance = .03f, GlanceStep = .01f;       // 45도만 돌 때의 시간과, 사이에 보이는 22.5도 하나마다 더 드는 시간
    private const float Far = 40f, Apart = 26f;                 // 쏘고 나서 몸이 이보다 멀리 갔거나(월드 px) 걸음으로 들어올 때 이보다 벌어졌으면(몸 좌표) 발을 땅에 남기지 않는다

    private const float Behind = .8f, Twist = 1.25f, Swing = 12f;       // 다리가 먼저 돌 때 상체가 쏜 쪽에 남는 몫, 뒤처지는 각의 끝(라디안), 상체가 뒤따라 도는 빠르기의 끝(라디안/초)

    private enum Turn { None, Glance, Pivot, Stride }

    private HeroGait _gait;
    private string? _last;                  // 지난번에 보인 동작
    private int _frame;                     // 그때의 시전 장
    private int _dir;                       // 판이 정한 방향
    private float _shown;                   // 보인 방향. 열 사이면 소수다
    private Turn _turn;
    private int _count, _way;               // 돌아서는 칸 수와 쪽(+1 오른쪽, -1 왼쪽)
    private float _age, _beat;              // 돌아선 지 지난 시간과 한 장의 시간
    private int _first, _side;              // 돌아서는 첫 장의 자리와 디딘 발(0 오른발, 1 왼발)
    private bool _ran;                      // 뛰다가 돌아서는가
    private float _spun = -1f;              // 쏘던 지팡이를 거두면서 걷는 쪽을 튼 지 지난 시간. 틀지 않았으면 음수
    private int _stage;                     // 그동안 상체가 거둔 장
    private int _shots;                     // 잇따라 쏘는 중이면 몇째 발인가(0부터)
    private string? _fired;                 // 마지막으로 보인 시전 자세의 묶음
    private float _upper, _linger;          // 쏜 상체가 향한 각과, 튼 뒤에도 그쪽에 남길 몫
    private float _chest, _shoulder;        // 지난번에 허리 위를 튼 각과 그때 어깨가 향한 각
    private int _arm = -1;                  // 지난번에 보인 시전하는 상체의 장
    private Vector2 _spot;                  // 쏘는 두 발을 땅에 박은 때의 몸 자리
    private bool _rooted, _closing, _halted;        // 쏘는 발을 박아 두었나, 채널을 막 멈췄나, 돌다가 멈춰 디딘 발을 남기는 중인가
    private readonly Vector2[] _sole = new Vector2[2], _keep = new Vector2[2];  // 지난번에 보인 두 발(오른발, 왼발)의 땅 위 자리(월드 px), 걸음에 들어온 발을 그 자리에 남기려고 더 옮길 거리(몸 좌표)
    private int _rests, _kept;              // 지난번에 디디고 있던 발과, 들어온 뒤로 아직 떼지 않은 발(비트)
    private bool _walked;                   // 지난번에 걷는 장을 보였나
    private float _faced;                   // 지난번에 보인 각
    private Vector2 _extra;                 // 걷는 방향에 맞춰 더할 보폭
    private float _cadence = 1f;            // 걷는 방향에 맞춰 걸음을 앞당기는 배율
    private float _channel;                 // 채널을 시작하거나 멈춘 뒤로 지난 시간

    private bool _reins;                    // 뛰다가 멈춰 쏘는 중인가

    /// <summary>걷고 뛰고 돌아서고 멈추는 동안 발이 땅에 닿은 수. 발소리를 여기에 맞춘다.</summary>
    public int Falls { get; private set; }

    public static bool Has(string motion) => motion is "idle" or "walk" or "run" or "cast" or "channel";

    /// <summary>처음 보이거나 방향을 끊지 않는 동작을 보였다. 이 방향에서 다시 시작한다.</summary>
    public void Reset(int dir)
    {
        _gait.Clear();
        (_last, _dir, _shown, _turn, _rooted, _closing, _halted, _walked, _spun, _rests, _kept, _fired, _arm, _chest) = (null, dir, dir, Turn.None, false, false, false, false, -1f, 0, 0, null, -1, 0f);
    }

    /// <summary>장을 갈아 끼우지 않는 동작의 각. 방향이 바뀌면 22.5도씩 끊어 돈다.</summary>
    public float Face(int dir, float dt)
    {
        _gait.Clear();
        (_last, _rooted, _closing, _halted, _rests, _kept) = (null, false, false, false, 0, 0);
        if (dir != _dir || _turn is Turn.Pivot or Turn.Stride) Glancing(dir);
        else _age += dt;
        _dir = dir;
        return Yaw(Glanced());
    }

    /// <param name="frame">시전과 채널의 장(1부터).</param>
    /// <param name="at">걸음의 시계(장, 0부터 센 소수).</param>
    /// <param name="cast">시전 앞뒤의 자세.</param>
    /// <param name="pos">발 자리(월드 px).</param>
    /// <param name="way">걷는 쪽(화면 단위 벡터). 보폭을 여기에 맞춘다(<see cref="HeroBlend.WalkExtra"/>). 판이 걷고 있지 않으면 없다.</param>
    /// <param name="speed">그림의 걸음 속도(월드 px/초).</param>
    /// <param name="left">시전 중인 주문이 나가기까지 남은 시간(초). 원소 자세가 없는 주문도 이 안에 돌아선다. 시전 중이 아니면 0.</param>
    public Shot Show(HeroMesh mesh, HeroMesh.Motion motion, int frame, float at, int dir, HeroCast.Shot? cast, Vector2 pos, float dt, Vector2? way = null, float speed = 0f, float left = 0f)
    {
        // 걷다가 방향을 조금 틀면 보폭도 이어서 바꾼다. 막 걷기 시작했으면 지난 걸음의 것을 쓰지 않는다
        float cadence = way is { } to ? HeroBlend.Cadence(motion.Name, to) : 1f;
        var goal = motion.Name is "walk" or "run" && way is { } going ? HeroBlend.WalkExtra(motion.Name, going) : default;
        float near = _walked && _last is "walk" or "run" ? 1f - MathF.Exp(-30f * dt) : 1f;
        (_extra, _cadence) = (Vector2.DistanceSquared(_extra, goal) >= 1e-6f ? Vector2.Lerp(_extra, goal, near) : goal, _cadence + (cadence - _cadence) * near);
        float linger = _linger;
        bool known = _last is not null;
        int rested = _rests;
        // 채널은 멈춘 뒤에도 다음 주문을 쏠 때까지 거두는 중으로 온다. 다 거두고 걷는 몸에는 얹을 것이 없다
        if (motion.Name is "walk" or "run" && cast?.Motion == HeroCast.Closing && !_closing && _last != "channel") cast = null;
        var shot = Choose(mesh, motion, frame, at, dir, cast, pos, dt, _extra, speed, left);
        bool turned = shot.Face != _faced;
        _rests = 0;
        for (int side = 0; side < 2; side++)
        {
            if (!mesh.Rests(shot.Cell, side)) continue;
            _rests |= 1 << side;
            _sole[side] = pos + mesh.OnFloor(new Vector3(Under(mesh, shot, side), 0f), shot.Face).Ground;
        }
        if (known && (shot.Walks || _turn == Turn.Stride || _gait.Halting is 0 or 1) && (_rests & ~rested) != 0) Falls++;
        (_walked, _faced) = (shot.Walks, shot.Face);
        // 다리가 다음 장으로 도는 틱에 팔까지 넘어가면 지팡이가 한 장에 몸 반대쪽으로 건너뛴다. 팔은 한 틱 기다린다
        if (_spun >= 0f && _arm >= 0 && shot.Over >= 0 && shot.Over != _arm && turned) (shot, _linger) = (shot with { Over = _arm }, linger);
        _arm = shot.Over >= 0 ? shot.Over : cast is null ? -1 : shot.Cell;
        float aim = cast?.Aim ?? 0f;
        if (_spun >= 0f || _chest != 0f && shot.Walks && cast is null)
        {
            // 다리가 다음 장으로 도는 틱에 상체까지 크게 따라 돌면 뻗은 지팡이가 머리 위로 휙 넘어간다. 한 틱에 도는 각을 묶는다
            aim = _spun >= 0f ? _linger * MathF.IEEERemainder(shot.Face - _upper, MathF.Tau) : 0f;
            float was = MathF.IEEERemainder(shot.Face - _shoulder, MathF.Tau), step = Swing * MathF.Max(dt, .001f);
            aim = Math.Clamp(Math.Clamp(aim, was - step, was + step), -Twist, Twist);
        }
        else (_upper, _linger) = (shot.Face - aim, Behind);
        (_chest, _shoulder) = (aim, shot.Face - aim);
        return shot with { Aim = aim };
    }

    // 디딘 발이 놓이는 자리(몸 좌표)
    private static Vector2 Under(HeroMesh mesh, in Shot shot, int side)
    {
        var at = Vector3.Lerp(mesh.Sole(shot.Cell, side), mesh.Sole(shot.Next, side), shot.Walks ? shot.Part : 0f) + (side == 0 ? shot.Feet.Right : shot.Feet.Left);
        return new(at.X, at.Y);
    }

    private Shot Choose(HeroMesh mesh, HeroMesh.Motion motion, int frame, float at, int dir, HeroCast.Shot? cast, Vector2 pos, float dt, Vector2 extra, float speed, float left)
    {
        string name = motion.Name;
        bool walks = name is "walk" or "run", held = name is "cast" or "channel";
        var (last, before) = (_last, _frame);
        _spun = !walks || cast is null ? -1f : _spun >= 0f ? _spun + dt : dir != _dir ? 0f : -1f;
        if (_spun <= 0f) _stage = 0;
        int pose = Upper(mesh, motion, frame, cast, last, dt);
        _last = name;
        _frame = name == "cast" ? cast?.Frame ?? 0 : 0;         // 채널을 거두는 중이면 0이다

        // ── 돌아서기 ──
        if (walks) _halted = false;
        // 돌다가 멈추면 돌던 몸짓은 마저 하고 선다. 쏘거나 또 돌아야 하면 거기서 끊는다
        if (_turn == Turn.Stride && !walks && (held || dir != _dir)) Halt(mesh, dir, pos);
        if (dir != _dir || _turn == Turn.Pivot && walks || _turn == Turn.Stride && held) Begin(mesh, name, dir, last, before, left, pos);
        else _age += dt;
        _dir = dir;
        int step = 0;
        if (_turn == Turn.Pivot && (step = (int)(_age / _beat) + 1) > _count) (_turn, _shown) = (Turn.None, dir);
        else if (_turn == Turn.Stride && (step = (int)(_age / _beat) + 1) >= _count)
        {
            if (!walks) Halt(mesh, dir, pos);
            // 돌아선 몸에서 디딘 발이 어디에 있는지 재어 그 걸음부터 잇는다
            else _gait.Land(mesh, motion, at, _side, OnBody(mesh, _sole[_side] - pos, HeroMesh.Yaw(dir)).Y, extra, speed / mesh.Size);
            (_turn, _shown) = (Turn.None, dir);
        }
        else if (walks && _turn != Turn.Stride && last is "cast" or "channel")
            _gait.Leave(name, at, last == "cast" && before is >= HeroCast.Release and <= HeroCast.Brace);
        if (_turn is Turn.Pivot or Turn.Stride) _shown = dir - _way * (_count - step);
        else if (_turn == Turn.Glance) _shown = Glanced();
        float face = Yaw(_shown);

        // ── 다리와 상체 ──
        if (_turn == Turn.Stride)
        {
            int turning = _first + step - 1;
            var sole = mesh.Sole(turning, _side);
            // 쏘던 지팡이는 도는 동안에도 마저 거둔다. 걷는 팔로 돌았다가 걸음에서 다시 거두면 두 번 내지르는 것처럼 보인다
            return new(turning, pose, turning, 0f, false, face, mesh.Stay(turning, new Vector2(sole.X, sole.Y) - OnBody(mesh, _sole[_side] - pos, face), _side), 0f);
        }
        if (_turn == Turn.Pivot)
        {
            int turning = _first + step - 1;
            _gait.Clear();
            (_rooted, _halted) = (false, false);
            return new(turning, pose, turning, 0f, false, face, default, (_count > 2 ? 1f : .6f) * MathF.Sin(MathF.PI * (step - .5f) / _count));
        }
        if (held)
        {
            // 걷다 멈춰 쏘면 지팡이를 드는 동안 다리는 멈추는 걸음을 마저 딛는다
            bool lunging = _frame >= HeroCast.Swing;
            var stop = !lunging && mesh.Find("idle") is { } idle ? _gait.Show(mesh, idle, 0f, dt) : default;
            if (!lunging && _gait.Settling) return new(stop.Cell, pose, stop.Cell, 0f, false, face, Halted(mesh, stop.Cell, face, pos), 0f);
            _gait.Clear();
            // 쏘자마자 걸어 나가도 디딘 발은 거두는 장까지 땅에 남는다
            bool rooted = name == "cast" && (cast is null ? frame >= Out : _frame >= HeroCast.Release);
            if (!rooted || !_rooted || Vector2.DistanceSquared(pos, _spot) > Far * Far) _spot = pos;
            _rooted = rooted;
            return new(pose, -1, pose, 0f, false, face, rooted ? mesh.Stay(pose, OnBody(mesh, pos - _spot, face)) : default, 0f);
        }
        _rooted = false;
        var shot = _gait.Show(mesh, motion, at, dt, _cadence);
        if (!walks && pose >= 0) return new(pose, -1, pose, 0f, false, face, default, 0f);
        if (!walks) return new(shot.Cell, pose, shot.Next, shot.Part, false, face, Halted(mesh, shot.Cell, face, pos), 0f);
        return Keep(mesh, new Shot(shot.Cell, pose, shot.Next, shot.Part, shot.Walks, face, HeroBlend.Plant(mesh, motion, shot.At, shot.Cell, extra, speed / mesh.Size), 0f), pos);
    }

    // 돌아서다가 멈춘다. 디디고 있던 발의 걸음에서 멈추는 장을 고른다
    private void Halt(HeroMesh mesh, int dir, Vector2 pos)
    {
        if (mesh.Find(_ran ? "run" : "walk") is not { } motion) return;
        _gait.Halt(mesh, motion, _side, OnBody(mesh, _sole[_side] - pos, HeroMesh.Yaw(dir)).Y);
        _halted = true;
    }

    /// <summary>돌다가 멈춘 몸이 버티는 동안, 디디고 있던 발은 땅의 제자리에 남는다. 그 발을 드는 장부터 놓아준다.</summary>
    private HeroBlend.Stride Halted(HeroMesh mesh, int cell, float face, Vector2 pos)
    {
        // 첫 장은 뒤꿈치를 들고 있어도 앞꿈치로 버틴다. 걷다 멈출 때는 셋째 장에 발을 들지 않고 모으기도 하므로 그 앞까지만 남긴다
        _halted &= _gait.Halting == 0 || _gait.Halting > 0 && mesh.Rests(cell, _side) && (_ran || _gait.Halting < 2);
        if (!_halted) return default;
        var sole = mesh.Sole(cell, _side);
        var slide = new Vector2(sole.X, sole.Y) - OnBody(mesh, _sole[_side] - pos, face);
        return Reach(mesh, cell, slide, _side, 0f, 6.5f);
    }

    /// <summary>발 하나를 땅의 제자리에 남긴다. 다리가 닿지 않으면 닿을 만큼만, 많아야 <paramref name="most"/>(몸 좌표)까지 골반을 <paramref name="dip"/>보다 더 낮춘다.</summary>
    private static HeroBlend.Stride Reach(HeroMesh mesh, int cell, Vector2 slide, int side, float dip, float most)
    {
        for (float sink = 0f; ; sink++)
        {
            var stay = mesh.Stay(cell, slide, side, dip + sink);
            if (sink >= most || stay.Right.Z + stay.Left.Z <= 0f) return stay with { Dip = dip + sink };
        }
    }

    /// <summary>다른 장에서 걸음으로 들어오거나 걷다가 방향을 틀 때, 이미 디디고 있는 발은 뗄 때까지 땅의 제자리에 남긴다. 걸음의 그 발은 땅에서 멎어 있으므로 처음 벌어진 만큼만 계속 옮기면 된다. 다리가 닿지 않으면 닿을 만큼만 골반을 낮춘다.</summary>
    private Shot Keep(HeroMesh mesh, Shot shot, Vector2 pos)
    {
        bool entered = !_walked || _faced != shot.Face;
        var feet = shot.Feet;
        float dip = feet.Dip;
        for (int side = 0; side < 2; side++)
        {
            int bit = 1 << side;
            bool rests = mesh.Rests(shot.Cell, side);
            if (entered && rests && (_rests & bit) != 0)
            {
                _keep[side] = OnBody(mesh, _sole[side] - pos, shot.Face) - Under(mesh, shot, side);
                _kept |= bit;
            }
            else if (entered || !rests) _kept &= ~bit;
            if ((_kept & bit) == 0 || _keep[side].LengthSquared() is < .01f or > Apart * Apart) continue;
            var own = side == 0 ? feet.Right : feet.Left;
            var stay = Reach(mesh, shot.Cell, -new Vector2(own.X, own.Y) - _keep[side], side, dip, 3f);
            feet = feet with { Dip = MathF.Max(feet.Dip, stay.Dip) };
            feet = side == 0 ? feet with { Right = stay.Right + Vector3.UnitZ * own.Z } : feet with { Left = stay.Left + Vector3.UnitZ * own.Z };
        }
        return shot with { Feet = feet };
    }

    /// <summary>시전하거나 채널하는 몸의 장. 걷기와 서기에 얹을 것이 없으면 -1.</summary>
    private int Upper(HeroMesh mesh, HeroMesh.Motion motion, int frame, HeroCast.Shot? cast, string? last, float dt)
    {
        if (motion.Name == "channel")
        {
            _channel = last == "channel" ? _channel + dt : last is null ? float.MaxValue : 0f;
            _closing = false;
            if (mesh.Find("channel_on") is { } on && _channel < on.Step * on.Frames) return on.First + (int)(_channel / on.Step);
            return Pick(motion, frame);
        }
        if (last == "channel") (_closing, _channel) = (true, 0f);
        else _channel += dt;
        bool casts = motion.Name == "cast", closes = cast?.Motion == HeroCast.Closing;
        if (casts && closes && !_closing && last is null) (_closing, _channel) = (true, 0f);          // 멈추는 순간을 그리지 못했다
        if (cast is { } c && !closes && mesh.Find(c.Motion) is { } set)
        {
            _closing = false;
            if (_spun < 0f)
            {
                _fired = c.Motion;
                // 뛰던 상체는 앞으로 쏠린 채 지팡이를 든다
                _reins = last == "run" || last == "cast" && _reins;
                if (_reins && c.Frame == HeroCast.Raise && mesh.Find("rein") is { } rein) return rein.First;
                // 내지른 지팡이를 도로 당기거나 곧장 휘두르면 잇따라 쏘는 다음 발이다
                if (c.Frame is not (HeroCast.Swing or HeroCast.Draw or HeroCast.Coil)) _shots = c.Frame is >= HeroCast.Release and <= HeroCast.Brace ? _shots : 0;
                else if (_frame is >= HeroCast.Release and <= HeroCast.Brace) _shots++;
                else if (_frame is not (HeroCast.Swing or HeroCast.Draw or HeroCast.Coil)) _shots = 0;
                return HeroCast.Cell(mesh, set, c.Frame, _shots);
            }
            // 내지른 지팡이를 뻗은 채 몸을 틀면 지팡이가 둘레를 휩쓴다. 다리가 먼저 도는 첫 장에는 상체를 쏜 쪽에 남기고, 다음 장에 가슴 앞으로 당기고, 그다음은 세워 든다.
            // 등을 보이고 쏘던 자세도 거두는 동안에는 앞에서 보던 자세로 바꾸지 않는다
            // 90도 넘게 돌면 상체도 셋째 장부터는 버티지 못하고 다리를 따라 돈다. 그 전에 거두도록 한 박자 서두른다
            float beat = _turn == Turn.Stride && _count > 2 ? .5f * StrideStep : StrideStep;
            int stage = Math.Max(Math.Max(c.Frame, _stage), _spun < beat ? HeroCast.Brace : _spun < 2f * beat ? HeroCast.Return : HeroCast.Lower);
            _stage = stage;
            _linger = stage switch { <= HeroCast.Brace => Behind, HeroCast.Return => .5f, _ => _spun < 3f * StrideStep ? .3f : .12f };
            return Pick(_fired is null ? set : mesh.Find(_fired) ?? set, stage);
        }
        if (casts && !closes)
        {
            _closing = false;
            return Pick(motion, frame);
        }
        if (_closing && mesh.Find(HeroCast.Closing) is { } off)
        {
            // 판의 시전 클립이 더 길게 남아 있으면 짚은 장에 머문다
            int step = (int)(_channel / off.Step);
            // 지팡이를 세우는 장부터 상체도 다리를 따라 돈다. 내내 불 쏘던 쪽에 남기면 그 방향에서 안 보이는 얼굴과 어깨가 빠져 보인다
            _linger = step switch { 0 => Behind, 1 => .3f, _ => .12f };
            if (step < off.Frames || casts) return off.First + Math.Min(step, off.Frames - 1);
        }
        _closing = false;
        return casts ? Pick(motion, motion.Frames) : -1;

        static int Pick(HeroMesh.Motion m, int i) => m.First + Math.Clamp(i - 1, 0, m.Frames - 1);
    }

    private void Begin(HeroMesh mesh, string name, int dir, string? last, int before, float left, Vector2 pos)
    {
        _shown = (_shown % 8f + 8f) % 8f;                           // 돌던 중이면 0~8 을 벗어나 있을 수 있다
        float gap = ((dir - _shown) % 8f + 12f) % 8f - 4f;           // -4 이상 4 미만
        int count = (int)MathF.Round(MathF.Abs(gap));
        // 정반대로 돌 때는 등이 아니라 앞을 보이며 돈다
        int way = count == 4 ? _shown > 4f ? 1 : -1 : MathF.Sign(gap);
        bool walks = name is "walk" or "run";
        var set = mesh.Find(name switch { "walk" => "turn_walk", "run" => "turn_run", _ => "pivot" });
        if (last is null || count < 2 || set is null)
        {
            Glancing(dir);
            return;
        }
        (_count, _way, _age) = (count, way, 0f);
        if (!walks)
        {
            // 짧은 주문은 지팡이를 내지르기 전에 돌아선다
            (_turn, _beat) = (Turn.Pivot, left > 0f ? MathF.Min(PivotStep, .7f * left / count) : PivotStep);
            _first = set.First + (way > 0 ? 0 : Pivots) + count switch { 2 => 0, 3 => 2, _ => 5 };
            return;
        }
        _ran = name == "run";
        // 걷던 장 여덟과 선 자세마다 디딘 발이 다르다. 돌다가 다시 돌면 디디고 있던 발로 버틴다
        int phase = _turn == Turn.Stride ? _side == 1 ? Still : 6
            : last is "walk" or "run" ? ((int)MathF.Round(_gait.At / 2f) % 8 + 8) % 8
            : last == "cast" && before is >= HeroCast.Release and <= HeroCast.Brace ? 1 : Still;
        (_turn, _beat, _first) = (Turn.Stride, StrideStep, set.First + (way > 0 ? 0 : set.Frames / 2) + 3 * phase);
        _side = mesh.Rests(_first, 1) ? 1 : 0;
        // 이미 디디고 있던 발이면 그 자리에서, 막 내려놓는 발이면 첫 장의 자리에서 돈다
        var sole = mesh.Sole(_first, _side);
        var spot = pos + mesh.OnFloor(new Vector3(sole.X, sole.Y, 0f), Yaw(_shown + way)).Ground;
        if ((_rests & 1 << _side) == 0 || OnBody(mesh, _sole[_side] - spot, 0f).Length() > Apart) _sole[_side] = spot;
    }

    private const int Pivots = 9, Still = 8, Out = 10;         // 한쪽으로 도는 장의 수, 선 자세에서 돌아서는 묶음의 번호, 원소가 없는 시전에서 주문이 나가는 장

    // 45도나, 구르기처럼 장이 없는 동작에서는 이웃한 두 방향의 가운데를 끊어 보인다
    private void Glancing(int dir)
    {
        float gap = ((dir - _shown) % 8f + 12f) % 8f - 4f;
        (_count, _way, _age) = ((int)MathF.Round(MathF.Abs(gap) * 2f), MathF.Sign(gap), 0f);
        _turn = _count < 2 ? Turn.None : Turn.Glance;
        if (_turn == Turn.None) _shown = dir;
    }

    private float Glanced()
    {
        float left = 1f - _age / (Glance + GlanceStep * _count);
        if (_turn != Turn.Glance || left <= 0f)
        {
            _turn = Turn.None;
            return _shown = _dir;
        }
        return _shown = _dir - _way * .5f * Math.Clamp((int)MathF.Ceiling(_count * left), 1, _count - 1);
    }

    private static float Yaw(float column) => MathF.PI * (1f + .25f * column);

    /// <summary>바닥에서 잰 거리(월드 px)를 그 각으로 선 몸에서 본 거리로 바꾼다.</summary>
    private static Vector2 OnBody(HeroMesh mesh, Vector2 moved, float face)
    {
        var (sin, cos) = MathF.SinCos(face);
        return new Vector2(moved.X * cos + 2f * moved.Y * sin, moved.X * sin - 2f * moved.Y * cos) / mesh.Size;
    }
}
