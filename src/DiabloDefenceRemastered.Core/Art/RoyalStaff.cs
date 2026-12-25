using DiabloDefenceRemastered.Core.Sim.Enemies;

namespace DiabloDefenceRemastered.Core.Art;

/// <summary>아르켄 연타의 지팡이. 그림과 충돌이 같은 궤적을 읽는다. 시각 0 = 첫 타격.</summary>
/// <remarks>
/// 궤적은 몸 좌표(오른쪽, 앞, 위) 하나뿐이고 겨눈 쪽으로 돌려 쓴다. 몸 그림은 아래부터 위까지 다섯 방향이고 나머지 셋은 좌우 반전이다.
/// 그때는 지팡이도 반대 손에 있으므로 궤적의 좌우도 뒤집는다. 표(<c>RoyalStaffTable.cs</c>)는 <c>UnitScalePack --arken-combo</c> 가 굽는다.
/// </remarks>
public static partial class RoyalStaff
{
    /// <summary>몸 그림 한 장의 시간. 처음부터 끝까지 같다.</summary>
    public const float FrameTime = 1f / 15f;
    /// <summary>타격 뒤 다음 준비로 넘어가는 때, 2타와 3타의 시각, 후딜까지 끝나는 때.</summary>
    public const float Turnover = .22f, Second = .58f, Third = 1.46f, End = 2.66f;
    // 늦춘 2타는 지팡이를 다 젖혀 거의 멈춘 자리에서 두 장을 되짚었다가 다시 젖힌다. 장 가운데에서 짝수 장만큼 돌아야 장이 바뀌는 간격이 그대로다.
    private const float Pause = .26f, Hold = 4 * FrameTime;

    private const int Ticks = 60, Stride = 9;   // 쥔 손, 구슬, 끝
    private const float Start = -.6f;
    private const float Lead = 7 * FrameTime + .02f;   // 첫 장 → 첫 타격
    private const float Unit = 1.82f;      // 모형 단위 → 칸 px(논리 px의 두 배)
    private const float Lift = .8660254f;  // 높이가 화면에서 눌리는 비율
    private const float Origin = -44f;     // 모형의 바닥 원점은 그림의 발 기준선보다 위에 있다

    private static int Last => Path.Length / Stride - 1;

    /// <summary>한 순간의 지팡이. 칸 px이고 원점은 발 자리다.</summary>
    /// <param name="Orb">구슬 가운데의 화면 자리.</param>
    /// <param name="Along">구슬 → 끝(보는 공간: 오른쪽, 아래, 앞).</param>
    /// <param name="OrbFloor">구슬 바로 아래 바닥(화면 px)과 높이.</param>
    /// <param name="ButtFloor">끝 바로 아래 바닥과 높이.</param>
    public readonly record struct Pose(Vector2 Orb, Vector3 Along, Vector3 OrbFloor, Vector3 ButtFloor);

    /// <summary>바라보는 쪽의 그림 줄(0 아래 … 4 위)과 좌우 반전 여부.</summary>
    public static int Row(Vector2 dir, out bool flip)
    {
        int column = FacingMath.ToColumn(dir, 8);
        flip = column > 4;
        return flip ? 8 - column : column;
    }

    /// <summary>연타 전체를 잇는 시계. 첫 타격 전은 음수다.</summary>
    /// <param name="lag">화면 보간용. 이만큼 앞선 때를 읽는다.</param>
    public static float Clock(in ActionState a, float firstWindup, float lag = 0f)
    {
        float t = a.T - lag;
        if (a.Stage == 0) return t - firstWindup;
        return a.Count switch { 1 => t, 2 => Turnover + (a.Sub == 1 ? Held(t) : t), _ => Second + Turnover + t };
    }

    private static float Held(float t) => t switch
    {
        < Pause => t,
        < Pause + Hold => Pause - Hold * .5f + MathF.Abs(t - Pause - Hold * .5f),
        _ => t - Hold
    };

    public static int Frame(float t) => Math.Clamp((int)MathF.Floor((t + Lead) / FrameTime + 1e-4f), 0, CryptSheet.Combo.Frames - 1);

    /// <summary>지금 몇 번째 타격 구간인지(0 = 아님).</summary>
    public static int Strike(float t) => t switch { >= -.02f and <= .14f => 1, >= .53f and <= .66f => 2, >= 1.42f and <= 1.54f => 3, _ => 0 };

    /// <summary>젖힌 지팡이가 튀어 나가기 시작하는 순간.</summary>
    public static bool Swings(float before, float now) => Crosses(before, now, -.08f) || Crosses(before, now, .50f) || Crosses(before, now, 1.38f);

    /// <summary>1·2타의 구슬이 정면을 막 지나 검기를 뿌리는 순간.</summary>
    public static bool Cuts(float before, float now) => Crosses(before, now, .02f) || Crosses(before, now, .59f);

