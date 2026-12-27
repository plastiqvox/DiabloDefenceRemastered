using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace DiabloDefenceRemastered.Rendering;

// 근접 공격 궤적. 바닥 좌표와 높이를 함께 보간해 광원과 잔광에 같은 경로를 쓴다.
internal sealed class GraveSweep : IDisposable
{
    private readonly LightningCastRibbon _ribbon = new(), _axe = new();
    private readonly KnightSlash _slash = new();
    internal KnightSlash Slash => _slash;
    /// <summary>문지기 기사의 칼이 지나온 자리.</summary>
    internal KnightTrail Knight { get; }
    private Texture2D? _edge, _smear, _warp;
    private VertexPositionColorTexture[] _bent = new VertexPositionColorTexture[1024];
    private int _bends;
    private BasicEffect? _bend;

    public GraveSweep() => Knight = new(this, _slash);

    public void Load(GraphicsDevice device, IAppLog log) => _slash.Load(device, log);

    public void Clear()
    {
        _ribbon.Clear();
        _axe.Clear();
        _slash.Clear();
        _bends = 0;
    }

    // 끝이 실제로 지난 길만 짧게 남긴다. 벽에 막혔다가 다시 나온 구간을 잔상으로 잇지 않는다.
    public void AddLash(GraphicsDevice device, WorldFrame frame, Enemy e, Vector2 origin, float alpha, float time, Tendril lash)
    {
        const float lifetime = .13f;
        if (time <= 0 || time >= Tendril.Sweep + lifetime) return;
        const int segments = 22;
        Span<Vector2> line = stackalloc Vector2[Tendril.Segments + 1];
        Span<Vector2> outer = stackalloc Vector2[segments + 1], inner = stackalloc Vector2[segments + 1];
        Span<float> heights = stackalloc float[segments + 1];
        float start = MathF.Max(0, time - lifetime), end = MathF.Min(time, Tendril.Sweep);
        int outerCount = 0, innerCount = 0;
        const int middle = Tendril.Segments * 3 / 5;
        for (int i = 0; i <= segments; i++)
        {
            float t = float.Lerp(start, end, (float)i / segments);
            int count = lash.Path(frame.World.Nav, origin, e.Action.Dir, t, line);
            heights[i] = TendrilArt.Lift(1f, t);
            if (count == line.Length) outer[outerCount++] = line[^1] - Vector2.UnitY * heights[i];
            else outerCount = 0;
            if (count > middle) inner[innerCount++] = line[middle] - Vector2.UnitY * TendrilArt.Lift(.6f, t);
            else innerCount = 0;
        }
        _edge ??= Edge(device);
        float power = alpha * (end - start) / lifetime;
        Stroke(outer[..outerCount], heights[^outerCount..], 1f);
        Stroke(inner[..innerCount], heights[^innerCount..], .66f);

        void Stroke(ReadOnlySpan<Vector2> trail, ReadOnlySpan<float> lifts, float weight)
        {
            if (trail.Length < 2) return;
            Span<float> widths = stackalloc float[trail.Length - 1];
            for (int i = 0; i < widths.Length; i++) widths[i] = 1 + 2.4f * i / widths.Length;
            _ribbon.Add(trail, widths, _edge, power * weight, e.Id.Key, origin.Y, widthScale: weight,
                groundPlane: true, tint: new Color(255, 110, 87), pointLifts: lifts, stretchTexture: true);
        }
    }

