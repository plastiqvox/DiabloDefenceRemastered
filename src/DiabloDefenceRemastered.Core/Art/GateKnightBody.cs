using DiabloDefenceRemastered.Core.Geometry;
using System.Globalization;

namespace DiabloDefenceRemastered.Core.Art;

/// <summary>문지기 기사의 몸짓. <c>ActionState.Stage</c> 에 담긴다.</summary>
public enum KnightMove : byte
{
    None,
    /// <summary>석상으로 서 있다.</summary>
    Statue,
    /// <summary>깨어나 칼집을 땅에 꽂고 칼을 뽑는다.</summary>
    Wake,
    /// <summary>올려 베고 돌아 벤다 · 물러섰다 찌르고 비틀어 뺀다 · 늦게 내려찍고 긁어 올린다 · 공중제비로 내려찍는다 · 발을 구르고 한 바퀴 쓸어 벤다 · 몰아친다.</summary>
    Cuts, Thrust, Late, Leap, Stomp, Triple,
    /// <summary>칼을 끌며 달려와 벤다 · 옆으로 빠지며 벤다.</summary>
    Rush, Slip,
    /// <summary>투구가 떨어지고 팔이 나온다.</summary>
    Unhelm,
    /// <summary>베고 손으로 훑는다 · 땅에서 손이 솟는다 · 손바닥으로 내려친다 · 공중제비를 세 번 잇는다.</summary>
    Sweep, Burrow, Flail, Flips,
    Die,
}

/// <summary>칼이나 몸이 닿으면 맞는 동안. 피해는 기본 피해에 곱한다.</summary>
/// <param name="Line">앞으로 뻗은 선으로 닿는가(내려찍기와 찌르기). 아니면 몸 둘레를 쓸어 간다.</param>
public readonly record struct KnightBlow(float On, float Off, float Damage, float Knock, bool Line = false);

/// <summary>칼이나 발이 땅을 때리는 때와 자리(동작을 시작한 곳 기준, 모형 단위).</summary>
/// <param name="Burst">땅이 터져 맞는 반경(땅 기준 px). 0 이면 울리기만 한다.</param>
/// <param name="Crater">땅이 깨져 보이는 넓이(px).</param>
/// <param name="Round">금이 둥글게 퍼지는가. 아니면 보는 쪽으로 뻗는다.</param>
public readonly record struct KnightSlam(float T, float X, float Y, float Burst, float Crater, bool Round = false);

/// <summary>뛰거나 미끄러져 들어가는 동안과 그동안 나아가는 길. 상대가 가깝거나 멀면 이 길만 줄이고 늘린다.</summary>
/// <param name="Reach">멈춘 자리에서 칼이 닿는 거리의 안쪽(모형 단위).</param>
public readonly record struct KnightGlide(float From, float To, float Way, float Reach, float Least, float Most);

/// <summary>칼 콤보 끝에 목의 손이 덧치는 방법.</summary>
public enum KnightEncore : byte
{
    None,
    /// <summary>손바닥으로 상대가 선 자리를 내려친다.</summary>
    Slap,
    /// <summary>손톱으로 바닥을 긁으며 앞을 지나 올려 챈다.</summary>
    Rake,
}

/// <summary>덧치는 손이 그림에 넘기는 것.</summary>
/// <param name="Since">친 뒤 지난 시간(초, 치기 전이면 음수).</param>
/// <param name="At">내려칠 자리나 긁을 쪽에 있는 상대의 자리(모형 바닥, 월드).</param>
public readonly record struct KnightEncoreCue(KnightEncore Kind, float Since, Vector2 At);

/// <summary>동작 하나의 악보. 도구가 만든 <see cref="GateKnightMoves"/> 에 담긴다.</summary>
/// <param name="Keys">줄마다 자세의 수 하나: 이름과 <c>때:값</c> 들. 적지 않은 수는 겨눈 자세 그대로다.</param>
/// <param name="Neck">떨어진 투구의 자리와 기울기.</param>
/// <param name="Aims">상대 쪽으로 돌아서는 동안과 그 빠르기(라디안/초).</param>
/// <param name="Chain">자세를 되찾기 전에 다음 동작으로 이을 수 있는 때(초). 0 이면 끝까지 되찾는다.</param>
internal sealed record KnightSheet(KnightMove Move, float Length, float Chain, KnightBlow[] Blows, KnightSlam[] Slams, (float From, float To, float Rate)[] Aims, string Keys, string Neck = "", KnightGlide Glide = default);

