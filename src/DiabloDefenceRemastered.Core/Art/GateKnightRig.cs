namespace DiabloDefenceRemastered.Core.Art;

/// <summary>뼈 하나의 자리. 부품은 뼈 하나에 단단히 매달려 있어 돌림(크기 포함)과 옮김만 있으면 된다.</summary>
public readonly struct KnightBone(Vector3 x, Vector3 y, Vector3 z, Vector3 t)
{
    public readonly Vector3 X = x, Y = y, Z = z, T = t;

    public static KnightBone Identity => new(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, Vector3.Zero);
    public static KnightBone Move(Vector3 t) => new(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, t);
    public static KnightBone Scale(float s) => new(Vector3.UnitX * s, Vector3.UnitY * s, Vector3.UnitZ * s, Vector3.Zero);

    public Vector3 Turn(Vector3 v) => X * v.X + Y * v.Y + Z * v.Z;
    public Vector3 At(Vector3 v) => Turn(v) + T;
    /// <summary>옮김 없이 돌림만.</summary>
    public KnightBone Rotation => new(X, Y, Z, Vector3.Zero);
    public KnightBone Transposed => new(new(X.X, Y.X, Z.X), new(X.Y, Y.Y, Z.Y), new(X.Z, Y.Z, Z.Z), Vector3.Zero);
    /// <summary>먼저 b, 다음 a.</summary>
    public static KnightBone operator *(in KnightBone a, in KnightBone b) => new(a.Turn(b.X), a.Turn(b.Y), a.Turn(b.Z), a.At(b.T));

    /// <summary>바로 선 축을 도는 돌림(위에서 볼 때 반시계).</summary>
    public static KnightBone Yaw(float a)
    {
        var (s, c) = MathF.SinCos(a);
        return new(new(c, s, 0f), new(-s, c, 0f), Vector3.UnitZ, Vector3.Zero);
    }

    /// <summary>숙임, 돌림, 기울임(도).</summary>
    public static KnightBone Euler(float pitch, float yaw, float roll)
    {
        var (sp, cp) = MathF.SinCos(pitch * MathF.PI / 180f);
        var (sr, cr) = MathF.SinCos(roll * MathF.PI / 180f);
        var p = new KnightBone(Vector3.UnitX, new(0f, cp, sp), new(0f, -sp, cp), Vector3.Zero);
        var r = new KnightBone(new(cr, 0f, -sr), Vector3.UnitY, new(sr, 0f, cr), Vector3.Zero);
        return Yaw(yaw * MathF.PI / 180f) * p * r;
    }

    /// <summary>한 점을 축으로 돌린다.</summary>
    public static KnightBone About(Vector3 at, in KnightBone turn) => new(turn.X, turn.Y, turn.Z, at - turn.Turn(at));

    /// <summary><paramref name="along"/> 을 x 축으로, <paramref name="hint"/> 쪽을 y 축으로 세운 틀.</summary>
    public static KnightBone Frame(Vector3 along, Vector3 hint)
    {
        var x = Vector3.Normalize(along);
        var y = Vector3.Normalize(hint - x * Vector3.Dot(hint, x));
        return new(x, y, Vector3.Cross(x, y), Vector3.Zero);
    }

    public Quaternion Spin
    {
        get
        {
            float t = X.X + Y.Y + Z.Z;
            if (t > 0f)
            {
                float s = MathF.Sqrt(t + 1f) * 2f;
                return new((Y.Z - Z.Y) / s, (Z.X - X.Z) / s, (X.Y - Y.X) / s, .25f * s);
            }
            if (X.X > Y.Y && X.X > Z.Z)
            {
                float s = MathF.Sqrt(1f + X.X - Y.Y - Z.Z) * 2f;
                return new(.25f * s, (Y.X + X.Y) / s, (Z.X + X.Z) / s, (Y.Z - Z.Y) / s);
            }
            if (Y.Y > Z.Z)
            {
                float s = MathF.Sqrt(1f + Y.Y - X.X - Z.Z) * 2f;
                return new((Y.X + X.Y) / s, .25f * s, (Z.Y + Y.Z) / s, (Z.X - X.Z) / s);
            }
            float q = MathF.Sqrt(1f + Z.Z - X.X - Y.Y) * 2f;
            return new((Z.X + X.Z) / q, (Z.Y + Y.Z) / q, .25f * q, (X.Y - Y.X) / q);
        }
    }

    public static KnightBone From(Quaternion q) =>
        new(Vector3.Transform(Vector3.UnitX, q), Vector3.Transform(Vector3.UnitY, q), Vector3.Transform(Vector3.UnitZ, q), Vector3.Zero);

    /// <summary>두 돌림 사이.</summary>
    public static KnightBone Mix(in KnightBone a, in KnightBone b, float t) => From(Quaternion.Slerp(Quaternion.Normalize(a.Spin), Quaternion.Normalize(b.Spin), t));
}

