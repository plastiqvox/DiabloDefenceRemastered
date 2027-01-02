using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

namespace DiabloDefenceRemastered.Core.Art;

/// <summary>해골 대장의 몸(2027-01-01). 깃대가 등에 박혀 꼿꼿한 몸과, 그 깃대를 뽑아 허리가 꺾인 몸의 장을 시뮬레이션 시계로 고른다. 3D 몸(<c>own/monsters/captain.rig</c>)과 이펙트가 같은 장을 쓴다.</summary>
/// <remarks>
/// 시각 0 은 치거나 내려앉거나 종을 치는 순간이다. 빗나간 뒤와 벽에 박힌 뒤, 거두기, 대답, 비키기, 죽음은 그 동작이 시작하는 순간이 0 이다.
/// 구간 표는 <c>art-previews/…/captain-3d-0101/model/bind.py</c> 가 적는 순서와 같다. 어긋나면 <c>CaptainBodyTests</c> 가 잡는다.
/// </remarks>
public static class CaptainBody
{
    public const float F = 1f / 15f;
    public const string File = "own/monsters/captain.rig", SkinFile = "own/monsters/captain.skins", PaintFile = "own/monsters/captain.paint";

    public static readonly MordenBody.Clip Idle = new(0, 40, 0f), Walk = new(40, 16, 0f), CutA = new(56, 15, -11 * F), Held = new(71, 7, 0f), CutB = new(78, 10, -6 * F), CutC = new(88, 10, -6 * F),
        EndA = new(98, 27, -11 * F), EndB = new(125, 22, -6 * F), EndC = new(147, 22, -6 * F), Slam = new(169, 45, -17 * F),
        Nail = new(214, 45, -22 * F), Flail = new(259, 43, -16 * F), Call = new(302, 32, -19 * F), Reap = new(334, 13, 0f), YankR = new(347, 9, -F), YankL = new(356, 9, -F), Answer = new(365, 29, 0f);
    /// <summary>깃대를 뽑은 뒤.</summary>
    public static readonly MordenBody.Clip Idle2 = new(394, 40, 0f), Walk2 = new(434, 14, 0f), Drag = new(448, 34, -12 * F), Rush = new(482, 9, -8 * F), Gallop = new(491, 8, 0f), Trip = new(499, 20, 0f),
        Crash = new(519, 28, 0f), Vault = new(547, 39, -17 * F), SlipR = new(586, 9, -F), SlipL = new(595, 9, -F), Die2 = new(604, 29, 0f), Die = new(633, 25, 0f),
        /// <summary>무릎 꿇고 벌어진 채 죽을 때. 일어서지 않고 그 자리에서 엎어진다. 벽 밑에 주저앉은 채 죽으면 그대로 뒤로 넘어간다.</summary>
        Die3 = new(658, 29, 0f), Die4 = new(687, 29, 0f);
    /// <summary>비키려고 왼손으로 사슬을 채어 쥔 서기와 걷기(<see cref="Idle"/>, <see cref="Walk"/> 와 박자가 같다), 당기던 사슬이 갑자기 풀려 헛도는 몸.</summary>
    public static readonly MordenBody.Clip Tug = new(716, 40, 0f), Haul = new(756, 16, 0f), Snap = new(772, 5, 0f);
    public const int Frames = 777;
    /// <summary>쓰러져 바닥에 눕기까지(초).</summary>
    public const float FallTime = 25 * F;

