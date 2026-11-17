namespace DiabloDefenceRemastered.Core.Defs;

public enum BlendKind : byte { Alpha, Additive }

/// <summary>표시 이펙트 <c>effects[]</c> (설계서 6.4). 크기는 scale(고정 배율) 또는 fit_radius(배율 1 일 때 덮는 반경) 중 하나.</summary>
public sealed record EffectDef : IDef
{
    public required string Id { get; init; }
    public DefRef<SpriteDef>? Sprite { get; init; }
    /// <summary>[처음, 끝] 프레임 번호(1부터, 끝 포함).</summary>
    public int[]? Frames { get; init; }
    public bool Loop { get; init; }
    public float FrameTime { get; init; } = 0.06f;
    public Rgb Tint { get; init; } = Rgb.White;
    public float? Scale { get; init; }
    public float? FitRadius { get; init; }
    public float Alpha { get; init; } = 1f;
    public BlendKind Blend { get; init; } = BlendKind.Alpha;
    public EffectLightDef? Light { get; init; }
    public ShakeDef? Shake { get; init; }
    /// <summary>코드로 그리는 예고(<c>"warning_circle"</c>, <c>"warning_line"</c>). 있으면 sprite 없음.</summary>
    public string? Procedural { get; init; }
    /// <summary>반복 이펙트의 "솟음" 구간: 이 프레임을 한 번 재생한 뒤 본 sprite·frames 를 반복한다(화염벽 firewal1 → firewal2).</summary>
    public EffectIntroDef? Intro { get; init; }
    /// <summary>장판 안에 조각 여러 개 찍기(표시만, 시뮬레이션과 무관).</summary>
    public ScatterDef? Scatter { get; init; }
}

public sealed record EffectIntroDef
{
    public required DefRef<SpriteDef> Sprite { get; init; }
    /// <summary>[처음, 끝] 프레임 번호(1부터, 끝 포함). 없으면 그림 전체.</summary>
    public int[]? Frames { get; init; }
}

/// <summary>조각 수 = max(min, round(반경 / per_radius)) + (center 면 가운데 1). 자리·시작 프레임 = StableHash(장판 ID, i).</summary>
public sealed record ScatterDef
{
    public float PerRadius { get; init; }
    public int Min { get; init; }
    public bool Center { get; init; }
}

public sealed record EffectLightDef
{
    public Rgb Color { get; init; } = Rgb.White;
    public float RadiusMul { get; init; } = 1f;
    /// <summary>없으면 이펙트가 살아 있는 동안.</summary>
    public float? Duration { get; init; }
    /// <summary>입자 종류(2026-11-17 — 생길 때 튀는 것·장판이 내는 것·포탈 둘레). 없으면 입자 없음.</summary>
    public LightFx Fx { get; init; }
}

/// <summary>
/// 빛에 딸린 입자 종류(2026-11-17 사용자 요청 "투사체·포탈을 광원·파티클로", JSON <c>light.fx</c>). 그리기 전용 — 시뮬레이션과 무관.
/// 예전엔 빛 색으로 불/번개를 짐작했는데 서리·독·비전도 전기로 보여 정의에 직접 적는다.
/// </summary>
public enum LightFx : byte
{
    /// <summary>입자 없음(그림 모양 빛·점 빛은 그대로).</summary>
    None,
    /// <summary>불: 꼬리 불씨가 떠오름, 맞으면 불티.</summary>
    Embers,
    /// <summary>번개: 꼬리 없이 둘레 지지직, 맞으면 갈라지는 전기 줄기.</summary>
    Arcs,
    /// <summary>서리: 얼음 가루가 흩날려 떨어짐, 맞으면 얼음 조각.</summary>
    Frost,
    /// <summary>비전: 둘레를 도는 빛점 꼬리, 맞으면 빛점 고리가 퍼짐.</summary>
    Arcane,
    /// <summary>독: 방울이 떨어짐, 맞으면 튀김.</summary>
    Poison,
    /// <summary>먼지: 잿빛 먼지가 느리게 퍼짐.</summary>
    Dust,
    /// <summary>바람: 화살 뒤 짧고 엷은 줄.</summary>
    Wind,
    /// <summary>포탈: 빛점이 둘레를 돌며 빨려 들어가 떠오름(열려 있는 동안 계속).</summary>
    Portal,
}

