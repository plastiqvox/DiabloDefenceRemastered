using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

namespace DiabloDefenceRemastered.Core.Art;

/// <summary>무덤지기의 몸(2026-12-31). 대기부터 죽음까지의 장과 등불·삽날의 불을 시뮬레이션 시계로 고른다. 3D 몸(<c>own/monsters/gravedigger.rig</c>)과 이펙트가 같은 장을 쓴다.</summary>
/// <remarks>
/// 시각 0 은 치거나 던지는 순간이다. 파내기와 비틀거림, 등불 깨짐, 끌기, 빗나감은 그 동작이 시작하는 순간이 0 이다.
/// 구간 표는 <c>art-previews/…/gravedigger-3d-1231/model/bind.py</c> 가 적는 순서와 같다. 어긋나면 <c>GraveBodyTests</c> 가 잡는다.
/// </remarks>
public static class GraveBody
{
    public const float F = 1f / 15f;
    public const string File = "own/monsters/gravedigger.rig", SkinFile = "own/monsters/gravedigger.skins", PaintFile = "own/monsters/gravedigger.paint";

    public static readonly MordenBody.Clip Idle = new(0, 40, 0f), Walk = new(40, 18, 0f), Sweep = new(58, 15, -11 * F), Coiled = new(73, 6, 0f), Return = new(79, 8, -4 * F),
        Slam = new(87, 35, -11 * F), Raised = new(122, 7, 0f), Dirt = new(129, 26, -15 * F), Skull = new(155, 26, -13 * F), Hook = new(181, 24, -15 * F), Yank = new(205, 6, 0f),
        Drop = new(211, 13, -12 * F), Miss = new(224, 25, 0f), Dig = new(249, 38, 0f), Stagger = new(287, 28, 0f), Burst = new(315, 18, 0f), Die = new(333, 33, 0f);
    /// <summary>내디디며 치는 삼연타. 상체는 제자리에서 칠 때와 같고 두 발만 다르다. 나머지 장은 제자리의 것을 쓴다.</summary>
    public static readonly MordenBody.Clip SweepTread = new(366, 8, -4 * F), ReturnTread = new(374, 8, -4 * F), SlamTread = new(382, 8, -4 * F);
    public const int Frames = 390;

    /// <summary>따로 부르는 뼈.</summary>
    public const int Hip = 0, Chest = 2, Head = 4, Blade = 8, HandL = 11, Lantern = 32, Glass = 33, Load = 34, Bone = 35, Spike = 36, Band = 37, Bands = 3;
    /// <summary>날 끝과 그 양끝(날의 틀), 등불의 불꽃(등불의 틀), 움켜쥔 손바닥(손의 틀).</summary>
    public static readonly Vector3 Tip = new(0f, 0f, -32.4f), Wick = new(0f, 0f, -12.8f), Palm = new(0f, 2f, -6f);
    public const float BladeHalf = 12.5f;

    // 늦춘 내려찍기는 머리 위까지 들어 올린 뒤에 버틴다. 버티는 자세가 시작되는 때.
    private const float Held = .35f;
    /// <summary>어깨의 갈고리를 뽑는 때와, 빗나간 뒤 다시 꽂는 때.</summary>
    public const float Unhook = -8.7f * F, Rehook = 18 * F;

    /// <summary>이 틱에 보일 장.</summary>
    public static int Frame(Enemy e)
    {
        if (!Gravedigger.Acting(e, out var stage))
        {
            var set = e.CurrentSprites;
            bool walking = e.Anim.Clip == ClipKind.Walk;
            if ((walking ? set.Clips.Walk : set.Clips.Idle) is not { } clip) return Idle.Start;
            return (walking ? Walk : Idle).Loop(e.Anim.Time / MathF.Max(.01f, clip.Sprite.Def.Frames * (clip.FrameTime ?? set.FrameTime)));
        }
        ref readonly var a = ref e.Action;
        float t = a.T, late = Gravedigger.Delay(a), to = t - Gravedigger.Windup(a);
        return stage switch
        {
            Gravedigger.Sweep => Tread(a, to, SweepTread, Sweep),
            Gravedigger.Return => t < late ? Coiled.At(t) : Tread(a, to, ReturnTread, Return),
            Gravedigger.Slam when late > 0f => t < Held ? Slam.At(t - Gravedigger.Windup(Gravedigger.Slam)) : t < Held + late ? Raised.At(t - Held) : Tread(a, to, SlamTread, Slam),
            Gravedigger.Slam => Tread(a, to, SlamTread, Slam),
            Gravedigger.Dirt => Dirt.At(to),
            Gravedigger.Skull => Skull.At(to),
            Gravedigger.Hook => Hook.At(to),
            Gravedigger.Yank => Yank.At(t),
            Gravedigger.Drop => (to < 0f ? Drop : Slam).At(to),
            Gravedigger.Miss => Miss.At(t),
            Gravedigger.Dig => Dig.At(t),
            Gravedigger.Stagger => Stagger.At(t),
            _ => Burst.At(t),
        };
    }

