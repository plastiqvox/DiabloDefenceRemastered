namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 벗겨진 투구가 떨어지는 길(2026-12-29). 목 안의 손이 두 번 치받아 투구를 밀어 올리고, 튕겨 나간 투구는 기사의 발 앞에 떨어져 한 번 튀고 굴러 멎는다.
/// 멎은 자리에 싸움이 끝난 뒤까지 남는다. 때는 <see cref="KnightMove.Unhelm"/> 의 시간이고, 자리는 투구가 벗겨질 때의 발밑에서 잰다.
/// </summary>
public static class KnightHelm
{
    private const float Fall = 72f, Low = .84f * Grown;        // 떨어지는 빠르기와, 멎은 투구 한가운데의 높이
    private static readonly Vector2 Rest = new(5.6f, -7.4f);
    /// <summary>투구가 처음 떨어지는 자리(벗겨질 때의 발밑과 몸 기준, 모형 단위).</summary>
    public static Vector2 Landed => Rest * .6f;
    /// <summary>떨어지는 동안 조금 커진다. 이 기사는 머리가 작아 투구를 제 크기로 두면 바닥의 돌과 구별되지 않는다.</summary>
    private const float Grown = 1.35f;
    private static readonly Vector3 From;
    private static readonly Quaternion Worn, Lying = Side(new(.42f, .10f, .90f), new(-.85f, -.75f, .45f));
    private static readonly float Down;
    /// <summary>벗겨진 투구가 바닥에 처음 떨어지는 때(<see cref="KnightMove.Unhelm"/> 의 시간).</summary>
    public static float LandAt => GateKnightBody.BurstAt + Down;

    static KnightHelm()
    {
        Span<KnightBone> bones = stackalloc KnightBone[KnightBones.Count];
        GateKnightRig.Solve(GateKnightBody.Pose(KnightMove.Unhelm, GateKnightBody.BurstAt), bones);
        var helm = Knocked(bones[KnightBones.Helm], GateKnightBody.BurstAt);
        From = helm.At(KnightLimbs.HelmHeart);
        Worn = helm.Spin;
        const float leap = 5f;
        Down = (leap + MathF.Sqrt(leap * leap + 2f * Fall * (From.Z - Low))) / Fall;
    }

    // 정수리와 얼굴이 향하는 쪽으로 자세를 짠다.
    private static Quaternion Side(Vector3 crown, Vector3 face)
    {
        var z = Vector3.Normalize(crown);
        var y = -Vector3.Normalize(face - z * Vector3.Dot(face, z));
        return new KnightBone(Vector3.Cross(y, z), y, z, Vector3.Zero).Spin;
    }

    /// <summary>아직 쓰고 있는 투구가 안에서 치받혀 들썩인다.</summary>
    public static KnightBone Knocked(in KnightBone helm, float t)
    {
        static float Knock(float t, float at) => t < at ? 0f : MathF.Exp(-14f * (t - at)) * MathF.Min(1f, (t - at) / .025f);
        const float at = GateKnightBody.BurstAt;
        float lift = .34f * Knock(t, at - .42f) + .52f * Knock(t, at - .20f) + .85f * GateKnightBody.Ease(at - .05f, at, t), tip = 7f * Knock(t, at - .42f) - 9f * Knock(t, at - .20f);
        var turned = helm * KnightBone.About(KnightLimbs.HelmHeart, KnightBone.Euler(0f, 0f, tip));
        return new(turned.X, turned.Y, turned.Z, turned.T + helm.Z * lift);
    }

    /// <summary>떨어지고 있거나 멎은 투구의 뼈. 기사가 어느 쪽을 보고 있었든 멎은 투구는 사슬 드리개를 깔고 비스듬히 서서 눈구멍을 화면 쪽으로 보인다. 뚫린 밑이 보이면 투구로 읽히지 않는다. 원점은 투구 한가운데다.</summary>
    /// <param name="yaw">벗겨질 때의 몸 돌림. 돌려주는 뼈는 이만큼 돌리기 전의 것이다.</param>
    public static KnightBone At(float t, float yaw)
    {
        const float leap = 5f, hop = .24f;
        float s = MathF.Max(0f, t - GateKnightBody.BurstAt), over = s - Down;
        float z = s < Down ? From.Z + leap * s - Fall * .5f * s * s : over < hop ? Low + Fall * .5f * over * (hop - over) : over < hop * 1.45f ? Low + Fall * .5f * (over - hop) * (hop * 1.45f - over) : Low;
        // 날아가며 길의 대부분을 가고, 튀고 구르며 느려진다
        float go = s < Down ? .60f * s / Down : .60f + .40f * (1f - MathF.Exp(-4.2f * over)) / (1f - MathF.Exp(-4.2f * 1.4f));
        go = MathF.Min(1f, go);
        var at = new Vector3(Vector2.Lerp(new(From.X, From.Y), Rest, go), z);
        var turn = KnightBone.From(Quaternion.Slerp(Worn, (KnightBone.Yaw(-yaw) * KnightBone.From(Lying)).Spin, MathF.Min(1f, go * 1.06f)));
        // 멎기 전에 제 무게로 건들거린다
        float rock = over > 0f ? 13f * MathF.Exp(-3.6f * over) * MathF.Sin(over * 15f) : 0f;
        return KnightBone.Move(at) * KnightBone.Euler(rock * .5f, 0f, rock) * turn * KnightBone.Scale(float.Lerp(1f, Grown, go));
    }

    /// <summary>멎는 때(초).</summary>
    public const float Still = GateKnightBody.BurstAt + 2.2f;
}
