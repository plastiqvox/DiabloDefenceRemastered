namespace DiabloDefenceRemastered.Core.Sim.Projectiles;

/// <summary>
/// 찍은 자리에서 바닥을 타고 둥글게 퍼지는 파장(<see cref="WaveDef.Ring"/>). 지나가는 물마루에 닿을 때만 맞고 안쪽은 안전하다.
/// 투사체는 바닥에서 1px이 화면 1px인 가로로 날려 <see cref="Radius"/> 가 곧 바닥 반지름이 되게 한다. 방향마다 벽까지의 거리를 떠날 때 재 두므로 기둥 뒤에는 닿지 않는다.
/// </summary>
public static class ShockRing
{
    public const int Lanes = 96;

    /// <summary>찍은 자리에서 물마루까지(바닥 px).</summary>
    public static float Radius(Projectile p) => BladeWave.Traveled(p);

    /// <summary>찍은 자리에서 본 바닥 벡터 쪽으로 파장이 갈 수 있는 거리.</summary>
    public static float Reach(float[] lanes, Vector2 floor)
    {
        int i = (int)MathF.Round(MathF.Atan2(floor.Y, floor.X) / MathF.Tau * Lanes);
        return lanes[(i % Lanes + Lanes) % Lanes];
    }

    internal static void Launch(World world, Projectile p, Vector2 owner)
    {
        float range = p.Def.Range ?? 1f;
        var lanes = p.WaveLanes is { Length: Lanes } kept ? kept : p.WaveLanes = new float[Lanes];
        // 구슬이 벽 너머를 찍었으면 왕이 선 쪽 벽 앞에서 퍼진다.
        if (world.Nav is { } side && !side.ProjectileLineClear(owner, p.Pos)) p.Pos = ProjectilesSystem.LastClear(side, owner, p.Pos);
        p.WaveFrom = p.Pos;
        p.Vel = new Vector2(p.Speed, 0f);
        for (int i = 0; i < Lanes; i++)
        {
            var (sin, cos) = MathF.SinCos(MathF.Tau * i / Lanes);
            var end = p.Pos + new Vector2(cos, sin * .5f) * range;
            lanes[i] = range;
            if (world.Nav is { } nav && !nav.ProjectileLineClear(p.Pos, end))
                lanes[i] = range * Vector2.Distance(p.Pos, ProjectilesSystem.LastClear(nav, p.Pos, end)) / Vector2.Distance(p.Pos, end);
        }
        // 양옆이 막힌 실오라기는 혼자 나아가지 않는다.
        float farthest = 0f, first = lanes[0], before = lanes[Lanes - 1];
        for (int i = 0; i < Lanes; i++)
        {
            float own = lanes[i], after = i + 1 < Lanes ? lanes[i + 1] : first;
            lanes[i] = MathF.Min(own, MathF.Max(before, after));
            before = own;
            farthest = MathF.Max(farthest, lanes[i]);
        }
        p.RangeLeft = farthest;
    }

    /// <summary>지난 틱에서 이번 틱까지 지나간 물마루가 바닥의 원에 닿았나.</summary>
    public static bool Touches(Projectile p, Vector2 from, Vector2 to, Vector2 at, float body)
    {
        var rel = BladeWave.Floor(at - p.WaveFrom);
        float radius = Vector2.Distance(to, p.WaveFrom), ahead = rel.Length() - radius;
        if (ahead > body || ahead < -body - p.Def.Wave!.Depth - Vector2.Distance(from, to)) return false;
        return radius <= Reach(p.WaveLanes!, rel) + 1f;
    }

    /// <inheritdoc cref="BladeWave.Approaches"/>
    /// <remarks>옆으로는 벗어날 수 없으므로 <paramref name="away"/> 는 물마루를 넘어 안쪽으로 가는 쪽이다. 마주 구르면 가장 짧게 겹친다.</remarks>
    public static bool Approaches(Projectile p, Vector2 at, float body, out float time, out Vector2 away)
    {
        var rel = at - p.WaveFrom;
        away = -MathX.NormalizeOr(rel, Vector2.UnitX);
        float radius = Radius(p), ahead = BladeWave.Floor(rel).Length() - radius;
        time = MathF.Max(0f, ahead - body) / MathF.Max(1f, p.Speed);
        return ahead >= -body - p.Def.Wave!.Depth
            && radius + p.Speed * time <= MathF.Min(Reach(p.WaveLanes!, BladeWave.Floor(rel)), radius + p.RangeLeft);
    }
}