/// <summary>
/// 기사의 동작 시간과 닿는 자리(2026-12-27). 그림과 판정이 같은 표(<see cref="GateKnightMoves"/>)와 같은 뼈대 셈(<see cref="GateKnightRig"/>)을 읽어, 보이는 칼날이 몸을 지나가야 맞는다.
/// 동작마다 몸이 앞으로 나아가는 길도 표에 있다(<see cref="Way"/>). 규칙은 그만큼 적을 옮기고, 그림은 그만큼 되돌려 그려 디딘 발이 미끄러지지 않는다.
/// </summary>
public static class GateKnightBody
{
    /// <summary>하던 자세에서 새 동작으로 이만큼 동안 이어진다(초).</summary>
    public const float Settle = .26f;
    /// <summary>칼집을 꽂는 때, 칼이 빠져나오는 때, 투구가 떨어지는 때(초).</summary>
    public const float PlantAt = 2f, DrawAt = 2.55f, BurstAt = 1.55f;
    /// <summary>목의 테두리를 움켜쥔 손이 팔을 끌어내기 시작하는 때(초).</summary>
    public const float EmergeAt = BurstAt + 1.10f;
    /// <summary>땅에서 솟는 첫 손의 때, 다음까지의 간격, 수, 땅이 들썩이기 시작하고 솟기까지, 솟아 있는 동안(초).</summary>
    public const float SpikeAt = 1.5f, SpikeEvery = .5f, SpikeSwell = .5f, SpikeStay = 1f;
    public const int Spikes = 4;
    /// <summary>손으로 훑는 때와 손바닥이 닿는 때(초), 그 길이(모형 단위).</summary>
    public const float LashAt = 1.33f, FlailAt = 1.16f, LashReach = 15.5f;

    private const float DrawFrom = 1.5f, DrawTo = 3.12f, JoinAt = 2.72f;

    // 넘치지 않는 매끄러운 이음(이웃 기울기의 조화 평균)
    private sealed class Track
    {
        private readonly float[] _t, _y, _m;

        public Track(float[] t, float[] y)
        {
            (_t, _y, _m) = (t, y, new float[t.Length]);
            for (var i = 1; i < t.Length - 1; i++)
            {
                float h0 = t[i] - t[i - 1], h1 = t[i + 1] - t[i], d0 = (y[i] - y[i - 1]) / h0, d1 = (y[i + 1] - y[i]) / h1;
                if (d0 * d1 <= 0f) continue;
                float a = 2f * h1 + h0, b = h1 + 2f * h0;
                _m[i] = (a + b) / (a / d0 + b / d1);
            }
        }

        public float At(float t)
        {
            if (t <= _t[0]) return _y[0];
            if (t >= _t[^1]) return _y[^1];
            var i = 0;
            while (t > _t[i + 1]) i++;
            float h = _t[i + 1] - _t[i], s = (t - _t[i]) / h, r = 1f - s;
            return _y[i] * (1f + 2f * s) * r * r + _m[i] * h * s * r * r + _y[i + 1] * s * s * (3f - 2f * s) + _m[i + 1] * h * s * s * (s - 1f);
        }
    }

    // 자세의 수마다 앞당기는 시간(초). 고개가 먼저 보고, 골반이 돌고, 가슴이 따르고, 손이 끌려온 뒤 칼끝이 온다.
    private static readonly float[] Lead = Leads();
    private static float[] Leads()
    {
        var lead = new float[KnightStance.Count];
        foreach (var c in (ReadOnlySpan<int>)[KnightStance.Kp, KnightStance.Ky, KnightStance.Kr]) lead[c] = .06f;
        foreach (var c in (ReadOnlySpan<int>)[KnightStance.Hp, KnightStance.Hy, KnightStance.Hr]) lead[c] = .05f;
        foreach (var c in (ReadOnlySpan<int>)[KnightStance.Cp, KnightStance.Cy, KnightStance.Cr]) lead[c] = .022f;
        foreach (var c in (ReadOnlySpan<int>)[KnightStance.La, KnightStance.Le]) lead[c] = -.03f;
        return lead;
    }

    private const int Moves = (int)KnightMove.Die + 1;
    private static readonly KnightStance GuardStance = Read(GateKnightMoves.Guard);
    private static readonly KnightSheet?[] Sheets = new KnightSheet?[Moves];
    private static readonly Track?[][] Tracks = new Track?[Moves][];
    private static readonly Track[]?[] Necks = new Track[]?[Moves];
    private static readonly Track DrawHeight = new([0f, 2.35f, 2.6f, 3f, 3.2f, 9f], [10.67f, 10.67f, 11.6f, 18.9f, 19.2f, 19.2f]);
    /// <summary>내려치는 손바닥의 길을 재는 자리(목 뿌리에서)와 기울기.</summary>
    private static readonly float[] NeckRest = [.55f, -1.9f, 3.5f, 16f, 0f, -6f];

