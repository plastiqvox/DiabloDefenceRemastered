using DiabloDefenceRemastered.Core.Sim.Projectiles;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 바람 주문 회오리(2026-12-04 사용자 "드루이드 바람 마법" — 트위스터·토네이도·허리케인, 원작 그림 없이 코드로 그림): 발밑에서 위로 넓어지는 깔때기를
/// 높이별 고리 여럿으로 쌓고, 고리마다 반 바퀴 남짓한 바람 띠(작은 빛 점을 이은 호)가 빠르게 돈다. 고리마다 띠 시작이 조금씩 어긋나 몸을 감아 오르는 나선이 된다.
/// 뒤쪽 반(흙빛)을 먼저, 가운데 흙먼지 몸통, 앞쪽 반(밝은 잿빛 + 옅은 가산)을 나중에 그려 감아 도는 몸이 보인다.
/// 처음엔 큰 연기 덩이를 고리마다 셋씩 돌렸는데 실제 장면에서 뿌연 연기 기둥으로만 보여(회오리로 안 읽힘) 띠를 가는 호로 바꿨다.
/// 위쪽은 나이에 따라 흔들려 기울고, 발밑엔 흙먼지가 낮게 퍼진다. 자리·크기는 투사체 나이·ID 해시라 같은 프레임이면 같다(그리기 전용 — 판정은 판 그대로).
/// 크기는 범위 배율(<c>p.Scale / def.Scale</c>)을 따른다. 나타날 때·사라지기 직전엔 흐려진다.
/// 같은 띠로 사이클론 아머(몸 둘레 낮은 바람 통 — <see cref="AddArmor"/>)와 볼텍스(바닥 나선 + 가운데 작은 회오리 — <see cref="AddVortex"/>)도 그린다(2026-12-04 서클 2·4).
/// 2026-12-04 "바람 마법 그래픽 제대로": 셰이더가 있으면 입체 회오리(<see cref="WindVolumeArt"/> — 이 클래스는 깔때기 값 <see cref="TryFunnel"/>·<see cref="ArmorFunnel"/>·<see cref="VortexRing"/>·<see cref="ThunderCloud"/>·<see cref="HurricaneShell"/>·<see cref="TryBurstFunnel"/> 만 넘김)로 그리고,
/// 점 띠 덩이(<see cref="Add"/> 등)는 셰이더를 못 읽을 때 대신 쓴다.
/// </summary>
public static class WhirlwindArt
{
    /// <summary>덩이 하나: 가운데·반폭·반높이(월드 px)·색·알파, <see cref="Additive"/> 면 가산(앞쪽 띠의 빛).</summary>
    public readonly record struct Puff(Vector2 Center, float HalfW, float HalfH, Rgb Color, float Alpha, bool Additive);

    /// <summary>
    /// 깔때기 모양: 높이·아래 반지름·위 반지름(px)·고리 수·도는 빠르기(rad/s)·띠 굵기 배율·발밑 먼지 세기,
    /// 휘청임(진행 옆으로 몸 전체가 흔들리는 폭 px — <see cref="Meander"/>)·잔해 조각 수(셰이더 회오리만 — <see cref="WindVolumeArt.Funnel.Debris"/>),
    /// 먹구름(토네이도 — 2026-12-06 사용자 "토네이도는 먹구름 회오리", 넣었던 번개는 같은 날 "안에 번개는 없애도 됨")·옅은 바람결(트위스터 — 같은 날 "트위스터 색을 좀 더 옅게, 너무 연기 같음"),
    /// 둘레 원통 잔해 수(반지름 = 위 반지름 × <see cref="OrbitWiden"/>, 높이 = 깔때기 높이 × <see cref="OrbitTall"/> — <see cref="WindVolumeArt.Funnel.Orbit"/>).
    /// </summary>
    private readonly record struct Shape(float Height, float Bottom, float Top, int Rings, float Spin, float Thick, float Dust, float Wander = 0f, int Debris = 0,
                                         bool Storm = false, float Pale = 0f, int Orbit = 0);

