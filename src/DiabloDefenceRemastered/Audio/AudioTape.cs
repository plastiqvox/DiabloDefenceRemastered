using DiabloDefenceRemastered.Core.Audio;
using System.Runtime.InteropServices;
using System.Text;

namespace DiabloDefenceRemastered.Audio;

/// <summary>
/// <c>--record</c> 소리(2026-12-04 사용자 "소리가 안 나는데"): 녹화는 실시간보다 느리게 돌아 장치 출력을 그대로 녹음하면 화면과 어긋난다.
/// 그래서 <see cref="SoundBank"/>·<see cref="MusicPlayer"/> 가 인스턴스를 틀고·음량을 바꾸고·멈춘 앱 틱을 적어 두고(<see cref="Start"/>·<see cref="Volume"/>·<see cref="Stop"/>),
/// 녹화가 끝나면 같은 WAV 를 그 틱에 맞춰 다시 섞는다(<see cref="Render"/>) — 화면과 틱 단위(1/60초)로 맞는다.
/// <list type="bullet">
/// <item>음량은 인스턴스 Volume 그대로(설정·분류·거리 배율이 이미 곱해짐), 높낮이는 옥타브 → 재생 배율 2^p.</item>
/// <item>좌우: 모노 소리만 등전력(가운데 0.707 씩 — OpenAL Soft 와 비슷). 스테레오 소리는 OpenAL 처럼 좌우를 무시한다.</item>
/// <item>일시정지(<c>SetPaused</c>)는 적지 않는다 — 녹화 장면은 보통 멈추지 않는다.</item>
/// </list>
/// 녹화 중에만 <see cref="Active"/> 가 있다(DevRunner 가 건다). 장치는 출력 없는 것(<c>ALSOFT_DRIVERS=null</c>)이라 녹화 중 스피커로는 안 난다.
/// </summary>
public sealed class AudioTape(Func<long> clock)
{
    public const int Rate = 48000;

    /// <summary>녹화 중인 테이프(없으면 null — 소리 쪽은 null 이면 아무것도 안 한다).</summary>
    public static AudioTape? Active { get; set; }

    private readonly Dictionary<object, Voice> _live = new(ReferenceEqualityComparer.Instance);
    private readonly List<Voice> _all = [];

    public int Voices => _all.Count;

    /// <summary>인스턴스를 틀었다. <paramref name="trimStart"/> = 앞에서 잘라 낸 초(소리 정의 <c>start</c>).</summary>
    public void Start(object instance, string path, float trimStart, float volume, float pan, float pitchOctaves, bool looped, RoomTone tone = RoomTone.Dry)
    {
        var v = new Voice(path, trimStart, clock(), pan, MathF.Pow(2f, pitchOctaves), looped, tone);
        v.Volumes.Add((v.StartTick, volume));
        _live[instance] = v;
        _all.Add(v);
    }

    /// <summary>음량이 바뀌었다(같은 값이면 적지 않음).</summary>
    public void Volume(object instance, float volume)
    {
        if (!_live.TryGetValue(instance, out var v)) return;
        if (MathF.Abs(v.Volumes[^1].Volume - volume) < 1e-4f) return;
        var t = clock();
        if (v.Volumes[^1].Tick == t) v.Volumes[^1] = (t, volume);
        else v.Volumes.Add((t, volume));
    }

    public void Stop(object instance)
    {
        if (!_live.Remove(instance, out var v)) return;
        v.StopTick = clock();
    }