    public void Add(GraphicsDevice device, WorldFrame frame, Enemy e, Vector2 origin, float alpha, float interpolation, ChaseMelee? melee = null)
    {
        ref readonly var a = ref e.Action;
        bool grave = melee is null;
        if ((grave && a.Stage == Gravedigger.Dig) || e.Stunned || alpha <= 0f) return;
        float time = a.T + interpolation * World.Dt;
        bool heavy = melee is { Params.GrabEvery: > 0 };
        float since = melee is not null
            ? e.Anim.Time + interpolation * World.Dt * e.Anim.Rate - new EnemyCtx(frame.World, e).EventTime(ClipKind.Attack, melee.Params.EventFrame ?? 0)
            : time - Gravedigger.Windup(a);
        bool slam = grave && a.Stage == Gravedigger.Slam;
        bool returning = grave && a.Stage == Gravedigger.Return;
        float duration = melee?.SweepDuration ?? .32f;
        float phase = !grave ? Math.Clamp(.5f + since / duration, 0, 1)
            : slam ? Math.Clamp((since + .17f) / .17f, 0, 1) : Gravedigger.SwingPhase(a.Stage, time - Gravedigger.Delay(a));
        float fade = melee is not null ? Math.Clamp((duration * .5f + .08f - since) / .13f, 0f, 1f)
                   : slam ? 1f - Math.Clamp(since / .105f, 0f, 1f)
                          : 1f - Math.Clamp((since - .065f) / .113f, 0f, 1f);
        if (phase <= 0 || fade <= 0) return;
        float energy = alpha * fade * MathF.Min(phase * 3f, 1f);
        float speed = slam ? phase : MathF.Sin(phase * MathF.PI);
        var forward = !grave ? a.Dir : Vector2.Normalize(new Vector2(a.Dir.X, a.Dir.Y * 2f));
        var side = new Vector2(-forward.Y, forward.X);
        int dir = FacingMath.ToColumn(a.Dir, 8);
        // 두 해골의 남서 원화는 남동을 반전해 썼으므로 도끼도 반대쪽 손에서 출발한다.
        bool mirror = melee is not null && !heavy ? dir is 1 or 5 or 6 : dir > 4;
        if (mirror != (returning || heavy)) side = -side;
        float halfArc = melee?.HalfArc ?? 1.49f;
        float contact = e.Radius + frame.World.Hero.Radius;
        const int segments = 26;
        Span<Vector2> path = stackalloc Vector2[segments + 1];
        Span<float> heights = stackalloc float[segments + 1];
        Span<float> widths = stackalloc float[segments];
        int count = 0;
        for (int i = 0; i <= segments; i++)
        {
            float u = (float)i / segments;
            float t = phase - MathF.Min(phase, slam ? .75f : .65f) * (1 - u);
            float swing = (1 - 2 * t) * halfArc;
            float reach = melee is not null ? contact + melee.Params.Reach + melee.Params.HitSlack * MathF.Sin(t * MathF.PI)
                : slam ? 29f + 23f * t : 64f + 10f * MathF.Sin(t * MathF.PI);
            var ray = slam ? forward : forward * MathF.Cos(swing) + side * MathF.Sin(swing);
            var foot = origin + (grave ? new Vector2(ray.X, ray.Y * .5f) : ray) * reach;
            if (!frame.World.Nav.ProjectileLineClear(e.Pos, foot))
            {
                count = 0;
                continue;
            }
            float height = slam ? 89f * (1 - t * t) + 2 : 51f - 28f * t + 5f * MathF.Sin(MathF.PI * t);
            if (returning) height = 23f + 28f * t + 5f * MathF.Sin(MathF.PI * t);
            if (melee is not null) height = (heavy ? 48f - 35f * t : 52f - 28f * t) * e.Def.Scale;
            heights[count] = height;
            path[count] = foot - Vector2.UnitY * height;
            if (count > 0) widths[count - 1] = (.55f + .45f * u) * (1f + 1.7f * speed);
            count++;
            if (melee is not null && i == segments)
                frame.ShortLights.Add(new PointLight(foot, 52f, heavy ? new Rgb(205, 84, 49) : new Rgb(255, 184, 115),
                    energy * .63f, height));
            else if (melee is null && (i == segments || i == segments - 7))
                frame.ShortLights.Add(new PointLight(foot, slam ? 90f : 74f, new Rgb(255, 107, 42),
                    energy * (i == segments ? 1.26f : .48f), height));
        }
        if (count < 2) return;
        _edge ??= Edge(device);
        // 벽에 가려져 짧아진 궤적이나 막 움직이기 시작한 날은 폭도 줄인다.
        float scale = MathF.Min(1f, Vector2.Distance(path[0], path[count - 1]) / 45f);
        var tint = Color.White;
        if (melee is not null)
        {
            scale *= heavy ? .78f : .56f;
            tint = heavy ? new Color(222, 126, 100) : new Color(255, 225, 198);
        }
        _ribbon.Add(path[..count], widths[..(count - 1)], _edge, energy, e.Id.Key,
            origin.Y, groundPlane: true, tint: tint, widthScale: scale, fadeEnds: false,
            pointLifts: heights[..count], stretchTexture: true);
    }

