using DiabloDefenceRemastered.Core.Geometry;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

namespace DiabloDefenceRemastered.Core.Art;

/// <summary>순례자가 지금 하는 것(<c>ActionState.Stage</c>). 그림의 동작 하나씩에 맞춘다.</summary>
public enum PilgrimMove : byte
{
    /// <summary>비석을 더듬거나 엎드려 빈다. 아직 주인공을 알아채지 못했다.</summary>
    Keep,
    Notice, Rise,
    /// <summary>고꾸라지듯 달려들며 지팡이를 한 번 휘두른다.</summary>
    Swing,
    /// <summary>소매 속 촉수를 앞으로 후려 뻗는다.</summary>
    Lash,
    Cast, Stagger
}

/// <summary>
/// 순례자의 동작 시간과 그림 속 자리. 몸 그림의 장, 지팡이·촉수가 닿는 판정, 볼트가 떠나는 자리가 같은 표를 읽는다.
/// 표는 <c>tools/PilgrimSprites/measure.py</c> 가 모형에서 잰 값이라 동작을 고치면 함께 다시 잰다.
/// </summary>
public static class PilgrimBody
{
    /// <summary>한 번씩 하는 동작의 장 간격과 제자리 동작의 장 간격(초).</summary>
    public const float FrameTime = 1f / 15f, IdleTime = .16f, HitTime = .06f;
    public const int CastFrames = 24, SwingFrames = 32, LashFrames = 24, NoticeFrames = 12, RiseFrames = 14, StaggerFrames = 6, KeepFrames = 12;
    /// <summary>촉수를 튕겨 볼트가 떠나는 장(0부터).</summary>
    public const int CastRelease = 13;
    /// <summary>촉수가 곧추서 볼트가 맺히기 시작하는 때(초).</summary>
    public const float CastGather = .3f;

    /// <summary>지팡이가 몸 뒤를 떠나 반대쪽에서 멈출 때까지(초). 이동안 닿으면 맞는다.</summary>
    public const float SwingOn = .86f, SwingOff = 1.14f;
    private const float SweptFrom = .8f;
    /// <summary>달려드는 쪽을 더 돌리지 못하는 때(초).</summary>
    public const float SwingAim = .6f;
    /// <summary>촉수가 앞으로 나가 있는 동안(초).</summary>
    public const float LashOn = LashFrom * FrameTime, LashOff = (LashFrom + LashRows - 1) * FrameTime;
    private const int LashFrom = 11, LashRows = 6, LashPoints = 6, Rate = 60;

    private static readonly (float T, float Way)[] Strides =
        [(0f, 0f), (.28f, 0f), (.46f, 11f), (.62f, 33f), (.78f, 59f), (.95f, 86f), (1.07f, 99f), (1.2f, 106f), (1.4f, 110f)];

    /// <summary>동작 하나의 길이(초). 지켜보거나 비는 것은 끝이 없다.</summary>
    public static float Length(PilgrimMove move) => move switch
    {
        PilgrimMove.Notice => NoticeFrames * FrameTime,
        PilgrimMove.Rise => RiseFrames * FrameTime,
        PilgrimMove.Swing => SwingFrames * FrameTime,
        PilgrimMove.Lash => LashFrames * FrameTime,
        PilgrimMove.Cast => CastFrames * FrameTime,
        PilgrimMove.Stagger => StaggerFrames * HitTime,
        _ => float.PositiveInfinity,
    };

