using DiabloDefenceRemastered.Core.Audio;

namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 이셀라가 말하는 동안의 고개와 턱(2026-12-31). 2페이즈로 넘어갈 때 줄에 끌리듯 고개를 들고 한마디 한 뒤 죽을 때까지 든 채로 있고, 쓰러진 뒤에는 누운 채 턱만 움직인다.
/// 턱은 녹음의 크기(<see cref="LevelEnvelope"/>)를 따른다.
/// </summary>
public sealed class IsellaSpeech(LevelEnvelope line)
{
    public const string Phase = "own/sound/blackash_phase.wav", Death = "own/sound/blackash_death.wav";
    private const float Sag = .25f, Up = .26f, Held = .78f, Settle = 1.2f;              // 첫마디에 맞춰 한 번에 채이듯 젖혀진다
    private const float Quiet = .16f;                                       // 가장 큰 소리에 견줘 이보다 작으면 말이 아니라 울림이다

    private readonly float _loud = MathF.Max(.05f, line.Max(0, line.Ticks, false));
    private readonly int _last = Last(line);

    // 말이 끝나는 틱. 뒤의 울림은 뺀다.
    private static int Last(LevelEnvelope line)
    {
        float loud = line.Max(0, line.Ticks, false);
        for (int t = line.Ticks - 1; t >= 0; t--)
            if (line.Max(t, 0, false) > loud * Quiet) return t;
        return 0;
    }

    /// <summary>말이 끝나는 때(초).</summary>
    public float End => _last * World.Dt;

    /// <summary>말하기 시작한 지 <paramref name="tick"/> 틱째의 소리 크기(0~1). 말하지 않을 때는 음수.</summary>
    public float Say(int tick) => tick < 0 || tick > _last ? -1f : Math.Clamp((line.Max(tick, 2, false) / _loud - Quiet) / (.75f - Quiet), 0f, 1f);

    /// <summary>고개를 드는 정도. 활에 걸려 끌려 일어나는 동안은 턱이 가슴에 닿게 떨어뜨리고(-1), 첫마디와 함께 단번에 든다(1).</summary>
    public float Lift(int tick)
    {
        float t = tick * World.Dt - IsellaBody.Lifting;
        if (t <= 0f) return -Ease((t + IsellaBody.Lifting - IsellaBody.Tugs[0]) / Sag);
        return (2f * Ease(t / Up) - 1f) * (1f - (1f - Held) * Ease((t + IsellaBody.Lifting - End) / Settle));    // 말을 마치면 조금 기운다
    }

    private static float Ease(float u) => Math.Clamp(u, 0f, 1f) is var x ? x * x * (3f - 2f * x) : 0f;
}
