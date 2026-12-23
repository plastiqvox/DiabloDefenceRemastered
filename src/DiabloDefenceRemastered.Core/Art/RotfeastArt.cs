using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using static DiabloDefenceRemastered.Core.Art.OssuaryMotion;

namespace DiabloDefenceRemastered.Core.Art;

// rotfeast_actions.png의 한 칸은 논리 112×96, 발은 (56, 84).
// 복부는 원화에 그려져 있다. 빛과 피격 파편만 포즈별 배꼽 위치를 따라간다.
public static class RotfeastArt
{
    private const int Brace = 1, Roar = 2, Lunge = 3, Inhale = 12;
    public const int Rush = 13, RushFrames = 8, Down = Rush + RushFrames, Rise = Down + 1;
    public const int Maul = Rise + 1, Feast = Maul + 4;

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
            return SlamWindup(a.T / rush.Params.FollowUpTime);
        if (pattern is { Def.Id: "slam" })
        {
            var attack = e.CurrentSprites.Clips.Attack!;
            float strikeFrame = e.Anim.Time / (attack.FrameTime ?? e.CurrentSprites.FrameTime);
            float impact = (attack.EventFrame ?? 8) - 1;
            if (a.Stage == 0)
                return SlamWindup(strikeFrame / Math.Max(1, impact));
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
                return RushPose(a.T / dash.Params.Time);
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
        // 돌진 원화의 배꼽. 약점 피격 표시와 독주머니의 광원은 같은 위치를 쓴다.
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
