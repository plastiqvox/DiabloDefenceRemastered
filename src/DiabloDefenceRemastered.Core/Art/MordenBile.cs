using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

namespace DiabloDefenceRemastered.Core.Art;

/// <summary>
/// 공격을 준비하는 모르덴의 살 속에서 움직이는 담즙(2026-12-31 사용자 "배로 독줄기가 모이는 연출이 위화감이 있음"). 밖에서 끌어모으지 않고 살이 안에서 밀려 부풀며 비친다.
/// 뿌리기와 복부 파열은 배와 옆구리, 등까지 온 몸통에 물집이 끓어올라 사방으로 터질 몸으로 보이고, 토하기는 덩어리가 배에서 목을 타고 올라 입에 찬다. 담즙 내려찍기는 가슴과 어깨를 지나 치켜든 오른팔을 타고 주먹까지 간다. 자리는 모두 대기 자세의 몸(오른쪽, 앞, 위)이고 그림만 바꾼다.
/// </summary>
public static class MordenBile
{
    /// <summary>덩어리의 수. <c>Flesh.fx</c> 의 배열 길이와 같다.</summary>
    public const int Count = 20;

    /// <summary>담즙 내려찍기에서 첫 덩어리가 주먹에 닿는 때(준비를 시작하고 초). 주먹 밖으로는 이때부터 배어 나온다.</summary>
    public const float Reach = .24f;

    /// <summary>덩어리 하나. 가운데와 살을 미는 높이, 퍼진 반경, 비치는 세기(0..1).</summary>
    public readonly record struct Lump(Vector3 At, float Height, float Radius, float Glow);

    // 배의 큰 물집과 둘레의 작은 물집들, 옆구리와 등의 물집들. 차례로 끓는다. 팔이 배를 가리는 옆모습과 뒷모습에서도 일찍 보이게 앞뒤를 섞어 둔다
    private static readonly Vector3[] Boils =
        [new(0f, 23.3f, 32f), new(13f, -8.5f, 33f), new(-13.5f, -8f, 36f), new(8f, 20.9f, 36f), new(17f, 4f, 30f), new(-16.8f, 5f, 31f), new(-10.5f, 19.2f, 38.5f), new(5.5f, -12f, 38f), new(-9f, 20.7f, 31f), new(-6f, -11.8f, 30f),
         new(6.5f, 21.6f, 28f), new(15.5f, -5f, 42f), new(-4f, 22.2f, 38f), new(-15.5f, -4.5f, 44f), new(12f, 18.4f, 31.5f), new(-4.5f, 21.9f, 26.5f), new(1f, -12.2f, 46f), new(3f, 21.6f, 41f), new(-13f, 17.6f, 34.5f)];
    // 배에서 입까지. 살의 앞쪽을 따라 오른다
    private static readonly Vector3[] Gullet = [new(0f, 22.6f, 33f), new(0f, 20.4f, 42f), new(0f, 17f, 49f), new(0f, 18.4f, 54f), new(0f, 21.4f, 58.5f)];
    // 배에서 오른주먹까지. 어깨부터는 팔 한가운데를 지난다
    private static readonly Vector3[] Arm = [new(3f, 21.5f, 36f), new(9f, 17f, 46f), new(16f, 13f, 56f), new(21.5f, 7f, 60f), new(24.5f, 5f, 51f), new(27f, 4f, 42f), new(28f, 5f, 33f), new(27f, 7.5f, 24f), new(26f, 8.6f, 17f)];
    private static readonly Vector3 Maw = new(0f, 21.6f, 61.2f);
    private const float Gap = .08f;          // 팔을 타는 덩어리의 간격(초)
    private const float Climb = .34f;        // 배에서 입까지 오르는 시간(초)
    private const float Heave = 4f / 15f;    // 토하는 동안 울컥이는 간격. 줄기가 굵어지는 박자(RotAcidArt.Pour)와 같다

    /// <summary>지금의 덩어리들. 담즙이 끓지 않으면 거짓이다.</summary>
    /// <param name="alpha">두 틱 사이.</param>
    public static bool Fill(World world, Enemy e, float alpha, Span<Lump> to)
    {
        to.Clear();
        ref readonly var a = ref e.Action;
        if (!a.Active || BossWarningArt.Current(e, includeRecovery: true) is not { Def.Telegraph.Time: > 0f } pattern) return false;
        float windup = pattern.Def.Telegraph!.Time;
        // 0 은 쏟아지기 시작하는 때다.
        float t = a.Stage == 0 ? MathF.Min(a.T - (1f - alpha) * World.Dt - windup, 0f) : (world.Tick - a.BeginTick + alpha - 1f) * World.Dt;
        if (a.Stage > 1) return false;
        return pattern.Actions switch
        {
            [Vomit, ..] => Retch(t, windup, to),
            [FistBlow { Params.Motion: FistMotion.Crush }] => Pump(t, windup, to),
            [Barrage { Params: var shots }, ..] => Boil(t, windup, pattern.Def.Id == "rupture" ? 0f : (shots.Waves - 1) * shots.Interval, shots.Interval, to),
            _ => false
        };
    }

