using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 왕묘 중앙 문장의 해골에서 돋은 뿌리와 핏줄. 굵은 뿌리는 <see cref="TendrilArt"/> 가 3D 관으로 세우고, 잔핏줄은 바닥 셰이더(RoomMesh.fx)가 여기서 구운 지도로 돌 틈에 그린다.
/// 자리는 문장 그림의 좌표(가로세로 0~1000, 해골 눈높이가 500)로 적는다. 촉수 공간의 px 로는 반지름 500 이 <see cref="Radius"/> 다.
/// </summary>
internal static class RoyalRoots
{
    /// <summary>문장 원판의 반지름(촉수 공간 px).</summary>
    public const float Radius = 147.5f;
    /// <summary>지도가 덮는 폭(하위 칸). 셰이더의 VEIN_SPAN 과 같다.</summary>
    private const float Span = 26f;
    /// <summary>지도에 적는 가장 먼 거리(px). 셰이더의 VEIN_REACH 와 같다.</summary>
    public const float Reach = 900f;
    /// <summary>부푼 자리가 바깥으로 흘러가는 속도(px/초). 셰이더의 VEIN_FLOW 와 같다.</summary>
    public const float Flow = 290f;
    /// <summary>전환 뒤 뿌리가 뻗어 나가는 속도(px/초). 셰이더의 VEIN_CREEP 와 같다.</summary>
    public const float Creep = 330f;
    private const int Size = 2048;
    public const int Joints = 84;

    /// <param name="Path">문장 그림 좌표의 길.</param>
    /// <param name="Buried">돌 밑으로 숨는 구간(길의 비율, 가운데와 반폭).</param>
    /// <param name="Thick">뿌리의 반지름(px).</param>
    /// <param name="Last">마지막 페이즈에만 돋는다.</param>
    public sealed record Root(Vector2[] Path, (float At, float Half)[] Buried, float Thick, float Seed, bool Last = false)
    {
        public readonly Vector2[] Line = new Vector2[Joints + 1];
        public float Length;
    }

    /// <summary>두 눈과 턱에서 서로 다른 길로 뻗는다. 한 점에 모이면 핏줄이 아니라 별이 된다.</summary>
    public static readonly Root[] All =
    [
        // 왼쪽 눈 → 왕관 왼쪽을 감고 → 왼쪽 화로
        Trace(new([new(432, 503), new(378, 462), new(322, 412), new(300, 338), new(246, 268), new(148, 232), new(28, 262), new(-126, 330),
            new(-330, 338), new(-540, 420), new(-790, 446), new(-985, 505)], [(.245f, .010f), (.47f, .022f), (.74f, .04f), (1f, .06f)], 7.8f, 1.3f)),
        // 오른쪽 눈 → 광대뼈를 돌아 → 오른쪽 화로
        Trace(new([new(577, 503), new(640, 540), new(676, 604), new(742, 652), new(836, 668), new(930, 742), new(1052, 800), new(1214, 758),
            new(1392, 706), new(1580, 640), new(1800, 588), new(1985, 520)], [(.205f, .008f), (.43f, .022f), (.70f, .04f), (1f, .06f)], 7.0f, 4.1f)),
        // 턱 → 월계수 매듭을 비켜 → 입구 쪽 융단
        Trace(new([new(506, 648), new(470, 716), new(398, 752), new(352, 824), new(292, 900), new(210, 962), new(196, 1090), new(108, 1206),
            new(70, 1350), new(-42, 1470)], [(.30f, .012f), (.58f, .03f), (1f, .07f)], 6.4f, 7.7f)),
        // 마지막 페이즈: 밑에서 솟아 문장 테두리를 움켜쥔다
        Trace(new([new(560, 44), new(690, 64), new(812, 132), new(902, 226), new(958, 350), new(972, 480)], [(0f, .07f), (.52f, .05f), (1f, .09f)], 6.2f, 11.2f, Last: true)),
        Trace(new([new(800, 902), new(690, 950), new(560, 978), new(430, 970), new(312, 930)], [(0f, .08f), (.47f, .06f), (1f, .10f)], 5.8f, 14.6f, Last: true)),
    ];

    /// <summary>뿌리 속살이 드러나는 구멍: 두 눈구멍과 턱(문장 그림 좌표, 반폭).</summary>
    public static readonly (Vector2 At, Vector2 Half)[] Sockets = [(new(430, 501), new(41, 27)), (new(576, 501), new(41, 27)), (new(505, 634), new(46, 14))];