/// <summary>기사의 뼈. 양쪽에 있는 뼈는 <see cref="KnightBones.Of"/> 로 고른다(0 = 오른쪽, 1 = 왼쪽).</summary>
public static class KnightBones
{
    public const int Hip = 0, TassetR = 1, TassetL = 2, Keys = 3, Chest = 4, Neck = 5, Head = 6, Helm = 7, Sword = 8, Sheath = 9;
    public const int Shoulder = 0, Shoulder1 = 1, Shoulder2 = 2, Shoulder3 = 3, Arm = 4, Elbow = 5, Fore = 6, Hand = 7, Grip = 8, Thigh = 9, Knee = 10, Shin = 11, Foot = 12;
    public const int PerSide = 13, Count = 10 + 2 * PerSide;
    public static int Of(int side, int bone) => 10 + side * PerSide + bone;
    /// <summary>모형 파일이 쓰는 차례. 굽는 도구(<c>pack.py</c>, 자리는 <c>tools/GateKnight/README.md</c>)와 같아야 한다.</summary>
    public static readonly string[] Names =
    [
        "hip", "tas.R", "tas.L", "key", "che", "nec", "hea", "helm", "wep", "shea",
        "sho.R", "sho1.R", "sho2.R", "sho3.R", "arm.R", "elb.R", "fore.R", "hand.R", "hnd.R", "thi.R", "kne.R", "shi.R", "foo.R",
        "sho.L", "sho1.L", "sho2.L", "sho3.L", "arm.L", "elb.L", "fore.L", "hand.L", "hnd.L", "thi.L", "kne.L", "shi.L", "foo.L",
    ];
}

/// <summary>
/// 자세 하나. 몸·손·칼날·발을 몇 개의 수로 적고 <see cref="GateKnightRig.Solve"/> 가 뼈로 푼다. 각도는 도, 자리는 모형 단위(<see cref="GateKnightRig.Unit"/>)다.
/// 방위는 그의 왼쪽이 +, 앞이 0(모형에서는 −y). 칼날 높이가 90을 넘으면 머리 뒤로 넘어간다.
/// </summary>
[System.Runtime.CompilerServices.InlineArray(Count)]
public struct KnightStance
{
    public const int Count = 37;
    /// <summary>몸 자리 · 골반 · 가슴 · 고개(숙임, 돌림, 기울임) · 손(가슴에서 잰 방위, 높이, 거리) · 칼날(방위, 높이, 날을 세운 각) · 발(자리, 든 높이, 돌림, 숙임) ·
    /// 온몸의 구름(앞으로)과 돌기(왼쪽으로) · 옆으로 옮겨 간 길 · 왼손을 자루에서 놓은 정도와 그 팔이 뻗은 쪽(방위, 높이) ·
    /// 칼끝이 땅에 박힌 정도와 그 자리(발밑 기준). 자리는 악보에 적지 않고 <see cref="GateKnightBody.Pose"/> 가 내려찍은 곳으로 채운다.</summary>
    public const int Px = 0, Py = 1, Pz = 2, Hp = 3, Hy = 4, Hr = 5, Cp = 6, Cy = 7, Cr = 8, Kp = 9, Ky = 10, Kr = 11,
        Ha = 12, He = 13, Hl = 14, Ba = 15, Be = 16, Bl = 17, Rx = 18, Ry = 19, Rz = 20, Rw = 21, Rt = 22, Lx = 23, Ly = 24, Lz = 25, Lw = 26, Lt = 27,
        Fl = 28, Sp = 29, Wx = 30, Lo = 31, La = 32, Le = 33, St = 34, Sx = 35, Sy = 36;
    public static readonly string[] Names =
        ["px", "py", "pz", "hp", "hy", "hr", "cp", "cy", "cr", "kp", "ky", "kr", "ha", "he", "hl", "ba", "be", "bl", "rx", "ry", "rz", "rw", "rt", "lx", "ly", "lz", "lw", "lt",
         "fl", "sp", "wx", "lo", "la", "le", "st", "sx", "sy"];

