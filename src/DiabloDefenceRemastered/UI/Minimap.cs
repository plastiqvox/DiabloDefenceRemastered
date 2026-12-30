using DiabloDefenceRemastered.Loading;
using DiabloDefenceRemastered.Rendering;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;

namespace DiabloDefenceRemastered.UI;

/// <summary>
/// 미니맵 가림(8.2 "가 본 곳만", 순수 함수): 픽셀 (x, y) 의 가운데 월드 점 <c>((x + 0.5) / p, (y + 0.5) / p)</c>(p = 월드 px 당 그림 픽셀 — 1/16, AI 확대 그림이면 그 배)가
/// 가 본 칸이면 원래 색, 아니면 투명. <paramref name="explored"/> 가 null 이면 그대로 복사(<c>--reveal</c>·시야 없음).
/// </summary>
public static class MinimapMask
{
    public static void Apply(ReadOnlySpan<Color> source, Span<Color> into, int width, float pixelsPerWorld, Func<Vector2, bool>? explored)
    {
        if (explored is null)
        {
            source.CopyTo(into);
            return;
        }
        var inv = 1f / pixelsPerWorld;
        for (var i = 0; i < source.Length; i++)
        {
            var src = source[i];
            if (src.A == 0)
            {
                into[i] = src;
                continue;
            }
            var x = i % width;
            var y = i / width;
            into[i] = explored(new Vector2((x + 0.5f) * inv, (y + 0.5f) * inv)) ? src : Color.Transparent;
        }
    }
}

/// <summary>
/// 미니맵 지형 모양 한 곳(방 구조 개편 1단계, 기획 40.7 — 2026-11-18). 원작 자동 지도처럼 **어두운 바닥 위 밝은 벽 선**: 빈 바닥이 아니라 구조가 눈에 먼저 들게,
/// 흰 주인공 점이 바닥과 대비되게. 벽은 하위 칸 둘레로 넓혀 화면 3px 안팎, 둘레는 더 굵고 조금 어둡게, 창살 철책·석관(걷기만 막음)은 푸른 회색으로 벽과 가른다.
/// </summary>
public static class MinimapStyle
{
    /// <summary>지형 그림 해상도(월드 px 당 그림 픽셀) — 미니맵 축척(1/16)의 두 배로 그려 큰 창에서도 선이 또렷하게.</summary>
    public const float PixelsPerWorld = 1f / 8f;

    /// <summary>칸 둘레로 넓히는 굵기(하위 칸). 하위 한 줄 벽 = 미니맵 약 1.8px → 벽 0.35 로 약 3px, 둘레 0.55 로 약 3.6px.</summary>
    public static MinimapStroke Stroke { get; } = new(Wall: 0.35f, Border: 0.55f, Pillar: 0.3f, WalkOnly: 0.25f);

    public static readonly Rgb Floor = new(63, 52, 40);
    public static readonly Rgb Wall = new(212, 178, 122);
    public static readonly Rgb Border = new(172, 134, 85);
    public static readonly Rgb Pillar = new(230, 195, 131);
    public static readonly Rgb WalkOnly = new(130, 144, 161);

    public static Color ColorOf(MinimapKind kind) => kind switch
    {
        MinimapKind.Floor => Floor.ToXna(),
        MinimapKind.Wall => Wall.ToXna(),
        MinimapKind.Border => Border.ToXna(),
        MinimapKind.Pillar => Pillar.ToXna(),
        MinimapKind.WalkOnly => WalkOnly.ToXna(),
        _ => Color.Transparent,
    };

    // 방에 들어올 때 한 번만 지형에 음영을 굽는다. 탐험 가림은 이 그림 위에 적용한다.
    internal static Color[] Engrave(MinimapKind[] kinds, int width)
    {
        var pixels = new Color[kinds.Length];
        for (var i = 0; i < pixels.Length; i++)
        {
            var kind = kinds[i];
            if (kind == MinimapKind.Outside) continue;
            var x = i % width;
            var y = i / width;
            var above = i >= width ? kinds[i - width] : MinimapKind.Outside;
            var below = i + width < kinds.Length ? kinds[i + width] : MinimapKind.Outside;
            var color = ColorOf(kind);
            if (kind == MinimapKind.Floor)
            {
                // 등각 바닥 줄눈과 벽 바로 아래의 그늘.
                if (above > kind) color = new Color(29, 22, 17);
                else if ((x + 2 * y) % 16 == 0 || (x - 2 * y) % 16 == 0) color = new Color(49, 39, 30);
            }
            else if (above != kind) color = Color.Lerp(color, new Color(255, 229, 177), 0.55f);
            else if (below != kind) color = Color.Lerp(color, new Color(36, 23, 12), 0.65f);
            pixels[i] = color;
        }
        return pixels;
    }
}

