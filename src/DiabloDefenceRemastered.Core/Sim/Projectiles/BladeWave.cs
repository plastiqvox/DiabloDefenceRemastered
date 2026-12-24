namespace DiabloDefenceRemastered.Core.Sim.Projectiles;

/// <summary>
/// 바닥을 쓸고 나아가는 넓은 날(아르켄의 검기와 균열 — <see cref="WaveDef"/>). 충돌과 그림이 같은 호를 읽는다. 둥글게 퍼지는 파장은 <see cref="ShockRing"/> 이 맡는다.
/// <c>Projectile.Pos</c> 는 호의 가운데 앞날이다. 폭을 <see cref="Lanes"/> 갈래로 나눠 갈래마다 벽까지의 거리를 떠날 때 재 둔다. 기둥에 걸린 갈래만 끊기고 그 뒤는 안전하다.
/// </summary>
public static class BladeWave
{
    public const int Lanes = 13;

    /// <summary>화면 벡터를 바닥 벡터로(세로 두 배).</summary>
    public static Vector2 Floor(Vector2 v) => new(v.X, v.Y * 2f);

    /// <summary>날의 앞쪽과 옆쪽(바닥 단위 벡터).</summary>
    public static Vector2 Front(Vector2 dir) => Vector2.Normalize(Floor(dir));
    public static Vector2 Side(Vector2 front) => new(-front.Y, front.X);

    public static float Traveled(Projectile p) => Vector2.Distance(p.Pos, p.WaveFrom);
    private static float Range(Projectile p) => p.Def.Range ?? 1f;

    public static float Width(WaveDef w, float ratio) => w.Width[0] + (w.Width[1] - w.Width[0]) * Math.Clamp(ratio, 0f, 1f);
    private static float Bow(WaveDef w, float ratio) => w.Bow[0] + (w.Bow[1] - w.Bow[0]) * Math.Clamp(ratio, 0f, 1f);

    /// <summary>폭의 한 자리 <paramref name="v"/>(−1~1)에서 앞날이 가운데보다 뒤처진 거리(바닥 px, 0 이하).</summary>
    public static float Edge(WaveDef w, float ratio, float v) => -Bow(w, ratio) * Width(w, ratio) * v * v;

    /// <summary>가운데 앞날에서 폭의 한 자리까지(화면 px).</summary>
    public static Vector2 Offset(WaveDef w, Vector2 front, float ratio, float v)
    {
        var g = front * Edge(w, ratio, v) + Side(front) * (Width(w, ratio) * v);
        return new(g.X, g.Y * .5f);
    }

    public static float LaneAt(int i) => 2f * i / (Lanes - 1) - 1f;

    /// <summary>그 자리의 날이 벽까지 날 수 있는 거리.</summary>
    public static float Reach(float[] lanes, float v)
    {
        float x = Math.Clamp((v + 1f) * .5f, 0f, 1f) * (Lanes - 1);
        return lanes[(int)MathF.Round(x)];
    }

    // ── 균열의 금 ────────────────────────────────────────────

    /// <summary>주인공의 자리(앞발 끝)에서 몸이 선 바닥까지(화면 px). 금은 이만큼 위에 그린다.</summary>
    public const float Sole = 10f;

    /// <summary>금의 모양을 정하는 씨앗(0~1).</summary>
    public static float Seed(Projectile p) => StableHash.ToUnit(StableHash.Of(p.Id.Key, (uint)p.SpawnTick));

    // BladeWave.fx 의 Hash1·Zig·Path·Width 와 같은 식이다. 한쪽을 바꾸면 다른 쪽도 바꾼다.
    private static float Hash(float x, float seed)
    {
        float p = (x + MathF.Floor(seed * 251f)) * 0.1031f;
        p -= MathF.Floor(p);
        p *= p + 33.33f;
        p *= p + p;
        return p - MathF.Floor(p);
    }

    private static float Zig(float a, float size, float salt, float seed)
    {
        float k = MathF.Floor(a / size), f = a / size - k, from = Hash(k + salt, seed);
        return from + (Hash(k + 1f + salt, seed) - from) * f - 0.5f;
    }

    /// <summary>찍은 자리에서 바닥 거리 <paramref name="along"/> 만큼 간 곳의 금 한가운데(화면 자리).</summary>
    public static Vector2 Fissure(Projectile p, float along)
    {
        float seed = Seed(p), u = Math.Clamp(along / 46f, 0f, 1f);
        float aside = u * u * (3f - 2f * u) * (Zig(along, 47f, 3f, seed) * 30f + Zig(along, 17f, 71f, seed) * 11f);
        var front = Front(p.Vel);
        var g = front * along + Side(front) * aside;
        return p.WaveFrom + new Vector2(g.X, g.Y * 0.5f - Sole);
    }

