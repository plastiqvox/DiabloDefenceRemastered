using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Map;
using DiabloDefenceRemastered.Core.Sim;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Vertex = Microsoft.Xna.Framework.Graphics.VertexPositionColorTexture;
using Knot = Microsoft.Xna.Framework.Vector4;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>납골당의 기둥 사이와 제사장의 홍예(<see cref="RoomSky.Webs"/>)에 실을 건다. 폭발 때 같은 매듭을 공유하는 실은 함께 움직인다.</summary>
internal sealed class OssuaryDetails
{
    private const int Spans = 6;
    private readonly record struct Web(Vector2 A, Vector2 B, int Start, int End, float Loft = 0f)
    {
        public Microsoft.Xna.Framework.Vector4[] Light { get; } = new Microsoft.Xna.Framework.Vector4[Spans + 1];
    }
    private float _lastTime = -1f;
    private readonly List<Web> _webs = [];
    private readonly record struct StrandVertex(Vertex Rest, float Flex);
    private StrandVertex[] _silk = [];
    private Vertex[] _bent = [];
    public string Summary => $"webs={_webs.Count} silk_segments={_silk.Length / 6}";

    public void Setup(ArenaGrid grid, IReadOnlyList<XnaVector3>? torches)
    {
        _webs.Clear();
        _lastTime = -1f;
        _silk = [];
        _bent = [];
        if (torches is null || !grid.Map.Id.StartsWith("cathedral_", StringComparison.Ordinal)) return;
        var rng = new Random(unchecked((int)StableHash.Of(grid.Map.Id)));
        var mid = (grid.Size - 1) * 0.5f;
        var silk = new List<StrandVertex>();
        // 뒤 벽기둥 간격은 세 칸이다. 중앙 문과 앞벽은 비운다.
        foreach (var tip in torches)
        {
            if (MathF.Min(tip.X, tip.Y) >= 1.5f) continue;
            var alongX = tip.Y < 1.5f;
            var t = MathF.Max(tip.X, tip.Y);
            var step = t < mid ? 1f : -1f;
            if (MathF.Abs(t + step * 3f - mid) < 5f) continue;
            Vector2 Anchor(float at) => grid.Iso.ToWorld(alongX ? new(at, 0.48f) : new(0.48f, at));
            var a = Anchor(t + step * 0.16f);
            var b = Anchor(t + step * 2.84f);
            var start = silk.Count;
            // 벽에서 방 안으로 한 칸 나올 때의 등각 투영
            var outward = new Vector2(alongX ? -32 : 32, 16);
            var lift = 108 + 8 * rng.NextSingle();
            var slope = -6 + 12 * rng.NextSingle();
            if (alongX == (step > 0)) Weave(silk, rng, b, a, outward, lift, slope);
            else Weave(silk, rng, a, b, outward, lift, slope);
            _webs.Add(new Web(a, b, start, silk.Count));
        }
        _silk = silk.ToArray();
        _bent = new Vertex[_silk.Length];
    }

    /// <summary>바깥 방의 홍예에 건다. 매듭의 높이가 자리마다 다르다.</summary>
    public void Hang(ArenaGrid grid, IReadOnlyList<RoomSky.WebMark> marks)
    {
        _webs.Clear();
        _lastTime = -1f;
        var rng = new Random(unchecked((int)StableHash.Of(grid.Map.Id)));
        var silk = new List<StrandVertex>();
        foreach (var (p, q, size) in marks)
        {
            var (a, b) = (grid.Iso.ToWorld(new(p.X, p.Y)), grid.Iso.ToWorld(new(q.X, q.Y)));
            // 홍예가 놓인 선에서 화면 앞으로 한 칸 나온 자리
            var side = Vector2.Normalize(new Vector2(p.Y - q.Y, q.X - p.X));
            if (side.X + side.Y < 0f) side = -side;
            var start = silk.Count;
            Weave(silk, rng, a, b, new Vector2(32f * (side.X - side.Y), 16f * (side.X + side.Y)), p.Z * RoomHeightMap.ZPx, (p.Z - q.Z) * RoomHeightMap.ZPx, size);
            _webs.Add(new Web(a, b, start, silk.Count, grid.Map.Id == "isle" && size >= .9f ? p.Z * RoomHeightMap.ZPx : 0f));
        }
        _silk = silk.ToArray();
        _bent = new Vertex[_silk.Length + _webs.Count * DustCount * 6];
    }

