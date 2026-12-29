using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Loading;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 아르켄의 등에서 자란 네 갈래 촉수(3D 관, 2026-12-23). 평소에는 등 뒤에서 꿈틀거리고, 위쪽 가지가 그대로 뻗어 나가 채찍처럼 휘두르며 아래쪽 가지는 독을 뿜는다.
/// 자세는 마디의 방향으로 다룬다. 두 자세를 섞어도 길이가 늘어지지 않고, 끝으로 갈수록 늦게 따라와 관성이 남는다.
/// 뿌리는 방금 그린 몸 그림의 혹(<see cref="SpriteRig"/>)에 붙고, 살색도 그 그림에서 뽑은 색을 쓴다.
/// </summary>
internal sealed partial class TendrilArt : IDisposable
{
    private const int Links = 64;
    private const float Up = .8660254f, Windup = .92f, Wither = 1.1f, Writhing = 2.3f;
    /// <summary>평소의 꿈틀거림을 한 장으로 붙드는 시간. 손으로 그린 몸(초당 5~20장) 옆에서 3D만 매끈하게 흐르면 따로 논다.</summary>
    private const float Hold = 1f / 12f;

    private sealed class Arm
    {
        /// <summary>관성을 계산하는 마디와, 몸 그림의 박자에 맞춰 붙들어 둔 마디.</summary>
        public readonly Vector3[] Link = new Vector3[Links + 1], Shown = new Vector3[Links + 1];
        public Vector3 Root;
        public float Ember, Clock;
    }

    private readonly record struct Next(Enemy? King, float Dt, bool Cut, float Presence, float Dead, float Interpolation);

    // 혹에서 왼쪽 위, 오른쪽 위, 왼쪽 아래, 오른쪽 아래로 벌어진다. 혹에 박힌 눈이 터지면 0번이 끊어진다.
    private readonly Arm[] _arms = [new(), new(), new(), new()];
    private readonly TentacleMesh _body = new(), _shade = new();
    private readonly List<(Vector2 Tip, float Size, float Alpha)> _drops = new(2);
    private Vector2 _foot, _speed, _socket;
    private int _column, _cell = -1;
    private Next? _next;
    private bool _attached;
    private float _clock, _beat, _seen = -10f, _alpha, _presence, _held, _open, _life = 1f;

    /// <summary>눈이 터지기 직전의 혹 자리(발에서 잰 px). 끊어진 도막과 피가 여기서 나온다.</summary>
    public Vector2 Sever { get; private set; }

    public void Clear()
    {
        _growth.Clear();
        _roots.Clear();
        _body.Clear();
        _drops.Clear();
        // 바닥 그늘은 몸보다 먼저 깔리므로 앞 프레임의 모습을 쓴다. 몸을 그리지 않았으면 그늘도 없다.
        if (!_attached) _shade.Clear();
        _attached = false;
        _next = null;
        _glow = Vector3.Zero;
        Status = default;
    }

    /// <summary>휘두르는 촉수가 화면에서 바닥 위로 뜬 높이(px). 어깨에서 내려와 낮게 깔리고, 솟은 마루가 끝으로 달려간다.</summary>
    internal static float Lift(float u, float time)
    {
        float swing = Math.Clamp(time / Tendril.Sweep, 0f, 1f), root = (1 - u) * (1 - u) * (1 - u);
        float hump = (u - .1f - swing) / .22f;
        return 98f * root + float.Lerp(40f, 15f, Smooth(swing)) * (1 - root) + 24f * MathF.Sin(MathF.PI * swing) * MathF.Exp(-hump * hump);
    }