    private float _e0;

    public static KnightStance Mix(in KnightStance a, in KnightStance b, float t)
    {
        var o = a;
        for (var i = 0; i < Count; i++) o[i] = a[i] + (b[i] - a[i]) * t;
        // 한 바퀴를 돌고 난 몸은 돌기 전과 같다. 되감지 않게 가까운 쪽으로 잇는다.
        for (var i = Fl; i <= Sp; i++)
        {
            float d = b[i] - a[i];
            o[i] = a[i] + (d - 360f * MathF.Round(d / 360f)) * t;
        }
        // 박힌 자리는 박혀 있는 쪽의 것만 뜻이 있다.
        if (a[St] <= 0f || b[St] <= 0f) (o[Sx], o[Sy]) = a[St] > 0f ? (a[Sx], a[Sy]) : (b[Sx], b[Sy]);
        return o;
    }
}

/// <summary>
/// 문지기 기사의 뼈대(2026-12-27). 모형을 만든 도구와 같은 셈이라 미리보기 영상과 게임의 자세가 같고, 그림과 칼 판정이 같은 칼 자리를 읽는다.
/// 몸은 −y 를 보고 서며 +x 가 그의 왼쪽, +z 가 위다. 원점은 발밑이다.
/// </summary>
public static class GateKnightRig
{
    /// <summary>모형 단위 하나의 길이(땅 기준 px).</summary>
    public const float Unit = 9.1f;
    /// <summary>칼끝에서 잰 왼손·오른손 자리와 자루 가운데.</summary>
    private const float LeftGrip = 12.05f, RightGrip = 13.70f, Middle = 12.87f;
    private const float Girth = 1.16f;
    /// <summary>내려찍은 칼끝이 땅에 파묻힌 깊이.</summary>
    private const float Buried = .7f;

    /// <summary>모형 그림의 화소 자리(가로, 깊이, 세로) → 모형 자리.</summary>
    public static Vector3 Mark(float x, float s, float z) => new((x - 512f) / 100f, (s - 520f) / 100f, (1508f - z) / 100f);

    private readonly record struct Joints(Vector3 S, Vector3 E, Vector3 W, Vector3 H, Vector3 K, Vector3 A);
    private static readonly Joints[] Rest = [Side(1f), Side(-1f)];
    private static Joints Side(float m)
    {
        return new(J(222, 560, 205), J(128, 540, 500), J(80, 522, 708), J(345, 520, 740), J(332, 500, 1010), J(310, 520, 1335));
        Vector3 J(float x, float s, float z) => Mark(x, s, z) * new Vector3(m, 1f, 1f);
    }