    // 매듭은 투영한 x·y, 바닥 y(깊이 판정), 흔들림의 크기를 함께 보관한다.
    private readonly record struct Cord(Knot A, Knot B, Knot Bow)
    {
        public Knot At(float t) => Knot.Lerp(A, B, t) + Bow * (4f * t * (1f - t));
    }

    /// <summary>실타래마다 높이(<paramref name="lift"/>·<paramref name="slope"/>, 월드 px)와 벽에서의 거리가 다르다. <paramref name="size"/> = 아래로 늘어진 크기.</summary>
    private static void Weave(List<StrandVertex> silk, Random rng, Vector2 a, Vector2 b, Vector2 outward, float lift, float slope, float size = 1f)
    {
        float Range(float min, float max) => min + (max - min) * rng.NextSingle();
        Knot Tie(float t, float drop, float depth = 0f)
        {
            var foot = Vector2.Lerp(a, b, t) + outward * (depth * size);
            return new(foot.X, foot.Y - lift + slope * t + drop * size, foot.Y, 4 * t * (1 - t));
        }

        void Thread(Cord cord, float width, float opacity, bool frayed = false)
        {
            var count = Math.Clamp((int)MathF.Ceiling((cord.B - cord.A).Length() / 4f + cord.Bow.Length() * .5f), 3, 24);
            var prev = cord.A;
            // 가느다란 실도 픽셀 사이에서 끊기지 않도록 가장자리 폭을 확보하고 밝기를 보정한다.
            var half = MathF.Max(.62f, width * 1.24f);
            var tint = Color.White * (opacity * width / half * (frayed ? 1f : .79f));
            for (var j = 1; j <= count; j++)
            {
                var t = j / (float)count;
                var next = cord.At(t);
                var dir = new Vector2(prev.Y - next.Y, next.X - prev.X);
                var offset = dir * (half / MathF.Max(.01f, dir.Length()));
                StrandVertex Edge(Knot v, float side, float u)
                {
                    var c = frayed ? tint * (1f - u * .79f) : tint;
                    return new(new Vertex(new(v.X + side * offset.X, v.Y + side * offset.Y, (v.Z + .6f) / 4096f),
                        c, new(.5f, side > 0 ? 1f : 0f)), v.W);
                }
                var l = Edge(prev, -1, (j - 1f) / count);
                var r = Edge(prev, 1, (j - 1f) / count);
                var endL = Edge(next, -1, t);
                var endR = Edge(next, 1, t);
                silk.Add(l); silk.Add(r); silk.Add(endL);
                silk.Add(endL); silk.Add(r); silk.Add(endR);
                prev = next;
            }
        }

        Cord Line(Knot p, Knot q, float sag, float width = .49f, float opacity = .48f)
        {
            var cord = new Cord(p, q, new Knot(0, sag * size, 0, 0));
            Thread(cord, width, opacity);
            return cord;
        }

        // 두 지지실이 만나는 모서리 안쪽에만 휜 잔실을 엮어, 찢어진 가운데는 비워 둔다.
        void Lace(Cord p, Cord q, float spanP, float spanQ, int rows)
        {
            var tension = Range(.21f, .35f);
            for (var i = 1; i <= rows; i++)
            {
                var t = (i + Range(-.14f, .14f)) / (rows + .15f);
                var x = p.At(spanP * t);
                var y = q.At(spanQ * t);
                var bow = (p.A - (x + y) * .5f) * tension;
                Thread(new Cord(x, y, bow), Range(.29f,.42f), Range(.26f, .51f));
            }
        }

        void Fringe(Cord edge, int count, float length)
        {
            for (var i = 0; i < count; i++)
            {
                var root = edge.At(Range(.04f, .96f));
                var fall = length * size * Range(.23f, 1f);
                var tip = root + new Knot(Range(-1.4f, 1.4f), fall, 0, fall * .037f);
                Thread(new Cord(root, tip, new Knot(Range(-.45f, .45f), 0, 0, 0)), Range(.34f, .47f), Range(.44f, .72f), true);
            }
        }

        // 두 기둥에 매단 윗실과 앞으로 늘어진 아랫실. 지지실의 매듭을 공유해 바람에도 이음이 벌어지지 않는다.
        var top = Line(Tie(0, 0), Tie(1, 0), Range(9, 16), .54f, .56f);
        var pivot = top.At(Range(.27f, .43f));
        var end = Tie(1, Range(31, 53));
        var low = Tie(Range(.6f, .77f), Range(37, 53), Range(.28f, .46f));
        var left = Line(top.A, low, Range(5, 10));
        var right = Line(low, end, Range(3, 7));
        var rib = Line(pivot, low, Range(0, 2), .41f);
        var back = Line(pivot, end, Range(3, 6), .39f, .35f);
        static Cord Reverse(Cord s) => new(s.B, s.A, s.Bow);
        Lace(top, left, .22f, .38f, 5);
        var u = Range(.43f, .56f);
        var snag = left.At(u);
        var cross = Line(snag, pivot, 1.7f, .36f, .42f);
        Lace(cross, new Cord(snag, top.A, left.Bow * (u * u)), .65f, .73f, 4);
        Lace(Reverse(cross), rib, .61f, .38f, 3);
        Lace(Reverse(left), Reverse(rib), .43f, .52f, 4);
        Lace(Reverse(rib), right, .48f, .52f, 5);
        Lace(Reverse(right), Reverse(back), .68f, .55f, 4);

        // 남은 방사형 그물은 한쪽 윗모서리에서만 뻗는다.
        var tip = top.B;
        var last = Reverse(top);
        var span = .44f;
        for (var i = 1; i <= 5; i++)
        {
            var ray = Line(tip, back.At((i + Range(-.18f, .18f)) / 5.4f), Range(.2f, 1.2f), .38f, .4f);
            Lace(last, ray, span, .86f, rng.Next(4, 7));
            last = ray;
            span = .86f;
        }
        Fringe(left, 13, Range(16, 27));
        Fringe(right, 9, Range(15, 24));
        Fringe(top, 6, 12);
        var tail = low + new Knot(Range(-2, 2), Range(19, 30) * size, 0, .9f);
        var strand = Line(low, tail, 0, .4f, .44f);
        Lace(strand, right, .46f, .33f, 3);
        Lace(strand, Reverse(left), .46f, .23f, 3);
    }

