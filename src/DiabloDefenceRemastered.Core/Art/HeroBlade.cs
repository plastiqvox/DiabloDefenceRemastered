using DiabloDefenceRemastered.Core.Sim;
using DiabloDefenceRemastered.Core.Sim.Weapons;

namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 프리징 스트라이크를 3D 주인공이 보이는 규칙(2026-12-27). 판의 휘두르기(<see cref="HeroStrike"/>)를 몸의 동작과 도는 각으로 옮긴다.
/// 휘두르는 동안에는 스프라이트처럼 장과 방향을 끊지 않는다. 칼끝이 한 장에 60도씩 지나가 끊으면 어디로 벴는지 보이지 않는다.
/// 휘두르지 않고 검을 들고만 있을 때는 하던 동작의 다리 위에 검을 오른쪽 뒤로 끄는 상체를 얹는다(<see cref="HeroMesh.Follow"/>).
/// 몇 번을 벴든 이 자세 하나다. 벤 뒤에는 검을 머리 위로 넘기거나 낮게 끌며 여기로 돌아온다(2026-12-27 사용자 "칼을 한 번 휘둘렀을 때 칼 위치가 이상해").
/// </summary>
public static class HeroBlade
{
    /// <summary>검을 오른쪽 뒤로 끄는 상체의 자세.</summary>
    public const string Held = "blade";
    /// <summary>지팡이를 앞에 세우고 왼손으로 훑어 얼음 검을 맺는 동작(<see cref="HeroStrike.Draw"/>). 베지 않고 검을 든 자세로 끝난다.</summary>
    public const string Forge = "forge";
    /// <summary>그 동작이 끝나는 때(초, moves.py 의 forge). 맺히는 시간에 맞춰 늘이거나 줄여 돌린다.</summary>
    public const float ForgeEnd = 14f / 30f;
    /// <summary>휘두르는 동작의 1초당 장 수(tools/HeroModel/swings.py 의 FPS).</summary>
    public const float Fps = 30f;
    /// <summary>지팡이 끝 수정의 가운데(지팡이 밑동에서 잰 거리).</summary>
    public const float Gem = 80.5f;
    /// <summary>
    /// 얼음 날이 시작하고 끝나는 자리(지팡이 밑동에서 잰 거리)와 날의 반폭. 몸 좌표의 길이다.
    /// 두 손으로 쥐지만 대검보다 좁고 짧은 경대검이다(2026-12-27 사용자 "날 넓이를 좁히자, 대검 말고 그보다 작은 경대검").
    /// </summary>
    public const float Hilt = 27f, Tip = 114f, Half = 4.6f;
    /// <summary>검이 부서져 사라지는 시간(초).</summary>
    public const float Shatter = .9f;
    /// <summary>검이 맺힐 때 얼음이 한 자리에 닿은 뒤 다 굵어지기까지(맺힌 정도 0~1).</summary>
    public const float Swell = .26f;

    /// <summary>검이 맺히는 동안 날의 <paramref name="at"/>(밑동 0 → 끝 1) 자리에 얼음이 닿는 때(맺힌 정도 0~1).</summary>
    public static float Reached(float at) => .12f + .62f * at;

    /// <summary>맺힌 정도가 <paramref name="form"/> 일 때 날의 <paramref name="at"/>(밑동 0 → 끝 1) 자리가 굵어진 몫.</summary>
    public static float Grown(float form, float at)
    {
        float x = form >= 1f ? 1f : Math.Clamp((form - Reached(at)) / Swell, 0f, 1f);
        return x * x * (3f - 2f * x);
    }

    /// <summary>지팡이의 이 자리(밑동에서 잰 거리)가 얼음에 먹혀 가늘어진 몫. 1 이면 날만 남아 보이지 않는다.</summary>
    public static float Swallowed(float form, float along) => form <= 0f || along <= Hilt ? 0f : Grown(form, (along - Hilt) / (Tip - Hilt));

    // 앞의 셋은 검이 지나는 면의 오른쪽이 높고, 뒤의 셋은 왼쪽이 높다
    private static readonly string[] Cuts = ["strike1", "strike2", "strike3", "strike1b", "strike2b", "strike3b"];

    /// <summary>
    /// 늦게 이은 두 번째 타가 넘기던 검을 그대로 끌고 가는 데까지의 시각(초, swings.py 의 JOIN). 그 뒤는 제때 이은 것과 같다.
    /// 두 번째 타의 첫머리는 앞 타가 뿌린 검을 뒤로 더 젖히는 대목이라, 반대로 넘어온 검을 거기로 이으면 되감긴다.
    /// </summary>
    public const float Join = 6f / 30f;

    // 검이 뒤로 다 젖혀지기 직전(초). 발을 떼기 전이라 여기까지는 시간을 늘여도 발이 미끄러지지 않는다
    private const float Coil = .05f;