    /// <summary>3타의 구슬이 바닥을 찍는 순간.</summary>
    public static bool Lands(float before, float now) => Crosses(before, now, Third);
    private static bool Crosses(float before, float now, float at) => before < at && at <= now;

    /// <summary>겨눈 쪽을 마저 돌릴 수 있는 때(2·3타의 준비 앞부분).</summary>
    public static bool Aiming(float t) => t is (>= Turnover and < .42f) or (>= Second + Turnover and < 1.16f);

    /// <summary>때리기 직전 한 걸음 내딛는 때.</summary>
    public static bool Stepping(float t) => t is (> -.2f and < 0f) or (> .38f and < .56f) or (> 1.3f and < 1.47f);
    public const float StepSpeed = 120f;

    private const float OrbRadius = 11f, ShaftRadius = 6f, HeroHeight = 78f, SlamRadius = 34f;
    // 주인공의 자리는 그림의 앞발 끝이라 몸이 선 바닥은 그보다 위다. 세로는 게임의 둥근 몸 반경과 등각 바닥 사이로 편다.
    private const float HeroFloor = 12f, Depth = 1.4f;

    // 바닥에서 앞으로 across(옆을 볼 때 px), down(아래를 볼 때 px) 나간 자리까지의 거리. 그림의 원점만큼 위로 밀려 있어 아래쪽이 짧다.
    private static float Range(Vector2 dir, float across, float down)
    {
        var front = Ground(dir);
        return new Vector2(front.X * across, front.Y * down + Origin * .5f + HeroFloor).Length();
    }

    /// <summary>겨눈 쪽으로 이만큼 떨어져 서면 세 타가 모두 닿는다(px).</summary>
    public static float Stand(Vector2 dir) => MathF.Max(50f, Range(dir, 88f, 44f));
    /// <summary>이보다 가까우면 연타를 시작한다. 첫 걸음을 내디디면 1타가 닿는 거리다.</summary>
    public static float Approach(Vector2 dir) => Stand(dir) + 30f;
    /// <summary>가장 멀리 나가는 3타가 닿는 끝.</summary>
    public static float Reach(Vector2 dir) => Range(dir, 158f, 90f);

    /// <summary>1·2타의 구슬이 정면을 지나는 바닥 자리. 검기가 여기서 떠난다.</summary>
    public static Vector2 Release(Vector2 king, float scale, Vector2 dir) =>
        king + dir * (106f * scale / new Vector2(dir.X, dir.Y * 2f).Length());

    /// <summary>3타의 구슬이 찍는 바닥 자리.</summary>
    public static Vector2 Impact(Vector2 king, float scale, Vector2 dir)
    {
        Floor(Third + .04f, dir, out var orb, out _);
        return king + new Vector2(orb.X, orb.Y) * (scale * .5f);
    }

    /// <summary>지난 틱에서 이번 틱까지 지나간 지팡이가 몸에 닿았는지. 바닥 세로는 눌려 있으므로 펴서 잰다.</summary>
    public static bool Touches(Vector2 king, float scale, Vector2 dir, float before, float now, Vector2 hero, float heroRadius)
    {
        const int steps = 8;
        for (int s = 1; s <= steps; s++)
        {
            float t = before + (now - before) * s / steps;
            if (Strike(t) == 0) continue;
            Floor(t, dir, out var orb, out var butt, judged: true);
            for (int k = 0; k <= 10; k++)
            {
                // 손 뒤쪽 자루는 왕의 몸에 붙어 있어 세지 않는다.
                var p = Vector3.Lerp(orb, butt, k * .072f) * (scale * .5f);
                if (p.Z / Lift > HeroHeight) continue;
                var gap = hero - king - new Vector2(p.X, p.Y + HeroFloor);
                gap.Y *= Depth;
                // 바닥을 찍은 구슬은 돌을 튀겨 조금 더 넓게 닿는다.
                float reach = heroRadius + (k > 0 ? ShaftRadius : t >= Third - .01f ? SlamRadius : OrbRadius) * scale;
                if (gap.LengthSquared() <= reach * reach) return true;
            }
        }
        return false;
    }

    // ── 궤적의 날 ─────────────────────────────────────────────
    // 1·2타는 지팡이 끝에서 붉은 날이 더 길게 뻗어 함께 휘둘린다. 밖으로 날아가지 않고, 지나간 자리에만 닿는다.