    /// <summary>유닛을 그리기 전에 왕의 상태를 읽어 둔다. 자세는 몸 그림의 칸이 정해진 뒤 <see cref="Attach"/> 가 만든다.</summary>
    public void AddKing(WorldFrame f, RoyalHall? hall, float interpolation)
    {
        float now = (f.StageTick + interpolation) * World.Dt, dt = now - _clock;
        _clock = now;
        Enemy? king = null;
        foreach (var e in f.World.Enemies.Items)
            if (e.IsAlive && e.Def.Id == "skeleton_king") { king = e; break; }

        if (king is null)
        {
            // 쓰러진 자리에서 힘이 풀려 늘어지다가 말라붙는다.
            float dead = now - _seen;
            if (dead is < 0f or >= Wither || _presence <= 0f || _alpha <= 0f) return;
            _next = new(null, dt, false, _presence * (1f - Smooth(dead / Wither)), dead, interpolation);
            return;
        }

        var foot = Vector2.Lerp(king.PrevPos, king.Pos, interpolation);
        var moved = foot - _foot;
        bool cut = dt is <= 0f or > .25f || now - _seen > .25f || moved.Length() > 90f;
        _speed = cut ? Vector2.Zero : Vector2.Lerp(_speed, moved / MathF.Max(dt, 1e-3f), 1 - MathF.Exp(-dt * 11f));
        if (dt == 0f) cut = false;
        _foot = foot;
        _seen = now;
        _presence = hall?.Growth ?? (king.PhaseIdx > 0 ? 1f : 0f);
        _beat = MathF.Max(0f, hall?.Time ?? now);
        _alpha = king.Visual.AlphaMul * (f.Fog ? FogMath.EnemyAlpha(f.World, king, f.StageTick, f.HeroDraw, foot) : 1f);
        _next = new(king, cut ? 10f : dt, cut, _presence, 0f, interpolation);
        if (_presence <= .02f || _alpha <= 0f || !f.View.Inflate(360).Contains(foot)) return;
        // 혹과 촉수 높이에 뜬 빛. 짙은 빨강이면 가까운 3D만 물들어 몸 그림과 색이 갈린다.
        f.ShortLights.Add(new PointLight(foot, 114f, new Rgb(255, 142, 116), _alpha * _presence * .52f, 100f));
    }

    /// <summary>방금 고른 몸 그림의 칸에서 혹을 찾아 촉수를 붙인다. 혹의 자리(월드 px)를 돌려준다.</summary>
    /// <param name="anchor">그 그림의 발 자리.</param>
    /// <param name="life">적의 최소 밝기를 받는 정도. 쓰러지면 시체와 함께 빠진다.</param>
    public Vector2 Attach(WorldFrame f, ArtServices art, SpriteSetDef set, string variant, Vector2 facing, Vector2 anchor, float scale,
        Texture2D texture, RectI src, Rgb tint, float life = 1f)
    {
        if (_rig is null || !_rig.TryFind(art, set, variant, texture, src, out var socket))
            socket = new(RoyalEye.Socket(facing), FacingMath.ToColumn(facing, 8), -1);
        var at = anchor + socket.Point * scale;
        if (_next is not { } next) return at;
        _next = null;
        _attached = true;
        _shade.Clear();
        _tint = new Vector3(tint.R, tint.G, tint.B) / 255f;
        _life = life;
        _socket = at - _foot;
        _column = socket.Column;
        _open += ((next.King is { TendrilExposed: true } ? 1f : 0f) - _open) * (1f - MathF.Exp(-next.Dt / .06f));
        bool turned = socket.Cell != _cell;
        _cell = socket.Cell;
        if (next.King is { TendrilBroken: true } king)
            Severed(king, (f.World.Tick - king.SeverTick + next.Interpolation) * World.Dt);
        else if (next.King is not null)
            Sever = _socket;
        if (next.Presence > .02f && _alpha > 0f && f.View.Inflate(360).Contains(_foot)) Pose(f, next, turned);
        return at;
    }

