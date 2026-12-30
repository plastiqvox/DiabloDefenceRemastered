namespace DiabloDefenceRemastered.Core.Audio;

/// <summary>
/// 보스가 말을 내는 동안 그 보스의 공격음이 비켜 주는 양. 대사는 싸움의 절반을 차지하므로 대사 구간을 통째로 낮추면 보스가 약하게 들린다.
/// 그래서 말소리가 실제로 나는 순간에만 낮추고 말과 말 사이에서는 되돌린다. 소리 고르기에는 관여하지 않는다.
/// </summary>
public sealed class SpeechDuck
{
    // 말소리의 크기(파일 × 음량). 숨소리와 여운은 Quiet 아래, 또렷한 말은 Clear 위다
    private const float Quiet = .02f, Clear = .09f;
    // 낮추기와 되돌리기의 시간(틱). 낱말 사이의 짧은 틈에서는 출렁이지 않는다
    private const float Attack = 2f, Release = 11f;
    private const float BossDip = .5f, AlertDip = .7f, SpellDip = .75f;

    /// <summary>지금 말이 나는 정도(0..1).</summary>
    public float Amount { get; private set; }

    /// <param name="speech">지금 나는 대사의 크기. 대사가 없으면 0.</param>
    public void Tick(float speech, long ticks)
    {
        if (ticks <= 0) return;
        var goal = Math.Clamp((speech - Quiet) / (Clear - Quiet), 0f, 1f);
        Amount += (goal - Amount) * (1f - MathF.Exp(-ticks / (goal > Amount ? Attack : Release)));
        if (goal == 0f && Amount < .005f) Amount = 0f;
    }

    /// <summary>
    /// 이 소리에 곱할 배율. 보스 공격음은 절반, 피하라고 알리는 예고음은 0.7배까지만 낮춘다.
    /// 주문은 대사 중에 이미 낮춰 두었으므로(<see cref="SoundPipeline"/>) 조금만 더 낮춘다.
    /// </summary>
    public float Gain(string category, bool alert) => category switch
    {
        SoundRouter.BossCategory => Dip(alert ? AlertDip : BossDip),
        "weapon_hit" or "weapon_fire" when !alert => Dip(SpellDip),
        _ => 1f,
    };

    private float Dip(float depth) => Amount <= 0f ? 1f : MathF.Pow(depth, Amount);
}
