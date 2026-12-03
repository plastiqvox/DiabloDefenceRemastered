using System.Globalization;
using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Assets;
using FontStashSharp;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Color = Microsoft.Xna.Framework.Color;
using Rectangle = Microsoft.Xna.Framework.Rectangle;

namespace DiabloDefenceRemastered.Loading;

/// <summary>
/// 그림 서비스 (설계서 6.3·7.5·7.8, 계약 <see cref="IArtServices"/>, 소유 WP5). <c>RenderServices.CreateArt</c> 가 만든다.
/// <list type="bullet">
/// <item><see cref="PreloadStage"/>: 액트 시작 때(판 시작·계단) 그 액트에서 나올 수 있는 그림·맵 그림을 읽고 나머지를 내린다(<see cref="ActPreload"/>). 방 이동 때는 읽지 않는다.
/// 같은 액트면 아무것도 하지 않는다 — <c>WorldRenderer.Attach</c> 가 방마다 불러도 된다. 로그 <c>ASSETS stage=… textures=… vram_mb=… art_scale=…</c>(R7).</item>
/// <item><see cref="Sprite"/>: 미리 읽은 것만(없으면 예외 — 미리 읽기 계산이 빠진 버그). 자원 파일이 없어 못 읽은 것은 <see cref="TryGetSprite"/> 가 거짓(그리는 쪽이 자리 표시를 그림).</item>
/// </list>
/// </summary>
public sealed class ArtServices : IArtServices, IDisposable
{
    private readonly AppServices _app;
    private readonly Dictionary<(string Sprite, string Variant), SpriteHandle?> _handles = [];
    private readonly HashSet<string> _keep = new(StringComparer.Ordinal);
    private StageDef? _stage;

    public ArtServices(GraphicsDevice device, AppServices app, string? assetRoot = null)
    {
        _app = app;
        Store = new TextureStore(device, assetRoot ?? ArtModule.DefaultAssetRoot, app.Save.Settings.RemasterSprites);   // 리마스터 덮어 읽기(2026-11-23 — 설정, 다시 시작하면 적용)
        Fonts = FontLoader.Create(Store.AssetRoot, app.Log, out var hasFont, out var fontScale);
        HasFont = hasFont;
        FontScale = fontScale;
        Cursor = CursorLoader.Load(device, Path.Combine(Store.AssetRoot, CursorLoader.FileName), app.Log);
    }

    public TextureStore Store { get; }
    public FontSystem Fonts { get; }
    public bool HasFont { get; }
    /// <summary><see cref="Fonts"/> 요청 크기 배율(<c>FontLoader.GameFontScale</c>).</summary>
    public float FontScale { get; }

    private FontSystem? _systemFonts;
    /// <summary>시스템 글꼴(맑은 고딕 — 2026-11-28 게임 글꼴을 함렛으로 바꾸며 타이틀 화면은 그대로 두려고). 처음 쓸 때 읽는다.</summary>
    public FontSystem SystemFonts => _systemFonts ??= FontLoader.CreateSystem(null, out _);
    public MouseCursor? Cursor { get; }

    /// <summary>그림 배율 s(7.1).</summary>
    public int ArtScale => Store.ArtScale;

    /// <summary>지금 읽어 둔 액트(<see cref="PreloadAll"/> 이면 null).</summary>
    public StageDef? Stage => _stage;

    /// <summary>
    /// 액트 단위 미리 읽기(7.5). 같은 액트를 다시 부르면 아무것도 하지 않는다. <paramref name="stage"/> 가 null 이면 <see cref="PreloadAll"/>.
    /// 한 번에 끝까지 — 로딩 화면은 <see cref="BeginPreload"/> 로 나눠 읽는다.
    /// </summary>
    public void PreloadStage(StageDef? stage, HeroClassDef? hero, string? lookKey = null) => BeginPreload(stage, hero, lookKey)?.RunToEnd();

    /// <summary>모든 그림(미리보기·방 없는 월드). 맵 그림은 그리는 맵을 열 때(<see cref="LoadMapArt"/>).</summary>
    public void PreloadAll() => BeginPreload(null, null)?.RunToEnd();