    private void Pose(WorldFrame f, in Next next, bool turned)
    {
        var (king, dt, cut, presence, dead, interpolation) = next;
        var origin = TentacleMesh.FromGround(_foot, 0);
        var (sideways, ahead) = MathF.SinCos(_column * MathF.PI / 4f);
        var front = new Vector3(-sideways, ahead, 0);
        var left = new Vector3(front.Y, -front.X, 0);
        // 혹이 등을 보이는 방향에서만 몸 앞에서 자라고, 나머지는 혹의 윤곽 뒤에서 솟는다.
        float depth = _column is >= 3 and <= 5 ? 11f : -11f;

        // 몸이 다음 장으로 넘어가는 순간과 초당 열두 번만 새 자세를 보인다. 휘두르는 가지는 피할 수 있도록 매끈하게 둔다.
        _held += dt;
        bool step = cut || turned || _held >= Hold;
        if (step) _held = turned || cut ? 0f : _held % Hold;
        float t = f.World.Tick * World.Dt + interpolation * World.Dt;
        float clench = king is null ? 0f : Clench(_beat);

        var pattern = king is null ? null : BossWarningArt.Current(king, includeRecovery: true);
        Tendril? lash = pattern is { Actions: [Tendril found] } && king!.Action.Stage <= 1 ? found : null;
        float windup = pattern?.Def.Telegraph?.Time ?? Windup;
        float time = lash is null ? -10f : king!.Action.T + interpolation * World.Dt - (king.Action.Stage == 0 ? windup : 0f);
        int striker = king is { TendrilBroken: true } ? 1 : 0;

        Span<Vector3> rest = stackalloc Vector3[Links + 1], reach = stackalloc Vector3[Links + 1], path = stackalloc Vector3[Links + 1];
        for (int k = 0; k < 4; k++)
        {
            var arm = _arms[k];
            bool high = k < 2;
            float side = k % 2 == 0 ? 1f : -1f, seed = k * 2.3f + .7f;
            // 몸 뒤쪽 좌우로 벌어진다. 옆을 볼 때 한 가닥이 몸을 가리지 않도록 등 쪽으로 기울인다.
            var spread = Vector3.Normalize(left * side - front * (high ? .74f : .62f));
            var away = Vector3.Normalize(Vector3.Cross(spread, Vector3.UnitZ));
            float vigor = lash is not null || pattern is { Def.Id: "venom" } ? 1.35f : 1f;
            float full = high
                ? Writhe(rest, spread, away, new(6, 66), new(84, 94), new(60, 26), 12f * side, seed, _clock, .82f * vigor, clench, 1f)
                : Writhe(rest, spread, away, new(50, -8), new(74, 20), new(80, 58), -10f * side, seed, _clock, .82f * vigor, clench, 1f);
            // 혹 안에서 조금씩 벌어진 자리.
            var root = Rooted(_socket + left.X * new Vector2(side * 3f, 0) + new Vector2(0, high ? -3f : 3f), depth);
            float stiff = 0f, ember = 0f, venom = 0f;

            if (king is null)
            {
                float limp = Smooth(dead / .55f);
                for (int i = 1; i <= Links; i++)
                {
                    float u = (float)i / Links;
                    var fall = Vector3.Normalize(spread * (.75f + .3f * MathF.Sin(5f * u + seed)) - Vector3.UnitZ * MathF.Min(1.6f, 3f * u) + away * (.5f * MathF.Sin(7f * u + k)));
                    rest[i] = Bend(rest[i], fall * rest[i].Length(), limp);
                }
            }
            else if (lash is not null && k == striker)
            {
                root = Rooted(_socket, depth);
                Strike(f, king, lash, time, windup, t, depth, rest, reach, out stiff, out ember);
            }
            else if (!high && pattern is { Def.Id: "venom", Def.Telegraph: { } tel, Actions: [Barrage a, Barrage b] })
                Spit(f, king, side > 0 ? a : b, side, tel.Time, t, spread, origin, root, rest, reach, out venom);

            // 몸이 움직이거나 다음 장에서 어깨가 옮겨 가면 끝은 제자리에 남으려 한다.
            var jump = cut ? Vector3.Zero : (root - arm.Root) * (1f - stiff);
            if (jump.LengthSquared() > 40f * 40f) jump *= 40f / jump.Length();
            var drag = new Vector3(-_speed.X, -2f * _speed.Y, 0) * (.30f / Links * (1f - stiff));
            for (int i = 1; i <= Links; i++)
            {
                float u = (float)i / Links;
                float follow = stiff >= 1f ? 1f : 1f - MathF.Exp(-dt / (.13f * (.2f + u) * (1f - stiff)));
                arm.Link[i] = Bend(arm.Link[i] - jump * (1.2f * u / Links), rest[i] + drag * u, follow);
            }
            arm.Root = root;
            arm.Ember = float.Lerp(arm.Ember, ember, 1f - MathF.Exp(-dt / .05f));
            if (step || stiff > 0f || ember > 0f || venom > 0f)
            {
                arm.Link.CopyTo(arm.Shown, 0);
                arm.Clock = _clock;
            }

            // 평소에는 그림의 촉수만큼 가늘고, 휘두를 때만 판정 굵기까지 부푼다.
            float size = (high ? float.Lerp(.60f, 1.36f, arm.Ember) : float.Lerp(.50f, .74f, venom)) * presence;
            var shape = high ? TentacleMesh.Shape.Club : TentacleMesh.Shape.Tentacle;
            int count = Links;
            if (king is { TendrilBroken: true } && k == 0)
            {
                // 끊어진 자리에는 그루터기만 남아 움찔거린다.
                shape = TentacleMesh.Shape.Stump;
                count = 12;
            }
            path[0] = origin + arm.Root;
            for (int i = 1; i <= count; i++)
            {
                path[i] = path[i - 1] + arm.Shown[i] * presence;
                path[i].Z = Over(path[i].Z, TentacleMesh.Radius(shape, (float)i / count) * size * .9f);
            }
            var limb = path[..(count + 1)];
            var belly = Vector3.Normalize(front * .35f - Vector3.UnitZ * .8f + spread * .45f);
            float roll = (1.2f * MathF.Sin(arm.Clock * .9f + seed) + .5f * clench) * (1f - stiff) + .8f * stiff;
            // 휘두를 때는 두 배 가까이 늘어난다. 살결이 헤엄치지 않도록 늘어나기 전의 길이에 붙인다.
            Flesh(_body, limb, belly, roll, new(size, full * count / Links, seed, _alpha, shape, arm.Ember, venom), arm.Clock, clench);
            Shade(limb, shape, size, _alpha);

            if (venom > 0f)
            {
                var tip = path[count];
                _drops.Add((TentacleMesh.OnScreen(tip), 12f * venom, _alpha * venom));
            }
        }
    }

