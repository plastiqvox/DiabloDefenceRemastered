using DiabloDefenceRemastered.Core.Audio;
using System.Text;

namespace DiabloDefenceRemastered.Audio;

/// <summary>
/// <c>--record</c> 소리(2026-12-04 사용자 "소리가 안 나는데"): 녹화는 실시간보다 느리게 돌아 장치 출력을 그대로 녹음하면 화면과 어긋난다.
/// 그래서 <see cref="SoundBank"/>·<see cref="MusicPlayer"/> 가 인스턴스를 틀고·음량과 자리를 바꾸고·멈춘 앱 틱을 적어 두고(<see cref="Start"/>·<see cref="Volume"/>·<see cref="Pan"/>·<see cref="Send"/>·<see cref="Stop"/>),
/// 녹화가 끝나면 같은 WAV 를 그 틱에 맞춰 다시 섞는다(<see cref="Render"/>) — 화면과 틱 단위(1/60초)로 맞는다.
/// <list type="bullet">
/// <item>음량은 인스턴스 Volume 그대로(설정·분류·거리 배율이 이미 곱해짐), 높낮이는 옥타브 → 재생 배율 2^p.</item>
/// <item>좌우는 장치 출력을 재어 맞춘 <see cref="StereoPan"/>, 방 잔향은 <see cref="ReverbTail"/> 로 흉내 낸다.</item>
/// <item>22kHz 원작 효과음은 먼저 두 배로 매끈하게 늘린다. 바로 직선으로 이으면 원본에 없는 고음이 생긴다(실시간은 <see cref="DeviceSource"/>).</item>
/// <item>일시정지(<c>SetPaused</c>)는 적지 않는다 — 녹화 장면은 보통 멈추지 않는다.</item>
/// </list>
/// 녹화 중에만 <see cref="Active"/> 가 있다(DevRunner 가 건다). 장치는 출력 없는 것(<c>ALSOFT_DRIVERS=null</c>)이라 녹화 중 스피커로는 안 난다.
/// </summary>
public sealed class AudioTape(Func<long> clock)
{
    public const int Rate = 48000;
    private const int StopFade = Rate / 200;

    /// <summary>녹화 중인 테이프(없으면 null — 소리 쪽은 null 이면 아무것도 안 한다).</summary>
    public static AudioTape? Active { get; set; }

    private readonly Dictionary<object, Voice> _live = new(ReferenceEqualityComparer.Instance);
    private readonly List<Voice> _all = [];
    private readonly List<(long Tick, float Decay)> _rooms = [];
    private ReverbDef? _reverb;

    public int Voices => _all.Count;

    /// <summary>인스턴스를 틀었다. <paramref name="trimStart"/> = 앞에서 잘라 낸 초(소리 정의 <c>start</c>). <paramref name="shape"/> = 효과음처럼 다듬은 소리(<see cref="SoundShaping"/>), 음악은 파일 그대로.</summary>
    public void Start(object instance, string path, float trimStart, float volume, float pan, float pitchOctaves, bool looped, RoomTone tone = RoomTone.Dry, bool shape = false, bool soften = false, SoundEnvelope envelope = default)
    {
        var v = new Voice(path, trimStart, clock(), MathF.Pow(2f, pitchOctaves), looped, tone, shape, soften) { Envelope = envelope };
        v.Points.Add(new Point(v.StartTick, volume, pan, 0f));
        _live[instance] = v;
        _all.Add(v);
    }

    /// <summary>음량이 바뀌었다(같은 값이면 적지 않음).</summary>
    public void Volume(object instance, float volume)
    {
        if (_live.TryGetValue(instance, out var v)) v.Change(v.Points[^1] with { Tick = clock(), Volume = volume });
    }

    public void Pan(object instance, float pan)
    {
        if (_live.TryGetValue(instance, out var v)) v.Change(v.Points[^1] with { Tick = clock(), Pan = pan });
    }

    /// <summary>방 잔향으로 보내는 양(음량에 곱해진다).</summary>
    public void Send(object instance, float amount)
    {
        if (_live.TryGetValue(instance, out var v)) v.Change(v.Points[^1] with { Tick = clock(), Send = amount });
    }

    /// <summary>지금 방의 울림 길이(초).</summary>
    public void Room(ReverbDef rules, float decay)
    {
        _reverb = rules;
        if (_rooms.Count == 0 || _rooms[^1].Decay != decay) _rooms.Add((clock(), decay));
    }