/// <summary>미니맵 표식 하나(월드 px, 색, 아이콘 칸 크기). 일반 적은 작은 점이다.</summary>
public readonly record struct MinimapDot(Vector2 World, Rgb Color, float Size, MinimapSymbol Symbol = MinimapSymbol.Dot);

/// <summary>
/// 미니맵 (설계서 8.2, 기획 12.1). 월드 ÷ 16 축척, 오른쪽 위 HUD 아래. <see cref="IWorldBound"/> — 방마다 그 방 맵으로 다시 만든다(7.11).
/// <para>표시 규칙(<see cref="CollectDots"/>, 순수 함수): 주인공 방향 화살표, 중간 보스·보스 붉은 해골·상자·보상 물체는 늘,
/// 정예·우두머리 파란 마름모와 일반 적 붉은 점은 <c>FogMath.EnemyAlpha &gt; 0</c> 일 때만(<c>--reveal</c> 이면 늘),
/// 방 보급(<c>Pickup.SupplyRoom</c>)은 흰 물품 아이콘으로 늘, 정리 단계에서는 남은 적 모두 붉은 작은 점,
/// 문 단계에서는 열린 출구 문 가운데에 보상 색 문·계단 아이콘. 물체는 색뿐 아니라 실루엣으로 구분한다.</para>
/// <para>지형(단계 2 — 10.2 "미니맵 기억"): 방에 들어갈 때 그 방 배치 격자로 지형 그림을 만들어(<see cref="MinimapTerrain"/>·<see cref="MinimapStyle"/> — 2026-11-18 부터.
/// 그 전에는 가져오기가 구운 <c>minimap.png</c> 를 읽었다) 픽셀을 CPU 배열로 한 벌 두고,
/// <c>World.Visibility.ExploredVersion</c> 이 바뀐 프레임에만 가 본 칸의 픽셀만 남긴 배열을 <c>SetData</c> 한다(<see cref="MinimapMask"/>, 8.2).
/// <c>--reveal</c>·시야 없는 월드는 그림 그대로. 배치 격자가 없는 월드(맵 없는 시험 월드)는 어두운 판만.</para>
/// </summary>
public sealed class Minimap(AppServices app) : IWorldBound
{
    /// <summary>월드 px → 미니맵 px.</summary>
    public const float Scale = 1f / 16f;
    public const float Alpha = 0.75f;

    private readonly List<MinimapDot> _dots = [];
    private World? _world;
    private Texture2D? _texture;
    private Color[]? _source;
    private Color[]? _shown;
    private bool _loadTried;
    private int _shownVersion = -1;
    private CombatFade _fade = new();

    public bool Visible { get; set; } = true;
    internal Vector2 PlayerFacing { get; set; }

    public void Attach(World world)
    {
        _world = world;
        _dots.Clear();
        _texture?.Dispose();
        _texture = null;
        _source = null;
        _shown = null;
        _loadTried = false;
        _shownVersion = -1;
        _fade = new();
        if (Visible && app.Art is ArtServices art)
        {
            EnsureTexture(art.Store.Device, world);
            RefreshMask(world);
        }
    }

    private void EnsureTexture(GraphicsDevice device, World world)
    {
        if (_loadTried) return;
        _loadTried = true;
        if (world.Arena is not { } grid) return;
        var width = Math.Max(1, (int)MathF.Round(world.MapSize.X * MinimapStyle.PixelsPerWorld));
        var height = Math.Max(1, (int)MathF.Round(world.MapSize.Y * MinimapStyle.PixelsPerWorld));
        var kinds = MinimapTerrain.Render(grid, width, height, MinimapStyle.Stroke);
        _source = MinimapStyle.Engrave(kinds, width);
        _texture = new Texture2D(device, width, height);
        _shown = new Color[_source.Length];
    }