    /// <summary>치켜들어 감았다가 예고한 첫 변으로 풀어 내고, 뿌리부터 돌려 채찍처럼 휩쓴 뒤 끌어들인다.</summary>
    private void Strike(WorldFrame f, Enemy king, Tendril lash, float time, float windup, float clock, float depth,
        Span<Vector3> rest, Span<Vector3> strike, out float stiff, out float ember)
    {
        var aim = MathX.NormalizeOr(king.Action.Dir, Vector2.UnitY);
        // 바닥을 쓸더라도 뿌리는 그림의 혹에 남는다.
        var shoulder = new Vector2(_socket.X, .5f * depth);
        float raised = .5f * depth - _socket.Y - Lift(0f, 0f);
        float raise = Smooth((time + windup) / .44f), back = time - Tendril.Sweep - .06f;
        float hold = raise * (1f - Smooth(back / .36f));
        stiff = Math.Clamp(time < 0 ? 1f + time / .24f : 1f - back / .14f, 0f, 1f);
        ember = hold;

        // 첫 변 쪽으로 몸을 젖히며 끝을 말아 쥔다. 힘을 모으는 동안 떨린다.
        var from = Flat(new Vector2(aim.Y, -aim.X));
        var lean = Vector3.Normalize(from * .8f - Flat(aim) * .55f);
        float quiver = .05f * Smooth((time + .5f) / .3f);
        for (int i = 1; i <= Links; i++)
        {
            float u = (float)i / Links;
            float bend = -.35f + 1.5f * u + 4.3f * u * u * u + .16f * MathF.Sin(clock * 5f - 6f * u) * u + quiver * MathF.Sin(clock * 47f + 9f * u);
            var (sin, cos) = MathF.SinCos(bend);
            var coil = (Vector3.UnitZ * cos + lean * sin) * (245f / Links);
            rest[i] = Bend(rest[i], coil, raise * Smooth(1.5f * raise - .5f * u));
        }

        Span<Vector2> ground = stackalloc Vector2[Tendril.Segments + 1];
        float swept = Math.Clamp(time, 0f, Tendril.Sweep);
        int last = lash.Path(f.World.Nav, _foot, aim, swept, ground) - 1;
        // 멈춘 뒤에도 끝은 관성으로 조금 더 돌아간다.
        float over = .30f * MathF.Sin(MathF.PI * Math.Clamp((time - Tendril.Sweep) / .26f, 0f, 1f));
        var previous = Vector3.Zero;
        for (int i = 0; i <= Links; i++)
        {
            float u = (float)i / Links, at = u * Tendril.Segments;
            if (last >= 1 && at <= last)
            {
                int j = Math.Min((int)at, last - 1);
                var spot = Vector2.Lerp(ground[j], ground[j + 1], at - j) - _foot;
                var (sin, cos) = MathF.SinCos(over * u * u);
                spot = new(spot.X * cos - spot.Y * sin, spot.Y * cos + spot.X * sin);
                // 뻗은 몸에도 물결이 지나간다. 판정 굵기(반경 14) 안에서만 흔들려 닿는 자리는 그대로다.
                float loose = 4f * u * (1.04f - u);
                spot += MathX.NormalizeOr(new Vector2(-spot.Y, spot.X), Vector2.Zero) * (11f * loose * MathF.Sin(7.4f * u - 8f * clock));
                float near = (1 - u) * (1 - u) * (1 - u);
                spot += shoulder * near;
                var point = TentacleMesh.FromGround(spot, MathF.Max(6f, Lift(u, swept) + raised * near + 11f * loose * MathF.Sin(9.5f * u - 10f * clock + 1f)));
                if (i > 0) strike[i] = point - previous;
                previous = point;
            }
            else
            {
                // 벽에 막힌 나머지는 벽을 타고 말려 올라간다.
                float along = (at - Math.Max(last, 0)) / Tendril.Segments * lash.Reach, whole = (1f - Math.Max(last, 0) / (float)Tendril.Segments) * lash.Reach;
                var (sin, cos) = MathF.SinCos(1f + along / MathF.Max(17f, whole / 4.6f));
                var into = Flat(ground[Math.Max(last, 0)] - ground[Math.Max(last - 4, 0)]);
                strike[i] = (into * cos + Vector3.UnitZ * sin) * (lash.Reach / Links);
            }
        }
        for (int i = 1; i <= Links; i++)
        {
            float u = (float)i / Links;
            float unfurl = Smooth(1.45f * (time + .30f) / .30f - .45f * u), fold = Smooth(1.4f * back / .36f - .4f * u);
            rest[i] = Bend(rest[i], strike[i], unfurl * (1f - fold));
        }

        if (time < 0f || time > Tendril.Sweep || last < 1) return;
        f.ShortLights.Add(new PointLight(ground[last], 98f, new Rgb(255, 146, 120), _alpha * .60f, Lift(1f, time)));
        f.ShortLights.Add(new PointLight(ground[last / 2], 82f, new Rgb(252, 146, 120), _alpha * .34f, Lift(.5f, time) + 8));
    }

