using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

namespace DiabloDefenceRemastered.Core.Art;

/// <summary>맨손으로 치는 세 동작. 번갈아 내려치기와 담즙 내려찍기는 시작이 같다.</summary>
public enum FistMotion : byte { Hammer, Sweep, Crush }

/// <summary>모르덴의 몸. 대기부터 죽음까지의 장을 시뮬레이션 시계로 고르고(3D 몸 <see cref="FleshMesh"/> 이 그 장의 자세를 푼다), 충돌과 이펙트도 같은 자리표를 쓴다.</summary>
/// <remarks>
/// 자리는 몸 좌표(오른쪽, 앞, 위)이고 바라보는 쪽으로 돌려 쓴다. 뿔이 왼쪽 어깨에만 있어 좌우 반전 없이 여덟 방향을 모두 따로 둔다.
/// 시각 0 은 맞는 순간(뿌리기와 분출은 나가는 순간, 돌진은 달리기 시작)이다.
/// </remarks>
public static partial class MordenBody
{
    private const float F = 1f / 15f;

    /// <summary>동작 하나가 쓰는 장의 구간. 첫 장이 <paramref name="From"/> 초의 자세다.</summary>
    public readonly record struct Clip(int Start, int Count, float From, float Step = F)
    {
        public int At(float t) => Start + Math.Clamp((int)MathF.Floor((t - From) / Step + 1e-3f), 0, Count - 1);
        public int Loop(float phase) => Start + Math.Clamp((int)((phase - MathF.Floor(phase)) * Count), 0, Count - 1);
        public bool Holds(int frame) => frame >= Start && frame < Start + Count;
    }

    public static readonly Clip Idle = new(0, 24, 0f), Walk = new(24, 18, 0f), Paw = new(42, 13, -13 * F), Run = new(55, 8, 0f),
        Dive = new(63, 40, 0f), Turn = new(103, 11, -11 * F), Hammer = new(114, 35, -9 * F), Sweep = new(149, 32, -12 * F), Crush = new(181, 41, -15 * F),
        Spit = new(222, 36, -8 * F), Spray = new(258, 59, -16 * F), Feed = new(317, 29, -12 * F), Rupture = new(346, 44, -17 * F),
        Die = new(390, 39, 0f), Leap = new(429, 34, -20 * F), Sink = new(463, 17, -9 * F), Emerge = new(480, 9, 0f);
    public const int Frames = 489;

    /// <summary>달리다가 두 발을 박고 웅크리는 시간과, 거기서 배로 떨어지기까지.</summary>
    public const float Brace = 2 * F, Fall = 10 * F;
    /// <summary>도약해서 떠 있는 시간.</summary>
    public const float Air = 10 * F;
    /// <summary>찍고 나서 박힌 주먹을 뽑기까지와, 그대로 다시 웅크려 발이 떨어지기까지.</summary>
    public const float Pry = 3 * F, Rebound = 8 * F;
    /// <summary>찍고 나서 허리를 펴 주먹을 들 수 있게 되는 때.</summary>
    public const float Regain = 10 * F;
    // 이어 뛸 때 주먹을 뽑아 팔을 뒤로 젖히는 자세. 도약 시트의 착지와 웅크림에서 골라 잇는다.
    // 착지는 주먹을 앞에 박은 덩어리이고 웅크림은 두 팔이 등 뒤로 치솟는다. 셋째 장부터 팔이 다 올라가 다시 뛴다는 것이 보인다.
    private static ReadOnlySpan<byte> Rebounding => [26, 3, 5, 7, 9];
    /// <summary>독물에 다 잠기기까지.</summary>
    public const float Sunk = 8 * F;
    /// <summary>수면을 뚫고 몸을 날리기까지와, 날아가 두 주먹으로 내리찍기까지.</summary>
    public const float Surface = F, Breach = 9 * F;

    /// <summary>주인공에게 토하는 시간.</summary>
    public const float Pour = 16 * F;
    /// <summary>입에서 나온 것이 바닥에 떨어지기까지의 최소와 최대(초), 날아가는 빠르기(px/s).</summary>
    public const float Soon = .5f, Late = 1.1f, Flow = 330f;
    /// <summary>토사물이 <paramref name="far"/> px 를 날아가는 시간. 멀리서 온 것일수록 보고 피할 틈이 길다.</summary>
    public static float Flight(float far) => Math.Clamp(far / Flow, Soon, Late);

