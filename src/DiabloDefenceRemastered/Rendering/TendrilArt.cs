using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 아르켄의 등에서 자란 네 갈래 촉수(3D 관, 2026-12-23). 평소에는 등 뒤에서 꿈틀거리고, 위쪽 가지가 그대로 뻗어 나가 채찍처럼 휘두르며 아래쪽 가지는 독을 뿜는다.
/// 자세는 마디의 방향으로 다룬다. 두 자세를 섞어도 길이가 늘어지지 않고, 끝으로 갈수록 늦게 따라와 관성이 남는다.
/// </summary>
internal sealed partial class TendrilArt : IDisposable
{
    private const int Links = 64;
    private const float Up = .8660254f, Windup = .92f, Wither = 1.1f, Writhing = 2.3f;

    private sealed class Arm
    {
        public readonly Vector3[] Link = new Vector3[Links + 1];
        public Vector3 Root;
        public float Ember;
    }

    // 왕의 왼쪽 위, 오른쪽 위, 왼쪽 아래, 오른쪽 아래. 눈이 박힌 어깨는 왼쪽이라 눈이 터지면 0번이 끊어진다.
    private readonly Arm[] _arms = [new(), new(), new(), new()];
    private readonly TentacleMesh _body = new(), _shade = new();
    private readonly List<(Vector2 Tip, float Size, float Alpha)> _drops = new(2);
    private Vector2 _foot, _speed, _facing;
    private float _clock, _beat, _seen = -10f, _alpha, _presence;

    public void Clear()
    {
        _growth.Clear();
        _body.Clear();
        _shade.Clear();
        _drops.Clear();
    }

    /// <summary>휘두르는 촉수가 화면에서 바닥 위로 뜬 높이(px). 어깨에서 내려와 낮게 깔리고, 솟은 마루가 끝으로 달려간다.</summary>
    internal static float Lift(float u, float time)
    {
        float swing = Math.Clamp(time / Tendril.Sweep, 0f, 1f), root = (1 - u) * (1 - u) * (1 - u);
        float hump = (u - .1f - swing) / .22f;
        return 98f * root + float.Lerp(40f, 15f, Smooth(swing)) * (1 - root) + 24f * MathF.Sin(MathF.PI * swing) * MathF.Exp(-hump * hump);
    }