    /// <summary>아래쪽 가지가 고개를 치켜들고 독주머니를 부풀렸다가, 부채꼴의 가운데 탄이 실제로 출발하는 자리와 높이까지 내뻗는다.</summary>
    private void Spit(WorldFrame f, Enemy king, Barrage fan, float side, float windup, float clock, Vector3 spread, Vector3 origin, Vector3 root,
        Span<Vector3> rest, Span<Vector3> reach, out float venom)
    {
        venom = 0f;
        ref readonly var action = ref king.Action;
        var ctx = new EnemyCtx(f.World, king);
        if (!fan.Enabled(ctx)) return;
        float since = clock - action.BeginTick * World.Dt;
        float time = action.Stage == 0 ? since : windup + since;
        float open = action.Stage == 0 ? Math.Clamp(time / windup, 0f, 1f) : 1f - Math.Clamp(since / .16f, 0f, 1f);
        float weight = action.Stage == 0 ? Smooth(time / .55f) : 1f - Smooth((since - .12f) / .55f);
        float thrust = action.Stage == 0 ? Smooth((time - windup + .20f) / .20f) : 1f - .8f * Smooth(since / .22f);

        var dir = BossWarningArt.FanCenter(ctx, fan);
        var mouth = _foot + dir * king.Radius;
        var ahead = Flat(dir);
        var end = TentacleMesh.FromGround(mouth, 50f * RotAcidMotion.Projection) - origin;
        end += (-ahead * 46f + Vector3.UnitZ * 34f) * (1f - thrust);
        // 어깨 높이에서 크게 굽어 넘어간다. 뿌리와 입이 가까워도 관이 접히지 않는다.
        var c1 = root + spread * 78f + Vector3.UnitZ * (66f + 8f * MathF.Sin(clock * 6f + side));
        var c2 = end - ahead * 26f + Vector3.UnitZ * (74f - 16f * thrust);
        var previous = root;
        for (int i = 1; i <= Links; i++)
        {
            float u = (float)i / Links, v = 1 - u;
            var point = root * (v * v * v) + c1 * (3 * v * v * u) + c2 * (3 * v * u * u) + end * (u * u * u);
            reach[i] = point - previous;
            previous = point;
            rest[i] = Bend(rest[i], reach[i], weight);
        }
        if (action.Stage == 0) venom = open;
        f.ShortLights.Add(new PointLight(mouth, 82f, new Rgb(180, 203, 55), _alpha * open * .82f, 50f));
    }