    public static Clip Of(FistMotion motion) => motion switch { FistMotion.Hammer => Hammer, FistMotion.Sweep => Sweep, _ => Crush };

    public static int Frame(Enemy e, PatternAbility? pattern, int tick)
    {
        ref readonly var a = ref e.Action;
        if (a.Active && e.Kit.Part(e.PhaseIdx, a.PartIndex) is Devour) return Feed.At(a.T - Devour.GrabTime);
        if (!a.Active || pattern is null)
        {
            var walking = e.Anim.Clip == ClipKind.Walk;
            var set = e.CurrentSprites;
            if ((walking ? set.Clips.Walk : set.Clips.Idle) is not { } clip) return Idle.Start;
            float length = clip.Sprite.Def.Frames * (clip.FrameTime ?? set.FrameTime);
            return (walking ? Walk : Idle).Loop(e.Anim.Time / MathF.Max(.01f, length));
        }
        float warning = pattern.Def.Telegraph?.Time ?? 0f;
        // 준비가 예고보다 한두 틱 길어져도 맞는 장을 미리 보이지 않는다.
        float windup = MathF.Min(a.T - warning, -.002f);
        switch (pattern.Actions)
        {
            case [.., Dash dash]:
                if (a.Stage == 0) return Paw.At(windup);
                return a.Sub switch
                {
                    0 => Turn.At(MathF.Min(a.T - dash.Params.ChainPause, -.002f)),
                    1 => Run.Loop(a.T * dash.Params.Speed / (2f * Dash.Stride) - .25f),
                    Dash.WindingUp => Dive.At(MathF.Min(a.T, Fall - .002f)),
                    _ => Dive.At(Fall + a.T)
                };
            case [Pounce] when a.Stage == 1 && a.Sub == Pounce.Crouching:
                return Leap.Start + Rebounding[Math.Clamp((int)MathF.Floor((a.T - Pry) / F + 1e-3f), 0, Rebounding.Length - 1)];
            case [Pounce]:
                return Leap.At(a.Stage == 0 ? windup - Air : a.Sub == Pounce.Airborne ? MathF.Min(a.T, Air - .002f) - Air : a.T);
            case [Submerge]:
                if (a.Stage == 0) return Sink.At(windup);
                return a.Sub switch
                {
                    Submerge.Sinking => Sink.At(a.T),
                    Submerge.Breaching => Emerge.At(a.T),
                    _ => Leap.At(a.T)
                };
            case [FistBlow blow]:
                return Of(blow.Params.Motion).At(a.Stage == 0 ? windup : a.T);
        }
        float t = a.Stage == 0 ? windup : (tick - a.BeginTick) * World.Dt;
        return pattern.Def.Id switch
        {
            "spit" => Spit.At(t),
            "belly_spray" => Spray.At(Paced(pattern, t)),
            "rupture" => Rupture.At(t),
            _ => Idle.Start
        };
    }

    /// <summary>두 발로 달리는 중인지(<see cref="Run"/>).</summary>
    public static bool Running(Enemy e) => e.Action is { Active: true, Stage: 1, Sub: 1 } a && e.Kit.Part(e.PhaseIdx, a.PartIndex) is PatternAbility { Actions: [.., Dash] };

    // 사방 분사의 파도 간격은 페이즈마다 다르다. 배가 꿀렁이는 박자를 실제 파도에 맞추고 뒤의 헐떡임은 제 속도로 둔다.
    private static float Paced(PatternAbility pattern, float t)
    {
        const float gap = .24f;
        if (t <= 0f || pattern.Actions[0] is not Barrage { Params: { Waves: > 1, Interval: > 0f } spray }) return t;
        float span = (spray.Waves - 1) * spray.Interval;
        return t < span ? t * gap / spray.Interval : t - span + (spray.Waves - 1) * gap;
    }