    // 늦게 이을 때 검을 왼쪽으로 넘기는 동작. 두 번째 타의 Join 초 자세로 끝난다
    private static readonly string[] Carries = ["carry", "carryb"];

    // 세 번째 휘두르기에서 몸이 오른쪽으로 도는 각(초, 도). 땅을 구른 오른발을 딛고 돌고, 왼발을 짚어 마저 돈다. 칼끝은 이 각에 몸에서 본 각을 더한 만큼 돈다
    private static readonly (float Time, float Turn)[] Spin =
        [(0f, 0f), (.26f, 0f), (.33f, 30f), (.40f, 112f), (.47f, 214f), (.53f, 296f), (.58f, 338f), (.63f, 355f), (.68f, 360f)];

    // 타마다 오른발과 왼발을 떼는 때, 디디는 때, 디딘 자리까지 나아간 몫(swings.py 의 Foot.step)
    private readonly record struct Pace(float Off, float On, float Share);
    private static readonly (Pace[] Right, Pace[] Left)[] Paces =
    [
        ([new(.08f, .28f, 1f)], [new(.20f, .365f, 1f)]),
        ([new(.18f, .345f, 1f)], [new(.05f, .25f, 1f)]),
        ([new(.05f, .24f, .30f), new(.42f, .57f, 1f)], [new(.30f, .44f, .80f), new(.86f, 1.02f, 1f)]),
    ];

    /// <param name="Cut">휘두르는 동작의 이름. 휘두르지 않으면 null.</param>
    /// <param name="Frame">보일 장(0부터, 소수는 장과 장 사이).</param>
    /// <param name="Yaw">몸이 도는 각(<see cref="HeroMesh.Yaw(Vector2)"/>).</param>
    /// <param name="Arm">검을 들고만 있을 때 상체에 얹을 동작의 이름. 막 벤 뒤에 걸으면 그 휘두르기의 되돌리는 대목이고, 그 밖에는 <see cref="Held"/>다. 들지 않았으면 null.</param>
    /// <param name="ArmFrame">그 동작의 장(0부터).</param>
    /// <param name="Form">검이 맺힌 정도(0~1). 검이 없거나 부서졌으면 0.</param>
    /// <param name="Right">오른발을 옮길 만큼(<see cref="Tread"/>).</param>
    /// <param name="Left">왼발을 옮길 만큼.</param>
    public readonly record struct Look(string? Cut, float Frame, float Yaw, string? Arm, float ArmFrame, float Form, Vector2 Right = default, Vector2 Left = default)
    {
        public static Look None => new(null, 0f, 0f, null, 0f, 0f);
    }

    /// <summary>
    /// 휘두르는 동작의 이름. 세 번 모두 비스듬히 베되(2026-12-27 사용자 "3타 다 가로베기인 게 좀 심심한데"), <paramref name="dir"/>(화면) 쪽으로 벨 때 화면에서 먼 쪽 어깨가 위로 가는 짝을 고른다.
    /// 그 반대로 기울면 검이 지나는 면이 시선과 나란해지는 방향이 있어 궤적이 가는 막대로 보인다.
    /// 왼쪽을 보면 내려베기·올려베기·올려 긋기, 오른쪽을 보면 올려베기·내려베기·내려 긋기가 된다.
    /// </summary>
    /// <param name="cut">베는 모양(<see cref="StrikeState.Cut"/>).</param>
    public static string Cut(int cut, Vector2 dir) => Cuts[Math.Clamp(cut, 1, HeroStrike.Swings) - 1 + (dir.X > 0f ? HeroStrike.Swings : 0)];

    /// <summary>보일 시각. 판은 이미 다음 틱까지 가 있으므로 그 사이를 되짚는다.</summary>
    public static float Clock(Hero hero, float interpolation) =>
        MathF.Max(-hero.Strike.Wind, hero.Strike.Time - (1f - interpolation) * World.Dt * hero.Strike.Rate);

    /// <summary>검이 있는가. 맺히기 시작한 때부터 부서지기 전까지다.</summary>
    public static bool Out(in StrikeState s) => s.DrawTick >= 0 && s.MeltTick < 0;

    /// <summary>검이 맺힌 정도(0~1). <paramref name="clock"/> = 스테이지 초.</summary>
    public static float Formed(in StrikeState s, float clock) => Math.Clamp((clock - s.DrawTick * World.Dt) * s.Rate / HeroStrike.Draw, 0f, 1f);

