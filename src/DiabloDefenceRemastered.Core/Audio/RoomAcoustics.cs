namespace DiabloDefenceRemastered.Core.Audio;

public enum RoomTone : byte { Dry, Stone, Distant, BehindWall }

/// <summary>청취자는 주인공 위치다. 카메라 확대와 무관하게 같은 거리에서 같은 크기로 들린다.</summary>
public static class RoomAcoustics
{
    public static (float Gain, RoomTone Tone) At(float distance, bool blocked, bool alert, bool boss = false)
    {
        float t = Math.Clamp((distance - 65f) / 350f, 0f, 1f);
        float gain = 1f - .68f * t * t * (3f - 2f * t);
        if (blocked) gain *= .54f;
        // 보스와는 방 끝에서도 싸운다. 멀리서 휘두르고 내리치는 소리가 음악에 묻히지 않게 조금만 줄인다.
        if (boss) gain = MathF.Max(blocked ? .66f : .82f, gain);
        // 공격을 피할 단서는 벽 뒤에서도 남긴다. 자신의 시전음은 원래 음색 그대로 둔다.
        if (alert) return (MathF.Max(.87f, gain), RoomTone.Dry);
        return (gain, blocked ? RoomTone.BehindWall : distance > 210f ? RoomTone.Distant :
            distance > 8f ? RoomTone.Stone : RoomTone.Dry);
    }

    /// <summary>
    /// 방 잔향으로 보내는 양. 직접음의 음량에 곱해지므로 거리로 줄어든 만큼 덜 줄게 되돌린다. 멀거나 벽에 가릴수록 직접음보다 울림이 더 남는다.
    /// </summary>
    public static float Send(float amount, float gain) => gain <= 0f ? 0f : MathF.Min(1f, amount / MathF.Sqrt(gain));

    /// <summary>울림 길이(초). 규칙 값은 보통 방(하위 32×32, 폭 2048px) 기준이고 방 폭에 비례한다.</summary>
    public static float Decay(ReverbDef rules, float mapWidth) => rules.Decay * Math.Clamp(mapWidth / 2048f, .6f, 1.6f);

    /// <summary>원음의 고역을 깎지 않고 같은 채널의 짧은 석벽 반사만 더한다.</summary>
    public static void AddReflections(Span<short> pcm, int rate, int channels, RoomTone tone)
    {
        if (tone == RoomTone.Dry) return;
        var wet = tone == RoomTone.Stone ? .085f : .13f;
        int a = Math.Max(1, rate * 23 / 1000) * channels;
        int b = Math.Max(1, rate * 47 / 1000) * channels;
        int c = Math.Max(1, rate * 79 / 1000) * channels;
        // 뒤에서부터 처리해 반사음이 섞이기 전의 원본 표본만 참조한다.
        for (int i = pcm.Length - 1; i >= a; i--)
        {
            float taps = pcm[i - a] - (i >= b ? .71f * pcm[i - b] : 0) + (i >= c ? .44f * pcm[i - c] : 0);
            float fade = Math.Min(1f, (pcm.Length - i) * 100f / (rate * channels));
            pcm[i] = (short)Math.Clamp(MathF.Round(pcm[i] + taps * wet * fade), short.MinValue, short.MaxValue);
        }
    }
}