    /// <summary>원통 잔해 반지름(위 반지름 배)·높이(깔때기 높이 배).</summary>
    private const float OrbitWiden = 1.6f, OrbitTall = 0.75f;

    /// <summary>띠 하나가 덮는 각(rad, 약 200°)·고리마다 띠 시작이 어긋나는 각(나선).</summary>
    private const float BandArc = 3.5f, Twist = 0.75f;

    private static readonly Rgb DustLow = new(105, 94, 78), DustBack = new(128, 120, 104), BandFront = new(196, 198, 184), Glint = new(225, 235, 226), Debris = new(60, 52, 42);

    public static bool IsTarget(Projectile p) => !p.Removed && ShapeOf(p.Def.Id) is not null;

    private static Shape? ShapeOf(string id) => id switch
    {
        "pj_twister" => new Shape(46f, 4f, 15f, 8, 11f, 0.8f, 0.6f, Wander: 5f, Debris: 6, Pale: 0.8f),
        "pj_tornado" => new Shape(92f, 6f, 34f, 13, 8f, 1.2f, 1f, Wander: 9f, Debris: 16, Storm: true, Orbit: 34),
        "pj_hurricane" => new Shape(58f, 5f, 20f, 9, 12f, 0.9f, 0.8f, Wander: 3f, Debris: 7),
        _ => null,
    };

    /// <summary>
    /// 휘청임(2026-12-05 사용자 "드루이드 스킬 참고 — 갈지자"): 진행 방향 옆(등각 바닥 기준 수직)으로 회오리 몸 전체를 흔든다 — 빠르기가 다른 사인 둘을 겹쳐 불규칙하게.
    /// 그리기 전용(판정 자리는 판 그대로) — 경로 자체의 갈지자는 판의 <c>wander_angle</c>(트위스터 40°·토네이도 30°)가 이미 만든다. 쏜 직후엔 0 에서 커져 시전자 손에서 떨어져 나가지 않는다.
    /// </summary>
    private static Vector2 Meander(Projectile p, in Shape s, float area, float age, float phase)
    {
        var v = p.Pos - p.PrevPos;                                                            // 궤도(허리케인)는 Vel 없이 자리만 옮긴다
        if (v.LengthSquared() < 1e-6f) v = p.Vel;
        if (s.Wander <= 0f || v.LengthSquared() < 1e-6f) return Vector2.Zero;
        var ground = Vector2.Normalize(new Vector2(-v.Y * 2f, v.X));                         // 바닥 면에서 진행에 수직
        var side = new Vector2(ground.X, ground.Y * 0.5f);
        var wave = MathF.Sin(age * 4.1f + phase) + 0.6f * MathF.Sin(age * 7.3f + phase * 2.3f);
        return side * (wave * s.Wander * area * Math.Clamp(age / 0.35f, 0f, 1f));
    }

    /// <summary>회오리 하나의 덩이를 그릴 순서대로 <paramref name="into"/> 에 더한다(발밑 먼지 → 뒤쪽 띠 → 몸통 → 앞쪽 띠).</summary>
    public static void Add(Projectile p, float interpolation, List<Puff> into)
    {
        if (ShapeOf(p.Def.Id) is not { } s) return;
        var foot = Vector2.Lerp(p.PrevPos, p.Pos, interpolation);
        var area = p.Def.Scale > 0f && p.Scale > 0f ? p.Scale / p.Def.Scale : 1f;
        var age = p.Age + interpolation * World.Dt;
        var seed = StableHash.Of((uint)p.Id.Slot, (uint)p.Id.Gen, (uint)p.SpawnTick);
        var phase = StableHash.ToUnit(seed) * MathF.Tau;
        var fade = Math.Clamp(age / 0.15f, 0f, 1f);
        if (!float.IsPositiveInfinity(p.TimeLeft)) fade *= Math.Clamp(p.TimeLeft / 0.25f, 0f, 1f);
        if (fade <= 0.01f) return;
        foot += Meander(p, s, area, age, phase);

        var height = s.Height * area;
        var sway = MathF.Sin(age * 2.3f + phase) * s.Top * 0.4f * area;   // 위쪽이 좌우로 흔들림
        // 발밑 흙먼지: 낮게 퍼지며 천천히 도는 덩이
        for (var i = 0; i < 6; i++)
        {
            var a = phase + i * MathF.Tau / 6f + age * 2.5f;
            var r = s.Bottom * 2.8f * area;
            var c = foot + new Vector2(MathF.Cos(a) * r, MathF.Sin(a) * r * 0.5f - 2f);
            var size = (6f + 4f * StableHash.ToUnit(StableHash.Of(seed, (uint)i))) * area;
            into.Add(new Puff(c, size * 1.5f, size * 0.55f, DustLow, 0.3f * s.Dust * fade, false));
        }
        Bands(s, foot, area, age, phase, sway, height, fade, front: false, into);
        // 몸통: 축을 따라 옅은 흙먼지 — 띠 사이가 비어 보이지 않게
        for (var k = 0; k < 4; k++)
        {
            var t = (k + 0.5f) / 4f;
            var radius = Radius(s, t) * area;
            var c = foot + new Vector2(sway * t * t, -height * t);
            into.Add(new Puff(c, radius * 0.8f, radius * 0.45f + 3f * area, DustBack, 0.13f * fade, false));
        }
        Bands(s, foot, area, age, phase, sway, height, fade, front: true, into);
    }

