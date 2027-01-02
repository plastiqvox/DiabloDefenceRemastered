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
/// <item>납골당은 층 단위로 적과 원경을 교체한다. 같은 층에서는 <c>WorldRenderer.Attach</c>가 방마다 불러도 공통 그림을 유지한다.
/// 로그 <c>ASSETS stage=… textures=… vram_mb=… art_scale=…</c>(R7).</item>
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
        _morden = LazyMorden(null);
        _isella = LazyIsella(null);
        _grave = LazyGrave(null);
        _captain = LazyCaptain(null);
        _ghoul = LazyGhoul(null);
        Cursor = CursorLoader.Load(device, Path.Combine(Store.AssetRoot, CursorLoader.FileName), app.Log);
    }

    public TextureStore Store { get; }
    public FontSystem Fonts { get; }
    public bool HasFont { get; }
    /// <summary><see cref="Fonts"/> 요청 크기 배율(<c>FontLoader.GameFontScale</c>).</summary>
    public float FontScale { get; }

    public MouseCursor? Cursor { get; }

    /// <summary>그림 배율 s(7.1).</summary>
    public int ArtScale => Store.ArtScale;

    /// <summary>지금 읽어 둔 액트(<see cref="PreloadAll"/> 이면 null).</summary>
    public StageDef? Stage => _stage;
    internal int Floor => _floor;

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
    /// 같은 층의 방 이동 때만 어두워짐 한가운데 첫 그리기가 읽는다(<see cref="RoomFor"/>).
    /// </param>
    /// <param name="plan">납골당 층 전환은 공통 그림을 유지하고 적과 배경을 로딩 화면에서 교체한다.</param>
    public PreloadJob? BeginPreload(StageDef? stage, HeroClassDef? hero, string? lookKey = null, MapDef? room = null, RoomPlan? plan = null)
    {
        int floor = stage?.Id == "stage_cathedral" && plan is { Act: 1 } ? plan.Def.Floor : 0;
        var scope = stage is null ? null : ActPreload.ForFloor(stage, floor);
        var uses = ActPreload.Sprites(_app.Defs, scope, hero, out var needsBossBar, lookKey);
        if (stage is null) return Begin(Mode.All, null, uses, [], "all", needsBossBar: needsBossBar);
        return Begin(Mode.Stage, stage, uses, ActPreload.Maps(stage), stage.Id, room, floor, needsBossBar);
    }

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
    /// 읽을 배율(2026-11-23): 지금 창의 렌더 배율에 맞는 것(<see cref="Core.Art.ArtScale.ForLoad"/>) — FHD 면 2 라 4배 리마스터 그림을 2배로 줄여 읽는다(그래픽 메모리 1/4).
    /// 판 도중 해상도를 바꾸면 다음 방 이동 때 로딩 화면과 함께 다시 읽는다(그때까지는 읽은 배율 그대로 늘리거나 줄여 그림).
    /// </summary>
    private int WantedLoadScale()
    {
        var pp = Store.Device.PresentationParameters;
        var present = _app.Options.Window is { } w ? new Int2(w.X, w.Y) : new Int2(pp.BackBufferWidth, pp.BackBufferHeight);
        return present.X > 0 && present.Y > 0 ? Core.Art.ArtScale.ForLoad(present, Store.ArtScale) : Store.ArtScale;
    }

    private readonly HashSet<string> _ensured = new(StringComparer.Ordinal);

    /// <summary>
    /// 스프라이트 정의 밖에서 그리는 쪽이 파일 이름으로 바로 읽는 그림 — 판 미리 읽기에 같이 넣는다(2026-11-30 사용자 "게임이 중간중간 끊김":
    /// 불 주문 재질 9장은 판 첫 프레임에 한꺼번에 읽혀 0.5초, 번개 시전 재질은 첫 번개 때 30ms 멈칫했다).
    /// </summary>
    private static readonly string[] RendererFiles =
    [
        Rendering.InfernoArt.TextureFile,
        Rendering.GraveArt.SkullFile, Rendering.GraveHookArt.File, Rendering.GraveDirtArt.File, Rendering.GraveDirtArt.RubbleFile,
        Rendering.PoisonCloudArt.TextureFile,
        Rendering.OssuaryPose.Troops, Rendering.OssuaryPose.Wounds, Rendering.OssuaryPose.Motion,
        Rendering.OssuaryPose.Heavy, Rendering.OssuaryPose.Stride,
        Rendering.BlizzardArt.ShardFile, Rendering.BlizzardArt.GroundFile,
        Rendering.LightningCastRibbon.MaterialFile, UI.HudInsignia.BookFile,
        UI.ReliquaryOrbArt.FrameFile, "own/ui/hud-focus.png", "own/ui/hud-minimap.png", "own/ui/hud-insignia.png",
    ];

    private enum Mode { None, Menu, All, Stage }
    private Mode _mode;
    private PreloadJob? _job;

    private int _floor;

    private PreloadJob? Begin(Mode mode, StageDef? stage, IReadOnlyList<SpriteUse> uses, IReadOnlyList<MapDef> maps, string logName, MapDef? room = null, int floor = 0, bool needsBossBar = false)
    {
        var loadScale = WantedLoadScale();
        bool sameStage = _mode == mode && ReferenceEquals(_stage, stage) && loadScale == Store.LoadScale;
        if (sameStage)
        {
            if (_job is { Finished: false } running) return running;
            if (room is null || _floor == floor) return null;
        }
        var previous = sameStage ? _keep.ToArray() : null;
        Store.SetLoadScale(loadScale);
        _mode = mode;
        _stage = stage;
        _floor = floor;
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
        void AddFile(string rel)
        {
            files.Add((rel, null));
            steps.Add(() => { _keep.Add(rel); Store.Load(rel); });
        }
        bool morden = false, isella = false, grave = false, ghoul = false, captain = false;
        if (mode != Mode.Menu)
        {
            bool king = ActPreload.HasBoss(stage, floor, "skeleton_king");
            void AddCombat(CryptSheet sheet)
            {
                if (Store.Meta(sheet.MetaFile) is not { } meta) return;
                for (int i = 0; i < meta.Pages.Count; i++) AddFile(sheet.Page(i));
            }
            AddCombat(CryptSheet.Guard);
            AddCombat(CryptSheet.Bone);
            AddCombat(CryptSheet.BoneCombo);
            AddCombat(CryptSheet.Flesh);
            AddCombat(CryptSheet.Zombie);
            if (king && (mode == Mode.All || _bare.Contains(KingBody))) foreach (var rel in KingFiles()) AddFile(rel);
            morden = ActPreload.HasBoss(stage, floor, Rendering.MordenFleshArt.Boss);
            isella = ActPreload.HasBoss(stage, floor, Rendering.IsellaFleshArt.Boss);
            grave = uses.Any(u => u.Sprite.File == GraveSheet);
            ghoul = uses.Any(u => u.Sprite.File == GhoulSheet);
            captain = uses.Any(u => u.Sprite.File == CaptainSheet);
            foreach (var rel in RendererFiles)
            {
                AddFile(rel);
            }
            if (needsBossBar)
            {
                // 로딩 막대와 같은 틀이다. 이미 만든 층은 유지하고, 로딩 화면을 건너뛰어도 첫 전투 전에 준비한다.
                AddFile(UI.BossBarArt.FrameFile);
                steps.Add(() =>
                {
                    if (Store.Peek(UI.BossBarArt.FrameFile) is { } frame) UI.BossBarArt.Prepare(frame);
                });
            }
            steps.Add(() =>
            {
                UI.MinimapIconArt.Prepare(Store.Device);
                if (Store.Peek(UI.ReliquaryOrbArt.FrameFile) is { } frame) UI.ReliquaryOrbArt.Prepare(frame, _app.Log);
                // 로딩 화면을 건너뛰는 자동 실행도 HUD 첫 프레임 전에 글자 아틀라스를 준비한다.
                if (HasFont && _app.Render is { } render && Fonts.Atlases.Count == 0)
                {
                    var size = render.PresentSize;
                    var scale = PresentMath.UiScale(new Int2(size.X, size.Y));
                    var font = Fonts.GetFont(UI.Theme.SmallText * FontScale * scale);
                    render.Batch.Begin();
                    font.DrawText(render.Batch, "0123456789/", XnaVector2.Zero, Color.Transparent);
                    render.Batch.End();
                }
            });
        }
        // 모르덴과 이셀라, 무덤지기, 구울, 해골 대장의 몸은 다른 그림을 푸는 동안 뒤에서 읽고 마지막에 올린다. 나오지 않는 층에서는 내린다.
        if (morden && !_morden.IsValueCreated)
        {
            var body = _morden = LazyMorden(Task.Run(() => Rendering.MordenFleshArt.Read(Store.AssetRoot)));
            steps.Add(() => _ = body.Value);
        }
        else if (!morden) DropMorden();
        if (isella && !_isella.IsValueCreated)
        {
            var body = _isella = LazyIsella(Task.Run(() => Rendering.IsellaFleshArt.Read(Store.AssetRoot)));
            steps.Add(() => _ = body.Value);
        }
        else if (!isella) DropIsella();
        if (grave && !_grave.IsValueCreated)
        {
            var body = _grave = LazyGrave(Task.Run(() => Rendering.GraveFleshArt.Read(Store.AssetRoot)));
            steps.Add(() => _ = body.Value);
        }
        else if (!grave) DropGrave();
        if (ghoul && !_ghoul.IsValueCreated)
        {
            var body = _ghoul = LazyGhoul(Task.Run(() => Rendering.GhoulFleshArt.Read(Store.AssetRoot)));
            steps.Add(() => _ = body.Value);
        }
        else if (!ghoul) DropGhoul();
        if (captain && !_captain.IsValueCreated)
        {
            var body = _captain = LazyCaptain(Task.Run(() => Rendering.CaptainFleshArt.Read(Store.AssetRoot)));
            steps.Add(() => _ = body.Value);
        }
        else if (!captain) DropCaptain();
        if (Rendering.OssuaryVista.FileFor(floor) is { } vista) AddFile(vista);
        // 층 밖의 파일은 새 층을 풀기 전에 내린다. UI가 직접 읽어 보관한 그림과 공유 아틀라스는 보존한다.
        if (previous is not null)
        {
            var next = files.Select(f => f.Rel).ToHashSet(StringComparer.Ordinal);
            foreach (var rel in previous)
                if (!next.Contains(rel)) Store.Release(rel);
        }
        ClearRoom(keepMaterials: sameStage && room is not null && HasRoom(room));
        // 3D 방은 Attach에서 현재 방의 arena.json만 읽는다. 평면 맵은 문·창살이 공유하는 아틀라스를 유지한다.
        foreach (var map in maps)
            if (!HasRoom(map)) steps.Add(() => LoadMapArt(map, flat: true));
        steps.Add(() =>
        {
            if (!sameStage) Store.Retain(_keep);
            Log(logName, clock.Elapsed.TotalMilliseconds);
        });
        if (room is not null && HasRoom(room)) steps.Add(() => RoomFor(room));   // ASSETS 줄 뒤 — 방 메시는 ROOM3D 줄로 따로 잰다
        return _job = new PreloadJob(Store, files, steps);
    }

    // ── 그릴 때 정하는 그림 ─────────────────────────────────────

    /// <summary>3D 몸의 이름. 적은 정의 ID, 주인공은 이것.</summary>
    internal const string HeroBody = "hero";
    private const string KingBody = "skeleton_king";

    /// <summary>
    /// 그 시트를 대신하는 3D 몸. 층마다 0.7~1.2GB 라 자리만 읽고 그림은 올리지 않는다. 몸을 못 읽었을 때(<see cref="Bare"/>)만 이 그림으로 그린다.
    /// </summary>
    private static string? BodyOf(string file) => file switch
    {
        "own/heroes/staff_unified.png" or "own/heroes/staff_mobility.png" or "own/heroes/staff_response.png" or "own/heroes/staff_action.png" => HeroBody,
        "own/bosses/rotfeast.png" => Rendering.MordenFleshArt.Boss,
        "own/bosses/blackash.png" => Rendering.IsellaFleshArt.Boss,
        "own/bosses/skeleton_king.png" => KingBody,
        GraveSheet => Core.Sim.Enemies.Parts.Gravedigger.Id,
        CaptainSheet => Core.Sim.Enemies.Parts.Captain.Id,
        GhoulSheet => GhoulBody.Id,
        _ => null
    };

    private readonly HashSet<string> _bare = new(StringComparer.Ordinal);
    private Texture2D? _empty;

    /// <summary>3D 몸이 대신 보이는 시트의 자리에 주는 투명한 그림.</summary>
    private Texture2D Empty
    {
        get
        {
            if (_empty is not null) return _empty;
            _empty = new Texture2D(Store.Device, 1, 1);
            _empty.SetData([Color.Transparent]);
            return _empty;
        }
    }

    /// <summary>
    /// 3D 이펙트가 대신 그리는 주문·저주·포탈의 옛 평면 그림이 든 곳(모두 약 1.1GB). 올려 두지 않고, 3D 셰이더를 못 쓰거나 치트로 배운 주문처럼
    /// 정말 그리게 되면 그때 뒤에서 풀어 몇 장 뒤부터 보인다.
    /// </summary>
    private static readonly string[] FlatMagic = ["d1/missiles/", "d2/missiles/", "d2/overlays/", "d1/monsters/golem.png", "own/effects/", "own/objects/portal_"];
    /// <summary>그 안에서 아직 그대로 그리는 작은 것(불똥, 보호막과 타 죽은 적의 폭발, 어는 순간, 모르덴의 독 튐). 미리 올린다.</summary>
    private static readonly HashSet<string> FlatSparks =
        ["d1/missiles/firarwex.png", "d1/missiles/miniltng.png", "d1/missiles/bigexp.png", "d2/missiles/icestormimpact.png", "d2/missiles/poisonsparks.png"];

    private bool IsLate(SpriteDef sprite) => _mode == Mode.Stage && sprite.Source != SpriteSource.Grid &&
        (BodyOf(sprite.File) is { } body ? !_bare.Contains(body) : !FlatSparks.Contains(sprite.File) && FlatMagic.Any(f => sprite.File.StartsWith(f, StringComparison.Ordinal)));

    private Texture2D LatePage(string? body, string rel)
    {
        if (body is not null && !_bare.Contains(body)) return Empty;
        if (Store.Peek(rel) is { } ready) return ready;
        if (_keep.Add(rel)) _app.Log.Info($"LATE_SPRITE file={rel}");
        if (body is null && !Store.IsDecoded(rel)) return Empty;
        return Store.Load(rel) ?? Empty;
    }

    /// <summary>3D 몸을 못 읽었다. 대신 쓸 시트를 지금 올린다.</summary>
    internal void Bare(string body)
    {
        if (!_bare.Add(body)) return;
        foreach (var handle in _handles.Values)
            if (handle?.Pages is LatePages late && late.Body == body)
                foreach (var _ in late) { }
        if (body == KingBody) foreach (var rel in KingFiles()) { _keep.Add(rel); Store.Load(rel); }
    }

    /// <summary>몸을 못 읽었으면 <see cref="Bare"/> 로 알린다.</summary>
    private T? OrBare<T>(string body, T? art) where T : class
    {
        if (art is null) Bare(body);
        return art;
    }

    /// <summary>3D 아르켄이 대신하는 전투 자세 시트.</summary>
    private IEnumerable<string> KingFiles()
    {
        foreach (var sheet in new[] { CryptSheet.King, CryptSheet.Combo })
            for (var i = 0; i < (Store.Meta(sheet.MetaFile)?.Pages.Count ?? 0); i++) yield return sheet.Page(i);
        yield return Rendering.OssuaryPose.ArkenSlam;
    }

    /// <summary>그림 하나가 읽을 파일(작업 스레드에서 미리 풀 것). 아틀라스 메타는 작아서 여기서 읽는다.</summary>
    private IEnumerable<(string, Rgb?)> FilesOf(SpriteUse use)
    {
        var sprite = use.Sprite;
        if (sprite.Source == SpriteSource.Grid) return [(sprite.File, sprite.ColorKey)];
        if (IsLate(sprite)) return [];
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
        if (IsLate(sprite))
        {
            var files = Enumerable.Range(0, meta.Pages.Count).Select(p => SpriteMeta.PageFile(sprite.File, p, use.Variant)).ToArray();
            return files.All(Store.Exists) ? new SpriteHandle(new LatePages(BodyOf(sprite.File), files, LatePage), meta, action) : null;
        }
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
    private readonly Rendering.RoomCarvings _carvings = new();
    private readonly Dictionary<string, Texture2D?> _roomTextures = new(StringComparer.Ordinal);   // 방 메시 질감(방들이 같이 씀)
    internal Texture2D? RockSurface => _roomTextures.GetValueOrDefault("own/r3d/tex/rock_surface/diff.png");
    internal Texture2D? FrontStone => _roomTextures.GetValueOrDefault("own/r3d/tex/front_wall_stone/diff.png") ?? RockSurface;

    /// <summary>
    /// 지금 방 메시·질감을 내려 다음 <see cref="RoomFor"/> 가 파일(room.r3d·torches.json·질감)을 새로 읽게 한다 — 콘솔 <c>reload room</c>(2026-12-03 디버깅 도구).
    /// 게임을 끄지 않고 build_rooms.sh 결과를 본다. 셰이더(.mgfx)는 효과 객체를 여러 곳이 쥐고 있어 다시 읽지 않는다.
    /// </summary>
    public void ReloadRoom() => ClearRoom(keepMaterials: false);

    private void ClearRoom(bool keepMaterials)
    {
        _room?.Dispose();
        _room = null;
        _roomRel = null;
        _carvings.Clear();
        if (keepMaterials) return;
        foreach (var t in _roomTextures.Values) t?.Dispose();
        _roomTextures.Clear();
    }

    /// <summary>벽도 천장도 없는 바깥 방인가(숲·섬 — <see cref="Rendering.RoomSky"/>). 시야 안개를 칠하지 않는다.</summary>
    public bool Outdoors(MapDef? map) => map is not null && !string.IsNullOrEmpty(map.Art) && Store.Exists($"{map.Art.TrimEnd('/')}/sky.json");

    /// <summary>한 방의 메시만 유지한다. 질감과 조각 원형은 같은 층에서 재사용한다.</summary>
    public Rendering.RoomMesh? RoomFor(MapDef? map)
    {
        var rel = map is null || string.IsNullOrEmpty(map.Art) ? null : $"{map.Art.TrimEnd('/')}/room.r3d";
        if (rel == _roomRel) return _room;
        _room?.Dispose();
        _room = null;
        _roomRel = rel;
        if (rel is null || !Store.Exists(rel)) return null;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        _room = Rendering.RoomMesh.Load(Store.Device, Path.Combine(Store.AssetRoot, rel), Store.AssetRoot, _roomTextures, _carvings, _floor, map!);
        // 공통 석재는 밉맵까지 재사용하고 이번 방에서 쓰지 않는 이전 층의 천·문양만 내려놓는다.
        foreach (var (key, texture) in _roomTextures.ToArray())
        {
            if (texture is not null && _room.Parts.Any(p => p.Uses(texture))) continue;
            _roomTextures.Remove(key);
            texture?.Dispose();
        }
        _app.Log.Info(string.Create(CultureInfo.InvariantCulture, $"ROOM3D map={map!.Id} parts={_room.Parts.Count} texture_overrides={_room.TextureOverrides} load_ms={clock.Elapsed.TotalMilliseconds:F0} tris={_room.Parts.Sum(p => p.Triangles)} cached_models={_carvings.Count} floor={_floor} vista={Rendering.OssuaryVista.FileFor(_floor)} textures={_roomTextures.Count}"));
        return _room;
    }

    private Lazy<Rendering.MordenFleshArt?> _morden;

    private Lazy<Rendering.MordenFleshArt?> LazyMorden(Task<Rendering.MordenFleshArt.Raw>? reading) =>
        new(() => OrBare(Rendering.MordenFleshArt.Boss, Rendering.MordenFleshArt.TryCreate(Store.Device, reading ?? Task.Run(() => Rendering.MordenFleshArt.Read(Store.AssetRoot)), _app.Log)));

    private void DropMorden()
    {
        if (_morden.IsValueCreated) _morden.Value?.Dispose();
        _morden = LazyMorden(null);
    }

    /// <summary>모르덴의 3D 몸. 그가 나오는 층에서는 로딩 화면에서 읽어 둔다. 콘솔로 다른 층에 불렀으면 <paramref name="wake"/> 일 때 그 자리에서 읽는다.</summary>
    internal Rendering.MordenFleshArt? Morden(bool wake) => wake || _morden.IsValueCreated ? _morden.Value : null;

    private Lazy<Rendering.IsellaFleshArt?> _isella;

    private Lazy<Rendering.IsellaFleshArt?> LazyIsella(Task<Rendering.IsellaFleshArt.Raw>? reading) =>
        new(() => OrBare(Rendering.IsellaFleshArt.Boss, Rendering.IsellaFleshArt.TryCreate(Store.Device, reading ?? Task.Run(() => Rendering.IsellaFleshArt.Read(Store.AssetRoot)), _app.Log)));

    private void DropIsella()
    {
        if (_isella.IsValueCreated) _isella.Value?.Dispose();
        _isella = LazyIsella(null);
    }

    /// <summary>이셀라의 3D 몸. 읽고 내리는 때는 <see cref="Morden"/> 과 같다.</summary>
    internal Rendering.IsellaFleshArt? Isella(bool wake) => wake || _isella.IsValueCreated ? _isella.Value : null;

    // 3D 몸을 못 읽었을 때 쓰는 그림. 이 그림을 읽는 층이면 무덤지기가 나온다.
    private const string GraveSheet = "own/monsters/gravedigger.png";
    private Lazy<Rendering.GraveFleshArt?> _grave;

    private Lazy<Rendering.GraveFleshArt?> LazyGrave(Task<Rendering.GraveFleshArt.Raw>? reading) =>
        new(() => OrBare(Core.Sim.Enemies.Parts.Gravedigger.Id, Rendering.GraveFleshArt.TryCreate(Store.Device, reading ?? Task.Run(() => Rendering.GraveFleshArt.Read(Store.AssetRoot)), _app.Log)));

    private void DropGrave()
    {
        if (_grave.IsValueCreated) _grave.Value?.Dispose();
        _grave = LazyGrave(null);
    }

    /// <summary>무덤지기의 3D 몸. 읽고 내리는 때는 <see cref="Morden"/> 과 같다.</summary>
    internal Rendering.GraveFleshArt? Grave(bool wake) => wake || _grave.IsValueCreated ? _grave.Value : null;

    // 3D 몸을 못 읽었을 때 쓰는 그림. 이 그림을 읽는 층이면 해골 대장이 나온다.
    private const string CaptainSheet = "own/monsters/captain.png";
    private Lazy<Rendering.CaptainFleshArt?> _captain;

    private Lazy<Rendering.CaptainFleshArt?> LazyCaptain(Task<Rendering.CaptainFleshArt.Raw>? reading) =>
        new(() => OrBare(Core.Sim.Enemies.Parts.Captain.Id, Rendering.CaptainFleshArt.TryCreate(Store.Device, reading ?? Task.Run(() => Rendering.CaptainFleshArt.Read(Store.AssetRoot)), _app.Log)));

    private void DropCaptain()
    {
        if (_captain.IsValueCreated) _captain.Value?.Dispose();
        _captain = LazyCaptain(null);
    }

    /// <summary>해골 대장의 3D 몸. 읽고 내리는 때는 <see cref="Morden"/> 과 같다.</summary>
    internal Rendering.CaptainFleshArt? Captain(bool wake) => wake || _captain.IsValueCreated ? _captain.Value : null;

    // 3D 몸을 못 읽었을 때 쓰는 돌진 그림. 이 그림을 읽는 층이면 구울이 나온다.
    private const string GhoulSheet = "own/monsters/ghoul_charge.png";
    private Lazy<Rendering.GhoulFleshArt?> _ghoul;

    private Lazy<Rendering.GhoulFleshArt?> LazyGhoul(Task<Rendering.GhoulFleshArt.Raw>? reading) =>
        new(() => OrBare(GhoulBody.Id, Rendering.GhoulFleshArt.TryCreate(Store.Device, reading ?? Task.Run(() => Rendering.GhoulFleshArt.Read(Store.AssetRoot)), _app.Log)));

    private void DropGhoul()
    {
        if (_ghoul.IsValueCreated) _ghoul.Value?.Dispose();
        _ghoul = LazyGhoul(null);
    }

    /// <summary>구울의 3D 몸. 읽고 내리는 때는 <see cref="Morden"/> 과 같다.</summary>
    internal Rendering.GhoulFleshArt? Ghoul(bool wake) => wake || _ghoul.IsValueCreated ? _ghoul.Value : null;

    // 다른 층의 보스를 콘솔에서 소환한 경우에도 전용 동작을 읽고 다음 층에서 함께 내린다.
    internal Texture2D? FloorSheet(string rel)
    {
        if (Store.Peek(rel) is { } ready) return ready;
        if (_mode == Mode.Stage && !_bare.Contains(KingBody) && rel.StartsWith("own/bosses/arken_", StringComparison.Ordinal)) return Empty;
        return _floor > 0 && _keep.Add(rel) ? Store.Load(rel) : null;
    }

    public SpriteHandle Sprite(SpriteDef sprite, string variant)
    {
        if (!_handles.TryGetValue((sprite.Id, variant), out var handle))
            throw new InvalidOperationException($"그림 '{sprite.Id}'(변종 '{variant}')을 미리 읽지 않았다 — 액트 미리 읽기 계산(ActPreload)이 빠뜨렸다");
        return handle ?? throw new FileNotFoundException($"그림 '{sprite.Id}'(변종 '{variant}')의 자원 파일이 없다 — 가져오기를 다시 돌린다");
    }

    /// <summary>판 밖 그림과 납골당에서 콘솔로 추가한 적은 필요할 때 읽는다. 그 외 미리 읽기 누락은 예외.</summary>
    public bool TryGetSprite(SpriteDef sprite, string variant, out SpriteHandle handle)
    {
        if (!_handles.TryGetValue((sprite.Id, variant), out var h))
        {
            // 판 밖 목록(MenuSprites)은 폴더로 고른 것이라 아이콘이 이펙트 그림을 빌려 쓰면 빠질 수 있다 — 그때는 그 자리에서 읽는다(작은 그림 몇 장)
            // 일반 실행에서도 콘솔로 다른 층의 적을 소환할 수 있다. 예상 밖의 추가 로딩은 로그에 남긴다.
            if (_mode != Mode.Menu && _floor == 0)
                throw new InvalidOperationException($"그림 '{sprite.Id}'(변종 '{variant}')을 미리 읽지 않았다 — 액트 미리 읽기 계산(ActPreload)이 빠뜨렸다");
            if (_floor > 0) _app.Log.Info($"FLOOR_SPRITE floor={_floor} id={sprite.Id} variant={variant}");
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
        DropMorden();
        DropIsella();
        DropGrave();
        DropGhoul();
        DropCaptain();
        _room?.Dispose();
        _carvings.Clear();
        foreach (var t in _roomTextures.Values) t?.Dispose();
        _empty?.Dispose();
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