    public void Stop(object instance)
    {
        if (!_live.Remove(instance, out var v)) return;
        v.StopTick = clock();
    }

    /// <summary>
    /// 앱 틱 <paramref name="fromTick"/> 를 0초로 <paramref name="seconds"/> 초 길이 스테레오 16비트 WAV 를 쓴다(그 전에 시작해 이어지는 소리도 중간부터).
    /// 못 읽는 파일은 건너뛰고 경고 목록에 넣는다. 반환 = 섞은 소리 수와 리미터 전 최대 크기(1 = 출력 한계).
    /// </summary>
    public (int Mixed, float Peak) Render(long fromTick, double seconds, string wavPath, List<string> warnings)
    {
        var total = (int)Math.Ceiling(seconds * Rate);
        var mix = new float[total * 2];
        var send = new float[_reverb is null ? 0 : total];
        var cache = new Dictionary<(string, RoomTone, float, bool, bool, bool, SoundEnvelope), Pcm?>();
        var mixed = 0;
        foreach (var v in _all)
        {
            var key = (v.Path, v.Tone, v.TrimStart, v.Shape, v.Soften, v.Looped, v.Envelope);
            if (!cache.TryGetValue(key, out var pcm))
            {
                try { pcm = Pcm.Load(v); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    warnings.Add($"{v.Path}: {e.Message}");
                    pcm = null;
                }
                cache[key] = pcm;
            }
            if (pcm is null || pcm.Frames == 0) continue;
            if (Mix(v, pcm, fromTick, mix, send)) mixed++;
        }
        if (_reverb is { } reverb) ReverbTail.Add(send, mix, Rate, reverb, n => DecayAt(fromTick + (long)(n * 60.0 / Rate)));
        var peak = PeakLimiter.Apply(mix, Rate);
        WriteWav(wavPath, mix);
        return (mixed, peak);
    }

    private float DecayAt(long tick)
    {
        var i = _rooms.FindLastIndex(r => r.Tick <= tick);
        return _rooms[Math.Max(0, i)].Decay;
    }