    // 끊긴 순간의 자리에 떨어져 바닥에서 몸부림친다. 이동하는 왕을 따라가지 않는다.
    private void Severed(Enemy e, float age)
    {
        if (age >= Writhing) return;
        const int count = 44;
        const float flight = .46f, length = 118f, size = .84f;
        var socket = Sever;
        float side = socket.X < 0 ? -1f : 1f, fall = Math.Min(1f, age / flight), hop = Math.Clamp((age - flight) / .2f, 0f, 1f);
        float twitch = MathF.Exp(-age * 1.15f), dry = 1f - Smooth((age - Writhing + .6f) / .6f);
        var ground = e.SeverPos + new Vector2(socket.X + side * (6 + 62 * fall), 20 * fall);
        float height = -socket.Y * (1f - fall * fall) + 26f * hop * (1f - hop);
        Span<Vector3> path = stackalloc Vector3[count + 1];
        path[0] = Vector3.Zero;
        for (int i = 1; i <= count; i++)
        {
            float u = (float)i / count;
            float turn = side * (.4f + 2.2f * u + 2.6f * age * (1f - .5f * fall)) + twitch * (1.5f * MathF.Sin(age * 21f - 7f * u) + .7f * MathF.Sin(age * 34f - 13f * u));
            float lift = (1f - fall) * (.9f - 1.6f * u) + twitch * .75f * MathF.Max(0f, MathF.Sin(age * 17f - 8f * u));
            var (sin, cos) = MathF.SinCos(turn);
            path[i] = path[i - 1] + Vector3.Normalize(new Vector3(side * cos, sin, lift)) * (length / count);
        }
        var middle = path[count / 2] with { Z = 0 };
        var at = TentacleMesh.FromGround(ground, height);
        for (int i = 0; i <= count; i++)
        {
            path[i] += at - middle;
            path[i].Z = Over(path[i].Z, TentacleMesh.Radius(TentacleMesh.Shape.Piece, (float)i / count) * size * .9f);
        }
        Flesh(_body, path, -Vector3.UnitZ, age * 3f * twitch, new(size * dry, length, 4.1f, 1f, TentacleMesh.Shape.Piece), _clock, twitch * .5f);
        Shade(path, TentacleMesh.Shape.Piece, size * dry, 1f);
    }

