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
    /// <summary>코드로 그리는 효과(<c>"warning_circle"</c>, <c>"warning_line"</c>, <c>"strike"</c>, <c>"lightning_arc_hit"</c>, <c>"teleport"</c>). 있으면 sprite 없음.</summary>
    public string? Procedural { get; init; }
    /// <summary>반복 이펙트의 "솟음" 구간: 이 프레임을 한 번 재생한 뒤 본 sprite·frames 를 반복한다(화염벽 firewal1 → firewal2).</summary>
    public EffectIntroDef? Intro { get; init; }
    /// <summary>설치형 머리가 쏠 때 한 번 재생하는 공격 그림(2026-11-18 하이드라 — 디아2 HX A1). 끝나면 본 그림 반복으로 돌아간다. 방향은 쏜 쪽.</summary>
    public EffectIntroDef? Attack { get; init; }
    /// <summary>장판 안에 조각 여러 개 찍기(표시만, 시뮬레이션과 무관).</summary>
    public ScatterDef? Scatter { get; init; }
}

public sealed record EffectIntroDef
{
    public required DefRef<SpriteDef> Sprite { get; init; }
    /// <summary>[처음, 끝] 프레임 번호(1부터, 끝 포함). 없으면 그림 전체.</summary>
    public int[]? Frames { get; init; }
    /// <summary>프레임 시간(초, <c>attack</c> 만 — 없으면 본 이펙트 값). 쏘는 간격보다 짧아야 동작이 끝까지 보인다.</summary>
    public float? FrameTime { get; init; }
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
    /// <summary>빛 세기 배율(2026-11-29 사용자 "불 마법 맞았을 때 광원이 너무 눈이 아픔" — 자주 터지는 타격 불꽃은 낮게). 바닥 빛(FloorStamp)에도 곱한다.</summary>
    public float Intensity { get; init; } = 1f;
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
    /// <summary>블랙애시 불화살. 화살촉과 연기·불티를 함께 그린다.</summary>
    AshArrow,
    /// <summary>뼈의 군주 영혼 구체. 구면과 흐르는 마력을 함께 그린다.</summary>
    SoulOrb,
}

/// <summary>투사체 <c>projectiles[]</c> (설계서 6.4, 기획 13.7). 반경 = 맞음 판정 원.</summary>
public sealed record ProjectileDef : IDef
{
    public required string Id { get; init; }
    /// <summary>
    /// 날아가는 그림. 없으면 그림 없음(2026-12-04 — 코드로만 그리는 투사체: 바람 회오리 <c>WhirlwindArt</c>. 예전엔 필수라 쓰지 않는 원작 그림을 형식상 걸었다).
    /// </summary>
    public DefRef<SpriteDef>? Sprite { get; init; }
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
    /// <summary>
    /// 날아가며 자식 투사체를 뿌림(2026-11-17 디아2 프로즌 오브 — 주인공 쪽만). 있으면 이 투사체는 적을 맞히지 않는 운반체다(피해는 자식이).
    /// </summary>
    public EmitDef? Emit { get; init; }
    /// <summary>
    /// 지나가며 둘레 적을 지짐(2026-12-24 볼 라이트닝 — 주인공 쪽만). 있으면 이 투사체는 몸으로 적을 맞히지 않고, 끝에서 <see cref="Explosion"/> 으로 터진다.
    /// </summary>
    public ZapDef? Zap { get; init; }
    /// <summary>
    /// 점이 아니라 바닥을 쓸고 나아가는 넓은 날(2026-12-24 아르켄 검기 — 적 쪽만). 있으면 반경 대신 이 호로 맞히고, 벽과 기둥은 닿은 폭만 끊는다
    /// (<c>blocked_by_obstacles</c> 는 끈다). 자리와 모양은 <c>BladeWave</c>.
    /// </summary>
    public WaveDef? Wave { get; init; }
    /// <summary>떨어지는 그림(2026-11-17 디아2 메테오 — 그리기 전용): 수명 동안 이 그림이 위에서 투사체 자리로 내려온다.</summary>
    public FallDef? Fall { get; init; }
    /// <summary>서서 때릴 때 그림(2026-11-18 골렘 — 쫓기 움직임이 멈춰 있을 때, 그리기 전용). 없으면 늘 <see cref="Sprite"/>.</summary>
    public DefRef<SpriteDef>? AttackSprite { get; init; }
}

