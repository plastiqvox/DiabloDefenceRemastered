using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using static DiabloDefenceRemastered.Core.Art.OssuaryMotion;

namespace DiabloDefenceRemastered.Core.Art;

// rotfeast_actions.png의 한 칸은 논리 112×96, 발은 (56, 84).
// 복부는 원화에 그려져 있다. 빛과 상처만 포즈별 배꼽 위치를 따라간다.
public static class RotfeastArt
{
    private const int Brace = 1, Roar = 2, Lunge = 3, Inhale = 12;
    public const int Rush = 13, RushFrames = 8, Down = Rush + RushFrames, Rise = Down + 1;
    public const int Maul = Rise + 1, Feast = Maul + 4;

    /// <summary>준비하는 공격. 돌진은 뒷발로 바닥을 긁고, 뿌리기는 담즙을 배로 끌어 올리고, 넓은 내려찍기는 치켜든 주먹에 담즙을 모은다.</summary>
    public enum HeaveKind : byte { Rush, Spray, Crush }

    /// <summary>공격을 준비하는 몸.</summary>
    public readonly record struct Heave(HeaveKind Kind, float Time, float Duration, Vector2 Dir, uint Seed);

    /// <summary>
    /// 돌진과 독 뿌리기, 넓은 내려찍기는 바닥 표시 대신 이 준비 동작이 예고다. 준비가 끝나거나 끊기면 함께 사라진다.
    /// 주먹을 치켜드는 공격은 둘이다(2026-12-23 사용자 "이지선다 느낌으로 몸에서의 전조로"). 맨주먹이면 붙은 상대만 치는 빠른 내려치기, 담즙이 엉기면 둘레까지 터지는 넓은 내려찍기다.
    /// 맨주먹은 여기서 거짓이다. 이펙트가 없는 것이 곧 표시다.
    /// </summary>
    public static bool TryHeave(in EnemyCtx ctx, out Heave heave)
    {
        heave = default;
        var e = ctx.Self;
        ref readonly var a = ref e.Action;
        if (e.Def.Id != "rotfeast" || BossWarningArt.Current(e) is not { Def.Telegraph.Time: > 0f } pattern) return false;
        if (a.SightGated && !ctx.SeenClearly) return false;
        var dash = pattern.Actions is [Dash d] ? d : null;
        HeaveKind kind;
        if (dash is not null) kind = a is { Stage: 1, Sub: Dash.WindingUp } ? HeaveKind.Crush : HeaveKind.Rush;
        else if (IsCrush(pattern)) kind = HeaveKind.Crush;
        else if (pattern.Actions is [Barrage, ..]) kind = HeaveKind.Spray;
        else return false;
        float duration;
        if (a.Stage == 0) duration = BossWarningArt.Duration(ctx, pattern);
        else if (dash is not null && kind == HeaveKind.Crush) duration = dash.Params.FollowUpTime;
        else if (dash is { Params.ChainPause: > 0f } && a is { Sub: 0, Count: > 0 }) duration = dash.Params.ChainPause;
        else return false;
        heave = new(kind, MathF.Min(a.T, duration), duration, kind == HeaveKind.Spray ? e.Facing : a.Dir,
            StableHash.Of(e.Id.Key, (uint)a.BeginTick, (uint)a.Count));
        return true;
    }

    /// <summary>제자리에서 쓰는 넓은 내려찍기. 반경이 없는 내려치기는 붙은 상대만 친다.</summary>
    private static bool IsCrush(PatternAbility? pattern) => pattern?.Actions is [MeleeSlam { Params.Radius: not null }];

    public static int RushPose(float progress) => Rush + Math.Clamp((int)(progress * RushFrames), 0, RushFrames - 1);

    // 원래 보행 시계 24칸에 좌우 발 접지 4장과 중간 보폭 8장을 순서대로 배치한다.
    private static ReadOnlySpan<int> Stride =>
        [4, Walk, Walk + 1, 5, Walk + 2, Walk + 3, 6, Walk + 4, Walk + 5, 7, Walk + 6, Walk + 7];

