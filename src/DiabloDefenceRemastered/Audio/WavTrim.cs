using DiabloDefenceRemastered.Core.Audio;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Xna.Framework.Audio;

namespace DiabloDefenceRemastered.Audio;

/// <summary>
/// 앞을 잘라 낸 WAV 소리(2026-11-29 — 소리 정의 <c>start</c>, <see cref="SoundBank"/>). 가져오기 출력(16비트 PCM, 모노·스테레오)만 다룬다.
/// <c>fmt</c>·<c>data</c> 덩어리를 찾아 <c>start</c> 초에 해당하는 블록부터 끝까지로 <see cref="SoundEffect"/> 를 만든다.
/// </summary>
public static class WavTrim
{
    public static SoundEffect Load(string path, float start, RoomTone tone = RoomTone.Dry)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length < 12 || Encoding.ASCII.GetString(bytes, 0, 4) != "RIFF" || Encoding.ASCII.GetString(bytes, 8, 4) != "WAVE")
            throw new InvalidDataException("RIFF/WAVE 가 아니다");
        int rate = 0, channels = 0, bits = 0, dataAt = -1, dataLen = 0;
        for (var at = 12; at + 8 <= bytes.Length;)
        {
            var id = Encoding.ASCII.GetString(bytes, at, 4);
            var len = BitConverter.ToInt32(bytes, at + 4);
            if (len < 0 || at + 8 + len > bytes.Length) len = bytes.Length - at - 8;   // 길이가 틀린 data 는 파일 끝까지
            if (id == "fmt ")
            {
                if (BitConverter.ToInt16(bytes, at + 8) != 1) throw new InvalidDataException("PCM 이 아니다");
                channels = BitConverter.ToInt16(bytes, at + 10);
                rate = BitConverter.ToInt32(bytes, at + 12);
                bits = BitConverter.ToInt16(bytes, at + 22);
            }
            else if (id == "data")
            {
                dataAt = at + 8;
                dataLen = len;
            }
            at += 8 + len + (len & 1);
        }
        if (dataAt < 0 || rate <= 0 || channels is < 1 or > 2 || bits != 16) throw new InvalidDataException("16비트 PCM data 가 없다");
        var block = channels * 2;
        var skip = Math.Min(dataLen / block, (int)(start * rate)) * block;
        var count = (dataLen - skip) / block * block;
        if (count <= 0) throw new InvalidDataException($"start {start} 가 소리 길이보다 길다");
        RoomAcoustics.AddReflections(MemoryMarshal.Cast<byte, short>(bytes.AsSpan(dataAt + skip, count)), rate, channels, tone);
        return new SoundEffect(bytes, dataAt + skip, count, rate, channels == 1 ? AudioChannels.Mono : AudioChannels.Stereo, 0, 0);
    }
}