    private void RefreshMask(World world)
    {
        if (_texture is null || _source is null || _shown is null) return;
        var vis = world.Visibility;
        var all = app.Options.Reveal || !vis.Enabled;
        var version = all ? int.MaxValue : vis.ExploredVersion;
        if (version == _shownVersion) return;
        _shownVersion = version;
        var pixelsPerWorld = world.MapSize.X > 0 ? _texture.Width / world.MapSize.X : Scale;
        MinimapMask.Apply(_source, _shown, _texture.Width, pixelsPerWorld, all ? null : p =>
        {
            var c = vis.CellOf(p);
            return vis.IsExplored(c.X, c.Y);
        });
        _texture.SetData(_shown);
    }

    /// <summary>작은 방은 한눈에, 넓은 맵은 같은 축척으로 주인공 주변만 보인다.</summary>
    public static Vector2 SizeOf(World world) => Vector2.Min(world.MapSize * Scale, new Vector2(144, 76));

    /// <summary>
    /// 이번 프레임 표식(그리는 순서: 문·보급·상자 → 적 → 주인공 — 주인공이 맨 위). <paramref name="reveal"/> = <c>--reveal</c>.
    /// </summary>
    public static void CollectDots(World world, bool reveal, List<MinimapDot> into)
    {
        into.Clear();
        var room = world.Room;

        // 열린 출구 문(문 단계 — 보상 색, 계단은 흰색)
        if (room is { Phase: RoomPhase.Doors } && world.Arena is { } arena)
            foreach (var exit in room.Exits)
                if (world.Gates.TryGetValue(exit.GateId, out var zone) && zone.Cells.Count > 0)
                {
                    var sum = Vector2.Zero;
                    foreach (var cell in zone.Cells) sum += arena.Iso.CellCenter(cell.X, cell.Y);
                    into.Add(new MinimapDot(sum / zone.Cells.Count, exit.Stairs ? Theme.White : RewardColor(exit.Reward), 15f, exit.Stairs ? MinimapSymbol.Stairs : MinimapSymbol.Door));
                }

        foreach (var p in world.Pickups.Items)
        {
            if (p.Removed || p.Emptied) continue;
            if (p.SupplyRoom is not null) into.Add(new MinimapDot(p.Pos, Theme.White, 12f, PickupSymbol(world, p)));
            else if (p.Reward is not null || p.GatesExit || p.Def.Kind == PickupKind.Chest)
                into.Add(new MinimapDot(p.Pos, p.Reward is { } reward ? RewardColor(reward) : Theme.Gold, 12f, PickupSymbol(world, p)));
        }

        // 상인 방 보상·문 단계에 서는 자리(WorldRenderer.MerchantSpot 와 같은 조건) — 금색 돈주머니.
        if (room is { Shop: { } shop, Phase: RoomPhase.Reward or RoomPhase.Doors })
            into.Add(new MinimapDot(shop.Place?.Stand ?? room.RewardSpot, MerchantColor, 14f, MinimapSymbol.Merchant));

        // 점화할 수 없는 횃불은 효과를 알아도 회색으로 둔다.
        foreach (var lamp in world.Lamps)
        {
            var color = lamp.Lit || lamp.Known ? Core.Sim.Heroes.Lantern.BuffDef(world, lamp.Buff)?.Color : null;
            var ink = lamp.Lit ? color ?? LampLitColor : lamp.CanKindle(world) ? color ?? LampReadyColor : Theme.Grey;
            into.Add(new MinimapDot(lamp.Pos, ink, lamp.Lit ? 12f : 10f, MinimapSymbol.Lantern));
        }

        var cleanup = room is { Phase: RoomPhase.Cleanup };
        foreach (var e in world.Enemies.Items)
        {
            if (e.Removed || e.Dead) continue;
            if (IsBoss(world, e))
            {
                into.Add(new MinimapDot(e.Pos, new Rgb(250, 95, 80), 14f, MinimapSymbol.Boss));
                continue;
            }
            var visible = reveal || FogMath.EnemyAlpha(world, e, world.Tick) > 0f;
            if (visible && e.Rank != EnemyRank.Normal)
                into.Add(new MinimapDot(e.Pos, new Rgb(110, 170, 255), 10f, MinimapSymbol.Elite));
            else if (visible || cleanup) into.Add(new MinimapDot(e.Pos, EnemyColor, 2.6f));
        }

        into.Add(new MinimapDot(world.Hero.Pos, Theme.White, 13f, MinimapSymbol.Player));
    }