    static GateKnightBody()
    {
        foreach (var sheet in GateKnightMoves.All)
        {
            int m = (int)sheet.Move;
            Sheets[m] = sheet;
            var tracks = Tracks[m] = new Track?[KnightStance.Count];
            foreach (var line in sheet.Keys.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                var marks = words[1..].Select(w => w.Split(':')).ToArray();
                tracks[Array.IndexOf(KnightStance.Names, words[0])] = new Track([.. marks.Select(q => Number(q[0]))], [.. marks.Select(q => Number(q[1]))]);
            }
            // 내려찍은 자리는 그때 칼이 땅에 닿은 곳이다.
            foreach (ref var slam in sheet.Slams.AsSpan())
            {
                if (!float.IsNaN(slam.X)) continue;
                var (hilt, tip) = Blade(sheet.Move, slam.T);
                if (tip.Z < 0f && hilt.Z > 0f) tip = Vector3.Lerp(tip, hilt, tip.Z / (tip.Z - hilt.Z));
                slam = slam with { X = tip.X, Y = tip.Y - Way(sheet.Move, slam.T) };
            }
            if (sheet.Neck.Length == 0) continue;
            var rows = sheet.Neck.Split('|').Select(s => s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Number).ToArray()).ToArray();
            Necks[m] = [.. Enumerable.Range(1, 6).Select(c => new Track([.. rows.Select(r => r[0])], [.. rows.Select(r => r[c])]))];
        }
        (PalmNear, PalmFar) = (Fall(PalmLeast), Fall(1f));