    /// <summary>발목·무릎·어깨처럼 천이 부딪히는 자리를 재는 쪽이 쓴다.</summary>
    public static (Vector3 Shoulder, Vector3 Elbow, Vector3 Wrist, Vector3 Hip, Vector3 Knee, Vector3 Ankle) RestOf(int side)
    {
        var r = Rest[side];
        return (r.S, r.E, r.W, r.H, r.K, r.A);
    }

    /// <summary>방위와 높이(도) → 쪽.</summary>
    public static Vector3 Toward(float az, float el)
    {
        var (sa, ca) = MathF.SinCos(az * MathF.PI / 180f);
        var (se, ce) = MathF.SinCos(el * MathF.PI / 180f);
        return new(sa * ce, -ca * ce, se);
    }

    /// <summary>석상으로 서서 칼집을 짚고 있을 때. 땅에 꽂은 칼집에서 곧게 뽑는 동안은 손이 그 줄을 따라간다.</summary>
    /// <param name="Plant">칼집이 땅에 꽂힌 정도(0 = 아직 칼과 함께 들고 있다).</param>
    /// <param name="Along">손이 칼집의 줄을 따라가는 정도.</param>
    /// <param name="Height">그 줄 위의 손 높이.</param>
    /// <param name="Join">칼집을 짚던 오른손이 자루로 옮겨 온 정도.</param>
    public readonly record struct Draw(float Plant, bool Planted, float Along, float Height, float Join);

    /// <summary>칼집이 꽂힌 자리(몸 기준)와 땅에 박힌 깊이.</summary>
    public static readonly Vector2 SheathAt = new(-.4f, -4.1f);
    public const float SheathSunk = 2.2f;
    // 칼집의 납작한 면이 보는 쪽. 옆날만 보이면 막대기 같아서 앞에서 비스듬히 보이게 돌려 꽂는다.
    private static readonly Vector3 SheathFace = Toward(40f, 0f);
    public static KnightBone SheathBone => new(Vector3.Cross(Vector3.UnitZ, SheathFace), -SheathFace, Vector3.UnitZ, new(SheathAt, -SheathSunk));

    /// <summary>자세를 뼈로 푼다. 칼집은 <paramref name="draw"/> 가 있을 때만 이 몸에 딸려 있다.</summary>
    public static void Solve(in KnightStance v, Span<KnightBone> m, Draw? draw = null)
    {
        var waist = Mark(512, 500, 570);
        var hip = KnightBone.Move(new(v[KnightStance.Px], v[KnightStance.Py], v[KnightStance.Pz])) *
                  KnightBone.About(waist, KnightBone.Euler(v[KnightStance.Hp], v[KnightStance.Hy], v[KnightStance.Hr]));
        m[KnightBones.Hip] = hip;
        m[KnightBones.Keys] = KnightBone.Move(new(.35f, -.1f, -.1f)) * hip;
        var chest = hip * KnightBone.About(waist, KnightBone.Euler(v[KnightStance.Cp], v[KnightStance.Cy], v[KnightStance.Cr]));
        m[KnightBones.Chest] = chest;
        m[KnightBones.Neck] = chest * KnightBone.Move(new(-.2f, -.05f, .05f)) * KnightBone.About(Mark(512, 500, 260), KnightBone.Euler(0f, -8f, 0f));
        m[KnightBones.Head] = m[KnightBones.Helm] = chest * KnightBone.Move(new(-.36f, -.36f, -.27f)) *
            KnightBone.About(Mark(512, 500, 190), KnightBone.Euler(v[KnightStance.Kp], v[KnightStance.Ky], v[KnightStance.Kr]) * KnightBone.Scale(.99f));
        for (var side = 0; side < 2; side++) Leg(v, m, hip, side);
        Arms(v, m, draw);
        if (v[KnightStance.Fl] == 0f && v[KnightStance.Sp] == 0f) return;
        // 온몸이 구르거나 돈다. 발까지 함께 움직인다.
        var foot = new Vector3(v[KnightStance.Px], v[KnightStance.Py], 0f);
        var all = KnightBone.About(foot, KnightBone.Yaw(v[KnightStance.Sp] * MathF.PI / 180f)) *
                  KnightBone.About(foot + new Vector3(0f, 0f, v[KnightStance.Pz] + Core), KnightBone.Euler(v[KnightStance.Fl], 0f, 0f));
        foreach (ref var bone in m) bone = all * bone;
    }

