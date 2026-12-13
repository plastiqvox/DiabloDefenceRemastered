using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

namespace DiabloDefenceRemastered.Core.Art;

/// <summary>구울 돌진 전용 그림. 일반 좀비와 공유하는 걷기·공격 시계는 그대로 둔다.</summary>
public static class GhoulChargeArt
{
    public const string EyeEffect = "ghoul_eyes";

    public readonly record struct Pose(int Frame, float Height = 0f, Rgb Tint = default, float Alpha = 0f);

    public static Pose Sample(Enemy e)
    {
        ref readonly var a = ref e.Action;
        if (!e.IsAlive || !a.Active || e.Def.Sprites.Def.Clips.Dash is null ||
            e.Kit.Part(e.PhaseIdx, a.PartIndex) is not Charge charge) return default;

        // 1~3은 두 손을 짚는 준비, 4~9는 양손을 번갈아 뻗는 한 주기. 멈추면 준비를 거꾸로 재생한다.
        var p = charge.Params;
        if (a.Stage == 0)
        {
            var progress = Math.Clamp(a.T / MathF.Max(World.Dt, p.Telegraph?.Time ?? 0f), 0f, 1f);
            var frame = Math.Max(1, Lower(progress));
            return p.Telegraph?.Effect.Def is { Procedural: EyeEffect } fx
                ? new Pose(frame, Tint: fx.Tint, Alpha: fx.Alpha * (0.55f + 0.45f * progress))
                : new Pose(frame);
        }
        return a.Stage switch
        {
            1 => Pounce(a.T, MathF.Min(p.Time, a.Point.Length() / MathF.Max(1f, p.Speed))),
            2 => new Pose(Lower(1f - a.T / MathF.Max(World.Dt, p.Stun))),
            _ => default,
        };
    }

    private static Pose Pounce(float time, float landing)
    {
        // 이미 맞닿은 거리에서는 헛점프하지 않는다. 도약 직전 뒷다리를 접고, 정점에서 두 팔을 뻗는다.
        const float flight = 0.34f;
        var duration = MathF.Min(landing, flight);
        var takeoff = landing - duration;
        if (duration >= 0.1f && time >= takeoff - 0.06f && time < landing + 0.08f)
        {
            if (time < takeoff) return new Pose(6);
            if (time >= landing) return new Pose(3);
            var u = (time - takeoff) / duration;
            var peak = 26f * (duration / flight);
            return new Pose(u < 0.45f ? 10 : 11, 4f * peak * u * (1f - u));
        }
        return new Pose(4 + (int)(time * 24f) % 6);
    }

    private static int Lower(float progress) => progress switch
    {
        < 0.12f => 0,
        < 0.34f => 1,
        < 0.60f => 2,
        _ => 3,
    };
}