/// <summary>투사체 <c>projectiles[]</c> (설계서 6.4, 기획 13.7). 반경 = 맞음 판정 원.</summary>
public sealed record ProjectileDef : IDef
{
    public required string Id { get; init; }
    public required DefRef<SpriteDef> Sprite { get; init; }
    public Rgb Tint { get; init; } = Rgb.White;
    public float Scale { get; init; } = 1f;
    public BlendKind Blend { get; init; } = BlendKind.Alpha;
    public float Radius { get; init; }
    /// <summary>없으면 쏘는 쪽(무기 레벨 표)이 준다.</summary>
    public float? Speed { get; init; }
    /// <summary>유도 회전율(°/s, 0 = 직선).</summary>
    public float TurnRate { get; init; }
    /// <summary>사거리(px). lifetime 과 둘 중 하나 이상.</summary>
    public float? Range { get; init; }
    public float? Lifetime { get; init; }
    public bool BlockedByObstacles { get; init; } = true;
    public int Pierce { get; init; } = 1;
    public ExplosionDef? Explosion { get; init; }
    public EffectRef? HitEffect { get; init; }
    /// <summary>투사체가 끝날 때(맞음·사거리 끝·장애물) 그 자리에 남기는 장판(산성 침). 피해는 쏜 적의 배율로 발사 순간에 굳힌다(5.2). 처리 WP3.</summary>
    public GroundHazardDef? OnEnd { get; init; }
    /// <summary>
    /// 주인공 쪽 맞음 판정 반경(v0.9.4, 6.20 ⑤ — 계약, 기획 38.1 ①·열린 질문 57). 있으면 <c>HitHero</c> 가 주인공 몸 반경 대신 이 값을 쓴다(보스·중간 보스 탄 6).
    /// 그림·장애물·<c>on_end</c>·적 쪽 판정은 그대로.
    /// </summary>
    public float? HeroHitRadius { get; init; }
    /// <summary>날아가는 동안 내는 빛(2026-11-13 — 셰이더 빛이 바닥·벽에 비춤). 없으면 빛 없음. 그리기만 바뀐다.</summary>
    public CarriedLightDef? Light { get; init; }
}

/// <summary>들고 다니는 빛(투사체·적 몸, 2026-11-13): 색·반경(px)·세기·바닥에서 뜬 높이(px — 셰이더 빛의 3D 거리).</summary>
public sealed record CarriedLightDef
{
    public Rgb Color { get; init; } = Rgb.White;
    public float Radius { get; init; } = 120f;
    public float Intensity { get; init; } = 1f;
    public float Height { get; init; } = 40f;
    /// <summary>입자 종류(투사체 꼬리 — 2026-11-17). 없으면 입자 없음. 적 몸 빛에는 쓰지 않는다.</summary>
    public LightFx Fx { get; init; }
}

/// <summary>
/// 장판 명세(<c>ground_hazard</c> 부품과 같은 모양): 이펙트·반경·지속·틱 간격·틱 피해·동시 상한 묶음.
/// WP4 의 <c>ground_hazard</c> 부품 매개변수는 이 record 를 그대로 쓰거나 같은 키 이름을 쓴다(설계서 11.3).
/// </summary>
public sealed record GroundHazardDef
{
    public EffectRef? Effect { get; init; }
    public float Radius { get; init; }
    public float Duration { get; init; }
    /// <summary>틱 간격(초).</summary>
    public float Tick { get; init; }
    /// <summary>틱마다 피해(기본 피해, 배율 전).</summary>
    public float Damage { get; init; }
    public string? CapGroup { get; init; }
    public int Cap { get; init; }
}

/// <summary>폭발. 반경은 쏘는 쪽이 주면 그 값, 아니면 여기 radius. 둘 다 없으면 검증 오류.</summary>
public sealed record ExplosionDef
{
    public float DamageMul { get; init; } = 1f;
    public float? Radius { get; init; }
    public EffectRef? Effect { get; init; }
}
