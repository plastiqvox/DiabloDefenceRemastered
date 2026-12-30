namespace DiabloDefenceRemastered.Core.Art;

/// <summary>내려치는 손바닥의 길. 표에 적힌 자리(<see cref="GateKnightBody.Neck"/>)는 목에 매달린 투구를 던지던 때의 것이라, 그 투구 한가운데가 지나는 자리로 잰다.</summary>
public static class KnightLimbs
{
    /// <summary>목 뿌리와, 투구 안에서 굵은 목이 꿰이는 자리(모형 그림의 자리).</summary>
    private static readonly Vector3 NeckRoot = GateKnightRig.Mark(512, 484, 205), Pierced = GateKnightRig.Mark(512, 440, 150);

    /// <summary>투구의 뼈에서 잰 투구 한가운데.</summary>
    public static Vector3 HelmHeart => Pierced;

    /// <summary>떨어진 투구의 뼈. <paramref name="neck"/> 은 표가 정한 자리(<see cref="GateKnightBody.Neck"/>), <paramref name="loose"/> 는 스스로 흔들리는 정도다.</summary>
    public static KnightBone Helm(ReadOnlySpan<KnightBone> bones, in (Vector3 At, Vector3 Turn) neck, float clock, float loose)
    {
        // 몸이 거꾸로 구르는 동안에는 가슴을 따라 함께 구른다.
        ref readonly var chest = ref bones[KnightBones.Chest];
        var turn = KnightBone.Yaw(Facing(bones));
        if (chest.Z.Z < .55f) turn = KnightBone.Mix(turn, chest.Rotation, Math.Clamp((.55f - chest.Z.Z) / .5f, 0f, 1f));
        var off = neck.At + new Vector3(.28f * MathF.Sin(1.9f * clock), .2f * MathF.Sin(1.3f * clock + 1f), .22f * MathF.Sin(2.3f * clock + 2f)) * loose;
        var tilt = neck.Turn + new Vector3(5f * MathF.Sin(1.7f * clock), 8f * MathF.Sin(1.2f * clock), 7f * MathF.Sin(1.5f * clock + 1f)) * loose;
        return KnightBone.Move(bones[KnightBones.Neck].At(NeckRoot) + turn.Turn(off)) * turn * KnightBone.Euler(tilt.X, tilt.Y, tilt.Z) * KnightBone.Move(-Pierced);
    }

    private static float Facing(ReadOnlySpan<KnightBone> bones)
    {
        // 앞으로 구르는 동안에도 어깨 줄은 눕지 않는다.
        var f = bones[KnightBones.Chest].X;
        return MathF.Atan2(f.Y, f.X);
    }

    internal static float Ease(float a, float b, float t) => GateKnightBody.Ease(a, b, t);
    internal static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float s)
    {
        float r = 1f - s;
        return a * (r * r * r) + b * (3f * s * r * r) + c * (3f * s * s * r) + d * (s * s * s);
    }
}

/// <summary>땅에서 솟는 손과 그 전에 들썩이는 돌. 자리는 솟는 곳이 원점이다.</summary>
public sealed class KnightSpikes(KnightHand hand, float seed)
{
    public const int Stones = 9;

    public KnightArm Arm { get; } = new(hand);

    /// <summary><paramref name="t"/> 는 솟은 뒤 지난 시간(초, 솟기 전이면 음수).</summary>
    public void Step(float t, float dt) => Arm.Sprout(t, seed, dt);

    /// <summary>들썩이는 돌 하나의 자리.</summary>
    public KnightBone Stone(int j, float t)
    {
        // 돌은 발의 양옆에 모인다. 한가운데에 두면 서 있는 상대의 다리에 가려 솟을 자리가 안 보인다.
        // 큰 돌 넷이 먼저 들려 버티고, 손이 솟는 순간 모두 튀어 올랐다가 손보다 먼저 가라앉는다. 다음 손의 돌이 들릴 때 남아 있으면 어디가 새 자리인지 헷갈린다
        bool lead = j < 4;
        float spread = StableHash.ToUnit(StableHash.Of((uint)j, BitConverter.SingleToUInt32Bits(seed)));
        float pry = lead ? KnightLimbs.Ease(-GateKnightBody.SpikeSwell, -GateKnightBody.SpikeSwell + .14f + .05f * j, t) : KnightLimbs.Ease(-.30f, -.04f, t), burst = KnightLimbs.Ease(-.04f, .03f, t) * (1f - KnightLimbs.Ease(.05f, .24f, t));
        float g = pry * (1f - KnightLimbs.Ease(.36f, .66f, t)), side = j % 2 == 0 ? 1f : -1f, a = (spread - .5f) * 1.9f + (side < 0f ? MathF.PI : 0f), r = (lead ? 2.35f : 1.5f + .45f * (j % 4)) + .45f * g + .4f * burst;
        float shiver = t < 0f ? .20f * MathF.Sin(t * 50f + j * 2f) : 0f;
        var at = new Vector3(MathF.Cos(a) * r, MathF.Sin(a) * r, -.6f + g * ((lead ? 1.45f : .95f) + shiver) + .7f * burst);
        // 안쪽 끝이 들려 바깥으로 기운다. 두께를 줄여야 자갈이 아니라 들린 포석으로 보인다
        float size = (lead ? 1.15f + .15f * spread : .60f + .18f * (j % 3)) * MathF.Min(1f, g * 5f);
        var plate = new KnightBone(Vector3.UnitX * size, Vector3.UnitY * (size * 1.1f), Vector3.UnitZ * (size * .65f), Vector3.Zero);
        return KnightBone.Move(at) * KnightBone.Euler(0f, 0f, ((lead ? 40f : 30f) + 40f * shiver) * side * g) * KnightBone.Yaw(j) * KnightBone.Euler(14f * MathF.Sin(j * 3f) * g, 0f, 14f * MathF.Cos(j * 2f) * g) * plate;
    }