    /// <summary>
    /// 셰이더 회오리 반지름 배율(아래·위). 2026-12-06 고리 회오리(셋째 판 빛 줄기 → 넷째 판 회색 연기 고리, 사용자 참고 그림): 밑동은 뾰족하게(0.5), 꼭대기는 넓게(1.0) — 참고 그림처럼 깔때기가 위로 크게 벌어진다.
    /// (첫 판 1.35·1.35 는 반투명 먼지라 위가 벌어진 회백 부채꼴로, 둘째 판 1.5·0.72 는 흙기둥이라 굵은 밑동이 맞았다)
    /// </summary>
    private const float VolumeBottom = 0.5f, VolumeTop = 1f;

    /// <summary>
    /// 꼭대기 기울기(2026-12-06 사용자 "회오리 위와 아래가 어긋나는 모양이면 좋겠어" — 높이 배, 쪽은 씨앗으로 왼쪽·오른쪽 반반, 허리는 반대로 휨 — <see cref="WindVolumeArt"/> 축).
    /// 투사체 0.4·돌개바람 0.22(볼텍스 가운데 회오리 0.15 는 2026-12-06 회오리째 뺐다. 처음 투사체 0.3·허리 0.4 는 어긋남이 약했다). 사이클론 아머는 몸을 둘러야 해서 0(곧게).
    /// </summary>
    private static float LeanOf(uint seed, float amount) => (StableHash.Of(seed, 11u) & 1u) == 0u ? amount : -amount;

    /// <summary>회오리 투사체의 깔때기(발·높이·반지름·쏠림·빠르기·흐림). 바람 투사체가 아니거나 다 흐려졌으면 false.</summary>
    public static bool TryFunnel(Projectile p, float interpolation, out WindVolumeArt.Funnel funnel)
    {
        funnel = default;
        if (ShapeOf(p.Def.Id) is not { } s) return false;
        var area = p.Def.Scale > 0f && p.Scale > 0f ? p.Scale / p.Def.Scale : 1f;
        var age = p.Age + interpolation * World.Dt;
        var seed = StableHash.Of((uint)p.Id.Slot, (uint)p.Id.Gen, (uint)p.SpawnTick);
        var phase = StableHash.ToUnit(seed) * MathF.Tau;
        var fade = Math.Clamp(age / 0.15f, 0f, 1f);
        if (!float.IsPositiveInfinity(p.TimeLeft)) fade *= Math.Clamp(p.TimeLeft / 0.25f, 0f, 1f);
        if (fade <= 0.01f) return false;
        var sway = MathF.Sin(age * 2.3f + phase) * s.Top * 0.4f * area;
        funnel = new WindVolumeArt.Funnel(Vector2.Lerp(p.PrevPos, p.Pos, interpolation) + Meander(p, s, area, age, phase), s.Height * area, s.Bottom * VolumeBottom * area, s.Top * VolumeTop * area,
            sway, s.Spin, StableHash.ToUnit(seed), fade, Rise: Math.Clamp(age / 0.2f, 0.3f, 1f), Skirt: s.Bottom * 4.5f * area * s.Dust, Debris: s.Debris, Lean: LeanOf(seed, 0.4f), Storm: s.Storm, Pale: s.Pale,
            Orbit: s.Top * VolumeTop * area * OrbitWiden, OrbitHeight: s.Height * area * OrbitTall, OrbitDebris: s.Orbit);
        return true;
    }