    /// <summary>뛰어오른 몸이 바닥에서 떠 있는 높이(화면 px). 그림만 들리고 그림자와 깊이 순서, 판정은 바닥에 남는다.</summary>
    public static float Height(Enemy e)
    {
        ref readonly var a = ref e.Action;
        if (!a.Active || a.Stage != 1 || e.Kit.Part(e.PhaseIdx, a.PartIndex) is not PatternAbility pattern) return 0f;
        return e.Def.Scale * (pattern.Actions switch
        {
            [.., Dash] when a.Sub == Dash.WindingUp => Arc((a.T - Brace) / (Fall - Brace), 32f),
            [Pounce] when a.Sub == Pounce.Airborne => Arc(a.T / Air, 50f),
            [Submerge] when a.Sub == Submerge.Breaching => EmergeHeight(a.T - Surface),
            _ => 0f
        });
    }

    /// <summary>늪에서 몸을 날린 지 <paramref name="t"/> 초의 높이(그림 배율을 곱하기 전).</summary>
    public static float EmergeHeight(float t) => Arc(t / (Breach - Surface), 30f);

    // 오를 때보다 떨어질 때 빠르다. 무거운 몸이 꽂힌다.
    private static float Arc(float u, float peak)
    {
        const float top = .56f;
        if (u is <= 0f or >= 1f) return 0f;
        float k = u < top ? 1f - u / top : (u - top) / (1f - top);
        return peak * (1f - k * k);
    }

    // ── 자리 ─────────────────────────────────────────────────

    private const float Lift = .8660254f;   // 높이가 화면에서 눌리는 비율
    private const float Rise = 4f;          // 몸이 선 바닥은 그림의 발 기준선보다 위에 있다
    private const int PerFrame = 6;
    private enum Spot { Belly, Mouth, Right, Left, Heel, Back }

    private static Vector3 At(int frame, Spot spot) => Read(Spots, (Math.Clamp(frame, 0, Frames - 1) * PerFrame + (int)spot) * 3);
    private static Vector3 Read(ReadOnlySpan<short> table, int i) => new Vector3(table[i], table[i + 1], table[i + 2]) * .1f;

    private static Vector2 Ground(Vector2 v) => Vector2.Normalize(new Vector2(v.X, v.Y * 2f));

    /// <summary>발 자리에서 잰 바닥 자리(화면 px).</summary>
    /// <param name="drawn">그림의 여덟 방향에 맞춘다. 판정은 실제로 겨눈 쪽을 쓴다.</param>
    private static Vector2 Floor(Vector3 p, Vector2 dir, float scale, bool drawn)
    {
        var front = Ground(drawn ? FacingMath.FromColumn(FacingMath.ToColumn(dir, 8), 8) : dir);
        var at = new Vector2(-front.Y, front.X) * p.X + front * p.Y;
        return new Vector2(at.X, at.Y * .5f - Rise) * scale;
    }

    // 몸이 보이는 방향에 맞춘 자리. 도는 동안에는 사이 각도와 비틀린 몸을 따라간다.
    private static Vector2 Drawn(Enemy e, int frame, Spot spot) => Drawn(e, At(frame, spot));
    private static Vector2 Drawn(Enemy e, Vector3 p)
    {
        var stance = e.Turn.Stance;
        float turn = (stance.At + stance.Twist(p)) * MathF.Tau / FleshMesh.Directions;
        var front = new Vector2(-MathF.Sin(turn), MathF.Cos(turn));
        var at = new Vector2(-front.Y, front.X) * p.X + front * p.Y;
        return new Vector2(at.X, at.Y * .5f - Rise - (p.Z + stance.Rise(p)) * Lift) * e.Def.Scale - new Vector2(0f, Height(e));
    }

    // 배와 입이 보이는 쪽인지. 등을 보이면 몸 뒤로 넘어간다.
    private static bool Fronting(Enemy e) => e.Turn.At is < 2.5f or >= 5.5f;

    public static Vector2 BellyOffset(Enemy e, int frame) => Drawn(e, frame, Spot.Belly);
    public static Vector2 BackOffset(Enemy e, int frame) => Drawn(e, frame, Spot.Back);
    public static Vector2 HeelOffset(Enemy e, int frame) => Drawn(e, frame, Spot.Heel);