    /// <summary>따로 부르는 뼈. 입의 못 셋, 갈비뼈에 건 턱 셋, 무방비일 때 벌어지는 갈비 둘은 때에 따라 숨기거나 움직인다.</summary>
    public const int Hip = 0, Chest = 2, Head = 4, Jaw = 5, HandR = 8, HandL = 15, Pole = 28, Halberd = 29, Bell = 30, Nail0 = 31, Hung0 = 34, RibR = 37, RibL = 38, Gong = 39, Beam = 40, FootR = 22, FootL = 25, Bones = 41;
    /// <summary>미늘창의 틀에서 잰 창끝, 도끼날의 가운데, 자루 쪽 끝. 깃대의 틀에서 잰 가로대 가운데.</summary>
    public static readonly Vector3 Tip = new(0f, 0f, 111.5f), Edge = new(0f, 11f, 92f), Heel = new(0f, 0f, 80f), Bar = new(0f, 0f, 73.6f), Striker = new(-15f, 0f, 77f);
    /// <summary>깃대의 틀에서 잰 종의 입술 여덟 자리와 꼭대기의 고리. 이 가운데 가장 낮은 곳이 바닥에 닿는다.</summary>
    public static readonly Vector3[] Rim = [new(-13.4f, 0f, 87.9f), new(-13.4f, 7.7f, 84.7f), new(-13.4f, 10.9f, 77f), new(-13.4f, 7.7f, 69.3f), new(-13.4f, 0f, 66.1f), new(-13.4f, -7.7f, 69.3f), new(-13.4f, -10.9f, 77f),
        new(-13.4f, -7.7f, 84.7f), new(12.7f, 0f, 77f)];
    /// <summary>머리의 틀에서 잰 입 안, 가슴의 틀에서 잰 사슬 셋의 고리(갈비뼈). 걸어 둔 턱보다 위쪽 갈비에서 나간다.</summary>
    public static readonly Vector3 Mouth = new(0f, 2.4f, -2.6f);
    public static readonly Vector3[] Rings = [new(5f, 5.6f, 1.6f), new(-5f, 5.6f, 1.6f), new(0f, 7.2f, -2.6f)];

    /// <summary>명부 가죽에서 흉터 줄 다섯의 첫 자리와 사이(가죽 길이의 몫). <c>captain-3d-0101/model/rough.py</c> 의 LINES 와 같다.</summary>
    public const float LineFirst = 3f / 18.5f, LineStep = 2.7f / 18.5f;

    /// <summary>판의 크기와 발 자리(월드 px).</summary>
    public const int Width = 296, Height = 228, RootX = 148, RootY = 154;

    /// <summary>첫 타를 늦추는 동안 미늘창을 감은 채 버티는 때(치기 전), 연타에서 앞 타의 끝 자세가 남는 시간, 비킨 뒤 바로 서기까지.</summary>
    private const float Wound = -4 * F, Carry = 3 * F, Righted = 7 * F;
    /// <summary>사슬이 풀려 헛돈 몸을 거두기에서도 이만큼은 보인다.</summary>
    private const float Reeling = 3 * F;

    /// <summary>이 틱에 보일 장.</summary>
    public static int Frame(Enemy e, int tick)
    {
        var s = Captain.Slot(e);
        if (!Captain.Acting(e, out var stage))
        {
            // 낚아채인 몸은 비키기가 끝난 뒤에도 잠깐 비틀거리며 바로 선다.
            float since = (tick - s.HopTick) * World.Dt;
            if (since >= 0f && since < Righted) return Yanked(s).At(since);
            float loose = (tick - s.SnapTick) * World.Dt;
            if (loose >= 0f && loose < Snap.Count * F) return Snap.At(loose);
            var set = e.CurrentSprites;
            bool walking = e.Anim.Clip == ClipKind.Walk;
            bool tugs = s.Taut && !s.Late;
            var loop = walking ? s.Late ? Walk2 : tugs ? Haul : Walk : s.Late ? Idle2 : tugs ? Tug : Idle;
            if ((walking ? set.Clips.Walk : set.Clips.Idle) is not { } clip) return loop.Start;
            return loop.Loop(e.Anim.Time / MathF.Max(.01f, clip.Sprite.Def.Frames * (clip.FrameTime ?? set.FrameTime)));
        }
        ref readonly var a = ref e.Action;
        float t = a.T, to = t - Captain.Windup(a);
        bool landed = a.Hit && !s.Open;          // 맞혔으면 몸이 벌어지지 않고 빈틈이 짧다
        return stage switch
        {
            Captain.Cut => Cut(a, to, landed),
            Captain.Slam => Slam.At(Slammed(a, to, t - Captain.Ends(a), Captain.Length(e) - Captain.Ends(a), landed)),
            Captain.Lunge => to < 0f ? Rush.At(to) : Gallop.Loop(to / (Gallop.Count * F)),
            Captain.Halt => Trip.At(landed ? Short(t, 0f, 3f, 15.9f, 19.5f) : t),          // 종이 박힌 자리가 같은 두 장을 잇는다
            Captain.Wall => Crash.At(t),
            Captain.Nail => Nail.At(landed ? Short(to, 0f, 4f, 18.3f, 22.5f) : to),
            Captain.Flail => Flail.At(landed ? Short(to, 8.25f, 9.6f, 23.5f, 26.2f) : to),
            Captain.Bell => Call.At(landed ? Short(to, 0f, 2f, 10.2f, 12f) : to),
            Captain.Reap => Reaped(t, (tick - s.SnapTick) * World.Dt),
            Captain.Answer => Answer.At(t),
            Captain.Sweep => Drag.At(landed ? Short(to, 6f, 6f, 15.4f, 21f) : to),          // 종을 들어 옆으로 돌려놓는 장은 줄이지 않는다
            Captain.Spring => Vault.At(landed ? Short(to, 0f, 3f, 17.7f, 21f) : to),
            _ => Yanked(s).At(t),
        };
    }