    // 도끼 해골의 원투쓰리. 날이 실제로 지나온 자리(BoneAxe)에 쇳빛 자국을 긋고, 그 뒤로 비치는 것을 비튼다(DrawBend).
    // 자국은 자루 가운데에서 시작해 날 끝보다 조금 더 뻗고 뒤로 갈수록 좁아진다. 막타는 넓고 오래 남는다.
    // 감아 드는 동안에는 날에 빛이 훑고 지나가 다음 타를 알린다.
    public void AddAxe(GraphicsDevice device, WorldFrame frame, Enemy e, Vector2 origin, float alpha, float interpolation)
    {
        if (alpha <= 0f || e.Stunned || e.FrozenTime > 0f) return;
        var action = e.Action;
        float scale = e.Def.Scale;
        // 그려진 장의 도끼에서 궤적이 시작하도록 앞머리는 장의 시각에 맞춘다. 뒤쪽은 매 화면 부드럽게 사그라든다.
        // 연타를 그만두고 도끼를 내리는 동안에는 이미 그은 궤적만 마저 사그라든다.
        bool lowering = action.Sub == AxeCombo.Lowering;
        float clock = lowering ? action.DashLength : action.T;
        float time = MathF.Max(0f, clock - (1f - interpolation) * World.Dt), shown = BoneAxe.Frame(clock) * BoneAxe.FrameTime;
        _smear ??= Smear(device);

        if (!lowering && BoneAxe.Gleam(time, out int wind) is > .02f and var gleam)
        {
            bool strong = wind == BoneAxe.Strikes - 1;
            BoneAxe.Pose(shown, action.Dir, scale, out _, out var tip, out var heel);
            var edge = tip.At - heel.At;
            Span<Vector2> near = stackalloc Vector2[5], far = stackalloc Vector2[5];
            Span<float> u = stackalloc float[5], lift = stackalloc float[5];
            var across = Vector2.Normalize(new Vector2(-edge.Y, edge.X) + new Vector2(1e-3f, 0f)) * ((strong ? 5f : 3f) * scale);
            for (int i = 0; i < 5; i++)
            {
                // 빛은 날의 안쪽 귀에서 바깥 귀로 흘러 끝에서 가장 밝다.
                float k = i / 4f;
                var at = origin + heel.At + edge * (-.15f + 1.35f * k);
                (near[i], far[i], u[i], lift[i]) = (at - across, at + across, .25f + .72f * k, heel.Lift + (tip.Lift - heel.Lift) * k);
            }
            _axe.AddBand(near, far, u, lift, _smear, alpha * gleam * (strong ? 1f : .6f), Steel, .5f);
            frame.ShortLights.Add(new PointLight(origin + tip.Floor, strong ? 54f : 38f, SteelLight, alpha * gleam * (strong ? .42f : .18f), tip.Lift));
        }

        const int segments = 30;
        Span<Vector2> inner = stackalloc Vector2[segments + 1], outer = stackalloc Vector2[segments + 1];
        Span<float> along = stackalloc float[segments + 1], lifts = stackalloc float[segments + 1];
        for (int strike = 0; strike < (lowering ? action.Count : BoneAxe.Strikes); strike++)
        {
            bool heavy = strike == BoneAxe.Strikes - 1;
            float life = heavy ? .26f : .17f;
            var blow = BoneAxe.Of(strike);
            if (shown < blow.On || time > blow.Off + life * Haze) continue;

            // 흔들린 공기는 쇳빛보다 조금 더 남는다.
            float left = Math.Clamp((blow.Off + life * Haze - time) / life, 0f, 1f);
            int count = Trace(strike, life * Haze, inner, outer, along, lifts);
            Bend(inner[..count], outer[..count], along[..count], alpha * left * (heavy ? 1.5f : 1.05f));

            count = Trace(strike, life, inner, outer, along, lifts);
            if (count < 2) continue;
            float fade = Math.Clamp((blow.Off + life - time) / (life * .7f), 0f, 1f);
            _axe.AddBand(inner[..count], outer[..count], along[..count], lifts[..count], _smear, alpha * fade * (heavy ? 1f : .9f), Steel, Core);
            if (shown <= blow.Off + BoneAxe.FrameTime)
                frame.ShortLights.Add(new PointLight(outer[count - 1] + new Vector2(0f, lifts[count - 1]), heavy ? 72f : 50f, SteelLight,
                    alpha * fade * (heavy ? .7f : .4f), lifts[count - 1]));
        }

        // 지나온 길을 오래된 쪽부터 적는다.
        int Trace(int strike, float life, Span<Vector2> inner, Span<Vector2> outer, Span<float> along, Span<float> lifts)
        {
            bool heavy = strike == BoneAxe.Strikes - 1;
            var blow = BoneAxe.Of(strike);
            float end = MathF.Min(shown, blow.Off), start = MathF.Max(blow.On, time - life);
            if (end - start < 1e-3f) return 0;
            int count = 0;
            for (int i = 0; i < along.Length; i++)
            {
                float t = float.Lerp(start, end, (float)i / (along.Length - 1));
                BoneAxe.Pose(t, action.Dir, scale, out var grip, out var tip, out _);
                // 내딛는 동안 지나온 자리에 남긴다.
                var foot = Vector2.Lerp(action.Point, origin, BoneAxe.Stepped(strike, t, MathF.Min(time, blow.Off)));
                if (!frame.World.Nav.ProjectileLineClear(e.Pos, foot + tip.Floor))
                {
                    count = 0;
                    continue;
                }
                float age = Math.Clamp((time - t) / life, 0f, 1f), width = MathF.Pow(1f - age, .7f);
                var reach = tip.At - grip.At;
                inner[count] = foot + tip.At - reach * ((heavy ? .78f : .6f) * width);
                outer[count] = foot + tip.At + reach * ((heavy ? .42f : .32f) * width);
                along[count] = 1f - age;
                lifts[count++] = tip.Lift;
            }
            return count;
        }
    }