    /// <summary>판 밖 화면 그림만(<see cref="ActPreload.MenuSprites"/> — 시작 로딩). 목록에 없는 그림을 찾으면 그 자리에서 읽는다(<see cref="TryGetSprite"/>).</summary>
    public PreloadJob? BeginMenuPreload() => Begin(Mode.Menu, null, ActPreload.MenuSprites(_app.Defs), [], "menu");

    /// <summary>
    /// 나눠 읽는 미리 읽기(2026-11-23 로딩 화면): 이미 그 목록이면 null(읽는 중이면 그 작업). 작업이 끝날 때 남길 목록 밖을 내리고 <c>ASSETS</c> 줄을 쓴다.
    /// </summary>
    /// <param name="lookKey">지금 장비의 겉모습 키 — 주면 그 벌과 대신 쓸 벌만 읽고 나머지는 장비가 바뀔 때(<see cref="EnsureSet"/>). null 이면 아홉 벌 모두.</param>
    /// <param name="room">
    /// 붙일 방의 맵 — 3D 방 메시가 있으면 마지막 단계에서 같이 읽는다(2026-11-24: 첫 방 메시·질감 0.6초 안팎이 첫 그리기에서 멈칫하던 것을 로딩 화면으로).
    /// 같은 액트라 작업이 없으면(방 이동) 읽지 않는다 — 그때는 어두워짐 한가운데 첫 그리기가 읽는다(<see cref="RoomFor"/>).
    /// </param>
    public PreloadJob? BeginPreload(StageDef? stage, HeroClassDef? hero, string? lookKey = null, MapDef? room = null) => stage is null
        ? Begin(Mode.All, null, ActPreload.Sprites(_app.Defs, null, null), [], "all")
        : Begin(Mode.Stage, stage, ActPreload.Sprites(_app.Defs, stage, hero, lookKey), ActPreload.Maps(stage), stage.Id, room);

    /// <summary>
    /// 묶음 하나를 지금 읽는다(없는 것만 — 2026-11-23 주인공 겉모습: 상인에게 산 장비로 바뀔 때. 상점은 시간이 멈춰 있어 짧은 멈칫이 판에 영향 없음).
    /// 이번 액트에 남길 목록에 넣으므로 다음 미리 읽기까지 남는다.
    /// </summary>
    public void EnsureSet(SpriteSetDef set)
    {
        if (!_ensured.Add(set.Id)) return;   // 프레임마다 불림 — 이번 미리 읽기에서 한 번만 훑는다
        foreach (var clip in ActPreload.SetSprites(set))
        {
            if (_handles.ContainsKey((clip.Id, ""))) continue;
            _handles[(clip.Id, "")] = LoadUse(new SpriteUse(clip, ""));
        }
    }

    /// <summary>
    /// 읽을 배율(2026-11-23): 지금 창의 렌더 배율(<see cref="Core.Art.ArtScale.ForDisplay"/>) — FHD 면 2 라 4배 리마스터 그림을 2배로 줄여 읽는다(그래픽 메모리 1/4).
    /// 판 도중 해상도를 바꾸면 다음 방 이동 때 로딩 화면과 함께 다시 읽는다(그때까지는 읽은 배율 그대로 늘리거나 줄여 그림).
    /// </summary>
    private int WantedLoadScale()
    {
        var pp = Store.Device.PresentationParameters;
        var present = _app.Options.Window is { } w ? new Int2(w.X, w.Y) : new Int2(pp.BackBufferWidth, pp.BackBufferHeight);
        return present.X > 0 && present.Y > 0 ? Core.Art.ArtScale.ForDisplay(present, Store.ArtScale) : Store.ArtScale;
    }

    private readonly HashSet<string> _ensured = new(StringComparer.Ordinal);

