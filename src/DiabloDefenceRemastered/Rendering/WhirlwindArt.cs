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
/// </summary>
public static class WhirlwindArt
{
    /// <summary>덩이 하나: 가운데·반폭·반높이(월드 px)·색·알파, <see cref="Additive"/> 면 가산(앞쪽 띠의 빛).</summary>
    public readonly record struct Puff(Vector2 Center, float HalfW, float HalfH, Rgb Color, float Alpha, bool Additive);

    /// <summary>깔때기 모양: 높이·아래 반지름·위 반지름(px)·고리 수·도는 빠르기(rad/s)·띠 굵기 배율·발밑 먼지 세기.</summary>
    private readonly record struct Shape(float Height, float Bottom, float Top, int Rings, float Spin, float Thick, float Dust);

    /// <summary>띠 하나가 덮는 각(rad, 약 200°)·고리마다 띠 시작이 어긋나는 각(나선).</summary>
    private const float BandArc = 3.5f, Twist = 0.75f;

    private static readonly Rgb DustLow = new(105, 94, 78), DustBack = new(128, 120, 104), BandFront = new(196, 198, 184), Glint = new(225, 235, 226), Debris = new(60, 52, 42);

    public static bool IsTarget(Projectile p) => !p.Removed && ShapeOf(p.Def.Id) is not null;

    private static Shape? ShapeOf(string id) => id switch
    {
        "pj_twister" => new Shape(46f, 4f, 15f, 8, 11f, 0.8f, 0.6f),
        "pj_tornado" => new Shape(92f, 6f, 34f, 13, 8f, 1.2f, 1f),
        "pj_hurricane" => new Shape(58f, 5f, 20f, 9, 12f, 0.9f, 0.8f),
        _ => null,
    };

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
