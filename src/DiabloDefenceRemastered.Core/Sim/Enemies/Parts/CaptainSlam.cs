using DiabloDefenceRemastered.Core.Nav;
using DiabloDefenceRemastered.Core.Sim.Combat;

namespace DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

/// <summary>사슬 메치기로 던진 부하 하나. 자리와 방향은 맵 좌표이고 시각은 그 공격을 시작한 때부터 센 초다. 몸을 그리는 쪽은 읽기만 한다.</summary>
public struct CaptainThrow
{
    /// <summary>이번 공격에 묶여 있는지, 바닥에 떨어졌는지, 일어나 도끼로 벨 수 있는지.</summary>
    public bool Held, Down, Armed;
    /// <summary>떨어지는 때.</summary>
    public float Fall;
    /// <summary>떨어지는 자리와 보는 쪽. 떨어지기 <see cref="Captain.SlamAimed"/>초 전까지는 상대를 따라다닌다.</summary>
    public Vector2 Land, Face;
    internal Vector2 From, Back, Slide;
    internal float High;
}

// 사슬 메치기(2027-01-02): 미늘창을 옆에 꽂고, 부하가 묶인 사슬을 어깨에 메어 머리 위로 넘겨 상대에게 차례로 내리꽂는다.
// 한 구씩 던질 때마다 그때의 상대를 다시 겨눈다. 부하는 도끼로 내려찍으며 떨어지고, 빗나갔으면 일어나 한 번 더 벤다. 대장은 그동안 무방비다.
public sealed partial class Captain
{
    /// <summary>이 거리에서 쓴다. 멀리 던질 수 있는 끝이기도 하다.</summary>
    public const float SlamNear = 150f, SlamFar = 420f;
    /// <summary>떨어지는 몸의 반지름과 그 판정이 남는 시간, 떨어지는 사이, 던져져 나는 시간.</summary>
    public const float SlamRadius = 46f, SlamLive = .07f, SlamBeat = .20f, SlamToss = .42f;
    /// <summary>떨어지기 이만큼 앞서 자리가 굳는다. 옆으로 계속 달리는 주인공(초당 148px)이 벗어날 만큼이다.</summary>
    public const float SlamAimed = .50f;
    /// <summary>떨어진 뒤 도끼날이 붉어지는 때와 베는 때, 닿는 거리. 이보다 가까이 겹친 상대는 방향을 보지 않는다.</summary>
    public const float AxeWarn = .30f, AxeCut = .60f, AxeReach = 40f, AxeHug = 24f;
    /// <summary>무방비가 끝나기 이만큼 앞서 부하를 끌어온다.</summary>
    public const float SlamHome = .40f;
    /// <summary><see cref="Enemy.Aloft"/> 1 이 뜬 높이(px).</summary>
    public const float LiftHigh = 46f;
    private const float SlamFirst = 2f, SlamEvery = 6f, SlamLane = 20f;
    // 상대보다 조금 앞에, 서로 겹치지 않게 좌우로 조금씩 비껴 떨어진다. 대장에게서 적어도 SlamLeast 는 떨어진다.
    private const float SlamOn = 20f, SlamAside = 10f, SlamLeast = 60f, SlamSlide = 26f;
    private const float Shoulder = 58f, ShoulderFan = 26f * MathX.DegToRad, TossHigh = 104f, Hauled = .38f, Dropped = .16f;
    private const float ShovePush = 30f, ShoveStun = .5f;
    private static readonly float AxeHalf = 60f * MathX.DegToRad;

    /// <summary>던질 길의 폭 안에 벽이나 기둥이 없는가.</summary>
    private static bool Alley(in EnemyCtx ctx)
    {
        var (nav, from, to) = (ctx.World.Nav, ctx.Self.Pos, ctx.HeroPos);
        var ahead = MathX.NormalizeOr(Gravedigger.Ground(to - from), Vector2.UnitX);
        var side = Flat(new Vector2(-ahead.Y, ahead.X) * SlamLane);
        return nav.ProjectileLineClear(from, to) && nav.ProjectileLineClear(from + side, to + side) && nav.ProjectileLineClear(from - side, to - side);
    }