    // 넘어질 때는 빠르게, 손을 짚고 체중을 옮길 때는 천천히.
    public static int Recovery(float progress) => progress switch
    {
        < .045f => GetUp, < .09f => GetUp + 1, < .18f => GetUp + 2,
        < .29f => GetUp + 3, < .48f => GetUp + 4,
        < .58f => GetUp + 5, < .78f => GetUp + 6,
        < .86f => GetUp + 7, < .94f => GetUp + 8, _ => 0
    };

    public static int Death(float elapsed) => elapsed switch
    {
        < .06f => 8, < .12f => Fall, < .17f => Fall + 1, < .22f => 9,
        < .27f => Fall + 2, < .32f => Fall + 3, < .37f => Fall + 4, < .41f => 10,
        < .45f => Fall + 5, < .49f => Fall + 6, < .53f => Fall + 7, _ => 11
    };

    public static int Pose(Enemy e, PatternAbility? pattern)
    {
        ref readonly var a = ref e.Action;
        if (a.Active && e.Kit.Part(e.PhaseIdx, a.PartIndex) is Devour)
        {
            // 실제로 잡기 전에는 손에 소환수가 나타나지 않는다.
            if (!a.Hit) return a.T < .17f ? Brace : a.T < .46f ? Feast : Eat;
            float bite = (a.T - Devour.GrabTime) / Devour.SwallowTime;
            return bite switch
            {
                < .14f => Eat + 1, < .29f => Feast + 1, < .43f => Eat + 2,
                < .64f => Feast + 2, < .85f => Feast + 3, _ => Eat + 3
            };
        }
        if (pattern?.Actions is [Dash rush] && a.Sub == Dash.WindingUp)
            return CrushWindup(a.T / rush.Params.FollowUpTime);
        if (pattern is { Actions: [MeleeSlam] })
        {
            var attack = e.CurrentSprites.Clips.Attack!;
            float strikeFrame = e.Anim.Time / (attack.FrameTime ?? e.CurrentSprites.FrameTime);
            float impact = (attack.EventFrame ?? 8) - 1;
            if (a.Stage == 0)
                return IsCrush(pattern) ? CrushWindup(a.T / (pattern.Def.Telegraph?.Time ?? .72f)) : SlamWindup(strikeFrame / Math.Max(1, impact));
            return (strikeFrame - impact) switch
            {
                < 1.45f => Maul + 2, < 2.45f => Slam + 3, < 3.6f => Slam + 4, _ => Maul + 3
            };
        }
        if (pattern != null)
        {
            if (pattern.Actions is [Dash dash])
            {
                if (a.Stage == 0 || a.Sub == 0)
                {
                    float windup = a.T / (a.Stage == 0 ? pattern.Def.Telegraph?.Time ?? 1f : dash.Params.ChainPause);
                    return windup switch { < .22f => Inhale, < .82f => Brace, _ => Lunge };
                }
                if (a.Sub == 2)
                {
                    return Recovery(a.T / dash.Params.Recovery);
                }
                // 두 걸음이 한 바퀴. 길게 달려도 발이 멈추지 않고 달린 거리만큼 구른다.
                float cycle = a.T * dash.Params.Speed / (2f * Dash.Stride);
                return RushPose(cycle - MathF.Floor(cycle));
            }
            if (a.Stage == 0)
            {
                float u = a.T / (pattern.Def.Telegraph?.Time ?? .35f);
                return u switch { < .30f => Brace, < .68f => Inhale, _ => Roar };
            }
            // 단발 공격은 타격 직후 바로 후딜 단계로 간다. 클립이 끝날 때까지 반동을 보여 준다.
            var clip = e.CurrentSprites.Clips.Get(pattern.Clip);
            if (clip is null) return 0;
            float left = clip.Sprite.Def.Frames * (clip.FrameTime ?? e.CurrentSprites.FrameTime) - e.Anim.Time;
            return left switch { > .34f => Roar, > .13f => Lunge, > .05f => Brace, _ => 0 };
        }
        if (e.Anim.Clip != ClipKind.Walk || e.CurrentSprites.Clips.Walk is not { } walk) return 0;
        int count = walk.Sprite.Def.Frames;
        int frame = e.Anim.Frame(walk.FrameTime ?? e.CurrentSprites.FrameTime, count);
        return Stride[frame * Stride.Length / Math.Max(1, count)];
    }

