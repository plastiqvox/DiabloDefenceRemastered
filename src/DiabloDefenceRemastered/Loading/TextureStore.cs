using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Assets;
using Microsoft.Xna.Framework.Graphics;

namespace DiabloDefenceRemastered.Loading;

/// <summary>
/// 텍스처 읽기·내리기 (설계서 7.5, 소유 WP5). 자원 뿌리 기준 상대 경로(<c>d1/monsters/zombie@bluered.png</c>)로 찾는다.
/// <list type="bullet">
/// <item>읽기 = StbImageSharp 로 풀기 + 색 처리(색 키(grid)를 (0,0,0,0) 으로, 그다음 premultiplied(rgb × a)) → <c>Texture2D.SetData</c>.
/// 풀기는 <see cref="Prefetch"/> 로 작업 스레드에서 미리 할 수 있고(2026-11-23 로딩), GPU 올리기는 <b>주 스레드에서 차례로</b>(DesktopGL 교착 방지 — 7.5).</item>
/// <item>액트가 바뀌면 <see cref="Retain"/>으로 정리하고, 층이 바뀌면 이전 층 전용 파일만 <see cref="Release"/>한다.</item>
/// <item>메모리 어림 <see cref="VramBytes"/> = 폭 × 높이 × 4 의 합(밉맵 없음, <see cref="BlockImage"/> 는 × 1) — 로그 <c>vram_mb</c>(R7).</item>
/// </list>
/// 에셋 최대 배율 s(7.1) = manifest <c>upscale</c> 가 <c>done</c> 이면 <c>output_scale</c>, 아니면 1. 실제 렌더 배율은 창 크기에 맞춰 정한다.
/// 리마스터 덮어 읽기(2026-11-23): <paramref name="remaster"/> 가 참이고 <c>remaster/overlay.json</c> 이 있으면, 그 목록의 파일(같은 상대 경로)은 <c>remaster/</c> 에서 읽고
/// 배율은 목록 값(4배 마스터 — <c>tools/RemasterSprites</c> 의 팩)을 쓴다. 원작 1배 파일·manifest 는 그대로 둔다(끄면 예전 그림). 에셋 최대 배율은 둘 중 큰 값.
/// </summary>
public sealed class TextureStore(GraphicsDevice device, string assetRoot, bool remaster = false) : IDisposable
{
    /// <summary>덮어 읽기 폴더(자원 뿌리 기준).</summary>
    public const string RemasterDir = "remaster";
    private Dictionary<string, int>? _overlay;
    private bool _overlayRead;

