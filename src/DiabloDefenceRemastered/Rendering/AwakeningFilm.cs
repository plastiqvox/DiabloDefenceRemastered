using Microsoft.Xna.Framework.Graphics;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 숲의 관에서 깨어나는 컷신의 시간표(2026-12-26). 장면은 다섯이다:
/// 관 속에서 올려다봄 → 땅 높이에서 뚜껑이 넘어짐 → 달을 등지고 일어섬 → 가면이 드러남 → 카메라가 떠올라 게임 각도에 멈춤.
/// 마지막 각도는 게임 카메라와 같아 게임 화면으로 그대로 이어진다.
/// </summary>
/// <remarks>자리는 관을 기준으로 적는다: r = 발치에서 볼 때 오른쪽, f = 머리 쪽, u = 위(하위 칸).</remarks>
public sealed class AwakeningFilm
{
    /// <summary>관의 가운데와 축. <c>tools/Room3D/forest.py</c> 의 HERO 를 방 메시 좌표로 옮긴 값이다.</summary>
    private static readonly XnaVector3 Grave = new(52.05f, -64.42f, 0f), Head = new(-0.8843f, 0.4668f, 0f), Side = new(0.4668f, 0.8843f, 0f);

    /// <summary>장면이 시작하는 시각(초).</summary>
    private const float Lid = 4.85f, Rise = 7.6f, Mask = 11.4f, Crane = 14.6f, End = 19.6f;
    /// <summary>안에서 두드리는 때와 뚜껑이 땅에 닿는 때.</summary>
    private static readonly float[] Knocks = [1.35f, 2.1f, 2.85f];
    private const float Shove = 3.3f, Slam = 6.1f;
    /// <summary>게임 화면 위아래 540px = 이만큼의 하위 칸.</summary>
    private const float GameSpan = 540f / 45.2548f;

    private int _ticks;

    public bool Done => _ticks >= (int)(End * World.TicksPerSecond);
    /// <summary>HUD 와 조작 안내가 나타나는 정도.</summary>
    public float Handover => Smooth(End - 0.7f, End, Now(0f));

    public void Tick() => _ticks++;

    private float Now(float alpha) => (_ticks + alpha) / World.TicksPerSecond;

    private static XnaVector3 P(float r, float f, float u) => Grave + Side * r + Head * f + XnaVector3.UnitZ * u;
    private static XnaVector3 D(float r, float f, float u) => XnaVector3.Normalize(Side * r + Head * f + XnaVector3.UnitZ * u);
    private static float Clamp01(float v) => Math.Clamp(v, 0f, 1f);
    private static float Smooth(float a, float b, float v) { var t = Clamp01((v - a) / (b - a)); return t * t * (3f - 2f * t); }
    private static float Ease(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);
    private static float Mix(float a, float b, float t) => a + (b - a) * t;

    /// <summary>
    /// 뚜껑: 안에서 밀어 올리면 오른쪽 모서리가 들리고, 왼쪽 긴 모서리(어깨에서 발치까지)를 축으로 넘어가 땅에 뒤집혀 눕는다. 마지막은 <paramref name="rest"/> 와 같다.
    /// </summary>
    private static Matrix LidPose(float t, Matrix rest)
    {
        var knock = 0f;
        foreach (var hit in Knocks)
            if (t > hit) knock += 0.075f * MathF.Exp(-(t - hit) * 7f) * MathF.Abs(MathF.Sin((t - hit) * 17f));
        // 천천히 들리다 제 무게로 넘어간다. 땅에 닿으면 한 번 낮게 튄다.
        float open = Clamp01((t - Shove) / (Slam - Shove)), angle = knock;
        if (t > Shove) angle = MathF.PI * MathF.Pow(open, 1.9f);
        if (t > Slam) angle = MathF.PI - 0.085f * MathF.Exp(-(t - Slam) * 6f) * MathF.Abs(MathF.Sin((t - Slam) * 15f));
        var closed = new Matrix(-Side.X, -Side.Y, 0f, 0f, Head.X, Head.Y, 0f, 0f, 0f, 0f, -1f, 0f, Grave.X, Grave.Y, 0.415f, 1f);
        XnaVector3 shoulder = P(-0.40f, 0.40f, 0.36f), foot = P(-0.21f, -1.05f, 0.36f), axis = XnaVector3.Normalize(foot - shoulder);
        Matrix Turned(float by) => closed * Matrix.CreateTranslation(-shoulder) * Matrix.CreateFromAxisAngle(axis, by) * Matrix.CreateTranslation(shoulder);
        Matrix pose = Turned(angle), flat = Turned(MathF.PI);
        // 다 넘어갈 즈음 축이 되는 모서리가 테두리에서 땅으로 미끄러지며 누운 방향으로 조금 돌아간다
        var fall = Smooth(0.62f, 1f, angle / MathF.PI);
        var yaw = MathF.Atan2(flat.M21 * rest.M22 - flat.M22 * rest.M21, flat.M21 * rest.M21 + flat.M22 * rest.M22) * fall;
        var at = pose.Translation + (rest.Translation - flat.Translation) * fall;
        pose.Translation = XnaVector3.Zero;
        pose *= Matrix.CreateRotationZ(yaw);
        pose.Translation = at;
        return pose;
    }