    /// <summary>날이 켜지고 꺼지는 때. 정면 양옆으로 95° 남짓을 쓴다.</summary>
    public static readonly (float On, float Off)[] Slices = [(-.045f, .070f), (.525f, .650f)];
    /// <summary>날 끝은 구슬보다 이만큼 늦게 지나간다. 그래서 곧은 막대가 아니라 휜 날로 보인다.</summary>
    public const float Trailing = .035f;
    private const float Torso = 26f;
    // 날은 구슬에서 자라나 다시 거두어진다. 양 끝이 뾰족한 초승달이 된다.
    private static float Grown(float t)
    {
        foreach (var (on, off) in Slices)
            if (t >= on && t <= off) return MathF.Sqrt(Math.Clamp(MathF.Min((t - on) / .018f, (off - t) / .026f), 0f, 1f));
        return 0f;
    }

    /// <summary>궤적의 중심. 왕의 자리에서 잰 화면 px.</summary>
    public static Vector2 Pivot(float scale) => new(0f, Origin * .5f * scale);

    /// <summary>시각 <paramref name="t"/> 에 구슬(0)에서 날 끝(1)까지의 한 자리. <paramref name="floor"/> 는 <see cref="Pivot"/> 에서 잰 바닥 px(세로를 편 값)이다.</summary>
    public static void Blade(float t, float u, Vector2 dir, float scale, float reach, out Vector2 floor, out float height)
    {
        _ = Row(dir, out bool flip);
        float x = Math.Clamp((t - Start) * Ticks, 0f, Last - .001f);
        int i = (int)x;
        Place(Curve(i, x - i, 0), Curve(i, x - i, 3), Curve(i, x - i, 6), dir, flip, true, out var orb, out _);
        var from = new Vector2(orb.X, (orb.Y - Origin) * 2f) * (scale * .5f);
        float near = from.Length();
        floor = from / near * float.Lerp(near, float.Lerp(near, MathF.Max(near, reach), Grown(t)), u);
        // 치켜든 구슬에서 떠난 날도 끝으로 갈수록 몸통 높이로 내려온다.
        height = float.Lerp(orb.Z * scale * .5f / Lift, Torso * scale, Math.Clamp(u, 0f, 1f));
    }

    /// <summary>지난 틱에서 이번 틱까지 궤적의 날이 몸을 지나갔는지.</summary>
    public static bool Slashes(Vector2 king, float scale, Vector2 dir, float before, float now, Vector2 hero, float heroRadius, float reach)
    {
        const int steps = 4;
        var to = hero - king - Pivot(scale) - new Vector2(0f, HeroFloor);
        to.Y *= 2f;
        float far = to.Length(), at = MathF.Atan2(to.Y, to.X), half = MathF.Asin(MathF.Min(1f, (heroRadius + ShaftRadius) / MathF.Max(1f, far)));
        if (far > reach + heroRadius) return false;
        foreach (var (on, off) in Slices)
        {
            float last = float.NaN;
            for (int s = 0; s <= steps; s++)
            {
                float t = before + (now - before) * s / steps;
                Blade(Math.Clamp(t, on, off), 0f, dir, scale, reach, out var orb, out _);
                float near = orb.Length(), u = Math.Clamp((far - near) / MathF.Max(1f, reach - near), 0f, 1f);
                float then = t - Trailing * u;
                if (then < on || then > off) { last = float.NaN; continue; }
                Blade(then, u, dir, scale, reach, out var edge, out float height);
                float angle = MathF.Atan2(edge.Y, edge.X), swept = float.IsNaN(last) ? 0f : MathF.IEEERemainder(angle - last, MathF.Tau);
                float off0 = MathF.IEEERemainder(at - (angle - swept), MathF.Tau);
                last = angle;
                // 구슬보다 안쪽은 자루가 따로 재고, 머리 위로 지나간 날은 맞지 않는다.
                if (far < near - heroRadius - OrbRadius || far > edge.Length() + heroRadius || height > HeroHeight) continue;
                if (off0 >= MathF.Min(0f, swept) - half && off0 <= MathF.Max(0f, swept) + half) return true;
            }
        }
        return false;
    }

    /// <summary>쥔 자리(구슬 0 → 끝 1). 몸에 가린 장은 음수.</summary>
    public static float Grip(int row, int frame) => Hand[(row * CryptSheet.Combo.Frames + frame) * 4 + 2];
    public static bool InFront(int row, int frame, float u) =>
        Front[row * CryptSheet.Combo.Frames + frame][Math.Clamp((int)MathF.Round(u * 27f), 0, 27)] == '1';

    /// <summary>그 장의 머리가 곧게 섰을 때보다 얼마나 나가고 숙었는지(논리 px).</summary>
    public static Vector2 HeadOffset(int frame, Vector2 dir)
    {
        _ = Row(dir, out bool flip);
        var ground = Turn(new(Head[frame * 3], Head[frame * 3 + 1] - 10f, 0), Ground(FacingMath.FromColumn(FacingMath.ToColumn(dir, 8), 8)), flip);
        return new Vector2(ground.X, ground.Y * .5f - (Head[frame * 3 + 2] - 131f) * Lift) * (Unit * .5f);
    }

