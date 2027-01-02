using DiabloDefenceRemastered.Core.Assets;

namespace DiabloDefenceRemastered.Core.Art;

/// <summary>그림 하나 × 변종 하나(아틀라스는 그 변종 페이지들, grid 는 파일 하나).</summary>
public readonly record struct SpriteUse(SpriteDef Sprite, string Variant);

/// <summary>
/// 액트 또는 층 시작 때 미리 읽을 그림. 같은 층의 방에서는 공통 그림을 다시 읽지 않는다.
/// <list type="bullet">
/// <item>그림 묶음: 그 액트에서 나올 수 있는 적(<c>StageReach.Enemies</c> — 구간 가중치·이벤트·소환·분열·호위)의 (묶음 × 변종)과 주인공 직업 묶음·겉모습 묶음(겉모습 키를 주면 그 벌·대신 벌만 — 2026-11-23), 상인 묶음 전부(원색, v0.9.1).</item>
/// <item>묶음에 들지 않은 그림(무기·이펙트·투사체·획득물·아이콘·보상 물체)은 모두 원색으로.</item>
/// <item>맵: 그 액트 방 맵 풀의 모든 맵(일반·정예·보스) + <c>mirror: true</c> 인 맵의 거울판(<c>&lt;art&gt;@m</c>, v0.8.1).</item>
/// </list>
/// 액트가 없으면(미리보기·방 없는 시험) 모든 묶음의 모든 변종.
/// </summary>
public static class ActPreload
{
    /// <summary>층을 나누지 않는 길과 액트도 자기 방에 나오는 보스만 읽는다. 스테이지 없는 전체 미리보기는 모두 읽는다.</summary>
    public static bool HasBoss(StageDef? stage, int floor, string id) =>
        stage is null || stage.Rooms.Any(r => (floor == 0 || r.Floor == floor) && (r.Boss?.Id == id || r.Miniboss?.Id == id));

    /// <summary>현재 층과 시간이 겹치는 생성 구간·이벤트만 남긴다. 소환·분열·호위는 원래대로 StageReach가 추적한다.</summary>
    public static StageDef ForFloor(StageDef stage, int floor)
    {
        if (floor <= 0) return stage;
        var rooms = stage.Rooms.Where(r => r.Floor == floor).ToArray();
        if (rooms.Length == 0) return stage;
        bool Overlaps(SpawnIntervalDef iv) => iv.During is not null
            ? rooms.Any(r => r.Kind == RoomKind.Boss)
            : rooms.Any(r => (iv.From?.Seconds ?? 0f) < (r.To?.Seconds ?? float.PositiveInfinity)
                          && (iv.To?.Seconds ?? float.PositiveInfinity) > r.From.Seconds);
        return stage with
        {
            Rooms = rooms,
            SpawnIntervals = stage.SpawnIntervals.Where(Overlaps).ToArray(),
            Events = stage.Events.Where(e => e.At is not { } at || rooms.Any(r =>
                at.Seconds >= r.From.Seconds && at.Seconds < (r.To?.Seconds ?? float.PositiveInfinity))).ToArray()
        };
    }

    /// <param name="lookKey">주인공 겉모습 키(2026-11-23) — 주면 그 벌과 대신 쓸 벌(<c>look</c>)만, null 이면 아홉 벌 모두. 나머지는 게임이 장비가 바뀔 때 읽는다.</param>
    public static IReadOnlyList<SpriteUse> Sprites(GameDefs defs, StageDef? stage, HeroClassDef? hero, string? lookKey = null) =>
        Sprites(defs, stage, hero, out _, lookKey);