    // 순례자의 지팡이. 고꾸라지며 쓸고 간 자리(PilgrimBody.Staff)의 공기를 비틀고, 나무라 쇳빛 대신 옅은 흙먼지 빛만 한 겹 남긴다.
    public void AddStaff(WorldFrame frame, GraphicsDevice device, Enemy e, Vector2 origin, float alpha, float interpolation)
    {
        const float life = .2f, on = PilgrimBody.SwingOn, off = PilgrimBody.SwingOff;
        var action = e.Action;
        // 앞머리는 그려진 장의 지팡이에 맞추고 뒤쪽만 매 화면 사그라든다.
        float time = action.T - (1f - interpolation) * World.Dt, shown = MathF.Floor(action.T / PilgrimBody.FrameTime + 1e-3f) * PilgrimBody.FrameTime;
        float end = MathF.Min(shown, off);
        if (alpha <= 0f || end <= on || time > off + life * Haze) return;
        _smear ??= Smear(device);
        int column = FacingMath.ToColumn(action.Dir, 8);
        var along = action.Dir / MathF.Max(1e-4f, new Vector2(action.Dir.X, action.Dir.Y * FacingMath.IsoYScale).Length());

        const int segments = 24;
        Span<Vector2> inner = stackalloc Vector2[segments + 1], outer = stackalloc Vector2[segments + 1];
        Span<float> u = stackalloc float[segments + 1], lifts = stackalloc float[segments + 1];
        int count = Trace(life * Haze, inner, outer, u, lifts);
        Bend(inner[..count], outer[..count], u[..count], alpha * 1.25f * Math.Clamp((off + life * Haze - time) / life, 0f, 1f));
        count = Trace(life, inner, outer, u, lifts);
        if (count > 1)
            _axe.AddBand(inner[..count], outer[..count], u[..count], lifts[..count], _smear, alpha * .75f * Math.Clamp((off + life - time) / (life * .7f), 0f, 1f), Dust, Core);

        int Trace(float life, Span<Vector2> inner, Span<Vector2> outer, Span<float> u, Span<float> lifts)
        {
            float start = MathF.Max(on, time - life);
            if (end - start < 1e-3f) return 0;
            int count = 0;
            for (int i = 0; i <= segments; i++)
            {
                float t = float.Lerp(start, end, (float)i / segments);
                var staff = PilgrimBody.Staff(column, t);
                // 달려드는 동안 지나온 자리에 남긴다.
                var foot = origin - along * ((PilgrimBody.Lunge(MathF.Max(t, time)) - PilgrimBody.Lunge(t)) * action.DashLength);
                if (!frame.World.Nav.ProjectileLineClear(e.Pos, foot + staff.Tip))
                {
                    count = 0;
                    continue;
                }
                float age = Math.Clamp((time - t) / life, 0f, 1f), width = MathF.Pow(1f - age, .7f);
                Vector2 hand = staff.Hand - new Vector2(0f, staff.HandHeight), tip = staff.Tip - new Vector2(0f, staff.TipHeight), reach = tip - hand;
                inner[count] = foot + tip - reach * (.62f * width);
                outer[count] = foot + tip + reach * (.24f * width);
                u[count] = 1f - age;
                lifts[count++] = staff.TipHeight;
            }
            return count;
        }
    }

