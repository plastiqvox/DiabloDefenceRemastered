using DiabloDefenceRemastered.Core.Audio;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>숲길 도입부의 고정 틱 시간표. 입력과 효과음은 한 번만 처리하고, 그림만 프레임 사이를 이어 그린다.</summary>
public sealed class AwakeningFilm
{
    internal const float Open = 3.5f, Grip = 6.55f, Climb = 8.85f, Rise = 11.65f;
    internal const float Summon = 14.7f, Lift = 17.3f, Dig = 19.2f, Turn = Dig + .4f, Gate = 21.9f;
    internal const float Fade = 26.55f;
    private const float Black = 27.7f, End = 29.2f;
    private const int HoldTicks = World.TicksPerSecond;
    private int _ticks, _held;
    private bool _armed;
    private float _hintUntil = 3.4f;

    public bool Done => _held >= HoldTicks || _ticks >= (int)(End * World.TicksPerSecond);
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
