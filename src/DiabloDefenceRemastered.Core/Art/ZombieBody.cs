using DiabloDefenceRemastered.Core.Sim;

namespace DiabloDefenceRemastered.Core.Art;

public enum ZombieMove : byte { Flail, Lunge, Hold, Miss, Feign, Snatch }

/// <summary>좀비의 공격과 쓰러진 뒤의 몸. 그림의 장, 걸음, 손과 입의 자리, 충돌이 같은 표를 읽는다. 시각은 동작을 시작한 때부터 잰다.</summary>
/// <remarks>표(<c>ZombieBodyTable.cs</c>)와 시트(<see cref="CryptSheet.Zombie"/>)는 <c>UnitScalePack --zombie-body</c> 가 굽는다.</remarks>
public static partial class ZombieBody
{
    public const float FrameTime = 1f / 30f;

    /// <param name="Contact">닿는 때.</param>
    public readonly record struct Clip(int First, int Count, float Contact = 0f)
    {
        public float End => Count * FrameTime;
        public int At(float t) => First + Math.Clamp((int)MathF.Floor(t / FrameTime + 1e-3f), 0, Count - 1);
    }

    public static readonly Clip Flail = new(0, 62, 30 * FrameTime);
    /// <summary>덮쳐서 붙들고 두 번 물기까지. 못 붙들면 <see cref="Contact"/> 에서 <see cref="Miss"/> 로 갈라진다.</summary>
    public static readonly Clip Lunge = new(62, 84, 38 * FrameTime);
    public static readonly Clip Miss = new(146, 62);
    public static readonly Clip Feign = new(208, 70);
    public static readonly Clip Crawl = new(278, 36);
    public static readonly Clip Snatch = new(314, 54, 23 * FrameTime);
    /// <summary>왼팔을 뻗을 차례에서 상체를 세우는 앞부분. 그 뒤로는 <see cref="Snatch"/> 와 같다.</summary>
    private static readonly Clip OtherRear = new(368, 10);
    public static readonly Clip Perish = new(378, 30);
    public const int Frames = 408;

    /// <summary>덮친 뒤 물어뜯는 때(<see cref="Lunge"/> 기준).</summary>
    public static readonly float[] Bites = [Lunge.Contact + .25f, Lunge.Contact + .75f];
    /// <summary>낚아챈 발목을 무는 때(<see cref="Snatch"/> 기준).</summary>
    public static readonly float SnatchBite = Snatch.Contact + .4f;
    /// <summary>쓰러진 몸이 바닥에 멎은 때와 다시 꿈틀대기 시작하는 때(<see cref="Feign"/> 기준).</summary>
    public const float Settled = .9f, Stirs = 1.5f;
    /// <summary>팔을 한 바퀴 젓는 동안 나아가는 거리(바닥 px).</summary>
    public const float Stroke = 40f;

    public static Clip Of(ZombieMove move) => move switch
    {
        ZombieMove.Flail => Flail,
        ZombieMove.Lunge or ZombieMove.Hold => Lunge,
        ZombieMove.Miss => Miss,
        ZombieMove.Feign => Feign,
        _ => Snatch
    };

    /// <summary>지금 그릴 장.</summary>
    public static int Frame(Enemy e)
    {
        ref readonly var a = ref e.Action;
        if (!a.Active) return Crawl.First + Math.Clamp((int)(e.Haul * Crawl.Count), 0, Crawl.Count - 1);
        var move = (ZombieMove)a.Sub;
        return move == ZombieMove.Snatch && a.Count > 0 && a.T < OtherRear.End ? OtherRear.At(a.T) : Of(move).At(a.T);
    }

    /// <summary>쓰러져 있던 몸이 숨질 때 그릴 첫 장과 끝 장. 죽은 척하던 몸은 그대로 멎는다.</summary>
    public static (int From, int To) Death(Enemy e)
    {
        if (e.Action.Active && (ZombieMove)e.Action.Sub == ZombieMove.Feign && e.Action.T < Stirs + .4f)
        {
            int now = Feign.At(e.Action.T);
            return (now, Math.Max(now, Feign.At(Settled)));
        }
        return (Perish.First, Perish.First + Perish.Count - 1);
    }

    /// <summary>바닥에서 그쪽으로 한 걸음이 화면에 보이는 길이의 비율. 옆이 1, 위아래가 .5 다.</summary>
    public static float Squash(Vector2 dir) => dir.Length() / MathF.Max(1e-4f, new Vector2(dir.X, dir.Y * 2f).Length());

    /// <summary>한 틱에 나아가는 거리(화면 px). 물러서면 음수다.</summary>
    public static float Advance(Clip clip, float before, float now, float scale, Vector2 dir) =>
        (Cell(clip, now, 0) - Cell(clip, before, 0)) * scale * Squash(dir);