    private static bool Mix(Voice v, Pcm pcm, long fromTick, float[] mix, float[] send)
    {
        var total = mix.Length / 2;
        var length = pcm.Frames;
        var step = pcm.Rate * (double)v.Pitch / Rate;           // 출력 한 표본마다 원본에서 나아가는 표본
        var startAt = (v.StartTick - fromTick) / 60.0 * Rate;   // 출력 표본 자리(음수면 녹화 전에 시작)
        var stopAt = v.StopTick == long.MaxValue ? double.MaxValue : (v.StopTick - fromTick) / 60.0 * Rate;
        var first = (int)Math.Max(0, Math.Ceiling(startAt));
        var last = (int)Math.Min(total, Math.Min(stopAt, v.Looped ? double.MaxValue : startAt + length / step));
        if (last <= first) return false;

        var vi = 0;
        float side = float.NaN, gl = 0f, gr = 0f;
        for (var n = first; n < last; n++)
        {
            // 이 표본 시각의 음량(틱마다 계단)
            var tick = fromTick + n * 60.0 / Rate;
            while (vi + 1 < v.Points.Count && v.Points[vi + 1].Tick <= tick) vi++;
            var (_, vol, pan, wet) = v.Points[vi];
            // 장치처럼 음량과 자리를 한 틱에 걸쳐 옮기고, 도중에 끊는 소리는 짧게 줄여 딱 소리를 막는다
            if (vi > 0 && tick - v.Points[vi].Tick is < 1.0 and var part)
            {
                var from = v.Points[vi - 1];
                (vol, pan, wet) = (float.Lerp(from.Volume, vol, (float)part), float.Lerp(from.Pan, pan, (float)part), float.Lerp(from.Send, wet, (float)part));
            }
            if (pan != side)
            {
                side = pan;
                (gl, gr) = pcm.Channels == 1 ? StereoPan.Mono(pan) : StereoPan.Stereo(pan);
            }
            if (stopAt - n < StopFade) vol *= (float)((stopAt - n) / StopFade);
            if (vol <= 0f) continue;
            var pos = (n - startAt) * step;
            if (v.Looped) pos %= length;
            var i0 = (int)pos;
            if (i0 >= length) break;
            var frac = (float)(pos - i0);
            var i1 = i0 + 1 < length ? i0 + 1 : v.Looped ? 0 : i0;
            var a = i0;
            var b = i1;
            if (pcm.Channels == 1)
            {
                var s = pcm.Data[a] + (pcm.Data[b] - pcm.Data[a]) * frac;
                mix[n * 2] += s * vol * gl;
                mix[n * 2 + 1] += s * vol * gr;
                if (wet > 0f) send[n] += s * vol * wet;
            }
            else
            {
                var l = (pcm.Data[a * 2] + (pcm.Data[b * 2] - pcm.Data[a * 2]) * frac) * vol;
                var r = (pcm.Data[a * 2 + 1] + (pcm.Data[b * 2 + 1] - pcm.Data[a * 2 + 1]) * frac) * vol;
                mix[n * 2] += l * gl;
                mix[n * 2 + 1] += r * gr;
                if (wet > 0f) send[n] += (l + r) * .707f * wet;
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
        foreach (var s in mix) w.Write((short)Math.Clamp((int)MathF.Round(s * 32767f), -32768, 32767));
    }

    private readonly record struct Point(long Tick, float Volume, float Pan, float Send);

    private sealed class Voice(string path, float trimStart, long startTick, float pitch, bool looped, RoomTone tone, bool shape, bool soften)
    {
        public bool Shape { get; } = shape;
        public SoundEnvelope Envelope { get; init; }
        public bool Soften { get; } = soften;
        public RoomTone Tone { get; } = tone;
        public string Path { get; } = path;
        public float TrimStart { get; } = trimStart;
        public long StartTick { get; } = startTick;
        public float Pitch { get; } = pitch;
        public bool Looped { get; } = looped;
        public long StopTick { get; set; } = long.MaxValue;
        public List<Point> Points { get; } = [];

        public void Change(Point next)
        {
            var last = Points[^1];
            if (MathF.Abs(last.Volume - next.Volume) < 1e-4f && MathF.Abs(last.Pan - next.Pan) < 1e-3f && MathF.Abs(last.Send - next.Send) < 1e-3f) return;
            if (last.Tick == next.Tick) Points[^1] = next;
            else Points.Add(next);
        }
    }

    /// <summary>섞을 표본(−1..1, 채널 엇갈림). 22kHz 는 두 배로 늘려 둔다.</summary>
    private sealed class Pcm
    {
        public required int Rate { get; init; }
        public required int Channels { get; init; }
        public required float[] Data { get; init; }
        public int Frames => Data.Length / Channels;

        public static Pcm Load(Voice voice)
        {
            var wav = WavFile.Read(File.ReadAllBytes(voice.Path));
            var (rate, channels, data) = (wav.Rate, wav.Channels, wav.Samples);
            if (voice.Shape)
                data = Array.ConvertAll(SoundShaping.Prepare(wav.ToPcm16(), rate, channels, voice.TrimStart, voice.Tone, voice.Soften, voice.Looped, voice.Envelope), v => v / 32768f);
            return rate < 32000
                ? new Pcm { Rate = rate * 2, Channels = channels, Data = Double(data, channels) }
                : new Pcm { Rate = rate, Channels = channels, Data = data };
        }

        // 표본 사이에 창을 씌운 Sinc 로 구한 값을 끼워 넣는다
        private static float[] Double(float[] data, int channels)
        {
            const int Half = 16;
            Span<float> taps = stackalloc float[Half];
            for (var k = 0; k < Half; k++)
            {
                var x = (k + .5f) * MathF.PI;
                taps[k] = MathF.Sin(x) / x * (.5f + .5f * MathF.Cos(x / Half));
            }
            var result = new float[data.Length * 2];
            var frames = data.Length / channels;
            for (var i = 0; i < frames; i++)
                for (var c = 0; c < channels; c++)
                {
                    result[2 * i * channels + c] = data[i * channels + c];
                    var sum = 0f;
                    for (var k = 0; k < Half; k++)
                        sum += taps[k] * ((i - k >= 0 ? data[(i - k) * channels + c] : 0f) + (i + 1 + k < frames ? data[(i + 1 + k) * channels + c] : 0f));
                    result[(2 * i + 1) * channels + c] = sum;
                }
            return result;
        }
    }
}