    /// <summary>
    /// 스프라이트 정의 밖에서 그리는 쪽이 파일 이름으로 바로 읽는 그림 — 판 미리 읽기에 같이 넣는다(2026-11-30 사용자 "게임이 중간중간 끊김":
    /// 불 주문 재질 9장은 판 첫 프레임에 한꺼번에 읽혀 0.5초, 번개 시전 재질은 첫 번개 때 30ms 멈칫했다).
    /// </summary>
    private static readonly string[] RendererFiles =
    [
        Rendering.FireSpellArt.BoltFile, Rendering.FireCastArt.TextureFile, Rendering.FireWallArt.TextureFile, Rendering.InfernoArt.TextureFile,
        Rendering.FireSpellArt.LoopFile,
        Rendering.PoisonCloudArt.TextureFile,
        Rendering.TeleportFlashArt.TextureFile,
        Rendering.BlizzardArt.ShardFile, Rendering.BlizzardArt.GroundFile, Rendering.FrostNovaArt.TextureFile,
        Rendering.MeteorArt.Folder + "meteor_core.png", Rendering.MeteorArt.Folder + "meteor_tail.png", Rendering.MeteorArt.ImpactFile,
        Rendering.MeteorArt.TailLoopFile, .. Rendering.MeteorArt.ImpactPageFiles,
        Rendering.MeteorArt.GroundBaseFile, Rendering.MeteorArt.GroundFlameFile, Rendering.LightningCastRibbon.MaterialFile, UI.ReliquaryOrbArt.FrameFile,
    ];

    private enum Mode { None, Menu, All, Stage }
    private Mode _mode;
    private PreloadJob? _job;

    private PreloadJob? Begin(Mode mode, StageDef? stage, IReadOnlyList<SpriteUse> uses, IReadOnlyList<MapDef> maps, string logName, MapDef? room = null)
    {
        var loadScale = WantedLoadScale();
        if (_mode == mode && ReferenceEquals(_stage, stage) && loadScale == Store.LoadScale) return _job is { Finished: false } running ? running : null;
        Store.SetLoadScale(loadScale);
        _mode = mode;
        _stage = stage;
        _handles.Clear();
        _keep.Clear();
        _ensured.Clear();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var files = new List<(string Rel, Rgb? Key)>();
        var steps = new List<Action>();
        foreach (var use in uses)
        {
            files.AddRange(FilesOf(use));
            steps.Add(() => _handles[(use.Sprite.Id, use.Variant)] = LoadUse(use));
        }
        if (mode != Mode.Menu)
            foreach (var rel in RendererFiles)
            {
                files.Add((rel, null));
                steps.Add(() => { _keep.Add(rel); Store.Load(rel); });
            }
        foreach (var map in maps) steps.Add(() => LoadMapArt(map, flat: !HasRoom(map)));
        steps.Add(() =>
        {
            Store.Retain(_keep);
            Log(logName, clock.Elapsed.TotalMilliseconds);
        });
        if (room is not null && HasRoom(room)) steps.Add(() => RoomFor(room));   // ASSETS 줄 뒤 — 방 메시는 ROOM3D 줄로 따로 잰다
        return _job = new PreloadJob(Store, files, steps);
    }

    /// <summary>그림 하나가 읽을 파일(작업 스레드에서 미리 풀 것). 아틀라스 메타는 작아서 여기서 읽는다.</summary>
    private IEnumerable<(string, Rgb?)> FilesOf(SpriteUse use)
    {
        var sprite = use.Sprite;
        if (sprite.Source == SpriteSource.Grid) return [(sprite.File, sprite.ColorKey)];
        var meta = Store.Meta(SpriteMeta.MetaFile(sprite.File));
        if (meta is null) return [];
        return Enumerable.Range(0, meta.Pages.Count).Select(p => (SpriteMeta.PageFile(sprite.File, p, use.Variant), (Rgb?)null));
    }

    private SpriteHandle? LoadUse(SpriteUse use)
    {
        var sprite = use.Sprite;
        if (sprite.Source == SpriteSource.Grid)
        {
            _keep.Add(sprite.File);
            var tex = Store.Load(sprite.File, sprite.ColorKey);
            return tex is null ? null : new SpriteHandle([tex], null, null);
        }
        var meta = Store.Meta(SpriteMeta.MetaFile(sprite.File));
        if (meta is null || !meta.TryGetAction(sprite.Action, out var action)) return null;
        var pages = new Texture2D[meta.Pages.Count];
        for (var p = 0; p < pages.Length; p++)
        {
            var rel = SpriteMeta.PageFile(sprite.File, p, use.Variant);
            _keep.Add(rel);
            if (Store.Load(rel) is not { } tex) return null;
            pages[p] = tex;
        }
        return new SpriteHandle(pages, meta, action);
    }