    /// <summary>뒤돌았거나 배를 깔고 엎드리면 배가 보이지 않는다.</summary>
    public static bool BellyShown(Enemy e, int frame) => Fronting(e) && At(frame, Spot.Belly).Z > 14f;

    /// <summary>토하기 시작한 지 <paramref name="t"/> 초의 입. 발에서 잰 바닥 자리와 거기서의 높이를 돌려준다.</summary>
    public static Vector2 Mouth(float t, float scale, Vector2 dir, bool drawn, out float height)
    {
        float x = Math.Clamp((t - Spit.From) / F, 0f, Spit.Count - 1.001f);
        int i = Spit.Start + (int)x;
        var p = Vector3.Lerp(At(i, Spot.Mouth), At(i + 1, Spot.Mouth), x - (int)x);
        height = p.Z * scale;
        return Floor(p, dir, scale, drawn);
    }

    public static bool TryMouth(Enemy e, int frame, out Vector2 at)
    {
        at = Drawn(e, frame, Spot.Mouth);
        return Fronting(e);
    }

    /// <summary>담즙 내려찍기를 준비하는 동안 <paramref name="progress"/>(0~1)에서의 오른주먹.</summary>
    public static Vector2 Fist(Enemy e, float progress) => Drawn(e, Crush.At(MathF.Min(-.002f, Crush.From * (1f - progress))), Spot.Right);

    // ── 주먹의 충돌 ───────────────────────────────────────────

    private const float HeroHeight = 78f, HeroFloor = 12f;   // 아르켄의 지팡이(RoyalStaff)와 같은 바닥 기준
    /// <summary>바닥 세로가 눌려 보이는 비율. 둥근 충격은 세로를 이만큼 펴서 잰다.</summary>
    public const float Depth = 1.4f;
    private const float FistRadius = 11f, ArmRadius = 6f, SlamRadius = 18f;

    private static ReadOnlySpan<short> Path(FistMotion motion) => motion switch { FistMotion.Hammer => HammerPath, FistMotion.Sweep => SweepPath, _ => CrushPath };

    /// <summary>되찾은 자세까지 끝나는 때.</summary>
    public static float End(FistMotion motion) => motion == FistMotion.Sweep ? 20 * F : 26 * F;

    /// <summary>다음 주먹을 치켜드는 때. 이때부터 다음 타격으로 센다.</summary>
    public const float NextFist = 3 * F;
    internal const float SecondFist = 10 * F;

    /// <summary>지금 몸을 칠 수 있는 주먹(0 = 없음, 1 = 오른쪽, 2 = 왼쪽).</summary>
    private static int Live(FistMotion motion, float t) => motion switch
    {
        FistMotion.Hammer => t is >= -.6f * F and <= F ? 1 : t is >= SecondFist - .6f * F and <= SecondFist + F ? 2 : 0,
        FistMotion.Sweep => t is >= -.9f * F and <= 2.6f * F ? 1 : 0,
        _ => 0
    };

    private static bool Crosses(float before, float now, float at) => before < at && at <= now;

    /// <summary>주먹이 튀어 나가기 시작하는 순간. 휘두르는 소리를 낸다.</summary>
    public static bool Swings(FistMotion motion, float before, float now) =>
        Crosses(before, now, -1.5f * F) || motion == FistMotion.Hammer && Crosses(before, now, SecondFist - 1.5f * F);

    /// <summary>주먹이 바닥을 찍는 순간(0 = 아님, 1 = 오른쪽 또는 두 손, 2 = 왼쪽).</summary>
    public static int Lands(FistMotion motion, float before, float now) => motion == FistMotion.Sweep ? 0
        : Crosses(before, now, 0f) ? 1 : motion == FistMotion.Hammer && Crosses(before, now, SecondFist) ? 2 : 0;

    /// <summary>들었던 발을 앞으로 내디디는 동안과, 그것이 시작되는 때. 발은 주먹과 함께 바닥에 닿는다.</summary>
    public const float StepTime = 3 * F;
    public static float StepStart(int blow) => (blow == 2 ? SecondFist : 0f) - StepTime;

