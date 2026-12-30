namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 서고 걷고 뛰는 3D 주인공이 이번에 보일 장. 장과 장 사이를 섞지 않고 만들어 둔 자세를 차례로 끊어 보인다(2026-12-30 사용자 "보간쓰지말고 모션를 개선").
/// 나설 때·멈출 때·걷기와 달리기를 바꿀 때는 그 몸짓을 담은 장(<c>tools/HeroModel/moves.py</c> 의 <c>walk_on</c>·<c>run_off</c> 들)을 끼운다.
/// 판의 시계와 이동은 바꾸지 않는다. 메시에 그 장이 없으면 원래 동작을 그대로 보인다.
/// </summary>
public struct HeroGait
{
    /// <summary>멈추는 장이 나뉜 걸음의 수. 걷던 장마다 따로 있다.</summary>
    public const int Phases = 16;
    /// <summary>나서는 첫 장이 놓이는 걸음의 시계(0부터 센 장). <see cref="HeroBlend.WalkFrom"/>·<see cref="HeroBlend.RunFrom"/>이 이 장 안에 있다.</summary>
    public const int First = 1;
    /// <summary>걷기와 달리기를 바꿀 때 사이 걸음을 보이는 장 수.</summary>
    public const int ShiftToRun = 3, ShiftToWalk = 2;

    /// <param name="Cell">보일 장.</param>
    /// <param name="Next">그 장이 끝나면 올 장. 디딘 발과 망토가 여기까지 <paramref name="Part"/>만큼 간다.</param>
    /// <param name="Walks">발밑의 땅이 움직이는가. 멈춘 뒤의 장은 발을 옮기지 않는다.</param>
    /// <param name="At">보인 걸음의 시계(장). 돌아선 뒤에는 판의 시계와 다르다.</param>
    public readonly record struct Shot(int Cell, int Next, float Part, bool Walks, float At = 0f);

    private string? _last;          // 지난번에 보인 동작
    private float _at;              // 그때의 걸음 시계(장)
    private int _start, _left;      // 갈아 끼운 첫 장의 번호와 남은 장
    private string? _set;           // 갈아 끼운 묶음
    private float _age;             // 멈춘 뒤로 지난 시간
    private int _step;              // 멈추는 장 가운데 보인 것
    private float _shift;           // 판의 시계에 더할 장. 돌아서며 디딘 발이 있던 자리에서 걸음을 잇고, 땅을 더 가는 쪽으로는 걸음을 앞당긴다
    private float _clock;           // 지난번에 받은 판의 시계

    /// <summary>다른 동작을 보였다. 거기서 돌아올 때는 나서거나 멈추는 장을 끼우지 않는다.</summary>
    public void Clear() => this = default;

    /// <summary>마지막으로 보인 걸음의 시계(장).</summary>
    public readonly float At => _at;
    /// <summary>멈추는 장을 아직 보이는 중인가.</summary>
    public readonly bool Settling => _last == "idle" && _set is not null;

    /// <summary>멈추는 장 가운데 몇째를 보이는 중인가(0부터). 아니면 -1.</summary>
    public readonly int Halting => Settling ? _step : -1;

    /// <summary>주문을 쏘고 걸어 나간다. 앞발에 몸이 실려 있으면 그 발이 막 디딘 걸음부터 잇고, 서 있었으면 나서는 장부터 보인다.</summary>
    public void Leave(string motion, float at, bool lunged)
    {
        this = default;
        (_shift, _clock, _last) = (First + .4f - at, at, lunged ? motion : "idle");
        // 앞무릎을 굽힌 채 첫발을 민다
        if (lunged) (_set, _start, _left) = (motion == "run" ? "push_run" : "push_walk", First, 2);
    }

    /// <summary>돌아선 몸이 새 쪽을 보고 걷기 시작한다. 디딘 발이 그 자리에 있을 걸음부터 잇고, 첫 장은 몸을 밀어내는 자세로 보인다.</summary>
    /// <param name="side">디딘 발(0 오른발, 1 왼발).</param>
    /// <param name="ahead">그 발이 몸보다 앞선 거리(몸 좌표).</param>
    /// <param name="extra">걸음에 더할 보폭과 그 속도(<see cref="HeroBlend.Plant(HeroMesh.Motion, float, Vector2, float)"/>).</param>
    public void Land(HeroMesh mesh, HeroMesh.Motion motion, float at, int side, float ahead, Vector2 extra = default, float speed = 0f)
    {
        int best = -1;
        float gap = float.MaxValue, y = 0f;
        for (int i = 0; i < motion.Frames; i++)
        {
            if (!mesh.Rests(motion.First + i, side)) continue;
            float along = Along(i), off = MathF.Abs(along - ahead);
            if (off < gap) (best, gap, y) = (i, off, along);
        }
        this = default;
        (_last, _at, _clock) = (motion.Name, at, at);
        if (best < 0) return;
        float step = y - Along((best + 1) % motion.Frames);
        _shift = best + (step > 1e-3f ? Math.Clamp((y - ahead) / step, 0f, .9f) : 0f) - at;
        _at = at + _shift;
        (_set, _start, _left) = motion.Name == "run" ? ("push_run", best, 2) : ("push_walk", best, 2);

        float Along(int i)
        {
            var stride = HeroBlend.Plant(motion, i, extra, speed);
            return mesh.Sole(motion.First + i, side).Y + (side == 0 ? stride.Right : stride.Left).Y;
        }
    }