    /// <summary>기는 몸이 지금 끌려가는 빠르기. 한 바퀴의 평균이 1 이다.</summary>
    public static float Pull(float phase)
    {
        const float d = .012f;
        return (Along(phase + d) - Along(phase - d)) / (2f * d * Stroke);

        static float Along(float at)
        {
            float turns = MathF.Floor(at), x = (at - turns) * Crawl.Count * 2;
            int i = Math.Min((int)x, Crawl.Count * 2 - 1), row = Crawl.First * 2;
            float a = Rows[(row + i) * Stride], b = i + 1 < Crawl.Count * 2 ? Rows[(row + i + 1) * Stride] : Rows[row * Stride] + Stroke;
            return a + (b - a) * (x - i) + turns * Stroke;
        }
    }

    /// <summary>화면 자리(발 기준)의 바닥과 거기서 들린 만큼.</summary>
    public readonly record struct Spot(Vector2 Floor, float Lift)
    {
        public Vector2 At => Floor - new Vector2(0f, Lift);
        public static Spot Lerp(Spot a, Spot b, float u) => new(Vector2.Lerp(a.Floor, b.Floor, u), a.Lift + (b.Lift - a.Lift) * u);
    }

    public enum Joint { RightClaw = 1, RightElbow = 4, LeftClaw = 7, Mouth = 10, Chest = 13 }

    private const int Stride = 16;   // 나아간 거리, 오른손 끝, 오른 팔꿈치, 왼손 끝, 입, 가슴

    /// <summary>그 순간 손이나 입의 자리. 그림이 여덟 방향이므로 자리도 그림의 방향을 따른다.</summary>
    public static Spot Pose(Clip clip, float t, Joint joint, Vector2 dir, float scale)
    {
        int k = (int)joint, column = RoyalStaff.Row(dir, out bool flip);
        float x = Cell(clip, t, k), y = Cell(clip, t, k + 1), z = MathF.Max(0f, Cell(clip, t, k + 2));
        var (sin, cos) = MathF.SinCos(-MathF.PI - column * MathF.PI / 4f);
        float across = x * cos - y * sin, away = x * sin + y * cos;
        return new(new Vector2(flip ? -across : across, away * -.5f) * scale, z * .866f * scale);
    }

    private static float Cell(Clip clip, float t, int k)
    {
        float x = Math.Clamp(t * 2f / FrameTime, 0f, clip.Count * 2 - 1);
        int i = Math.Min((int)x, clip.Count * 2 - 2), at = (clip.First * 2 + i) * Stride + k;
        return Rows[at] + (Rows[at + Stride] - Rows[at]) * (x - i);
    }

    // 주인공과 좀비의 자리는 앞발 끝이라 몸이 선 바닥은 그보다 조금 위다. 바닥은 세로로 눌려 있어 펴서 잰다.
    private const float HeroFloor = 4f, Depth = 1.4f, HeroHeight = 68f;

    /// <summary>지난 틱에서 이번 틱까지 팔꿈치에서 손끝까지가 지나간 자리에 몸이 있었는지.</summary>
    public static bool ArmTouches(Clip clip, Vector2 foot, float scale, Vector2 dir, float before, float now, Vector2 hero, float heroRadius, bool both, float width)
    {
        const int steps = 4;
        for (int s = 1; s <= steps; s++)
        {
            float t = before + (now - before) * s / steps;
            var elbow = Pose(clip, t, Joint.RightElbow, dir, scale);
            if (Near(elbow, Pose(clip, t, Joint.RightClaw, dir, scale)) || (both && Near(Pose(clip, t, Joint.Chest, dir, scale), Pose(clip, t, Joint.LeftClaw, dir, scale)))) return true;
        }
        return false;

        bool Near(Spot from, Spot to)
        {
            for (int k = 0; k <= 4; k++)
            {
                var p = Spot.Lerp(from, to, k / 4f);
                if (p.Lift < HeroHeight && Reaches(foot + p.Floor, hero, heroRadius + width * scale)) return true;
            }
            return false;
        }
    }

    public static bool MouthTouches(Clip clip, float t, Vector2 foot, float scale, Vector2 dir, Vector2 hero, float heroRadius) =>
        Reaches(foot + Pose(clip, t, Joint.Mouth, dir, scale).Floor, hero, heroRadius + 9f * scale);

    private static bool Reaches(Vector2 at, Vector2 hero, float reach)
    {
        var gap = hero - at - new Vector2(0f, HeroFloor);
        gap.Y *= Depth;
        return gap.LengthSquared() <= reach * reach;
    }

    /// <summary>가슴이 선 자세에서 옮겨 간 만큼. 상처와 불이 몸을 따라간다.</summary>
    public static Vector2 ChestOffset(int frame, Vector2 dir)
    {
        var clip = new Clip(Math.Min(frame, Frames - 2), 2);
        return Pose(clip, 0f, Joint.Chest, dir, 1f).At - Pose(new(0, 2), 0f, Joint.Chest, dir, 1f).At;
    }
}