    // 몸이 구르는 가운데의 높이(명치 아래)
    private const float Core = 8.6f;

    private static void Leg(in KnightStance v, Span<KnightBone> m, in KnightBone root, int side)
    {
        var r = Rest[side];
        int f = side == 0 ? KnightStance.Rx : KnightStance.Lx;
        var ankle = new Vector3(v[f], v[f + 1], 1.73f + v[f + 2]);
        float turn = v[f + 3];
        var pole = Toward(turn + (side == 0 ? -6f : 6f), 0f);
        var hip = root.At(r.H);
        var (knee, foot) = Reach(hip, ankle, (r.K - r.H).Length(), (r.A - r.K).Length(), pole);
        var hint = -Vector3.UnitY;
        var thigh = KnightBone.Frame(knee - hip, pole) * KnightBone.Frame(r.K - r.H, hint).Transposed;
        var shin = KnightBone.Frame(foot - knee, pole) * KnightBone.Frame(r.A - r.K, hint).Transposed;
        m[KnightBones.Of(side, KnightBones.Thigh)] = Hang(hip, thigh, r.H);
        m[KnightBones.Of(side, KnightBones.Knee)] = Hang(knee, KnightBone.Mix(thigh, shin, .5f), r.K);
        m[KnightBones.Of(side, KnightBones.Shin)] = Hang(knee, shin, r.K);
        m[KnightBones.Of(side, KnightBones.Foot)] = Hang(foot, KnightBone.Euler(v[f + 4], turn, 0f), r.A);
        var plate = root.Rotation.Transposed * thigh;
        m[side == 0 ? KnightBones.TassetR : KnightBones.TassetL] = root * KnightBone.About(r.H, KnightBone.Mix(KnightBone.Identity, plate, .45f));
    }

