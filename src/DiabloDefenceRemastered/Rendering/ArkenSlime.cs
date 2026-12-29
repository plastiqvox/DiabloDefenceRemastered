using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 촉수가 때린 자리에 남는 것: 튀는 점액, 바닥의 젖은 자국, 뻗는 한두 장 동안 번져 보이는 살(2026-12-29).
/// 지팡이는 유리 띠를 남기고 촉수는 이것만 남긴다. 둘이 같은 자국을 남기면 무엇에 맞았는지 구별되지 않는다.
/// </summary>
internal sealed class ArkenSlime
{
    /// <param name="Go">튀는 쪽과 빠르기(땅 기준 px/초). 0 에 가까우면 둘레로 고르게 튄다.</param>
    private readonly record struct Blot(Vector2 At, Vector2 Go, float Lift, float Time, float Power, uint Seed);

    private const float Pull = 640f, Gone = 2.9f;
    // 살빛 점액, 피가 섞인 것, 젖어 비치는 것
    private static readonly Color Flesh = new(138, 44, 46), Dark = new(74, 12, 17), Wet = new(236, 168, 156, 90);

    private readonly List<Blot> _blots = [];

    public void Clear() => _blots.Clear();

    public void Splash(Vector2 at, Vector2 go, float lift, float time, float power, uint seed)
    {
        if (_blots.Count > 120) _blots.RemoveAt(0);
        _blots.Add(new(at, go, lift, time, power, seed));
    }

    // 방울 하나가 나는 길: 떨어지는 자리까지의 시간, 땅에서의 빠르기, 오르는 빠르기, 크기
    private static (Vector2 Foot, Vector2 Go, float Up, float Fall, float Size, float Tone) Drop(in Blot b, uint i)
    {
        uint key = StableHash.Of(b.Seed, i);
        float R(uint salt) => StableHash.ToUnit(StableHash.Of(key, salt));
        float speed = b.Go.Length(), turn = MathF.Tau * R(1), far = R(2);
        var around = new Vector2(MathF.Cos(turn), MathF.Sin(turn)) * (30f + 190f * far * far) * b.Power;
        var go = speed < 1f ? around : b.Go * (.25f + .75f * R(3)) + around * .45f;
        float up = (60f + 210f * R(4)) * (.55f + .45f * b.Power), high = b.Lift + 4f;
        return (b.At, new(go.X, go.Y / FacingMath.IsoYScale), up, (up + MathF.Sqrt(up * up + 2f * Pull * high)) / Pull, (2.0f + 5.2f * R(5) * R(5)) * (.75f + .35f * b.Power), R(6));
    }

    private static uint Many(in Blot b) => (uint)(6f + 26f * b.Power * b.Power);

    /// <summary>바닥에 떨어져 번진 점액. 2초 남짓 젖어 있다가 마른다.</summary>
    public void Floor(SpriteBatch batch, Primitives prim, float now)
    {
        _blots.RemoveAll(b => now - b.Time is > Gone or < -.5f);
        foreach (var b in _blots)
        {
            float age = now - b.Time;
            if (age < 0f) continue;
            if (b.Lift < 26f)
            {
                // 살이 닿은 자리에 눌려 퍼진 자국. 가장자리는 갈라진 덩어리로만 이룬다
                float spread = 1f - MathF.Exp(-age * 14f), dry = 1f - Ease(1.3f, 2.7f, age), wide = (16f + 22f * b.Power) * (.55f + .45f * spread);
                BatchX.Centered(batch, prim.Light, b.At, new Vector2(wide * 2.6f, wide * 1.3f), Color.Black * (.40f * dry));
                for (uint j = 0; j < 9; j++)
                {
                    uint key = StableHash.Of(b.Seed, 300u + j);
                    float a = j * 2.4f + StableHash.ToUnit(key), far = wide * .72f * MathF.Sqrt((j + .3f) / 9f), big = wide * (.62f - .34f * j / 9f) * (.8f + .4f * StableHash.ToUnit(StableHash.Of(key, 1u)));
                    var at = b.At + new Vector2(MathF.Cos(a), MathF.Sin(a) * .5f) * far;
                    BatchX.Centered(batch, prim.Circle, at, new Vector2(big, big * .5f), Color.Lerp(Dark, Flesh, .15f + .35f * StableHash.ToUnit(StableHash.Of(key, 2u))) * (.52f * dry));
                    // 젖은 동안에만 위쪽이 비친다
                    if (j % 2 == 0) BatchX.Centered(batch, prim.Light, at - new Vector2(big * .10f, big * .10f), new Vector2(big * .55f, big * .20f), Wet * (.55f * (1f - Ease(.5f, 1.9f, age))));
                }
            }
            for (uint i = 0; i < Many(b); i++)
            {
                var (foot, go, _, fall, size, tone) = Drop(b, i);
                float t = age - fall;
                if (t < 0f)
                {
                    BatchX.Centered(batch, prim.Light, foot + go * age, new Vector2(size * 2.4f, size * 1.2f), Color.Black * .34f);
                    continue;
                }
                float dry = 1f - Ease(.7f, 1.9f, t), spread = 1f - MathF.Exp(-t * 18f), big = size * (1.5f + 1.5f * spread);
                if (dry <= 0f) continue;
                BatchX.Centered(batch, prim.Circle, foot + go * fall, new Vector2(big, big * .5f), Color.Lerp(Dark, Flesh, tone * .6f) * (.72f * dry));
                if (tone > .5f) BatchX.Centered(batch, prim.Light, foot + go * fall - new Vector2(big * .12f, big * .1f), new Vector2(big * .5f, big * .22f), Wet * (.5f * dry * dry));
            }
        }
    }