    // 벽의 검은 틈이 실에 그대로 비치지 않도록 양쪽 매듭 높이에서 횃불과 주문 빛을 따로 받는다.
    private static Color SilkLight(Vector2 foot, ReadOnlySpan<PointLight> lights)
    {
        var light = XnaVector3.Zero;
        foreach (var l in lights)
        {
            var delta = foot - l.Pos;
            delta.Y *= 2f;
            var dz = 88f - l.Height;
            var d2 = delta.LengthSquared() + dz * dz;
            var r2 = l.Radius * l.Radius;
            if (d2 >= r2) continue;
            light += new XnaVector3(l.Color.R, l.Color.G, l.Color.B) * (l.Intensity * (1f - d2 / r2) / 255f);
        }
        var strength = Math.Clamp(light.X + light.Y + light.Z, 0f, 1f);
        var tint = XnaVector3.Min(new XnaVector3(.82f), new XnaVector3(.45f, .46f, .49f) + light * .38f);
        return new Color(tint) * (.18f + strength * .44f);
    }

    private static float Visibility(WorldFrame frame, Vector2 foot)
    {
        var field = frame.World.Visibility;
        if (!frame.Fog || !field.Enabled) return 1f;
        if (field.Rules!.PaintFog)
            return FogMath.PosAlpha(field, foot, frame.StageTick, frame.HeroDraw);

        // 벽 자체가 보이는 모드에서는 몬스터 시야 경계에 실까지 잘리지 않게 한다.
        var distance = Vector2.Distance(frame.HeroDraw, foot) / field.Radius;
        var t = Math.Clamp((distance - .55f) / .8f, 0f, 1f);
        return 1f - t * t * (3f - 2f * t);
    }