    private static int SlamWindup(float progress) => progress switch
    {
        < .18f => Maul, < .35f => Slam, < .50f => Slam + 1,
        < .84f => Maul + 1, _ => Slam + 2
    };

    // 시작은 맨주먹과 같고, 머리 위에서 담즙이 차는 동안 오래 멈춘다. 몸을 보지 않고 박자로 피하면 틀린다.
    private static int CrushWindup(float progress) => progress switch
    {
        < .10f => Maul, < .20f => Slam, < .32f => Slam + 1,
        < .87f => Maul + 1, _ => Slam + 2
    };

    // 치켜든 주먹. 자세마다 정면부터 등까지, 나머지는 좌우를 뒤집는다. 기본값은 몸에 가려 보이지 않는 자리다.
    private static readonly Vector2[][] Knuckles =
    [
        [new(-25, -38), new(-25, -38), default, new(18, -48), new(24, -28)],
        [new(-27, -24), new(-22, -24), default, new(27, -29), new(30, -32)],
        [new(-28, -42), new(-28, -45), new(-27, -48), new(-22, -50), new(20, -53)],
        [new(-6, -72), new(-8, -73), new(-15, -72), new(-13, -72), new(-16, -68)],
        [new(-30, -43), new(-36, -49), new(-37, -52), new(-30, -54), new(-21, -57)]
    ];

    /// <summary>넓은 내려찍기를 준비하는 동안 <paramref name="progress"/>에서의 주먹. 그리는 자세와 같은 시계를 쓴다.</summary>
    public static bool TryFist(Enemy e, float progress, out Vector2 at)
    {
        int dir = FacingMath.ToColumn(e.Facing, 8);
        int pose = CrushWindup(progress);
        at = Knuckles[pose == Maul ? 0 : pose == Maul + 1 ? 3 : pose == Slam + 2 ? 4 : 1 + pose - Slam][dir > 4 ? 8 - dir : dir];
        if (dir > 4) at.X = -at.X;
        at *= e.Def.Scale;
        return at != default;
    }

    // 정면, 좌전방, 왼쪽 순서. 뒷모습은 장기 대신 등 쪽 손상 표시의 기준으로만 쓴다.
    private static readonly (Vector2 Front, Vector2 Diagonal, Vector2 Side)[] Navel =
    [
        (new(0,-31), new(-7,-31), new(-15,-33)),  // 대기
        (new(2,-27), new(-5,-27), new(-12,-27)), // 웅크리기
        (new(0,-35), new(-9,-34), new(-17,-35)), // 포효
        (new(1,-27), new(-6,-26), new(-13,-27)), // 내밀기
        (new(1,-32), new(-6,-32), new(-15,-33)),
        (new(2,-34), new(-7,-34), new(-15,-34)),
        (new(0,-32), new(-6,-32), new(-15,-33)),
        (new(0,-34), new(-7,-34), new(-15,-34)),
        default, default, default, default,       // 사망
        (new(0,-35), new(-9,-34), new(-16,-36)), // 숨 들이쉬기
        // 돌진 원화의 배꼽. 상처와 독주머니의 광원은 같은 위치를 쓴다.
        (new(-1,-31), new(-4,-32), new(-16,-30)),
        (new(4,-28), new(1,-27), new(-13,-27)),
        (new(5,-30), new(1,-30), new(-15,-30)),
        (new(3,-38), new(-5,-37), new(-17,-35)),
        (new(-3,-30), new(-5,-31), new(-14,-30)),
        (new(0,-24), new(-2,-24), new(-11,-25)),
        (new(5,-33), new(0,-32), new(-15,-30)),
        (new(6,-39), new(-1,-38), new(-16,-35)),
        (new(0,-10), new(-2,-10), new(-8,-12)),  // 엎어짐
        (new(2,-17), new(0,-16), new(-9,-16)),   // 일어나기
        (new(-2,-18), new(-7,-18), new(-13,-19)), // 주먹 내려찍기
        (new(3,-30), new(-10,-30), new(-14,-28)),
        (new(4,-11), new(-1,-12), new(-13,-13)),
        (new(0,-21), new(-6,-20), new(-13,-21)),
        (new(0,-27), new(-7,-27), new(-15,-26)), // 포식
        (new(0,-32), new(-7,-32), new(-15,-30)),
        (new(0,-24), new(-7,-24), new(-13,-23)),
        (new(0,-29), new(-7,-29), new(-16,-27))
    ];