    /// <summary>문장 그림 좌표 → 문장 가운데서 잰 촉수 공간 px.</summary>
    public static Vector2 Local(Vector2 at) => (at - new Vector2(500f)) * (Radius / 500f);

    /// <summary>돌 밑에 숨은 정도(0 = 드러남, 1 = 묻힘).</summary>
    public static float Sunk(Root root, float u)
    {
        float sunk = 0f;
        foreach (var (at, half) in root.Buried) sunk = MathF.Max(sunk, 1f - Smooth((MathF.Abs(u - at) - half) / .030f));
        return sunk;
    }

    /// <summary>뿌리의 반지름(px). 문장 밖에서 돌 밑으로 드는 자리는 틈에 끼어 가늘어진다. 굵은 채로 묻히면 잘린 살점처럼 보인다.</summary>
    public static float Thickness(Root root, float u)
    {
        float thick = root.Thick * (root.Last ? .55f + .45f * MathF.Sin(MathF.PI * u) : .34f + .66f * MathF.Pow(1f - u, .8f));
        if (root.Last) return thick;
        float pinch = 1f;
        foreach (var (at, half) in root.Buried)
            if (at > .4f) pinch = MathF.Min(pinch, .30f + .70f * Smooth((MathF.Abs(u - at) - half) / .11f));
        return thick * pinch;
    }