    // 턱이 걸리는 때는 그대로 두고, 헛돈 몸이 선 만큼만 손을 빨리 뻗는다.
    private static int Reaped(float t, float loose)
    {
        float hooks = Captain.Windup(Captain.Reap);
        if (loose - t > 2f * F || t >= hooks) return Reap.At(t);
        return t < Reeling ? Snap.At(t) : Reap.At((t - Reeling) * hooks / (hooks - Reeling));
    }

    // 첫 타는 턱의 수만큼 감은 채 버티고, 이어지는 타는 앞 타의 끝 자세에서 시작한다. 마지막 타만 몸이 끌려간다.
    private static int Cut(in ActionState a, float to, bool landed)
    {
        int blow = a.Count, blows = Math.Max(1, (int)a.Sub);
        var clip = Swing(blow, blows);
        if (blow > 0) return a.T < Carry ? Swing(blow - 1, blows).At(a.T) : clip.At(landed ? Short(to, 0f, 4f, 12.8f, 15f) : to);
        float late = Captain.Windup(a) - Captain.CutFirst, start = a.T - Captain.CutFirst;
        if (late > 0f && start >= Wound) return start < Wound + late ? Held.At(start - Wound) : clip.At(to);
        return clip.At(late > 0f ? start : landed ? Short(to, 0f, 4f, 12.8f, 15f) : to);
    }

    /// <summary>셈 베기의 몇 번째 타가 쓰는 장. 홀수 번째는 왼쪽에서, 짝수 번째는 오른쪽에서 벤다.</summary>
    public static MordenBody.Clip Swing(int blow, int blows) =>
        blow == blows - 1 ? blow == 0 ? EndA : blow % 2 == 1 ? EndB : EndC : blow == 0 ? CutA : blow % 2 == 1 ? CutB : CutC;

    // 메치기의 빈틈은 던진 부하가 적거나 맞혔을 때 짧다. 어느 쪽이든 마지막 부하가 떨어진 장부터 세고, 모자란 만큼은 버티는 장에서 줄인다.
    private static float Slammed(in ActionState a, float to, float over, float open, bool landed)
    {
        if (over < 0f) return to;
        const float full = 21f, hooked = 13f;                       // 빈틈의 장 수와 사슬을 다시 움켜쥐기 시작하는 장
        float at = over / F, hold = landed ? 1.6f : 8f, up = open / F - (full - hooked);
        return 2f * Captain.SlamBeat + (at <= hold ? at : at < up ? hold : MathF.Max(hold, hooked + at - up)) * F;
    }

    /// <summary>메친 뒤 왼손이 사슬을 놓고 있는 장. 그동안 사슬은 갈비의 고리에서 바로 늘어진다.</summary>
    public static bool LetsGo(int frame) => frame >= Slam.Start + 24 && frame <= Slam.Start + 36;