    /// <param name="frame">몸 그림의 장. 지팡이는 그 장에 그려진 주먹을 지나간다.</param>
    public static Pose At(float t, Vector2 dir, int frame)
    {
        int row = Row(dir, out bool flip), k = (row * CryptSheet.Combo.Frames + frame) * 4;
        Floor(t, dir, out var orb, out var butt);
        var d = butt - orb;
        // 화면 세로는 바닥 자리에서 높이를 뺀 것, 깊이는 바닥 자리와 높이를 함께 본 것
        var along = new Vector3(d.X, d.Y - d.Z, d.Y * 2f * Lift + d.Z * .5f / Lift);
        var hand = new Vector2(flip ? -Hand[k] : Hand[k], Hand[k + 1]);
        // 때리는 장은 구슬을 모형 자리에 둔 채 그린 주먹을 지나도록 화면에서 조금 기울인다.
        var (sin, cos) = MathF.SinCos(flip ? -Hand[k + 3] : Hand[k + 3]);
        along = new(along.X * cos - along.Y * sin, along.X * sin + along.Y * cos, along.Z);
        float hold = Hand[k + 2];
        // 주먹이 보이는 장은 그린 주먹에 자루를 끼우고, 가려진 장은 모형의 자리에서 앞뒤 장만큼만 옮긴다.
        var at = hold >= 0f ? hand - new Vector2(along.X, along.Y) * hold : new Vector2(orb.X, orb.Y - orb.Z) + hand;
        return new(at, along, orb, butt);
    }

    /// <summary>구슬과 끝의 바닥 자리(x, y, 높이).</summary>
    /// <param name="judged">판정용. 손까지 겨눈 쪽으로 돌려, 여덟 방향 사이로 겨눠도 닿는 거리가 같다.</param>
    private static void Floor(float t, Vector2 dir, out Vector3 orb, out Vector3 butt, bool judged = false)
    {
        _ = Row(dir, out bool flip);
        float x = Math.Clamp((t - Start) * Ticks, 0f, Last);
        int i = Math.Min((int)x, Last - 1);
        Place(Mix(i, x - i, 0), Mix(i, x - i, 3), Mix(i, x - i, 6), dir, flip, judged, out orb, out butt);
    }

    /// <summary>몸 그림의 장 경계와 상관없이 이어지는 자리(구슬 0 → 끝 1 위의 한 점). 지나간 자리를 그릴 때 쓴다.</summary>
    public static Vector2 Trace(float t, float u, Vector2 dir, out float floor)
    {
        _ = Row(dir, out bool flip);
        float x = Math.Clamp((t - Start) * Ticks, 0f, Last - .001f);
        int i = (int)x;
        Place(Curve(i, x - i, 0), Curve(i, x - i, 3), Curve(i, x - i, 6), dir, flip, false, out var orb, out var butt);
        var p = Vector3.Lerp(orb, butt, u);
        floor = p.Y;
        return new(p.X, p.Y - p.Z);
    }

    private static Vector3 Raw(int i, int part) { var r = Path.AsSpan(Math.Clamp(i, 0, Last) * Stride + part, 3); return new(r[0], r[1], r[2]); }
    private static Vector3 Mix(int i, float u, int part) => Vector3.Lerp(Raw(i, part), Raw(i + 1, part), u);

    private static Vector3 Curve(int i, float v, int part)
    {
        var (a, b, c, d) = (Raw(i - 1, part), Raw(i, part), Raw(i + 1, part), Raw(i + 2, part));
        return b + .5f * v * (c - a + v * (2f * a - 5f * b + 4f * c - d + v * (3f * (b - c) + d - a)));
    }

    // 손은 그림의 방향을 따르고, 지팡이는 그 손을 축으로 실제 겨눈 쪽까지 더 돌아간다(많아야 22.5°).
    private static void Place(Vector3 hand, Vector3 orb, Vector3 butt, Vector2 dir, bool flip, bool judged, out Vector3 orbFloor, out Vector3 buttFloor)
    {
        var aim = Ground(dir);
        var held = Turn(hand, judged ? aim : Ground(FacingMath.FromColumn(FacingMath.ToColumn(dir, 8), 8)), flip);
        orbFloor = Screen(held + Turn(orb - hand, aim, flip), orb.Z);
        buttFloor = Screen(held + Turn(butt - hand, aim, flip), butt.Z);

        static Vector3 Screen(Vector2 g, float z) => new(g.X * Unit, g.Y * .5f * Unit + Origin, z * Unit * Lift);
    }

    private static Vector2 Ground(Vector2 v) => Vector2.Normalize(new Vector2(v.X, v.Y * 2f));
    private static Vector2 Turn(Vector3 p, Vector2 front, bool flip) => new Vector2(-front.Y, front.X) * (flip ? -p.X : p.X) + front * p.Y;
}