    /// <summary>
    /// 앱 틱 <paramref name="fromTick"/> 를 0초로 <paramref name="seconds"/> 초 길이 스테레오 16비트 WAV 를 쓴다(그 전에 시작해 이어지는 소리도 중간부터).
    /// 못 읽는 파일은 건너뛰고 경고 목록에 넣는다. 반환 = 섞은 소리 수.
    /// </summary>
    public int Render(long fromTick, double seconds, string wavPath, List<string> warnings)
    {
        var total = (int)Math.Ceiling(seconds * Rate);
        var mix = new float[total * 2];
        var cache = new Dictionary<(string, RoomTone, float), Pcm?>();
        var mixed = 0;
        foreach (var v in _all)
        {
            var key = (v.Path, v.Tone, v.TrimStart);
            if (!cache.TryGetValue(key, out var pcm))
            {
                try { pcm = Pcm.Load(v.Path, v.Tone, v.TrimStart); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    warnings.Add($"{v.Path}: {e.Message}");
                    pcm = null;
                }
                cache[key] = pcm;
            }
            if (pcm is null || pcm.Frames == 0) continue;
            if (Mix(v, pcm, fromTick, mix)) mixed++;
        }
        WriteWav(wavPath, mix);
        return mixed;
    }

    private static bool Mix(Voice v, Pcm pcm, long fromTick, float[] mix)
    {
        var total = mix.Length / 2;
        var trim = Math.Min(pcm.Frames - 1, (int)(v.TrimStart * pcm.Rate));
        var length = pcm.Frames - trim;
        var step = pcm.Rate * (double)v.Pitch / Rate;           // 출력 한 표본마다 원본에서 나아가는 표본
        var startAt = (v.StartTick - fromTick) / 60.0 * Rate;   // 출력 표본 자리(음수면 녹화 전에 시작)
        var stopAt = v.StopTick == long.MaxValue ? double.MaxValue : (v.StopTick - fromTick) / 60.0 * Rate;
        var first = (int)Math.Max(0, Math.Ceiling(startAt));
        var last = (int)Math.Min(total, Math.Min(stopAt, v.Looped ? double.MaxValue : startAt + length / step));
        if (last <= first) return false;

        var (gl, gr) = pcm.Channels == 1 ? (MathF.Cos((v.Pan + 1f) * MathF.PI / 4f), MathF.Sin((v.Pan + 1f) * MathF.PI / 4f)) : (1f, 1f);
        var vi = 0;
        for (var n = first; n < last; n++)
        {
            // 이 표본 시각의 음량(틱마다 계단)
            var tick = fromTick + n * 60.0 / Rate;
            while (vi + 1 < v.Volumes.Count && v.Volumes[vi + 1].Tick <= tick) vi++;
            var vol = v.Volumes[vi].Volume;
            if (vol <= 0f) continue;
            var pos = (n - startAt) * step;
            if (v.Looped) pos %= length;
            var i0 = (int)pos;
            if (i0 >= length) break;
            var frac = (float)(pos - i0);
            var i1 = i0 + 1 < length ? i0 + 1 : v.Looped ? 0 : i0;
            var a = trim + i0;
            var b = trim + i1;
            if (pcm.Channels == 1)
            {
                var s = pcm.Data[a] + (pcm.Data[b] - pcm.Data[a]) * frac;
                mix[n * 2] += s * vol * gl;
                mix[n * 2 + 1] += s * vol * gr;
            }
            else
            {
                mix[n * 2] += (pcm.Data[a * 2] + (pcm.Data[b * 2] - pcm.Data[a * 2]) * frac) * vol;
                mix[n * 2 + 1] += (pcm.Data[a * 2 + 1] + (pcm.Data[b * 2 + 1] - pcm.Data[a * 2 + 1]) * frac) * vol;
            }
        }
        return true;
    }

    private static void WriteWav(string path, float[] mix)
    {
        using var w = new BinaryWriter(File.Create(path));
        var bytes = mix.Length * 2;
        w.Write(Encoding.ASCII.GetBytes("RIFF"));
        w.Write(36 + bytes);
        w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
        w.Write(16);
        w.Write((short)1);
        w.Write((short)2);
        w.Write(Rate);
        w.Write(Rate * 4);
        w.Write((short)4);
        w.Write((short)16);
        w.Write(Encoding.ASCII.GetBytes("data"));
        w.Write(bytes);
        foreach (var s in mix)
        {
            // 여럿이 겹쳐 1 을 넘으면 부드럽게 눌러 깨짐 대신 살짝 줄인다
            var x = MathF.Abs(s) <= 0.9f ? s : MathF.Sign(s) * (0.9f + 0.1f * MathF.Tanh((MathF.Abs(s) - 0.9f) / 0.1f));
            w.Write((short)Math.Clamp((int)MathF.Round(x * 32767f), -32768, 32767));
        }
    }