    /// <summary>왼주먹이 사슬 셋을 모아 쥔 장. 서고 걷는 동안과 비킬 때, 점호하는 동안이다.</summary>
    public static bool Gathers(int frame) =>
        frame < CutA.Start || Tug.Holds(frame) || Haul.Holds(frame) || YankR.Holds(frame) || YankL.Holds(frame) || Call.Holds(frame);

    /// <summary>맞힌 뒤의 짧은 빈틈. 팔이 늘어지고 몸이 벌어지는 장을 건너뛰어, 친 자세로 버티다가 일어선다. 수는 모두 장이다.</summary>
    /// <param name="done">마지막 판정이 끝나는 때.</param>
    /// <param name="hold">버티는 자세.</param>
    /// <param name="rise">일어서기 시작하는 장.</param>
    /// <param name="end">빗나갔을 때의 끝.</param>
    private static float Short(float t, float done, float hold, float rise, float end)
    {
        float at = t / F, last = done + (end - done) * Captain.LandedRest, up = last - (end - rise);
        return (at <= hold ? at : at < up ? hold : rise + at - up) * F;
    }

    // ── 종 망치 ───────────────────────────────────────────────

    // 가로대의 쇠가 종으로 엉겨 붙는 크기(대답이 시작된 뒤의 장). 다 뽑힌 뒤에 자라기 시작해 한 번 부풀었다가 굳는다.
    private static readonly (float At, float Size)[] Growing = [(21.9f, 0f), (22f, .30f), (23f, .74f), (24f, 1.10f), (25f, 1f)];

    /// <summary>이 장에서 깃대에 달린 종의 크기(0~1). 등에 박혀 있는 동안에는 가로대뿐이고, 뽑을 때 쇠가 엉겨 붙어 종이 된다.</summary>
    public static float Belled(int frame)
    {
        if (frame < Answer.Start || Die.Holds(frame) || frame >= Tug.Start) return 0f;
        if (!Answer.Holds(frame)) return 1f;
        float at = frame - Answer.Start;
        int k = 0;
        while (k < Growing.Length - 2 && at > Growing[k + 1].At) k++;
        return float.Lerp(Growing[k].Size, Growing[k + 1].Size, Math.Clamp((at - Growing[k].At) / (Growing[k + 1].At - Growing[k].At), 0f, 1f));
    }

    /// <summary>몸보다 무거운 종과 그것을 끄는 발이 바닥에 하는 일. 먼지와 소리가 이것을 따라 나고 판정은 없다.</summary>
    public enum Toil : byte
    {
        None,
        /// <summary>종이 바닥을 긁으며 끌린다.</summary>
        Rake,
        /// <summary>들었던 발을 구른다.</summary>
        Stomp,
        /// <summary>몸이 무너져 무릎이나 엉덩이가 바닥에 닿는다.</summary>
        Slump,
        /// <summary>박힌 종을 당기지만 꿈쩍하지 않는다.</summary>
        Tug,
        /// <summary>종이 돌바닥에서 빠진다.</summary>
        Free,
        /// <summary>들렸던 종이 발 옆에 떨어진다.</summary>
        Set,
        /// <summary>종이 몸을 앞질러 바닥에 처박힌다.</summary>
        Pound,
        /// <summary>종이 벽을 친다.</summary>
        Ram,
        /// <summary>가로대에 쇠가 엉겨 붙는다.</summary>
        Grow,
    }

    private static readonly Toil[] Toils = Fill();

