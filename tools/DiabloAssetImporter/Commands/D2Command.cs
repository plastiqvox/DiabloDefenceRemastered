using System.Text.Json;
using System.Text.Json.Nodes;
using DiabloAssetImporter.Bake;
using DiabloAssetImporter.Cli;
using DiabloAssetImporter.Formats;
using DiabloAssetImporter.Imaging;
using DiabloAssetImporter.Mpq;
using DiabloAssetImporter.Pipeline;

namespace DiabloAssetImporter.Commands;

/// <summary>
/// <c>d2 --d2data &lt;d2data.mpq&gt; [--d2exp &lt;d2exp.mpq&gt;] [--d2sfx &lt;d2sfx.mpq&gt;] [--sounds-only]</c> (2026-11-17 사용자 요청 "디아2 주문도 가져오기"): 표 <c>D2Table/missiles.json</c> 의 DCC 를 풀어
/// <c>Assets/&lt;out&gt;.png</c>·<c>.json</c>(d1 과 같은 그림판 형식)으로 쓴다. 원본은 읽기만.
/// <list type="bullet">
/// <item><c>d2/</c> 는 <c>d1/</c> 밖이라 가져오기 manifest·표 해시와 무관 — 게임 시작 검사는 파일이 있는지만 본다(원작 exe PNG 와 같은 취급).</item>
/// <item>방향 순서: 디아2 파일 순서(남서·북서·북동·남동·남·서·북·동, 16방향이면 사이 방향 여덟)를 게임 열 순서(남에서 시계 방향 — <c>FacingMath</c>)로 바꾼다.</item>
/// <item>방향마다 상자가 달라 모든 방향을 한 칸(합친 상자)에 놓는다. 원점 = 디아2 땅 자리(0, 0) — 출력 줄의 <c>origin</c> 을 그림 정의에 적는다.</item>
/// <item>팔레트 = 표의 <c>palette</c>(디아2 <c>pal.dat</c>, B·G·R).</item>
/// </list>
/// </summary>
internal static class D2Command
{
    /// <summary>게임 열 → 디아2 방향 번호(16방향).</summary>
    private static readonly int[] Map16 = [4, 8, 0, 9, 5, 10, 1, 11, 6, 12, 2, 13, 7, 14, 3, 15];
    /// <summary>게임 열 → 디아2 방향 번호(8방향).</summary>
    private static readonly int[] Map8 = [4, 0, 5, 1, 6, 2, 7, 3];
    /// <summary>게임 열 → 디아2 방향 번호(32방향): 짝수 열 = 16방향 표, 홀수 열 = 그 사이(디아2 16..31 — 남 다음부터 시계 방향).</summary>
    private static readonly int[] Map32 = [.. Enumerable.Range(0, 32).Select(c => c % 2 == 0 ? Map16[c / 2] : 16 + c / 2)];