    /// <summary>순례자가 그리는 몸짓: 시트의 동작 이름과 장(1부터). 걷기·서기·쓰러짐은 클립이 그린다(null).</summary>
    public static (string Action, int Frame)? Pose(Enemy e)
    {
        if (!e.Action.Active || e.Kit.Part(e.PhaseIdx, e.Action.PartIndex) is not Pilgrim) return null;
        var move = (PilgrimMove)e.Action.Stage;
        var t = e.Action.T;
        return move switch
        {
            // 나란히 선 둘이 같은 박자로 흔들리지 않게 저마다 다른 데서 시작한다.
            PilgrimMove.Keep => (e.Action.Sub == Pilgrim.Praying ? "pray" : "gaze", 1 + ((int)(t / IdleTime) + e.Id.Slot * 5) % KeepFrames),
            PilgrimMove.Notice => ("notice", At(t, FrameTime, NoticeFrames)),
            PilgrimMove.Rise => ("rise", At(t, FrameTime, RiseFrames)),
            PilgrimMove.Swing => ("swing", At(t, FrameTime, SwingFrames)),
            PilgrimMove.Lash => ("attack", At(t, FrameTime, LashFrames)),
            PilgrimMove.Cast => ("cast", At(t, FrameTime, CastFrames)),
            _ => ("hit", At(t, HitTime, StaggerFrames)),
        };
        static int At(float t, float step, int frames) => 1 + Math.Clamp((int)(t / step + 1e-3f), 0, frames - 1);
    }

    /// <summary>그때까지 달려든 거리(땅 기준 px).</summary>
    public static float Lunge(float t)
    {
        for (var i = 1; i < Strides.Length; i++)
            if (t < Strides[i].T)
                return MathX.Lerp(Strides[i - 1].Way, Strides[i].Way, Math.Clamp((t - Strides[i - 1].T) / (Strides[i].T - Strides[i - 1].T), 0f, 1f));
        return Strides[^1].Way;
    }

    /// <summary>발에서 잰 촉수 끝 아래 바닥 자리와 끝의 높이(1배 화면 px). <paramref name="column"/> = 8방향 열, <paramref name="frame"/> = 시전 장(0부터).</summary>
    public static (Vector2 Ground, float Height) CastTip(int column, int frame)
    {
        var at = 3 * (column * CastFrames + Math.Clamp(frame, 0, CastFrames - 1));
        var tips = Tips;
        return (new Vector2(tips[at], tips[at + 1]) / 10f, tips[at + 2] / 10f);
    }

    /// <summary>휘두르는 지팡이의 쥔 손과 끝. 발에서 잰 바닥 자리(화면 px)와 높이.</summary>
    public static (Vector2 Hand, float HandHeight, Vector2 Tip, float TipHeight) Staff(int column, float t)
    {
        var last = Swept.Length / 6 - 1;
        var row = Math.Clamp((t - SweptFrom) * Rate, 0f, last);
        int i = Math.Min((int)row, last - 1);
        var hand = Vector3.Lerp(Read(Swept, 2 * i), Read(Swept, 2 * i + 2), row - i);
        var tip = Vector3.Lerp(Read(Swept, 2 * i + 1), Read(Swept, 2 * i + 3), row - i);
        return (Floor(hand, column), hand.Z * Tall, Floor(tip, column), tip.Z * Tall);
    }

    /// <summary><paramref name="before"/>~<paramref name="now"/> 사이에 지팡이가 <paramref name="hero"/> 의 몸을 지나갔는가.</summary>
    public static bool StaffTouches(Vector2 foot, int column, float before, float now, Vector2 hero, float radius)
    {
        if (now < SwingOn || before > SwingOff) return false;
        for (var i = 0; i <= 4; i++)
        {
            var staff = Staff(column, Math.Clamp(MathX.Lerp(before, now, i / 4f), SwingOn, SwingOff));
            if (Near(hero - foot, staff.Hand, staff.Tip) < radius + StaffRadius) return true;
        }
        return false;
    }

    /// <summary>뻗어 나가는 촉수가 <paramref name="hero"/> 의 몸에 닿았는가.</summary>
    public static bool LashTouches(Vector2 foot, int column, float t, Vector2 hero, float radius)
    {
        if (t is < LashOn or > LashOff) return false;
        var row = Math.Clamp(t / FrameTime - LashFrom, 0f, LashRows - 1);
        int i = Math.Min((int)row, LashRows - 2);
        var last = Vector2.Zero;
        for (var k = 0; k < LashPoints; k++)
        {
            var p = Floor(Vector3.Lerp(Read(Lashed, i * LashPoints + k), Read(Lashed, (i + 1) * LashPoints + k), row - i), column);
            if (k > 0 && Near(hero - foot, last, p) < radius + LashRadius) return true;
            last = p;
        }
        return false;
    }

