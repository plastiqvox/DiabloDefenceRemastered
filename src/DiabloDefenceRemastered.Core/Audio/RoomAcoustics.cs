namespace DiabloDefenceRemastered.Core.Audio;

public enum RoomTone : byte { Dry, Stone, Distant, BehindWall }

/// <summary>청취자는 주인공 위치다. 카메라 확대와 무관하게 같은 거리에서 같은 크기로 들린다.</summary>
public static class RoomAcoustics
{
    public static (float Gain, RoomTone Tone) At(float distance, bool blocked, bool alert)
    {
        float t = Math.Clamp((distance - 65f) / 350f, 0f, 1f);
        float gain = 1f - .68f * t * t * (3f - 2f * t);
        if (blocked) gain *= .54f;
        // 공격을 피할 단서는 벽 뒤에서도 남긴다. 자신의 시전음은 원래 음색 그대로 둔다.
        if (alert) return (MathF.Max(.87f, gain), RoomTone.Dry);
        return (gain, blocked ? RoomTone.BehindWall : distance > 210f ? RoomTone.Distant :
            distance > 8f ? RoomTone.Stone : RoomTone.Dry);
    }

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
