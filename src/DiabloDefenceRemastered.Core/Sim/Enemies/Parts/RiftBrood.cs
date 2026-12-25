using DiabloDefenceRemastered.Core.Sim.Director;
using DiabloDefenceRemastered.Core.Sim.Projectiles;

namespace DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

public sealed record RiftBroodParams
{
    public required DefRef<EnemyDef> Enemy { get; init; }
    public int Count { get; init; } = 4;
    /// <summary>이 보스가 틈에서 부른 같은 적의 동시 상한.</summary>
    public int AliveCap { get; init; } = 8;
    public float DamageMul { get; init; } = 1f;
    /// <summary>균열의 머리가 지나간 뒤 첫 머리가 나올 때까지(초)와, 마리마다 더 늦는 폭.</summary>
    public float Wait { get; init; } = 0.35f;
    public float Jitter { get; init; } = 0.4f;
    /// <summary>머리가 보이고 나서 다 기어 나올 때까지(초).</summary>
    public float Climb { get; init; } = 0.9f;
}

/// <summary>
/// 달리는 균열이 열어 놓은 틈에서 벌레가 기어 나온다(아르켄 2페이즈, 2026-12-24 사용자 "갈라진 땅에서 벌레 기어 올라오는 건?").
/// 자리는 그려진 금 위이고, 벽에 막혀 금이 가지 않은 곳에서는 나오지 않는다.
/// </summary>
internal static class RiftBrood
{
    private const float Near = 70f, Far = 480f;   // 찍은 자리에서 나오는 곳까지(화면 px). 너무 멀면 화면 밖이다.

    public static void Hatch(in EnemyCtx ctx, RiftBroodParams p, Projectile rift)
    {
        var w = ctx.World;
        var self = ctx.Self;
        if (!p.Enemy.IsBound || rift.WaveLanes is not { } lanes) return;
        var def = p.Enemy.Def;
        var alive = 0;
        foreach (var e in w.Enemies.Items)
            if (e.IsAlive && e.Summoner == self.Id && e.Def.Id == def.Id) alive++;
        var room = MathF.Min(BladeWave.Reach(lanes, 0f), Far) - Near;
        if (room < 30f) return;
        var want = SpawnGate.Reserve(w, SpawnSource.Summon, Math.Min(p.Count, p.AliveCap - alive));
        var front = BladeWave.Front(rift.Vel);
        var pace = BladeWave.Floor(Vector2.Normalize(rift.Vel)).Length();
        var body = EnemyFactory.BodyRadius(w, def, EnemyRank.Normal);
        var side = ctx.Rng.Range(0f, 1f) < 0.5f ? -1f : 1f;
        for (var i = 0; i < want; i++, side = -side)
        {
            var along = BladeWave.Widest(rift, (Near + room * (i + ctx.Rng.Range(0.2f, 0.8f)) / want) * pace);
            var turn = MathF.PI * 0.5f + ctx.Rng.Range(-0.6f, 0.6f);
            var late = p.Wait + ctx.Rng.Range(0f, p.Jitter);
            var hole = BladeWave.Fissure(rift, along);
            // 번갈아 양쪽으로 나온다. 그쪽이 벽이면 반대쪽으로 나온다.
            var dir = Turned(front, turn * side);
            if (!Fits(w, hole, dir, body, out var pos) && !Fits(w, hole, dir = Turned(front, -turn * side), body, out pos)) continue;
            var e = EnemyFactory.Create(w, def, EnemyRank.Normal, [], pos, new SpawnContext(SpawnSource.Summon, self.Id), LifeState.Emerging);
            e.Summoner = self.Id;
            e.DamageMul *= p.DamageMul;
            var start = w.Tick + MathX.SecondsToTicks(along / pace / rift.Speed + late, World.Dt);
            e.Crawl = new CrawlClock(dir, start);
            e.WakeTick = start + MathX.SecondsToTicks(p.Climb, World.Dt);
        }
    }

    private static bool Fits(World w, Vector2 hole, Vector2 dir, float body, out Vector2 pos)
    {
        pos = hole + new Vector2(dir.X, dir.Y * 0.5f) * CrawlClock.Reach;
        return w.Nav.IsInsideMap(pos) && w.Nav.Clearance(pos) >= body + 4f && w.Nav.ProjectileLineClear(hole, pos);
    }

    private static Vector2 Turned(Vector2 v, float angle)
    {
        var (sin, cos) = MathF.SinCos(angle);
        return new(v.X * cos - v.Y * sin, v.X * sin + v.Y * cos);
    }
}