    public void DrawVenom(SpriteBatch batch, Primitives prim)
    {
        // 쏘는 방향을 바닥에 긋지 않으므로 이 독주머니가 예고다. 어두운 방에서도 먼저 눈에 들어와야 한다.
        foreach (var (tip, size, alpha) in _drops)
        {
            BatchX.Centered(batch, prim.Light, tip, new Vector2(size * 6f), new Color(175, 205, 44) * (.55f * alpha));
            BatchX.Centered(batch, prim.Light, tip, new Vector2(size * 2.4f), new Color(190, 220, 52) * (.70f * alpha));
            BatchX.Centered(batch, prim.Light, tip - new Vector2(size * .12f), new Vector2(size * .80f), new Color(235, 244, 120) * alpha);
        }
    }

    // ── 공통 ─────────────────────────────────────────────────

    // 그림 속 한 점(발에서 잰 px)을 몸보다 depth 만큼 앞이나 뒤에 둔다. 화면에서는 그 점에 그대로 겹친다.
    private static Vector3 Rooted(Vector2 at, float depth) => new(at.X, depth, (.5f * depth - at.Y) / Up);

    /// <summary>
    /// 꿈틀거리는 가지의 마디(<paramref name="link"/>[1..])를 만든다. 면 위의 3차 곡선을 뼈대로 삼고, 뿌리에서 끝으로 지나가는 굽힘을 면 안과 면 바깥 두 방향으로 준다.
    /// 마디를 돌리기만 하므로 길이는 그대로다. 돌려주는 값은 다 자란 길이다.
    /// </summary>
    private static float Writhe(Span<Vector3> link, Vector3 along, Vector3 away, Vector2 a, Vector2 b, Vector2 tip, float bulge,
        float seed, float time, float vigor, float clench, float growth)
    {
        int last = link.Length - 1;
        float clock = time * (2.2f + .45f * MathF.Cos(seed * 2.4f)) + seed * 3.7f;
        // 힘이 들어갔다 풀리는 느린 변화. 늘 같은 세기로 흔들리면 기계처럼 보인다.
        float mood = vigor * (.74f + .26f * MathF.Sin(time * .47f + seed * 1.9f));
        float turn = -MathF.CopySign(1f, tip.X * (a.Y > 0 ? 1 : -1));
        float curl = 2.3f + 1.9f * MathF.Sin(.61f * clock + seed) + 1.3f * clench + 2.6f * (1f - growth);
        var previous = Vector2.Zero;
        float bulged = 0f, length = 0f;
        for (int i = 1; i <= last; i++)
        {
            float u = (float)i / last, v = 1 - u;
            var at = (3 * v * v * a + 3 * v * u * b + u * u * tip) * u;
            float swell = bulge * u * (2.1f * v * v + 4.5f * v * u + .95f * u * u);
            var flat = at - previous;
            float rise = swell - bulged;
            previous = at;
            bulged = swell;
            float span = MathF.Sqrt(flat.LengthSquared() + rise * rise);
            length += span;
            float ease = MathF.Min(1f, u * 5f) * (.22f + .78f * u), tail = MathF.Max(0f, (u - .64f) / .36f);
            float bend = mood * ease * (.66f * MathF.Sin(clock - 5.6f * u) + .28f * MathF.Sin(1.63f * clock - 10.5f * u + seed))
                + turn * (.8f * clench * u + curl * tail * (.45f + .55f * tail));
            float lean = mood * ease * (.52f * MathF.Sin(.83f * clock - 4.6f * u + 2f + seed) + .24f * MathF.Sin(1.9f * clock - 8.3f * u));
            var (sin, cos) = MathF.SinCos(bend);
            var step = along * (flat.X * cos - flat.Y * sin) + Vector3.UnitZ * (flat.X * sin + flat.Y * cos) + away * rise;
            link[i] = (step * MathF.Cos(lean) + away * (span * MathF.Sin(lean))) * (growth * (1f - .10f * clench));
        }
        return length;
    }

