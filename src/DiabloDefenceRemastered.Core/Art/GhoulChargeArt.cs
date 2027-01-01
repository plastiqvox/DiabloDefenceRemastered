using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

namespace DiabloDefenceRemastered.Core.Art;

/// <summary>구울 돌진 전용 그림. 일반 좀비와 공유하는 걷기·공격 시계는 그대로 둔다.</summary>
public static class GhoulChargeArt
{
    public const string EyeEffect = "ghoul_eyes";

    private const float RestGlow = 0.18f, RushGlow = 0.78f;
    public readonly record struct Pose(int Frame, float Height = 0f, Rgb Tint = default, float Alpha = 0f,
        float BodyGlow = 0f, int AirStep = 0);

    public static Pose Sample(Enemy e)
    {
        if (!e.IsAlive || e.Def.Id != "ghoul") return default;
        var pose = Motion(e);
        // 빙결 중에는 자세와 높이를 보존하고 서리 색만 남긴다.
        return e.FrozenTime > 0f ? pose with { BodyGlow = 0f, Alpha = 0f } : pose;
    }

    /// <summary>이 프레임이 시작될 때 맨손이 바닥을 친다. 질주의 5·8번과, 웅크리거나 착지하며 짚는 3번이다. 뒷발(6·9번)은 바로 뒤따라와 소리로 내면 초당 열여섯 번이 되어 다른 예고를 덮는다.</summary>
    public static bool Pounds(int frame) => frame is 3 or 5 or 8;

    /// <summary>바닥을 차고 뛰어오르는 첫 프레임.</summary>
    public const int LeapFrame = 10;

    private static Pose Motion(Enemy e)
    {
        ref readonly var a = ref e.Action;
        var idle = new Pose(0, BodyGlow: RestGlow);
        if (!a.Active || e.Def.Sprites.Def.Clips.Dash is null ||
            e.Kit.Part(e.PhaseIdx, a.PartIndex) is not Charge charge) return idle;

        // 1~3은 두 손을 짚는 준비, 4~9는 양손을 번갈아 뻗는 한 주기. 멈추면 준비를 거꾸로 재생한다.
        var p = charge.Params;
        if (a.Stage == 0)
        {
            var progress = Math.Clamp(a.T / MathF.Max(World.Dt, p.Telegraph?.Time ?? 0f), 0f, 1f);
            var frame = Math.Max(1, Lower(progress));
            // 예고 첫 순간에 명암 차이를 내고, 뒷모습에서도 출발 시점을 읽을 수 있게 한다.
            var glow = RushGlow * (0.65f + 0.35f * progress);
            return p.Telegraph?.Effect.Def is { Procedural: EyeEffect } fx
                ? new Pose(frame, Tint: fx.Tint, Alpha: fx.Alpha * (0.55f + 0.45f * progress), BodyGlow: glow)
                : new Pose(frame, BodyGlow: glow);
        }
        return a.Stage switch
        {
            1 => Pounce(a.T, Landing(a, p)),
            2 when a.Sub == 1 => idle,
            2 => new Pose(Lower(1f - a.T / MathF.Max(World.Dt, p.Stun)),
                BodyGlow: RestGlow + (RushGlow - RestGlow) * Math.Clamp(1f - a.T / 0.18f, 0f, 1f)),
            _ => idle,
        };
    }

    private const float Flight = 0.34f;

    /// <summary>달리기 시작해서 주인공에게 닿으며 내려앉는 때(초).</summary>
    public static float Landing(in ActionState a, ChargeParams p) => MathF.Min(p.Time, a.Point.Length() / MathF.Max(1f, p.Speed));

    /// <summary>도약의 어디쯤인지: 차고 오르기 직전에는 0보다 작고, 나는 동안 0에서 1, 막 내려앉은 뒤에는 1 이상이다. 달리는 동안에는 null.</summary>
    public static float? Leaping(float time, float landing)
    {
        // 이미 맞닿은 거리에서는 헛점프하지 않는다.
        var duration = MathF.Min(landing, Flight);
        var takeoff = landing - duration;
        return duration >= 0.1f && time >= takeoff - 0.06f && time < landing + 0.08f ? (time - takeoff) / duration : null;
    }

    private static Pose Pounce(float time, float landing)
    {
        // 도약 직전 뒷다리를 접고, 정점에서 두 팔을 뻗는다.
        if (Leaping(time, landing) is { } u)
        {
            if (u < 0f) return new Pose(6, BodyGlow: RushGlow);
            if (time >= landing) return new Pose(3, BodyGlow: RushGlow);
            var peak = 26f * (MathF.Min(landing, Flight) / Flight);
            var arc = 4f * u * (1f - u);
            // 두 발을 차고 무릎을 접은 뒤 기존 10·11번으로 팔을 뻗는다. 낙하 시각과 높이는 그대로 둔다.
            int step = u switch { < .15f => 1, < .31f => 2, < .45f => 3, < .78f => 4, _ => 5 };
            return new Pose(u < 0.45f ? LeapFrame : 11, peak * arc, BodyGlow: RushGlow + (1f - RushGlow) * arc, AirStep: step);
        }
        return new Pose(4 + (int)(time * 24f) % 6, BodyGlow: RushGlow);
    }

    private static int Lower(float progress) => progress switch
    {
        < 0.12f => 0,
        < 0.34f => 1,
        < 0.60f => 2,
        _ => 3,
    };
}