    /// <summary>첫 부하가 대장의 등 뒤에서 떠나는 때.</summary>
    private static float Leaves(int men) => Windup(Slam) + SlamBeat * (men > 2 ? 0 : 1) - SlamToss;

    /// <summary>던질 수 있는 부하 수.</summary>
    private static int Fit(World w, CaptainState s)
    {
        int n = 0;
        foreach (var id in s.Men)
            if (w.Enemies.TryGet(id, out var m) && m.IsAlive && m.Life == LifeState.Active) n++;
        return n;
    }

    /// <summary>메친 뒤 바닥에 있는 부하인가. 대장을 겨눈 탄이 지나가고, 겨눌 대상으로 새로 잡히지 않는다.</summary>
    internal static bool PassedOver(World w, Enemy e) =>
        e.Aloft > 0f && IsThrall(e) && Master(w, e) is { } captain && Acting(captain, out var stage) && stage == Slam &&
        Chain(Slot(captain), e.Id) is >= 0 and var i && Slot(captain).Throws[i].Down;

    /// <summary>남은 부하를 세어 떨어지는 때를 나눈다. 셋이면 세 번, 둘이면 뒤의 두 번, 하나면 가운데 한 번이다.</summary>
    private static int Deal(World w, CaptainState s)
    {
        int n = 0, k = 0;
        for (int i = 0; i < Chains; i++)
        {
            ref var g = ref s.Throws[i];
            g.Held &= w.Enemies.TryGet(s.Men[i], out var m) && m.IsAlive;
            if (g.Held) n++;
        }
        for (int i = 0; i < Chains; i++)
            if (s.Throws[i].Held) s.Throws[i].Fall = Windup(Slam) + SlamBeat * (n == 1 ? 1 : Chains - n + k++);
        return n;
    }