    /// <summary>사이클론 아머 깔때기: 몸을 두른 낮은 통 — 뒤쪽을 옅게 해(BackFade) 주인공이 보인다. <paramref name="strength"/> 0~1 = 남은 막 비율.</summary>
    public static WindVolumeArt.Funnel ArmorFunnel(Vector2 foot, float strength) =>
        new(foot, Armor.Height, Armor.Bottom, Armor.Top, 0f, Armor.Spin, 0.7f, 0.3f + 0.4f * Math.Clamp(strength, 0f, 1f), BackFade: 0.9f, Skirt: 26f, Density: 0.8f);   // 뒤 반 옅게 — 먼지 판에선 진하면 주인공이 묻혔다

    /// <summary>바닥 소용돌이 세기(볼텍스 장판 나타남·사라짐).</summary>
    public static float VortexFade(float age, float timeLeft) => Math.Clamp(age / 0.15f, 0f, 1f) * Math.Clamp(timeLeft / 0.12f, 0f, 1f);   // 2026-12-07 1초 장판 — 빨리 짙어지고 터지기 직전까지 보임

    // ── 둘레 투명 원통(2026-12-06 사용자 "허리케인·볼텍스가 캐릭터 주변으로 잔해가 도는 거 — 옛날 마오카이 궁처럼, 캐릭터 위로 투명 원통이 있는 것처럼") ──
    /// <summary>원통 높이(px)·벽 띠가 도는 빠르기(rad/s).</summary>
    private const float ShellHeight = 140f, ShellSpin = 4f;   // 72 → 140(사용자 "원 높이를 높이고")

    /// <summary>원통 막 세기 배율 — 거의 비치게(사용자 "원통 모양의 토네이도는 거의 투명에 가깝게"). 잔해는 세기(Alpha)를 따라 그대로 진하다.</summary>
    private const float ShellDensity = 0.22f;

    /// <summary>
    /// 둘레 막 원통: 위아래 같은 너비의 빈 통(<see cref="WindVolumeArt.Funnel.Hollow"/> — 속이 비치고 가장자리 벽·위아래 테만 보임)에
    /// 돌·쓰레기·잎이 벽을 따라 돈다(<see cref="WindVolumeArt.Funnel.Orbit"/>). <paramref name="center"/> = 통 바닥 가운데, <paramref name="radius"/> = 통 반지름.
    /// </summary>
    private static WindVolumeArt.Funnel Shell(Vector2 center, float radius, float alpha, float rise, uint seed, int debris) =>
        new(center, ShellHeight, radius, radius, 0f, ShellSpin, StableHash.ToUnit(seed), alpha, Rise: rise, BackFade: 0.3f, Density: ShellDensity,
            Orbit: radius, OrbitHeight: ShellHeight * 0.85f, OrbitDebris: debris, Hollow: 1f);