    private static Toil[] Fill()
    {
        var all = new Toil[Frames];
        On(Walk2, Toil.Rake, 9, 10, 11);
        On(Drag, Toil.Rake, -9, -8, -7, -6, 4, 5, 6);
        On(Drag, Toil.Stomp, -2);
        On(Drag, Toil.Tug, 15);
        On(Drag, Toil.Free, 17);
        On(Rush, Toil.Stomp, -2);
        On(Gallop, Toil.Stomp, 0, 4);
        On(Gallop, Toil.Rake, 1, 2, 3, 5, 6, 7);
        On(Trip, Toil.Pound, 3);
        On(Trip, Toil.Tug, 16);
        On(Trip, Toil.Free, 18);
        On(Crash, Toil.Ram, 2);
        On(Crash, Toil.Pound, 4);
        On(Crash, Toil.Slump, 7);
        On(Crash, Toil.Tug, 23);
        On(Crash, Toil.Free, 25);
        On(Crash, Toil.Rake, 26);
        On(Vault, Toil.Rake, -16, -15, -14, -13);
        On(Vault, Toil.Stomp, -12);
        On(Vault, Toil.Slump, 2);
        On(Vault, Toil.Tug, 4, 17);
        On(Vault, Toil.Free, 19);
        On(SlipR, Toil.Rake, 0, 1);
        On(SlipL, Toil.Set, 3);
        On(Answer, Toil.Tug, 18);
        On(Answer, Toil.Free, 21);
        On(Answer, Toil.Grow, 22);
        On(Answer, Toil.Pound, 26);
        return all;

        void On(MordenBody.Clip clip, Toil what, params ReadOnlySpan<int> beats)
        {
            foreach (int beat in beats) all[clip.At(beat * F)] = what;
        }
    }

    /// <summary>보이는 장이 바뀔 때 종과 발이 하는 일.</summary>
    /// <param name="was">앞서 보이던 장.</param>
    /// <param name="now">지금 보이는 장.</param>
    public static Toil Work(int was, int now)
    {
        if (was == now) return Toil.None;
        // 빼낸 종을 옆으로 돌려 내려놓는 동작은 공격이 끝나는 틱에 닿는다. 그다음 자세의 첫 장에서 떨어진 것으로 친다.
        bool swinging = Last(Drag) || Last(Vault) || Last(Trip);
        return swinging && (now < Drag.Start || now >= SlipR.Start) && now >= Idle2.Start ? Toil.Set : Toils[now];

        bool Last(MordenBody.Clip clip) => clip.Holds(was) && was >= clip.Start + clip.Count - 2;
    }

    /// <summary>종이 온 무게로 내려앉는 장에서 둘레의 천과 머리칼을 밀어 올리는 바람의 세기(0~1).</summary>
    public static float Blast(int frame) =>
        frame == Vault.At(0f) ? 1f : frame == Drag.At(3 * F) ? .7f : frame == Trip.At(3 * F) || frame == Answer.At(26 * F) ? .6f : frame == Crash.At(2 * F) ? .5f : 0f;

    /// <summary>튀어 찍기의 꼭대기에서 명부 가죽이 좌우로 펼쳐지는 장.</summary>
    public static bool Spreads(int frame) => frame >= Vault.At(-5 * F) && frame <= Vault.At(-2 * F);

    private static MordenBody.Clip Yanked(CaptainState s) => s.Late ? s.HopSide < 0 ? SlipL : SlipR : s.HopSide < 0 ? YankL : YankR;

    /// <summary>바닥에서 뜬 높이(px). 못박기는 곧게 솟아 꼭대기에 머물렀다가 곧게 떨어지고, 튀어 찍기는 둥글게 넘어간다.</summary>
    public static float Aloft(in ActionState a, float t)
    {
        switch (a.Stage)
        {
            case Captain.Nail:
                if (t <= Captain.NailLock || t >= Captain.Windup(Captain.Nail)) return 0f;
                float up = Math.Clamp((t - Captain.NailLock) / (Captain.NailRise + .08f - Captain.NailLock), 0f, 1f), down = Math.Clamp((t - Captain.NailFall) / (Captain.Windup(Captain.Nail) - Captain.NailFall), 0f, 1f);
                return NailHigh * (1f - (1f - up) * (1f - up)) * (1f - down * down);
            case Captain.Spring:
                float u = Math.Clamp((t - Captain.SpringLock) / (Captain.Windup(Captain.Spring) - Captain.SpringLock), 0f, 1f);
                return SpringHigh * 4f * u * (1f - u);
            default:
                return 0f;
        }
    }
    /// <summary>뛰어오르는 높이와, 사슬에 들린 부하가 뜨는 높이(px).</summary>
    public const float NailHigh = 92f, SpringHigh = 62f, Carried = Captain.LiftHigh;