    /// <summary>
    /// 맵 그림 읽기(<c>arena.json</c>·바닥 조각·기둥 아틀라스). 없으면 null(자원 없는 개발 실행 — <c>ArenaRenderer</c> 가 코드 마름모로 그림).
    /// 이번 액트에 남길 목록에 넣으므로 액트 미리 읽기 밖에서 불러도 다음 <see cref="PreloadStage"/> 까지 남는다.
    /// </summary>
    /// <param name="flat">
    /// 2D 그림(바닥 조각·기둥 아틀라스와 그 법선)도 읽나. 3D 방 맵(<see cref="HasRoom"/>)은 바닥·벽·기둥을 메시가 그리므로 거짓 — 2026-11-24 "로딩·비램":
    /// 맵마다 512² 바닥 조각 10장 남짓이라 액트 17맵이면 170MB 안팎. 성당 문은 모두 포탈 문이라 창살·문 그림도 기둥 아틀라스를 빌리지 않는다.
    /// 거짓이면 <c>arena.json</c> 만 — <see cref="MapArt.Floors"/> 는 모두 null, 기둥 페이지는 비고 메타는 null(<c>ArenaRenderer</c> 는 기둥 칸 사각형으로 셈).
    /// </param>
    public MapArt? LoadMapArt(MapDef map, bool flat)
    {
        if (string.IsNullOrEmpty(map.Art)) return null;
        var art = map.Art.TrimEnd('/');
        var arenaRel = $"{art}/{ArenaArt.FileName}";
        if (!Store.Exists(arenaRel)) return null;
        var arena = ArenaArt.Read(Path.Combine(Store.AssetRoot, arenaRel));
        var floorTex = new Texture2D?[arena.Floor.Count];
        for (var i = 0; flat && i < floorTex.Length; i++)
        {
            var rel = $"{art}/{arena.Floor[i].File}";
            _keep.Add(rel);
            floorTex[i] = Store.Load(rel);
        }
        var columnsBase = $"{art}/{arena.Columns}.png";
        var meta = flat ? Store.Meta(SpriteMeta.MetaFile(columnsBase)) : null;
        var pages = new Texture2D[meta?.Pages.Count ?? 0];
        for (var p = 0; p < pages.Length; p++)
        {
            var rel = SpriteMeta.PageFile(columnsBase, p);
            _keep.Add(rel);
            pages[p] = Store.Load(rel) ?? throw new FileNotFoundException($"기둥 아틀라스 페이지가 없다: {rel}");
        }
        SpriteMetaAction? action = null;
        if (meta is not null && meta.TryGetAction(null, out var a)) action = a;
        // 법선 그림(2026-11-22 3D 배경 A — 구운 3D 배경만 있음): 바닥 조각 <c>_n</c>·기둥 <c>columns_n</c>, 없으면 null(법선 빛 없이 예전대로)
        var floorNormals = new Texture2D?[floorTex.Length];
        for (var i = 0; flat && i < floorNormals.Length; i++)
        {
            var rel = $"{art}/{Path.GetFileNameWithoutExtension(arena.Floor[i].File)}_n.png";
            if (!Store.Exists(rel)) continue;
            _keep.Add(rel);
            floorNormals[i] = Store.Load(rel);
        }
        var columnNormals = new Texture2D?[pages.Length];
        for (var p = 0; p < columnNormals.Length; p++)
        {
            var rel = SpriteMeta.PageFile($"{art}/{arena.Columns}_n.png", p);
            if (!Store.Exists(rel)) continue;
            _keep.Add(rel);
            columnNormals[p] = Store.Load(rel);
        }
        return new MapArt(arena, floorTex, pages, meta, action, floorNormals, columnNormals);
    }