    /// <summary>
    /// 볼텍스 소용돌이(바람 — 2026-12-07): 장판 둘레를 원통으로 도는 잔해 48 만(몸통 연기 없음 — Density 0), 시간이 갈수록 가운데로 오므라듦. 2026-12-06 의 뜬 먹구름·벼락·비·물웅덩이는
    /// 사용자 "볼텍스가 전기의 썬더 스톰으로 가는 게 맞는 것 같다 — 벼락 칠 때마다 딜로"에 따라 썬더 스톰(<see cref="ThunderCloud"/>)으로 옮겼다(바람이 번개 연출을 빌려 원소 구분이 흐려졌다).
    /// </summary>
    public static WindVolumeArt.Funnel VortexRing(Vector2 center, float radius, float age, float timeLeft, uint seed)
    {
        // 끌어모음(2026-12-07 "끌어모아 터뜨림"): 장판 시간 동안 잔해 원통이 가운데로 오므라든다(끝에 바람 터짐 — 돌개바람 그림)
        var k = Math.Clamp(age / MathF.Max(0.05f, age + timeLeft), 0f, 1f);
        var r = radius * 0.9f * (1f - 0.6f * k * k);
        return new(center, VortexRingHeight, r, r, 0f, ShellSpin, StableHash.ToUnit(seed ^ 0x5Eu), VortexFade(age, timeLeft), Rise: Math.Clamp(age / 0.35f, 0.15f, 1f),
            Density: 0f, Orbit: r, OrbitHeight: VortexRingHeight * 0.75f, OrbitDebris: 48);
    }

    /// <summary>볼텍스 잔해 원통 높이(px).</summary>
    private const float VortexRingHeight = 150f;

    /// <summary>
    /// 썬더 스톰 먹구름(번개 — 2026-12-07, 볼텍스에서 옮김): 켜진 동안 주인공 위 높이 <see cref="ThunderCloudHeight"/> 에 떠 천천히 도는 먹구름(<see cref="WindVolumeArt.Funnel.Cloud"/>)과
    /// 빗줄기 <see cref="ThunderRain"/>. 저절로 치는 벼락은 끈다(<see cref="WindVolumeArt.Funnel.Bolts"/> 거짓) — 벼락은 실제로 피해를 준 번개(<c>fx_thunder_strike</c>)를 그림 쪽 <c>Strike</c> 가
    /// 이 구름 밑에서 내리꽂는다(보이는 벼락 = 피해 벼락). <paramref name="radius"/> = 구름 반지름(번개가 떨어지는 둘레보다 작게), <paramref name="fade"/> = 켜짐·꺼짐 세기.
    /// </summary>
    public static WindVolumeArt.Funnel ThunderCloud(Vector2 heroFoot, float radius, float fade, float rise, uint seed) =>
        new(heroFoot, ThunderCloudHeight, radius, radius, 0f, ShellSpin, StableHash.ToUnit(seed ^ 0x5Eu), fade, Rise: rise,
            Storm: true, Cloud: true, Rain: ThunderRain, Bolts: false);

    /// <summary>썬더 스톰 먹구름 높이(px — 번개가 구름 밑에서 시작)·빗줄기 수.</summary>
    public const float ThunderCloudHeight = 150f;
    private const int ThunderRain = 70;

    /// <summary>
    /// 썬더 스톰 비가 고인 물웅덩이(2026-12-06 볼텍스 "떨어지고 나면 물이 흥건해지도록" → 2026-12-07 썬더 스톰으로): 켜진 뒤 <see cref="PuddleStart"/> 초부터 <see cref="PuddleEvery"/> 초마다
    /// 구름 밑(빗줄기가 닿는 범위) 아무 자리에 웅덩이가 하나씩 — 블리자드 녹은 물과 같은 <see cref="MeltPuddles"/>(투명한 물·밟기 물결, 15초 뒤 마름).
    /// 같은 키는 한 번만 들어가므로 구름이 주인공을 따라 움직여도 웅덩이는 생긴 자리에 남는다(지나간 길이 젖음). <paramref name="spawnTime"/> = 켜진 스테이지 초, <paramref name="age"/> = 지난 초.
    /// </summary>
    public static void StormPuddles(MeltPuddles puddles, Vector2 center, float radius, float spawnTime, float age, uint key)
    {
        var reach = radius * 0.85f;
        for (var k = 0; k < PuddleCount; k++)
        {
            var at = PuddleStart + k * PuddleEvery;
            if (at > age) break;
            float U(uint i) => StableHash.ToUnit(StableHash.Of(key, (uint)k, i));
            var a = U(1) * MathF.Tau;
            var d = MathF.Sqrt(U(2)) * reach;
            puddles.Add((5UL << 40) | ((ulong)k << 32) | key, center + new Vector2(MathF.Cos(a) * d, MathF.Sin(a) * d * 0.5f), spawnTime + at, 24f + 20f * U(3));   // 크게 겹쳐 한 덩이 젖은 바닥으로
        }
    }