    private static int Tread(in ActionState a, float to, MordenBody.Clip tread, MordenBody.Clip still) =>
        (a.DashLength > 0f && to >= tread.From && to < tread.From + tread.Count * F ? tread : still).At(to);

    // ── 불 ───────────────────────────────────────────────────

    /// <summary>등불과 삽날의 불. 평소가 1 이고, <paramref name="Alarm"/> 은 치기 직전의 밝은 빨강(0~1)이다.</summary>
    /// <param name="Skull">날에 얹은 해골에 옮겨붙은 불.</param>
    public readonly record struct Fire(float Lamp, float Blade, float Skull, float Alarm);

    /// <summary>치거나 던지기 이만큼 전에 불이 죽고, 이만큼 전에 확 살아난다.</summary>
    public const float Dark = .40f, Lit = .30f;
    private const float Peak = 2.2f, Low = .08f, Dull = .5f;

    /// <param name="now">보이는 장의 불(<see cref="IsellaRig.Moment"/>의 Glow 가 등불, Yaw 가 삽날이나 해골).</param>
    public static Fire Burning(Enemy e, in IsellaRig.Moment now)
    {
        bool acting = Gravedigger.Acting(e, out var stage), broken = Gravedigger.Slot(e).Limp;
        // 이 셋은 치는 동작이 아니다. 등불은 몸짓을 따라 밝아지고 어두워지되 밝은 빨강은 쓰지 않는다.
        if (acting && stage is Gravedigger.Dig or Gravedigger.Stagger or Gravedigger.Burst)
            return broken || stage == Gravedigger.Burst ? new(broken ? MathF.Min(.35f, now.Glow) : now.Glow, stage == Gravedigger.Burst ? now.Yaw * Dull : Dull, 0f, 0f) : new(now.Glow, 0f, 0f, 0f);
        float signal = acting ? Signal(e.Action) : 1f, alarm = Math.Clamp(signal - 1f, 0f, 1f);
        float skull = acting && stage == Gravedigger.Skull ? now.Yaw : 0f;
        return broken ? new(.10f, signal <= 1f ? signal * Dull : signal, skull, alarm) : new(signal, 0f, skull, alarm);
    }

    /// <summary>다음 타격을 알리는 불의 세기. 평소가 1 이다. 삼연타는 앞 타격의 빈틈에서부터 다음 타격을 센다.</summary>
    public static float Signal(in ActionState a)
    {
        float windup = Gravedigger.Windup(a), left = windup - a.T, since = -left;
        switch (a.Stage)
        {
            case Gravedigger.Sweep or Gravedigger.Return or Gravedigger.Slam or Gravedigger.Dirt or Gravedigger.Skull or Gravedigger.Hook or Gravedigger.Drop: break;
            default: return 1f;
        }
        if (left <= 0f && a.Stage is Gravedigger.Sweep or Gravedigger.Return)
        {
            var next = (byte)(a.Stage + 1);
            left = windup + Gravedigger.Recovery(a.Stage) - a.T + Gravedigger.Windup(next) + Gravedigger.Delay(a with { Stage = next });
        }
        else if (left > 0f && a.Stage is (Gravedigger.Return or Gravedigger.Slam))
            since = a.T + Gravedigger.Recovery((byte)(a.Stage - 1));       // 바로 앞 타격부터
        return left switch
        {
            < 0f => After(since),
            <= Lit => Peak - 4.2f * (Lit - left),
            <= Dark => Low,
            <= Dark + F => MathF.Min(.55f, After(since)),
            _ => After(since)
        };

        // 친 뒤에는 가라앉았다가 천천히 제 밝기로 돌아온다.
        static float After(float since) => since < 0f ? 1f : Math.Clamp(.4f + since / F * .1f, .55f, 1f);
    }

    // ── 숨기는 것 ─────────────────────────────────────────────

    /// <summary>갈고리가 어깨에 없는 장(뽑아 쥐었거나 던졌다).</summary>
    public static bool Unhooked(int frame) =>
        frame >= Hook.At(Unhook) && frame < Hook.Start + Hook.Count || frame >= Yank.Start && frame < Yank.Start + Yank.Count || frame >= Drop.Start && frame < Miss.At(Rehook);
}
