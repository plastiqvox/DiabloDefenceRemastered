using DiabloDefenceRemastered.Core.Audio;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>숲길 컷신의 토막: 관에서 깨어남, 열쇠를 얻어 성문을 밀기까지, 문을 지나 절벽 위 제사장이 보이기까지.</summary>
public enum FilmCut { Coffin, Unlock, Through }

/// <summary>
/// 숲길 양끝의 고정 틱 시간표. 입력과 효과음은 한 번만 처리하고, 그림만 프레임 사이를 이어 그린다.
/// 성문의 두 토막은 한 시계를 나눠 쓴다. 그 사이에는 게임 안의 문이 마저 열리고 주인공이 걸어 들어간다.
/// </summary>
public sealed class AwakeningFilm(FilmCut cut = FilmCut.Coffin)
{
    internal FilmCut Cut { get; } = cut;
    internal bool AtGate => Cut != FilmCut.Coffin;
    internal const float Unlock = 4.95f, Unseal = 5.95f, Withdraw = 8.65f, Reach = 9.67f, Offer = 11.38f, Take = 12.75f;
    internal const float Carry = 14.5f, FirstStep = 15.2f, Stride = .75f, Match = 19.6f;
    internal const float Insert = 20.95f, Click = 21.75f, Beat = .75f, Pocket = 24.9f;
    internal const float BraceLeft = 25.65f, BraceRight = 26.02f, Behind = 26.5f;
    internal const float Swing = 27.35f, Catch = Swing + 1.03f, Heave = 29.75f, Release = 30.9f;
    /// <summary>문이 밀려 열리는 도중에 첫 토막이 끝나는 때와, 열린 문을 지나는 둘째 토막이 시작하는 때.</summary>
    internal const float Pushed = 31.7f, Through = 32.3f;
    internal const float Pass = 36f, GateEnd = 40f;
    internal const float Open = 3.5f, Grip = 6.55f, Climb = 8.85f, Rise = 11.65f;
    internal const float Summon = 14.7f, Lift = 17.3f, Dig = 19.2f, Turn = Dig + .4f, Gate = 21.9f;
    internal const float Fade = 26.55f;
    private const float Black = 27.7f, End = 29.2f;
    private const int HoldTicks = World.TicksPerSecond;
    private int _ticks = cut == FilmCut.Through ? (int)(Through * World.TicksPerSecond) : 0, _held;
    private bool _armed;
    private float _hintUntil = 3.4f + (cut == FilmCut.Through ? Through : 0f);

    public bool Done => _held >= HoldTicks || _ticks >= (int)(Cut switch { FilmCut.Coffin => End, FilmCut.Unlock => Pushed, _ => GateEnd } * World.TicksPerSecond);
    public float Progress => _held / (float)HoldTicks;
    public float Hint => _held > 0 ? 1f : Math.Clamp((_hintUntil - Time(0)) * 3, 0, 1);
    internal float Time(float alpha) => (_ticks + alpha) / World.TicksPerSecond;