    /// <summary>부하들을 모아 던지고, 떨어진 부하를 일으켜 베게 하고, 끌어온다. 아직 떨어지지 않은 부하가 부서졌으면 거짓.</summary>
    private bool Heave(in EnemyCtx ctx, CaptainState s, ref ActionState a, float was, float now)
    {
        var (w, self) = (ctx.World, ctx.Self);
        if (was <= 0f)
        {
            (s.Struck, s.Wrecked, s.Bitten, s.Home) = (-1f, false, false, float.PositiveInfinity);
            for (int i = 0; i < Chains; i++)
                s.Throws[i] = w.Enemies.TryGet(s.Men[i], out var m) && m.Life == LifeState.Active
                    ? new() { Held = true, Armed = true, From = m.Pos, Face = a.Dir } : default;
            a.Sub = (byte)Deal(w, s);
            Cue(ctx, "gather");
        }
        for (int i = 0; i < Chains; i++)
        {
            ref var g = ref s.Throws[i];
            if (!g.Held || s.Men[i] != EntityId.None && w.Enemies.TryGet(s.Men[i], out var m) && m.IsAlive) continue;
            g.Held = false;
            if (g.Down)
            {
                // 일어나던 부하가 부서지면 나머지는 대장의 등 뒤로 끌려간다.
                Disarm(s);
                s.Home = MathF.Min(s.Home, now);
            }
            else if (now >= Leaves(a.Sub)) return false;
            else a.Sub = (byte)Deal(w, s);
        }
        if (a.Sub == 0) return false;

        // 마지막 부하의 자리가 굳을 때까지 겨눈다. 놓쳤으면 마지막으로 본 자리에 메친다.
        if (now < Lock(a))
        {
            if (Sees(ctx)) s.Seen = ctx.HeroPos;
            a.Point = s.Seen ?? ctx.HeroPos;
            a.Dir = RoyalCombo.Turn(a.Dir, a.Point - self.Pos, AimSpeed * ctx.Dt);
        }
        var ahead = MathX.NormalizeOr(Gravedigger.Ground(a.Dir), Vector2.UnitX);

        for (int i = 0; i < Chains; i++)
        {
            ref var g = ref s.Throws[i];
            if (!g.Held) continue;
            var m = w.Enemies.Get(s.Men[i])!;
            float high, up = (now - g.Fall) / SlamToss + 1f;
            Vector2 at;
            if (!g.Down)
            {
                if (now < g.Fall - SlamAimed)
                {
                    var way = Gravedigger.Ground(a.Point - self.Pos);
                    float reach = Math.Clamp(way.Length() - SlamOn, SlamLeast, SlamFar), aside = ((g.Fall - Windup(Slam)) / SlamBeat - 1f) * SlamAside;
                    way = MathX.NormalizeOr(way, ahead);
                    g.Land = self.Pos + Flat(way * reach + new Vector2(-way.Y, way.X) * aside);
                    g.Face = MathX.NormalizeOr(Flat(way), a.Dir);
                }
                float off = g.Fall - SlamToss;
                if (was + 1e-5f < off && now + 1e-5f >= off) Cue(ctx, "hurl");      // 한 구가 떠날 때마다 사슬이 풀려 나간다
                if (up <= 0f) g.Back = Tuck(w, self, Flat(Rotate(-ahead, (i - 1) * ShoulderFan) * Shoulder), m.Radius);
                float u = MathF.Pow(Math.Clamp(up, 0f, 1f), 1.45f);
                at = up <= 0f ? Vector2.Lerp(g.From, g.Back, Smooth((now - .2f - .09f * i) / .24f)) : Vector2.Lerp(g.Back, g.Land, u);
                high = up <= 0f ? 5f * Smooth((now - .66f) / .2f) : 5f * (1f - u) + TossHigh * MathF.Sin(MathF.PI * u);
                if (up > 0f && Vector2.Dot(Gravedigger.Ground(at - self.Pos), Gravedigger.Ground(g.Land - self.Pos)) > 0f && !w.Nav.ProjectileLineClear(self.Pos, at))
                {
                    Wreck(ctx, s, ref a, i);
                    return true;
                }
                if (up + 1e-4f >= 1f)
                {
                    (g.Down, at, high) = (true, g.Land, 0f);
                    // 한자리에 포개지지 않게 먼저 온 부하와 나중 온 부하가 좌우로 미끄러져 벌어진다. 선 몸은 화면에서 위아래로 벌어지면 겹쳐 보이므로,
                    // 옆으로 던졌을 때는 화면의 가로가 반은 섞이게 비스듬히 벌어진다. 미끄러지는 거리는 같다.
                    var face = MathX.NormalizeOr(Gravedigger.Ground(g.Face), ahead);
                    var beside = new Vector2(-face.Y, face.X);
                    const float slant = .7071f;
                    if (MathF.Abs(beside.X) < slant) beside = new Vector2(MathF.CopySign(slant, MathF.Abs(beside.X) > .02f ? beside.X : face.X), MathF.CopySign(slant, beside.Y));
                    g.Slide = Flat(beside * (((g.Fall - Windup(Slam)) / SlamBeat - 1f) * SlamSlide));
                    if (!w.Nav.HasClearLine(g.Land, g.Land + g.Slide, m.Radius)) g.Slide = Vector2.Zero;
                    Cue(ctx, "slam");
                    w.Presentation.Shake(new ShakeEvent(ctx.Tick, 3f, .18f));
                    Shove(ctx, at);
                }
            }
            else
            {
                float after = now - g.Fall, from = Hauls(self, i), back = Smooth((now - from) / Hauled);
                high = g.High * MathF.Max(0f, 1f - after * after / (Dropped * Dropped));
                // 밀리거나 언 부하는 도끼를 놓친다. 풀린 뒤에 늦게 베지 않는다.
                if (after < AxeCut + SlamLive && (m.Stunned || m.KnockbackTime > 0f)) g.Armed = false;
                if (m.KnockbackTime > 0f && w.Nav.HasClearLine(g.Land, g.Land + m.KnockbackVel * ctx.Dt, m.Radius)) g.Land += m.KnockbackVel * ctx.Dt;
                at = Vector2.Lerp(g.Land + Step(s, g, after, self.Pos), Tuck(w, self, Flat(Stand(self, s, i, guarded: ctx.Tick < s.GuardUntil)), m.Radius), back);
                if (now >= from + Hauled)
                {
                    g.Held = false;
                    m.Aloft = 0f;
                    continue;
                }
            }
            m.Pos = at;
            m.Vel = Vector2.Zero;
            m.Facing = g.Face;
            m.Aloft = MathF.Max(.01f, high / LiftHigh);
            if (g.Down) Bite(ctx, s, ref a, ref g, m, was, now);
        }
        return true;
    }