    private static void Arms(in KnightStance v, Span<KnightBone> m, Draw? draw)
    {
        var chest = m[KnightBones.Chest];
        // 칼: 가슴에서 잰 손 자리와 칼끝이 가리키는 쪽
        var hold = chest.At(Mark(512, 470, 265)) + Toward(v[KnightStance.Ha], v[KnightStance.He]) * v[KnightStance.Hl];
        var d = Toward(v[KnightStance.Ba], v[KnightStance.Be]);
        var (sa, ca) = MathF.SinCos(v[KnightStance.Ba] * MathF.PI / 180f);
        var (sl, cl) = MathF.SinCos(v[KnightStance.Bl] * MathF.PI / 180f);
        var side = new Vector3(ca, sa, 0f);
        // 땅에 박힌 칼끝은 몸이 꺼지고 비틀려도 그 자리에 남는다. 손이 칼을 따라간다.
        float stuck = Math.Clamp(v[KnightStance.St], 0f, 1f);
        var held = new Vector3(v[KnightStance.Sx], v[KnightStance.Sy], -Buried);
        var aimed = d;
        Stick(ref hold, ref d);
        var face = Vector3.Normalize(Vector3.Cross(side, d)) * cl + side * sl;
        if (draw is { } pull)
        {
            float w = pull.Along;
            hold = Vector3.Lerp(hold, new(SheathAt, pull.Height), w);
            d = Vector3.Normalize(Vector3.Lerp(d, -Vector3.UnitZ, w));
            var s = Vector3.Lerp(side, SheathFace, w);
            s = Vector3.Normalize(s - d * Vector3.Dot(s, d));
            face = Vector3.Lerp(face, s, w);
        }
        var z = -d;
        var x = Vector3.Normalize(Vector3.Cross(z, face));
        Vector3 rightRoot = new(-.30f, -.12f, -.45f), leftRoot = new(-.10f, 0f, 0f);
        float free = Math.Clamp(v[KnightStance.Lo], 0f, 1f);
        // 두 팔이 닿는 데까지 당긴다.
        for (var i = 0; i < 4; i++)
        {
            Pull(ref hold, z, chest.At(leftRoot + Rest[1].S), LeftGrip, 1f - free);
            Pull(ref hold, z, chest.At(rightRoot + Rest[0].S), RightGrip, 1f);
            if (stuck <= 0f) continue;
            Stick(ref hold, ref d);
            z = -d;
            x = Vector3.Normalize(Vector3.Cross(z, face));
        }
        var sword = new KnightBone(x, Vector3.Cross(z, x), z, hold - z * Middle);
        m[KnightBones.Sword] = sword;
        Vector3 left = sword.At(new(0f, 0f, LeftGrip)), right = sword.At(new(0f, 0f, RightGrip)), rightAxis = -z, leftAxis = z;
        Vector3 leftPole = new(.75f, .35f, -.75f), rightPole = new(-.75f, .35f, -.75f);
        if (draw is { } p)
        {
            var sheath = p.Planted ? SheathBone : sword;
            m[KnightBones.Sheath] = sheath;
            // 처음에는 오른손으로 칼집을 짚고 있다가 뽑은 칼의 자루로 옮긴다.
            float g = p.Join, arc = MathF.Sin(g * MathF.PI);
            var rested = sheath.At(new(0f, 0f, 7.42f + 1.05f * p.Plant));
            rightAxis = Vector3.Normalize(Vector3.Normalize(sheath.Z) * (1f - g) + rightAxis * g - Vector3.UnitY * arc * .8f);
            right = Vector3.Lerp(rested, right, g) + new Vector3(-1.2f, -.5f, 0f) * arc;
            leftPole = Vector3.Lerp(new(.45f, .15f, -1f), leftPole, p.Plant);
            rightPole = Vector3.Lerp(new(-1f, .45f, .1f), rightPole, g);
        }
        if (free > 0f)
        {
            // 한 손으로 휘두를 때 왼팔은 벌려 몸의 균형을 잡는다.
            var root = chest.At(leftRoot + Rest[1].S);
            var open = root + Toward(v[KnightStance.La], v[KnightStance.Le]) * 5.2f;
            var bow = Vector3.Cross(Vector3.Normalize(left - root), Vector3.Normalize(open - root));
            left = Vector3.Lerp(left, open, free) + Vector3.UnitY * (-.9f * MathF.Sin(free * MathF.PI) * MathF.Min(1f, bow.Length()));
            leftAxis = Vector3.Normalize(Vector3.Lerp(z, Vector3.Normalize(chest.Z * .8f - chest.Y * .6f), free));
        }
        Arm(m, 1, leftRoot, left, leftAxis, leftPole);
        Arm(m, 0, rightRoot, right, rightAxis, rightPole);

        void Stick(ref Vector3 hold, ref Vector3 d)
        {
            if (stuck <= 0f) return;
            var to = Vector3.Normalize(held - hold);
            hold = Vector3.Lerp(hold, held - to * Middle, stuck);
            d = Vector3.Normalize(Vector3.Lerp(aimed, to, stuck));
        }

        static void Pull(ref Vector3 hold, Vector3 z, Vector3 shoulder, float grip, float share)
        {
            var e = hold + z * (grip - Middle) - shoulder;
            float over = e.Length() - ((3f + 2.08f) * Girth + .72f);
            if (over > 0f) hold -= Vector3.Normalize(e) * (over * share);
        }
    }