    // ── 늦게 따라오는 가죽 ──────────────────────────────────

    // 깃대가 앞을 지나 바닥에 걸린 뒤, 말려 있던 명부 가죽이 풀리며 머리 위로 넘어와 여섯 장째에 앞 바닥을 내려치고 오른쪽으로 쓸려 나간다.
    // 장(깃대가 지나간 때가 0), 방위각(도, 0 이 앞이고 + 가 자기 오른쪽), 발에서 잰 거리, 높이
    private static readonly (float At, float Angle, float Reach, float High)[] Lashing =
        [(0f, -44f, 92f, 5f), (1.5f, -30f, 112f, 18f), (3f, -22f, 104f, 60f), (4.3f, -26f, 92f, 88f), (5.2f, -14f, 116f, 62f), (6f, 2f, 143f, 3f), (7f, 46f, 140f, 2f), (8.4f, 92f, 120f, 2f), (10.5f, 116f, 98f, 3f), (13f, 120f, 92f, 3f)];
    /// <summary>가죽이 풀리기 시작해 도로 감기기까지(장).</summary>
    public const float LashFrom = .2f, LashTo = 11.5f;

    /// <summary>늦은 가죽의 끝이 있는 자리(몸 좌표의 px).</summary>
    /// <param name="at">깃대가 지나간 뒤의 장. 사이의 값도 잇는다.</param>
    public static Vector3 Lash(float at)
    {
        int k = 0;
        while (k < Lashing.Length - 2 && at > Lashing[k + 1].At) k++;
        float u = Math.Clamp((at - Lashing[k].At) / (Lashing[k + 1].At - Lashing[k].At), 0f, 1f);
        var (a, b, c, d) = (Lashing[Math.Max(0, k - 1)], Lashing[k], Lashing[k + 1], Lashing[Math.Min(Lashing.Length - 1, k + 2)]);
        // 마디마다 시간이 달라 기울기를 시간으로 나눠 맞춘다.
        float Smooth(Func<(float At, float Angle, float Reach, float High), float> pick)
        {
            float span = c.At - b.At, from = b.At > a.At ? (pick(c) - pick(a)) / (c.At - a.At) * span : pick(c) - pick(b), to = d.At > c.At ? (pick(d) - pick(b)) / (d.At - b.At) * span : 0f;
            return pick(b) + u * (from + u * (3f * (pick(c) - pick(b)) - 2f * from - to + u * (2f * (pick(b) - pick(c)) + from + to)));
        }
        var (sin, cos) = MathF.SinCos(Smooth(p => p.Angle) * MathF.PI / 180f);
        float reach = Smooth(p => p.Reach);
        return new(sin * reach, cos * reach, MathF.Max(2f, Smooth(p => p.High)));
    }

    // ── 신호 ─────────────────────────────────────────────────

    /// <summary>다음 타격을 알리는 빛. 평소에는 모두 꺼져 입 안과 명부가 어두운 갈색이다.</summary>
    /// <param name="Mouth">이 사이의 빛(0~1).</param>
    /// <param name="Lines">켜진 명부의 줄 수. 벨 횟수만큼 켜지고 벨 때마다 하나씩 꺼진다.</param>
    /// <param name="Line">켜진 줄의 세기(0~1).</param>
    /// <param name="From">켜지는 첫 줄. 늦은 가죽은 바닥을 칠 아랫단만 켜진다.</param>
    public readonly record struct Signs(float Mouth, int Lines, float Line, int From = 0);

    private const float Waiting = .42f, Fade = .14f, Ember = .50f;
    private const int Roster = 5, Tail = 3;