    /// <summary>날아가는 점액. 나는 쪽으로 늘어지고 가는 줄기를 끈다.</summary>
    public void Air(SpriteBatch batch, Primitives prim, float now, float depth, float alpha)
    {
        foreach (var b in _blots)
        {
            float age = now - b.Time;
            if (age < 0f) continue;
            for (uint i = 0; i < Many(b); i++)
            {
                var (foot, go, up, fall, size, tone) = Drop(b, i);
                if (age >= fall) continue;
                var from = foot + go * age - new Vector2(0f, b.Lift + 4f + up * age - .5f * Pull * age * age);
                var going = new Vector2(go.X, go.Y - (up - Pull * age));
                float speed = going.Length(), turn = MathF.Atan2(going.Y, going.X) - MathF.PI * .5f, born = Math.Clamp(age * 30f, 0f, 1f) * alpha;
                if (tone > .3f) Bead(from - going * .026f, size * .42f, size * (1.2f + speed * .0040f), Dark * (.75f * born));
                Bead(from, size, size * (1.1f + speed * .0018f), Color.Lerp(Dark, Flesh, .35f + .65f * tone) * born);
                Bead(from - new Vector2(size * .16f, size * .22f), size * .30f, size * .42f, Wet * (.85f * born));

                void Bead(Vector2 at, float wide, float tall, Color color) =>
                    batch.Draw(prim.Circle, new XnaVector2(at.X, at.Y), null, color, turn, new XnaVector2(prim.Circle.Width, prim.Circle.Height) * .5f, new XnaVector2(wide / prim.Circle.Width, tall / prim.Circle.Height), SpriteEffects.None, depth);
            }
        }
    }

    /// <summary>뻗는 순간 번져 보이는 살. 앞 장과 지금 장 사이에 촉수가 있던 자리들을 엷게 겹친다. 한두 장이면 사라진다.</summary>
    /// <param name="joints">그때(<paramref name="t"/>초)의 뿌리부터 끝까지 여덟 점(화면 px).</param>
    public static void Smear(SpriteBatch batch, Primitives prim, float t, float back, float depth, float alpha, Action<float, Span<Vector2>> joints)
    {
        const int copies = 9, parts = 4;
        Span<Vector2> at = stackalloc Vector2[8];
        for (var c = copies; c >= 1; c--)
        {
            float q = c / (float)copies, pale = (1f - q) * (1f - q) * .20f * alpha;
            joints(t - back * q, at);
            for (var j = 1; j < 8; j++)      // 뿌리 쪽은 거의 움직이지 않아 번지지 않는다
                for (var k = 0; k < parts; k++)
                {
                    Vector2 a = Round(at[Math.Max(0, j - 2)], at[j - 1], at[j], at[Math.Min(7, j + 1)], k / (float)parts), b = Round(at[Math.Max(0, j - 2)], at[j - 1], at[j], at[Math.Min(7, j + 1)], (k + 1f) / parts), d = b - a;
                    float u = (j - 1 + (k + .5f) / parts) / 7f, wide = 21f * MathF.Pow(1f - u, .8f) + 2f, long_ = d.Length();
                    if (long_ < .3f || u < .25f) continue;
                    batch.Draw(prim.Pixel, new XnaVector2(a.X, a.Y), null, Flesh * (pale * Math.Clamp((u - .25f) * 5f, 0f, 1f)), MathF.Atan2(d.Y, d.X), new XnaVector2(0f, .5f), new XnaVector2(long_ + .6f, wide), SpriteEffects.None, depth);
                }
        }

        static Vector2 Round(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float q) => b + (c - a + (2f * a - 5f * b + 4f * c - d + (3f * (b - c) + d - a) * q) * q) * (.5f * q);
    }

    private static float Ease(float a, float b, float x)
    {
        float q = Math.Clamp((x - a) / (b - a), 0f, 1f);
        return q * q * (3f - 2f * q);
    }
}