    private static void Arm(Span<KnightBone> m, int side, Vector3 root, Vector3 hand, Vector3 axis, Vector3 pole)
    {
        var r = Rest[side];
        bool isRight = side == 0;
        var girth = KnightBone.Scale(Girth);
        var chest = m[KnightBones.Chest] * KnightBone.Move(root);
        var shoulder = chest.At(r.S);
        float upper = (r.E - r.S).Length() * Girth, lower = (r.W - r.E).Length() * Girth, wrist = (isRight ? .98f : .85f) * Girth;
        axis = Vector3.Normalize(axis);
        var back = Square(shoulder + pole * 2f - hand);
        var elbow = Vector3.Zero;
        for (var i = 0; i < 6; i++)
        {
            (elbow, _) = Reach(shoulder, hand + back * wrist, upper, lower, pole);
            back = Square(elbow - hand);
        }
        (elbow, var w) = Reach(shoulder, hand + back * wrist, upper, lower, pole);
        var hint = new Vector3(isRight ? -1f : 1f, 0f, 0f);
        var ua = KnightBone.Frame(elbow - shoulder, pole) * KnightBone.Frame(r.E - r.S, hint).Transposed;
        var fa = KnightBone.Frame(w - elbow, pole) * KnightBone.Frame(r.W - r.E, hint).Transposed;
        var body = chest.Rotation;
        // 어깨 갑옷은 층마다 조금씩 더 팔을 따라간다.
        ReadOnlySpan<float> follow = isRight ? [.40f, .55f, .72f, .88f, 1f] : [.25f, .4f, .6f, .88f, 1f];
        for (var i = 0; i < follow.Length; i++) m[KnightBones.Of(side, KnightBones.Shoulder + i)] = Hang(shoulder, KnightBone.Mix(body, ua, follow[i]) * girth, r.S);
        m[KnightBones.Of(side, KnightBones.Elbow)] = Hang(elbow, KnightBone.Mix(ua, fa, .5f) * girth, r.E);
        m[KnightBones.Of(side, KnightBones.Fore)] = Hang(elbow, fa * girth, r.E);
        var grip = new KnightBone(axis, back, Vector3.Cross(axis, back), hand);
        m[KnightBones.Of(side, KnightBones.Grip)] = grip * girth;
        var along = fa.Turn(Vector3.Normalize(r.W - r.E));
        var bent = KnightBone.From(Between(along, -back)) * fa;
        m[KnightBones.Of(side, KnightBones.Hand)] = Hang(w, KnightBone.Mix(fa, bent, .6f) * girth, r.W);

        Vector3 Square(Vector3 q) => Vector3.Normalize(q - axis * Vector3.Dot(q, axis));
    }

    private static KnightBone Hang(Vector3 at, in KnightBone turn, Vector3 rest) => new(turn.X, turn.Y, turn.Z, at - turn.Turn(rest));

    // 두 마디로 닿는다. 가운데 마디는 pole 쪽으로 굽는다.
    private static (Vector3 Mid, Vector3 End) Reach(Vector3 from, Vector3 to, float a, float b, Vector3 pole)
    {
        var d = to - from;
        float len = MathF.Min(d.Length(), (a + b) * .998f);
        d = Vector3.Normalize(d);
        var p = Vector3.Normalize(pole - d * Vector3.Dot(pole, d));
        float c = Math.Clamp((a * a + len * len - b * b) / (2f * a * len), -1f, 1f);
        return (from + d * a * c + p * a * MathF.Sqrt(1f - c * c), from + d * len);
    }

    private static Quaternion Between(Vector3 a, Vector3 b)
    {
        float dot = Vector3.Dot(a, b);
        if (dot < -.9999f) return Quaternion.CreateFromAxisAngle(Vector3.Normalize(Vector3.Cross(a, MathF.Abs(a.X) < .9f ? Vector3.UnitX : Vector3.UnitY)), MathF.PI);
        var c = Vector3.Cross(a, b);
        return Quaternion.Normalize(new(c, 1f + dot));
    }
}