    private static MinimapSymbol PickupSymbol(World world, Pickup pickup)
    {
        // 떨어진 강화 책도 Reward를 가지므로 닫힌 상자와 구분한다.
        if (pickup.Def.Kind == PickupKind.Chest && pickup.RewardStage != RewardPickupStage.Dropped) return MinimapSymbol.Chest;
        var reward = pickup.Reward ?? world.Defs.Rewards.All.FirstOrDefault(r => r.Object?.Id == pickup.Def.Id);
        if (reward?.Kind == RewardKind.WeaponBundle && pickup.RewardStage == RewardPickupStage.Closed) return MinimapSymbol.Chest;
        if (reward is not null) return RewardSymbol(reward);
        return pickup.Def.Kind switch
        {
            PickupKind.PotionStack or PickupKind.ManaPotionStack or PickupKind.RejuvPotionStack or PickupKind.Surge => MinimapSymbol.Potion,
            PickupKind.Gold => MinimapSymbol.Merchant,
            PickupKind.Xp => MinimapSymbol.Shards,
            _ => MinimapSymbol.Book,
        };
    }

    private static MinimapSymbol RewardSymbol(RewardDef reward) => reward.Kind switch
    {
        RewardKind.WeaponBundle => MinimapSymbol.Book,
        RewardKind.WeaponCards => reward.Cards is { PassivesOnly: true } ? MinimapSymbol.Potion : MinimapSymbol.Book,
        RewardKind.HealNextRoom => MinimapSymbol.Potion,
        RewardKind.Merchant => MinimapSymbol.Merchant,
        RewardKind.Shrine when reward.Shrine is { PickWeapon: > 0 } => MinimapSymbol.Book,
        RewardKind.Shrine => MinimapSymbol.Shrine,
        RewardKind.MetaShards => MinimapSymbol.Shards,
        _ => MinimapSymbol.Book,
    };

    /// <summary>보스 막대가 있는 적(중간 보스·보스).</summary>
    public static bool IsBoss(World world, Enemy e)
    {
        if (e.Def.ShowBossBar) return true;
        foreach (var b in world.BossBars)
            if (b.Id == e.Id) return true;
        return false;
    }

    internal static readonly Rgb EnemyColor = new(244, 80, 59);

    /// <summary>엘릭서(패시브 카드 — 2026-11-18) 색 = 초록 병 색조.</summary>
    public static readonly Rgb ElixirColor = new(120, 230, 140);
    /// <summary>상인 아이콘 색 — 금화 금색.</summary>
    public static readonly Rgb MerchantColor = new(255, 205, 70);
    /// <summary>방 등불 아이콘 색: 켜짐·켤 수 있음.</summary>
    public static readonly Rgb LampLitColor = new(255, 194, 95), LampReadyColor = new(199, 157, 96);

    /// <summary>보상 종류 색(문 아이콘·방 줄).</summary>
    public static Rgb RewardColor(RewardDef? reward) => reward?.Kind switch
    {
        RewardKind.WeaponCards => reward.Cards is { PassivesOnly: true } ? ElixirColor : Theme.WeaponBand,   // 2026-11-18 엘릭서 = 초록 병
        RewardKind.WeaponBundle => Theme.Gold,
        RewardKind.HealNextRoom => Theme.Red,
        RewardKind.Merchant => Theme.Gold,   // v0.9: 상인 색은 WP6 이 고름
        RewardKind.Shrine when reward.Shrine is { PickWeapon: > 0 } => new Rgb(255, 105, 101),
        RewardKind.Shrine => Theme.PassiveBand,
        RewardKind.MetaShards => new Rgb(190, 150, 255),   // 2026-11-15 영구 재화 — 연보라
        _ => Theme.Grey,
    };

