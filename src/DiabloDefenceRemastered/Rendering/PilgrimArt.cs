using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>숲길 순례자의 그림 고르기, 촉수 끝에 모으는 볼트, 몸에서 타는 불. 모두 적의 상태만 읽는다.</summary>
internal static class PilgrimArt
{
    public const string Tag = "pilgrim";

    /// <summary>쏘기 전 촉수 끝에 모으는 볼트 하나: 끝 아래 바닥(월드 px), 끝의 높이(px), 가려지는 깊이의 y, 쏠 쪽, 모은 정도(0~1), 모으기 시작한 뒤 초, 얼음인지(아니면 불).</summary>
    public readonly record struct HeldBolt(Vector2 Foot, float Height, float Depth, Vector2 Dir, float Charge, float Age, bool Cold, uint Seed);

    public static bool Is(EnemyDef def) => def.Tags.Contains(Tag);

    /// <summary>지금 하는 몸짓의 그림과 장(1부터). 서기·걷기처럼 클립이 그리는 동작이면 null.</summary>
    public static (SpriteDef Sprite, int Frame)? Pose(Enemy e)
    {
        if (!e.IsAlive || PilgrimBody.Pose(e) is not { } pose) return null;
        var set = e.CurrentSprites;
        if (set.Clips.Attack?.Sprite.Def is { } attack && attack.Action == pose.Action) return (attack, pose.Frame);
        foreach (var sprite in set.Poses)
            if (sprite.Def.Action == pose.Action) return (sprite.Def, pose.Frame);
        return null;
    }

    public static HeldBolt? Held(Enemy e, Vector2 foot, float ahead)
    {
        if (!e.IsAlive || !e.Action.Active || (PilgrimMove)e.Action.Stage != PilgrimMove.Cast || e.Kit.Part(e.PhaseIdx, e.Action.PartIndex) is not Pilgrim part) return null;
        const float release = PilgrimBody.CastRelease * PilgrimBody.FrameTime, gather = PilgrimBody.CastGather;
        float t = e.Action.T + ahead, age = t - gather;
        if (age <= 0f || t >= release) return null;
        var (tip, height) = PilgrimBody.CastTip(FacingMath.ToColumn(e.Action.Dir, 8), (int)(t / PilgrimBody.FrameTime));
        var from = foot + tip;
        // 등을 보일 때만 촉수 끝이 몸에 가린다.
        var depth = e.Action.Dir.Y < -.3f ? from.Y : MathF.Max(from.Y, foot.Y + 2f);
        return new(from, height, depth, MathX.NormalizeOr(e.Action.Point - from, e.Action.Dir), Math.Clamp(age / (release - gather - .1f), 0f, 1f), age,
            part.Params.Spell.Def.Light?.Fx == LightFx.Frost, e.Id.Key);
    }

    /// <summary>손끝과 등짐에서 타는 불의 세기. 길잡이는 초롱까지 들어 더 밝다. 쓰러지면 곧 꺼진다.</summary>
    public static float Glow(EnemyDef def, float fallen = 0f) =>
        (def.Id == "pilgrim_lantern" ? 1f : .7f) * Math.Clamp(1f - (fallen - .25f) / .6f, 0f, 1f);
}