    // 메뉴에서 눌렀던 Space는 한번 놓은 뒤부터 센다.
    public string? Tick(bool space, bool pressed)
    {
        if (!space || pressed) _armed = true;
        _held = _armed && space ? _held + 1 : 0;
        if (space || pressed) _hintUntil = Time(0) + 1.5f;
        _ticks++;
        if (Done) return null;
        if (AtGate) return _ticks switch
        {
            55 => UiKeys.ForestGust,
            (int)(Unlock * World.TicksPerSecond) => UiKeys.GateChest,
            (int)((Withdraw + .25f) * World.TicksPerSecond) => UiKeys.GraveChain,
            (int)((Offer - 1.16f) * World.TicksPerSecond) => UiKeys.GateChuckle,
            (int)(Take * World.TicksPerSecond) => UiKeys.GateTake,
            int tick when tick >= (int)(FirstStep * World.TicksPerSecond) && tick < (int)(Match * World.TicksPerSecond)
                && (tick - (int)(FirstStep * World.TicksPerSecond)) % (int)(Stride * World.TicksPerSecond) == 0 => UiKeys.ForestStep,
            // 쇠가 스치는 소리부터 재생한다. 삽입음은 38틱 뒤, 걸쇠는 18틱 뒤에 맞물린다.
            (int)(Insert * World.TicksPerSecond) - 38 => UiKeys.GateInsert,
            (int)(Click * World.TicksPerSecond) - 18 or (int)((Click + Beat) * World.TicksPerSecond) - 18 => UiKeys.GateTurn,
            (int)((Click + Beat * 2) * World.TicksPerSecond) - 18 => UiKeys.GateBolt,
            (int)((Pocket - 1.4f) * World.TicksPerSecond) => UiKeys.GatePull,
            (int)(BraceLeft * World.TicksPerSecond) or (int)(BraceRight * World.TicksPerSecond) => UiKeys.ForestGlove,
            (int)(Swing * World.TicksPerSecond) => UiKeys.GatePush,
            (int)((Catch + .13f) * World.TicksPerSecond) => UiKeys.BreathHard,
            (int)(Heave * World.TicksPerSecond) => UiKeys.GateOpen,
            (int)(Release * World.TicksPerSecond) => UiKeys.ForestGust,
            (int)((Release + .45f) * World.TicksPerSecond) => UiKeys.ForestFeathers,
            _ => null,
        };
        return _ticks switch
        {
            15 => UiKeys.ForestWaking,
            // 녹음에서 첫 타격까지 약 2틱 걸린다.
            79 or 124 or 169 => UiKeys.LidKnock,
            (int)(Open * World.TicksPerSecond) => UiKeys.ForestLid,
            (int)(Open * World.TicksPerSecond) + 66 => UiKeys.ForestGust,
            (int)(Grip * World.TicksPerSecond) => UiKeys.ForestGlove,
            (int)(Grip * World.TicksPerSecond) + 14 => UiKeys.BreathHard,
            (int)(Climb * World.TicksPerSecond) => UiKeys.ForestLeaves,
            (int)(Rise * World.TicksPerSecond) => UiKeys.ForestLanding,
            (int)(Rise * World.TicksPerSecond) + 2 => UiKeys.ForestStep,
            (int)(Rise * World.TicksPerSecond) + 54 => UiKeys.ForestFeathers,
            // 소환음의 타격이 1.67초 뒤 장갑이 닫히는 장에 맞는다.
            (int)(Summon * World.TicksPerSecond) => UiKeys.ForestSummon,
            (int)(Dig * World.TicksPerSecond) => UiKeys.ForestDigThree,
            _ => null,
        };
    }

    internal static float Ease(float a, float b, float t)
    {
        float x = Math.Clamp((t - a) / (b - a), 0f, 1f);
        return x * x * (3f - 2f * x);
    }

    // 성문의 마지막 불빛이 꺼진 뒤에만 실제 주인공을 드러낸다.
    internal static float Light(float t) => Ease(0f, 1.2f, t) * (1f - Ease(Fade, Black, t));
    internal static float Handover(float t) => Ease(Black, End, t);

    internal static float GateLight(float t) => t < Through
        ? Ease(0f, .92f, t) * (1f - Ease(Release + .05f, Pushed, t))
        : Ease(Through, Through + .9f, t) * (1f - Ease(GateEnd - 1.72f, GateEnd, t));

    /// <summary>다 열린 문짝의 각(라디안).</summary>
    internal const float DoorSwing = 1.78f;

    // 첫 힘에 살짝 열린 문이 되밀린다. 두 번째로 힘을 실으면 관성으로 끝까지 열린다.
    internal static float DoorOpening(float t) => t >= Through ? 1f :
        .134f * Ease(Swing, Catch, t) - .048f * Ease(Catch, Heave - .4f, t)
        + .914f * Ease(Heave, Heave + 4.32f, t);

    // 관 밖에서 잠시 숨을 고르고 일어난다. 시간은 각 자세를 바꾸는 순간 기준이다.
    internal static int Stand(float t) => (t - Rise) switch
    {
        < .91f => 0, < 1.17f => 1, < 1.58f => 2, _ => 3,
    };

    // 수정이 켜지면 고개를 든 뒤, 삽질 소리가 들릴 때까지 정면에서 멈춘다.
    internal static int Head(float t) => t < Turn
        ? (t - Lift) switch { < 0 => 0, < .15f => 1, < .29f => 2, < .45f => 3, < .72f => 4, _ => 5 }
        : (t - Turn) switch { < .12f => 6, < .22f => 7, < .32f => 8, < .44f => 9, < .61f => 10, _ => 11 };

    internal static int Glove(float t) => (t - Summon) switch
    {
        < 1.22f => -1, < 1.4f => 0, < 1.54f => 1, < 1.67f => 2, _ => 3,
    };
}