    private static void Flesh(TentacleMesh mesh, ReadOnlySpan<Vector3> path, Vector3 belly, float twist, in TentacleMesh.Look look, float time, float clench)
    {
        Span<float> swell = stackalloc float[path.Length];
        for (int i = 0; i < path.Length; i++)
        {
            float u = (float)i / (path.Length - 1), sac = (u - .94f) / .045f, squeeze = (u - .3f) / .16f, neck = u / .13f;
            // 근육이 부푼 자리가 뿌리에서 끝으로 밀려간다.
            swell[i] = 1f + .06f * MathF.Sin(13f * u - 3.1f * time - look.Seed) + .045f * MathF.Sin(29f * u + 3f * look.Seed)
                + .20f * clench * MathF.Exp(-squeeze * squeeze) + 2.4f * look.Venom * MathF.Exp(-sac * sac);
            // 휘두르느라 부풀어도 혹에 박힌 목은 그대로다.
            swell[i] *= 1f - .50f * look.Ember * MathF.Exp(-neck * neck);
        }
        mesh.Tube(path, swell, belly, twist, look);
    }

    // 몸 바로 아래에 부드러운 그늘을 깐다. 낮게 지나갈수록 짙고 또렷하다.
    private void Shade(ReadOnlySpan<Vector3> path, TentacleMesh.Shape shape, float size, float alpha)
    {
        Span<Vector3> floor = stackalloc Vector3[path.Length];
        Span<float> widths = stackalloc float[path.Length], dark = stackalloc float[path.Length];
        for (int i = 0; i < path.Length; i++)
        {
            float u = (float)i / (path.Length - 1), height = path[i].Z;
            floor[i] = path[i] with { Z = 1.5f };
            widths[i] = 2f + 1.5f * TentacleMesh.Radius(shape, u) * size + .09f * height;
            dark[i] = .62f * alpha * MathF.Exp(-height / 62f) * MathF.Min(1f, (1f - u) * 12f);
        }
        _shade.Shadow(floor, widths, dark);
    }

    /// <summary>왕묘의 심장 박동 네 번에 한 번, 저음(CreatureSounds의 TendrilPulse)과 함께 움츠린다.</summary>
    private static float Clench(float time)
    {
        const float interval = 4f * MathF.Tau / 4.5f;
        float since = time - MathF.Floor(time / interval) * interval;
        return Smooth(since / .17f) * MathF.Exp(-MathF.Max(0f, since - .17f) * 2.4f);
    }

    /// <summary>바닥 px 방향 → 3D 바닥면의 단위 방향.</summary>
    private static Vector3 Flat(Vector2 dir)
    {
        var v = new Vector3(dir.X, 2f * dir.Y, 0f);
        return v.LengthSquared() > 1e-8f ? Vector3.Normalize(v) : Vector3.UnitY;
    }

    // 마디 하나를 방향과 길이로 나눠 섞는다. 정반대로 꺾일 때는 위쪽으로 돌아간다.
    private static Vector3 Bend(Vector3 a, Vector3 b, float weight)
    {
        if (weight <= 0f) return a;
        float la = a.Length(), lb = b.Length();
        if (weight >= 1f || la < 1e-4f || lb < 1e-4f) return b;
        var dir = a / la * (1f - weight) + b / lb * weight;
        float size = dir.Length();
        if (size < .35f) { dir += Vector3.UnitZ * (.35f - size); size = dir.Length(); }
        return dir * (float.Lerp(la, lb, weight) / MathF.Max(size, 1e-3f));
    }

    // 아래 한계에 부드럽게 닿는 최댓값.
    private static float Over(float value, float floor)
    {
        float d = value - floor;
        return floor + .5f * (d + MathF.Sqrt(d * d + 6f));
    }

    private static float Lump(float x) => MathF.Sqrt(MathF.Max(0f, 1f - x * x));

    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    public void Dispose()
    {
        _growth.Dispose();
        _roots.Dispose();
        _body.Dispose();
        _shade.Dispose();
        _skin?.Dispose();
        _standing?.Dispose();
        _fx?.Dispose();
        _plain?.Dispose();
    }
}