    public static int Run(Options o, string cwd, TextWriter output)
    {
        o.Allow("--d2data", "--d2exp", "--d2sfx", "--sounds-only");
        // --sounds-only(2026-12-06 — 드루이드 바람 소리 더할 때): 그림은 다시 풀지 않고 소리·소리 색인만 쓴다(이미 풀어 둔 그림을 d2exp 우선 읽기로 바꾸지 않게)
        var soundsOnly = o.Has("--sounds-only");
        var root = ImportCommand.FindRoot(cwd) ?? throw new UsageException("저장소 뿌리를 찾을 수 없다");
        var dataPath = o.Get("--d2data") ?? throw new UsageException("--d2data <d2data.mpq> 를 준다");
        using var data = MpqSource.Open(dataPath);
        using var exp = o.Get("--d2exp") is { } e ? MpqSource.Open(e) : null;
        using var sfx = o.Get("--d2sfx") is { } s ? MpqSource.Open(s) : null;
        byte[] Read(string p) => exp?.Read(p) ?? data.Read(p) ?? sfx?.Read(p) ?? throw new UsageException($"{p} 가 디아2 MPQ 에 없다");

        var tablePath = Path.Combine(root, "tools", "DiabloAssetImporter", "D2Table", "missiles.json");
        var table = JsonNode.Parse(File.ReadAllText(tablePath), null,
            new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true })!;
        var pal = ProbeCommand.D2Palette(Read((string)table["palette"]!));
        var assets = RepoPaths.AssetsDir(root);
        foreach (var entry in soundsOnly ? [] : (JsonArray)table["missiles"]!)
        {
            var outName = (string)entry!["out"]!;
            var dirs = Dcc.Decode(Read((string)entry["dcc"]!));
            var gx = dirs.Min(d => d.BoxX);
            var gy = dirs.Min(d => d.BoxY);
            var right = dirs.Max(d => d.BoxX + d.Width);
            var bottom = dirs.Max(d => d.BoxY + d.Height);
            // pad_to_origin(2026-11-18 — 저주 그림처럼 발에서 멀리 떠 있는 그림): 칸을 디아2 땅 자리(0, 0)까지 늘려 원점이 칸 안에 들게(그림 정의 검사)
            if (entry["pad_to_origin"] is not null && (bool)entry["pad_to_origin"]!)
            {
                gx = Math.Min(gx, 0);
                gy = Math.Min(gy, 0);
                right = Math.Max(right, 1);
                bottom = Math.Max(bottom, 1);
            }
            var gw = right - gx;
            var gh = bottom - gy;
            var map = dirs.Count switch { 32 => Map32, 16 => Map16, 8 => Map8, _ => [.. Enumerable.Range(0, dirs.Count)] };
            var frames = dirs[0].Frames.Count;
            var images = new List<IndexedImage>(dirs.Count * frames);
            foreach (var col in map)
            {
                var d = dirs[col];
                foreach (var f in d.Frames)
                {
                    var img = new IndexedImage(gw, gh);
                    var ox = d.BoxX - gx;
                    var oy = d.BoxY - gy;
                    for (var y = 0; y < d.Height; y++)
                    {
                        Array.Copy(f.Index, y * d.Width, img.Index, (y + oy) * gw + ox, d.Width);
                        Array.Copy(f.Opaque, y * d.Width, img.Opaque, (y + oy) * gw + ox, d.Width);
                    }
                    images.Add(img);
                }
            }
            var action = new UnitBaker.DecodedAction("default", new Int2(gw, gh), dirs.Count, frames, images, null);
            var sheet = UnitBaker.Bake([action], pal, [null], null, outName);
            var page0 = outName + ".png";
            for (var p = 0; p < sheet.VariantPages[0].Count; p++)
                Write(assets, SpriteMeta.PageFile(page0, p), Png.Encode(sheet.VariantPages[0][p]));
            Write(assets, SpriteMeta.MetaFile(page0), AssetJson.Serialize(sheet.Meta));
            output.WriteLine($"{outName}: 방향 {dirs.Count} 프레임 {frames} 칸 [{gw}, {gh}] origin [{-gx}, {-gy}]");
        }
        // 아이콘(2026-11-18): DC6 의 한 프레임(원본 skills.txt 의 IconCel — 주문마다 보통·눌림 두 칸, 앞 칸)을 그 크기 그대로 PNG 한 장
        foreach (var entry in soundsOnly ? [] : table["icons"] as JsonArray ?? [])
        {
            var outName = (string)entry!["out"]!;
            var frames = Dc6.Decode(Read((string)entry["dc6"]!));
            var img = frames[(int)entry["frame"]!];
            var rgba = RgbaImage.FromIndexed(img, pal, null, null);
            Write(assets, outName + ".png", Png.Encode(rgba));
            output.WriteLine($"{outName}: {img.Width}×{img.Height}");
        }
        // 소리(2026-11-18 사용자 "소리도 디아2 꺼 써도 돼"): 원본 WAV → 16비트 PCM(d1 과 같은 변환). d2sfx.mpq 가 있어야 한다
        var sounds = new List<SoundInfo>();
        foreach (var entry in table["sounds"] as JsonArray ?? [])
        {
            var outName = (string)entry!["out"]!;
            var c = Wav.ToPcm16(Read((string)entry["path"]!));
            if ((double?)entry["length"] is { } length) c = Cut(c, length);
            if (entry["fade_in"] is not null || entry["fade_out"] is not null || entry["gain"] is not null)
                Fade(c.Bytes, c.Rate, c.Channels, (double?)entry["fade_in"] ?? 0, (double?)entry["fade_out"] ?? 0, (double?)entry["gain"] ?? 1);
            Write(assets, outName, c.Bytes);
            sounds.Add(new SoundInfo { Path = outName, Samples = c.Samples, Rate = c.Rate, Channels = c.Channels });
            output.WriteLine($"{outName}: {c.Rate}Hz {c.Channels}ch {c.Samples} 표본");
        }
        // 길이 색인(2026-11-18): d1 색인과 같은 형식으로 d2/sound/index.json — 게임이 두 색인을 합쳐 같은 소리 겹침 자리를 센다
        if (sounds.Count > 0)
        {
            var index = new SoundIndex { Format = SoundIndex.CurrentFormat, Files = [.. sounds.DistinctBy(s => s.Path).OrderBy(s => s.Path, StringComparer.Ordinal)] };
            Write(assets, AssetFormat.D2SoundIndexPath, AssetJson.Serialize(index));
            output.WriteLine($"{AssetFormat.D2SoundIndexPath}: {index.Files.Count} 개");
        }
        return 0;
    }


    /// <summary>표 줄의 <c>length</c>(초) 뒤를 버린다. 여러 번 겹쳐 나는 소리에 긴 원본의 앞부분만 쓸 때 — 끝은 <c>fade_out</c> 으로 줄인다.</summary>
    internal static Wav.Converted Cut(Wav.Converted c, double seconds)
    {
        var frames = Math.Min(c.Samples, (long)Math.Round(seconds * c.Rate));
        var data = (int)(frames * c.Channels * 2);
        var bytes = c.Bytes.AsSpan(0, 44 + data).ToArray();
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), 36 + data);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(40), data);
        return c with { Bytes = bytes, Samples = frames };
    }

    /// <summary>
    /// 반복용 원본을 한 번 트는 소리로 쓸 때 앞·뒤를 서서히(2026-12-06 사용자 "바람 소리가 다 끝나면 툭 하고 끊기는데" — 디아2 토네이도·허리케인·안개 반복음은
    /// 이어 붙여 돌게 만들어져 끝이 잘려 있다). 표 줄의 <c>fade_in</c>·<c>fade_out</c>(초)만큼 부드러운 곡선(smoothstep)으로 0 에서 오르고 0 으로 내린다. 16비트 PCM, 44바이트 머리.
    /// </summary>
    private static void Fade(byte[] wav, int rate, int channels, double inSec, double outSec, double gain)
    {
        var frames = (wav.Length - 44) / 2 / channels;
        var fin = (int)(inSec * rate);
        var fout = (int)(outSec * rate);
        for (var f = 0; f < frames; f++)
        {
            var g = 1.0;
            if (f < fin) g = (double)f / fin;
            if (f >= frames - fout) g = Math.Min(g, (double)(frames - 1 - f) / fout);
            if (g >= 1.0 && gain == 1.0) continue;
            g = g * g * (3.0 - 2.0 * g) * gain;
            for (var ch = 0; ch < channels; ch++)
            {
                var at = 44 + (f * channels + ch) * 2;
                var s = System.Buffers.Binary.BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(at));
                var sample = Math.Clamp(Math.Round(s * g), short.MinValue, short.MaxValue);
                System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(at), (short)sample);
            }
        }
    }
    private static void Write(string assets, string rel, byte[] bytes)
    {
        var full = Path.Combine(assets, rel.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, bytes);
    }
}