    private const float StaffRadius = 3f, LashRadius = 3f;
    /// <summary>30도 내려다볼 때 높이가 화면에서 줄어드는 비율.</summary>
    private const float Tall = .866f;

    private static Vector3 Read(ReadOnlySpan<short> table, int at) => new Vector3(table[3 * at], table[3 * at + 1], table[3 * at + 2]) / 10f;

    // 몸 좌표(오른쪽·앞)를 그 방향으로 선 몸의 바닥 자리(화면 px)로 돌린다.
    private static Vector2 Floor(Vector3 p, int column)
    {
        var (sin, cos) = MathF.SinCos(-MathF.PI - column * MathF.PI / 4f);
        return new Vector2(p.X * cos - p.Y * sin, -(p.X * sin + p.Y * cos) / FacingMath.IsoYScale);
    }

    // 바닥은 세로로 눌려 있어 펴서 잰다.
    private static float Near(Vector2 at, Vector2 a, Vector2 b)
    {
        at.Y *= FacingMath.IsoYScale;
        a.Y *= FacingMath.IsoYScale;
        b.Y *= FacingMath.IsoYScale;
        return Vector2.Distance(at, Geo.ClosestOnSegment(at, a, b));
    }

    // SweptFrom 부터 1/60초마다 한 줄, 쥔 손과 지팡이 끝의 몸 좌표(오른쪽·앞·위, 0.1px)
    private static ReadOnlySpan<short> Swept =>
    [
        185, 55, 373, 567, -353, 485,
        184, 52, 376, 568, -353, 492,
        184, 50, 378, 570, -352, 498,
        184, 49, 379, 573, -349, 502,
        185, 50, 380, 578, -343, 504,
        198, 65, 374, 632, -286, 489,
        222, 103, 359, 733, -132, 447,
        238, 155, 338, 800, 76, 390,
        240, 200, 320, 807, 258, 343,
        228, 244, 304, 763, 439, 305,
        196, 292, 287, 648, 639, 265,
        155, 329, 271, 489, 789, 233,
        120, 350, 260, 349, 870, 214,
        82, 364, 251, 182, 923, 202,
        29, 367, 244, -60, 928, 195,
        -19, 354, 239, -276, 861, 194,
        -45, 340, 235, -399, 785, 195,
        -63, 330, 230, -484, 712, 195,
        -82, 316, 226, -568, 608, 196,
        -95, 300, 222, -625, 498, 197,
        -100, 290, 220, -648, 426, 197,
        -102, 285, 218, -655, 390, 194,
        -104, 281, 216, -660, 357, 188,
        -106, 277, 213, -662, 329, 180,
        -107, 274, 211, -662, 306, 173
    ];

    // 장마다 한 줄, 뿌리에서 끝까지 여섯 점의 몸 좌표(0.1px)
    private static ReadOnlySpan<short> Lashed =>
    [
        -179, 57, 395, -131, 40, 146, -131, 120, 81, -68, 208, 65, 30, 209, 63, 49, 177, 89,
        -118, 149, 424, -108, 220, 357, -77, 341, 336, -89, 463, 291, -76, 545, 255, -28, 589, 268,
        -44, 299, 360, -12, 432, 399, 74, 560, 407, 55, 721, 343, 55, 868, 286, 148, 938, 290,
        -74, 301, 355, -37, 433, 394, 53, 558, 402, 39, 719, 338, 43, 867, 281, 139, 933, 286,
        -113, 297, 351, -77, 429, 390, 13, 555, 398, -2, 716, 334, 2, 864, 277, 97, 931, 281,
        -155, 279, 345, -122, 407, 378, -38, 534, 384, -55, 692, 321, -54, 834, 266, 37, 901, 271
    ];

