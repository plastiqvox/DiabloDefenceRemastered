using DiabloDefenceRemastered.Core.Sim;

namespace DiabloDefenceRemastered.Core.Art;

/// <summary>로트피스트의 비행과 착탄 연출. 피해 판정은 기존 지면 좌표를 그대로 사용한다.</summary>
public static class RotAcidMotion
{
    public const string GlobId = "pj_rot_glob", SpatterId = "pj_rot_spatter", ShotId = "pj_rot_shot", SpitId = "pj_larva_spit", PoolId = "fx_poison_pool", CrushId = "fx_venom_crush";
    public const string LavaId = "fx_meteor_fire";
    public const float Projection = 0.8660254f;
    /// <summary>튀어 오른 독물이 떨어지는 가속도(px/s²).</summary>
    public const float Gravity = 560f;

    /// <summary>바닥에 터진 독물이 끝까지 밀려 나가는 시간(초).</summary>
    public const float SpillTime = 0.38f;
    /// <summary>터진 뒤 <paramref name="age"/> 초까지 밀려 나간 몫(0..1). 배로 덮친 둘레의 판정(<see cref="Sim.Enemies.Parts.DashSpillParams"/>)과 그림이 같이 쓴다.</summary>
    public static float Spilled(float age) => (1f - MathF.Exp(-6.5f * Math.Clamp(age, 0f, SpillTime))) / (1f - MathF.Exp(-6.5f * SpillTime));

    /// <summary><c>RotAcidArt</c>가 액체로 그리는 탄(토해 낸 덩어리·첨벙여 튄 독물·뿌리는 탄막·기생체가 뱉은 독).</summary>
    public static bool Draws(ProjectileDef def) => def.Id == GlobId || Small(def.Id);

    /// <summary>장판 없이 터진 자국만 남기는 작은 탄.</summary>
    public static bool Small(string? id) => id is SpatterId or ShotId or SpitId;

    // 두 장판은 고정이다. 생성 시각으로 한 번만 재생하면 피해 틱이나 화면 재진입 때 다시 터지지 않는다.
    public static bool TryIgnition(Hazard acid, Hazard lava, float interpolation, out Vector2 contact, out float age)
    {
        contact = default;
        age = 0f;
        if (acid.Removed || lava.Removed || acid.Effect?.Id != PoolId || lava.Effect?.Id != LavaId) return false;
        var reach = acid.Radius + lava.Radius;
        var near = acid.Nearest(lava.Pos);
        var d2 = Vector2.DistanceSquared(near, lava.Pos);
        if (d2 >= reach * reach || reach <= 0f) return false;
        // 먼저 떨어진 독늪은 운석의 섬광이 걷히고 균열이 열릴 때, 새 독방울은 퍼지는 순간에 반응한다.
        var fraction = MathF.Sqrt(d2) / reach;
        age = MathF.Min(acid.Age - (0.025f + 0.16f * fraction * fraction), lava.Age - (0.38f + 0.12f * fraction))
            + interpolation * World.Dt;
        if (age < 0f || age >= 0.82f) return false;
        contact = Vector2.Lerp(near, lava.Pos, acid.Radius / reach);
        return true;
    }

    // 직선으로 날아가는 탄의 실제 남은 거리로 높이를 정한다. 부채꼴 다섯 발은 각각 사거리가 다르다.
    public static float Height(float distance, float remaining)
    {
        var range = distance + remaining;
        var t = range > 0f ? Math.Clamp(distance / range, 0f, 1f) : 1f;
        return (1f - t) * (50f + Math.Min(100f, range * 0.56f) * t);
    }

    // 발에 차여 바닥에서 솟았다가 같은 빠르기로 떨어진다. 낮게 날아 주인공 몸 높이를 지나므로 보이는 자리와 맞는 자리가 같다.
    public static float SpatterHeight(float distance, float remaining, float speed) =>
        0.5f * Gravity * MathF.Max(0f, distance) * MathF.Max(0f, remaining) / (speed * speed);

    /// <summary>기생체가 치켜든 입의 높이와 몸 중심에서 입까지의 거리(px).</summary>
    public const float SpitMouth = 15f, SpitReach = 13f;

    // 치켜든 입에서 나와 완만하게 떨어진다. 주인공 몸 높이 아래로만 난다.
    public static float SpitHeight(float distance, float remaining, float speed)
    {
        var range = MathF.Max(1f, distance + remaining);
        return SpitMouth * MathF.Max(0f, remaining) / range + 0.4f * SpatterHeight(distance, remaining, speed);
    }

    /// <summary>뿌린 탄이 배 높이에서 바닥까지 떨어지는 시간과 그다음 한 번 튀는 시간(초).</summary>
    public const float ShotDrop = 0.28f, ShotSkip = 0.40f;

    // 배에서 쏟아져 바닥을 스치듯 튀며 나아간다. 탄막은 늘 낮게 깔려야 빈틈이 보이는 대로 읽힌다.
    public static float ShotHeight(float age)
    {
        age = MathF.Max(0f, age);
        if (age < ShotDrop) return 0.5f * Gravity * (ShotDrop * ShotDrop - age * age);
        var t = (age - ShotDrop) % ShotSkip;
        return 0.2f * Gravity * t * (ShotSkip - t);
    }

    // 각 웅덩이의 생성 시점에 정한 속도를 유지한다. 가장 느린 경우도 다음 피해 틱 전에 다 퍼진다.
    public static float Spread(float age, float seed)
    {
        var t = Math.Clamp(age / (0.19f + 0.23f * seed), 0f, 1f);
        return 1f - (1f - t) * (1f - t) * (1f - t);
    }
}