    /// <summary>숲길의 문지기처럼 방 목록에 없는 적도 포함해 이번 층에 체력 막대가 필요한지 함께 판정한다.</summary>
    public static IReadOnlyList<SpriteUse> Sprites(GameDefs defs, StageDef? stage, HeroClassDef? hero, out bool needsBossBar, string? lookKey = null)
    {
        needsBossBar = stage is null;
        var inSets = new HashSet<string>(StringComparer.Ordinal);
        foreach (var set in defs.SpriteSets.All)
            foreach (var clip in Clips(set)) inSets.Add(clip.Id);

        var uses = new List<SpriteUse>();
        var seen = new HashSet<(string, string)>();
        void Add(SpriteDef sprite, string variant)
        {
            if (seen.Add((sprite.Id, variant))) uses.Add(new SpriteUse(sprite, variant));
        }
        void AddSet(SpriteSetDef set, string variant)
        {
            foreach (var clip in Clips(set)) Add(clip, variant);
        }

        if (stage is null)
            foreach (var set in defs.SpriteSets.All)
                foreach (var v in set.Variants) AddSet(set, v);
        else
        {
            if (hero is not null)
            {
                AddSet(hero.Sprites.Def, "");
                // 겉모습 아홉 벌(v0.9.1 V10, 6.19) — 상인에게 산 장비로 방 안에서 바뀐다. 키를 주면(2026-11-23 — 4배 그림이면 벌마다 약 170MB) 지금 벌과 대신 쓸 벌만
                foreach (var (key, look) in hero.Looks)
                    if (lookKey is null || key == lookKey || key == hero.Look)
                        if (look.IsBound) AddSet(look.Def, "");
            }
            foreach (var enemy in StageReach.Enemies(stage, defs))
            {
                needsBossBar |= enemy.ShowBossBar;
                AddSet(enemy.Sprites.Def, enemy.Variant);
                if (enemy.BrokenGuardSprites is { } broken) AddSet(broken.Def, enemy.Variant);
            }
            // 상인 묶음(v0.9 — 방 안 상인·문 위 아이콘·상인 창 머리). 어느 액트에서 나올지는 문 뽑기가 정하므로 모두(셋)
            foreach (var m in defs.Merchants.All)
                if (m.Sprite is { } ms) AddSet(ms.Def, "");
        }
        foreach (var sprite in defs.Sprites.All)
            if (!inSets.Contains(sprite.Id)) Add(sprite, "");
        return uses;
    }

    /// <summary>판 밖 화면에서 쓰는 그림 폴더가 아닌 것(투사체·이펙트·겹침·몬스터) — <see cref="MenuSprites"/> 가 뺀다.</summary>
    private static readonly string[] PlayOnlyFolders = ["own/heroes/", "d1/missiles/", "d2/missiles/", "d2/overlays/", "d1/monsters/"];

    /// <summary>
    /// 판 밖(타이틀·직업 고르기·마을·결과) 미리 읽기(2026-11-23 — 시작 로딩을 줄임): 묶음에 들지 않은 그림 중 투사체·이펙트·겹침을 뺀 것(타이틀·로고·아이콘·아이템·UI).
    /// 예전에는 시작 때 모든 묶음의 모든 변종(4배 그림이면 약 4.4GB)을 읽었다. 판을 열면 <see cref="Sprites"/> 가 그 액트 목록으로 바꾼다.
    /// </summary>
    public static IReadOnlyList<SpriteUse> MenuSprites(GameDefs defs)
    {
        var inSets = new HashSet<string>(StringComparer.Ordinal);
        foreach (var set in defs.SpriteSets.All)
            foreach (var clip in Clips(set)) inSets.Add(clip.Id);
        return defs.Sprites.All
            .Where(s => !inSets.Contains(s.Id) && !PlayOnlyFolders.Any(f => s.File.StartsWith(f, StringComparison.Ordinal)))
            .Select(s => new SpriteUse(s, ""))
            .ToList();
    }

    /// <summary>액트 방 맵 풀(+ 거울판). 액트가 없으면 빈 목록.</summary>
    public static IReadOnlyList<MapDef> Maps(StageDef? stage)
    {
        var maps = new List<MapDef>();
        if (stage is null) return maps;
        void Add(MapDef m)
        {
            if (maps.Exists(x => ReferenceEquals(x, m) || x.Id == m.Id)) return;
            maps.Add(m);
            if (m.Mirrored is { } mirror) maps.Add(mirror);
        }
        foreach (var m in stage.RoomMaps.Normal) Add(m.Def);
        foreach (var m in stage.RoomMaps.Elite) Add(m.Def);
        if (stage.RoomMaps.Boss is { } boss) Add(boss.Def);
        if (stage.RoomMaps.Passage is { } passage) Add(passage.Def);
        return maps;
    }

    /// <summary>미리 읽을 그림 파일(자원 뿌리 기준 — 아틀라스는 메타의 페이지 수가 있어야 정하므로 원색 첫 페이지와 메타만, 페이지는 읽는 쪽이 메타로 늘린다).</summary>
    public static IEnumerable<string> PrimaryFiles(SpriteUse use) =>
        use.Sprite.Source == SpriteSource.Atlas
            ? [SpriteMeta.MetaFile(use.Sprite.File), SpriteMeta.PageFile(use.Sprite.File, 0, use.Variant)]
            : [use.Sprite.File];

    /// <summary>묶음의 클립과 몸짓 그림들(게임이 묶음 하나를 나중에 읽을 때).</summary>
    public static IEnumerable<SpriteDef> SetSprites(SpriteSetDef set) => Clips(set).Distinct();

    private static IEnumerable<SpriteDef> Clips(SpriteSetDef set)
    {
        foreach (var kind in Enum.GetValues<ClipKind>())
            if (set.Clips.Get(kind) is { } clip) yield return clip.Sprite.Def;
        foreach (var pose in set.Poses) yield return pose.Def;
    }
}
