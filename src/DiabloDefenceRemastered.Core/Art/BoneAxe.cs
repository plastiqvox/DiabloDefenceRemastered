namespace DiabloDefenceRemastered.Core.Art;

/// <summary>도끼 해골의 원투쓰리. 몸 그림의 장, 도끼날의 궤적, 충돌이 같은 표를 읽는다. 시각 0 = 감아 들기 시작.</summary>
/// <remarks>
/// 약하게 두 번 긋고 한 손으로 크게 내려찍는다. 다섯 방향은 그려서 구웠고 나머지 셋은 좌우 반전이라 도끼도 반대쪽 손에 있다.
/// 표(<c>BoneAxeTable.cs</c>)는 <c>UnitScalePack --bone-combo</c> 가 굽는다.
/// </remarks>
public static partial class BoneAxe
{
    /// <summary>몸 그림 한 장의 시간. 처음부터 끝까지 같다.</summary>
    public const float FrameTime = 1f / 30f;
    public const int Strikes = 3;
    public static float End => CryptSheet.BoneCombo.Frames * FrameTime;

    /// <summary>한 타의 시각: 휘두르기 시작, 날이 닿기 시작, 가장 멀리 뻗음, 날이 멈춤.</summary>
    public readonly record struct Blow(float Swing, float On, float Peak, float Off);

    private static readonly Blow[] Blows =
    [
        new(12.0f * FrameTime, 12.5f * FrameTime, 15 * FrameTime, 17.5f * FrameTime),
        new(23.3f * FrameTime, 24.0f * FrameTime, 27 * FrameTime, 29.5f * FrameTime),
        new(48.4f * FrameTime, 49.2f * FrameTime, 51 * FrameTime, 51.5f * FrameTime)
    ];
    /// <summary>날에 빛이 맺히는 구간(감아 들기). 마지막 타는 길게 버틴다.</summary>
    private static readonly (float On, float Off)[] Winds =
        [(3 * FrameTime, 12.5f * FrameTime), (18.5f * FrameTime, 24 * FrameTime), (31 * FrameTime, 49 * FrameTime)];

    private const int Rate = 60, Stride = 9;   // 쥔 손, 바깥 귀, 안쪽 귀
    private const float BladeRadius = 5f, ChopRadius = 16f, HeroHeight = 68f;
    // 주인공과 해골의 자리는 앞발 끝이라 몸이 선 바닥은 그보다 조금 위다. 바닥은 세로로 눌려 있어 펴서 잰다.
    private const float HeroFloor = 4f, Depth = 1.4f;
    private static int Rows => Steps.Length;

    public static Blow Of(int strike) => Blows[strike];
    public static int Frame(float t) => Math.Clamp((int)MathF.Floor(t / FrameTime + 1e-3f), 0, CryptSheet.BoneCombo.Frames - 1);

    /// <summary>지금 휘두르고 있거나 다음에 휘두를 타(0부터). 끝난 뒤에는 마지막 타.</summary>
    public static int Strike(float t) => t < Blows[0].Off ? 0 : t < Blows[1].Off ? 1 : 2;

    /// <summary>겨눈 쪽을 마저 돌릴 수 있는 때(2·3타를 감는 동안).</summary>
    public static bool Aiming(float t) => t is (>= 18 * FrameTime and < 22.5f * FrameTime) or (>= 31 * FrameTime and < 45 * FrameTime);

    /// <summary>날에 맺힌 빛의 세기(0~1). 휘두르기 직전에 가장 밝다.</summary>
    public static float Gleam(float t, out int strike)
    {
        for (strike = 0; strike < Strikes; strike++)
        {
            var (on, off) = Winds[strike];
            if (t < on || t > off) continue;
            float u = (t - on) / (off - on);
            return u * u * (3f - 2f * u);
        }
        strike = 0;
        return 0f;
    }

    // 바닥에서 그쪽으로 한 걸음이 화면에 보이는 길이의 비율. 옆이 1, 위아래가 .5 다.
    private static float Squash(Vector2 dir) => new Vector2(dir.X, dir.Y).Length() / MathF.Max(1e-4f, new Vector2(dir.X, dir.Y * 2f).Length());