    // 길을 같은 간격의 마디로 나눈다.
    private static Root Trace(Root root)
    {
        var p = root.Path;
        Span<Vector2> fine = stackalloc Vector2[(p.Length - 1) * 24 + 1];
        for (int i = 0; i < fine.Length; i++)
        {
            int k = Math.Min(i / 24, p.Length - 2);
            float t = i / 24f - k;
            Vector2 a = p[Math.Max(0, k - 1)], b = p[k], c = p[k + 1], d = p[Math.Min(p.Length - 1, k + 2)];
            fine[i] = Local(.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * (t * t) + (3f * b - a - 3f * c + d) * (t * t * t)));
        }
        float length = 0f;
        for (int i = 1; i < fine.Length; i++) length += Vector2.Distance(fine[i - 1], fine[i]);
        root.Length = length;
        int at = 1;
        float passed = 0f;
        for (int i = 0; i <= Joints; i++)
        {
            float goal = length * i / Joints;
            while (at < fine.Length - 1 && passed + Vector2.Distance(fine[at - 1], fine[at]) < goal) passed += Vector2.Distance(fine[at - 1], fine[at++]);
            float span = MathF.Max(Vector2.Distance(fine[at - 1], fine[at]), 1e-4f);
            root.Line[i] = Vector2.Lerp(fine[at - 1], fine[at], Math.Clamp((goal - passed) / span, 0f, 1f));
        }
        return root;
    }

    /// <summary>
    /// 바닥 지도. R = 핏줄 가운데 1, 반지름의 2.6배에서 0. G = 해골에서 핏줄을 따라 잰 거리. B = 굵은 뿌리가 드리운 그늘과 돌이 갈라진 자리. A = 마지막 페이즈의 그늘.
    /// 문장 위에서는 그림의 어두운 바탕을 골라 기어 해골과 왕관을 가로지르지 않는다.
    /// </summary>
    /// <param name="seal">문장 그림의 밝기(0~1), 정사각.</param>
    public static Color[] Bake(float[] seal)
    {
        const float scale = Size / Span / 64f;
        int side = (int)MathF.Sqrt(seal.Length);
        var pixels = new Color[Size * Size];
        var rng = new Random(8173);
        float Next() => rng.NextSingle();

        foreach (var root in All)
        {
            for (int i = 0; i <= Joints; i++)
            {
                float u = (float)i / Joints, r = Thickness(root, u), sunk = Sunk(root, u);
                var next = root.Line[Math.Min(Joints, i + 1)];
                for (int j = 0; j < 4; j++)
                    Shade(Vector2.Lerp(root.Line[i], next, j / 4f), r * (1.25f - .35f * sunk), 9f + r, 1f - .45f * sunk, root.Last);
            }
            if (root.Last) continue;
            // 드러난 마디마다 잔핏줄이 갈라진다. 갈래의 길이와 각도는 모두 다르다.
            for (float at = 9f + 12f * Next(); at < root.Length * .93f; at += 15f + 27f * Next())
            {
                float u = at / root.Length;
                int i = Math.Clamp((int)(u * Joints), 1, Joints - 1);
                var along = Vector2.Normalize(root.Line[i + 1] - root.Line[i - 1]);
                float heading = MathF.Atan2(along.Y, along.X) + (Next() < .5f ? -1 : 1) * (.55f + .75f * Next());
                Creep(root.Line[i], heading, at, 34f + 92f * Next() * (1.2f - u), .7f + 1.5f * Next() * (1.15f - .6f * u), 2);
            }
        }
        // 눈구멍과 턱의 둘레에서는 잔핏줄이 사방으로 번진다.
        foreach (var (at, half) in Sockets)
            for (int i = 0; i < 9; i++)
            {
                float angle = (i + .8f * Next()) * MathF.Tau / 9f;
                var edge = Local(at + new Vector2(MathF.Cos(angle) * half.X, MathF.Sin(angle) * half.Y) * .8f);
                Creep(edge, angle, 6f, 26f + 58f * Next(), .8f + 1.1f * Next(), 2);
            }
        // 묻힌 뿌리는 돌 틈의 실핏줄로 이어지고, 드나드는 자리에서 잔뿌리가 돌을 붙든다.
        foreach (var root in All)
        {
            if (root.Last) continue;
            foreach (var (at, half) in root.Buried)
            {
                if (at < .4f) continue;
                float from = at - half - .03f, to = MathF.Min(1f, at + half + .03f);
                for (float u = from; u <= to; u += .4f / root.Length)
                {
                    var along = Heading(root, u);
                    float s = u * root.Length;
                    Stamp(Point(root, u) + new Vector2(-along.Y, along.X) * (1.9f * MathF.Sin(s * .21f + root.Seed) + 1.1f * MathF.Sin(s * .53f)), 1.5f + .4f * MathF.Sin(s * .17f), s);
                }
                foreach (var (u, way) in ((float, float)[])[(at - half, 1f), (at + half, -1f)])
                {
                    if (u > .99f) continue;
                    var along = Heading(root, u) * way;
                    float facing = MathF.Atan2(along.Y, along.X);
                    for (int i = 0; i < 4; i++) Creep(Point(root, u), facing + (i - 1.5f) * .62f + .3f * (Next() - .5f), u * root.Length, 20f + 26f * Next(), 1f + .8f * Next(), 1);
                }
            }
        }
        return pixels;

        static Vector2 Point(Root root, float u)
        {
            float at = Math.Clamp(u, 0f, 1f) * Joints;
            int i = Math.Min((int)at, Joints - 1);
            return Vector2.Lerp(root.Line[i], root.Line[i + 1], at - i);
        }

        static Vector2 Heading(Root root, float u) => Vector2.Normalize(Point(root, u + .012f) - Point(root, u - .012f));

        float Stone(Vector2 p)
        {
            var uv = p / (2f * Radius) + new Vector2(.5f);
            if (Vector2.DistanceSquared(uv, new(.5f)) > .25f) return .2f;
            return seal[Math.Clamp((int)(uv.Y * side), 0, side - 1) * side + Math.Clamp((int)(uv.X * side), 0, side - 1)];
        }

        void Creep(Vector2 at, float heading, float start, float length, float width, int forks)
        {
            float fork = 12f + 20f * Next(), sway = Next() * 7f;
            for (float travel = 0f; travel < length; travel += 1.6f)
            {
                // 앞의 다섯 갈래 가운데 어두운 돌 쪽으로 꺾는다. 밝은 뼈와 금은 돌아서 간다.
                float best = float.MaxValue, turn = 0f;
                for (int k = -2; k <= 2; k++)
                {
                    float a = heading + k * .30f;
                    var ahead = new Vector2(MathF.Cos(a), MathF.Sin(a));
                    float cost = Stone(at + ahead * 4f) + Stone(at + ahead * 8f) + .045f * k * k + .05f * Next();
                    if (cost < best) (best, turn) = (cost, k * .30f);
                }
                sway += .16f;
                heading += .5f * turn + .11f * MathF.Sin(sway * 1.7f) + .09f * (Next() - .5f);
                var step = new Vector2(MathF.Cos(heading), MathF.Sin(heading)) * 1.6f;
                float t = travel / length;
                for (int j = 0; j < 3; j++) Stamp(at + step * (j / 3f), width * (1f - .72f * t), start + travel);
                at += step;
                if (forks > 0 && travel > fork)
                {
                    Creep(at, heading + (Next() < .5f ? -1 : 1) * (.5f + .7f * Next()), start + travel, (length - travel) * (.4f + .4f * Next()), width * (1f - .72f * t) * .72f, forks - 1);
                    fork += 16f + 26f * Next();
                }
            }
        }

        // 촉수 공간의 가로세로는 화면의 가로와 바닥 세로다. 칸 좌표로는 45도 돌아가 있다.
        static Vector2 Texel(Vector2 p) => new((p.X + p.Y) * scale + Size * .5f, (p.Y - p.X) * scale + Size * .5f);

        void Stamp(Vector2 p, float width, float travel)
        {
            var c = Texel(p);
            float reach = MathF.Max(2.2f, width * 2.6f * scale * 1.41421f);
            byte far = (byte)Math.Clamp(travel / Reach * 255f, 0f, 255f);
            for (int y = Math.Max(0, (int)(c.Y - reach)); y <= Math.Min(Size - 1, (int)(c.Y + reach + 1)); y++)
            for (int x = Math.Max(0, (int)(c.X - reach)); x <= Math.Min(Size - 1, (int)(c.X + reach + 1)); x++)
            {
                float h = 1f - Vector2.Distance(new(x, y), c) / reach;
                if (h <= 0f) continue;
                ref var texel = ref pixels[y * Size + x];
                byte v = (byte)(h * 255f);
                if (v <= texel.R) continue;
                texel.R = v;
                texel.G = far;
            }
        }

        void Shade(Vector2 p, float core, float reach, float dark, bool last)
        {
            var c = Texel(p);
            float inner = core * scale * 1.41421f, outer = (core + reach) * scale * 1.41421f;
            for (int y = Math.Max(0, (int)(c.Y - outer)); y <= Math.Min(Size - 1, (int)(c.Y + outer + 1)); y++)
            for (int x = Math.Max(0, (int)(c.X - outer)); x <= Math.Min(Size - 1, (int)(c.X + outer + 1)); x++)
            {
                float d = 1f - Math.Clamp((Vector2.Distance(new(x, y), c) - inner) / (outer - inner), 0f, 1f);
                if (d <= 0f) continue;
                byte v = (byte)(d * d * dark * 255f);
                ref var texel = ref pixels[y * Size + x];
                if (last) texel.A = Math.Max(texel.A, v);
                else texel.B = Math.Max(texel.B, v);
            }
        }
    }

    /// <summary>심장 박동. 큰 박동 뒤에 작은 박동이 따라온다. 네 번에 한 번은 저음과 함께 세게 조인다.</summary>
    public static float Beat(float time)
    {
        const float rate = 4.5f / MathF.Tau;
        float x = time * rate - MathF.Floor(time * rate);
        float first = Smooth(x / .07f) * MathF.Exp(-6.5f * x), second = x > .22f ? Smooth((x - .22f) / .07f) * MathF.Exp(-8f * (x - .22f)) : 0f;
        return first + .55f * second;
    }

    /// <summary>땅이 흔들리거나 왕이 변할 때 뿌리가 한 번 움찔하는 세기(0~1). <paramref name="since"/> 는 흔들린 뒤 지난 시간이다.</summary>
    public static float Flinch(float since) => since is <= 0f or > 1.4f ? 0f : Smooth(since / .06f) * MathF.Exp(-4.2f * since);

    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}