    /// <summary>겨눈 쪽을 따라 도는 때. 치켜든 주먹이 떨어지기 전에 멈춘다.</summary>
    public static bool Aiming(FistMotion motion, float t) => motion switch
    {
        FistMotion.Hammer => t < -3 * F || t is > NextFist and < SecondFist - 3 * F,
        FistMotion.Sweep => t < -4 * F,
        _ => t < -4 * F
    };

    private static void Arm(FistMotion motion, float t, int hand, out Vector3 fist, out Vector3 elbow)
    {
        var table = Path(motion);
        const int stride = 12;
        float x = Math.Clamp((t - Of(motion).From) * 60f, 0f, table.Length / stride - 1.001f);
        int i = (int)x, at = i * stride + (hand == 2 ? 6 : 0);
        fist = Vector3.Lerp(Read(table, at), Read(table, at + stride), x - i);
        elbow = Vector3.Lerp(Read(table, at + 3), Read(table, at + 3 + stride), x - i);
    }

    /// <summary>주먹이 찍은 바닥. <paramref name="drawn"/> 이면 그림의 주먹 바로 아래다.</summary>
    public static Vector2 Impact(FistMotion motion, int hand, Vector2 pos, float scale, Vector2 dir, bool drawn)
    {
        Arm(motion, hand == 2 ? SecondFist : 0f, hand, out var fist, out _);
        if (motion == FistMotion.Crush) fist.X = 0f;   // 두 손을 모아 찍는다
        return pos + Floor(fist, dir, scale, drawn);
    }

    /// <summary>엎어진 배의 한가운데.</summary>
    public static Vector2 Landing(Vector2 pos, float scale, Vector2 dir, bool drawn) => pos + Floor(new(0f, 14f, 0f), dir, scale, drawn);

    /// <summary>뛰어내리며 두 주먹이 찍는 바닥.</summary>
    public static Vector2 Crash(Vector2 pos, float scale, Vector2 dir, bool drawn) => pos + Floor(new(0f, 34f, 0f), dir, scale, drawn);

    /// <summary>바닥의 둥근 충격이 몸에 닿는지. 바닥 세로는 눌려 있으므로 펴서 잰다.</summary>
    public static bool Within(Vector2 center, float radius, Vector2 hero, float heroRadius)
    {
        var gap = hero - center - new Vector2(0f, HeroFloor);
        gap.Y *= Depth;
        return gap.LengthSquared() <= (radius + heroRadius) * (radius + heroRadius);
    }

    /// <summary>지난 틱에서 이번 틱까지 주먹이나 팔뚝이 몸을 지나갔는지.</summary>
    public static bool Touches(FistMotion motion, Vector2 pos, float scale, Vector2 dir, float before, float now, Vector2 hero, float heroRadius)
    {
        const int steps = 5;
        if (Lands(motion, before, now) is > 0 and var hand && Within(Impact(motion, hand, pos, scale, dir, drawn: false), SlamRadius * scale, hero, heroRadius)) return true;
        for (int s = 1; s <= steps; s++)
        {
            float t = before + (now - before) * s / steps;
            int live = Live(motion, t);
            if (live == 0) continue;
            Arm(motion, t, live, out var fist, out var elbow);
            for (int k = 0; k <= 4; k++)
            {
                var p = Vector3.Lerp(fist, elbow, k * .2f);
                if (p.Z * scale > HeroHeight) continue;
                if (Within(pos + Floor(p, dir, scale, drawn: false), (k == 0 ? FistRadius : ArmRadius) * scale, hero, heroRadius)) return true;
            }
        }
        return false;
    }

    /// <summary>겨눈 쪽으로 첫 타격이 닿는 거리(화면 px).</summary>
    public static float Reach(FistMotion motion, Vector2 dir, float scale, float heroRadius, float? radius)
    {
        var at = Impact(motion, 1, Vector2.Zero, scale, dir, drawn: false) + new Vector2(0f, HeroFloor);
        if (motion == FistMotion.Sweep) at = Floor(new(0f, 43f, 0f), dir, scale, drawn: false) + new Vector2(0f, HeroFloor);
        float edge = heroRadius + (radius ?? (motion == FistMotion.Sweep ? FistRadius : SlamRadius) * scale);
        return Vector2.Dot(at, dir) + edge / new Vector2(dir.X, dir.Y * Depth).Length();
    }
}
