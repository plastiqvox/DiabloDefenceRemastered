using System.Globalization;
using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Core;
using DiabloDefenceRemastered.Core.Sim.Heroes;
using DiabloDefenceRemastered.Core.Sim.Weapons;
using DiabloDefenceRemastered.Loading;
using DiabloDefenceRemastered.Rendering;
using DiabloDefenceRemastered.UI;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using Rectangle = Microsoft.Xna.Framework.Rectangle;

namespace DiabloDefenceRemastered.Scenes;

/// <summary>
/// 그림 확인 씬(<c>--preview sprites/enemies/effects/tiles/blend/fog/loot/monsters/bosses/hero/cast-lightning/loading/lantern-buff/minimap/hero-staff/fire-spells</c>, 설계서 7.6·7.10·8.1·9, 소유 WP5). SceneFactory(WP6)가 고른다.
/// 배치는 고정(6.13)이고 앱 틱만 본다 — 같은 앱 시각에 캡처하면 늘 같은 그림이다.
/// <list type="bullet">
/// <item><c>sprites</c>: 첫 쪽 = 단계 2 견본(겉모습 아홉 벌, 바닥 아이템·보석 세 등급·금화·물약, 상인 셋, 상자·책·둘레 아이콘 — 합성 보상·획득물), 그다음 쪽부터
/// 그림 정의마다 한 행 — 방향마다 고정 칸(프레임은 재생) + 방향을 도는 칸 하나, 발 기준점 십자, ID. 4초마다 다음 쪽.</item>
/// <item><c>enemies</c>: 적 정의마다 한 행(그 변종·색조·크기의 걷기) + 몸 높이 선(<c>body_height</c> × 크기 — 기획 열린 질문 7).</item>
/// <item><c>effects</c>: 이펙트 정의를 칸에 반복 재생(intro 포함). <c>blend</c>: 투사체·이펙트를 보통/가산 두 칸으로(기획 열린 질문 10).</item>
/// <item><c>tiles</c>: <c>--map</c>(없으면 <c>--stage</c>·뿌리 액트의 보스 맵, <c>&lt;id&gt;@m</c> = 거울판)의 외곽 상자 전체를 줄여 그림 + 하위 칸 성질 세 색 + 입구·기준점·문 틈. 안개 없음.</item>
/// <item><c>fog</c>(v0.5.1): 같은 맵에 장면 여섯을 1초(60틱)씩 차례로 — 주인공·적 자리 고정, 적 생각·이동 없음(시야만 매 틱 계산). 장면마다 30틱째에 <c>FOG</c> 로그 줄.
/// <c>_light.png</c> 는 캡처(WP7)가 <see cref="SaveLightPng"/> 를 불러 쓴다.</item>
/// <item><c>loot</c>: 실제 월드 렌더로 마법서·물약 셋·보급 상자와 내용물·금화 세 단계·엘릭서·정예 상자 둘의 낙하와 놓인 모습·빛기둥을 함께 확인한다. 줍기·전투는 진행하지 않는다.</item>
/// <item><c>monsters</c>: 일반 적의 걷기·공격·죽기·대기·특수를 4초씩 재생한다.</item>
/// <item><c>bosses</c>: 리마스터 보스 세 종의 8방향·모든 동작을 같은 고정 배율로 확인한다.</item>
/// <item><c>hero</c>: 주인공의 장비 외형 아홉 벌·8방향·대기·걷기·시전·사망을 차례로 재생한다.</item>
/// <item><c>cast-lightning</c>: 실제 전기 주문 정의의 시전 시간·발밑 상승 전류·시전 종료를 8방향으로 확인한다.</item>
/// <item><c>loading</c>: 실제 로딩 화면의 빈 막대·채움·완료 모습을 8초마다 반복한다. 진행률만 검수용 값이다.</item>
/// <item><c>lantern-buff</c>: 실제 월드에서 이동·회전하는 주인공의 등불 마법과 HUD를 함께 그린다. 일반 버프·저주·잔불을 반복한다.</item>
/// <item><c>minimap</c>: 미니맵 기호를 실제 크기·확대 크기로 벽 선 위에 그려 확인한다.</item>
/// <item><c>hero-staff</c>: 실제 장비 선택 경로로 지팡이 외형 3종의 8방향 이동·대기·시전 전환을 확인한다.</item>
/// <item><c>fire-spells</c>: 파이어볼트와 인페르노 연속 분사를 번갈아 재생해 8방향의 시전·비행을 비교한다.</item>
/// <item><c>fireball</c>: 실제 투사체·충돌 경로로 Lv1·Lv8 비행·폭발·3D 불빛을 8방향으로 확인한다.</item>
/// <item><c>meteor</c>: 실제 정의의 시전·낙하·충돌·잔불 시간을 전투·저장 없이 6초마다 반복한다.</item>
/// <item><c>fire-wall</c>: 실제 정의의 Lv1·Lv8 장판을 가로·대각·세로로 놓고 생성·유지·소멸을 비교한다.</item>
/// <item><c>inferno</c>: 실제 stream 패턴의 Lv1·Lv8 연속 분사·푸른 점화·불꽃 소멸을 8방향으로 확인한다.</item>
/// <item><c>hydra</c>: 실제 turret 패턴의 세 머리가 대기하다 독립 조준·발사하는 모습을 Lv1·Lv8·8방향으로 확인한다.</item>
/// <item><c>fire-cast</c>: 불 주문들의 실제 시전 시간으로 발밑 점화·소멸과 시전 뒤 이동을 확인한다.</item>
/// <item><c>poison-explosion</c>: 실제 시체 폭발 패턴으로 Lv1·Lv8 독가스의 생성·반복·소멸을 확인한다.</item>
/// </list>
/// </summary>
public sealed class PreviewScene : IScene, IDisposable
{
    public static readonly string[] Targets = ["sprites", "enemies", "effects", "tiles", "blend", "fog", "loot", "monsters", "bosses", "hero", "cast-lightning", "lightning-bolts", "charged-bolts", "nova", "teleport", "teleport-spell", "loading", "lantern-buff", "minimap", "hero-staff", "fire-spells", "fireball", "meteor", "fire-wall", "inferno", "hydra", "fire-cast", "poison-explosion", "walk"];
    public const int PageTicks = 240;
    public const int SceneTicks = 60;

    private readonly AppServices _app;
    private readonly string _target;
    private readonly UiCanvas _ui;
    private long _now;
    private World? _world;
    private WorldRenderer? _renderer;
    private ArenaRenderer? _arena;
    private RenderTarget2D? _mapRT;
    private GateGrateArt? _tileGrates;
    private GateDoorArt? _tileDoors;
    private int _scene = -1;
    private readonly BeginTickSystem _begin = new();
    private Hud? _lanternHud;
    private Vector2 _lanternCenter;
    private Vector2 _staffCenter;
    private Vector2 _fireCenter;
    private int _fireCycle = -1;
    private bool _fireSpawned;
    private Vector2 _meteorTarget;
    private int _meteorCycle = -1;
    private bool _meteorSpawned, _meteorImpact;
    private Vector2 _wallCenter;
    private int _wallCycle = -1, _wallLevel;
    private bool _wallSpawned;
    private Vector2 _infernoCenter;
    private int _infernoCycle = -1, _infernoLevel;
    private bool _infernoSpawned;
    private Vector2 _hydraCenter;
    private int _hydraCycle = -1, _hydraLevel;
    private Vector2 _floorCastCenter;
    private WeaponDef[] _floorSpells = [];
    private WeaponDef? _floorSpell;
    private int _floorCycle = -1;
    private bool _floorCancelled;
    private Vector2 _poisonCenter;
    private int _poisonCycle = -1, _poisonLevel;
    private bool _poisonSpawned;
    private WeaponDef[] _lightningSpells = [];
    private WeaponDef? _lightningSpell;
    private int _lightningCycle = -1;
    private bool _lightningFired;
    private readonly Core.Sim.Projectiles.ProjectilesSystem _boltProjectiles = new();
    private int _boltCycle = -1;
    private bool _boltFired;
    private Vector2 _boltOrigin;
    private WeaponDef? _boltSpell;
    private int _boltDamageStart;
    private Vector2 _teleportOrigin;
    private int _teleportCycle = -1;

    /// <param name="target"><see cref="AppOptions.Preview"/> 값.</param>
    public PreviewScene(AppServices app, string target)
    {
        _app = app;
        _target = target.Trim().ToLowerInvariant();
        if (Array.IndexOf(Targets, _target) < 0)
            throw new ArgumentException($"--preview 대상 '{target}' 은 {string.Join("·", Targets)} 중 하나", nameof(target));
        _ui = new UiCanvas(app);
    }

    public bool PausesBelow => false;
    public bool DrawsBelow => false;

    public string Target => _target;

    /// <summary>미리보기 월드(<c>tiles</c>·<c>fog</c>). 나머지는 null.</summary>
    public World? World => _world;

    public void Enter(SceneStack stack)
    {
        if (_target is not ("cast-lightning" or "lightning-bolts" or "charged-bolts" or "nova" or "loading" or "lantern-buff" or "minimap" or "hero-staff" or "fire-spells" or "fireball" or "meteor" or "fire-wall" or "inferno" or "hydra" or "fire-cast" or "poison-explosion" or "walk" or "teleport" or "teleport-spell")) Art.PreloadAll();
        if (_target is "tiles" or "fog" or "loot" or "cast-lightning" or "lightning-bolts" or "charged-bolts" or "nova" or "lantern-buff" or "hero-staff" or "fire-spells" or "fireball" or "meteor" or "fire-wall" or "inferno" or "hydra" or "fire-cast" or "poison-explosion" or "walk" or "teleport" or "teleport-spell") _world = CreateWorld();
        if (_target == "hero-staff" && _world is not null) SetupHeroStaff(_world);
        if (_target == "fire-spells" && _world is not null) SetupFireSpells(_world);
        if (_target is "fog" or "loot" or "cast-lightning" or "lightning-bolts" or "charged-bolts" or "nova" or "lantern-buff" or "hero-staff" or "fire-spells" or "fireball" or "meteor" or "fire-wall" or "inferno" or "hydra" or "fire-cast" or "poison-explosion" or "walk" or "teleport" or "teleport-spell" && _world is not null)
        {
            _renderer = new WorldRenderer(_app);
            _renderer.Attach(_world);
            if (_target is "charged-bolts" or "teleport") _renderer.Fx.Attach(_world);
            if (_target == "meteor") SetupMeteor(_world);
            if (_target == "fire-wall") SetupFireWall(_world);
            if (_target == "inferno") SetupInferno(_world);
            if (_target == "hydra") SetupHydra(_world);
            if (_target == "fire-cast") SetupFireCast(_world);
            if (_target == "poison-explosion") SetupPoisonExplosion(_world);
            if (_target == "loot") SetupLoot(_world);
            if (_target == "walk") SetupWalk(_world);
            if (_target == "cast-lightning") SetupCastLightning(_world);
            if (_target is ("lightning-bolts" or "charged-bolts" or "nova" or "fireball"))
            {
                _world.Spatial = new Core.Spatial.SpatialHash(_world);
                if (_world.Arena is { } grid)
                    _world.Hero.Pos = _world.Hero.PrevPos = grid.Iso.ToWorld(new TileCoord(grid.Size * 0.5f, grid.Size * 0.5f));
                _boltOrigin = _world.Hero.Pos;
                TickLightningBolts(_world);
            }
            if (_target == "lantern-buff") SetupLanternBuff(_world);
            if (_target is "teleport" or "teleport-spell")
            {
                _world.Nav = Core.Nav.NavWorld.Build(_world);
                if (_target == "teleport-spell") _world.Spatial = new Core.Spatial.SpatialHash(_world);
                HeroStats.Recompute(_world);
                _teleportOrigin = _world.Arena is { } arena
                    ? arena.Iso.ToWorld(new TileCoord(arena.Size * 0.5f, arena.Size * 0.5f)) : _world.Hero.Pos;
                TickTeleport(_world);
            }
        }
    }

    public void Exit() => Dispose();

    public void FixedTick(in AppTick t, InputFrame input)
    {
        _now = t.Value;
        if (_target is "teleport" or "teleport-spell" && _world is { } teleport)
        {
            TickTeleport(teleport);
            return;
        }
        if (_target is ("lightning-bolts" or "charged-bolts" or "nova" or "fireball") && _world is { } bolts)
        {
            TickLightningBolts(bolts);
            return;
        }
        if (_target == "walk" && _world is { } stroll)
        {
            TickWalk(stroll);
            return;
        }
        if (_target == "poison-explosion" && _world is { } poison)
        {
            TickPoisonExplosion(poison);
            return;
        }
        if (_target == "fire-cast" && _world is { } floorCast)
        {
            TickFireCast(floorCast);
            return;
        }
        if (_target == "hydra" && _world is { } hydra)
        {
            TickHydra(hydra);
            return;
        }
        if (_target == "inferno" && _world is { } inferno)
        {
            TickInferno(inferno);
            return;
        }
        if (_target == "fire-wall" && _world is { } wall)
        {
            TickFireWall(wall);
            return;
        }
        if (_target == "meteor" && _world is { } meteor)
        {
            TickMeteor(meteor);
            return;
        }
        if (_target == "fire-spells" && _world is { } fire)
        {
            TickFireSpells(fire);
            return;
        }
        if (_target == "hero-staff" && _world is { } staff)
        {
            TickHeroStaff(staff);
            return;
        }
        if (_target == "lantern-buff" && _world is { } lantern)
        {
            TickLanternBuff(lantern);
            return;
        }
        if (_target == "cast-lightning" && _world is { } cast)
        {
            TickCastLightning(cast);
            return;
        }
        if (_target == "loot" && _world is { } loot)
        {
            loot.Tick = (int)_now;
            foreach (var p in loot.Pickups.Items)
                p.Age = p.Id.Slot < loot.Pickups.Count / 2 ? (_now % 180) * World.Dt : 1f + _now * World.Dt;
            _begin.Tick(loot);
            return;
        }
        if (_target != "fog" || _world is not { } w) return;
        var scene = (int)(_now / SceneTicks % 6);
        if (scene != _scene)
        {
            _scene = scene;
            SetupFogScene(w, scene);
        }
        w.Tick = (int)_now;
        _begin.Tick(w);
        if (_now % SceneTicks == SceneTicks / 2 && _renderer is not null) LogFog(w);
    }

