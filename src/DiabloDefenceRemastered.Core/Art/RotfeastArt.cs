using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

namespace DiabloDefenceRemastered.Core.Art;

/// <summary>모르덴이 공격을 준비하는 몸의 예고. 자세 번호와 자리는 <see cref="MordenBody"/> 가 맡는다.</summary>
public static class RotfeastArt
{
    /// <summary>준비하는 공격. 돌진은 뒷발로 바닥을 긁고, 뿌리기는 배 속에서 담즙이 끓고, 토하기는 그것이 목을 타고 오르고(<see cref="MordenBile"/>), 넓은 내려찍기는 치켜든 주먹에 담즙을 모은다.</summary>
    public enum HeaveKind : byte { Rush, Spray, Crush, Retch }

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
        if (a.SightGated && !pattern.Sighted(ctx)) return false;
        var dash = pattern.Actions is [Dash d] ? d : null;
        HeaveKind kind;
        if (dash is not null) kind = HeaveKind.Rush;
        else if (IsCrush(pattern)) kind = HeaveKind.Crush;
        else if (pattern.Actions is [Barrage, ..]) kind = HeaveKind.Spray;
        else if (pattern.Actions is [Vomit, ..]) kind = HeaveKind.Retch;
        else return false;
        float duration;
        if (a.Stage == 0) duration = BossWarningArt.Duration(ctx, pattern);
        else if (dash is { Params.ChainPause: > 0f } && a is { Sub: 0, Count: > 0 }) duration = dash.Params.ChainPause;
        else return false;
        heave = new(kind, MathF.Min(a.T, duration), duration, kind is HeaveKind.Spray or HeaveKind.Retch ? e.Facing : a.Dir,
            StableHash.Of(e.Id.Key, (uint)a.BeginTick, (uint)a.Count));
        return true;
    }

    /// <summary>제자리에서 쓰는 넓은 내려찍기. 반경이 없는 내려치기는 붙은 상대만 친다.</summary>
    private static bool IsCrush(PatternAbility? pattern) => pattern?.Actions is [FistBlow { Params.Motion: FistMotion.Crush }];
}