    private sealed class Voice(string path, float trimStart, long startTick, float pan, float pitch, bool looped, RoomTone tone)
    {
        public RoomTone Tone { get; } = tone;
        public string Path { get; } = path;
        public float TrimStart { get; } = trimStart;
        public long StartTick { get; } = startTick;
        public float Pan { get; } = pan;
        public float Pitch { get; } = pitch;
        public bool Looped { get; } = looped;
        public long StopTick { get; set; } = long.MaxValue;
        public List<(long Tick, float Volume)> Volumes { get; } = [];
    }

    /// <summary>WAV(PCM 8·16·24비트, IEEE float 32비트, 모노·스테레오) → −1..1 float(채널 엇갈림).</summary>
    private sealed class Pcm
    {
        public required int Rate { get; init; }
        public required int Channels { get; init; }
        public required float[] Data { get; init; }
        public int Frames => Data.Length / Channels;

        public static Pcm Load(string path, RoomTone tone, float start)
        {
            var bytes = File.ReadAllBytes(path);
            if (bytes.Length < 12 || Encoding.ASCII.GetString(bytes, 0, 4) != "RIFF" || Encoding.ASCII.GetString(bytes, 8, 4) != "WAVE")
                throw new InvalidDataException("RIFF/WAVE 가 아니다");
            int format = 0, rate = 0, channels = 0, bits = 0, dataAt = -1, dataLen = 0;
            for (var at = 12; at + 8 <= bytes.Length;)
            {
                var id = Encoding.ASCII.GetString(bytes, at, 4);
                var len = BitConverter.ToInt32(bytes, at + 4);
                if (len < 0 || at + 8 + len > bytes.Length) len = bytes.Length - at - 8;
                if (id == "fmt ")
                {
                    format = BitConverter.ToInt16(bytes, at + 8);
                    channels = BitConverter.ToInt16(bytes, at + 10);
                    rate = BitConverter.ToInt32(bytes, at + 12);
                    bits = BitConverter.ToInt16(bytes, at + 22);
                    if (format == unchecked((short)0xFFFE) && len >= 26) format = BitConverter.ToInt16(bytes, at + 32);   // WAVE_FORMAT_EXTENSIBLE → 하위 형식
                }
                else if (id == "data")
                {
                    dataAt = at + 8;
                    dataLen = len;
                }
                at += 8 + len + (len & 1);
            }
            if (dataAt < 0 || rate <= 0 || channels is < 1 or > 2) throw new InvalidDataException("data·fmt 가 없다");
            var size = bits / 8;
            if (!(format == 1 && size is 1 or 2 or 3 || format == 3 && size == 4)) throw new InvalidDataException($"못 읽는 형식 format={format} bits={bits}");
            var count = dataLen / size;
            count -= count % channels;
            if (format == 1 && bits == 16 && tone != RoomTone.Dry)
            {
                int skip = Math.Min(count / channels, (int)(start * rate)) * channels;
                RoomAcoustics.AddReflections(MemoryMarshal.Cast<byte, short>(bytes.AsSpan(dataAt + 2 * skip, 2 * (count - skip))), rate, channels, tone);
            }
            var data = new float[count];
            for (var i = 0; i < count; i++)
            {
                var p = dataAt + i * size;
                data[i] = (format, size) switch
                {
                    (3, _) => BitConverter.ToSingle(bytes, p),
                    (_, 1) => (bytes[p] - 128) / 128f,
                    (_, 2) => BitConverter.ToInt16(bytes, p) / 32768f,
                    _ => ((bytes[p] | bytes[p + 1] << 8 | (sbyte)bytes[p + 2] << 16)) / 8388608f,
                };
            }
            return new Pcm { Rate = rate, Channels = channels, Data = data };
        }
    }
}