    /// <summary>돌아서다가 멈췄다. 디딘 발이 그 자리에 있을 걸음에서 멈추는 장을 고른다.</summary>
    /// <param name="side">디딘 발(0 오른발, 1 왼발).</param>
    /// <param name="ahead">그 발이 몸보다 앞선 거리(몸 좌표).</param>
    public void Halt(HeroMesh mesh, HeroMesh.Motion motion, int side, float ahead)
    {
        Land(mesh, motion, 0f, side, ahead);
        // 뛰다 멈추는 장은 두 발을 앞뒤로 벌려 버틴다. 앞에 있는 발이면 그 발로 버티고, 뒤에 있는 발이면 뒤에 남긴다
        if (motion.Name == "run") _at = (side == 1 ? 0f : Phases / 2f) + (ahead > 0f ? 0f : Phases / 4f);
    }

    /// <param name="at">걸음의 시계를 장으로 바꾼 값(소수). 서 있으면 보일 장의 번호(0부터).</param>
    /// <param name="cadence">걸음을 판의 시계보다 빨리 옮기는 배율(<see cref="HeroBlend.Cadence"/>).</param>
    public Shot Show(HeroMesh mesh, HeroMesh.Motion motion, float at, float dt, float cadence = 1f)
    {
        var last = _last;
        float was = _at;
        if (motion.Name == "idle")
        {
            (_last, _at, _shift) = (motion.Name, at, 0f);
            return Stand(mesh, motion, last, was, at, dt);
        }
        if (last is "walk" or "run") _shift += (cadence - 1f) * Math.Clamp(MathF.IEEERemainder(at - _clock, motion.Frames), 0f, 4f);
        _clock = at;
        at += _shift;
        (_last, _at) = (motion.Name, at);

        int whole = (int)MathF.Floor(at);
        if (last is null) _set = null;
        else if (last != motion.Name)
        {
            bool shift = last != "idle";
            _set = shift ? "jog" : motion.Name == "run" ? "run_on" : "walk_on";
            (_start, _left) = shift ? (whole, motion.Name == "run" ? ShiftToRun : ShiftToWalk) : (First, mesh.Find(_set)?.Frames ?? 0);
        }
        if (_set is not null && Wrap(whole - _start, motion.Frames) >= _left) _set = null;
        int from = _start, left = _left;
        var set = _set is null ? null : mesh.Find(_set);
        if (set is null) _set = null;
        return new(Pose(whole), Pose(whole + 1), at - whole, true, at);

        int Pose(int i)
        {
            int ahead = Wrap(i - from, motion.Frames);
            if (set is null || ahead >= left) return motion.First + Wrap(i, motion.Frames);
            return set.First + (set.Frames == motion.Frames ? Wrap(i, set.Frames) : ahead);      // 걸음마다 한 장씩 있는 묶음은 위상으로 고른다
        }
    }

    private Shot Stand(HeroMesh mesh, HeroMesh.Motion idle, string? last, float was, float at, float dt)
    {
        int still = idle.First + Wrap((int)at, idle.Frames);
        if (last is "walk" or "run")
        {
            _set = last == "run" ? "run_off" : "walk_off";
            _start = Wrap((int)MathF.Round(was), Phases);
            _age = 0f;
        }
        else _age += dt;
        if (_set is null || mesh.Find(_set) is not { } set || set.Step <= 0f)
        {
            _set = null;
            return new(still, still, 0f, false);
        }
        int steps = set.Frames / Phases, step = (int)(_age / set.Step);
        if (step >= steps)
        {
            _set = null;
            return new(still, still, 0f, false);
        }
        _step = step;
        int cell = set.First + _start * steps + step;
        return new(cell, step + 1 < steps ? cell + 1 : still, _age / set.Step - step, false);
    }

    private static int Wrap(int i, int n) => (i % n + n) % n;
}