/// <summary>
/// 자식 투사체 뿌리기: <see cref="Interval"/> 초마다 <see cref="Count"/> 개(같은 간격), 뿌릴 때마다 시작 각이 <see cref="Spin"/>° 씩 돈다.
/// 끝날 때 <see cref="EndCount"/> 개를 고리로 한 번 더. 자식 피해 = 무기 피해 × <see cref="DamageMul"/>, 속도 = 자식 정의 speed(없으면 300).
/// </summary>
public sealed record EmitDef
{
    public required DefRef<ProjectileDef> Projectile { get; init; }
    public float Interval { get; init; } = 0.1f;
    public int Count { get; init; } = 1;
    public float Spin { get; init; } = 137.5f;
    public float DamageMul { get; init; } = 1f;
    public int EndCount { get; init; }
    /// <summary>돌려 뿌리지 않고 쏘는 순간의 적에게 곧게 쏜다 — 부모가 노린 적, 쓰러졌으면 부모 앞쪽의 가장 가까운 적, 그것도 없으면 부모가 보는 쪽(2026-12-24 라이트닝 센트리).</summary>
    public bool Aimed { get; init; }
    /// <summary>뿌리는 횟수(0 = 부모가 끝날 때까지).</summary>
    public int Shots { get; init; }
}

/// <summary>
/// 지지기: <see cref="Interval"/> 초마다 투사체에서 <see cref="Radius"/> px 안(적 몸 가장자리까지), 벽에 가리지 않은 적 <see cref="Targets"/> 마리에게 전류를 보낸다.
/// 아직 안 맞은 적, 맞은 지 오래된 적, 가까운 적 순으로 골라 한 마리만 계속 지지지 않는다. 한 번 피해 = 무기 피해 × <see cref="DamageMul"/>.
/// </summary>
public sealed record ZapDef
{
    public float Interval { get; init; } = 0.25f;
    public float Radius { get; init; } = 120f;
    public int Targets { get; init; } = 1;
    public float DamageMul { get; init; } = 1f;
}

/// <summary>넓은 날의 모양. 길이는 2:1 등각 바닥에서 잰다(옆으로 날 때 화면 세로로는 절반).</summary>
public sealed record WaveDef
{
    /// <summary>반폭 [떠날 때, 사거리 끝]. <see cref="Ring"/> 이면 쓰지 않는다.</summary>
    public float[] Width { get; init; } = [0f, 0f];
    /// <summary>양 끝이 가운데보다 뒤처진 정도(반폭 대비) [떠날 때, 사거리 끝].</summary>
    public float[] Bow { get; init; } = [0f, 0f];
    /// <summary>앞날 뒤로 맞는 두께.</summary>
    public float Depth { get; init; } = 12f;
    /// <summary>바닥 속으로 달리는 균열과 파장. 라이트닝 실드로 받아칠 수 없다.</summary>
    public bool Ground { get; init; }
    /// <summary>한쪽으로 나아가지 않고 떠난 자리에서 둥글게 퍼진다(<c>ShockRing</c>). 속도와 사거리는 바닥 반지름으로 잰다.</summary>
    public bool Ring { get; init; }
    /// <summary>이셀라의 불빛으로 그린다. 끄면 아르켄의 핏빛이다.</summary>
    public bool Ember { get; init; }
}

/// <summary>떨어지는 그림: <see cref="Height"/> px 위에서 수명 끝에 투사체 자리로(배율 <see cref="Scale"/>, 혼합 <see cref="Blend"/>).</summary>
public sealed record FallDef
{
    public required DefRef<SpriteDef> Sprite { get; init; }
    public float Height { get; init; } = 260f;
    public float Scale { get; init; } = 1f;
    public BlendKind Blend { get; init; } = BlendKind.Additive;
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
    /// <summary>무거운 한 방인지. 맞은 적이 더 깊게 오래 밀린다(<see cref="Sim.Contracts.DamageFlags.Heavy"/>).</summary>
    public bool Heavy { get; init; }
}