    /// <summary>한 틱에 내딛는 거리(화면 px).</summary>
    public static float Advance(float before, float now, float scale, Vector2 dir) => (Step(now) - Step(before)) * scale * Squash(dir);
    /// <summary>첫 타격이 닿을 때까지 내딛는 걸음을 더해, 이보다 가까우면 연타를 시작한다.</summary>
    public static float Approach(Vector2 dir, float scale) => (74f * Squash(dir) + 8f) * scale;
    /// <summary>도끼날이 얹히는 거리. 여기까지 다가서면 더 파고들지 않는다.</summary>
    public static float Stand(Vector2 dir, float scale) => 38f * Squash(dir) * scale;

    /// <summary>막타의 뛰어들 자리를 정하는 때. 이 뒤로는 겨눈 쪽도 자리도 바뀌지 않는다.</summary>
    public const float Leap = 45 * FrameTime;

    /// <summary>막타가 찍을 자리를 상대에게 맞추려고 뛰어들 만큼. 앞으로는 그림의 보폭까지, 옆으로는 조금만 비낀다.</summary>
    public static Vector2 LeapTo(Vector2 bones, float scale, Vector2 dir, Vector2 hero)
    {
        Pose(Blows[Strikes - 1].Peak, dir, scale, out _, out var tip, out var heel);
        var gap = hero - new Vector2(0f, HeroFloor) - bones - Spot.Lerp(tip, heel, .5f).Floor;
        var side = new Vector2(-dir.Y, dir.X);
        float most = (Step(End) - Step(Leap)) * scale * Squash(dir) + 6f * scale;
        return dir * Math.Clamp(Vector2.Dot(gap, dir), 0f, most) + side * Math.Clamp(Vector2.Dot(gap, side), -18f * scale, 18f * scale);
    }

    /// <summary>다음 타가 닿을 거리에서 이만큼(바닥에서 잰 px) 더 멀어지면 연타를 그만둔다. 살짝 물러난 상대에게는 끝까지 휘둘러 빈틈을 보인다.</summary>
    private const float GiveUp = 20f;

    /// <summary>감아 드는 동안, 이보다 멀어진 상대에게는 다음 타를 휘두르지 않는다.</summary>
    public static float Lost(float t, Vector2 dir, float scale, float heroRadius)
    {
        var blow = Blows[Strike(t)];
        float far = 0f;
        for (int i = 0; i <= 6; i++)
        {
            Pose(float.Lerp(blow.On, blow.Off, i / 6f), dir, scale, out _, out var tip, out _);
            far = MathF.Max(far, Vector2.Dot(tip.Floor, dir));
        }
        return far + heroRadius + Advance(t, blow.Off, scale, dir) + GiveUp * Squash(dir) * scale;
    }

    // 그만둘 때는 몸이 가장 비슷한 장으로 옮겨 도끼를 내린다. 1타 뒤에는 막타를 거두는 장으로 일어서고, 2타 뒤에는 들던 길을 되짚어 처음 자세로 내린다.
    private const float Rise = 64 * FrameTime, Raised = 35 * FrameTime, Low = 8 * FrameTime, Lowest = 4 * FrameTime;

    /// <summary>연타를 그만두고 도끼를 내리기 시작하는 그림의 시각.</summary>
    public static float Lower(float t) => t < Blows[1].Swing ? Rise : t < Raised ? Low : t;

    /// <summary>도끼를 내리는 그림의 다음 시각. 다 내리면 거짓.</summary>
    public static bool Lowering(ref float t, float dt)
    {
        if (t >= Rise) return (t += dt) < End;
        bool raised = t >= Raised;
        t -= dt;
        if (raised && t < Raised) t = Lowest;
        return t > 0f;
    }

    /// <summary>한 틱에 나아가는, 막타 뛰어들기 전체에 대한 비율.</summary>
    public static float LeapShare(float before, float now) => (Step(now) - Step(MathF.Max(before, Leap))) / (Step(End) - Step(Leap));