    /// <summary>썬더 스톰 물웅덩이 수·첫 웅덩이까지(초)·사이 간격(초).</summary>
    private const int PuddleCount = 40;
    private const float PuddleStart = 0.4f, PuddleEvery = 0.2f;

    /// <summary>허리케인인지(주인공 둘레를 도는 회오리 — 둘레 원통을 주인공 발에 하나 그린다).</summary>
    public static bool IsHurricane(Projectile p) => p.Def.Id == "pj_hurricane";

    /// <summary>허리케인 둘레 원통: 주인공 발 가운데, 반지름 = 회오리가 도는 궤도, 세기 = 회오리 깔때기 세기.</summary>
    public static WindVolumeArt.Funnel HurricaneShell(Vector2 heroFoot, float orbitRadius, float alpha, uint seed) =>
        Shell(heroFoot, orbitRadius, alpha * 0.85f, 1f, seed, 52);

    /// <summary>돌개바람 깔때기: 처음 0.15초에 솟고 돌다 꺼짐. 흐려졌으면 false.</summary>
    public static bool TryBurstFunnel(Vector2 center, float age, uint seed, out WindVolumeArt.Funnel funnel)
    {
        funnel = default;
        if (age < 0f || age > BurstTime) return false;
        var fade = Math.Clamp(age / 0.06f, 0f, 1f) * Math.Clamp((BurstTime - age) / 0.2f, 0f, 1f);
        if (fade <= 0.01f) return false;
        var phase = StableHash.ToUnit(seed) * MathF.Tau;
        funnel = new(center, Burst.Height, Burst.Bottom * VolumeBottom, Burst.Top * VolumeTop, MathF.Sin(age * 9f + phase) * 3f, Burst.Spin * 1.3f,
            StableHash.ToUnit(seed), fade, Rise: 0.4f + 0.6f * MathF.Min(1f, age / 0.15f), Skirt: 30f, Debris: 10, Lean: LeanOf(seed, 0.22f));
        return true;
    }

    /// <summary>사이클론 아머(2026-12-04 — 패턴 ward): 주인공 몸을 감싸는 낮고 넓은 바람 통 — 고리가 아래·위 거의 같은 너비라 깔때기가 아니라 몸을 두른 띠로 읽힌다.</summary>
    private static readonly Shape Armor = new(62f, 20f, 24f, 6, 7f, 0.75f, 0f);

    /// <summary>
    /// 사이클론 아머 덩이(뒤쪽 띠 → 앞쪽 띠). <paramref name="foot"/> = 주인공 발, <paramref name="age"/> = 판 시간(초 — 띠가 계속 돔),
    /// <paramref name="strength"/> 0~1 = 남은 막 비율(깎일수록 옅어짐). 몸통 흙먼지·발밑 먼지는 없다(몸을 가리지 않게).
    /// </summary>
    public static void AddArmor(Vector2 foot, float age, float strength, List<Puff> into)
    {
        var fade = 0.45f + 0.55f * Math.Clamp(strength, 0f, 1f);
        Bands(Armor, foot, 1f, age, 0.7f, 0f, Armor.Height, fade, front: false, into);
        Bands(Armor, foot, 1f, age, 0.7f, 0f, Armor.Height, fade, front: true, into);
    }

    /// <summary>볼텍스 바닥 나선 팔 수·바깥에서 가운데까지 감기는 각(rad)·도는 빠르기(rad/s).</summary>
    private const int VortexArms = 3;
    private const float VortexWind = 4.2f, VortexSpin = 3.2f;