    /// <summary>리마스터 목록(경로 → 배율). 꺼졌거나 없으면 null.</summary>
    public IReadOnlyDictionary<string, int>? Overlay
    {
        get
        {
            if (_overlayRead) return _overlay;
            _overlayRead = true;
            if (!remaster) return null;
            var map = new Dictionary<string, int>(StringComparer.Ordinal);
            // 직접 만든 그림은 가져온 팩의 목록을 덮어쓰지 않고 따로 보관한다.
            foreach (var name in new[] { "overlay.json", "overlay-own.json" })
            {
                var path = Path.Combine(AssetRoot, RemasterDir, name);
                if (!File.Exists(path)) continue;
                try
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(path));
                    foreach (var f in doc.RootElement.GetProperty("files").EnumerateArray())
                    {
                        var rel = f.GetProperty("path").GetString();
                        var scale = f.TryGetProperty("scale", out var sc) ? sc.GetInt32() : 1;
                        if (rel is not null && AssetScale.IsSupported(scale) && File.Exists(Path.Combine(AssetRoot, RemasterDir, rel.Replace('/', Path.DirectorySeparatorChar)))) map[rel] = scale;
                    }
                }
                catch (Exception e) when (e is IOException or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException) { }
            }
            _overlay = map.Count > 0 ? map : null;
            return _overlay;
        }
    }

    /// <summary>리마스터 파일 수(로그용 — 꺼졌거나 없으면 0).</summary>
    public int RemasterFiles => Overlay?.Count ?? 0;

    private readonly Dictionary<string, Texture2D> _textures = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SpriteMeta> _metas = new(StringComparer.Ordinal);
    private readonly HashSet<string> _missing = new(StringComparer.Ordinal);
    private AssetManifest? _manifest;
    private bool _manifestRead;

    public string AssetRoot { get; } = assetRoot;
    public GraphicsDevice Device { get; } = device;

    /// <summary>manifest(없으면 null).</summary>
    public AssetManifest? Manifest
    {
        get
        {
            if (_manifestRead) return _manifest;
            _manifestRead = true;
            var path = Path.Combine(AssetRoot, AssetFormat.ManifestPath);
            try { _manifest = File.Exists(path) ? AssetManifest.Read(path) : null; }
            catch (Exception e) when (e is IOException or System.Text.Json.JsonException) { _manifest = null; }
            return _manifest;
        }
    }

    /// <summary>그림 배율 s(7.1).</summary>
    public int ArtScale => Math.Max(Manifest?.Upscale.ArtScale ?? 1, Overlay is { } o ? o.Values.Max() : 1);

    /// <summary>파일 하나의 그림 픽셀 배율 — 읽을 배율(<see cref="LoadScale"/>)로 줄였으면 줄인 값. grid·exe 그림.</summary>
    public int FileScale(string rel) => Math.Min(RawFileScale(rel), LoadScale);

    /// <summary>디스크 파일의 배율(리마스터 목록 → manifest 파일 줄 <c>scale</c>, 없으면 1).</summary>
    private int RawFileScale(string rel) => Overlay is { } o && o.TryGetValue(rel, out var os) ? os : Manifest is { } m && m.TryGetFile(rel, out var f) ? f.Scale : 1;

    /// <summary>
    /// 읽을 때의 최대 그림 배율(2026-11-23): 이보다 큰 파일은 읽으면서 줄인다(상자 평균 — 메타도 <see cref="SpriteMeta.Downscale"/>).
    /// 렌더 배율보다 큰 그림은 어차피 줄여 그리므로, FHD(렌더 배율 2)에서 4배 그림을 2배로 읽으면 그래픽 메모리가 1/4 로 준다. 기본 = 줄이지 않음.
    /// </summary>
    public int LoadScale { get; private set; } = int.MaxValue;

    /// <summary>읽을 배율 바꾸기. 바뀌면 읽어 둔 것을 모두 내린다(다음 미리 읽기가 새 배율로 다시 읽음).</summary>
    public void SetLoadScale(int scale)
    {
        if (scale == LoadScale) return;
        LoadScale = scale;
        foreach (var t in _textures.Values) t.Dispose();
        _textures.Clear();
        _opaque.Clear();
        _metas.Clear();
        _pending.Clear();
    }

    /// <summary>그 파일을 읽을 때 줄이는 배(1 = 그대로).</summary>
    private int Shrink(string rel) => Math.Max(1, RawFileScale(rel) / FileScale(rel));

    public int Count => _textures.Count;
    private (TimeSpan Total, TimeSpan Longest, string? File) _loads;

    /// <summary>지난 프레임부터 캐시에 없는 질감을 기다려 올린 시간과 가장 오래 걸린 파일.</summary>
    internal (TimeSpan Total, TimeSpan Longest, string? File) TakeLoads()
    {
        var loads = _loads;
        _loads = default;
        return loads;
    }

    public long VramBytes
    {
        get
        {
            long sum = 0;
            foreach (var t in _textures.Values) sum += (long)t.Width * t.Height * (t.Format == SurfaceFormat.Dxt5 ? 1 : 4);
            return sum;
        }
    }

    public bool Exists(string rel) => File.Exists(Full(rel));

    /// <summary>읽은 것(없으면 null). 읽지 않는다.</summary>
    public Texture2D? Peek(string rel) => _textures.GetValueOrDefault(rel);

    /// <summary>
    /// 읽기(이미 있으면 그것). 파일이 없으면 null(한 번만 확인 — 같은 빈자리를 프레임마다 디스크에서 찾지 않게).
    /// <see cref="Prefetch"/> 로 미리 풀어 둔 것이면 그 결과를 기다려 GPU 에만 올린다.
    /// </summary>
    public Texture2D? Load(string rel, Rgb? colorKey = null)
    {
        if (_textures.TryGetValue(rel, out var t)) return t;
        if (_missing.Contains(rel)) return null;
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        var decoded = _pending.Remove(rel, out var task) ? task.GetAwaiter().GetResult() : Decode(Full(rel), colorKey, Shrink(rel));
        if (decoded is null) { _missing.Add(rel); return null; }
        // 일반·리마스터 모두 GPU에 올리기 전에 한 번만 변환한다.
        if (rel is "d1/items/fbttleor.png" or "d1/inv/potion_rejuv.png")
            PickupArt.RecolorRejuv(decoded.Data);
        t = new Texture2D(Device, decoded.Width, decoded.Height, false, decoded.Format);
        t.SetData(decoded.Data);
        t.Name = rel;
        _textures[rel] = t;
        if (decoded.Opaque is { } map) _opaque[rel] = map;
        var elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(start);
        _loads.Total += elapsed;
        if (elapsed > _loads.Longest) (_loads.Longest, _loads.File) = (elapsed, rel);
        return t;
    }

    private readonly Dictionary<string, OpaqueMap> _opaque = new(StringComparer.Ordinal);

    /// <summary>읽어 둔 그림의 불투명한 자리 표. 압축 그림과 다른 곳에서 만든 그림은 null.</summary>
    public OpaqueMap? Opaque(Texture2D texture) => texture.Name is { } rel && _textures.GetValueOrDefault(rel) == texture ? _opaque.GetValueOrDefault(rel) : null;

    private sealed record Decoded(byte[] Data, int Width, int Height, SurfaceFormat Format = SurfaceFormat.Color, OpaqueMap? Opaque = null);
    private readonly Dictionary<string, Task<Decoded?>> _pending = new(StringComparer.Ordinal);

    /// <summary>풀고 있는(아직 <see cref="Load"/> 하지 않은) 파일 수 — 로딩이 앞서 푸는 양을 이것으로 묶는다(메모리).</summary>
    public int PendingCount => _pending.Count;

    /// <summary>
    /// 미리 풀기(2026-11-23 로딩): 파일 읽기·PNG 풀기·색 처리를 작업 스레드에서 한다. GPU 올리기는 <see cref="Load"/>(주 스레드 — 7.5).
    /// 4배 그림은 풀기가 대부분이라 여러 코어로 나누면 로딩이 그만큼 준다.
    /// </summary>
    public void Prefetch(string rel, Rgb? colorKey = null)
    {
        if (_textures.ContainsKey(rel) || _missing.Contains(rel) || _pending.ContainsKey(rel)) return;
        var full = Full(rel);
        var shrink = Shrink(rel);
        _pending[rel] = Task.Run(() => Decode(full, colorKey, shrink));
    }

    /// <summary>뒤에서 푸는 일이 끝나 <see cref="Load"/> 가 기다리지 않아도 되는가. 아직 시작하지 않았으면 시작한다.</summary>
    internal bool IsDecoded(string rel)
    {
        Prefetch(rel);
        return !_pending.TryGetValue(rel, out var task) || task.IsCompleted;
    }

    /// <summary>PNG → RGBA(<c>Texture2D.FromStream</c> 과 같은 StbImageSharp) → <see cref="Premultiply"/> → <paramref name="shrink"/> 배 줄이기. 파일이 없으면 null.</summary>
    private static Decoded? Decode(string full, Rgb? colorKey, int shrink)
    {
        if (!File.Exists(full)) return null;
        // 압축 그림은 색 처리까지 끝나 있어 그대로 올린다(줄이지 않는다).
        if (BlockImage.Matches(full))
        {
            var (blocks, w, h) = BlockImage.Unpack(File.ReadAllBytes(full));
            return new Decoded(blocks, w, h, SurfaceFormat.Dxt5);
        }
        var image = StbImageSharp.ImageResult.FromMemory(File.ReadAllBytes(full), StbImageSharp.ColorComponents.RedGreenBlueAlpha);
        Premultiply(image.Data, colorKey);
        var (data, width, height) = shrink > 1 && image.Width % shrink == 0 && image.Height % shrink == 0
            ? (BoxDown(image.Data, image.Width, image.Height, shrink), image.Width / shrink, image.Height / shrink)
            : (image.Data, image.Width, image.Height);
        return new Decoded(data, width, height, Opaque: new OpaqueMap(data, width, height));
    }

    /// <summary>상자 평균으로 n 배 줄이기(premultiplied 라 그대로 평균해도 테두리가 검게 번지지 않는다).</summary>
    public static byte[] BoxDown(byte[] src, int w, int h, int n)
    {
        int nw = w / n, nh = h / n, area = n * n;
        var dst = new byte[nw * nh * 4];
        for (var y = 0; y < nh; y++)
            for (var x = 0; x < nw; x++)
            {
                int r = 0, g = 0, b = 0, a = 0;
                for (var dy = 0; dy < n; dy++)
                {
                    var i = ((y * n + dy) * w + x * n) * 4;
                    for (var dx = 0; dx < n; dx++, i += 4) { r += src[i]; g += src[i + 1]; b += src[i + 2]; a += src[i + 3]; }
                }
                var o = (y * nw + x) * 4;
                dst[o] = (byte)((r + area / 2) / area);
                dst[o + 1] = (byte)((g + area / 2) / area);
                dst[o + 2] = (byte)((b + area / 2) / area);
                dst[o + 3] = (byte)((a + area / 2) / area);
            }
        return dst;
    }

    /// <summary>아틀라스 메타(그 페이지들이 같이 쓰는 <c>&lt;이름&gt;.json</c>). 없으면 null.</summary>
    public SpriteMeta? Meta(string metaRel)
    {
        if (_metas.TryGetValue(metaRel, out var m)) return m;
        if (_missing.Contains(metaRel)) return null;
        var full = Full(metaRel);
        if (!File.Exists(full)) { _missing.Add(metaRel); return null; }
        m = SpriteMeta.Read(full);
        // 페이지도 같은 배로 줄여 읽는다(Shrink — 페이지 파일 배율 = 메타 배율). 압축 그림은 줄이지 못하므로 그대로 둔다.
        if (m.Scale > LoadScale && m.Scale != AssetScale.Block) m = m.Downscale(m.Scale / Math.Max(1, LoadScale));
        _metas[metaRel] = m;
        return m;
    }

    /// <summary>이 목록에 없는 텍스처를 내린다(액트가 바뀔 때 — 7.5). 메타는 작아서 둔다.</summary>
    public void Retain(IReadOnlySet<string> keep)
    {
        foreach (var key in _pending.Keys.Where(k => !keep.Contains(k)).ToList()) _pending.Remove(key);   // 풀어 놓고 쓰지 않은 것(작업은 끝나면 버려짐)
        List<string>? drop = null;
        foreach (var key in _textures.Keys)
            if (!keep.Contains(key)) (drop ??= []).Add(key);
        if (drop is null) return;
        foreach (var key in drop) Release(key);
    }

    internal void Release(string rel)
    {
        _pending.Remove(rel);
        _opaque.Remove(rel);
        if (_textures.Remove(rel, out var texture)) texture.Dispose();
    }

    /// <summary>
    /// 색 처리(7.5): 색 키와 같은 픽셀 → (0,0,0,0), 그 밖은 rgb × a(premultiplied). 데이터는 RGBA 바이트.
    /// </summary>
    public static void Premultiply(byte[] data, Rgb? colorKey)
    {
        for (var i = 0; i + 3 < data.Length; i += 4)
        {
            if (colorKey is { } k && data[i] == k.R && data[i + 1] == k.G && data[i + 2] == k.B)
            {
                data[i] = data[i + 1] = data[i + 2] = data[i + 3] = 0;
                continue;
            }
            var a = data[i + 3];
            if (a == 255) continue;
            data[i] = (byte)((data[i] * a + 127) / 255);
            data[i + 1] = (byte)((data[i + 1] * a + 127) / 255);
            data[i + 2] = (byte)((data[i + 2] * a + 127) / 255);
        }
    }

    private string Full(string rel) => Overlay is { } o && o.ContainsKey(rel)
        ? Path.Combine(AssetRoot, RemasterDir, rel.Replace('/', Path.DirectorySeparatorChar))
        : Path.Combine(AssetRoot, rel.Replace('/', Path.DirectorySeparatorChar));

    public void Dispose()
    {
        foreach (var t in _textures.Values) t.Dispose();
        _textures.Clear();
        _pending.Clear();
    }
}
