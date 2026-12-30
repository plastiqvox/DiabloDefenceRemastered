using DiabloDefenceRemastered.Core.Audio;
using System.Runtime.InteropServices;
using Microsoft.Xna.Framework.Audio;

namespace DiabloDefenceRemastered.Audio;

/// <summary>
/// WAV 파일(<see cref="WavFile"/>) → 다듬은 소리(<see cref="SoundShaping"/>).
/// <para>
/// MonoGame 3.8.6 의 <c>SoundEffect(buffer, offset, count, …)</c> 는 OpenAL 에서 <c>offset</c> 을 무시하고 버퍼 처음부터 읽는다. WAV 전체를 넘기면 머리글 44바이트가 '딱' 소리로 난다
/// (2026-12-22, 방 반사음을 섞은 몬스터·타격음 전부). 그래서 소리 표본만 담은 새 배열을 넘긴다.
/// </para>
/// </summary>
public static class WavTrim
{
    public static (SoundEffect Effect, LevelEnvelope Levels, bool Mono) Load(string path, float start = 0f, RoomTone tone = RoomTone.Dry, bool soften = false, bool loop = false, SoundEnvelope envelope = default)
    {
        var wav = WavFile.Read(File.ReadAllBytes(path));
        var (rate, channels) = (wav.Rate, wav.Channels);
        var pcm = SoundShaping.Prepare(wav.ToPcm16(), rate, channels, start, tone, soften, loop, envelope);
        if (pcm.Length == 0) throw new InvalidDataException($"start {start} 가 소리 길이보다 길다");
        return (new SoundEffect(MemoryMarshal.AsBytes(pcm.AsSpan()).ToArray(), rate, channels == 1 ? AudioChannels.Mono : AudioChannels.Stereo),
            LevelEnvelope.FromPcm(pcm, rate, channels), channels == 1);
    }
}