    // 방향마다 한 줄, 장마다 바닥 x·바닥 y·높이(0.1px)
    private static ReadOnlySpan<short> Tips =>
    [
        -78, 47, 75, -76, 49, 82, -53, 77, 167, -23, 125, 306, -2, 175, 451, 2, 203, 538, 7, 203, 542, -3, 203, 550, 4, 202, 545, -3, 201, 551, 37, 190, 553, 125, 163, 554, 102, 252, 490, -73, 373, 343, -57, 372, 339, -17, 370, 336, 40, 364, 331, 58, 338, 307, 37, 285, 253, 9, 222, 207, -18, 148, 177, -54, 89, 127, -76, 57, 89, -80, 48, 76,
        -122, 5, 75, -123, 8, 82, -146, 36, 167, -193, 80, 306, -248, 123, 451, -285, 144, 538, -283, 146, 542, -289, 143, 550, -283, 144, 545, -286, 141, 551, -243, 148, 553, -141, 159, 554, -285, 214, 490, -578, 238, 343, -566, 242, 339, -535, 256, 336, -486, 271, 331, -437, 259, 307, -377, 215, 253, -308, 160, 207, -222, 98, 177, -164, 44, 127, -134, 14, 89, -124, 5, 76,
        -93, -39, 75, -98, -38, 82, -154, -26, 167, -250, -12, 306, -349, -1, 451, -405, 1, 538, -407, 3, 542, -406, -1, 550, -404, 2, 545, -402, -1, 551, -380, 19, 553, -325, 63, 554, -505, 51, 490, -745, -36, 343, -743, -29, 339, -740, -8, 336, -727, 20, 331, -675, 29, 307, -571, 19, 253, -444, 5, 207, -296, -9, 177, -178, -27, 127, -114, -38, 89, -95, -40, 76,
        -11, -61, 75, -16, -61, 82, -71, -73, 167, -160, -96, 306, -246, -124, 451, -288, -142, 538, -292, -141, 542, -285, -144, 550, -289, -142, 545, -282, -143, 551, -295, -121, 553, -319, -71, 554, -429, -142, 490, -475, -289, 343, -485, -283, 339, -512, -268, 336, -542, -243, 331, -518, -218, 307, -430, -189, 253, -321, -154, 207, -196, -111, 177, -88, -82, 127, -27, -67, 89, -11, -62, 76,
        78, -47, 75, 76, -49, 82, 53, -77, 167, 23, -125, 306, 2, -175, 451, -2, -203, 538, -7, -203, 542, 3, -203, 550, -4, -202, 545, 3, -201, 551, -37, -190, 553, -125, -163, 554, -102, -252, 490, 73, -373, 343, 57, -372, 339, 17, -370, 336, -40, -364, 331, -58, -338, 307, -37, -285, 253, -9, -222, 207, 18, -148, 177, 54, -89, 127, 76, -57, 89, 80, -48, 76,
        122, -5, 75, 123, -8, 82, 146, -36, 167, 193, -80, 306, 248, -123, 451, 285, -144, 538, 283, -146, 542, 289, -143, 550, 283, -144, 545, 286, -141, 551, 243, -148, 553, 141, -159, 554, 285, -214, 490, 578, -238, 343, 566, -242, 339, 535, -256, 336, 486, -271, 331, 437, -259, 307, 377, -215, 253, 308, -160, 207, 222, -98, 177, 164, -44, 127, 134, -14, 89, 124, -5, 76,
        93, 39, 75, 98, 38, 82, 154, 26, 167, 250, 12, 306, 349, 1, 451, 405, -1, 538, 407, -3, 542, 406, 1, 550, 404, -2, 545, 402, 1, 551, 380, -19, 553, 325, -63, 554, 505, -51, 490, 745, 36, 343, 743, 29, 339, 740, 8, 336, 727, -20, 331, 675, -29, 307, 571, -19, 253, 444, -5, 207, 296, 9, 177, 178, 27, 127, 114, 38, 89, 95, 40, 76,
        11, 61, 75, 16, 61, 82, 71, 73, 167, 160, 96, 306, 246, 124, 451, 288, 142, 538, 292, 141, 542, 285, 144, 550, 289, 142, 545, 282, 143, 551, 295, 121, 553, 319, 71, 554, 429, 142, 490, 475, 289, 343, 485, 283, 339, 512, 268, 336, 542, 243, 331, 518, 218, 307, 430, 189, 253, 321, 154, 207, 196, 111, 177, 88, 82, 127, 27, 67, 89, 11, 62, 76,
    ];
}