    /// <summary>들린 돌 밑의 틈이 벌어진 정도(0~1).</summary>
    public static float Gap(float t) => KnightLimbs.Ease(-GateKnightBody.SpikeSwell, -GateKnightBody.SpikeSwell + .16f, t) * (1f - KnightLimbs.Ease(.20f, .50f, t));
}

/// <summary>목의 손을 땅에 박은 자리에 밀려 올라온 돌과 흙(<see cref="KnightMove.Burrow"/>). 박은 자리가 원점이다. 손목의 쇠고랑을 반쯤 덮어 꽂힌 것으로 보인다.</summary>
public static class KnightMound
{
    /// <summary>손목을 메운 흙 한 벌, 그 위로 들린 큰 돌 한 벌, 둘레의 잔돌 한 벌.</summary>
    public const int Sets = 3;

    // 돌 사이를 메우는 흙더미. 이것이 없으면 돌을 빙 둘러놓은 것처럼 보인다
    private static KnightBone Soil(int j, float t, uint k)
    {
        float R(uint salt) => StableHash.ToUnit(StableHash.Of(k, salt));
        float rise = KnightLimbs.Ease(.86f, .96f, t), sink = KnightLimbs.Ease(3.44f, 4.02f, t), a = MathF.Tau * (j + .6f * R(1)) / KnightSpikes.Stones, r = j < 3 ? .7f : 1.5f + .9f * R(2), size = (j < 3 ? 1.35f : 1.0f + .5f * R(3)) * rise;
        return KnightBone.Move(new(MathF.Cos(a) * r, MathF.Sin(a) * r, (j < 3 ? .15f : -.12f) - .9f * sink)) * KnightBone.Yaw(a) * KnightBone.Euler(0f, 0f, 16f) * KnightBone.Yaw(MathF.Tau * R(4)) * new KnightBone(Vector3.UnitX * size, Vector3.UnitY * (size * 1.25f), Vector3.UnitZ * (size * 1.1f), Vector3.Zero);
    }

    /// <param name="t">박는 동작이 시작한 뒤 지난 시간(초).</param>
    public static KnightBone Stone(int set, int j, float t, uint seed)
    {
        uint k = StableHash.Of(seed, (uint)(set * KnightSpikes.Stones + j));
        float R(uint salt) => StableHash.ToUnit(StableHash.Of(k, salt));
        if (set == 0) return Soil(j, t, k);
        bool large = set == 1;
        const float struck = .84f;
        float age = t - struck - .05f * R(1), rise = KnightLimbs.Ease(0f, .07f, age), sink = KnightLimbs.Ease(3.42f + .16f * R(2), 3.98f, t), heave = 0f;
        // 박히는 순간 튀어 올랐다가 손목에 기대앉고, 땅속의 손이 솟을 때마다 들썩인다
        for (var n = 0; n < GateKnightBody.Spikes; n++)
        {
            float s = t - GateKnightBody.Spike(n) + .10f;
            heave += KnightLimbs.Ease(0f, .07f, s) * (1f - KnightLimbs.Ease(.07f, .28f, s));
        }
        float hop = age is > 0f and < .30f ? MathF.Sin(age / .30f * MathF.PI) * (large ? .7f : 1.6f + 1.4f * R(3)) : 0f, pull = KnightLimbs.Ease(3.30f, 3.44f, t) * (1f - KnightLimbs.Ease(3.44f, 3.70f, t));
        float a = MathF.Tau * (j + .7f * R(4)) / KnightSpikes.Stones + set, r = (large ? 1.70f + .45f * R(5) : 2.7f + 1.3f * R(5)) + .25f * pull + (large ? 0f : 1.2f * KnightLimbs.Ease(0f, .3f, age) - 1.2f);
        float size = (large ? .70f + .62f * R(6) : .22f + .28f * R(6)) * rise * (1f - (large ? .3f : 1f) * sink), tilt = (large ? 22f + 34f * R(7) : 70f * R(7)) + 7f * heave;
        float z = (large ? .30f + .35f * R(10) : .10f) + hop + (.16f + .10f * R(8)) * heave + .5f * pull - 1.6f * sink;
        // 안쪽 끝이 들려 손목에 기댄다
        return KnightBone.Move(new(MathF.Cos(a) * r, MathF.Sin(a) * r, z)) * KnightBone.Yaw(a) * KnightBone.Euler(0f, 0f, tilt) * KnightBone.Yaw(MathF.Tau * R(9)) * new KnightBone(Vector3.UnitX * size, Vector3.UnitY * size, Vector3.UnitZ * (size * (large ? .8f : 1.2f)), Vector3.Zero);
    }
}