    public void Draw(RenderContext rc, float alpha)
    {
        // 그림 행·견본 쪽은 화면 전체를 덮지 않는다 — 프레임마다 지우지 않으면 앞 프레임이 남아 가산 빛이 쌓이고(희게 포화) 흔들리는 글자가 번졌다(단계 2 wp5)
        if (_target is "sprites" or "enemies" or "effects" or "blend" or "monsters" or "bosses" or "hero") rc.Device.Clear(Color.Black);
        switch (_target)
        {
            case "teleport-spell":
            case "teleport":
                if (_world is not null && _renderer is not null) _renderer.Draw(_world, rc, 1f);
                DrawTitle(rc, _target == "teleport-spell" ? "텔레포트 · 경로와 착지 방전" : "달리기와 회피 대시 · 8방향");
                break;
            case "nova":
                if (_world is not null && _renderer is not null) _renderer.Draw(_world, rc, 1f);
                DrawTitle(rc, $"노바 Lv{_world?.Hero.Weapons[0].Level} — 푸른 전기 고리·원형 확산·소멸 / 8방향");
                break;
            case "charged-bolts":
                if (_world is not null && _renderer is not null) _renderer.Draw(_world, rc, 1f);
                DrawTitle(rc, $"차지드 볼트 Lv{_world?.Hero.Weapons[0].Level} — 푸른 지면 방전·불규칙 이동 / 8방향");
                break;
            case "fireball":
                if (_world is not null && _renderer is not null) _renderer.Draw(_world, rc, 1f);
                DrawTitle(rc, $"파이어볼 Lv{_world?.Hero.Weapons[0].Level} — 3D 메시 화염·HDR·OIT / 실제 충돌·8방향");
                break;
            case "lightning-bolts":
                if (_world is not null && _renderer is not null) _renderer.Draw(_world, rc, 1f);
                DrawTitle(rc, $"{_boltSpell?.Name} Lv{_world?.Hero.Weapons[0].Level} — 관통·적 사이 연쇄 / 8방향");
                break;
            case "walk":
                if (_world is not null) _renderer!.Draw(_world, rc, alpha);
                break;
            case "poison-explosion":
                if (_world is not null && _renderer is not null) _renderer.Draw(_world, rc, 1f);
                DrawTitle(rc, $"포이즌 익스플로전 Lv{_poisonLevel} — 시체 분출·독가스 확산·소멸 / 실제 장판 수명");
                break;
            case "fire-cast":
                if (_world is not null && _renderer is not null) _renderer.Draw(_world, rc, 1f);
                DrawTitle(rc, $"불 시전 — {_floorSpell?.Name} / {(_floorCancelled ? "시전 취소·잔불 소멸" : "발밑 점화·소멸·시전 뒤 이동")} / 8방향");
                break;
            case "hydra":
                if (_world is not null && _renderer is not null) _renderer.Draw(_world, rc, 1f);
                DrawTitle(rc, $"하이드라 Lv{_hydraLevel} — 불정령 / 대기·발사·소멸·8방향");
                break;
            case "inferno":
                if (_world is not null && _renderer is not null) _renderer.Draw(_world, rc, 1f);
                DrawTitle(rc, $"인페르노 Lv{_infernoLevel} — 푸른 가스불 → 주황 화염 → 소멸 / 실제 stream 패턴·8방향");
                break;
            case "fire-wall":
                if (_world is not null && _renderer is not null) _renderer.Draw(_world, rc, 1f);
                DrawTitle(rc, $"파이어월 Lv{_wallLevel} — 생성·흐르는 불길·소멸 / 가로·대각·세로 (실제 장판 수·반경·지속)");
                break;
            case "meteor":
                if (_world is not null && _renderer is not null) _renderer.Draw(_world, rc, 1f);
                DrawTitle(rc, "메테오 — 시전·예고·낙하·충돌·잔불 / 6초 반복 (실제 시간·반경 정의)");
                break;
            case "fire-spells":
                if (_world is not null && _renderer is not null)
                {
                    _renderer.Draw(_world, rc, 1f);
                    DrawTitle(rc, $"불 주문 재질 — {(_fireCycle % 2 == 0 ? "파이어볼트 리마스터" : "인페르노 연속 분사")} / 시전·비행·8방향");
                }
                break;
            case "hero-staff":
                if (_world is not null && _renderer is not null)
                {
                    _renderer.Draw(_world, rc, 1f);
                    DrawTitle(rc, $"지팡이 외형 {HeroLook.Key(_world.Hero.Equipment, _world.Defs)} — 대기·걷기·시전 / 8방향·갑옷 3종");
                }
                break;
            case "minimap":
                rc.Device.Clear(new Color(20, 16, 14));
                _ui.Begin(rc);
                MinimapIconArt.Preview(_ui, rc);
                _ui.End();
                break;
            case "lantern-buff":
                if (_world is not null && _renderer is not null)
                {
                    _renderer.Draw(_world, rc, 1f);
                    _ui.Begin(rc);
                    _lanternHud?.Draw(_ui, rc, null, tips: false);
                    Ui.Centered(_ui, "등불의 축복과 저주  ·  발동과 잔불", Theme.Width / 2, 12f, Theme.SmallText, Theme.TextDim);
                    _ui.End();
                }
                break;
            case "loading":
                rc.Device.Clear(Color.Black);
                _ui.Begin(rc);
                LoadingArt.Draw(_ui, _app, Math.Clamp((_now / 60f % 8f - 1f) / 6f, 0f, 1f), _now / 60d);
                _ui.End();
                break;
            case "sprites": DrawSprites(rc); break;
            case "enemies": DrawEnemies(rc); break;
            case "monsters": DrawEnemies(rc); break;
            case "bosses": DrawEnemies(rc); break;
            case "hero": DrawHero(rc); break;
            case "effects": DrawEffects(rc, blend: false); break;
            case "blend": DrawEffects(rc, blend: true); break;
            case "tiles": DrawTiles(rc); break;
            case "loot":
                if (_world is not null && _renderer is not null) _renderer.Draw(_world, rc, 1f);
                DrawTitle(rc, "전리품 — 위: 낙하 반복 / 아래: 놓인 모습 (마법서·물약 셋·보급 상자·쏟아진 내용물·금화 세 단계·엘릭서) / 주인공 양옆: 정예 상자(강화 1회·3회 — 안쪽이 낙하)");
                break;
            case "fog":
                if (_world is not null && _renderer is not null) _renderer.Draw(_world, rc, 1f);
                DrawTitle(rc, $"fog 장면 {_scene + 1}/6 — {FogSceneName(_scene)}{(_app.Options.Reveal ? " (reveal)" : "")}");
                break;
            case "cast-lightning":
                if (_world is not null && _renderer is not null) _renderer.Draw(_world, rc, 1f);
                DrawTitle(rc, $"전기 시전 — {_lightningSpell?.Name} / 주변→발→상승·발사 섬광·8방향");
                break;
        }
    }

    /// <summary><c>--preview fog</c> 캡처의 <c>_light.png</c>(셰이더 빛이면 <c>WorldRT</c> 크기, 아니면 480×270 — 7.7 ④ 뒤 <c>LightRT</c>). 캡처 담당(WP7)이 캡처 파일 이름 옆에 쓴다.</summary>
    public bool SaveLightPng(string path)
    {
        if (_renderer?.LightTarget is not { } light) return false;
        using var stream = File.Create(path);
        light.SaveAsPng(stream, light.Width, light.Height);
        return true;
    }

    private ArtServices Art => _app.Art as ArtServices ?? throw new InvalidOperationException("그림 서비스가 없다");

    // ── 그림 행 ─────────────────────────────────────────────────

    private void DrawSprites(RenderContext rc)
    {
        var sprites = _app.Defs.Sprites.All;
        var perPage = (int)((540f - Top) / RowHeight);
        var total = 1 + Math.Max(1, (sprites.Count + perPage - 1) / perPage);
        var page = (int)(_now / PageTicks % total);
        if (page == 0)
        {
            DrawShowcase(rc, total);
            return;
        }
        DrawRows(rc, "sprites", sprites.Count, (batch, row, y) =>
        {
            var s = sprites[row];
            DrawSpriteRow(batch, s, "", Rgb.White, 1f, y, s.Directions, frameTime: 0.08f);
            return $"{s.Id}  {s.Frame.X}×{s.Frame.Y} d{s.Directions} f{s.Frames}";
        }, page - 1, (page, total));
    }

    private void DrawEnemies(RenderContext rc)
    {
        var monsters = _target == "monsters";
        var bosses = _target == "bosses";
        var animated = monsters || bosses;
        IReadOnlyList<EnemyDef> enemies = bosses
            ? _app.Defs.Enemies.All.Where(e => e.Id is "skeleton_king" or "rotfeast" or "blackash").ToArray()
            : monsters
                ? _app.Defs.Enemies.All.Where(e => e.Id is "skeleton" or "skeleton_guard" or "burning_dead" or "zombie" or "ghoul" or "skeleton_archer" or "skeleton_captain" or "mourning_bride" or "rot_larva").ToArray()
                : _app.Defs.Enemies.All;
        var perPage = (int)((540f - Top) / RowHeight);
        var pages = Math.Max(1, (enemies.Count + perPage - 1) / perPage);
        var action = animated ? (int)(_now / (PageTicks * pages) % 5) : 0;
        string[] actions = ["걷기", "공격", "죽기", "대기", "특수"];
        DrawRows(rc, bosses ? "보스 — " + actions[action] : monsters ? "일반 몬스터 — " + actions[action] : "enemies", enemies.Count, (batch, row, y) =>
        {
            var e = enemies[row];
            var set = e.Sprites.Def;
            var clip = action switch { 1 => set.Clips.Attack, 2 => set.Clips.Die, 3 => set.Clips.Idle, 4 => set.Clips.Special, _ => set.Clips.Walk };
            clip ??= set.Clips.Idle;
            if (clip is null) return e.Id;
            var sprite = clip.Sprite.Def;
            var scale = e.Scale * (animated ? MathF.Min(1f, 66f / MathF.Max(1f, set.BodyHeight * e.Scale)) : CellScale(sprite));
            var cells = DrawSpriteRow(batch, sprite, e.Variant, e.Tint, scale, y, sprite.Directions, clip.FrameTime ?? set.FrameTime);
            // 몸 높이 선: 발에서 body_height × 크기 위
            var top = y + RowFoot - set.BodyHeight * scale;
            batch.Draw(Prim(rc).Pixel, new Rectangle((int)LabelWidth, (int)top, (int)(cells * CellWidth(sprite.Directions)), 1), new Rgb(80, 200, 255).ToXna(0.6f));
            return $"{e.Id}  {set.Id}{(e.Variant.Length > 0 ? "@" + e.Variant : "")} ×{e.Scale:0.##} h{set.BodyHeight:0}";
        });
    }

    private void DrawHero(RenderContext rc)
    {
        var hero = _app.Defs.HeroClasses.All.FirstOrDefault();
        if (hero is null) { DrawTitle(rc, "주인공 정의가 없다"); return; }
        string[] order = ["ln", "lu", "lt", "mn", "mu", "mt", "hn", "hu", "ht"];
        var keys = order.Where(hero.Looks.ContainsKey).ToArray();
        var perPage = (int)((540f - Top) / RowHeight);
        var pages = Math.Max(1, (keys.Length + perPage - 1) / perPage);
        var page = (int)(_now / PageTicks % pages);
        var action = (int)(_now / (PageTicks * pages) % 4);
        string[] names = ["대기", "걷기", "시전", "사망"];
        DrawRows(rc, "주인공 — " + names[action], keys.Length, (batch, row, y) =>
        {
            var key = keys[row];
            var set = hero.Looks[key].Def;
            var clip = action switch { 1 => set.Clips.Walk, 2 => set.Clips.CastMagic, 3 => set.Clips.Die, _ => set.Clips.Idle };
            if (clip is null) return key;
            var sprite = clip.Sprite.Def;
            var scale = MathF.Min(1f, 66f / MathF.Max(1f, set.BodyHeight));
            var cells = DrawSpriteRow(batch, sprite, "", Rgb.White, scale, y, sprite.Directions, clip.FrameTime ?? set.FrameTime);
            var top = y + RowFoot - set.BodyHeight * scale;
            batch.Draw(Prim(rc).Pixel, new Rectangle((int)LabelWidth, (int)top, (int)(cells * CellWidth(sprite.Directions)), 1), new Rgb(80, 200, 255).ToXna(0.6f));
            var armor = key[0] switch { 'm' => "가죽 갑옷", 'h' => "판금 갑옷", _ => "천 로브" };
            var held = key[1] switch { 'u' => "방패", 't' => "지팡이", _ => "맨손" };
            return $"{key} {armor}·{held}";
        }, rowPage: page);
    }

    private const float LabelWidth = 150f, RowHeight = 84f, RowFoot = 72f, Top = 28f;

    private static float CellWidth(int dirs) => Math.Min(88f, (960f - LabelWidth - 8f) / (Math.Min(dirs, 16) + 1));

    private static float CellScale(SpriteDef s) => Math.Min(1f, Math.Min(80f / Math.Max(1, s.Frame.Y), 88f / Math.Max(1, s.Frame.X)));

    /// <summary>한 행: 방향마다 고정 칸 + 도는 칸. 칸 수를 돌려준다.</summary>
    private int DrawSpriteRow(SpriteBatch batch, SpriteDef sprite, string variant, Rgb tint, float scale, float y, int dirs, float frameTime)
    {
        if (!Art.TryGetSprite(sprite, variant, out _)) return 0;
        var shown = Math.Min(dirs, 16);
        var cw = CellWidth(dirs);
        var frame1 = 1 + (int)(_now * World.Dt / Math.Max(0.01f, frameTime)) % Math.Max(1, sprite.Frames);
        for (var i = 0; i <= shown; i++)
        {
            var dir = i < shown ? i * dirs / shown : (int)(_now / 30 % dirs);
            var foot = new XnaVector2(LabelWidth + cw * (i + 0.5f), y + RowFoot);
            Art.DrawFrame(batch, sprite, variant, dir, frame1, foot, scale, tint.ToXna());
            Cross(batch, foot);
        }
        return shown + 1;
    }

    private Texture2D? _pixel;

    private void Cross(SpriteBatch batch, XnaVector2 foot)
    {
        if (_pixel is null) return;
        var c = new Rgb(255, 60, 60).ToXna(0.9f);
        batch.Draw(_pixel, new Rectangle((int)foot.X - 4, (int)foot.Y, 9, 1), c);
        batch.Draw(_pixel, new Rectangle((int)foot.X, (int)foot.Y - 4, 1, 9), c);
    }