    /// <summary>그 근처에서 금이 가장 넓게 벌어진 곳.</summary>
    internal static float Widest(Projectile p, float along)
    {
        float seed = Seed(p), best = along, width = float.MinValue;
        for (int i = -3; i <= 3; i++)
        {
            float at = along + i * 7f, wide = Zig(at, 29f, 11f, seed);
            if (wide > width) (best, width) = (at, wide);
        }
        return best;
    }

    /// <summary>떠나는 순간 갈래마다 벽까지의 거리를 잰다. <paramref name="owner"/> 와 벽으로 갈라진 갈래는 처음부터 없다.</summary>
    internal static void Launch(World world, Projectile p, Vector2 owner)
    {
        var wave = p.Def.Wave!;
        if (wave.Ring)
        {
            ShockRing.Launch(world, p, owner);
            return;
        }
        float range = Range(p);
        var dir = Vector2.Normalize(p.Vel);
        var front = Front(dir);
        var lanes = p.WaveLanes is { Length: Lanes } kept ? kept : p.WaveLanes = new float[Lanes];
        p.WaveFrom = p.Pos;
        for (int i = 0; i < Lanes; i++)
        {
            float v = LaneAt(i);
            var a = p.Pos + Offset(wave, front, 0f, v);
            var b = p.Pos + dir * range + Offset(wave, front, 1f, v);
            lanes[i] = range;
            if (world.Nav is { } nav)
            {
                if (!nav.ProjectileLineClear(owner, a)) lanes[i] = 0f;
                else if (!nav.ProjectileLineClear(a, b))
                    lanes[i] = range * Vector2.Distance(a, ProjectilesSystem.LastClear(nav, a, b)) / MathF.Max(1f, Vector2.Distance(a, b));
            }
        }
        // 양옆이 끊긴 실오라기는 혼자 날아가지 않는다.
        float farthest = 0f, before = 0f;
        for (int i = 0; i < Lanes; i++)
        {
            float own = lanes[i], after = i + 1 < Lanes ? lanes[i + 1] : 0f;
            lanes[i] = MathF.Min(own, MathF.Max(before, after));
            before = own;
            farthest = MathF.Max(farthest, lanes[i]);
        }
        p.RangeLeft = farthest;
    }

    /// <summary>지난 틱에서 이번 틱까지 지나간 날이 바닥의 원에 닿았나.</summary>
    public static bool Touches(Projectile p, Vector2 from, Vector2 to, Vector2 at, float body)
    {
        var wave = p.Def.Wave!;
        if (wave.Ring) return ShockRing.Touches(p, from, to, at, body);
        var front = Front(p.Vel);
        float ratio = Traveled(p) / Range(p), width = Width(wave, ratio);
        var rel = Floor(at - to);
        float side = Vector2.Dot(rel, Side(front));
        if (MathF.Abs(side) > width + body) return false;
        float v = Math.Clamp(side / width, -1f, 1f), ahead = Vector2.Dot(rel, front) - Edge(wave, ratio, v);
        if (ahead > body || ahead < -body - wave.Depth - Floor(to - from).Length()) return false;
        return Traveled(p) <= Reach(p.WaveLanes!, v) + 1f;
    }

    /// <summary>이 자리에 닿은 날이 미는 쪽.</summary>
    public static Vector2 Push(Projectile p, Vector2 at) => p.Def.Wave is { Ring: true } ? MathX.NormalizeOr(at - p.WaveFrom, p.Vel) : p.Vel;

    /// <summary>아직 지나가지 않은 날이 이 자리를 쓸고 가나. <paramref name="time"/> = 닿기까지 남은 초, <paramref name="away"/> = 가까운 끝으로 비켜나는 쪽.</summary>
    public static bool Approaches(Projectile p, Vector2 at, float body, out float time, out Vector2 away)
    {
        time = 0f;
        away = default;
        var wave = p.Def.Wave!;
        if (wave.Ring) return ShockRing.Approaches(p, at, body, out time, out away);
        var front = Front(p.Vel);
        var rel = Floor(at - p.Pos);
        float range = Range(p), speed = Floor(p.Vel).Length(), traveled = Traveled(p);
        float side = Vector2.Dot(rel, Side(front)), ahead = Vector2.Dot(rel, front);
        // 닿을 때의 폭과 휨으로 본다. 한 번 어림해 고치면 충분하다.
        float then = traveled + p.Speed * MathF.Max(0f, ahead) / speed;
        float width = Width(wave, then / range);
        if (MathF.Abs(side) > width + body) return false;
        float v = Math.Clamp(side / width, -1f, 1f);
        ahead -= Edge(wave, then / range, v);
        if (ahead < -body - wave.Depth) return false;
        time = MathF.Max(0f, ahead - body) / speed;
        if (traveled + p.Speed * time > MathF.Min(Reach(p.WaveLanes!, v), traveled + p.RangeLeft)) return false;
        var g = Side(front) * (side < 0f ? -1f : 1f);
        away = Vector2.Normalize(new Vector2(g.X, g.Y * .5f));
        return true;
    }
}