internal sealed partial class TendrilArt
{
    private readonly TentacleMesh _roots = new();

    // 문장의 눈구멍에서 돋아 바닥을 기는 뿌리. 반쯤 묻혀 있어 발등보다 낮고, 깊이를 쓰지 않아 그 위에 선 발을 가리지 않는다.
    private void Creep(Vector2 heart, in RoyalHall hall)
    {
        const int joints = RoyalRoots.Joints;
        float t = hall.Time, growth = hall.Growth, last = hall.Depth;
        var center = TentacleMesh.FromGround(heart, 0f);
        Span<Vector3> path = stackalloc Vector3[joints + 1];
        Span<float> swell = stackalloc float[joints + 1];
        foreach (var root in RoyalRoots.All)
        {
            float alive = root.Last ? last * growth : growth;
            if (alive <= .01f) continue;
            float size = 1f + (root.Last ? 0f : .24f * last), pace = .8f + .2f * MathF.Cos(root.Seed);
            float front = root.Last ? alive * 1.3f : (t * RoyalRoots.Creep - 14f) / root.Length;
            for (int i = 0; i <= joints; i++)
            {
                float u = (float)i / joints, s = u * root.Length;
                var a = root.Line[Math.Max(0, i - 1)];
                var b = root.Line[Math.Min(joints, i + 1)];
                var along = Vector2.Normalize(b - a);
                float sunk = RoyalRoots.Sunk(root, u), free = (1f - sunk) * MathF.Min(1f, u * 14f);
                float beat = RoyalRoots.Beat(t - s / RoyalRoots.Flow), clench = Clench(t - s / RoyalRoots.Flow);
                // 뱀처럼 미끄러지지 않고 제자리에서 뒤척인다. 돌에 물린 자리는 움직이지 않는다.
                float felt = hall.Jolt - s / 1300f, flinch = RoyalRoots.Flinch(felt);
                float writhe = free * (3.1f * MathF.Sin(pace * 1.5f * t - s * .052f + root.Seed) + 1.7f * MathF.Sin(pace * 2.6f * t - s * .117f + 2f * root.Seed) + 9f * flinch * MathF.Sin(s * .07f + 3f * root.Seed + 5f * felt));
                float radius = RoyalRoots.Thickness(root, u) * size * alive * Math.Clamp((front - u) * 9f, 0f, 1f);
                float round = radius * (1f + .33f * beat + .43f * clench - .40f * flinch * MathF.Cos(9f * felt) + .07f * MathF.Sin(s * .21f + root.Seed) + .05f * MathF.Sin(s * .47f - .9f * t));
                var at = root.Line[i] + new Vector2(-along.Y, along.X) * writhe;
                path[i] = center + new Vector3(at.X, at.Y, 1f - .22f * radius + .9f * free * MathF.Sin(pace * 1.9f * t - s * .08f) + 6f * free * flinch - sunk * (2.1f * round + 2f));
                swell[i] = round / MathF.Max(TentacleMesh.Radius(TentacleMesh.Shape.Tentacle, MathF.Min(u, .985f)), .3f);
            }
            swell[joints] = 0f;
            // 옆구리의 옅은 살이 카메라 쪽으로 보이게 눕힌다. 핏기가 돌아야 돌 위에서 살로 읽힌다.
            _roots.Tube(path, swell, new(0f, .62f, -.78f), .7f * MathF.Sin(.6f * t + root.Seed), new(1f, root.Length, root.Seed, 1f, Ember: .5f));
        }

        // 눈구멍과 턱을 메운 살. 뿌리보다 먼저 부푼다.
        float open = Smooth(t / .5f) * growth;
        for (int k = 0; k < RoyalRoots.Sockets.Length; k++)
        {
            var (at, half) = RoyalRoots.Sockets[k];
            var hole = center + new Vector3(RoyalRoots.Local(at), 0f);
            float wide = half.X * RoyalRoots.Radius / 500f, deep = half.Y * RoyalRoots.Radius / 500f;
            for (int n = 0; n < 5; n++)
            {
                float angle = 2.4f * n + 1.7f * k, away = n == 0 ? 0f : .62f;
                float r = deep * (n == 0 ? .86f : .52f + .14f * MathF.Sin(3f * angle)) * open * (1f + .25f * RoyalRoots.Beat(t - .02f * n) + .20f * Clench(t) - .30f * RoyalRoots.Flinch(hall.Jolt) * MathF.Cos(9f * hall.Jolt) + .05f * MathF.Sin(1.7f * t + angle));
                var middle = hole + new Vector3(MathF.Cos(angle) * wide * away, MathF.Sin(angle) * deep * away, 1f - .45f * r);
                var axis = new Vector3(MathF.Cos(angle * .7f), MathF.Sin(angle * .7f) * .5f, 0f);
                Lobe(middle, Vector3.Normalize(axis), r, r * 1.35f, angle);
            }
        }

        void Lobe(Vector3 middle, Vector3 axis, float r, float half, float seed)
        {
            const int steps = 12;
            Span<Vector3> line = stackalloc Vector3[steps + 1];
            Span<float> full = stackalloc float[steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                line[i] = middle + axis * (-half * MathF.Cos(MathF.PI * i / steps));
                full[i] = 1f + .07f * MathF.Sin(5f * i / steps + seed + 1.7f * t);
            }
            _roots.Tube(line, full, Vector3.UnitZ, 0f, new(r, half * 2f, seed, 1f, TentacleMesh.Shape.Bulb, Ember: .5f));
        }
    }
}