    /// <summary>유닛을 그리기 전에 이번 프레임의 자세를 만든다. 바닥 그림자와 높이·법선 패스가 이 모습을 쓴다.</summary>
    public void AddKing(WorldFrame f, RoyalHall? hall, float interpolation, CueEvent? phase)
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
            Pose(f, null, dt, 1f - Smooth(dead / Wither), dead);
            return;
        }

        var foot = Vector2.Lerp(king.PrevPos, king.Pos, interpolation);
        var moved = foot - _foot;
        bool cut = dt is <= 0f or > .25f || now - _seen > .25f || moved.Length() > 90f;
        _speed = cut ? Vector2.Zero : Vector2.Lerp(_speed, moved / MathF.Max(dt, 1e-3f), 1 - MathF.Exp(-dt * 11f));
        if (dt == 0f) cut = false;
        _foot = foot;
        _facing = MathX.NormalizeOr(king.Facing, Vector2.UnitY);
        _seen = now;
        _presence = hall?.Growth ?? (king.PhaseIdx > 0 ? 1f : 0f);
        _beat = MathF.Max(0f, hall?.PhaseAge ?? now);
        _alpha = king.Visual.AlphaMul * (f.Fog ? FogMath.EnemyAlpha(f.World, king, f.StageTick, f.HeroDraw, foot) : 1f);
        if (king.TendrilBroken) Severed(king, (f.World.Tick - king.SeverTick + interpolation) * World.Dt);
        if (_presence <= .02f || _alpha <= 0f || !f.View.Inflate(360).Contains(foot)) return;
        f.ShortLights.Add(new PointLight(foot, 114f, new Rgb(255, 75, 60), _alpha * _presence * .62f, 100f));
        int phaseTick = phase is { } cue && cue.Source == king.Id ? cue.Tick : -1;
        var motion = CryptCombatArt.Sample(king, BossWarningArt.Current(king, true), f.World.Tick - 1, phaseTick);
        Pose(f, king, cut ? 10f : dt, _presence, 0f, interpolation, OssuaryPose.MarkOffset(motion) * king.Def.Scale);
    }

    private void Pose(WorldFrame f, Enemy? king, float dt, float presence, float dead, float interpolation = 0f, Vector2 shoulder = default)
    {
        var origin = TentacleMesh.FromGround(_foot, 0);
        var front = Flat(_facing);
        var left = new Vector3(front.Y, -front.X, 0);
        float t = f.World.Tick * World.Dt + interpolation * World.Dt;
        float clench = king is null ? 0f : Clench(_beat);

        var pattern = king is null ? null : BossWarningArt.Current(king, includeRecovery: true);
        Tendril? lash = pattern is { Actions: [Tendril found] } && king!.Action.Stage <= 1 ? found : null;
        float windup = pattern?.Def.Telegraph?.Time ?? Windup;
        float time = lash is null ? -10f : king!.Action.T + interpolation * World.Dt - (king.Action.Stage == 0 ? windup : 0f);
        int striker = king is { TendrilBroken: true } ? 1 : 0;

        Span<Vector3> rest = stackalloc Vector3[Links + 1], next = stackalloc Vector3[Links + 1], path = stackalloc Vector3[Links + 1];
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
                ? Writhe(rest, spread, away, new(8, 84), new(108, 118), new(74, 30), 14f * side, seed, _clock, .82f * vigor, clench, 1f)
                : Writhe(rest, spread, away, new(66, -14), new(92, 24), new(98, 70), -12f * side, seed, _clock, .82f * vigor, clench, 1f);
            var root = new Vector3(0, 0, high ? 107 : 99) - front * (high ? 12 : 10) + left * (side * (high ? 11 : 13));
            // 자세가 낮아져도 발과 이동 속도는 고정하고 등에서 갈라지는 뿌리만 따라간다.
            root += TentacleMesh.FromGround(new Vector2(shoulder.X, 0), -shoulder.Y);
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
                root.Z *= 1f - .72f * limp;
            }
            else if (lash is not null && k == striker)
                Strike(f, king, lash, time, windup, t, rest, next, ref root, out stiff, out ember);
            else if (!high && pattern is { Def.Id: "venom", Def.Telegraph: { } tel, Actions: [Barrage a, Barrage b] })
                Spit(f, king, side > 0 ? a : b, side, tel.Time, t, spread, origin, rest, next, ref root, out venom);

            // 몸이 움직이면 끝은 제자리에 남으려 한다.
            var drag = new Vector3(-_speed.X, -2f * _speed.Y, 0) * (.30f / Links * (1f - stiff));
            for (int i = 1; i <= Links; i++)
            {
                float u = (float)i / Links;
                float follow = stiff >= 1f ? 1f : 1f - MathF.Exp(-dt / (.13f * (.2f + u) * (1f - stiff)));
                arm.Link[i] = Bend(arm.Link[i], rest[i] + drag * u, follow);
            }
            float settle = 1f - MathF.Exp(-dt / .05f);
            arm.Root = Vector3.Lerp(arm.Root, root, settle);
            arm.Ember = float.Lerp(arm.Ember, ember, settle);

            float size = (high ? 1.08f + .34f * arm.Ember : .80f) * presence;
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
                path[i] = path[i - 1] + arm.Link[i] * presence;
                path[i].Z = Over(path[i].Z, TentacleMesh.Radius(shape, (float)i / count) * size * .9f);
            }
            var limb = path[..(count + 1)];
            var belly = Vector3.Normalize(front * .35f - Vector3.UnitZ * .8f + spread * .45f);
            float roll = (1.2f * MathF.Sin(_clock * .9f + seed) + .5f * clench) * (1f - stiff) + .8f * stiff;
            // 휘두를 때는 두 배 가까이 늘어난다. 살결이 헤엄치지 않도록 늘어나기 전의 길이에 붙인다.
            Flesh(_body, limb, belly, roll, new(size, full * count / Links, seed, _alpha, shape, .45f + .55f * arm.Ember, venom), _clock, clench);
            Shade(limb, shape, size, _alpha);

            if (venom > 0f)
            {
                var tip = path[count];
                _drops.Add((TentacleMesh.OnScreen(tip), 12f * venom, _alpha * venom));
            }
        }
    }

    /// <summary>치켜들어 감았다가 예고한 첫 변으로 풀어 내고, 뿌리부터 돌려 채찍처럼 휩쓴 뒤 끌어들인다.</summary>
    private void Strike(WorldFrame f, Enemy king, Tendril lash, float time, float windup, float clock,
        Span<Vector3> rest, Span<Vector3> strike, ref Vector3 root, out float stiff, out float ember)
    {
        var aim = MathX.NormalizeOr(king.Action.Dir, Vector2.UnitY);
        var socket = RoyalEye.Socket(king.Facing) * king.Def.Scale;
        if (king.TendrilBroken) socket.X = -socket.X;
        var shoulder = new Vector2(socket.X + 6 * MathF.Sign(socket.X), -2);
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
                spot += shoulder * ((1 - u) * (1 - u) * (1 - u));
                var point = TentacleMesh.FromGround(spot, MathF.Max(6f, Lift(u, swept) + 11f * loose * MathF.Sin(9.5f * u - 10f * clock + 1f)));
                if (i == 0) root = Vector3.Lerp(root, point, raise * (1f - Smooth(back / .36f)));
                else strike[i] = point - previous;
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
        f.ShortLights.Add(new PointLight(ground[last], 98f, new Rgb(255, 58, 33), _alpha * 1.35f, Lift(1f, time)));
        f.ShortLights.Add(new PointLight(ground[last / 2], 82f, new Rgb(252, 77, 48), _alpha * .82f, Lift(.5f, time) + 8));
    }

    /// <summary>아래쪽 가지가 고개를 치켜들고 독주머니를 부풀렸다가, 부채꼴의 가운데 탄이 실제로 출발하는 자리와 높이까지 내뻗는다.</summary>
    private void Spit(WorldFrame f, Enemy king, Barrage fan, float side, float windup, float clock, Vector3 spread, Vector3 origin,
        Span<Vector3> rest, Span<Vector3> reach, ref Vector3 root, out float venom)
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
        const float flight = .46f, length = 150f, size = 1.12f;
        var socket = RoyalEye.Socket(e.SeverFacing) * e.Def.Scale;
        float side = MathF.Sign(socket.X), fall = Math.Min(1f, age / flight), hop = Math.Clamp((age - flight) / .2f, 0f, 1f);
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
        foreach (var (tip, size, alpha) in _drops)
        {
            BatchX.Centered(batch, prim.Light, tip, new Vector2(size * 3f), new Color(175, 205, 44) * (.45f * alpha));
            BatchX.Centered(batch, prim.Light, tip - new Vector2(size * .12f), new Vector2(size * .52f), new Color(235, 244, 120) * alpha);
        }
    }

    // ── 공통 ─────────────────────────────────────────────────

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
            float u = (float)i / (path.Length - 1), sac = (u - .94f) / .045f, squeeze = (u - .3f) / .16f;
            // 근육이 부푼 자리가 뿌리에서 끝으로 밀려간다.
            swell[i] = 1f + .06f * MathF.Sin(13f * u - 3.1f * time - look.Seed) + .045f * MathF.Sin(29f * u + 3f * look.Seed)
                + .20f * clench * MathF.Exp(-squeeze * squeeze) + 2.4f * look.Venom * MathF.Exp(-sac * sac);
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
        _body.Dispose();
        _shade.Dispose();
        _skin?.Dispose();
        _standing?.Dispose();
        _fx?.Dispose();
        _plain?.Dispose();
    }
}