    /// <summary>화면 자리(발 기준)와 바닥에서 들린 만큼. 아래로 들린 만큼 더한 자리가 바닥이다.</summary>
    public readonly record struct Spot(Vector2 At, float Lift)
    {
        public Vector2 Floor => At + new Vector2(0f, Lift);
        public static Spot Lerp(Spot a, Spot b, float u) => new(Vector2.Lerp(a.At, b.At, u), a.Lift + (b.Lift - a.Lift) * u);
    }

    /// <summary>한 순간의 도끼. <paramref name="tip"/> 은 날의 바깥 귀, <paramref name="heel"/> 은 손에 가까운 귀다.</summary>
    public static void Pose(float t, Vector2 dir, float scale, out Spot grip, out Spot tip, out Spot heel)
    {
        int row = RoyalStaff.Row(dir, out bool flip) * Rows * Stride;
        float x = Math.Clamp(t * Rate, 0f, Rows - 1);
        int i = Math.Min((int)x, Rows - 2);
        float u = x - i;
        grip = At(0);
        tip = At(3);
        heel = At(6);

        Spot At(int k)
        {
            float sx = Curve(row, i, k, u), sy = Curve(row, i, k + 1, u), lift = MathF.Max(0f, Curve(row, i, k + 2, u));
            return new(new Vector2(flip ? -sx : sx, sy) * scale, lift * scale);
        }
    }

    // 네 점을 지나는 곡선. 두 장 사이에서 크게 도는 날도 꺾이지 않는다.
    private static float Curve(int row, int i, int k, float u)
    {
        float a = Path[row + Math.Max(0, i - 1) * Stride + k], b = Path[row + i * Stride + k],
              c = Path[row + (i + 1) * Stride + k], d = Path[row + Math.Min(Rows - 1, i + 2) * Stride + k];
        return b + .5f * u * (c - a + u * (2f * a - 5f * b + 4f * c - d + u * (3f * (b - c) + d - a)));
    }

    private static float Step(float t)
    {
        float x = Math.Clamp(t * Rate, 0f, Rows - 1);
        int i = Math.Min((int)x, Rows - 2);
        return Steps[i] + (Steps[i + 1] - Steps[i]) * (x - i);
    }

    /// <summary>휘두르기 시작한 뒤 <paramref name="t"/> 까지 내디딘 비율. 궤적을 지나온 자리에 남길 때 쓴다.</summary>
    public static float Stepped(int strike, float t, float now)
    {
        float from = Step(Blows[strike].Swing), all = Step(now) - from;
        return all < .5f ? 1f : Math.Clamp((Step(t) - from) / all, 0f, 1f);
    }

    /// <summary>지난 틱에서 이번 틱까지 이 타로 지나간 도끼가 몸에 닿았는지. 손에서 날 끝까지만 닿고, 그 너머로 번지는 궤적의 끝자락은 닿지 않는다.</summary>
    public static bool Touches(Vector2 bones, float scale, Vector2 dir, int strike, float before, float now, Vector2 hero, float heroRadius)
    {
        const int steps = 6;
        var blow = Blows[strike];
        for (int s = 1; s <= steps; s++)
        {
            float t = before + (now - before) * s / steps;
            if (t < blow.On || t > blow.Off) continue;
            Pose(t, dir, scale, out var grip, out var tip, out _);
            for (int k = 0; k <= 6; k++)
            {
                var p = Spot.Lerp(grip, tip, k / 6f);
                if (p.Lift > HeroHeight) continue;
                var gap = hero - bones - p.Floor - new Vector2(0f, HeroFloor);
                gap.Y *= Depth;
                // 바닥을 찍은 날은 돌을 튀겨 조금 더 넓게 닿는다.
                float reach = heroRadius + (k == 6 && strike == Strikes - 1 && t >= blow.Peak ? ChopRadius : BladeRadius) * scale;
                if (gap.LengthSquared() <= reach * reach) return true;
            }
        }
        return false;
    }

    /// <summary>몸이 숙은 만큼 가슴이 옮겨 간 자리. 상처와 불이 몸을 따라간다.</summary>
    public static Vector2 ChestOffset(int frame, Vector2 dir)
    {
        int i = (RoyalStaff.Row(dir, out bool flip) * CryptSheet.BoneCombo.Frames + frame) * 2;
        return new(flip ? -Chest[i] : Chest[i], Chest[i + 1]);
    }
}