    /// <summary>메친 부하를 사슬로 끌어오기 시작하는 때.</summary>
    public static float Hauls(Enemy captain, int chain)
    {
        var s = Slot(captain);
        return MathF.Max(MathF.Min(s.Home, Length(captain) - SlamHome), s.Throws[chain].Fall + Dropped);
    }

    // 베면서 반걸음 내딛고, 다 베면 사슬에 목이 채인다.
    private static Vector2 Step(CaptainState s, in CaptainThrow g, float after, Vector2 captain)
    {
        const float over = AxeCut + .2f;
        var step = s.Wrecked ? Vector2.Zero : MathX.NormalizeOr(captain - g.Land, Vector2.Zero) * (9f * Smooth((after - over) / .1f));
        step += g.Slide * Smooth((after - SlamLive) / .16f);
        return g.Armed ? step + g.Face * (5f * Smooth((after - AxeCut + .07f) / .09f) * (1f - Smooth((after - over) / .1f))) : step;
    }

    /// <summary>떨어진 부하의 판정: 떨어지는 몸, 그리고 일어나 휘두르는 도끼.</summary>
    private void Bite(in EnemyCtx ctx, CaptainState s, ref ActionState a, ref CaptainThrow g, Enemy m, float was, float now)
    {
        float after = now - g.Fall, before = was - g.Fall;
        bool Passed(float at) => after + 1e-5f >= at && before + 1e-5f < at;
        if (g.Armed && Passed(AxeWarn))
        {
            g.Face = MathX.NormalizeOr(ctx.HeroPos - m.Pos, a.Dir);
            Cue(ctx, "axe");
        }
        if (g.Armed && Passed(AxeCut - .10f)) Cue(ctx, "chop");      // 바람 소리가 먼저 나고 베는 순간에 날이 닿는다
        bool falls = !s.Wrecked && after <= SlamLive + 1e-5f, cuts = g.Armed && after + 1e-5f >= AxeCut && after <= AxeCut + SlamLive + 1e-5f;
        if (s.Landed || s.Bitten || !falls && !cuts || ctx.Decoy == null && !Lands(ctx.World.Hero)) return;
        var off = Gravedigger.Ground(ctx.HeroPos - m.Pos);
        float far = off.Length(), body = Gravedigger.Body(ctx);
        if (far > (falls ? SlamRadius : AxeReach) + body || cuts && far > AxeHug && MathF.Abs(Turn(Gravedigger.Ground(g.Face), off)) > AxeHalf ||
            !ctx.World.Nav.ProjectileLineClear(m.Pos, ctx.HeroPos)) return;
        if (cuts)
        {
            // 도끼에 맞아도 대장의 빈틈은 그대로다.
            s.Bitten = Strike(ctx, p.AxeDamage, g.Face, 0f);
            return;
        }
        if (!Strike(ctx, p.SlamDamage, a.Dir, 16f)) return;
        (s.Landed, s.Struck) = (true, now);
        if (a.Hit) s.Open = false;
        Disarm(s);
    }

    /// <summary>남은 도끼를 모두 없앤다.</summary>
    private static void Disarm(CaptainState s)
    {
        for (int i = 0; i < Chains; i++) s.Throws[i].Armed = false;
    }