    /// <summary>
    /// 볼텍스 장판(2026-12-04 — 서클 4 바람, 장판 effect 없음): 바닥에 납작하게 깔린 나선 팔(점) 셋이 가운데로 말려 들며 돌고(바깥 흙빛 → 안쪽 밝게),
    /// 가운데엔 작은 회오리가 선다. <paramref name="radius"/> = 판정 반경, <paramref name="age"/>·<paramref name="timeLeft"/> = 장판 나이·남은 시간(나타남·사라짐 흐림).
    /// </summary>
    public static void AddVortex(Vector2 center, float radius, float age, float timeLeft, uint seed, List<Puff> into)
    {
        var fade = Math.Clamp(age / 0.25f, 0f, 1f) * Math.Clamp(timeLeft / 0.4f, 0f, 1f);
        if (fade <= 0.01f) return;
        var phase = StableHash.ToUnit(seed) * MathF.Tau;
        for (var arm = 0; arm < VortexArms; arm++)
        {
            var dots = Math.Max(14, (int)(radius * 0.35f));
            for (var i = 0; i < dots; i++)
            {
                var u = i / (float)(dots - 1);                       // 0 = 바깥, 1 = 가운데
                var theta = phase + arm * MathF.Tau / VortexArms + u * VortexWind + age * VortexSpin * (0.6f + 0.8f * u);
                var r = radius * (1f - u * 0.92f);
                var pos = center + new Vector2(MathF.Cos(theta) * r, MathF.Sin(theta) * r * 0.5f);
                var size = (2.2f + 3.4f * MathF.Sin(MathF.PI * MathF.Min(1f, u * 1.2f))) * (0.8f + 0.4f * StableHash.ToUnit(StableHash.Of(seed, (uint)(arm * 97 + i))));
                var back = MathF.Sin(theta) < 0f;                    // 가운데 뒤쪽 반은 흙빛으로 낮게
                into.Add(new Puff(pos, size * 1.5f, size * 0.7f, back || u < 0.25f ? DustBack : BandFront, (0.3f + 0.45f * u) * fade, false));   // 어두운 바닥에서 읽히게(처음 0.16~0.46 은 실제 장면에서 거의 안 보였다)
                if (!back && u > 0.4f && i % 2 == 0) into.Add(new Puff(pos, size * 2.4f, size * 1.3f, Glint, 0.1f * fade, true));
            }
        }
        // 바깥 테두리 흙먼지(빨려 드는 바닥) — 판정 경계가 읽히게
        for (var i = 0; i < 10; i++)
        {
            var a = phase + i * MathF.Tau / 10f + age * 1.4f;
            var pos = center + new Vector2(MathF.Cos(a) * radius, MathF.Sin(a) * radius * 0.5f);
            into.Add(new Puff(pos, 11f, 4.5f, DustLow, 0.32f * fade, false));
        }
        // 가운데 작은 회오리
        var funnel = new Shape(34f + radius * 0.15f, 3f, 11f, 7, 12f, 0.7f, 0f);
        var sway = MathF.Sin(age * 2.7f + phase) * 3f;
        Bands(funnel, center, 1f, age, phase, sway, funnel.Height, fade, front: false, into);
        Bands(funnel, center, 1f, age, phase, sway, funnel.Height, fade, front: true, into);
    }

    /// <summary>돌개바람(2026-12-04 바람 연계): 휘말린 채 죽은 자리에 잠깐 솟는 회오리 — 그림이 사라지기까지(초, <c>FxSystem</c> 절차 효과 최소 수명 0.5 안).</summary>
    public const float BurstTime = 0.5f;
    private static readonly Shape Burst = new(54f, 5f, 22f, 8, 13f, 0.9f, 1f);