    // 웅크린 원화에서 바닥을 긁는 뒷발. 정면부터 등까지, 나머지는 좌우를 뒤집는다.
    private static readonly Vector2[] Heel = [new(8, -6), new(22, -4), new(26, -2), new(18, -1), new(10, -2)];

    public static Vector2 HeelOffset(Enemy e)
    {
        int dir = FacingMath.ToColumn(e.Facing, 8);
        var at = Heel[dir > 4 ? 8 - dir : dir];
        return (dir > 4 ? new Vector2(-at.X, at.Y) : at) * e.Def.Scale;
    }

    /// <summary>돌진을 준비하는 동안의 입. 뒷모습에서는 보이지 않는다.</summary>
    public static bool TryMouth(Enemy e, int pose, out Vector2 at)
    {
        int dir = FacingMath.ToColumn(e.Facing, 8);
        bool up = pose == Inhale;
        at = dir switch
        {
            1 or 7 => up ? new(-9, -63) : new(-11, -44),
            2 or 6 => up ? new(-18, -61) : new(-25, -44),
            _ => up ? new(-1, -63) : new(1, -44)
        };
        if (dir > 4) at.X = -at.X;
        at *= e.Def.Scale;
        return dir is not (3 or 4 or 5);
    }

    public const int Spray = GetUp + 9;

    public static Vector2 BellyOffset(Enemy e, int pose)
    {
        if (pose >= Spray + CryptSheet.Spray.Poses)
        {
            var step = CryptSheet.Spray.Step(pose - Spray);
            return Vector2.Lerp(BellyOffset(e, Spray + step.From), BellyOffset(e, Spray + step.To), step.T);
        }
        int dir = FacingMath.ToColumn(e.Facing, 8);
        (Vector2 Front, Vector2 Diagonal, Vector2 Side) points = pose switch
        {
            Spray => (new Vector2(0, -27), new Vector2(-8, -28), new Vector2(-13, -28)),
            Spray + 1 => (new Vector2(0, -34), new Vector2(-8, -34), new Vector2(-15, -36)),
            Spray + 2 => (new Vector2(0, -37), new Vector2(-9, -36), new Vector2(-17, -37)),
            Spray + 3 => (new Vector2(0, -29), new Vector2(-6, -29), new Vector2(-12, -30)),
            Spray + 4 => (new Vector2(0, -24), new Vector2(-4, -24), new Vector2(-9, -24)),
            Spray + 5 => (new Vector2(0, -28), new Vector2(-8, -28), new Vector2(-15, -29)),
            Spray + 6 => (new Vector2(0, -27), new Vector2(-10, -27), new Vector2(-15, -28)),
            Spray + 7 => (new Vector2(0, -29), new Vector2(-10, -29), new Vector2(-16, -30)),
            Spray + 8 => (new Vector2(0, -29), new Vector2(-10, -28), new Vector2(-16, -29)),
            >= Walk and < Fall => Navel[4 + (pose - Walk) / 2],
            Slam => Navel[Maul], Slam + 1 or Slam + 2 => Navel[Maul + 1],
            Slam + 3 => Navel[Maul + 2], Slam + 4 => Navel[Maul + 3],
            >= Eat and < Eat + 4 => Navel[Feast + pose - Eat],
            GetUp => Navel[Rush + RushFrames - 1], GetUp + 1 => Navel[Rise],
            GetUp + 2 or GetUp + 3 or GetUp + 4 => Navel[Down],
            GetUp + 5 or GetUp + 6 => Navel[Rise],
            GetUp + 7 => Navel[Brace], GetUp + 8 => Navel[0],
            _ => Navel[pose]
        };
        var at = dir switch { 1 or 7 => points.Diagonal, 2 or 6 => points.Side, _ => points.Front };
        if (dir > 4) at.X = -at.X;
        return at * e.Def.Scale;
    }
}