    /// <param name="focus">게임 카메라의 한가운데(주인공 발밑, 방 메시 좌표).</param>
    /// <param name="hero">세울 그림. 없으면 주인공 없이 돈다.</param>
    /// <param name="rest">뚜껑이 평소에 누운 자리.</param>
    public CinemaFrame At(float alpha, XnaVector3 focus, Matrix rest, Texture2D? hero)
    {
        var t = Now(alpha);
        var lid = LidPose(t, rest);
        const float bars = 0.128f;
        var shake = t > Slam ? MathF.Exp(-(t - Slam) * 7f) * 0.012f : 0f;
        foreach (var at in Knocks)
            if (t > at) shake += MathF.Exp(-(t - at) * 11f) * 0.004f;
        var jolt = new XnaVector3(MathF.Sin(t * 71f), MathF.Sin(t * 83f + 1f), MathF.Sin(t * 97f + 2f)) * shake;

        CinemaFigure? Figure(XnaVector3 foot, float key, float dark) => hero is null ? null : new CinemaFigure(hero, foot, 1.98f)
        {
            Base = new XnaVector3(0.055f, 0.060f, 0.076f) * dark,
            Cool = (new Vector2(-0.75f, -0.66f), new XnaVector3(1.05f, 1.20f, 1.50f)),
            Warm = (new Vector2(0.93f, 0.12f), new XnaVector3(0.95f, 0.46f, 0.15f)),
            Key = (new Vector2(0.455f, 0.095f), 0.085f, new XnaVector3(0.62f, 0.60f, 0.58f) * key),
        };

        if (t < Lid)
        {
            // 1. 관 속: 널 틈으로 새는 빛뿐이다. 두드릴 때마다 손에 쥔 지팡이의 수정이 뛰어 뚜껑 안쪽의 손톱자국을 비춘다. 밀어 올리면 우듬지와 달이 드러난다.
            var open = Smooth(Shove + 0.1f, Lid - 0.1f, t);
            var pulse = 0.10f * Smooth(0.2f, 1.2f, t);
            foreach (var at in Knocks)
                if (t > at) pulse += MathF.Exp(-(t - at) * 3.2f) * (1f - MathF.Exp(-(t - at) * 30f));
            pulse = (pulse + 0.35f * Smooth(Shove - 0.3f, Shove, t)) * (1f - 0.7f * open);
            return new CinemaFrame
            {
                Eye = P(0.02f, 0.44f, 0.045f) + jolt, Target = P(-0.02f + 0.40f * open, 0.18f + 0.10f * open, 1.05f), UpHint = Head,
                Fov = Mix(1.18f, 1.30f, open), Focus = Mix(0.36f, 40f, Smooth(0.05f, 0.45f, open)), Blur = 0.16f,
                Air = new XnaVector4(0f, 0.012f, 0f, 1f), Shafts = Mix(0.012f, 0.0016f, open), ShaftReach = Mix(1.4f, 12f, open),
                Disc = D(0.50f, -0.12f, 1f), DiscSize = 0.075f, ShadowAt = P(0f, 0f, 0.2f), ShadowHalf = 1.7f, Lamplight = 0f, Skylight = 1f,
                Ember = (P(0.20f, 0.02f, 0.16f), 1.15f, new XnaVector3(0.78f, 0.52f, 1.35f) * pulse),
                Lid = lid, Bars = bars, Bright = Smooth(0f, 1.1f, t),
            };
        }
        if (t < Rise)
        {
            // 2. 땅 높이: 뚜껑이 이쪽으로 넘어지며 안쪽의 손톱자국이 보인다.
            var s = (t - Lid) / (Rise - Lid);
            return new CinemaFrame
            {
                Eye = P(-2.55f + 0.10f * s, -1.35f, 0.58f) + jolt, Target = XnaVector3.Lerp(P(-0.10f, 0.05f, 0.46f), P(-0.55f, 0.05f, 0.24f), Smooth(5.6f, 6.6f, t)) + jolt,
                Fov = 0.66f, Focus = Mix(2.7f, 1.95f, Smooth(5.7f, 6.4f, t)), Blur = 0.70f, Disc = D(0.7f, 1f, 0.6f),
                Air = new XnaVector4(1.2f, 0.022f, 0.06f, 0.55f), Shafts = 0.0020f, ShaftReach = 14f,
                ShadowAt = P(-0.4f, 0.1f, 0.3f), ShadowHalf = 3.2f, Lid = lid, Bars = bars,
            };
        }
        if (t < Mask)
        {
            // 3. 달을 등지고 일어선다. 얼굴은 두건 속 어둠이다.
            var s = (t - Rise) / (Mask - Rise);
            return new CinemaFrame
            {
                Eye = P(1.05f - 0.20f * s, -5.0f + 0.55f * s, 0.42f), Target = P(-0.10f, 0f, 1.12f),
                Fov = 0.56f, Focus = 4.6f, Blur = 0.42f, Disc = D(-1.42f, 5f, 1.62f), DiscSize = 0.062f,
                Air = new XnaVector4(1.5f, 0.030f, 0.08f, 0.8f), Shafts = 0.0026f, ShaftReach = 16f,
                ShadowAt = P(0f, 0f, 0.6f), ShadowHalf = 4.2f, Lid = lid, Bars = bars,
                Figure = Figure(P(0f, -0.05f, -0.10f), 0f, 0.55f),
            };
        }
        if (t < Crane)
        {
            // 4. 가면이 빛 속으로 들어온다.
            var s = (t - Mask) / (Crane - Mask);
            return new CinemaFrame
            {
                Eye = P(-0.62f + 0.10f * s, -2.25f + 0.20f * s, 0.78f), Target = P(0.02f, 0f, 1.52f),
                Fov = 0.50f, Focus = 2.35f, Blur = 0.85f, Disc = D(-0.05f, 1f, 0.52f), DiscSize = 0.085f,
                Air = new XnaVector4(1.6f, 0.026f, 0.05f, 0.8f), Shafts = 0.0022f, ShaftReach = 14f,
                ShadowAt = P(0f, 0f, 0.8f), ShadowHalf = 3.4f, Lid = lid, Bars = bars,
                Figure = Figure(P(0f, -0.05f, -0.10f), Smooth(0.05f, 0.55f, s), 1.15f),
            };
        }

        // 5. 떠올라 게임 각도에 멈춘다. 멀어지면서 화각을 좁혀 원근이 사라진다.
        var k = Clamp01((t - Crane) / (End - 0.7f - Crane));
        var e = Ease(k);
        float yaw0 = MathF.Atan2(Head.Y, Head.X), yaw = Mix(yaw0, 3f * MathF.PI / 4f, e), pitch = Mix(0.02f, MathF.PI / 6f, Smooth(0f, 0.85f, k));
        var span = MathF.Exp(Mix(MathF.Log(3.1f), MathF.Log(GameSpan), e));
        var far = MathF.Exp(Mix(MathF.Log(5.2f), MathF.Log(400f), e * e));
        var look = new XnaVector3(MathF.Cos(yaw) * MathF.Cos(pitch), MathF.Sin(yaw) * MathF.Cos(pitch), -MathF.Sin(pitch));
        var aim = XnaVector3.Lerp(P(0f, 0f, 1.0f), focus, e);
        var game = Smooth(End - 0.7f, End - 0.1f, t);
        return new CinemaFrame
        {
            Eye = aim - look * far, Target = aim, Fov = 2f * MathF.Atan(span * 0.5f / far),
            Focus = far, Blur = 0.35f * (1f - Smooth(0f, 0.5f, k)), Disc = D(-1.42f, 5f, 1.62f), DiscSize = 0.062f,
            Air = new XnaVector4(MathF.Max(1.5f, far - 14f), 0.030f * (1f - e), 0.07f * (1f - e), 0.8f),
            Shafts = 0.0026f * (1f - e), ShaftReach = 18f,
            ShadowAt = XnaVector3.Lerp(P(0f, 0f, 0.6f), focus, e), ShadowHalf = Mix(4.2f, 11f, e), Lid = lid,
            Bars = bars * (1f - game), Game = game,
            Figure = Figure(P(0f, -0.05f, -0.10f), 0.6f * (1f - e), 1f),
        };
    }
}