    // 위쪽 아치 아래에만 조용히 도는 먼지. 거미줄과 같은 깊이와 그리기 묶음을 쓴다.
    private const int DustCount = 9;
    private void Dust(Web web, float time, ref int count)
    {
        for (int j = 0; j < DustCount; j++)
        {
            var phase = 2.4f * j + web.A.X * .075f;
            var t = time * (.21f + .017f * j) + phase;
            var foot = Vector2.Lerp(web.A, web.B, (j + .5f) / DustCount);
            float x = foot.X + 14f * MathF.Sin(t) + 5f * MathF.Cos(t * 1.7f);
            float y = foot.Y - web.Loft + 45f + 34f * MathF.Cos(phase) + 10f * MathF.Sin(t * .87f);
            var opacity = .10f + .15f * MathF.Sin(.73f * t);
            if (opacity <= 0f) continue;
            var color = new Color(179, 199, 213) * opacity;
            float r = 1.55f + .42f * MathF.Sin(phase);
            Vertex Corner(float u, float v) => new(new(x + r * u, y + r * v, (foot.Y + 6f) / 4096f), color, new(.5f + u * .5f, .5f + v * .5f));
            var a = Corner(-1,-1);
            var b = Corner(1,-1);
            var c = Corner(-1,1);
            _bent[count++] = a; _bent[count++] = b; _bent[count++] = c;
            _bent[count++] = b; _bent[count++] = Corner(1,1); _bent[count++] = c;
        }
    }

    private int BendSilk(WorldFrame frame, ReadOnlySpan<PointLight> lights, RoomReactions reactions, float time)
    {
        var count = 0;
        var blend = _lastTime < 0 || time < _lastTime ? 1f : 1f - MathF.Exp(-8f * (time - _lastTime));
        _lastTime = time;
        Span<Color> colors = stackalloc Color[Spans + 1];
        foreach (var web in _webs)
        {
            var mid = (web.A + web.B) * .5f;
            // 매듭을 따라 반 칸 간격으로 밝기를 구하고 광원 교체나 이동 때도 천천히 잇는다.
            var visible = false;
            for (var j = 0; j <= Spans; j++)
            {
                var foot = Vector2.Lerp(web.A, web.B, j / (float)Spans);
                var target = SilkLight(foot, lights).ToVector4() * Visibility(frame, foot);
                web.Light[j] += (target - web.Light[j]) * blend;
                colors[j] = new Color(web.Light[j]);
                visible |= colors[j].A > 0;
            }
            var center = mid - new Vector2(0f, web.Loft > 0f ? web.Loft - 36f : 80f);
            if (!frame.View.Inflate(110).Contains(center)) continue;
            if (web.Loft > 0f) Dust(web, time, ref count);
            if (!visible) continue;
            var gust = reactions.Gust(mid, time);
            var phase = time * 1.47f + web.A.X * .13f;
            var wind = .51f * MathF.Sin(phase) + .24f * MathF.Sin(phase * 1.74f);
            for (var i = web.Start; i < web.End; i++)
            {
                var (v, flex) = _silk[i];
                v.Position.X += (gust.X * 7.5f + wind) * flex;
                v.Position.Y += (gust.Y * 4.5f - MathF.Abs(gust.X) * 1.9f + wind * .25f) * flex;
                var t = Math.Clamp((v.Position.X - web.A.X) / (web.B.X - web.A.X), 0f, 1f) * Spans;
                var k = Math.Min(Spans - 1, (int)t);
                v.Color = Color.Lerp(colors[k], colors[k + 1], t - k) * (v.Color.A / 255f);
                _bent[count++] = v;
            }
        }
        return count;
    }

    public void Draw(GraphicsDevice device, Texture2D falloff, Effect effect, DepthStencilState depth,
                     WorldFrame frame, ReadOnlySpan<PointLight> lights, RoomReactions reactions, float time)
    {
        if (_silk.Length == 0) return;
        var count = BendSilk(frame, lights, reactions, time);
        if (count == 0) return;
        device.BlendState = BlendState.AlphaBlend;
        device.DepthStencilState = depth;
        device.RasterizerState = RasterizerState.CullNone;
        device.SamplerStates[0] = SamplerState.LinearClamp;
        effect.Parameters["SpriteTexture"]?.SetValue(falloff);
        foreach (var pass in effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            device.DrawUserPrimitives(PrimitiveType.TriangleList, _bent, 0, count / 3);
        }
    }
}