    private static float Smooth(float from, float to, float x)
    {
        float u = Math.Clamp((x - from) / (to - from), 0f, 1f);
        return u * u * (3f - 2f * u);
    }

    /// <summary>몸통이 끓는다. 쏟는 동안에는 파도마다 움찔하며 줄어든다.</summary>
    private static bool Boil(float t, float windup, float spray, float gap, Span<Lump> to)
    {
        if (t > spray + .25f) return false;
        float u = 1f + MathF.Min(0f, t) / windup, clock = t + windup;
        float left = t <= 0f ? 1f : spray > 0f ? (1f - .55f * Math.Clamp(t / spray, 0f, 1f)) * (1f - Smooth(spray, spray + .25f, t)) : 1f - Smooth(0f, .2f, t);
        // 한 번 쏟을 때마다 꺼졌다가 다음 파도까지 다시 찬다.
        if (t > 0f && spray > 0f) left *= .45f + .55f * Smooth(0f, .8f, t % gap / gap);
        float throb = .84f + .16f * MathF.Sin(clock * (9f + 9f * u));
        to[0] = new(new(0f, 17f, 32f), .9f * Smooth(0f, .9f, u) * left, 17f, .66f * Smooth(0f, .45f, u) * left * throb);
        for (int i = 0; i < Boils.Length; i++)
        {
            float v = StableHash.ToUnit(StableHash.Of(0x81u, (uint)i)), w = StableHash.ToUnit(StableHash.Of(0x82u, (uint)i));
            float start = .02f + .46f * i / Boils.Length;
            float swell = Smooth(start, start + .24f, u) * (.76f + .24f * MathF.Sin(clock * (10f + 8f * w) + v * MathF.Tau)) * left;
            to[i + 1] = new(Boils[i], (i == 0 ? 2.6f : 1.5f + .9f * w) * swell, i == 0 ? 4.4f : 3.0f + 1.2f * v, swell);
        }
        return true;
    }

    private static Vector3 On(Vector3[] way, float s)
    {
        float along = Math.Clamp(s, 0f, 1f) * (way.Length - 1);
        int k = Math.Min((int)along, way.Length - 2);
        return Vector3.Lerp(way[k], way[k + 1], along - k);
    }

    /// <summary>덩어리들이 줄지어 팔을 타고 주먹까지 간다. 내리찍으면 터져 나가 살에는 남지 않는다.</summary>
    private static bool Pump(float t, float windup, Span<Lump> to)
    {
        if (t >= 0f) return false;
        float u = 1f + t / windup, clock = t + windup;
        to[0] = new(new(0f, 19f, 32f), 0f, 12f, .34f * Smooth(0f, .3f, u) * (1f - .7f * Smooth(.6f, 1f, u)));
        to[1] = new(Arm[^1], 1.6f * Smooth(.2f, .7f, u), 8f, .8f * Smooth(.14f, .5f, u));
        int n = 2;
        for (int i = 0; n < Count; i++)
        {
            float s = (clock - i * Gap) / Reach;
            if (s <= 0f || i * Gap + Reach > windup) break;
            if (s >= 1f) continue;
            // 가슴은 앞쪽 살만, 팔은 통째로 부푼다.
            float limb = Smooth(.25f, .45f, s), show = Smooth(0f, .12f, s) * (1f - Smooth(.92f, 1f, s));
            to[n++] = new(On(Arm, s), (2.3f + 1.5f * limb) * show, 5f + 2.4f * limb, .85f * show);
        }
        return true;
    }

    /// <summary>덩어리가 목을 타고 오른다. 준비하는 동안 둘이 올라와 입 안에 고이고, 토하는 동안에는 울컥일 때마다 하나씩 오른다.</summary>
    private static bool Retch(float t, float windup, Span<Lump> to)
    {
        const float over = MordenBody.Pour + .2f;
        if (t > over) return false;
        float u = 1f + MathF.Min(0f, t) / windup, ebb = 1f - Smooth(MordenBody.Pour * .55f, over, t);
        to[0] = new(new(0f, 19f, 32f), .8f * Smooth(0f, .5f, u) * ebb, 12f, .34f * Smooth(0f, .6f, u) * ebb);
        to[1] = new(Maw, 0f, 3.4f, Smooth(.55f, .95f, u) * ebb);
        int n = 2;
        for (int i = -1; i < 4 && n < Count; i++)
        {
            float s = 1f - (1f / 15f + i * Heave - t) / Climb;
            if (s is <= 0f or >= 1f) continue;
            float show = Smooth(0f, .2f, s) * (1f - Smooth(.86f, 1f, s));
            to[n++] = new(On(Gullet, s), (2.5f - 1.0f * s) * show, 5.4f - 1.8f * s, .85f * show);
        }
        return true;
    }
}