    /// <summary>
    /// 오른쪽 위 금화 아래에 지도와 황동 틀을 함께 그린다. 표식은 탐험 가림과 별개다.
    /// </summary>
    public RectF? Draw(UiCanvas c, RenderContext rc, Vector2 topRight, List<RectF>? bodies = null)
    {
        if (!Visible || _world is not { } world) return null;
        var size = SizeOf(world);
        if (size.X <= 0f || size.Y <= 0f) return null;
        var origin = new Vector2(topRight.X - size.X - 6, topRight.Y + 1);
        var frameBox = new RectF(origin.X - 10, origin.Y - 4, origin.X + size.X + 10, origin.Y + size.Y + 4);
        var target = 1f;
        if (bodies is not null)
            foreach (var body in bodies) target = Math.Min(target, Hud.Clearance(frameBox, body));
        var opacity = .32f + .68f * _fade.Step(target, world.Tick);
        if ((app.Art as ArtServices)?.Store.Load("own/ui/hud-minimap.png") is { } frame)
            c.Texture(frame, new RectI(0, 0, frame.Width, frame.Height), frameBox, Rgb.White, opacity);
        else c.Fill(frameBox, Theme.Panel, 0.5f * Alpha * opacity);
        // 외곽 상자 윗부분은 벽 높이만큼 비어 있다. 실제 바닥 마름모를 틀 가운데에 맞춘다.
        origin.Y -= (world.Arena?.Iso.H ?? 0) * Scale * 0.5f;
        var map = new RectF(origin.X, origin.Y, origin.X + size.X, origin.Y + size.Y);
        EnsureTexture(rc.Device, world);
        RefreshMask(world);
        var travel = world.MapSize * Scale - size;
        var offset = Vector2.Clamp(world.Hero.Pos * Scale - size / 2, Vector2.Zero, travel);
        if (_texture is not null)
        {
            // 지형을 자른 실제 픽셀만큼 표식도 함께 옮긴다.
            const float ratio = MinimapStyle.PixelsPerWorld / Scale;
            var x = (int)MathF.Round(offset.X * ratio);
            var y = (int)MathF.Round(offset.Y * ratio);
            offset = new Vector2(x, y) / ratio;
            var src = new RectI(x, y, x + (int)MathF.Round(size.X * ratio), y + (int)MathF.Round(size.Y * ratio));
            c.Texture(_texture, src, map, Rgb.White, Alpha * opacity);
        }
        origin -= offset;
        CollectDots(world, app.Options.Reveal, _dots);
        var player = origin + world.Hero.Pos * Scale;
        // 적이 몰려도 출구와 보스 표식, 주인공의 방향이 묻히지 않도록 작은 점부터 그린다.
        foreach (var d in _dots)
            if (d.Symbol == MinimapSymbol.Dot) DrawMark(d);
        foreach (var d in _dots)
            if (d.Symbol != MinimapSymbol.Dot) DrawMark(d);
        return frameBox;

        void DrawMark(MinimapDot d)
        {
            var p = origin + d.World * Scale;
            if (d.Symbol == MinimapSymbol.Lantern) p += SeparateFromExit(d.World);
            // 근접한 적은 방위를 유지한 채 화살표 가장자리까지만 밀어낸다.
            if (d.Symbol is MinimapSymbol.Dot or MinimapSymbol.Elite or MinimapSymbol.Boss)
            {
                var delta = p - player;
                var clearance = 6f + d.Size * 0.35f;
                if (delta.LengthSquared() < clearance * clearance)
                    p = player + (delta == Vector2.Zero ? Vector2.UnitY : Vector2.Normalize(delta)) * clearance;
            }
            if (travel != Vector2.Zero && !map.Inflate(-d.Size / 2).Contains(p))
            {
                // 창 밖의 목적지와 정리할 적은 주인공에게서 본 방향으로 가장자리에 남긴다.
                if (d.Symbol == MinimapSymbol.Dot && world.Room?.Phase != RoomPhase.Cleanup) return;
                var inset = Vector2.Min(size / 2, new Vector2(d.Size / 2));
                var from = Vector2.Clamp(player, map.Min + inset, map.Max - inset);
                var delta = p - from;
                var edge = size / 2 - inset;
                var reach = edge - new Vector2(Math.Sign(delta.X), Math.Sign(delta.Y)) * (from - map.Center);
                var tx = delta.X == 0 ? 1f : reach.X / Math.Abs(delta.X);
                var ty = delta.Y == 0 ? 1f : reach.Y / Math.Abs(delta.Y);
                p = from + delta * Math.Min(tx, ty);
            }
            MinimapIconArt.Draw(c, rc, d.Symbol, p, d.Size, d.Color, PlayerFacing);
        }
    }

    // 출구 바로 옆 등불이 아치를 덮을 때만 등불 그림을 살짝 비킨다. 출구와 주인공 좌표는 고정한다.
    private Vector2 SeparateFromExit(Vector2 lamp)
    {
        foreach (var dot in _dots)
        {
            if (dot.Symbol is not (MinimapSymbol.Door or MinimapSymbol.Stairs)) break;
            var delta = (lamp - dot.World) * Scale;
            var distance = delta.Length();
            if (distance < 10f)
                return (distance > 0f ? delta / distance : Vector2.UnitY) * (10f - distance);
        }
        return Vector2.Zero;
    }
}
