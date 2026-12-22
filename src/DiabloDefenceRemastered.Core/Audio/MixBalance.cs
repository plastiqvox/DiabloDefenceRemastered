namespace DiabloDefenceRemastered.Core.Audio;

/// <summary>
/// 겹친 소리의 합 조절(2026-12-22 사용자 "출력초과를 방지하면서 사운드는 풍부하게"). 순수 로직이며 소리 고르기(<see cref="SoundMixer"/>)에는 관여하지 않는다.
/// <para>
/// 재생 중인 소리의 크기를 틱마다 모아 합을 어림한다. 합이 <c>ceiling</c> 아래면 아무것도 줄이지 않는다. 넘으면 넘은 만큼만 분류의 <c>yield</c>(양보)에 비례해 dB 로 줄인다.
/// 전체를 똑같이 줄이면 난전에서 예고·대사까지 작아지므로, 겹쳐도 덜 아쉬운 소리부터 자리를 내준다. 양보 0(경보·대사)은 줄지 않는다.
/// </para>
/// 어림이 빗나간 순간의 피크는 최종 출력의 리미터가 막는다(실시간은 OpenAL, 녹화는 <see cref="PeakLimiter"/>).
/// </summary>
public sealed class MixBalance(MixBalanceDef rules)
{
    private readonly Dictionary<(string File, float Yield), float> _parts = [];

    /// <summary>지금 줄이는 양(dB, 양보 1 기준).</summary>
    public float Cut { get; private set; }

    /// <summary>이번 틱에 나는 소리 하나. <paramref name="level"/> = 줄이기 전 크기. 같은 파일이 겹치면 파형이 비슷해 그대로 더해진다고 본다.</summary>
    public void Add(string file, float level, float yield)
    {
        if (level <= 0f) return;
        _parts[(file, yield)] = _parts.GetValueOrDefault((file, yield)) + level;
    }

    /// <summary>모은 소리로 줄일 양을 정하고 목록을 비운다. 줄이기는 바로, 되돌리기는 <c>release</c> 에 걸쳐 한다.</summary>
    public void Solve(long ticks)
    {
        var need = Need();
        _parts.Clear();
        if (need >= Cut) Cut = need;
        else Cut += (need - Cut) * (1f - MathF.Exp(-ticks / MathF.Max(1f, rules.Release * SoundMixer.TicksPerSecond)));
        if (Cut < .01f) Cut = 0f;
    }

    public float Gain(float yield) => Cut <= 0f || yield <= 0f ? 1f : Attenuation(Cut * yield);

    private float Need()
    {
        if (Total(0f) <= rules.Ceiling) return 0f;
        if (Total(rules.MaxCut) >= rules.Ceiling) return rules.MaxCut;
        float low = 0f, high = rules.MaxCut;
        for (var i = 0; i < 10; i++)
        {
            var mid = (low + high) * .5f;
            if (Total(mid) > rules.Ceiling) low = mid; else high = mid;
        }
        return high;
    }

    // 서로 다른 소리는 최댓값이 한순간에 맞아떨어지지 않으므로 제곱합으로 어림한다
    private float Total(float cut)
    {
        var sum = 0f;
        foreach (var ((_, yield), level) in _parts)
        {
            var v = level * Attenuation(cut * yield);
            sum += v * v;
        }
        return MathF.Sqrt(sum);
    }

    private static float Attenuation(float db) => MathF.Pow(10f, -db / 20f);
}