    // Haze = 굴절이 쇳빛보다 오래 남는 배율, Core = 궤적 폭에서 밝은 심의 자리(날 끝 바로 바깥).
    private const float Haze = 1.5f, Core = .72f;
    private static readonly Color Steel = new(236, 243, 255), Dust = new(196, 172, 140);
    private static readonly Rgb SteelLight = new(208, 220, 236);

    // 왜곡 지도에 넣을 띠. 꼭짓점 색이 미는 방향이고(네 채널 = +x, −x, +y, −y) 재질이 세기다. 날이 간 쪽으로 끌고, 바깥 테에서 밖으로 벌린다.
    internal void Bend(ReadOnlySpan<Vector2> inner, ReadOnlySpan<Vector2> outer, ReadOnlySpan<float> along, float power)
    {
        if (inner.Length < 2 || power <= .01f) return;
        int needed = _bends + (inner.Length - 1) * 12;
        if (needed > _bent.Length) Array.Resize(ref _bent, Math.Max(needed, _bent.Length * 2));
        var last = Row(0, inner, outer, along);
        for (int i = 1; i < inner.Length; i++)
        {
            var next = Row(i, inner, outer, along);
            Quad(last.In, last.Core, next.In, next.Core);
            Quad(last.Core, last.Out, next.Core, next.Out);
            last = next;
        }

        (VertexPositionColorTexture In, VertexPositionColorTexture Core, VertexPositionColorTexture Out) Row(int i, ReadOnlySpan<Vector2> inner, ReadOnlySpan<Vector2> outer, ReadOnlySpan<float> along)
        {
            int before = Math.Max(0, i - 1), after = Math.Min(inner.Length - 1, i + 1);
            Vector2 core = Vector2.Lerp(inner[i], outer[i], Core), way = Unit(Vector2.Lerp(inner[after], outer[after], Core) - Vector2.Lerp(inner[before], outer[before], Core)), ray = Unit(outer[i] - inner[i]);
            return (Point(inner[i], along[i], 0f, -way * .5f - ray * .4f), Point(core, along[i], .5f, -way * .8f + ray * .5f), Point(outer[i], along[i], 1f, ray));
        }

        VertexPositionColorTexture Point(Vector2 at, float u, float v, Vector2 push) => new(new(at.X, at.Y, 0f),
            new Color(MathF.Max(push.X, 0f) * power, MathF.Max(-push.X, 0f) * power, MathF.Max(push.Y, 0f) * power, MathF.Max(-push.Y, 0f) * power), new(u, v));

        void Quad(in VertexPositionColorTexture a, in VertexPositionColorTexture b, in VertexPositionColorTexture c, in VertexPositionColorTexture d)
        {
            _bent[_bends++] = a;
            _bent[_bends++] = b;
            _bent[_bends++] = c;
            _bent[_bends++] = c;
            _bent[_bends++] = b;
            _bent[_bends++] = d;
        }

        static Vector2 Unit(Vector2 v) => v / MathF.Max(v.Length(), 1e-3f);
    }

