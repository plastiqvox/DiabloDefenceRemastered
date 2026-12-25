using DiabloDefenceRemastered.Core.Defs;
using DiabloDefenceRemastered.Core.Sim;

namespace DiabloDefenceRemastered.Core.Art;

/// <summary>같은 시전에 속하는 장판들의 중심선을 그리기용으로만 묶는다. 피해 판정과 수명은 각 장판에 남는다.</summary>
public readonly record struct FireWallSpan(Vector2 Start, Vector2 End, float Radius, float Rise, float Fade, float Seed, EffectLightDef? Light)
{
    public const string EffectId = "fx_fire_wall";

    public static void Collect(ReadOnlySpan<Hazard> hazards, int tick, float interpolation, List<FireWallSpan> output)
    {
        output.Clear();
        for (var i = 0; i < hazards.Length; i++)
        {
            var first = hazards[i];
            if (first.Removed || first.Effect is not { Id: EffectId } effect) continue;
            // GroundPoolPattern은 한쪽 끝부터 순서대로 만들고 EntityStore는 삭제 후에도 순서를 지킨다.
            // 중간에 빠진 칸이나 다른 시전까지 이어서 빈 바닥을 태우지 않는다.
            var last = first;
            var step = Vector2.Zero;
            while (i + 1 < hazards.Length)
            {
                var next = hazards[i + 1];
                if (next.Removed || next.Effect?.Id != EffectId || next.SpawnTick != first.SpawnTick ||
                    next.WeaponSlot != first.WeaponSlot || next.Owner != first.Owner || next.Radius != first.Radius) break;
                var delta = next.Pos - last.Pos;
                if (delta.LengthSquared() > 4f * first.Radius * first.Radius ||
                    (last != first && Vector2.DistanceSquared(delta, step) > 0.01f)) break;
                step = delta;
                last = next;
                i++;
            }
            var age = (tick - first.SpawnTick + interpolation) * World.Dt;
            var rise = Math.Clamp(age / 0.35f, 0f, 1f);
            var fade = Math.Clamp(age / 0.08f, 0f, 1f) * Math.Clamp(first.TimeLeft / 0.45f, 0f, 1f);
            if (fade <= 0f || first.Radius <= 0f) continue;
            output.Add(new(first.Pos, last.Pos, first.Radius, rise * (2f - rise), fade,
                StableHash.ToUnit(StableHash.Of(first.Id.Key, (uint)first.SpawnTick)), effect.Light));
        }
    }
}