    /// <summary>
    /// 돌개바람 덩이: 가운데 회오리가 빠르게 솟았다 꺼지고, 바닥 흙먼지 고리가 반경 <paramref name="radius"/>(끌어당긴 범위)에서 가운데로 오므라든다.
    /// <paramref name="age"/> = 효과 나이(초), <paramref name="seed"/> = 효과 틱 등(같은 효과면 같은 모양).
    /// </summary>
    public static void AddBurst(Vector2 center, float radius, float age, uint seed, List<Puff> into)
    {
        if (age < 0f || age > BurstTime) return;
        var u = age / BurstTime;
        var fade = Math.Clamp(age / 0.06f, 0f, 1f) * Math.Clamp((BurstTime - age) / 0.2f, 0f, 1f);
        if (fade <= 0.01f) return;
        var phase = StableHash.ToUnit(seed) * MathF.Tau;
        // 바닥 고리: 바깥에서 가운데로 오므라드는 흙먼지 — 빨려 드는 바람
        var ring = radius * (1f - 0.75f * u);
        for (var i = 0; i < 14; i++)
        {
            var a = phase + i * MathF.Tau / 14f + age * 6f;
            var pos = center + new Vector2(MathF.Cos(a) * ring, MathF.Sin(a) * ring * 0.5f);
            into.Add(new Puff(pos, 8f, 3.5f, i % 2 == 0 ? DustLow : DustBack, 0.35f * fade, false));
        }
        // 가운데 회오리: 처음 0.15초에 솟고 나머지는 그대로 돌다 흐려짐
        var grow = MathF.Min(1f, age / 0.15f);
        var height = Burst.Height * (0.4f + 0.6f * grow);
        var sway = MathF.Sin(age * 9f + phase) * 3f;
        Bands(Burst, center, 1f, age, phase, sway, height, fade, front: false, into);
        Bands(Burst, center, 1f, age, phase, sway, height, fade, front: true, into);
    }

    private static float Radius(in Shape s, float t) => s.Bottom + (s.Top - s.Bottom) * MathF.Pow(t, 1.4f);

    /// <summary>고리마다 띠 하나의 앞쪽(또는 뒤쪽) 반만 점으로 잇는다. 띠 가운데가 가장 굵고 끝으로 가늘어진다.</summary>
    private static void Bands(in Shape s, Vector2 foot, float area, float age, float phase, float sway, float height, float fade, bool front, List<Puff> into)
    {
        for (var k = 0; k < s.Rings; k++)
        {
            var t = k / (float)(s.Rings - 1);
            var radius = Radius(s, t) * area;
            // 고리마다 띠 길이·밝기·어긋남을 해시로 흔듦 — 모두 같으면 용수철처럼 보였다
            var h = StableHash.Of((uint)(phase * 1000f), (uint)k);
            var arc = BandArc * (0.65f + 0.45f * StableHash.ToUnit(h));
            var bright = 0.7f + 0.3f * StableHash.ToUnit(StableHash.Of(h, 7u));
            var center = foot + new Vector2(sway * t * t, -height * t - 2f + StableHash.ToSigned(StableHash.Of(h, 3u)) * 2f * area);
            var start = age * s.Spin * (1f - 0.35f * t) + k * Twist + StableHash.ToSigned(StableHash.Of(h, 5u)) * 0.6f + phase;
            var dots = Math.Max(6, (int)(radius * arc * 0.45f / MathF.Max(1f, area)));
            for (var i = 0; i <= dots; i++)
            {
                var u = i / (float)dots;
                var theta = start + arc * u;
                if (MathF.Sin(theta) > 0f != front) continue;
                var taper = MathF.Sin(MathF.PI * u);
                var pos = center + new Vector2(MathF.Cos(theta) * radius, MathF.Sin(theta) * radius * 0.35f);
                var r = (1.1f + 2.2f * taper) * s.Thick * area * (0.8f + 0.4f * t);
                if (front)
                {
                    into.Add(new Puff(pos, r * 1.3f, r, BandFront, (0.22f + 0.3f * taper) * bright * fade, false));
                    if (taper > 0.7f) into.Add(new Puff(pos, r * 2f, r * 1.3f, Glint, 0.06f * taper * bright * fade, true));
                }
                else into.Add(new Puff(pos, r * 1.3f, r, DustBack, (0.18f + 0.22f * taper) * fade, false));
            }
            // 휘말린 부스러기(앞쪽만): 띠보다 바깥에서 빠르게 도는 짙은 점 하나
            if (front && k % 2 == 1)
            {
                var a = age * s.Spin * 1.4f + k * 2.3f + phase;
                if (MathF.Sin(a) > 0f)
                {
                    var pos = center + new Vector2(MathF.Cos(a) * radius * 1.25f, MathF.Sin(a) * radius * 0.45f);
                    into.Add(new Puff(pos, 1.6f * area, 1.4f * area, Debris, 0.8f * fade, false));
                }
            }
        }
    }
}