    /// <param name="t">그 동작의 시각. 틱 사이까지 이어서 넣는다.</param>
    public static Signs Signal(in ActionState a, float t)
    {
        if (a.Stage > Captain.Spring || a.Stage is Captain.Reap or Captain.Answer) return default;
        if (a.Stage == Captain.Slam)
        {
            // 던질 부하 수만큼 켜지고 하나가 떨어질 때마다 한 줄씩 꺼진다. 이는 마지막이 떨어질 때까지 물고 있다.
            float first = Captain.Ends(a) - Captain.SlamBeat * Math.Max(0, a.Sub - 1), lights = Captain.Windup(a) - Captain.WarnFirst, done = t - Captain.Ends(a);
            if (t < lights || done >= Fade) return default;
            float glow = done > 0f ? .75f * (1f - done / Fade) : 1f - .25f * Math.Clamp((t - lights) / .12f, 0f, 1f);
            int rows = Math.Clamp(a.Sub - (t < first ? 0 : 1 + (int)((t - first) / Captain.SlamBeat + 1e-3f)), 0, Captain.Chains);
            return new(glow, done > 0f ? 1 : rows, glow);
        }
        float blow = Captain.Windup(a), left = blow - t;
        if (a.Stage == Captain.Sweep && left <= 0f) left = blow + Captain.LashAfter - t;          // 깃대가 지나가면 늦게 따라오는 가죽을 다시 알린다
        bool again = a.Stage == Captain.Cut && a.Count > 0 || a.Stage == Captain.Sweep && t >= blow;
        // 종 망치의 공격은 "딱" 하고 켜진 빛이 잠깐 가라앉았다가 치는 순간까지 다시 달아오른다. 감은 힘이 어디까지 찼는지 보인다.
        float flash = a.Stage >= Captain.Sweep && !again ? Swell(left) : Flash(left, again ? Captain.WarnNext : Captain.WarnFirst);
        // 종이 지나간 순간에는 달아오른 빛이 한 번 남았다가 꺼진다.
        if (again && a.Stage == Captain.Sweep && flash <= 0f && t < blow + Fade) return new(1f - (t - blow) / Fade, 1, 1f - (t - blow) / Fade);
        // 늦은 가죽이 칠 차례에는 그 아랫단의 줄이 켜진다. 통째로 켜지면 붉게 휜 날붙이로 보인다.
        if (a.Stage != Captain.Cut) return new(flash, flash <= 0f ? 0 : again ? Roster : 1, flash, again ? Tail : 0);
        // 이어 베는 동안에는 남은 줄이 낮게 타고 있다가 다음 타 직전에 확 켜진다.
        int rest = Math.Max(0, a.Sub - a.Count - (left <= 0f ? 1 : 0));
        bool lit = again || left <= Captain.WarnFirst;
        return new(flash, lit ? rest : 0, lit ? MathF.Max(flash, rest > 0 ? Waiting : 0f) : 0f);

        // 확 켜져 조금 가라앉은 채 버티다가, 치고 나면 곧 꺼진다.
        static float Swell(float left) => left > Captain.WarnFirst ? 0f : left <= 0f ? MathF.Max(0f, 1f + left / Fade)
            : MathF.Max(1f - (1f - Ember) * Math.Clamp((Captain.WarnFirst - left) / .12f, 0f, 1f), 1f - (1f - Ember) * Math.Clamp(left / (Captain.WarnFirst - .12f), 0f, 1f));
        static float Flash(float left, float warn) => left > warn ? 0f : left > 0f ? 1f - .25f * Math.Clamp((warn - left) / .12f, 0f, 1f) : MathF.Max(0f, .75f * (1f + left / Fade));
    }

    /// <summary>입에서 빠진 못의 수.</summary>
    public static int Pulled(Enemy e) =>
        Captain.Slot(e).Late ? 3 : Captain.Acting(e, out var stage) && stage == Captain.Answer ? Math.Clamp((int)(e.Action.T / Captain.NailEvery + 1e-3f), 0, 3) : 0;

    /// <summary>갈비가 벌어져 보이는 때. 무방비와 대답, 죽음뿐이다.</summary>
    public static bool Gapes(Enemy e) => Captain.Exposed(e) || Captain.Acting(e, out var stage) && stage == Captain.Answer;
}