    /// <summary>그 맵 그림 폴더에 3D 방 메시(<c>room.r3d</c>)가 있나 — 있으면 방 메시 셰이더가 뜨는 한 2D 그림(바닥 조각·기둥 아틀라스)을 읽지 않는다.</summary>
    public bool HasRoom(MapDef map) => !string.IsNullOrEmpty(map.Art) && Store.Exists($"{map.Art.TrimEnd('/')}/room.r3d");

    private string? _roomRel;
    private Rendering.RoomMesh? _room;
    private readonly Dictionary<string, Texture2D?> _roomTextures = new(StringComparer.Ordinal);   // 방 메시 질감(방들이 같이 씀)

    /// <summary>
    /// 실시간 3D 방 메시(2026-11-22 시험판 → 2026-11-23 성당 방 전부): 맵 그림 폴더에 room.r3d 가 있으면 그 방은 메시로 그린다(바닥 조각·기둥 그림 대신).
    /// 지금 방 하나만 둔다(2026-11-23 사용자 "방을 모두 로드하지 말고") — 다른 방이면 앞 것을 내리고 읽는다(방 이동 어두워짐 안, 한 방 10~40MB). 없으면 null.
    /// </summary>
    /// <summary>
    /// 지금 방 메시·질감을 내려 다음 <see cref="RoomFor"/> 가 파일(room.r3d·torches.json·질감)을 새로 읽게 한다 — 콘솔 <c>reload room</c>(2026-12-03 디버깅 도구).
    /// 게임을 끄지 않고 build_rooms.sh 결과를 본다. 셰이더(.mgfx)는 효과 객체를 여러 곳이 쥐고 있어 다시 읽지 않는다.
    /// </summary>
    public void ReloadRoom()
    {
        _room?.Dispose();
        _room = null;
        _roomRel = null;
        foreach (var t in _roomTextures.Values) t?.Dispose();
        _roomTextures.Clear();
    }

    public Rendering.RoomMesh? RoomFor(MapDef? map)
    {
        var rel = map is null || string.IsNullOrEmpty(map.Art) ? null : $"{map.Art.TrimEnd('/')}/room.r3d";
        if (rel == _roomRel) return _room;
        _room?.Dispose();
        _room = null;
        _roomRel = rel;
        if (rel is null || !Store.Exists(rel)) return null;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        _room = Rendering.RoomMesh.Load(Store.Device, Path.Combine(Store.AssetRoot, rel), Store.AssetRoot, _roomTextures);
        _app.Log.Info(string.Create(CultureInfo.InvariantCulture, $"ROOM3D map={map!.Id} parts={_room.Parts.Count} texture_overrides={_room.TextureOverrides} load_ms={clock.Elapsed.TotalMilliseconds:F0}"));
        return _room;
    }

    public SpriteHandle Sprite(SpriteDef sprite, string variant)
    {
        if (!_handles.TryGetValue((sprite.Id, variant), out var handle))
            throw new InvalidOperationException($"그림 '{sprite.Id}'(변종 '{variant}')을 미리 읽지 않았다 — 액트 미리 읽기 계산(ActPreload)이 빠뜨렸다");
        return handle ?? throw new FileNotFoundException($"그림 '{sprite.Id}'(변종 '{variant}')의 자원 파일이 없다 — 가져오기를 다시 돌린다");
    }

    /// <summary>미리 읽었고 자원 파일도 있으면 참. 미리 읽지 않았으면 예외(버그).</summary>
    public bool TryGetSprite(SpriteDef sprite, string variant, out SpriteHandle handle)
    {
        if (!_handles.TryGetValue((sprite.Id, variant), out var h))
        {
            // 판 밖 목록(MenuSprites)은 폴더로 고른 것이라 아이콘이 이펙트 그림을 빌려 쓰면 빠질 수 있다 — 그때는 그 자리에서 읽는다(작은 그림 몇 장)
            if (_mode != Mode.Menu)
                throw new InvalidOperationException($"그림 '{sprite.Id}'(변종 '{variant}')을 미리 읽지 않았다 — 액트 미리 읽기 계산(ActPreload)이 빠뜨렸다");
            h = _handles[(sprite.Id, variant)] = LoadUse(new SpriteUse(sprite, variant));
        }
        handle = h ?? default;
        return h is not null;
    }