    /// <summary>던진 부하가 벽이나 기둥에 부딪혔다. 그 부하는 부서지고 나머지는 그 자리에 떨어지며, 대장은 가장 오래 벌어져 있다.</summary>
    private static void Wreck(in EnemyCtx ctx, CaptainState s, ref ActionState a, int chain)
    {
        var w = ctx.World;
        Cue(ctx, "flail_wall");
        float now = MathF.Max(a.T, Ends(a)) + 1e-3f;
        for (int i = 0; i < Chains; i++)
        {
            ref var g = ref s.Throws[i];
            if (!g.Held) continue;
            var m = w.Enemies.Get(s.Men[i])!;
            g.Armed = false;
            g.Fall -= a.T - now;
            if (g.Down) continue;
            (g.Down, g.Land, g.Fall, g.High) = (true, m.Pos, now, m.Aloft * LiftHigh);
            if (i != chain || ctx.Tick < s.GuardUntil) continue;
            g.Held = false;
            Shatter(ctx, s, m);
        }
        s.Wrecked = true;
        a.T = now;
        Close(s, ref a);
    }

    /// <summary>사슬에 묶인 부하가 벽에 부딪혀 부서진다.</summary>
    private static void Shatter(in EnemyCtx ctx, CaptainState s, Enemy m)
    {
        m.Aloft = 0f;
        m.Hp = 0f;
        m.Dead = true;
        m.KillCause = KillCause.Damage;
        m.KilledBy = ctx.Self.Id;
        Broke(ctx.World, s, m.Id);
    }

    /// <summary>떨어진 자리의 일반 적은 다치지 않고 밀려나 잠깐 멈칫한다.</summary>
    private static void Shove(in EnemyCtx ctx, Vector2 at)
    {
        foreach (var e in ctx.World.Enemies.Items)
        {
            if (!e.IsTargetable || e.Def.Rank != DefRank.Normal || e.Def.Strong || IsThrall(e) || (e.Immunities & Immunity.Knockback) != 0) continue;
            var off = Gravedigger.Ground(e.Pos - at);
            if (off.Length() > SlamRadius + e.Radius) continue;
            var push = Flat(MathX.NormalizeOr(off, MathX.NormalizeOr(Gravedigger.Ground(ctx.Self.Action.Dir), Vector2.UnitX)) * ShovePush);
            e.KnockbackVel = push * (MathF.Max(0f, 1f - e.KnockbackResist) / DamageResolveSystem.KnockbackDuration);
            e.KnockbackTime = DamageResolveSystem.KnockbackDuration;
            e.StunTime = MathF.Max(e.StunTime, ShoveStun);
        }
    }

    /// <summary>얼었던 대장이 풀린 때. 남은 도끼는 없고, 아직 떨어지지 않은 부하가 있으면 <see cref="ThawWarning"/>만큼은 남도록 잠깐 그대로 멈춰 있다.</summary>
    private static void Resume(CaptainState s, in ActionState a)
    {
        float next = float.PositiveInfinity;
        for (int i = 0; i < Chains; i++)
        {
            ref var g = ref s.Throws[i];
            if (!g.Held) continue;
            if (g.Down) g.Armed = false;
            else next = MathF.Min(next, g.Fall - a.T);
        }
        if (next < ThawWarning) s.Hang = ThawWarning - next;
    }

    /// <summary>자동 조작이 읽는 메치기의 다음 타격. 이미 날아오는 부하와 일어난 부하 가운데 상대에게 가장 먼저 닿는 것이다.</summary>
    private static bool Falling(Enemy e, CaptainState s, Vector2 hero, float heroRadius, out Vector2 at, out float reach, out float time)
    {
        (at, reach, time) = (e.Pos, 0f, float.PositiveInfinity);
        float now = e.Action.T;
        if (s.Landed || s.Bitten) return false;
        foreach (ref readonly var g in s.Throws.AsSpan())
        {
            float left = g.Fall + (g.Down ? AxeCut : 0f) - now, radius = g.Down ? AxeReach : SlamRadius;
            if (!g.Held || g.Down && !g.Armed || left < 0f || left > (g.Down ? AxeCut : SlamAimed) || left >= time) continue;
            var off = hero - g.Land;
            float wide = radius / Gravedigger.Ground(MathX.NormalizeOr(off, e.Action.Dir)).Length() + heroRadius;
            if (off.Length() > wide + 20f) continue;
            (at, reach, time) = (g.Land, wide, left);
        }
        return reach > 0f;
    }
}