    /// <param name="clock">스테이지 초. 맺다가 대시로 끊어도 얼음은 이 시계를 따라 자란다.</param>
    public static Look Sample(Hero hero, float interpolation, float clock)
    {
        if (hero.Dead) return Look.None;
        ref readonly var s = ref hero.Strike;
        float form = Out(s) ? Formed(s, clock) : 0f, time = Clock(hero, interpolation);
        if (s.Forging) return new(Forge, (time / HeroStrike.Draw + 1f) * ForgeEnd * Fps, HeroMesh.Yaw(s.Dir), null, 0f, form);
        if (s.Step > 0)
        {
            var (right, left) = Tread(s.Cut, time, s.Lunge);
            var (motion, at) = Swung(s, time);
            return new(motion, at * Fps, Yaw(s.Step, time, s.Dir), null, 0f, form, right, left);
        }
        if (HeroStrike.HeldSlot(hero) < 0) return Look.None with { Form = form };
        return s.Cut > 0 ? Look.None with { Arm = Cut(s.Cut, s.Dir), ArmFrame = time * Fps, Form = form } : Look.None with { Arm = Held, Form = form };
    }

    // 휘두르는 동안 보일 동작과 그 시각(초). 늦게 이은 두 번째 타는 되돌려 든 검을 도로 넘기며 들어간다
    private static (string Motion, float At) Swung(in StrikeState s, float time)
    {
        var cut = Cut(s.Cut, s.Dir);
        if (s.Step != 2 || s.Wind <= 0f) return (cut, time);
        if (s.Wind >= HeroStrike.Late) return time < Join ? (Carries[s.Dir.X > 0f ? 1 : 0], HeroStrike.Carry + time) : (cut, time);
        // 조금 늦었으면 검은 아직 뒤로 젖혀지는 중이다. 그만큼 젖힌 데서 시작해 마저 젖힌다
        if (time >= Coil) return (cut, time);
        var from = Coil * s.Wind / HeroStrike.Late;
        return (cut, from + (Coil - from) * (time + s.Wind) / (Coil + s.Wind));
    }

    /// <summary>벤 쪽(<paramref name="dir"/>, 화면)과 그때까지 돈 각을 더한 몸의 각.</summary>
    public static float Yaw(int step, float time, Vector2 dir) => HeroMesh.Yaw(dir) + Turn(step, time);

    /// <summary>
    /// 두 발을 그림보다 얼마나 옮겨야 땅에 박혀 있나(몸의 오른쪽과 앞, 바닥 px). 그림의 발은 다 내디딜 때에 맞춰 뒤로 흐른다.
    /// 적이 가까워 <paramref name="lunge"/> px 만 내디디면 그만큼 덜 흐르게 하고 보폭도 줄인다.
    /// </summary>
    public static (Vector2 Right, Vector2 Left) Tread(int cut, float time, float lunge)
    {
        float less = lunge - HeroStrike.Of(cut).Lunge, gone = HeroStrike.Gone(cut, time);
        if (less > -.01f) return default;
        var (sin, cos) = MathF.SinCos(Turn(cut, time));
        var (right, left) = Paces[Math.Clamp(cut, 1, HeroStrike.Swings) - 1];
        var ahead = new Vector2(-sin, cos) * less;
        return (ahead * (Trod(right, time) - gone), ahead * (Trod(left, time) - gone));
    }

    /// <summary>오른발이나 왼발이 땅을 딛고 있나.</summary>
    public static bool Planted(int cut, float time, bool left)
    {
        var (r, l) = Paces[Math.Clamp(cut, 1, HeroStrike.Swings) - 1];
        foreach (var p in left ? l : r) if (time > p.Off && time < p.On) return false;
        return true;
    }

    // 발이 놓인 자리까지 나아간 몫
    private static float Trod(Pace[] paces, float time)
    {
        var at = 0f;
        foreach (var p in paces)
        {
            var u = Math.Clamp((time - p.Off) / (p.On - p.Off), 0f, 1f);
            at += (p.Share - at) * u * u * (3f - 2f * u);
        }
        return at;
    }

    /// <summary>휘두르며 몸이 오른쪽으로 더 돈 각(라디안).</summary>
    public static float Turn(int step, float time)
    {
        if (step != HeroStrike.Swings) return 0f;
        if (time >= Spin[^1].Time) return MathF.Tau;
        int i = 1;
        while (i < Spin.Length - 1 && time >= Spin[i].Time) i++;
        var (a, b) = (Spin[i - 1], Spin[i]);
        float span = b.Time - a.Time, t = Math.Clamp((time - a.Time) / span, 0f, 1f), t2 = t * t, t3 = t2 * t;
        return float.DegreesToRadians((2f * t3 - 3f * t2 + 1f) * a.Turn + (t3 - 2f * t2 + t) * span * Slope(i - 1) + (3f * t2 - 2f * t3) * b.Turn + (t3 - t2) * span * Slope(i));

        // 되돌아 도는 때가 없도록 양옆 기울기의 조화 평균을 쓴다
        static float Slope(int k)
        {
            if (k == 0 || k == Spin.Length - 1) return 0f;
            float before = (Spin[k].Turn - Spin[k - 1].Turn) / (Spin[k].Time - Spin[k - 1].Time), after = (Spin[k + 1].Turn - Spin[k].Turn) / (Spin[k + 1].Time - Spin[k].Time);
            return before <= 0f || after <= 0f ? 0f : 2f * before * after / (before + after);
        }
    }
}