        static Vector2 Fall(float stretch)
        {
            Span<KnightBone> bones = stackalloc KnightBone[KnightBones.Count];
            GateKnightRig.Solve(Pose(KnightMove.Flail, FlailAt), bones);
            var at = KnightLimbs.Helm(bones, Neck(KnightMove.Flail, FlailAt, stretch), 0f, 0f).At(KnightLimbs.HelmHeart);
            return new(at.X, at.Y);
        }
    }

    // 가장 가까이 칠 때와 제 길이로 칠 때 손바닥이 떨어지는 자리. 그 사이는 배율에 곧게 비례한다.
    private const float PalmLeast = .4f, PalmMost = 1.08f;
    private static readonly Vector2 PalmNear, PalmFar;

    /// <summary>크게 내려치는 손바닥이 떨어지는 자리(그때의 발밑 기준, 모형 단위).</summary>
    public static Vector2 PalmAt(float stretch) => Vector2.Lerp(PalmNear, PalmFar, (stretch - PalmLeast) / (1f - PalmLeast));

    private static float Number(string s) => float.Parse(s, CultureInfo.InvariantCulture);

    private static KnightStance Read(string text)
    {
        KnightStance s = default;
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = word.IndexOf('=');
            s[Array.IndexOf(KnightStance.Names, word[..eq])] = Number(word[(eq + 1)..]);
        }
        return s;
    }

    /// <summary>싸울 때의 겨눈 자세.</summary>
    public static ref readonly KnightStance Guard => ref GuardStance;

    /// <summary>동작 하나의 길이(초). 석상은 끝이 없다.</summary>
    public static float Length(KnightMove move) => Sheets[(int)move]?.Length ?? float.PositiveInfinity;

    /// <summary>자세를 되찾기 전에 다음 동작으로 이을 수 있는 때(초). 0 이면 끝까지 되찾는다.</summary>
    public static float Chain(KnightMove move) => Sheets[(int)move]?.Chain ?? 0f;

    /// <summary>맞는 동안. 훑는 손·솟는 손·내려치는 손바닥은 자리를 따로 잰다.</summary>
    public static ReadOnlySpan<KnightBlow> Blows(KnightMove move) => Sheets[(int)move]?.Blows;

    /// <summary>칼이나 발, 손이 땅을 때리는 때와 자리(나아간 길은 빼지 않았다).</summary>
    public static ReadOnlySpan<KnightSlam> Slams(KnightMove move) => Sheets[(int)move]?.Slams;

    /// <summary>그때 상대 쪽으로 돌아서는 빠르기(라디안/초). 때리기 직전에는 굳어 비켜난 상대를 놓친다.</summary>
    public static float Aim(KnightMove move, float t)
    {
        if (Sheets[(int)move] is { } sheet)
            foreach (var (from, to, rate) in sheet.Aims)
                if (t >= from && t < to) return rate;
        return 0f;
    }

    /// <summary><paramref name="from"/> 과 <paramref name="to"/> 사이에 아직 상대 쪽으로 돌아서는가.</summary>
    public static bool Aims(KnightMove move, float from, float to)
    {
        if (Sheets[(int)move] is { } sheet)
            foreach (var aim in sheet.Aims)
                if (aim.To > from && aim.From < to) return true;
        return false;
    }

    /// <summary>늘이고 줄일 수 있는 길의 배율. 칼끝이 상대에게 닿도록 고른다. 손바닥으로 내려칠 때는 손이 뻗는 길의 배율이다.</summary>
    public static float Stretch(KnightMove move, float distance)
    {
        if (move == KnightMove.Flail)
            return Math.Clamp(MathX.Lerp(PalmLeast, 1f, (distance / GateKnightRig.Unit - Way(move, FlailAt) + PalmNear.Y) / (PalmNear.Y - PalmFar.Y)), PalmLeast, PalmMost);
        if (Sheets[(int)move]?.Glide is not { Way: > 0f } glide) return 1f;
        return Math.Clamp((distance / GateKnightRig.Unit - glide.Reach) / glide.Way, glide.Least, glide.Most);
    }

    // 내려치는 손이 배율만큼 더 나가거나 덜 나가는 길(모형 단위)
    private const float PathFar = 20.5f;

    private static float Extra(KnightMove move, float t, float stretch)
    {
        if (Sheets[(int)move]?.Glide is not { Way: > 0f } glide || t <= glide.From) return 0f;
        float q = Math.Clamp((t - glide.From) / (glide.To - glide.From), 0f, 1f);
        return (stretch - 1f) * glide.Way * q * q * (3f - 2f * q);
    }

    private static float Value(KnightMove move, int c, float t) => Tracks[(int)move]?[c]?.At(t) ?? GuardStance[c];

    private static bool Stays(KnightMove move) => move is KnightMove.None or KnightMove.Statue or KnightMove.Wake or KnightMove.Die or KnightMove.Unhelm;

    /// <summary>그때까지 몸이 나아간 길(모형 단위, 뒤로 물러나면 음수).</summary>
    public static float Way(KnightMove move, float t, float stretch = 1f) => Stays(move) ? 0f : -Value(move, KnightStance.Py, t) + Extra(move, t, stretch);

    /// <summary>그때까지 몸이 옆으로 옮겨 간 길(모형 단위, 그의 왼쪽이 +). 옆으로 빠지는 동작은 배율의 부호가 쪽이다.</summary>
    public static float Aside(KnightMove move, float t, float stretch = 1f) => Stays(move) ? 0f : Value(move, KnightStance.Wx, t) * Mirror(move, stretch);

    private static float Mirror(KnightMove move, float stretch) => move == KnightMove.Slip && stretch < 0f ? -1f : 1f;

    /// <summary>그때의 자세. 발밑(나아간 자리)을 원점으로 돌려준다.</summary>
    public static KnightStance Pose(KnightMove move, float t, float stretch = 1f)
    {
        if (move == KnightMove.Statue) (move, t) = (KnightMove.Wake, 0f);
        if (Sheets[(int)move] is null) return GuardStance;
        KnightStance s = default;
        bool loose = move is not (KnightMove.Wake or KnightMove.Die);
        for (var c = 0; c < KnightStance.Count; c++) s[c] = Value(move, c, loose ? t + Lead[c] : t);
        if (Stays(move)) return s;
        float back = -Value(move, KnightStance.Py, t), aside = s[KnightStance.Wx], mirror = Mirror(move, stretch);
        foreach (var c in (ReadOnlySpan<int>)[KnightStance.Py, KnightStance.Ry, KnightStance.Ly]) s[c] += back;
        foreach (var c in (ReadOnlySpan<int>)[KnightStance.Px, KnightStance.Rx, KnightStance.Lx]) s[c] = GuardStance[c] + (s[c] - aside - GuardStance[c]) * mirror;
        s[KnightStance.Hr] *= mirror;
        s[KnightStance.Cr] *= mirror;
        s[KnightStance.Wx] = 0f;
        if (s[KnightStance.St] > 0f && Stuck(move, t) is { } slam)
            // 박힌 뒤로 몸이 나아간 만큼 칼끝은 뒤에 남는다. 뛰어드는 길은 박히기 전에 끝나므로 배율을 보지 않는다.
            (s[KnightStance.Sx], s[KnightStance.Sy]) = (slam.X * mirror, slam.Y + Way(move, t));
        return s;
    }

    private static KnightSlam? Stuck(KnightMove move, float t)
    {
        KnightSlam? last = null;
        foreach (var slam in Slams(move))
            if (slam.T <= t) last = slam;
        return last;
    }

    /// <summary>맞은 쪽으로 상체가 젖혀진다. 공격하는 동안에는 고개만 젖힌다. 가슴까지 젖히면 칼이 판정과 궤적에서 벗어난다.</summary>
    /// <param name="push">화면에서 밀린 만큼(px, <see cref="CryptCombatArt.Flinch"/>).</param>
    public static void Jolt(ref KnightStance s, Vector2 push, float yaw, bool acting)
    {
        var (sin, cos) = MathF.SinCos(yaw);
        var ground = new Vector2(push.X, -push.Y * FacingMath.IsoYScale);
        ground *= push.Length() / ground.Length();
        float left = ground.X * cos + ground.Y * sin, back = ground.Y * cos - ground.X * sin;
        if (!acting)
        {
            s[KnightStance.Cp] -= back * JoltChest;
            s[KnightStance.Cr] += left * JoltChest;
        }
        s[KnightStance.Kp] -= back * JoltHead;
        s[KnightStance.Kr] += left * JoltHead;
    }

    /// <summary>덧치는 손바닥에 윗몸의 무게를 싣는다. 손을 들 때 조금 젖히고 내려칠 때 그쪽으로 숙인다. 칼은 이미 다 휘둘렀으므로 판정은 그대로다.</summary>
    /// <param name="to">발밑에서 내려칠 자리까지(모형 바닥).</param>
    public static void Heave(ref KnightStance s, in KnightEncoreCue encore, Vector2 to, float yaw)
    {
        if (encore.Kind != KnightEncore.Slap) return;
        float t = encore.Since, bend = 22f * Ease(-.17f, .04f, t) * (1f - Ease(.30f, .72f, t)) - 9f * Ease(-.50f, -.26f, t) * (1f - Ease(-.18f, -.04f, t)), turn = MathF.Atan2(to.X, -to.Y) - yaw;
        s[KnightStance.Cp] += bend * MathF.Cos(turn);
        s[KnightStance.Cr] += bend * .7f * MathF.Sin(turn);
    }
    private const float JoltChest = 1.5f, JoltHead = 2.4f;      // 1px 밀릴 때 젖히는 각(도)

    /// <summary>깨어나는 동안 칼집을 짚고 칼을 뽑는 손.</summary>
    public static GateKnightRig.Draw? Drawing(KnightMove move, float t)
    {
        if (move == KnightMove.Statue) return new(0f, false, 0f, 10.67f, 0f);
        if (move != KnightMove.Wake) return null;
        float plant = Ease(DrawFrom, DrawFrom + .5f, t);
        return new(plant, t >= DrawFrom + .5f, plant * (1f - Ease(DrawTo, DrawTo + .3f, t)), DrawHeight.At(t), Ease(JoinAt, JoinAt + .38f, t));
    }

    /// <summary>떨어진 투구의 자리(목 뿌리에서 잰 옆, 앞−, 위)와 기울기(숙임, 돌림, 기울임).</summary>
    public static (Vector3 At, Vector3 Turn) Neck(KnightMove move, float t, float stretch = 1f)
    {
        if (Necks[(int)move] is not { } track) return (new(NeckRest[0], NeckRest[1], NeckRest[2]), new(NeckRest[3], NeckRest[4], NeckRest[5]));
        float ahead = track[1].At(t);
        // 내려치는 손이 멀리 뻗은 만큼만 줄이고 늘린다.
        if (move == KnightMove.Flail) ahead -= (stretch - 1f) * PathFar * Math.Clamp((-ahead - 4f) / 14f, 0f, 1f);
        return (new(track[0].At(t), ahead, track[2].At(t)), new(track[3].At(t), track[4].At(t), track[5].At(t)));
    }

    /// <summary>투구가 떨어져 나와 있는가.</summary>
    public static bool Unhelmed(KnightMove move, float t, int phase) => move == KnightMove.Unhelm ? t >= BurstAt : phase > 0;

    /// <summary>날의 뿌리와 칼끝(발밑 기준, 모형 단위). 뛰어드는 길을 늘이고 줄여도 발밑에서 본 칼은 같다.</summary>
    public static (Vector3 Hilt, Vector3 Tip) Blade(KnightMove move, float t)
    {
        Span<KnightBone> bones = stackalloc KnightBone[KnightBones.Count];
        GateKnightRig.Solve(Pose(move, t), bones, Drawing(move, t));
        ref readonly var sword = ref bones[KnightBones.Sword];
        return (sword.At(new(0f, 0f, Edge)), sword.T);
    }

    /// <summary>날의 길이와, 칼끝에서 그 줄로 더 베는 길이(모형 단위). 휘두르는 힘에 갈라진 바람까지 벤다. 궤적의 밝은 끝줄이 여기에 놓인다.</summary>
    public const float Edge = 10.4f, Keen = 3f;

    private const float Beat = 240f, Early = .08f;
    private static readonly (Vector3 Hilt, Vector3 Tip)[]?[,] Swings = new (Vector3, Vector3)[]?[Moves, 6];

    /// <summary><paramref name="n"/> 번째로 휘두르는 동안의 칼(<see cref="Blade"/> 와 같다). 그림이 한 화면에 수십 번 묻기 때문에 한 번 풀어 둔 것을 잇는다.</summary>
    public static (Vector3 Hilt, Vector3 Tip) Swing(KnightMove move, int n, float t)
    {
        var blow = Blows(move)[n];
        float from = blow.On - Early;
        var path = Swings[(int)move, n];
        if (path is null)
        {
            path = new (Vector3, Vector3)[(int)((blow.Off + Early - from) * Beat) + 2];
            for (var i = 0; i < path.Length; i++) path[i] = Blade(move, from + i / Beat);
            Swings[(int)move, n] = path;
        }
        float at = Math.Clamp((t - from) * Beat, 0f, path.Length - 1.001f);
        int k = (int)at;
        ref readonly var a = ref path[Math.Max(0, k - 1)];
        ref readonly var b = ref path[k];
        ref readonly var c = ref path[k + 1];
        ref readonly var d = ref path[Math.Min(path.Length - 1, k + 2)];
        return (Curve(a.Hilt, b.Hilt, c.Hilt, d.Hilt, at - k), Curve(a.Tip, b.Tip, c.Tip, d.Tip, at - k));

        static Vector3 Curve(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float q) =>
            b + (c - a + (2f * a - 5f * b + 4f * c - d + (3f * (b - c) + d - a) * q) * q) * (.5f * q);
    }

    /// <summary>휘두르는 길을 미리 풀어 둔다.</summary>
    public static void Warm()
    {
        for (var move = KnightMove.Cuts; move <= KnightMove.Die; move++)
            for (var n = 0; n < Blows(move).Length; n++) Swing(move, n, 0f);
    }

    /// <summary>몸 기준 자리(모형 단위)를 <paramref name="dir"/> 를 보고 선 몸의 바닥 자리(화면 px)로 돌린다.</summary>
    public static Vector2 Floor(Vector2 p, Vector2 dir)
    {
        var turned = KnightBone.Yaw(Yaw(dir)).Turn(new(p, 0f)) * GateKnightRig.Unit;
        return new(turned.X, -turned.Y / FacingMath.IsoYScale);
    }

    /// <summary>화면에서 보는 쪽 → 위에서 본 몸의 돌림(라디안).</summary>
    public static float Yaw(Vector2 dir) => MathF.Atan2(dir.X, dir.Y * FacingMath.IsoYScale);
    /// <summary>몸의 돌림 → 화면에서 보는 쪽(길이 1).</summary>
    public static Vector2 Look(float yaw) => Vector2.Normalize(new(MathF.Sin(yaw), MathF.Cos(yaw) / FacingMath.IsoYScale));

    private const float BladeWidth = 3f, Tall = 8.6f;

    /// <summary><paramref name="before"/>~<paramref name="now"/> 사이에 칼날이나 그 끝의 바람(<see cref="Keen"/>)이 <paramref name="hero"/> 의 몸을 지나갔는가. 머리 위로 지나간 날은 닿지 않는다.</summary>
    public static bool BladeTouches(KnightMove move, float before, float now, Vector2 foot, Vector2 dir, in KnightBlow blow, Vector2 hero, float radius)
    {
        if (now < blow.On || before > blow.Off) return false;
        for (var i = 0; i <= 4; i++)
        {
            var (a, b) = Blade(move, Math.Clamp(MathX.Lerp(before, now, i / 4f), blow.On, blow.Off));
            if (Sweeps(a, b, foot, dir, hero, radius)) return true;
        }
        return false;
    }

    // 날과 그 끝의 바람이 지금 몸에 닿아 있는가
    private static bool Sweeps(Vector3 a, Vector3 b, Vector2 foot, Vector2 dir, Vector2 hero, float radius)
    {
        b += (b - a) * (Keen / Edge);
        if (a.Z > Tall && b.Z > Tall) return false;
        if (a.Z > Tall) a = Vector3.Lerp(b, a, (Tall - b.Z) / (a.Z - b.Z));
        else if (b.Z > Tall) b = Vector3.Lerp(a, b, (Tall - a.Z) / (b.Z - a.Z));
        return Near(hero - foot, Floor(new(a.X, a.Y), dir), Floor(new(b.X, b.Y), dir)) < radius + BladeWidth;
    }

    /// <summary><paramref name="n"/> 번째 칼이 그 자리에 선 <paramref name="hero"/> 에게 처음 닿는 때. <paramref name="foot"/> 은 <paramref name="now"/> 의 발밑이다. 닿지 않으면 null 이다.</summary>
    public static float? Lands(KnightMove move, int n, float now, float stretch, Vector2 foot, Vector2 dir, Vector2 hero, float radius)
    {
        var blow = Blows(move)[n];
        for (float t = MathF.Max(now, blow.On); t <= blow.Off; t += 1f / 90f)
        {
            var (a, b) = Swing(move, n, t);
            var at = foot + Floor(new(Aside(move, t, stretch) - Aside(move, now, stretch), Way(move, now, stretch) - Way(move, t, stretch)), dir);
            if (Sweeps(a, b, at, dir, hero, radius)) return t;
        }
        return null;
    }

    private static readonly float[,] Reaches = new float[Moves, 6];

    /// <summary><paramref name="n"/> 번째 칼이 낮게 지나는 동안 발밑에서 가장 멀리 벤 거리(모형 단위, 끝의 바람까지).</summary>
    public static float Reach(KnightMove move, int n)
    {
        ref var far = ref Reaches[(int)move, n];
        if (far > 0f) return far;
        var blow = Blows(move)[n];
        for (float t = blow.On, best = 0f; t <= blow.Off; t += .01f)
        {
            var tip = Swing(move, n, t).Tip;
            if (tip.Z < Tall) best = MathF.Max(best, new Vector2(tip.X, tip.Y).Length());
            far = best + Keen;
        }
        return far;
    }

    /// <summary>훑는 손이 향한 쪽(몸 기준 방위, 도)과 뻗은 길이(모형 단위).</summary>
    public static (float Az, float Reach) Lash(float t)
    {
        float go = Ease(LashAt - .09f, LashAt + .16f, t);
        float open = t > LashAt - .12f ? .45f + .55f * MathF.Sin(Math.Clamp((t - LashAt + .12f) / .28f, 0f, 1f) * MathF.PI * .5f) : .42f;
        return (75f - 155f * go, LashReach * open);
    }

    /// <summary>훑는 손이 <paramref name="hero"/> 의 몸을 지나갔는가.</summary>
    public static bool LashTouches(float before, float now, Vector2 foot, Vector2 dir, Vector2 hero, float radius)
    {
        if (now < LashAt - .07f || before > LashAt + .15f) return false;
        for (var i = 0; i <= 3; i++)
        {
            var (az, reach) = Lash(MathX.Lerp(before, now, i / 3f));
            var tip = GateKnightRig.Toward(az, 0f) * reach;
            if (Near(hero - foot, Vector2.Zero, Floor(new(tip.X, tip.Y), dir)) < radius + 6f) return true;
        }
        return false;
    }

    /// <summary>2페이즈에서 칼로 치는 동작을 다 마친 뒤 목의 손이 덧치는 것과 그 때(초). 베기와 달려들기, 옆으로 빠지기 뒤에는 손바닥으로 내려친다. 곧게 나가는 찌르기와 늦게 내려찍기는 상대가 대개 옆으로 비켜서 피하므로 손이 바닥을 옆으로 긁어 올린다.
    /// 공중제비로 내려찍은 뒤(<see cref="KnightMove.Leap"/>, <see cref="KnightMove.Triple"/>, <see cref="KnightMove.Flips"/>)에는 덧치지 않는다. 늘 상대가 때릴 차례다.</summary>
    public static (KnightEncore Kind, float At) Encore(KnightMove move) => move switch
    {
        KnightMove.Cuts => (KnightEncore.Slap, 2.02f),
        KnightMove.Thrust => (KnightEncore.Rake, 2.76f),
        KnightMove.Rush => (KnightEncore.Slap, 2.30f),
        KnightMove.Slip => (KnightEncore.Slap, 1.38f),
        KnightMove.Late => (KnightEncore.Rake, 2.60f),
        _ => default,
    };

    /// <summary>덧치기를 할지 정하고 손을 들기 시작하는 때(치기 전 초), 내려칠 자리를 정하는 때(치기 전 초), 친 뒤 몸이 비어 있는 동안(초).</summary>
    public const float EncoreLead = .52f, EncoreAim = .20f, EncoreRest = .60f;
    /// <summary>내려치는 손바닥이 닿는 가장 가까운 거리와 먼 거리(모형 단위), 앞에서 벗어나도 되는 각(도). 팔은 목에서 나오므로 칼보다 넓게 친다.</summary>
    public const float SlapNear = 4f, SlapReach = 20f, SlapWide = 115f;
    /// <summary>긁어 올리는 동안(초)과 가장 멀리 닿는 거리(모형 단위), 앞에서 돌려 긁을 수 있는 각(도).</summary>
    public const float RakeSpan = .21f, RakeReach = 18.7f, RakeWide = 90f;

    // 치기 시작한 뒤 지난 때, 방위(도), 거리, 높이
    private static readonly Track[] RakePath = Rows([-.09f, 0f, .045f, .075f, .105f, .135f, .165f, .21f, .285f, .40f],
        [-104f, -96f, -62f, -34f, -10f, 10f, 27f, 44f, 58f, 64f], [12.1f, 13f, 14.8f, 16.6f, 18f, 18.7f, 18.5f, 16.2f, 12.1f, 10.4f], [.2f, .2f, .2f, .3f, .8f, 2.4f, 5.4f, 11f, 17f, 18.5f]);

    private static Track[] Rows(float[] t, params float[][] rows) => [.. rows.Select(y => new Track(t, y))];

    /// <summary>긁어 올리는 손끝의 자리(발밑 기준, 모형 단위).</summary>
    /// <param name="s">치기 시작한 뒤 지난 시간(초).</param>
    /// <param name="turn">긁는 길 전체를 돌린 각(도, <see cref="RakeTurn"/>).</param>
    public static Vector3 Rake(float s, float turn)
    {
        var at = GateKnightRig.Toward(RakePath[0].At(s) + turn, 0f) * RakePath[1].At(s);
        return new(at.X, at.Y, RakePath[2].At(s));
    }

    /// <summary>상대가 있는 쪽으로 긁는 길을 돌릴 각(도). 칼을 두 번 피한 상대는 대개 옆으로 비켜나 있다.</summary>
    /// <param name="to">발밑에서 겨눈 자리까지(월드 px).</param>
    public static float RakeTurn(Vector2 to, Vector2 dir) => Math.Clamp(KnightGait.Wrap(Yaw(to) - Yaw(dir)) * 180f / MathF.PI, -RakeWide, RakeWide);

    /// <summary>긁어 올리는 팔이 <paramref name="hero"/> 의 몸을 지나갔는가. 머리 위로 올라간 손은 닿지 않는다.</summary>
    public static bool RakeTouches(float before, float now, Vector2 foot, Vector2 dir, float turn, Vector2 hero, float radius)
    {
        if (now < 0f || before > RakeSpan) return false;
        for (var i = 0; i <= 4; i++)
        {
            var tip = Rake(Math.Clamp(MathX.Lerp(before, now, i / 4f), 0f, RakeSpan), turn);
            if (tip.Z < Tall && Near(hero - foot, Vector2.Zero, Floor(new(tip.X, tip.Y), dir)) < radius + 6f) return true;
        }
        return false;
    }

    /// <summary>그대로 서 있으면 긁어 올리는 팔에 맞는 자리인가. 닿지 않거나 등 뒤에 있는 상대에게는 긁지 않는다.</summary>
    public static bool RakeCovers(Vector2 foot, Vector2 dir, Vector2 hero, float radius)
    {
        const int cuts = 8;
        if (MathF.Abs(KnightGait.Wrap(Yaw(hero - foot) - Yaw(dir))) > (RakeWide + 15f) * MathF.PI / 180f) return false;
        for (var i = 0; i < cuts; i++)
            if (RakeTouches(RakeSpan * i / cuts, RakeSpan * (i + 1) / cuts, foot, dir, RakeTurn(hero - foot, dir), hero, radius)) return true;
        return false;
    }

    /// <summary>k 번째 손이 솟는 때.</summary>
    public static float Spike(int k) => SpikeAt + k * SpikeEvery;

    public static float Ease(float a, float b, float t)
    {
        float q = Math.Clamp((t - a) / (b - a), 0f, 1f);
        return q * q * (3f - 2f * q);
    }

    // 바닥은 세로로 눌려 있어 펴서 잰다.
    private static float Near(Vector2 at, Vector2 a, Vector2 b)
    {
        at.Y *= FacingMath.IsoYScale;
        a.Y *= FacingMath.IsoYScale;
        b.Y *= FacingMath.IsoYScale;
        return Vector2.Distance(at, Geo.ClosestOnSegment(at, a, b));
    }
}