    /// <summary>
    /// 프레임 하나 그리기(WP6 처럼 WP5 밖에서 그리는 쪽). <paramref name="pos"/> = 발 자리(그 배치의 좌표계), <paramref name="scale"/> = 그 좌표계 1 단위의 크기 배율.
    /// 자원이 없으면 그리지 않는다.
    /// </summary>
    public void DrawFrame(SpriteBatch batch, SpriteDef sprite, string variant, int dir, int frame, XnaVector2 pos, float scale, Color color)
    {
        if (!TryGetSprite(sprite, variant, out var h)) return;
        if (Source(sprite, h, dir, frame, out var page, out var src, out var dest, pos.ToNumerics(), scale))
            batch.Draw(h.Pages[page], new Rectangle((int)MathF.Round(dest.X0), (int)MathF.Round(dest.Y0), (int)MathF.Round(dest.Width), (int)MathF.Round(dest.Height)),
                       new Rectangle(src.X0, src.Y0, src.Width, src.Height), color);
    }

    /// <summary>
    /// 그림 한 프레임의 페이지·원본 사각형(그림 픽셀)·자리(<paramref name="pos"/> 좌표계). 빈 프레임이면 거짓. 방향·프레임은 범위로 자른다.
    /// </summary>
    public bool Source(SpriteDef sprite, in SpriteHandle h, int dir, int frame1, out int page, out RectI src, out RectF dest, Vector2 pos, float scale)
    {
        dir = Math.Clamp(dir, 0, Math.Max(0, sprite.Directions - 1));
        frame1 = Math.Clamp(frame1, 1, Math.Max(1, sprite.Frames));
        var origin = SpriteLayout.Origin(sprite, dir);
        if (h.Action is { } action && h.Meta is { } meta)
        {
            var r = action.Rect(Math.Min(dir, action.Directions - 1), Math.Min(frame1, action.Frames));
            page = r.Page;
            src = new RectI(r.X, r.Y, r.X + r.W, r.Y + r.H);
            dest = SpriteLayout.Atlas(pos, origin, r, scale, meta.Scale);
            return !r.IsEmpty;
        }
        page = 0;
        src = SpriteLayout.GridSource(sprite.Frame, dir, frame1, Store.FileScale(sprite.File));
        dest = SpriteLayout.Grid(pos, origin, sprite.Frame, scale);
        return true;
    }

    private void Log(string stage, double ms)
    {
        var mb = Store.VramBytes / (1024.0 * 1024.0);
        _app.Log.Info(string.Create(CultureInfo.InvariantCulture,
            $"ASSETS stage={stage} textures={Store.Count} vram_mb={mb:F1} art_scale={Store.ArtScale} remaster={Store.RemasterFiles} load_scale={Math.Min(Store.ArtScale, Store.LoadScale)} load_ms={ms:F0}"));
    }

    public void Dispose()
    {
        _room?.Dispose();
        foreach (var t in _roomTextures.Values) t?.Dispose();
        Store.Dispose();
    }
}

/// <summary>
/// 맵 그림 하나(<c>arena.json</c> + 바닥 조각 + 기둥 아틀라스, 7.6). 바닥 조각 텍스처는 파일이 없으면 null(그 조각만 비움).
/// </summary>
/// <param name="FloorNormals">바닥 조각 법선 그림(<c>floor_x_y_n.png</c> — 2026-11-22 3D 배경 A, 없으면 null). 비어 있으면 법선 없음.</param>
/// <param name="ColumnNormalPages">기둥 아틀라스 법선 페이지(<c>columns_n.png</c> — 같은 배치). 비어 있거나 페이지가 null 이면 그 기둥은 법선 없음.</param>
public sealed record MapArt(ArenaArt Arena, IReadOnlyList<Texture2D?> Floors, IReadOnlyList<Texture2D> ColumnPages, SpriteMeta? ColumnMeta, SpriteMetaAction? Columns,
                            IReadOnlyList<Texture2D?>? FloorNormals = null, IReadOnlyList<Texture2D?>? ColumnNormalPages = null);