    /// <summary>도끼날과 지팡이가 지나간 자리 뒤로 비치는 것을 비튼다(<see cref="Distortion"/> 의 왜곡 지도).</summary>
    public bool DrawBend(GraphicsDevice device, Matrix toMap)
    {
        if (_bends == 0) return false;
        _warp ??= Warp(device);
        _bend ??= new BasicEffect(device) { TextureEnabled = true, VertexColorEnabled = true, LightingEnabled = false };
        _bend.Texture = _warp;
        _bend.Projection = toMap;
        device.BlendState = Distortion.Add;
        device.DepthStencilState = DepthStencilState.None;
        device.RasterizerState = RasterizerState.CullNone;
        device.SamplerStates[0] = SamplerState.LinearClamp;
        _bend.CurrentTechnique.Passes[0].Apply();
        device.DrawUserPrimitives(PrimitiveType.TriangleList, _bent, 0, _bends / 3);
        return true;
    }

    // 도끼날이 훑은 자국. 가로는 오래된 쪽에서 날까지, 세로 가운데가 날 끝이다. 안쪽은 이 빠진 날의 결이 줄무늬로 남아 뒤로 갈수록 성글어진다.
    private static Texture2D Smear(GraphicsDevice device) => Material(device, (u, v) =>
    {
        float head = Math.Clamp((1f - u) * 12f, 0f, 1f), off = v - .5f;
        // 바깥은 또렷이 끊기고 안쪽으로 풀린다.
        float line = MathF.Exp(-MathF.Pow(off / (off < 0f ? .03f + .07f * u : .02f + .02f * u), 2f)) * MathF.Pow(u, 1.2f);
        // 결마다 남는 길이와 밝기가 다르다.
        float grain = Grain(v, 26f) * .6f + Grain(v + 3f, 71f) * .4f;
        float kept = Math.Clamp((u - .9f * (1f - grain)) * 2.6f, 0f, 1f);
        float body = off < 0f ? MathF.Pow(2f * v, 1.3f) * kept * (.35f + .65f * grain) : MathF.Exp(-off / .10f) * u * .4f;
        body *= u * 1.15f;
        return new Color(Math.Min(1f, body * .70f + line) * head, Math.Min(1f, body * .78f + line * .97f) * head, Math.Min(1f, body * .88f + line * .92f) * head, 1f);
    });