    /// <param name="rowPage">행 쪽을 정해 줌(첫 쪽이 견본인 <c>sprites</c>) — 없으면 앱 시각으로 돈다. <paramref name="shown"/> = 제목에 보일 (쪽, 전체).</param>
    private void DrawRows(RenderContext rc, string title, int count, Func<SpriteBatch, int, float, string> row, int? rowPage = null, (int Page, int Total)? shown = null)
    {
        var perPage = (int)((540f - Top) / RowHeight);
        var pages = Math.Max(1, (count + perPage - 1) / perPage);
        var page = rowPage ?? (int)(_now / PageTicks % pages);
        var labels = new List<(float Y, string Text)>();
        _pixel = Prim(rc).Pixel;
        rc.Batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, null, null, null, VirtualToPresent(rc));
        for (var i = 0; i < perPage; i++)
        {
            var index = page * perPage + i;
            if (index >= count) break;
            var y = Top + i * RowHeight;
            labels.Add((y, row(rc.Batch, index, y)));
        }
        rc.Batch.End();
        _ui.Begin(rc);
        var (sp, st) = shown ?? (page + 1, pages);
        _ui.Text($"--preview {title}  {sp}/{st}  ({count})", new Vector2(8, 6), 14f, Rgb.White);
        foreach (var (y, text) in labels) _ui.Text(text, new Vector2(8, y + RowFoot - 14), 11f, new Rgb(220, 220, 220));
        if (count == 0) _ui.Text("정의가 없다", new Vector2(8, 40), 14f, new Rgb(255, 120, 120));
        _ui.End();
    }

    // ── sprites 첫 쪽: 단계 2 견본(wp5) ─────────────────────────────

    private World? _showWorld;

    /// <summary>
    /// 단계 2 견본 한 화면(설계서 9 <c>--preview sprites</c>, 13장 WP5 단계 2 기록 — 캡처 판정용): ① 겉모습 아홉 벌(서기, 남쪽) ② 바닥 아이템 — 작은 영혼석(마름모)·영혼석·큰 영혼석(돌 + 색)·
    /// 금화·체력 물약·회복 물약·책(놓인 모습)과 보석 빛 ③ 상인 셋(서기 반복)·보급 상자(담김·비움)·마법서 ④ 둘레 아이콘 견본(합성 <c>Pickup</c> — 보급 상자·쏟아진 물약과 금화·물약 칸 가득·마법서·정예 상자).
    /// 칸마다 발 기준점 십자. 원작 그림이 없으면 그 칸은 대체 그림(획득물 <c>draw</c>)이나 빈 칸.
    /// </summary>
    private void DrawShowcase(RenderContext rc, int pages)
    {
        var defs = _app.Defs;
        var prim = Prim(rc);
        _pixel = prim.Pixel;
        var w = _showWorld ??= new World(defs, _app.Options.Seed, null, HeroClass());
        var labels = new List<(Vector2 Pos, string Text)>();
        var glows = new List<(Vector2 Pos, Rgb Color, float Half, float Alpha)>();
        var lifts = new List<(SpriteDef Sprite, int Frame, XnaVector2 Foot, Rgb Tint)>();
        var batch = rc.Batch;
        batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, null, null, null, VirtualToPresent(rc));

        // ① 겉모습 아홉 벌
        var hero = HeroClass();
        const float y1 = 130f;
        if (hero is not null)
        {
            var keys = hero.Looks.Count > 0 ? hero.Looks.Keys.ToList() : [hero.Look];
            for (var i = 0; i < keys.Count; i++)
            {
                var set = HeroLookArt.Pick(hero, keys[i], s => s.Clips.Idle?.Sprite.Def is { } sp && Art.TryGetSprite(sp, "", out _));
                var foot = new XnaVector2(60f + i * 100f, y1);
                if (set.Clips.Idle?.Sprite.Def is { } idle)
                {
                    var frame = 1 + (int)(_now * World.Dt / (set.Clips.Idle.FrameTime ?? set.FrameTime)) % Math.Max(1, idle.Frames);
                    Art.DrawFrame(batch, idle, "", 0, frame, foot, 1f, Color.White);
                }
                Cross(batch, foot);
                labels.Add((new Vector2(foot.X - 30f, y1 + 4f), $"{keys[i]} → {set.Id}"));
            }
        }

        // ② 바닥 아이템(놓인 모습)과 보석
        const float y2 = 250f;
        string[] items = ["gem_blue", "gem_green", "gem_red", "gold", "healing_potion", "rejuv_potion", "pk_book"];
        for (var i = 0; i < items.Length; i++)
        {
            if (!defs.Pickups.TryGet(items[i], out var p)) continue;
            var foot = new Vector2(70f + i * 120f, y2);
            var floorDrawn = false;
            if (p.Floor is { } floor && floor.Sprite.Def is var fs && Art.TryGetSprite(fs, "", out _))
            {
                Art.DrawFrame(batch, fs, "", 0, PickupArt.FloorFrame(floor, fs.Frames, 999f), foot.ToXna(), floor.Scale ?? 1f, (floor.Tint ?? Rgb.White).ToXna());
                if (p.Kind == PickupKind.Xp && floor.Tint is { } lift) lifts.Add((fs, PickupArt.FloorFrame(floor, fs.Frames, 999f), foot.ToXna(), lift));
                floorDrawn = true;
            }
            else if (p.Draw.Sprite?.Def is { } ds)
                Art.DrawFrame(batch, ds, "", 0, p.Draw.Frame ?? ds.Frames, foot.ToXna(), p.Draw.Scale, (p.Draw.Tint ?? Rgb.White).ToXna());
            else
            {
                var size = p.Draw.Size is { } sz ? new Vector2(sz.X, sz.Y) : new Vector2(10, 14);
                BatchX.Blit(batch, prim.Diamond, new RectF(foot.X - size.X * 0.5f, foot.Y - size.Y, foot.X + size.X * 0.5f, foot.Y),
                            new Rectangle(0, 0, prim.Diamond.Width, prim.Diamond.Height), (p.Draw.Color ?? Rgb.White).ToXna());
            }
            var k = PickupArt.GlowScale(p, floorDrawn);
            if (k > 0f && p.Draw.Color is { } gc)
            {
                var size = p.Draw.Size is { } sz2 ? MathF.Max(sz2.X, sz2.Y) : 14f;
                glows.Add((foot - new Vector2(0f, size * 0.5f), gc, size * 1.6f * MathF.Sqrt(k), 0.8f * k));
            }
            Cross(batch, foot.ToXna());
            labels.Add((new Vector2(foot.X - 40f, y2 + 4f), $"{p.Id}{(floorDrawn ? "" : " (대체)")}"));
        }

        // ③ 상인 셋·보급 상자 담김/비움·마법서
        const float y3 = 385f;
        var x = 70f;
        foreach (var m in defs.Merchants.All)
        {
            var foot = new XnaVector2(x, y3);
            if (m.Sprite?.Def.Clips.Idle?.Sprite.Def is { } idle)
                Art.DrawFrame(batch, idle, "", 0, 1 + (int)(_now * World.Dt / WorldRenderer.MerchantFrameTime) % Math.Max(1, idle.Frames), foot, 1f, Color.White);
            Cross(batch, foot);
            labels.Add((new Vector2(x - 30f, y3 + 4f), $"{m.Name} {m.Sprite?.Id}"));
            x += 110f;
        }
        foreach (var (id, opened, text) in new[] { ("obj_chest", false, "보급 상자"), ("obj_chest", true, "보급 상자(비움)"), ("obj_tome", false, "마법서") })
        {
            var foot = new XnaVector2(x, y3);
            if (defs.Pickups.TryGet(id, out var p) && PickupArt.Floor(p, 0, opened) is { } floor && floor.Sprite.Def is var fs && Art.TryGetSprite(fs, "", out _))
                Art.DrawFrame(batch, fs, "", 0, PickupArt.FloorFrame(floor, fs.Frames, 999f), foot, 1f, Color.White);
            Cross(batch, foot);
            labels.Add((new Vector2(x - 30f, y3 + 4f), text));
            x += 110f;
        }
        batch.End();

        if (glows.Count > 0 || lifts.Count > 0)
        {
            batch.Begin(SpriteSortMode.Deferred, BlendState.Additive, SamplerState.LinearClamp, null, null, null, VirtualToPresent(rc));
            foreach (var (pos, color, half, alpha) in glows)
                BatchX.Centered(batch, prim.Light, pos, new Vector2(half * 2f), color.ToXna(alpha));
            foreach (var (sprite, frame, foot, tint) in lifts) Art.DrawFrame(batch, sprite, "", 0, frame, foot, 1f, tint.ToXna(WorldRenderer.GemLift));
            batch.End();
        }

        // ④ 둘레 아이콘 견본(합성 획득물 — 무기 칸 0 = 파이어볼트 Lv3)
        _ui.Begin(rc);
        _ui.Text($"--preview sprites  1/{pages}  단계 2 견본 — 겉모습 아홉 벌 · 바닥 아이템·보석 · 상인·물체 · 둘레 아이콘", new Vector2(8, 6), 13f, Rgb.White);
        foreach (var (pos, text) in labels) _ui.Text(text, pos, 10f, new Rgb(220, 220, 220));
        if (defs.Weapons.TryGet("firebolt", out var firebolt) && w.Hero.Weapons[0].IsEmpty) w.Hero.Weapons[0] = new WeaponSlot { Def = firebolt, Level = 3, MaxedAtTick = -1 };
        var samples = new List<(Pickup P, string Text, bool Full)>();
        Pickup Make(string id, RewardDef? reward, RewardPickupStage stage, int chosen, int value)
        {
            var p = new Pickup();
            p.Reset();
            p.Def = defs.Pickups.Get(id);
            p.Reward = reward;
            p.RewardStage = stage;
            p.RewardChosen = chosen;
            p.Value = value;
            return p;
        }
        if (defs.Rewards.TryGet("reward_chest", out var chest))
        {
            Pickup Filled(string id, RewardPickupStage stage, int gold, params PickupKind[] potions)
            {
                var p = Make(id, chest, stage, -1, gold);
                p.Potions = potions;
                return p;
            }
            samples.Add((Filled(chest.Object!.Id, RewardPickupStage.Closed, 67, PickupKind.PotionStack), "보급 상자", false));
            if (chest.Drop is { } drop)
            {
                samples.Add((Filled(drop.Id, RewardPickupStage.Dropped, 130, PickupKind.PotionStack, PickupKind.ManaPotionStack), "쏟아진 물약·금화(두 배)", false));
                samples.Add((Filled(drop.Id, RewardPickupStage.Dropped, 67, PickupKind.PotionStack), "쏟아진 것 — 물약 칸 가득", true));
            }
        }
        if (defs.Rewards.TryGet("reward_tome", out var tome)) samples.Add((Make(tome.Object!.Id, tome, RewardPickupStage.Closed, -1, 0), "마법서", false));
        if (defs.Pickups.All.FirstOrDefault(p => p.Kind == PickupKind.Chest) is { } elite)
        {
            samples.Add((Make(elite.Id, null, RewardPickupStage.Closed, -1, 1), "정예 상자", false));
            samples.Add((Make(elite.Id, null, RewardPickupStage.Closed, -1, 3), "보스 상자", false));
        }
        for (var i = 0; i < samples.Count; i++)
        {
            var (p, text, full) = samples[i];
            w.Hero.Potions = w.Hero.ManaPotions = full ? HeroPotions.Capacity(w) : 0;
            var anchor = new Vector2((i + 0.5f) * Theme.Width / samples.Count, 500f - RewardOsd.ArcLift);
            RewardIcons.Osd(_ui, _app, RewardOsd.Icons(p, w), anchor, (int)_now, labels: true, 1f);
            var m = _ui.MeasureText(text, 11f);
            _ui.Text(text, new Vector2(anchor.X - m.X * 0.5f, 512f), 11f, new Rgb(255, 210, 120));
        }
        w.Hero.Potions = w.Hero.ManaPotions = 0;
        _ui.End();
    }

    // ── 이펙트·혼합 ───────────────────────────────────────────────

    private void DrawEffects(RenderContext rc, bool blend)
    {
        var effects = _app.Defs.Effects.All.Where(e => e.Sprite is not null).ToList();
        var projectiles = blend ? _app.Defs.Projectiles.All : [];
        var count = effects.Count + projectiles.Count;
        const int cols = 6, rowsPerPage = 4;
        var perPage = blend ? rowsPerPage * (cols / 2) : rowsPerPage * cols;
        var pages = Math.Max(1, (count + perPage - 1) / perPage);
        var page = (int)(_now / PageTicks % pages);
        var cw = 960f / cols;
        var ch = (540f - Top) / rowsPerPage;
        var labels = new List<(Vector2 Pos, string Text)>();
        var additive = new List<(EffectDef? Fx, ProjectileDef? Pj, Vector2 Pos)>();
        rc.Batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, null, null, null, VirtualToPresent(rc));
        for (var i = 0; i < perPage; i++)
        {
            var index = page * perPage + i;
            if (index >= count) break;
            var slot = blend ? i * 2 : i;
            var pos = new Vector2(cw * (slot % cols + 0.5f), Top + ch * (slot / cols) + ch * 0.6f);
            var fx = index < effects.Count ? effects[index] : null;
            var pj = fx is null ? projectiles[index - effects.Count] : null;
            DrawOne(rc.Batch, fx, pj, pos);
            labels.Add((pos + new Vector2(-cw * 0.45f, ch * 0.32f), fx?.Id ?? pj!.Id));
            if (blend)
            {
                var right = pos + new Vector2(cw, 0);
                additive.Add((fx, pj, right));
                labels.Add((right + new Vector2(-cw * 0.45f, ch * 0.32f), "가산"));
            }
        }
        rc.Batch.End();
        if (additive.Count > 0)
        {
            rc.Batch.Begin(SpriteSortMode.Deferred, BlendState.Additive, SamplerState.PointClamp, null, null, null, VirtualToPresent(rc));
            foreach (var (fx, pj, pos) in additive) DrawOne(rc.Batch, fx, pj, pos);
            rc.Batch.End();
        }
        _ui.Begin(rc);
        _ui.Text($"--preview {(blend ? "blend" : "effects")}  {page + 1}/{pages}  ({count})", new Vector2(8, 6), 14f, Rgb.White);
        foreach (var (p, text) in labels) _ui.Text(text, p, 11f, new Rgb(220, 220, 220));
        _ui.End();
    }

    private void DrawOne(SpriteBatch batch, EffectDef? fx, ProjectileDef? pj, Vector2 pos)
    {
        var t = _now * World.Dt;
        if (fx is not null)
        {
            var length = EffectPlayback.IntroLength(fx) + EffectPlayback.CycleLength(fx) * (fx.Loop ? 3f : 1f) + 0.3f;
            var sample = EffectPlayback.Sample(fx, t % length);
            if (sample.Done) return;
            var sprite = sample.Intro ? fx.Intro!.Sprite.Def : fx.Sprite!.Def;
            var scale = Math.Min(fx.Scale ?? 1f, 80f / Math.Max(1, sprite.Frame.Y));
            Art.DrawFrame(batch, sprite, "", 0, sample.Frame1, pos.ToXna(), scale, fx.Tint.ToXna(fx.Alpha));
        }
        else if (pj?.Sprite?.Def is { } sprite)
        {
            var dir = (int)(_now / 20 % Math.Max(1, sprite.Directions));
            var frame1 = 1 + (int)(t / 0.05f) % Math.Max(1, sprite.Frames);
            Art.DrawFrame(batch, sprite, "", dir, frame1, pos.ToXna(), pj.Scale, pj.Tint.ToXna());
        }
    }

    // ── 타일 ──────────────────────────────────────────────────

    private void DrawTiles(RenderContext rc)
    {
        if (_world is not { Arena: { } grid } w)
        {
            DrawTitle(rc, "--preview tiles: 맵이 없다(--map·--stage·액트 보스 맵)");
            return;
        }
        var g = rc as GameRenderContext ?? throw new InvalidOperationException("RenderServices.CreateContext 의 맥락이 아니다");
        var box = grid.Iso.BoxSize;
        var bw = (int)box.X;
        var bh = (int)box.Y;
        if (_mapRT is null)
        {
            _arena = new ArenaRenderer(grid, Art.LoadMapArt(w.Map!, flat: true));
            var k = Math.Min(1f, 4096f / Math.Max(bw, bh));
            _mapRT = new RenderTarget2D(rc.Device, (int)(bw * k), (int)(bh * k), false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
            var whole = new RectF(0, 0, bw, bh);
            rc.Device.SetRenderTarget(_mapRT);
            rc.Device.Clear(Color.Black);
            var batch = rc.Batch;
            var m = Matrix.CreateScale(k);
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, null, null, m);
            _arena.Prepare(whole);
            _arena.DrawFloor(batch, whole, g.Primitives);
            _arena.DrawGroup(batch, WallGroup.Back, g.Primitives);
            var items = new List<DrawItem>();
            _arena.CollectLayer4(whole, items);
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(items).Sort(DrawItem.Comparer.Compare);
            foreach (var it in items) _arena.DrawItem(batch, it.Index, g.Primitives, 1f);
            _arena.DrawGroup(batch, WallGroup.Front, g.Primitives);
            DebugNavOverlay.Draw(batch, g.Primitives, w, ["tiles", "entries"], whole, w.Hero.Pos, 0);
            batch.End();
            g.RestorePresent();
        }
        var lb = g.Letterbox;
        var fit = Math.Min(lb.Width / (float)_mapRT.Width, (lb.Height - 24f) / _mapRT.Height);
        var dw = (int)(_mapRT.Width * fit);
        var dh = (int)(_mapRT.Height * fit);
        var ox = lb.X + (lb.Width - dw) / 2;
        var oy = lb.Y + 24 + (lb.Height - 24 - dh) / 2;
        rc.Batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.LinearClamp);
        rc.Batch.Draw(_mapRT, new Rectangle(ox, oy, dw, dh), Color.White);
        rc.Batch.End();
        // 문 봉인 창살(v0.9.4 V13, 단계 2 wp5): 2.5초 주기로 닫힘 1초 → 0.6초 동안 내려감 → 열림. 맵 그림 위에 겹쳐 그린다(정렬 없음 — 문 틈은 둘레라 가릴 것이 앞 턱뿐)
        // 포탈 문(2026-11-15 — 벽 틈 없는 문)은 판 안처럼 창살·문을 그리지 않는다(WorldRenderer.CollectGrates 의 IsPortalGate 와 같은 규칙).
        // 2026-11-18 사용자 지적 "문 자리 창살 두 줄": 포탈 문의 나가는 자리는 진입점 둘레 3×3 칸이라 메가 2×2 에 걸쳐 창살이 두 줄로 섰다(미리보기에만)
        var grateState = "";
        var sealGates = w.Gates.Values.Where(gate => !GateZones.IsPortal(w.Map!, grid.Tileset, gate.Side)).ToList();
        _tileGrates ??= GateGrateArt.Build(w, Art, _app.Defs.Maps.All.SelectMany(m => m.Mirrored is { } mm ? new[] { m, mm } : [m]));
        _tileDoors ??= GateDoorArt.Build(w.Map!, Art);
        if (sealGates.Count == 0) grateState = "  포탈 문(창살 없음)";
        else if (_tileDoors is { } doors)
        {
            // 나무 문(2026-11-13 — 게임과 같이 맵 그림에 있으면 창살 대신): 2.5초 주기로 닫힘 1초 → 열림
            var open = _now % 150 >= 60;
            grateState = open ? "  문 열림" : "  문 닫힘";
            var placed = new List<GateGrateArt.Placed>();
            foreach (var gate in sealGates) doors.Place(gate, grid.Iso, open, placed);
            var scale = _mapRT.Width / (float)bw * fit;
            rc.Batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, null, null,
                           Matrix.CreateScale(scale) * Matrix.CreateTranslation(ox, oy, 0f));
            foreach (var p in placed) BatchX.Blit(rc.Batch, p.Page, p.Dest, p.Src, Color.White);
            rc.Batch.End();
        }
        else if (_tileGrates is { } grates)
        {
            var cycle = (int)(_now % 150);
            var sink = Math.Clamp((cycle - 60) / (float)GateGrates.OpenTicks, 0f, 1f);
            grateState = sink <= 0f ? "  창살 닫힘" : sink >= 1f ? "  창살 열림" : string.Create(CultureInfo.InvariantCulture, $"  창살 내려감 {sink:0.00}");
            var placed = new List<GateGrateArt.Placed>();
            foreach (var gate in sealGates) grates.Place(gate, grid.Iso, sink, placed);
            var scale = _mapRT.Width / (float)bw * fit;
            rc.Batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, null, null,
                           Matrix.CreateScale(scale) * Matrix.CreateTranslation(ox, oy, 0f));
            foreach (var p in placed) BatchX.Blit(rc.Batch, p.Page, p.Dest, p.Src, Color.White);
            rc.Batch.End();
        }
        else grateState = "  창살 그림 없음(코드 봉인)";
        DrawTitle(rc, string.Create(CultureInfo.InvariantCulture,
            $"--preview tiles  {w.Map!.Id}  {bw}×{bh}  {(_arena?.Art is null ? "코드 그림(자원 없음)" : "arena.json")}  걷기=빨강 투사체=파랑 시야=노랑{grateState}"));
    }

    private void DrawTitle(RenderContext rc, string text)
    {
        _ui.Begin(rc);
        _ui.Text(text, new Vector2(8, 4), 13f, Rgb.White);
        _ui.End();
    }

    // ── 맵·월드 ───────────────────────────────────────────────

    private World? CreateWorld()
    {
        var defs = _app.Defs;
        var stage = _app.Options.StageId is { } sid && defs.Stages.TryGet(sid, out var st) ? st : RootAct(defs);
        MapDef? map = null;
        if (_app.Options.Map is { } mapId)
        {
            var mirror = mapId.EndsWith("@m", StringComparison.Ordinal);
            if (defs.Maps.TryGet(mirror ? mapId[..^2] : mapId, out var m)) map = mirror ? m.Mirrored : m;
            if (map is null) { _app.Log.Error($"PREVIEW --map {mapId}: 없는 맵(또는 거울판이 없는 맵)"); return null; }
        }
        map ??= stage?.RoomMaps.Boss?.Def ?? (stage?.RoomMaps.Normal.Count > 0 ? stage.RoomMaps.Normal[0].Def : null) ?? (defs.Maps.Count > 0 ? defs.Maps[0] : null);
        if (map is null) return null;
        var pool = new RoomMapPoolDef { Boss = DefRef<MapDef>.To(map) };
        var previewStage = stage is null ? new StageDef { Id = "preview", RoomMaps = pool } : stage with { RoomMaps = pool };
        var world = new World(defs, _app.Options.Seed, previewStage, HeroClass());
        world.Presentation.Enabled = true;
        _begin.Tick(world);
        return world;
    }

    private HeroClassDef? HeroClass()
    {
        var defs = _app.Defs;
        if (_app.Options.HeroClass is { } id && defs.HeroClasses.TryGet(id, out var h)) return h;
        return defs.Rules.Hero?.Class.Def;
    }

    /// <summary>뿌리 액트 = 다른 액트의 <c>next_act</c> 가 가리키지 않는 첫 액트(정의 순).</summary>
    private static StageDef? RootAct(GameDefs defs)
    {
        var targets = new HashSet<string>(StringComparer.Ordinal);
        foreach (var s in defs.Stages.All) if (s.NextAct is { } n) targets.Add(n.Id);
        foreach (var s in defs.Stages.All) if (!targets.Contains(s.Id)) return s;
        return defs.Stages.Count > 0 ? defs.Stages[0] : null;
    }

    /// <summary>시뮬레이션·줍기 없이 실제 월드 렌더로 낙하와 놓인 아이템을 함께 확인한다.</summary>
    private static void SetupLoot(World w)
    {
        const PickupKind heal = PickupKind.PotionStack, mana = PickupKind.ManaPotionStack, rejuv = PickupKind.RejuvPotionStack;
        (string Id, int Value, PickupKind[]? Potions)[] items =
            [("obj_tome", 0, null), ("healing_potion", 0, null), ("mana_potion", 0, null), ("rejuv_potion", 0, null), ("obj_chest", 50, [heal]), ("obj_chest", 80, [rejuv]), ("obj_chest", 130, [heal, mana]),
             ("pk_supply", 50, [mana]), ("pk_supply", 130, [heal, mana]), ("gold", 5, null), ("gold", 20, null), ("gold", 60, null), ("obj_elixir", 0, null)];
        var center = w.Hero.Pos;
        w.Enemies.Clear();
        w.Pickups.Clear();
        for (var row = 0; row < 2; row++)
        {
            for (var col = 0; col < items.Length; col++)
            {
                var p = w.Pickups.Add();
                p.Def = w.Defs.Pickups.Get(items[col].Id);
                p.Pos = p.PrevPos = center + new Vector2((col - (items.Length - 1) * 0.5f) * 42f + (row - 0.5f) * 24f, 40f + row * 45f);
                p.Age = row * 2;
                p.Value = items[col].Value;
                p.Potions = items[col].Potions;
            }
            foreach (var (uses, side) in new[] { (1, -1f), (3, 1f) })   // 정예 상자(강화 1회·3회)는 주인공 양옆
            {
                var p = w.Pickups.Add();
                p.Def = w.Defs.Pickups.Get("elite_chest");
                p.Pos = p.PrevPos = center + new Vector2(side * (75f + row * 60f), -18f);
                p.Value = uses;
            }
        }
    }

    private readonly HeroControlSystem _mobility = new();
    private readonly HeroMovementAudio _movementAudio = new();

    /// <summary>teleport는 기존 달리기·회피 검수용, teleport-spell은 주문 이동과 전류 검수용이다.</summary>
    private void TickTeleport(World w)
    {
        w.Tick = (int)_now;
        _begin.Tick(w);
        var spell = _target == "teleport-spell" ? w.Defs.Weapons.Get("teleport") : null;
        const int walkStart = 3, runStart = 15, dashStart = 58;
        var cycle = (int)(_now / 96);
        var tick = (int)_now - cycle * 96;
        var direction = Vector2.Normalize(FacingMath.FromColumn(cycle % 8, 8));
        if (cycle != _teleportCycle)
        {
            _teleportCycle = cycle;
            w.Enemies.Clear(); w.Projectiles.Clear(); w.Pickups.Clear(); w.Lamps.Clear(); w.LampsPlaced = true;
            _renderer!.Fx.Clear();
            var rules = w.Defs.Rules.Hero!.Blink!;
            var runUp = HeroStats.MoveSpeed(w.Hero) * World.Dt *
                (runStart - walkStart + rules.SprintMultiplier * (dashStart - runStart));
            var distance = spell?.Base["range"] ?? HeroBlink.Distance(w.Hero, rules) + runUp;
            w.Hero.Pos = w.Hero.PrevPos = _teleportOrigin - direction * (distance * 0.5f);
            if (spell is not null)
            {
                w.Hero.Weapons[0] = new WeaponSlot { Def = spell, Level = cycle % 2 == 0 ? 1 : 8 };
                w.Hero.Mana = w.Hero.Stats[StatKey.MaxMana];
            }
            w.Hero.Facing = direction;
            HeroBlink.Fill(w);
            if (cycle % 2 == 1) w.Hero.Stamina *= 0.5f;   // 가벼운 호흡과 거친 호흡을 번갈아 확인한다.
            _movementAudio.Reset();
            w.Hero.SpellCast = 0f; w.Hero.SpellCastSlot = -1; w.Hero.CastAnimSpell = null;
            w.Hero.Anim.Play(ClipKind.Idle, loop: true);
        }
        var before = w.Hero.Pos;
        const int castStart = 36;
        w.Command = tick switch
        {
            castStart when spell is not null => new PlayerCommand(Vector2.Zero, CommandButtons.Spell1),
            _ when spell is not null => default,
            dashStart => new PlayerCommand(direction, CommandButtons.Blink),
            >= runStart and < dashStart => new PlayerCommand(direction, CommandButtons.Sprint),
            >= walkStart and < runStart => new PlayerCommand(direction),
            _ => default,
        };
        _mobility.Tick(w);
        Core.Sim.Movement.LocomotionSystem.MoveHero(w.Hero);
        HeroBlink.FinishMovement(w);
        if (spell is not null && tick == castStart)
        {
            new WeaponsSystem().Tick(w);
            _app.Log.Info($"TELEPORT direction={cycle % 8} from={before} to={w.Hero.Pos} mana={w.Hero.Mana}");
        }
        _app.Audio?.Consume(w.Presentation, w);
        _movementAudio.Tick(w, _app.Audio, _renderer);
        foreach (ref readonly var cue in w.Presentation.Cues.AsSpan())
            if (cue.Kind == CueKind.Blink)
                _app.Log.Info($"DASH direction={cycle % 8} from={before} to={w.Hero.Pos} stamina={w.Hero.Stamina}");
        _renderer!.Fx.Consume(w.Presentation, w.Tick);
        w.Presentation.Clear();
    }

    /// <summary>사용자 저장·전투 없이 실제 월드 렌더로 번개 시전만 반복한다.</summary>
    private void TickLightningBolts(World w)
    {
        w.Tick = (int)_now;
        _begin.Tick(w);
        var time = _now * World.Dt;
        var cycle = (int)(time / 3f);
        var phase = time - cycle * 3f;
        var charged = _target == "charged-bolts";
        var nova = _target == "nova";
        var fireball = _target == "fireball";
        var spell = _boltSpell = w.Defs.Weapons.Get(fireball ? "fireball" : nova ? "nova" : charged ? "charged_bolt" : cycle % 2 == 0 ? "lightning" : "chain_lightning");
        // 같은 방향에서 두 번개 주문의 최고 레벨과 1레벨을 차례로 비교한다.
        var bolts = _target == "lightning-bolts";
        var lowLevel = bolts ? cycle % 4 >= 2 : cycle % 2 == 0;
        var level = lowLevel ? 1 : spell.MaxLevel;
        var column = cycle / (bolts ? 4 : 2) % 8;
        var direction = Vector2.Normalize(FacingMath.FromColumn(column, 8));
        if (cycle != _boltCycle)
        {
            if (charged && _boltCycle >= 0)
                _app.Log.Info($"CHARGED_RESULT level={w.Hero.Weapons[0].Level} hit_requests={w.Damage.Count - _boltDamageStart}");
            if (nova && _boltCycle >= 0)
                _app.Log.Info($"NOVA_RESULT level={w.Hero.Weapons[0].Level} hit_requests={w.Damage.Count - _boltDamageStart}");
            _boltDamageStart = w.Damage.Count;
            _boltCycle = cycle; _boltFired = false;
            w.Projectiles.Clear(); w.Enemies.Clear(); w.Pickups.Clear();
            w.Lamps.Clear(); w.LampsPlaced = true; _renderer!.Fx.Clear();
            w.Hero.Pos = w.Hero.PrevPos = nova ? _boltOrigin : _boltOrigin - direction * 150f;
            w.Hero.Facing = direction;
            var normal = new Vector2(-direction.Y, direction.X);
            var enemyDef = w.Defs.Enemies.TryGet("zombie", out var zombie) ? zombie : PickEnemy(false);
            if (enemyDef is not null)
                for (var i = 0; i < (nova ? 12 : 4); i++)
                {
                    ReadOnlySpan<float> sides = [0f, 65f, -35f, 60f];
                    var enemy = w.Enemies.Add();
                    enemy.Def = enemyDef;
                    enemy.Pos = enemy.PrevPos = w.Hero.Pos + (nova
                        ? Core.Sim.Projectiles.NovaWave.Offset(80f + i / 4 * 70f, i * MathF.Tau / 4 + i / 4 * 0.35f)
                        : direction * (115f + i * 85f) + normal * (cycle % 2 == 0 ? 0f : sides[i]));
                    enemy.Hp = enemy.MaxHp = 100000f;
                    enemy.Radius = enemyDef.Radius ?? enemyDef.Sprites.Def.BaseRadius * enemyDef.Scale;
                    enemy.Life = LifeState.Active; enemy.FinalScale = enemyDef.Scale;
                    enemy.Visual = new EnemyVisual { AlphaMul = 1f };
                    enemy.Facing = -direction; enemy.BodyTop = enemyDef.Sprites.Def.BodyHeight * enemyDef.Scale;
                    enemy.Anim.Play(ClipKind.Idle, loop: true);
                    if (i == 0) w.Hero.TargetId = enemy.Id;
                }
            ((Core.Spatial.SpatialHash)w.Spatial).Rebuild();
            w.Hero.Weapons[0].Def = spell;
            w.Hero.Weapons[0].Level = level;
            w.Hero.Weapons[0].Pattern = default;
        }
        if (!_boltFired && phase >= spell.CastTime)
        {
            var pattern = FirePatterns.Of(spell);
            var stats = WeaponStats.Resolve(spell, level, w.Hero.Stats, pattern);
            _boltFired = pattern.Fire(w, 0, ref w.Hero.Weapons[0], stats);
            w.Presentation.Cue(new CueEvent(w.Tick, CueKind.WeaponFired, w.Hero.Pos, spell));
            _app.Log.Info($"{(fireball ? "FIREBALL_PREVIEW" : "LIGHTNING_BOLT")} spell={spell.Id} level={level} count={stats.Count} fired={_boltFired} direction={column}");
        }
        _boltProjectiles.Tick(w);
        if (fireball)
            foreach (ref readonly var fx in w.Presentation.Effects.AsSpan())
                _app.Log.Info($"FIREBALL_IMPACT tick={fx.Tick} effect={fx.Def.Id} radius={fx.Radius}");
        if (nova && cycle < 2)
            foreach (var p in w.Projectiles.Items)
                if (!p.Removed)
                    _app.Log.Info($"NOVA_WAVE tick={w.Tick} radius={p.NovaRadius.ToString("R", CultureInfo.InvariantCulture)} hits={w.Damage.Count - _boltDamageStart}");
        foreach (ref readonly var trace in w.Presentation.ProjectileTraces.AsSpan())
        {
            if (charged && cycle < 2)
                _app.Log.Info($"CHARGED_TRACE tick={trace.Tick} slot={trace.Id.Slot} x={trace.To.X.ToString("R", CultureInfo.InvariantCulture)} y={trace.To.Y.ToString("R", CultureInfo.InvariantCulture)} end={trace.End}");
            if (trace.Turn || trace.End)
                _app.Log.Info($"LIGHTNING_PATH spell={spell.Id} tick={trace.Tick} turn={trace.Turn} end={trace.End} from={trace.From} to={trace.To}");
        }
        var active = phase < spell.CastTime;
        var set = w.HeroClass?.Sprites.Def;
        var clip = set?.Clips.Get(spell.CastClip);
        var length = clip is null ? .6f : clip.Sprite.Def.Frames * (clip.FrameTime ?? set!.FrameTime);
        w.Hero.SpellCastTotal = spell.CastTime;
        w.Hero.SpellCast = active ? spell.CastTime - phase : 0f;
        w.Hero.SpellCastSlot = active ? 0 : -1;
        w.Hero.CastAnimSpell = spell;
        w.Hero.Anim.Play(active ? spell.CastClip : ClipKind.Idle, loop: !active);
        w.Hero.Anim.Time = active ? phase / spell.CastTime * length : phase - spell.CastTime;
        w.Hero.Anim.Done = false;
        _renderer!.Fx.Consume(w.Presentation, w.Tick);
        w.Presentation.Clear();
    }

    private void SetupCastLightning(World w)
    {
        w.Enemies.Clear();
        w.Pickups.Clear();
        w.Lamps.Clear(); w.LampsPlaced = true;
        if (w.Arena is { } grid)
            w.Hero.Pos = w.Hero.PrevPos = grid.Iso.ToWorld(new TileCoord(grid.Size * 0.5f, grid.Size * 0.5f));
        _lightningSpells = w.Defs.Weapons.All.Where(s => s.Element == Element.Lightning).OrderBy(s => s.CastTime).ThenBy(s => s.Id, StringComparer.Ordinal).ToArray();
        _app.Log.Info("LIGHTNING_CAST_PREVIEW spells=" + string.Join(",", _lightningSpells.Select(s => s.Id + ":" + s.CastTime.ToString(CultureInfo.InvariantCulture))));
        TickCastLightning(w);
    }

    private void TickCastLightning(World w)
    {
        if (_lightningSpells.Length == 0) return;
        w.Tick = (int)_now;
        _begin.Tick(w);
        var time = _now * World.Dt;
        var cycle = (int)(time / 2f);
        var phase = time - cycle * 2f;
        var spell = _lightningSpell = _lightningSpells[cycle % _lightningSpells.Length];
        if (cycle != _lightningCycle)
        {
            _lightningCycle = cycle;
            _lightningFired = false;
            _renderer!.Fx.Clear();
        }
        w.Hero.Weapons[0].Def = spell;
        var set = w.HeroClass?.Sprites.Def;
        var clip = set?.Clips.Get(spell.CastClip);
        var length = clip is null ? 0.6f : clip.Sprite.Def.Frames * (clip.FrameTime ?? set!.FrameTime);
        var duration = spell.CastTime > 0f ? spell.CastTime : length;
        var active = phase < duration;
        if (!active && !_lightningFired)
        {
            w.Presentation.Cue(new CueEvent(w.Tick, CueKind.WeaponFired, w.Hero.Pos, spell));
            _lightningFired = true;
            var profile = FxSystem.FlashProfile(spell);
            _app.Log.Info($"LIGHTNING_FLASH spell={spell.Id} strength={profile.Strength.ToString(CultureInfo.InvariantCulture)} radius={profile.Radius.ToString(CultureInfo.InvariantCulture)}");
        }
        w.Hero.Facing = FacingMath.FromColumn(cycle % 8, 8);
        w.Hero.SpellCastTotal = spell.CastTime;
        w.Hero.SpellCast = active ? Math.Max(0f, spell.CastTime - phase) : 0f;
        w.Hero.SpellCastSlot = active && spell.CastTime > 0f ? 0 : -1;
        w.Hero.CastAnimSpell = spell;
        w.Hero.Anim.Play(active ? spell.CastClip : ClipKind.Idle, loop: !active);
        w.Hero.Anim.Time = active ? phase / duration * length : phase - duration;
        w.Hero.Anim.Done = false;
        _renderer!.Fx.Particles.Trails(w, w.Tick);
        _renderer.Fx.Consume(w.Presentation, w.Tick);
        w.Presentation.Clear();
    }

    private void SetupPoisonExplosion(World w)
    {
        w.Enemies.Clear(); w.Pickups.Clear(); w.Lamps.Clear(); w.LampsPlaced = true;
        w.Spatial = new Core.Spatial.SpatialHash(w);
        _poisonCenter = w.Hero.Pos - new Vector2(0f, 60f);
        w.Hero.Weapons[0].Def = w.Defs.Weapons.Get("poison_explosion");
        TickPoisonExplosion(w);
    }

    private void TickPoisonExplosion(World w)
    {
        w.Tick = (int)_now;
        _begin.Tick(w);
        var time = _now * World.Dt;
        var cycle = (int)(time / 4.4f);
        var phase = time - cycle * 4.4f;
        ref var slot = ref w.Hero.Weapons[0];
        var spell = slot.Def!;
        _poisonLevel = cycle % 2 == 0 ? 1 : spell.MaxLevel;
        slot.Level = _poisonLevel;
        w.Hero.Pos = w.Hero.PrevPos = _poisonCenter - new Vector2(0f, 75f);
        w.Hero.Facing = new Vector2(0f, 1f);
        if (cycle != _poisonCycle)
        {
            _poisonCycle = cycle; _poisonSpawned = false;
            w.Hazards.Clear(); w.Enemies.Clear(); w.Combat.Corpses.Clear(); _renderer!.Fx.Clear();
            w.Combat.Corpses.Add((_poisonCenter, 100f));
            if (PickEnemy(false) is { } corpse)
            {
                w.Presentation.Corpse(new CorpseSpawned(w.Tick - 120, corpse, corpse.Sprites.Def, corpse.Variant, _poisonCenter,
                    new Vector2(0f, 1f), corpse.Tint, corpse.Scale, 1f, default, 0f, corpse.Death));
                var target = w.Enemies.Add();
                target.Def = corpse;
                target.Pos = target.PrevPos = _poisonCenter + new Vector2(30f, -10f);
                target.Hp = target.MaxHp = 100000f;
                target.Radius = corpse.Radius ?? corpse.Sprites.Def.BaseRadius * corpse.Scale;
                target.Life = LifeState.Active;
                target.FinalScale = corpse.Scale;
                target.Visual = new EnemyVisual { AlphaMul = 1f };
                target.Facing = new Vector2(0f, 1f);
                target.BodyTop = corpse.Sprites.Def.BodyHeight * corpse.Scale;
                target.Anim.Play(ClipKind.Idle, loop: true);
                w.Hero.TargetId = target.Id;
            }
            ((Core.Spatial.SpatialHash)w.Spatial).Rebuild();
            slot.Pattern = default;
        }
        if (!_poisonSpawned && phase >= spell.CastTime)
        {
            var pattern = FirePatterns.Of(spell);
            var stats = WeaponStats.Resolve(spell, slot.Level, w.Hero.Stats, pattern);
            _poisonSpawned = pattern.Fire(w, 0, ref slot, stats);
            _app.Log.Info($"POISON_PREVIEW level={slot.Level} fired={_poisonSpawned} hazards={w.Hazards.Count} corpses={w.Combat.Corpses.Count}");
        }
        foreach (var hz in w.Hazards.Items)
        {
            hz.TimeLeft = Math.Max(0f, hz.Duration - (phase - spell.CastTime));
            hz.Removed = hz.TimeLeft <= 0f;
        }
        var cast = phase < spell.CastTime;
        w.Hero.SpellCastTotal = spell.CastTime;
        w.Hero.SpellCast = cast ? spell.CastTime - phase : 0f;
        w.Hero.SpellCastSlot = cast ? 0 : -1;
        w.Hero.CastAnimSpell = spell;
        w.Hero.Anim.Play(cast ? spell.CastClip : ClipKind.Idle, loop: !cast);
        w.Hero.Anim.Time = cast ? phase : phase - spell.CastTime;
        _renderer!.Fx.Particles.Trails(w, w.Tick);
        _renderer.Fx.Consume(w.Presentation, w.Tick);
        w.Presentation.Clear();
    }

    private void SetupFireCast(World w)
    {
        w.Enemies.Clear(); w.Pickups.Clear(); w.Lamps.Clear(); w.LampsPlaced = true;
        _floorCastCenter = w.Hero.Pos - new Vector2(0f, 60f);
        _floorSpells = w.Defs.Weapons.All.Where(s => s.Element == Element.Fire).OrderBy(s => s.CastTime).ThenBy(s => s.Id, StringComparer.Ordinal).ToArray();
        _app.Log.Info("FIRECAST_PREVIEW spells=" + string.Join(",", _floorSpells.Select(s => s.Id + ":" + s.CastTime.ToString(CultureInfo.InvariantCulture))));
        TickFireCast(w);
    }

    private void TickFireCast(World w)
    {
        if (_floorSpells.Length == 0) return;
        w.Tick = (int)_now;
        _begin.Tick(w);
        var time = _now * World.Dt;
        var cycle = (int)(time / 2.2f);
        var phase = time - cycle * 2.2f;
        _floorCancelled = cycle == _floorSpells.Length;
        var spell = _floorSpell = _floorCancelled ? _floorSpells[^1] : _floorSpells[cycle % _floorSpells.Length];
        var set = w.HeroClass?.Sprites.Def;
        var clip = set?.Clips.Get(spell.CastClip);
        var length = clip is null ? 0.6f : clip.Sprite.Def.Frames * (clip.FrameTime ?? set!.FrameTime);
        var castTime = spell.CastTime > 0f ? spell.CastTime : length;
        var stopAt = _floorCancelled ? castTime * 0.4f : castTime;
        var facing = FacingMath.FromColumn(cycle % 8, 8);
        var move = new Vector2(facing.Y, -facing.X);
        if (cycle != _floorCycle)
        {
            _floorCycle = cycle;
            _renderer!.Fx.Clear();
        }
        ref var slot = ref w.Hero.Weapons[0];
        slot.Def = spell; slot.Level = 1;
        w.Hero.Pos = _floorCastCenter + move * (Math.Clamp(phase - stopAt, 0f, 0.35f) * 100f);
        w.Hero.PrevPos = _floorCastCenter + move * (Math.Clamp(phase - stopAt - World.Dt, 0f, 0.35f) * 100f);
        w.Hero.Facing = phase < stopAt ? facing : move;
        w.Hero.SpellCastTotal = spell.CastTime;
        w.Hero.SpellCast = phase < stopAt ? Math.Max(0f, spell.CastTime - phase) : 0f;
        w.Hero.SpellCastSlot = spell.CastTime > 0f && phase < stopAt ? 0 : -1;
        w.Hero.CastAnimSpell = spell;
        w.Hero.Anim.Play(phase < stopAt ? spell.CastClip : phase < stopAt + 0.35f ? ClipKind.Walk : ClipKind.Idle, loop: phase >= stopAt);
        w.Hero.Anim.Time = phase < stopAt ? phase / castTime * length : phase - stopAt;
        w.Hero.Anim.Done = false;
        _renderer!.Fx.Particles.Trails(w, w.Tick);
    }

    private void SetupHydra(World w)
    {
        w.Enemies.Clear();
        w.Pickups.Clear();
        w.Lamps.Clear();
        w.LampsPlaced = true;
        w.Spatial = new Core.Spatial.SpatialHash(w);
        _hydraCenter = w.Hero.Pos - new Vector2(0f, 60f);
        w.Hero.Weapons[0].Def = w.Defs.Weapons.Get("hydra");
        TickHydra(w);
    }

    /// <summary>실제 세 머리의 독립 조준·발사를 재생한다. 충돌·전투·저장은 진행하지 않는다.</summary>
    private void TickHydra(World w)
    {
        w.Tick = (int)_now;
        _begin.Tick(w);
        var time = _now * World.Dt;
        var cycle = (int)(time / 3.2f);
        var phase = time - cycle * 3.2f;
        ref var slot = ref w.Hero.Weapons[0];
        var spell = slot.Def!;
        _hydraLevel = cycle % 2 == 0 ? 1 : spell.MaxLevel;
        slot.Level = _hydraLevel;
        var facing = Vector2.Normalize(FacingMath.FromColumn(cycle / 2 % 8, 8));
        var pattern = FirePatterns.Of(spell);
        var stats = WeaponStats.Resolve(spell, slot.Level, w.Hero.Stats, pattern);
        w.Hero.Pos = w.Hero.PrevPos = _hydraCenter - facing * 80f;
        w.Hero.Facing = facing;
        if (cycle != _hydraCycle)
        {
            _hydraCycle = cycle;
            w.Projectiles.Clear();
            w.Hazards.Clear();
            w.Enemies.Clear();
            _renderer!.Fx.Clear();
            slot.Pattern = default;
            if (PickEnemy(false) is { } def)
            {
                var e = w.Enemies.Add();
                e.Def = def;
                e.Pos = e.PrevPos = _hydraCenter + facing * 220f;
                e.Hp = e.MaxHp = 100000f;
                e.Radius = def.Radius ?? def.Sprites.Def.BaseRadius * def.Scale;
                e.Life = LifeState.Active;
                e.FinalScale = def.Scale;
                e.Visual = new EnemyVisual { AlphaMul = 1f };
                e.Facing = -facing;
                e.BodyTop = def.Sprites.Def.BodyHeight * def.Scale;
                e.Anim.Play(ClipKind.Idle, loop: true);
            }
            ((Core.Spatial.SpatialHash)w.Spatial).Rebuild();
            pattern.Fire(w, 0, ref slot, stats);
        }
        // 처음 1초는 대기를 검수한다. 이후에는 실제 패턴의 어긋난 첫 발과 반복 발사를 본다.
        if (phase >= 1f) pattern.Tick(w, 0, ref slot, stats);
        // 미리보기 한 주기 안에서 소멸까지 확인한다.
        foreach (var hz in w.Hazards.Items) hz.TimeLeft = Math.Max(0f, 3.2f - phase);
        for (var i = 0; i < w.Projectiles.Count; i++)
        {
            var p = w.Projectiles[i];
            p.Age += World.Dt;
            p.Duration = stats.Range / stats.Speed;
            p.TimeLeft = Math.Max(0f, p.Duration - p.Age);
            if (p.TimeLeft <= 0f) { w.Projectiles.RemoveAt(i); continue; }
            p.PrevPos = p.Pos;
            p.Pos += p.Vel * World.Dt;
        }
        w.Projectiles.Compact();
        w.Hero.Anim.Play(ClipKind.Idle, loop: true);
        w.Hero.Anim.Time = time;
        _renderer!.Fx.Consume(w.Presentation, w.Tick);
        w.Presentation.Clear();
    }

    private void SetupInferno(World w)
    {
        w.Enemies.Clear();
        // 미리보기에는 내비게이션 모듈이 없다. 빈 공간 질의를 연결해 실제 nearest 조준의 방향 대체 경로를 사용한다.
        w.Spatial = new Core.Spatial.SpatialHash(w);
        w.Pickups.Clear();
        w.Lamps.Clear();
        w.LampsPlaced = true;
        _infernoCenter = w.Hero.Pos - new Vector2(0f, 160f);
        w.Hero.Weapons[0].Def = w.Defs.Weapons.Get("inferno");
        TickInferno(w);
    }

    /// <summary>실제 stream 패턴으로 발사하고 표시용 위치·수명만 진행한다. 전투·저장은 진행하지 않는다.</summary>
    private void TickInferno(World w, float? sharedPhase = null, int sharedCycle = 0)
    {
        w.Tick = (int)_now;
        _begin.Tick(w);
        var time = _now * World.Dt;
        var cycle = sharedPhase is not null ? sharedCycle : (int)(time / 2.8f);
        var phase = sharedPhase ?? time - cycle * 2.8f;
        var slotIndex = sharedPhase is not null ? 1 : 0;
        ref var slot = ref w.Hero.Weapons[slotIndex];
        var spell = slot.Def!;
        _infernoLevel = sharedPhase is not null || cycle % 2 == 0 ? 1 : spell.MaxLevel;
        slot.Level = _infernoLevel;
        var pattern = FirePatterns.Of(spell);
        var stats = WeaponStats.Resolve(spell, slot.Level, w.Hero.Stats, pattern);
        if (cycle != _infernoCycle)
        {
            _infernoCycle = cycle;
            _infernoSpawned = false;
            slot.Pattern = default;
            w.Projectiles.Clear();
            _renderer!.Fx.Clear();
        }
        w.Hero.Pos = w.Hero.PrevPos = _infernoCenter;
        w.Hero.Facing = Vector2.Normalize(FacingMath.FromColumn((sharedPhase is not null ? sharedCycle : cycle / 2) % 8, 8));
        if (!_infernoSpawned && phase >= spell.CastTime)
        {
            _infernoSpawned = true;
            pattern.Fire(w, slotIndex, ref slot, stats);
        }
        else if (_infernoSpawned) pattern.Tick(w, slotIndex, ref slot, stats);
        for (var i = 0; i < w.Projectiles.Count; i++)
        {
            var p = w.Projectiles[i];
            var age = (w.Tick - p.SpawnTick) * World.Dt;
            p.Duration = stats.Range / stats.Speed;
            p.Age = age;
            p.TimeLeft = Math.Max(0f, p.Duration - age);
            if (p.TimeLeft <= 0f) { w.Projectiles.RemoveAt(i); continue; }
            p.Pos = _infernoCenter + p.Vel * age;
            p.PrevPos = _infernoCenter + p.Vel * Math.Max(0f, age - World.Dt);
        }
        w.Projectiles.Compact();
        w.Hero.CastAnimSpell = spell;
        w.Hero.SpellCastSlot = slotIndex;
        w.Hero.SpellCastTotal = spell.CastTime;
        w.Hero.SpellCast = Math.Max(0f, spell.CastTime - phase);
        w.Hero.Anim.Play(phase < spell.CastTime ? ClipKind.CastFire : ClipKind.Idle, loop: phase >= spell.CastTime);
        var castLength = w.HeroClass?.Sprites.Def is { } set && set.Clips.Get(ClipKind.CastFire) is { } clip
            ? clip.Sprite.Def.Frames * (clip.FrameTime ?? set.FrameTime) : 0.6f;
        w.Hero.Anim.Time = phase < spell.CastTime ? phase / spell.CastTime * castLength : phase - spell.CastTime;
        w.Hero.Anim.Done = false;
        _renderer!.Fx.Consume(w.Presentation, w.Tick);
        w.Presentation.Clear();
    }

    private void SetupFireWall(World w)
    {
        w.Enemies.Clear();
        w.Pickups.Clear();
        w.Lamps.Clear();
        w.LampsPlaced = true;
        _wallCenter = w.Hero.Pos - new Vector2(0f, 80f);
        w.Hero.Weapons[0].Def = w.Defs.Weapons.Get("fire_wall");
        TickFireWall(w);
    }

    /// <summary>실제 정의의 수·반경·간격·지속을 읽는 표시용 벽이다. 전투·저장은 진행하지 않는다.</summary>
    private void TickFireWall(World w)
    {
        w.Tick = (int)_now;
        _begin.Tick(w);
        var time = _now * World.Dt;
        var cycle = (int)(time / 12f);
        var phase = time - cycle * 12f;
        var spell = w.Hero.Weapons[0].Def!;
        _wallLevel = cycle % 2 == 0 ? 1 : spell.MaxLevel;
        var level = _wallLevel - 1;
        var radius = spell.Levels["radius"][level]!.Value;
        var duration = spell.Levels["duration"][level]!.Value;
        var count = (int)spell.Levels["count"][level]!.Value;
        var angle = cycle / 2 % 4 * MathF.PI / 4f;
        var across = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
        var facing = new Vector2(-across.Y, across.X);
        if (cycle != _wallCycle)
        {
            _wallCycle = cycle;
            _wallSpawned = false;
            w.Hazards.Clear();
            _renderer!.Fx.Clear();
        }
        w.Hero.Pos = w.Hero.PrevPos = _wallCenter - facing * 80f;
        if (!_wallSpawned && phase >= spell.CastTime)
        {
            _wallSpawned = true;
            for (var i = 0; i < count; i++)
            {
                var hz = w.Hazards.Add();
                hz.Effect = spell.Effect!.Effect.Def;
                hz.Pos = hz.PrevPos = _wallCenter + across * ((i - (count - 1) * 0.5f) * radius * 1.6f);
                hz.Radius = radius;
                hz.Duration = hz.TimeLeft = duration;
                hz.SpawnTick = (int)MathF.Round((cycle * 12f + spell.CastTime) / World.Dt);
            }
        }
        for (var i = 0; i < w.Hazards.Count; i++)
        {
            var hz = w.Hazards[i];
            hz.Age = (w.Tick - hz.SpawnTick) * World.Dt;
            hz.TimeLeft = Math.Max(0f, hz.Duration - hz.Age);
            if (hz.TimeLeft <= 0f) w.Hazards.RemoveAt(i);
        }
        w.Hazards.Compact();
        w.Hero.Facing = facing;
        w.Hero.CastAnimSpell = spell;
        w.Hero.SpellCastSlot = 0;
        w.Hero.SpellCastTotal = spell.CastTime;
        w.Hero.SpellCast = Math.Max(0f, spell.CastTime - phase);
        w.Hero.Anim.Play(phase < spell.CastTime ? ClipKind.CastFire : ClipKind.Idle, loop: phase >= spell.CastTime);
        var castLength = w.HeroClass?.Sprites.Def is { } set && set.Clips.Get(ClipKind.CastFire) is { } clip
            ? clip.Sprite.Def.Frames * (clip.FrameTime ?? set.FrameTime) : 0.6f;
        w.Hero.Anim.Time = phase < spell.CastTime ? phase / spell.CastTime * castLength : phase - spell.CastTime;
        w.Hero.Anim.Done = false;
        _renderer!.Fx.Consume(w.Presentation, w.Tick);
        w.Presentation.Clear();
    }

    private void SetupMeteor(World w)
    {
        w.Enemies.Clear();
        w.Pickups.Clear();
        w.Lamps.Clear();
        w.LampsPlaced = true;
        w.Hero.Pos = w.Hero.PrevPos = w.Hero.Pos - new Vector2(0f, 160f);
        _meteorTarget = w.Hero.Pos + new Vector2(120f, 35f);
        w.Hero.Weapons[0].Def = w.Defs.Weapons.Get("meteor");
        TickMeteor(w);
    }

    /// <summary>전투·저장 없이 실제 정의의 시전 시간·낙하 시간·폭발 반경·잔불 지속을 재생한다.</summary>
    private void TickMeteor(World w)
    {
        w.Tick = (int)_now;
        _begin.Tick(w);
        var time = _now * World.Dt;
        var cycle = (int)(time / 6f);
        var phase = time - cycle * 6f;
        var spell = w.Hero.Weapons[0].Def!;
        var def = spell.Projectile!.Def;
        var duration = spell.Base["lifetime"];
        var hitAt = spell.CastTime + duration;
        if (cycle != _meteorCycle)
        {
            _meteorCycle = cycle;
            _meteorSpawned = _meteorImpact = false;
            w.Projectiles.Clear();
            w.Hazards.Clear();
            _renderer!.Fx.Clear();
        }
        if (!_meteorSpawned && phase >= spell.CastTime)
        {
            _meteorSpawned = true;
            var p = w.Projectiles.Add();
            p.Def = def;
            p.Pos = p.PrevPos = _meteorTarget;
            p.Duration = p.TimeLeft = duration;
            p.ExplodeRadius = spell.Levels["radius"][0]!.Value;
            p.Scale = def.Scale;
            p.Radius = def.Radius;
        }
        foreach (var p in w.Projectiles.Items)
        {
            p.Age = Math.Max(0f, phase - spell.CastTime);
            p.TimeLeft = Math.Max(0f, p.Duration - p.Age);
        }
        if (!_meteorImpact && phase >= hitAt)
        {
            _meteorImpact = true;
            w.Projectiles.Clear();
            var atTick = (int)MathF.Round((cycle * 6f + hitAt) / World.Dt);
            var explosion = w.Defs.Effects.Get("fx_meteor_explode");
            w.Presentation.Effect(new FxEvent(atTick, explosion, _meteorTarget, 1f, Rgb.White, spell.Levels["radius"][0]!.Value));
            if (explosion.Shake is { } shake) w.Presentation.Shake(new ShakeEvent(atTick, shake.Px, shake.Duration));
            var pool = spell.OnExplode.Select(part => part.Params).OfType<GroundPoolEffectParams>().First();
            var hz = w.Hazards.Add();
            hz.Effect = pool.Effect!.Effect.Def;
            hz.Pos = hz.PrevPos = _meteorTarget;
            hz.Radius = pool.Radius;
            hz.Duration = hz.TimeLeft = pool.Duration;
            hz.SpawnTick = atTick;
        }
        for (var i = 0; i < w.Hazards.Count; i++)
        {
            var hz = w.Hazards[i];
            hz.Age = (w.Tick - hz.SpawnTick) * World.Dt;
            hz.TimeLeft = Math.Max(0f, hz.Duration - hz.Age);
            if (hz.TimeLeft <= 0f) w.Hazards.RemoveAt(i);
        }
        w.Hazards.Compact();
        w.Hero.Facing = Vector2.Normalize(_meteorTarget - w.Hero.Pos);
        w.Hero.CastAnimSpell = spell;
        w.Hero.SpellCastSlot = 0;
        w.Hero.SpellCastTotal = spell.CastTime;
        w.Hero.SpellCast = Math.Max(0f, spell.CastTime - phase);
        w.Hero.Anim.Play(phase < spell.CastTime ? ClipKind.CastFire : ClipKind.Idle, loop: phase >= spell.CastTime);
        var castLength = w.HeroClass?.Sprites.Def is { } set && set.Clips.Get(ClipKind.CastFire) is { } clip
            ? clip.Sprite.Def.Frames * (clip.FrameTime ?? set.FrameTime) : 0.6f;
        w.Hero.Anim.Time = phase < spell.CastTime ? phase / spell.CastTime * castLength : phase - spell.CastTime;
        w.Hero.Anim.Done = false;
        _renderer!.Fx.Consume(w.Presentation, w.Tick);
        w.Presentation.Clear();
    }

    private void SetupFireSpells(World w)
    {
        w.Enemies.Clear();
        w.Pickups.Clear();
        w.Lamps.Clear();
        w.LampsPlaced = true;
        _fireCenter = w.Hero.Pos - new Vector2(0f, 160f);
        _infernoCenter = _fireCenter;
        w.Spatial = new Core.Spatial.SpatialHash(w);
        w.Hero.Pos = w.Hero.PrevPos = _fireCenter;
        w.Hero.Weapons[0].Def = w.Defs.Weapons.Get("firebolt");
        w.Hero.Weapons[1].Def = w.Defs.Weapons.Get("inferno");
        TickFireSpells(w);
    }

    /// <summary>전투·저장 없이 실제 정의의 속도·사거리·부채 각도로 그린다. 보간과 재질 시간은 실게임과 같은 렌더 경로다.</summary>
    private void TickFireSpells(World w)
    {
        w.Tick = (int)_now;
        _begin.Tick(w);
        var time = _now * World.Dt;
        var cycle = (int)(time / 2f);
        var phase = time - cycle * 2f;
        var slot = cycle % 2;
        if (slot == 1)
        {
            _fireCycle = cycle;
            TickInferno(w, phase, cycle / 2);
            return;
        }
        var spell = w.Hero.Weapons[slot].Def!;
        var facing = Vector2.Normalize(FacingMath.FromColumn(cycle / 2 % 8, 8));
        if (cycle != _fireCycle)
        {
            _fireCycle = cycle;
            w.Projectiles.Clear();
            _fireSpawned = false;
        }
        if (!_fireSpawned && phase >= 0.32f)
        {
            _fireSpawned = true;
            var def = spell.Projectile!.Def;
            var speed = spell.Base["speed"];
            var range = spell.Base["range"];
            var count = (int)(spell.Levels["count"][0] ?? 1f);
            var spread = spell.Levels["spread"][0] ?? 0f;
            for (var i = 0; i < count; i++)
            {
                var angle = MathF.Atan2(facing.Y, facing.X) + (count == 1 ? 0f : (i / (float)(count - 1) - 0.5f) * spread * MathF.PI / 180f);
                var p = w.Projectiles.Add();
                p.Def = def;
                p.Vel = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * speed;
                p.Duration = range / speed;
                p.Scale = 1f;
                p.Radius = def.Radius;
            }
        }
        var age = phase - 0.32f;
        for (var i = 0; i < w.Projectiles.Count; i++)
        {
            var p = w.Projectiles[i];
            p.Age = MathF.Max(0f, age);
            p.TimeLeft = MathF.Max(0f, p.Duration - age);
            if (age >= p.Duration) { w.Projectiles.RemoveAt(i); continue; }
            p.Pos = _fireCenter + p.Vel * MathF.Max(0f, age);
            p.PrevPos = _fireCenter + p.Vel * MathF.Max(0f, age - World.Dt);
        }
        w.Projectiles.Compact();
        w.Hero.Facing = facing;
        w.Hero.CastAnimSpell = spell;
        w.Hero.SpellCastSlot = slot;
        w.Hero.Anim.Play(phase < 0.6f ? ClipKind.CastFire : ClipKind.Idle, loop: phase >= 0.6f);
        w.Hero.Anim.Time = phase < 0.6f ? phase : phase - 0.6f;
        w.Hero.Anim.Done = false;
    }

    /// <summary>실제 장비 선택 경로로 지팡이 3외형의 이동·방향 전환·시전을 확인한다. 사용자 저장은 읽거나 쓰지 않는다.</summary>
    private void SetupHeroStaff(World w)
    {
        w.Enemies.Clear();
        w.Pickups.Clear();
        w.Lamps.Clear();
        w.LampsPlaced = true;
        // 미리보기 월드는 시뮬레이션 내비게이션을 만들지 않는다. 시작점 앞 낮은 벽에서 떨어진 바닥을 사용한다.
        _staffCenter = w.Hero.Pos - new Vector2(0, 160f);
        w.Hero.Pos = w.Hero.PrevPos = _staffCenter;
        var item = w.Defs.ItemBases.All.FirstOrDefault(b => b.Kind == EquipKind.Staff);
        if (item is null) throw new InvalidDataException("지팡이 검수에 필요한 기본 아이템이 없습니다");
        w.Hero.Equipment[(int)EquipSlot.Staff] = new EquipItem(item.Id, null, null, 0);
        TickHeroStaff(w);
    }

    private void TickHeroStaff(World w)
    {
        var time = _now / 60f;
        const float step = 4.4f, walkStart = 0.8f, walkDuration = 1.6f, castStart = 2.4f, castDuration = 0.6f;
        var direction = (int)(time / step) % 8;
        var phase = time % step;
        var facing = FacingMath.FromColumn(direction, 8);
        var travel = Math.Clamp(phase - walkStart, 0, walkDuration);
        // 맵 시작점 둘레 76px 안에서 왕복한다. 방향을 바꿔도 걸음 위상은 이어 간다.
        var distance = travel <= walkDuration / 2 ? travel : walkDuration - travel;
        var pos = _staffCenter + facing * (95f * distance);
        w.Hero.PrevPos = w.Hero.Pos;
        w.Hero.Pos = pos;
        var walking = phase >= walkStart && phase < castStart;
        var casting = phase >= castStart && phase < castStart + castDuration;
        if (walking && travel > walkDuration / 2) facing = -facing;
        w.Hero.Facing = facing;
        w.Hero.Vel = walking ? facing * 95f : Vector2.Zero;
        w.Hero.Anim.Play(walking ? ClipKind.Walk : casting ? ClipKind.CastMagic : ClipKind.Idle, loop: !casting);
        w.Hero.Anim.Time = walking ? phase - walkStart : casting ? phase - castStart : time;
        var armor = (int)(time / 10f) % 3;
        var weight = armor switch { 1 => ArmorWeight.Medium, 2 => ArmorWeight.Heavy, _ => ArmorWeight.Light };
        var item = w.Defs.ItemBases.All.FirstOrDefault(b => b.Kind == EquipKind.Body && b.Weight == weight);
        if (item is null) throw new InvalidDataException($"지팡이 검수에 필요한 갑옷이 없습니다: {weight}");
        w.Hero.Equipment[(int)EquipSlot.Body] = new EquipItem(item.Id, null, null, 0);
        w.Tick = (int)_now;
        _begin.Tick(w);
    }

    private Vector2[] _walkPath = [];
    private int _walkLeg;
    private const int WalkPause = 90;

    /// <summary>맵 자리 <c>walk_1</c>·<c>walk_2</c>… 를 차례로 걸어 배경을 보인다. 자리가 없으면 시작 자리에 서 있는다.</summary>
    private void SetupWalk(World w)
    {
        w.Enemies.Clear(); w.Pickups.Clear(); w.Lamps.Clear(); w.LampsPlaced = true;
        w.Nav = Core.Nav.NavWorld.Build(w);
        w.Spatial = new Core.Spatial.SpatialHash(w);
        HeroStats.Recompute(w);
        w.Hero.Hp = w.Hero.Stats[StatKey.MaxHp];
        var path = new List<Vector2> { w.Hero.Pos };
        for (var i = 1; w.Arena is { } grid && w.Map!.AnchorsTile.TryGetValue($"walk_{i}", out var at); i++) path.Add(grid.Iso.ToWorld(at));
        _walkPath = [.. path];
        if (w.Defs.ItemBases.All.FirstOrDefault(b => b.Kind == EquipKind.Staff) is { } staff)
            w.Hero.Equipment[(int)EquipSlot.Staff] = new EquipItem(staff.Id, null, null, 0);
        // 맵 자리 npc_<상인 ID> 에 그 상인을 세운다. 보는 쪽은 npc_<상인 ID>_to
        foreach (var m in w.Defs.Merchants.All)
            if (w.Arena is { } ground && m.Sprite?.Def is { } look && w.Map!.AnchorsTile.TryGetValue($"npc_{m.Id}", out var stand) && w.Map.AnchorsTile.TryGetValue($"npc_{m.Id}_to", out var toward))
                _renderer!.Residents.Add(new(look, ground.Iso.ToWorld(stand), Vector2.Normalize(ground.Iso.ToWorld(toward) - ground.Iso.ToWorld(stand))));
        SetupPilgrims(w);
        // 맵 자리 bar_n 과 bar_n_to 를 잇는 선이 싸우는 동안 막히는 길목이다. 1·2 는 쉼터의 앞뒤, 3·4 는 사당의 앞뒤
        for (var i = 1; w.Map!.AnchorsTile.TryGetValue($"bar_{i}", out var a) && w.Map.AnchorsTile.TryGetValue($"bar_{i}_to", out var b); i++) _gates.Add(new BrierGate(a, b, 40 + i));
        if (_pilgrims.Count > 0)
        {
            w.Hero.Weapons[0] = new WeaponSlot { Def = w.Defs.Weapons.Get("firebolt"), Level = 1 };
            _renderer!.RoomGates.AddRange(_gates);
        }
        _renderer!.StarsLit = (_app.Options.Run.Level ?? 1) - 1;   // --level n: 섬에서 별자리 n − 1 개가 켜진 모습
        TickWalk(w);
    }

    private void TickWalk(World w)
    {
        w.Tick = (int)_now;
        _begin.Tick(w);
        var way = Vector2.Zero;
        var dodge = false;
        if (FightPilgrims(w, ref way, ref dodge)) { }
        else if (_now >= WalkPause && _walkLeg + 1 < _walkPath.Length)
        {
            way = _walkPath[_walkLeg + 1] - w.Hero.Pos;
            if (way.Length() < 3f)
            {
                _walkLeg++;
                way = Vector2.Zero;
                if (_walkLeg + 1 == _walkPath.Length) _app.Log.Info($"WALK done tick={_now}");
            }
        }
        if (!dodge && Sidestep(w) is var aside && aside != Vector2.Zero) way = aside;
        // 싸우는 동안에는 가장 가까운 순례자를 보고 선다.
        var foe = way != Vector2.Zero ? null : _fightAt >= 0 ? w.Tick - _fightAt > 46 || _strike is not null ? Foe(w) : null : _strike;
        if (foe is not null) w.Hero.Facing = MathX.NormalizeOr(foe.Pos - w.Hero.Pos, w.Hero.Facing);
        var shoot = foe is not null && (_fightAt < 0 ? w.Tick - _strikeAt > 40 : w.Tick - _fightAt > 90) && Lure(w) is null && w.Nav!.ProjectileLineClear(w.Hero.Pos, foe.Pos);
        w.Command = way == Vector2.Zero ? new PlayerCommand(Vector2.Zero, shoot ? CommandButtons.Spell1 : CommandButtons.None)
                                        : new PlayerCommand(Vector2.Normalize(way), dodge ? CommandButtons.Blink : CommandButtons.None);
        w.Hero.Mana = w.Hero.Stats[StatKey.MaxMana];
        _mobility.Tick(w);
        if (_pilgrims.Count > 0) _spells.Tick(w);
        Core.Sim.Movement.LocomotionSystem.MoveHero(w.Hero);
        HeroBlink.FinishMovement(w);
        TickPilgrims(w);
        _boltProjectiles.Tick(w);
        HitPilgrims(w);
        w.Damage.Requests.Clear();
        _renderer!.Fx.Consume(w.Presentation, w.Tick);
        w.Presentation.Clear();
    }

    /// <summary>숲길의 순례자 하나. 주인공의 볼트에 맞으면 비틀거리다 쓰러진다. 주인공을 다치게 하지는 않는다.</summary>
    private sealed class Pilgrim
    {
        public required SpriteSetDef Set;
        public required string Look;
        public required bool Prays;
        public required int Group;
        public Vector2 Pos, Facing, Mark;
        public string Pose = "";
        /// <summary>지금 동작을 시작한 틱과 알아챌 틱(−1 = 아직), 다시 볼트를 쏠 수 있는 틱.</summary>
        public int Since, Wake = -1, NextCast;
        /// <summary>더 버티는 볼트 수.</summary>
        public int Life;
        public int Resident;
    }

    private readonly List<Pilgrim> _pilgrims = [];
    private readonly List<BrierGate> _gates = [];
    private readonly WeaponsSystem _spells = new();
    /// <summary>싸우는 구간(1 = 쉼터, 2 = 사당)과 싸움이 시작된 틱, 마지막 순례자가 쓰러진 틱(−1 = 아직).</summary>
    private int _fight = 1, _fightAt = -1, _clearedAt = -1;
    /// <summary>주인공이 먼저 쏠 순례자(null = 먼저 쏘지 않는다)와 겨누기 시작한 틱.</summary>
    private Pilgrim? _strike;
    private int _strikeAt;
    /// <summary>나가는 길목이 막히기 시작하는 거리와 때리는 거리(땅 기준 px, 한 칸이 45px).</summary>
    private const float GateSprings = 112f, PilgrimReach = 88f;
    /// <summary>볼트를 쏘는 거리(땅 기준 px)와 다시 쏘기까지의 시간(틱). 볼트가 발 앞 75px 의 촉수 끝에서 떠나므로 그보다 멀어야 쏜다.</summary>
    private const float PilgrimCastNear = 124f, PilgrimCastFar = 260f;
    private const int PilgrimCastRest = 420;

    /// <summary>맵 자리 <c>pilgrim_n</c> 에 순례자를 세운다. <c>pilgrim_n_to</c>(비석이나 제단)를 보고 있다. 1~3 은 쉼터, 4~7 은 사당이고 4·5 는 엎드려 빈다.</summary>
    private void SetupPilgrims(World w)
    {
        string[] looks = ["lantern", "staff", "bearer"];
        for (var i = 1; w.Arena is { } ground && w.Map!.AnchorsTile.TryGetValue($"pilgrim_{i}", out var stand) && w.Map.AnchorsTile.TryGetValue($"pilgrim_{i}_to", out var toward); i++)
        {
            var look = "set_pilgrim_" + looks[(i - 1) % looks.Length];
            if (!w.Defs.SpriteSets.TryGet(look, out var set)) continue;
            Art.EnsureSet(set);   // 순례자를 쓰는 적 정의가 아직 없어 미리 읽기 목록에 없다
            var pos = ground.Iso.ToWorld(stand);
            _pilgrims.Add(new Pilgrim { Set = set, Look = looks[(i - 1) % looks.Length], Prays = i is 4 or 5, Group = i <= 3 ? 1 : 2, Pos = pos, Facing = Vector2.Normalize(ground.Iso.ToWorld(toward) - pos), Pose = i is 4 or 5 ? "pray" : "gaze", Life = looks[(i - 1) % looks.Length] == "bearer" ? 3 : 2, Since = -37 * i, Resident = _renderer!.Residents.Count });
            _renderer.Residents.Add(new(set, pos, _pilgrims[^1].Facing));
        }
    }

    private Pilgrim? Foe(World w) => _pilgrims.Where(p => p.Group == _fight && p.Wake >= 0 && p.Life > 0 && p.Pose is not ("pray" or "rise")).MinBy(p => Ground(p.Pos - w.Hero.Pos));

    /// <summary>
    /// 순례자가 있는 두 구간(쉼터, 사당)의 싸움. 주인공이 나가는 길목에 다가서거나 먼저 주문을 쏘면 앞뒤 길목이 막히고, 그 구간의 순례자가 모두 돌아본다. 모두 쓰러지면 열린다.
    /// 두 경우를 다 보이려고 쉼터에서는 그냥 지나가려 하고, 사당에서는 맵 자리 <c>fight_2</c> 에 멈춰 먼저 쏜다. 막힌 길목 앞에서는 <c>fight_n</c> 쪽으로 조금 돌아와 볼트를 쏘고, 촉수가 닿기 직전에 굴러 피한다. 길이 열릴 때까지 참을 돌려준다.
    /// </summary>
    private bool FightPilgrims(World w, ref Vector2 way, ref bool dodge)
    {
        if (w.Arena is not { } ground || !w.Map!.AnchorsTile.TryGetValue($"fight_{_fight}", out var spot) || !_pilgrims.Any(p => p.Group == _fight)) return false;
        var now = w.Tick * World.Dt;
        var ahead = Gates().Last();
        var (left, right) = (ground.Iso.ToWorld(ahead.From), ground.Iso.ToWorld(ahead.To));
        if (_fightAt < 0)
        {
            var leaving = MathX.DistanceSqToSegment(Flat(w.Hero.Pos), Flat(left), Flat(right)) < GateSprings * GateSprings;
            if (_fight == 2 && _strike is null && Ground(ground.Iso.ToWorld(spot) - w.Hero.Pos) < 60f)
                (_strike, _strikeAt) = (_pilgrims.Where(p => p.Group == _fight && !p.Prays && w.Nav!.ProjectileLineClear(w.Hero.Pos, p.Pos)).MinBy(p => Ground(p.Pos - w.Hero.Pos)), w.Tick);
            var shot = false;
            foreach (var p in w.Projectiles.Items) shot |= !p.Removed && p.Faction == Faction.Hero;
            if (!leaving && !shot) return _strike is not null;
            (_fightAt, _clearedAt, _lashed) = (w.Tick, -1, false);
            foreach (var gate in Gates()) gate.Close(now);
            // 흙이 들썩이는 소리를 듣고 돌아보는 만큼 늦다. 가까운 순례자부터 조금씩 어긋난다.
            var order = 0;
            foreach (var p in _pilgrims.Where(p => p.Group == _fight && p.Wake < 0).OrderBy(p => Ground(w.Hero.Pos - p.Pos)))
                p.Wake = w.Tick + 20 + 13 * order++;
            _app.Log.Info($"GATE close fight={_fight} tick={w.Tick}");
        }
        var center = Vector2.Lerp((left + right) * 0.5f, ground.Iso.ToWorld(spot), _strike is null ? 0.45f : 1f);
        if (_pilgrims.All(p => p.Group != _fight || p.Life <= 0))
        {
            if (_clearedAt < 0) _clearedAt = w.Tick;
            var since = w.Tick - _clearedAt;
            if (since == 50)
            {
                foreach (var gate in Gates()) gate.Open(now);
                _app.Log.Info($"GATE open fight={_fight} tick={w.Tick}");
            }
            if (since < 50 + (int)(BrierGate.OpenTime * 0.8f / World.Dt)) return true;
            _fight++;
            _fightAt = -1;
            _strike = null;
            // 싸우는 동안 지나온 자리는 건너뛰고 가장 가까운 길 자리부터 다시 걷는다.
            for (var i = _walkLeg + 1; i < _walkPath.Length && i <= _walkLeg + 5; i++)
                if (Ground(_walkPath[i] - w.Hero.Pos) < Ground(_walkPath[_walkLeg + 1] - w.Hero.Pos)) _walkLeg = i - 1;
            return false;
        }
        // 24장 가운데 14번째 장에 촉수가 다 뻗는다. 11번째 장에 구르기 시작하면 아슬아슬하게 벗어난다.
        if (_pilgrims.Any(p => p.Pose == "attack" && w.Tick - p.Since == PoseTicks(w, p) * 10 / 24))
        {
            HeroBlink.Fill(w);
            dodge = true;
            // 싸우는 자리를 멀리 벗어나지 않으면서 순례자들에게서 가장 떨어지는 쪽
            var best = float.MinValue;
            for (var i = 0; i < 16; i++)
            {
                var dir = Vector2.Normalize(new Vector2(MathF.Cos(i * MathF.Tau / 16f), MathF.Sin(i * MathF.Tau / 16f) * 0.5f));
                var to = HeroBlink.Destination(w, w.Hero.Pos, dir, w.Defs.Rules.Hero!.Blink!);
                var near = _pilgrims.Where(p => p.Life > 0 && p.Group == _fight).Min(p => Ground(p.Pos - to));
                var score = MathF.Min(near, 150f) - 1.6f * MathF.Max(0f, Ground(to - center) - 70f) + 0.4f * Ground(to - w.Hero.Pos);
                if (score > best) (best, way) = (score, dir);
            }
            return true;
        }
        // 솟는 뿌리 앞에 멈춰 섰다가 돌아선다.
        if (w.Tick - _fightAt < 90) return true;
        if (Lure(w) is { } last)
        {
            // 뻗는 촉수가 몸에 가리지 않게 옆에서 다가간다. 높이가 다르면 멀찍이서 맞춘 뒤 들어간다.
            var off = w.Hero.Pos - last.Pos;
            var stand = last.Pos + new Vector2(MathF.CopySign(Math.Clamp(MathF.Abs(off.Y) * 4f, PilgrimReach - 10f, 140f), off.X), 0f);
            if (last.Pose is "walk" or "idle" && (stand - w.Hero.Pos).Length() > 4f) way = stand - w.Hero.Pos;
            return true;
        }
        if (Ground(center - w.Hero.Pos) > 48f && w.Tick - _fightAt < 60 * 8 && !_pilgrims.Any(p => p.Life > 0 && Ground(p.Pos - w.Hero.Pos) < 90f) && w.Hero.SpellCast <= 0f && _arrived != _fight)
            way = center - w.Hero.Pos;
        else _arrived = _fight;
        return true;

        IEnumerable<BrierGate> Gates() => _gates.Skip(2 * (_fight - 1)).Take(2);
    }

    private int _arrived;

    /// <summary>이 구간에서 촉수가 한 번이라도 다 뻗었는가.</summary>
    private bool _lashed;

    /// <summary>아직 아무도 후려치지 않았는데 하나만 남았으면 그 순례자. 쏘지 않고 촉수가 닿는 데까지 다가가 후려치게 한다.</summary>
    private Pilgrim? Lure(World w) => _fightAt >= 0 && !_lashed && w.Tick - _fightAt < 60 * 20 && _pilgrims.Count(p => p.Group == _fight && p.Life > 0) == 1 ? _pilgrims.Find(p => p.Group == _fight && p.Life > 0) : null;

    /// <summary>주인공의 볼트가 순례자에게 닿으면 사라지고, 닫힌 울타리에 닿은 볼트도 사라진다.</summary>
    private void HitPilgrims(World w)
    {
        for (var i = 0; i < w.Projectiles.Count; i++)
        {
            var p = w.Projectiles[i];
            if (p.Removed) continue;
            var struck = p.Faction != Faction.Hero ? null : _pilgrims.Where(q => q.Life > 0 && MathX.DistanceSqToSegment(Flat(q.Pos), Flat(p.PrevPos), Flat(p.Pos)) < 18f * 18f).MinBy(q => Ground(q.Pos - p.PrevPos));
            var fence = struck is null && _gates.Exists(g => g.Blocks && w.Arena is { } ground && Crosses(p.PrevPos, p.Pos, ground.Iso.ToWorld(g.From), ground.Iso.ToWorld(g.To)));
            if (struck is null && !fence) continue;
            var dir = MathX.NormalizeOr(p.Vel, Vector2.UnitX);
            if (p.Def.HitEffect is { } fx) Core.Sim.Combat.CombatFx.Effect(w, fx, struck?.Pos ?? p.Pos, 0f, dir, p);
            w.Projectiles.RemoveAt(i);
            if (struck is null) continue;
            struck.Life--;
            if (struck.Wake < 0) struck.Wake = w.Tick;
            // 후려치기 시작한 몸은 볼트 한 발에 멈추지 않고, 엎드린 몸은 맞아도 일어나던 동작을 잇는다.
            if (struck.Life > 0 && struck.Pose is "pray" or "rise") continue;
            if (struck.Life > 0 && struck.Pose == "attack" && w.Tick - struck.Since > PoseTicks(w, struck) * 6 / 24) continue;
            struck.Facing = FacingMath.FromColumn(FacingMath.ToColumn(-dir, 8), 8);
            (struck.Pose, struck.Since) = (struck.Life > 0 ? "hit" : "die", w.Tick);
        }
        w.Projectiles.Compact();
    }

    private static bool Crosses(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        static float Side(Vector2 o, Vector2 u, Vector2 v) => (u.X - o.X) * (v.Y - o.Y) - (u.Y - o.Y) * (v.X - o.X);
        return Side(a, b, c) * Side(a, b, d) < 0f && Side(c, d, a) * Side(c, d, b) < 0f;
    }

    private static Vector2 Flat(Vector2 p) => new(p.X, p.Y * FacingMath.IsoYScale);

    /// <summary>날아오는 볼트의 길에서 옆으로 걸어 비켜선다. 쏜 것을 보고 움직이도록 조금 늦게 반응한다.</summary>
    private static Vector2 Sidestep(World w)
    {
        foreach (var p in w.Projectiles.Items)
        {
            if (p.Removed || p.Faction != Faction.Enemy || p.Age < 0.2f) continue;
            var dir = Vector2.Normalize(p.Vel);
            var to = w.Hero.Pos - p.Pos;
            var ahead = Vector2.Dot(to, dir);
            var off = to - dir * ahead;
            if (ahead < -8f || off.Length() > 26f) continue;
            return off.LengthSquared() > 1f ? off : new Vector2(-dir.Y, dir.X);
        }
        return Vector2.Zero;
    }

    private static float Ground(Vector2 d) => Flat(d).Length();

    private static float PoseTime(string pose) => pose switch { "gaze" or "pray" or "idle" => 0.16f, "walk" => 0.06f, "die" => 0.08f, "hit" => 0.06f, _ => 0.0667f };

    private static SpriteDef? PoseSprite(World w, Pilgrim p) => w.Defs.Sprites.TryGet($"pilgrim_{p.Look}_{p.Pose}", out var s) ? s : null;

    private static int PoseTicks(World w, Pilgrim p) => (int)MathF.Ceiling((PoseSprite(w, p)?.Frames ?? 1) * PoseTime(p.Pose) / World.Dt);

    /// <summary>
    /// 주인공이 곁을 지나가도 비석을 보거나 빌기만 한다. 길목이 막히면 그 구간의 순례자가 모두 고개를 들고 돌아서서 걸어온다. 멀면 파이어 볼트나 아이스 볼트를 쏘고 가까우면 소매의 촉수로 후려친다.
    /// 한 번에 하나만 덤비고, 볼트는 차림마다 하나씩만 안다(지팡이 노인 = 얼음, 짐꾼과 앞장 = 불).
    /// </summary>
    private void TickPilgrims(World w)
    {
        _renderer!.HeldBolts.Clear();
        foreach (var p in _pilgrims)
        {
            var to = w.Hero.Pos - p.Pos;
            var far = Ground(to);
            var time = w.Tick - p.Since;
            void Begin(string pose) => (p.Pose, p.Since) = (pose, w.Tick);
            switch (p.Pose)
            {
                case "gaze" or "pray":
                    if (p.Wake >= 0 && w.Tick >= p.Wake) Begin(p.Prays ? "rise" : "notice");
                    break;
                case "die":
                    break;
                case "hit":
                    if (time >= PoseTicks(w, p)) Begin("walk");
                    break;
                case "notice" or "rise":
                    if (time >= 16 && time % 8 == 0) Turn(p, to);
                    if (time >= PoseTicks(w, p)) Begin("walk");
                    break;
                case "walk":
                    if (time % 8 == 0) Turn(p, to);
                    var crowded = _pilgrims.Any(q => q != p && q.Wake >= 0 && q.Life > 0 && Ground(q.Pos - p.Pos) < 44f && Ground(w.Hero.Pos - q.Pos) < far);
                    var turn = !_pilgrims.Any(q => q != p && q.Pose is "attack" or "cast");
                    if (far <= PilgrimReach && turn) Begin("attack");
                    else if (turn && far is >= PilgrimCastNear and <= PilgrimCastFar && w.Tick >= p.NextCast && w.Nav!.ProjectileLineClear(p.Pos, w.Hero.Pos)) Begin("cast");
                    else if (crowded || far <= (turn ? PilgrimReach : 124f)) Begin("idle");
                    else
                    {
                        var step = to / far * (p.Set.BaseSpeed * World.Dt);
                        if (w.Arena is { } ground && ground.Iso.ToTile(p.Pos + step).Cell is var cell && ground.IsWalkable(cell.X, cell.Y)) p.Pos += step;
                    }
                    break;
                case "attack":
                    _lashed |= time >= PoseTicks(w, p) * 14 / 24;
                    if (time >= PoseTicks(w, p)) Begin("idle");
                    break;
                case "cast":
                    Cast(w, p, to, time);
                    if (time >= PoseTicks(w, p)) Begin("idle");
                    break;
                default:
                    if (time % 8 == 0) Turn(p, to);
                    if (time >= 50) Begin("walk");
                    break;
            }
            var sprite = PoseSprite(w, p);
            var loops = p.Pose is "gaze" or "pray" or "idle" or "walk";
            var at = (int)((w.Tick - p.Since) * World.Dt / PoseTime(p.Pose));
            var frames = Math.Max(1, sprite?.Frames ?? 1);
            _renderer!.Residents[p.Resident] = new(p.Set, p.Pos, p.Facing, sprite, 1 + (loops ? at % frames : Math.Min(at, frames - 1)),
                Glow: (p.Look == "lantern" ? 1f : 0.7f) * (p.Pose == "die" ? Math.Clamp(1f - ((w.Tick - p.Since) * World.Dt - 0.25f) / 0.6f, 0f, 1f) : 1f));
        }
    }

    private static void Turn(Pilgrim p, Vector2 to)
    {
        var (now, want) = (FacingMath.ToColumn(p.Facing, 8), FacingMath.ToColumn(to, 8));
        if (now == want) return;
        p.Facing = FacingMath.FromColumn((now + ((want - now + 8) % 8 <= 4 ? 1 : 7)) % 8, 8);
    }

    /// <summary>촉수 끝에 볼트를 모았다가 튕기는 장에 그 자리에서 쏜다. 겨눈 쪽은 쏘기 조금 전에 굳는다.</summary>
    private void Cast(World w, Pilgrim p, Vector2 to, int time)
    {
        var cold = p.Look == "staff";
        var release = (int)MathF.Ceiling(PilgrimBody.CastRelease * PoseTime("cast") / World.Dt);
        if (time > release) return;
        if (time < release - 24)
        {
            p.Mark = w.Hero.Pos;
            if (time % 8 == 0) Turn(p, to);
        }
        var (tip, height) = PilgrimBody.CastTip(FacingMath.ToColumn(p.Facing, 8), (int)(time * World.Dt / PoseTime("cast")));
        var from = p.Pos + tip;
        var aim = MathX.NormalizeOr(p.Mark - from, p.Facing);
        if (time < release)
        {
            const float gather = 0.3f;   // 촉수가 곧추선 뒤
            var age = time * World.Dt - gather;
            // 등을 보일 때만 촉수 끝이 몸에 가린다.
            var depth = p.Facing.Y < -0.3f ? from.Y : MathF.Max(from.Y, p.Pos.Y + 2f);
            if (age > 0f) _renderer!.HeldBolts.Add(new(from, height, depth, aim, Math.Clamp(age / (release * World.Dt - gather - 0.1f), 0f, 1f), age, cold, (uint)(p.Since * 31 + p.Resident)));
            return;
        }
        p.NextCast = w.Tick + PilgrimCastRest;
        new Core.Sim.Combat.CombatSpawner(w).SpawnProjectile(new EnemyProjectileSpawn(w.Defs.Projectiles.Get(cold ? "pj_pilgrim_ice" : "pj_pilgrim_fire"), from, aim, 0, default));
    }

    private void SetupLanternBuff(World w)
    {
        w.Enemies.Clear();
        w.Pickups.Clear();
        w.Lamps.Clear();
        w.LampsPlaced = true;
        if (w.Arena is { } grid)
            w.Hero.Pos = w.Hero.PrevPos = grid.Iso.ToWorld(new TileCoord(grid.Size * 0.5f, grid.Size * 0.5f));
        _lanternCenter = w.Hero.Pos;
        w.Hero.Hp = w.Hero.MaxHp = 100f;
        w.Hero.Stats[StatKey.MaxMana] = w.Hero.Mana = 100f;
        w.Lamps.Add(new Lamp { Pos = _lanternCenter + new Vector2(600f, 0f), Kindles = 1 });
        w.HeldLamp = 0;
        _lanternHud = new Hud(_app);
        _lanternHud.Attach(w);
    }

    private void TickLanternBuff(World w)
    {
        w.Tick = (int)_now;
        _begin.Tick(w);
        var time = _now / 60f;
        var angle = time * 0.65f;
        w.Hero.Pos = _lanternCenter + new Vector2(MathF.Sin(angle) * 36f, MathF.Cos(angle) * 18f);
        w.Hero.Facing = Vector2.Normalize(new Vector2(MathF.Cos(angle), -MathF.Sin(angle) * 0.5f));
        w.Hero.Anim.Play(ClipKind.Walk, loop: true);
        w.Hero.Anim.Time = time;
        if (Core.Sim.Heroes.Lantern.LampRules(w) is not { Buffs.Count: > 0 } rules) return;
        var curse = (int)(time / 8f) % 2 != 0;
        var index = 0;
        for (var i = 0; i < rules.Buffs.Count; i++)
            if (rules.Buffs[i].Curse == curse) { index = i; break; }
        var phase = time % 8f;
        var lamp = w.Lamps[0];
        lamp.Buff = w.Hero.LampBuff = index;
        lamp.Burn = phase < 5f ? rules.Burn * (1f - phase / 5f) : 0f;
        w.Hero.LampBuffTime = phase < 5f ? rules.Linger : rules.Linger * Math.Clamp((8f - phase) / 3f, 0f, 1f);
        if (_scene != index)
        {
            _scene = index;
            _app.Log.Info($"PREVIEW lantern-buff id={rules.Buffs[index].Id} curse={curse}");
        }
    }

    // ── 안개 장면(9절 --preview fog) ───────────────────────────────

    private static string FogSceneName(int scene) => scene switch
    {
        0 => "① 뒷벽 앞", 1 => "② 문 앞", 2 => "③ 기둥 옆", 3 => "④ 시야 경계", 4 => "⑤ 앞 턱 앞", _ => "⑥ 어두운 바닥",
    };

    /// <summary>
    /// 장면 자리(하위 칸 좌표 — 맵 크기 N 에 맞춰 비례, 대성당 40×40 기준으로 고름). 적은 정의의 첫 적(원거리 장면은 이름에 <c>bow</c>·<c>archer</c> 가 든 적)을 쓴다.
    /// 적 정의가 없으면(WP4 데이터 전) 주인공·땅·벽만 보인다.
    /// </summary>
    private void SetupFogScene(World w, int scene)
    {
        var grid = w.Arena!;
        var n = grid.Size;
        var iso = grid.Iso;
        Vector2 T(float tx, float ty) => iso.ToWorld(new TileCoord(tx * n / 40f, ty * n / 40f));
        w.Enemies.Clear();
        _renderer?.Fx.Clear();
        var radius = w.Lighting.HeroLightRadius > 0 ? w.Lighting.HeroLightRadius : 420f;
        var (hero, enemies) = scene switch
        {
            0 => (T(14, 3), new[] { T(11, 1.5f), T(17, 1.5f) }),
            1 => (T(4, 19.5f), new[] { T(-3, 19.5f), T(-3, 12f) }),
            2 => (T(11.5f, 18.5f), new[] { T(16.5f, 18.5f) }),
            3 => (T(19.5f, 19.5f), new[] { T(19.5f, 19.5f) + new Vector2(radius + 10f, 0), T(19.5f, 19.5f) + new Vector2(-(radius - 20f), 0), T(19.5f, 19.5f) + new Vector2(0, 30f) }),
            4 => (T(34, 26), new[] { T(36, 30) }),
            _ => (T(19.5f, 19.5f), new[] { T(19.5f, 19.5f) + new Vector2(radius - 60f, 0) }),
        };
        w.Hero.Pos = w.Hero.PrevPos = hero;
        var def = PickEnemy(scene == 1);
        if (def is null) return;
        foreach (var p in enemies)
        {
            var e = w.Enemies.Add();
            e.Def = def;
            e.Pos = e.PrevPos = p;
            e.Radius = def.Radius ?? def.Sprites.Def.BaseRadius * def.Scale;
            e.Life = LifeState.Active;
            e.Visual = new EnemyVisual { AlphaMul = 1f };
            e.Facing = Vector2.Normalize(hero - p + new Vector2(0.001f, 0));
            e.Anim.Play(ClipKind.Idle, loop: true);
            e.BodyTop = def.Sprites.Def.BodyHeight * def.Scale;
        }
    }

    private EnemyDef? PickEnemy(bool ranged)
    {
        var all = _app.Defs.Enemies.All;
        if (ranged)
            foreach (var e in all)
                if (e.Id.Contains("bow", StringComparison.Ordinal) || e.Id.Contains("archer", StringComparison.Ordinal)) return e;
        return all.Count > 0 ? all[0] : null;
    }

    private void LogFog(World w)
    {
        var s = _renderer!.LastStats;
        var hidden = _app.Options.Reveal ? 0 : s.EnemiesHidden;
        _app.Log.Info(string.Create(CultureInfo.InvariantCulture,
            $"FOG stage_tick={w.Tick} in_sight={s.InSight} explored={s.Explored} enemies_drawn={s.EnemiesDrawn} enemies_hidden={hidden} reveal={(_app.Options.Reveal ? 1 : 0)}"));
    }

    // ── 도우미 ────────────────────────────────────────────────

    private static Primitives Prim(RenderContext rc) =>
        (rc as GameRenderContext ?? throw new InvalidOperationException("RenderServices.CreateContext 의 맥락이 아니다")).Primitives;

    /// <summary>가상 960×540 → PresentRT(레터박스) 행렬.</summary>
    private static Matrix VirtualToPresent(RenderContext rc)
    {
        var lb = PresentMath.Letterbox(new Int2(rc.PresentSize.X, rc.PresentSize.Y));
        var k = lb.Width / 960f;
        return Matrix.CreateScale(k) * Matrix.CreateTranslation(lb.X0, lb.Y0, 0f);
    }

    public void Dispose()
    {
        _renderer?.Dispose();
        _renderer = null;
        _mapRT?.Dispose();
        _mapRT = null;
    }
}