    // 굴절의 세기. 날 끝에서 가장 세고 안쪽은 결을 따라 갈라진다.
    private static Texture2D Warp(GraphicsDevice device) => Material(device, (u, v) =>
    {
        float off = v - .5f, grain = Grain(v, 9f);
        float k = off < 0f ? MathF.Pow(2f * v, .9f) * (.4f + .6f * grain) : MathF.Max(0f, 1f - 3f * off);
        k *= MathF.Pow(u, .8f) * Math.Clamp((1f - u) * 10f, 0f, 1f);
        return new Color(k, k, k, k);
    });

    private static Texture2D Material(GraphicsDevice device, Func<float, float, Color> at)
    {
        var tex = new Texture2D(device, 256, 128);
        var pixels = new Color[tex.Width * tex.Height];
        for (int y = 0; y < tex.Height; y++)
            for (int x = 0; x < tex.Width; x++)
                pixels[y * tex.Width + x] = at((float)x / (tex.Width - 1), (y + .5f) / tex.Height);
        tex.SetData(pixels);
        return tex;
    }

    private static float Grain(float v, float rows)
    {
        float at = v * rows, k = at - MathF.Floor(at);
        uint row = (uint)at;
        return float.Lerp(StableHash.ToUnit(StableHash.Of(row, (uint)rows)), StableHash.ToUnit(StableHash.Of(row + 1, (uint)rows)), k * k * (3f - 2f * k));
    }

    // 선두는 상아색 칼날, 뒤는 갈라진 붓자국처럼 점점 가늘어지는 주홍빛 잔상.
    private static Texture2D Edge(GraphicsDevice device)
    {
        var tex = new Texture2D(device, 384, 160);
        var pixels = new Color[tex.Width * tex.Height];
        for (int x = 0; x < tex.Width; x++)
        {
            float u = (float)x / (tex.Width - 1);
            float tip = Math.Clamp((1f - u) * 8f, 0f, 1f);
            float taper = MathF.Sqrt(u * tip);
            float flare = MathF.Sin(MathF.PI * u);
            float outer = .52f * flare + .09f;
            float split = MathF.Max(0f, 1f - MathF.Abs(u - .38f) * 3.4f);
            float fleck = MathF.Max(0f, 1f - MathF.Abs(u - .74f) * 8.5f);
            for (int y = 0; y < tex.Height; y++)
            {
                float v = 2f * y / (tex.Height - 1) - 1f;
                float edge = Band(v, .095f * taper);
                float body = Band(v - .12f * flare, .22f * u * taper);
                float glow = Band(v, .67f * taper);
                float streaks = Band(v + .16f + .27f * (1 - u), .04f * flare)
                    + Band(v - outer, .049f * flare) * MathF.Min(1f, tip * 1.5f)
                    + Band(v - outer - .21f, .042f * split) * split
                    + Band(v + .61f - .25f * u, .064f * fleck) * fleck;
                float hot = edge * (.35f + u) + streaks * .62f;
                float red = body + .66f * glow + streaks;
                pixels[y * tex.Width + x] = new Color(red + hot, .22f * red + hot,
                    .026f * red + .76f * hot, (red + edge) * MathF.Min(1f, 4f * u) * tip);
            }
        }
        tex.SetData(pixels);
        return tex;

        static float Band(float d, float width) => width > 0f ? MathF.Max(0f, 1f - MathF.Abs(d) / width) : 0f;
    }

    public void Draw(GraphicsDevice device, Matrix transform, Int2 size, Effect? depth)
    {
        _ribbon.Draw(device, transform, size, depth);
        _axe.Draw(device, transform, size, depth);
    }

    public void Dispose()
    {
        _edge?.Dispose();
        _smear?.Dispose();
        _warp?.Dispose();
        _bend?.Dispose();
        _ribbon.Dispose();
        _axe.Dispose();
        _slash.Dispose();
    }
}
