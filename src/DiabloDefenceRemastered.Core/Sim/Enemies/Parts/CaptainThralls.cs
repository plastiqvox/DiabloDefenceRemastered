using DiabloDefenceRemastered.Core.Nav;
using DiabloDefenceRemastered.Core.Sim.Director;

namespace DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

// 해골 대장의 사슬에 걸린 부하 셋. 대장 쪽에서 데리고 나오고, 끌고, 들어 휘두르고, 거둔다. 메치기는 CaptainSlam.cs 에 있다.
public sealed partial class Captain
{
    /// <summary>부하가 따라다니는 사슬의 길이(바닥 px). 점호로 나갈 때만 <see cref="BellFar"/>까지 풀린다.</summary>
    public const float ChainLength = 110f;
    private const float SwingHeave = .58f, SwingSettle = .95f, SwingHeight = .35f, SwingTrail = .08f;

    public static bool IsThrall(Enemy e) => e.Def.Id == ThrallId;

    /// <summary>이 부하를 사슬로 쥔 대장. 죽었거나 없으면 null.</summary>
    public static Enemy? Master(World w, Enemy thrall) =>
        w.Enemies.Get(thrall.Summoner) is { IsAlive: true } e && Is(e) ? e : null;

    /// <summary>부하가 걸린 사슬의 차례. 걸려 있지 않으면 −1.</summary>
    public static int Chain(CaptainState s, EntityId thrall) => thrall == EntityId.None ? -1 : Array.IndexOf(s.Men, thrall);

    public void OnSpawn(in EnemyCtx ctx, in SpawnContext spawn) => Call(ctx.World, ctx.Self);

    /// <summary>부하 셋을 데리고 나온다. 문으로 들어오는 대장이면 같이 걸어 들어온다.</summary>
    internal static void Call(World w, Enemy e)
    {
        var s = Slot(e);
        if (s.Called || Own(e) is not { Params.Thrall: { IsBound: true } thrall }) return;
        s.Called = true;
        var def = thrall.Def;
        bool enters = e.Life == LifeState.Entering;
        float r = EnemyFactory.BodyRadius(w, def, EnemyRank.Normal);
        var reach = new PlaceReach(e.Pos, w.Defs.Rules.Spawn?.PathDetour ?? 1.5f);
        int n = SpawnGate.Reserve(w, SpawnSource.EscortMember, Chains);
        for (int i = 0; i < n; i++)
        {
            var side = new Vector2((i - 1) * 30f, 0f);
            var pos = e.Pos + side;
            if (!enters && !EnemyPlacement.TryPlace(w.Nav, e.Pos, e.Pos + Flat(Stand(e, s, i)), r, reach, out pos)) pos = e.Pos;
            var m = EnemyFactory.Create(w, def, EnemyRank.Normal, [], pos, new SpawnContext(SpawnSource.EscortMember, e.Id), enters ? LifeState.Entering : LifeState.Active);
            m.EntryTarget = e.EntryTarget + side;
            m.Summoner = e.Id;
            // 부하는 대장의 체력에 맞춰 단단해진다.
            m.Hp = m.MaxHp = MathF.Max(1f, MathF.Round(e.MaxHp * def.Hp / MathF.Max(1f, e.Def.Hp)));
            s.Men[i] = m.Id;
        }
    }

    private static Captain? Own(Enemy e)
    {
        for (var i = 0; i < e.Kit.Count; i++)
            if (e.Kit.Part(e.PhaseIdx, i) is Captain part) return part;
        return null;
    }

    /// <summary>
    /// 부하가 설 자리를 대장의 발에서 바닥으로 잰 차이. 사슬이 처지면 등 뒤에 모이고, 팽팽하면 양옆과 뒤로 벌어져 버틴다.
    /// 막 하나가 부서졌으면 모두 등 뒤로 끌려간다.
    /// </summary>
    internal static Vector2 Stand(Enemy captain, CaptainState s, int chain, bool guarded = false)
    {
        var (turn, far) = guarded ? (180f + (chain - 1) * 28f, 62f) : s.Taut ? (180f + (chain - 1) * 82f, 104f) : (180f + (chain - 1) * 54f, 74f);
        var back = MathX.NormalizeOr(Gravedigger.Ground(captain.Action.Active ? captain.Action.Dir : captain.Facing), Vector2.UnitY);
        return Rotate(back, turn * MathX.DegToRad) * far;
    }

    /// <summary>대장의 발에서 <paramref name="off"/>만큼 떨어진 자리. 벽에 걸리면 대장 쪽으로 당겨 선다.</summary>
    internal static Vector2 Tuck(World w, Enemy captain, Vector2 off, float radius)
    {
        for (int i = 0; i < 3 && (!w.Nav.IsInsideMap(captain.Pos + off) || w.Nav.Clearance(captain.Pos + off) < radius); i++) off *= .6f;
        return captain.Pos + off;
    }

    /// <summary>사라진 부하를 세고, 사슬보다 멀어진 부하를 끌어온다.</summary>
    private static void Muster(in EnemyCtx ctx, CaptainState s)
    {
        var (w, self) = (ctx.World, ctx.Self);
        float most = Acting(self, out var stage) && stage == Bell ? BellFar : ChainLength;
        for (int i = 0; i < Chains; i++)
        {
            var id = s.Men[i];
            if (id == EntityId.None) continue;
            if (!w.Enemies.TryGet(id, out var m) || !m.IsAlive)
            {
                Broke(w, s, id);
                continue;
            }
            if (m.Life != LifeState.Active || m.Aloft > 0f) continue;
            var off = Gravedigger.Ground(m.Pos - self.Pos);
            float len = off.Length();
            if (len <= most) continue;
            var at = self.Pos + Flat(off * (most / len));
            if (w.Nav.HasClearLine(m.Pos, at, m.Radius)) m.Pos = at;
            // 모퉁이에 걸려 사슬이 두 배로 늘어나면 대장의 등 뒤로 끌려 나온다.
            else if (len > most * 2f && EnemyPlacement.TryPlace(w.Nav, self.Pos, self.Pos + Flat(Stand(self, s, i, guarded: true)), m.Radius, null, out at)) m.Pos = m.PrevPos = at;
        }
    }

    /// <summary>부하 하나가 부서졌다. 턱은 나중에 거두고, 남은 부하는 잠시 부서지지 않는다.</summary>
    private static void Broke(World w, CaptainState s, EntityId id)
    {
        int i = Chain(s, id);
        if (i < 0) return;
        s.Men[i] = EntityId.None;
        s.Owed++;
        s.GuardUntil = w.Tick + Ticks(GuardTime);
    }

    /// <summary>남은 부하가 모두 그 자리에서 무너진다.</summary>
    private static void Dismiss(World w, Enemy captain, CaptainState s)
    {
        Release(w, s);
        Array.Clear(s.Men);
        w.CollapseEnemies(captain.Id);
    }

    /// <summary>들고 있던 부하를 내려놓는다.</summary>
    private static void Release(World w, CaptainState s)
    {
        foreach (var id in s.Men)
            if (w.Enemies.TryGet(id, out var m)) m.Aloft = 0f;
        s.Swing = CaptainSwing.None;
        Array.Clear(s.Throws);
    }

    // ── 병사 추 ─────────────────────────────────────────────

    /// <summary>휘두르기 시작할 쪽에 벽이 없고 그쪽에 가까운 부하를 고른다.</summary>
    private static bool PickSwing(in EnemyCtx ctx, CaptainState s, out CaptainSwing swing)
    {
        swing = CaptainSwing.None;
        var (w, self) = (ctx.World, ctx.Self);
        float reach = Math.Clamp(Floor(ctx), SwingNear, SwingFar);
        var ahead = MathX.NormalizeOr(Gravedigger.Ground(ctx.DirToHero), Vector2.UnitX);
        int first = ctx.Rng.NextFloat() < .5f ? 1 : -1;
        foreach (int side in (ReadOnlySpan<int>)[first, -first])
        {
            var start = Rotate(ahead, -SwingHalf * side);
            if (!w.Nav.ProjectileLineClear(self.Pos, self.Pos + Flat(start * reach))) continue;
            float best = float.MinValue;
            for (int i = 0; i < Chains; i++)
            {
                if (!w.Enemies.TryGet(s.Men[i], out var m) || !m.IsAlive || m.Life != LifeState.Active || m.Stunned) continue;
                var off = Gravedigger.Ground(m.Pos - self.Pos);
                float near = Vector2.Dot(MathX.NormalizeOr(off, -ahead), start);
                if (near <= best) continue;
                best = near;
                swing = new CaptainSwing { Man = (sbyte)i, Side = (sbyte)side, From = off, Reach = off.Length(), Angle = Turn(ahead, off) };
            }
            return swing.Active;
        }
        return false;
    }

    /// <summary>부하를 들어 올려 겨눈 쪽을 가로질러 휘두른다. 들린 부하가 부서졌으면 거짓.</summary>
    private bool Whirl(in EnemyCtx ctx, CaptainState s, ref ActionState a, float was, float now)
    {
        ref var g = ref s.Swing;
        if (g.Stopped) return true;
        var (w, self) = (ctx.World, ctx.Self);
        if (!g.Active || !w.Enemies.TryGet(s.Men[g.Man], out var m) || !m.IsAlive)
        {
            g = CaptainSwing.None;
            return false;
        }
        float strike = Windup(Flail), over = strike + SwingTime;
        var ahead = MathX.NormalizeOr(Gravedigger.Ground(a.Dir), Vector2.UnitX);
        if (now < Lock(a) || s.Run <= 0f) s.Run = Math.Clamp(Floor(ctx), SwingNear, SwingFar);
        bool swings = now >= strike;
        if (!swings)
        {
            float k = Smooth(now / (strike - .1f)), from = Turn(ahead, g.From), left = MathF.IEEERemainder(-SwingHalf * g.Side - from, MathF.Tau);
            g.Angle = MathF.IEEERemainder(from + left * k, MathF.Tau);
            g.Reach = float.Lerp(g.From.Length(), s.Run, k);
            // 무거운 몸이라 발을 끌며 나오다가, 휘두르기 직전에야 한 번에 들린다.
            g.Height = now < SwingHeave ? SwingTrail * Smooth(now / .2f) : now < SwingSettle ? float.Lerp(SwingTrail, 1f, Smooth((now - SwingHeave) / (SwingSettle - SwingHeave))) : float.Lerp(1f, SwingHeight, Smooth((now - SwingSettle) / (strike - SwingSettle)));
        }
        else
        {
            g.Angle = SwingHalf * g.Side * (2f * MathF.Min(1f, (now - strike) / SwingTime) - 1f);
            g.Reach = s.Run;
            g.Height = SwingHeight * Math.Clamp(1f - (now - over) / SwingDrop, 0f, 1f);
        }
        if (was + 1e-5f < strike && now + 1e-5f >= strike) Cue(ctx, "flail");
        var (before, at) = (m.Pos, self.Pos + Flat(Rotate(ahead, g.Angle) * g.Reach));
        if (swings && now <= over && (!w.Nav.ProjectileLineClear(self.Pos, at) || w.Nav.Clearance(at) < 2f))
        {
            Cue(ctx, "flail_wall");
            m.Aloft = 0f;
            if (ctx.Tick >= s.GuardUntil)
            {
                Shatter(ctx, s, m);
                g = CaptainSwing.None;
                return false;
            }
            // 아직 부서지지 않는 부하는 벽에서 튕겨 떨어지고 휘두르기만 끝난다.
            g.Stopped = true;
            a.T = over + 1e-3f;
            Close(s, ref a);
            return true;
        }
        m.Pos = at;
        m.Vel = Vector2.Zero;
        m.Aloft = MathF.Max(.01f, g.Height);
        if (swings && now <= over + 1e-3f && !s.Landed && (ctx.Decoy != null || Lands(w.Hero)))
        {
            float reach = SwingHit + Gravedigger.Body(ctx);
            if (MathX.DistanceSqToSegment(Gravedigger.Ground(ctx.HeroPos), Gravedigger.Ground(before), Gravedigger.Ground(at)) <= reach * reach)
                s.Landed = Strike(ctx, p.FlailDamage, MathX.NormalizeOr(at - before, a.Dir), 16f);
        }
        if (now < over + SwingDrop) return true;
        m.Aloft = 0f;
        g.Stopped = true;
        return true;
    }

    // ── 점호 ───────────────────────────────────────────────

    private static int Mates(in EnemyCtx ctx, CaptainState s)
    {
        int n = 0;
        foreach (var id in s.Men)
            if (ctx.World.Enemies.TryGet(id, out var m) && m.IsAlive) n++;
        return n;
    }

    /// <summary>나란히 찌르는 줄 안에 주인공의 몸이 드는가.</summary>
    private static bool InFile(in EnemyCtx ctx, Vector2 dir, float half)
    {
        var (ahead, to) = (MathX.NormalizeOr(Gravedigger.Ground(dir), Vector2.UnitX), Gravedigger.Ground(ctx.HeroPos - ctx.Self.Pos));
        float along = Vector2.Dot(to, ahead), body = Gravedigger.Body(ctx);
        return along >= BellNear - body && along <= BellFar + body && MathF.Abs(Cross(ahead, to)) <= half + body &&
            ctx.World.Nav.ProjectileLineClear(ctx.Self.Pos, ctx.HeroPos);
    }

    /// <summary>점호 때 부하가 설 자리를 대장의 발에서 바닥으로 잰 차이. 줄을 섰다가 치는 순간에 앞으로 내지른다.</summary>
    internal static Vector2 File(Enemy captain, CaptainState s, int chain)
    {
        var ahead = MathX.NormalizeOr(Gravedigger.Ground(captain.Action.Dir), Vector2.UnitX);
        int n = s.Count, k = 0;
        for (int i = 0; i < chain; i++)
            if (s.Men[i] != EntityId.None) k++;
        float lane = (k - (n - 1) * .5f) * 36f, far = BellNear - 4f + 112f * Smooth((captain.Action.T - Windup(Bell) + .08f) / .14f);
        return ahead * far + new Vector2(-ahead.Y, ahead.X) * lane;
    }

    // ── 넓은 주문 ───────────────────────────────────────────

    /// <summary>대장을 겨눈 넓은 주문이 부하에게 번진 것인가. 부하를 겨누고 있거나 한 발씩 맞히는 주문이면 거짓.</summary>
    private static bool Spills(World w, in DamageRequest r)
    {
        if (w.Enemies.TryGet(w.Hero.TargetId, out var aimed) && IsThrall(aimed)) return false;
        if ((r.Flags & (DamageFlags.FromHazard | DamageFlags.Splash | DamageFlags.Burn | DamageFlags.Poison)) != 0) return true;
        return (uint)r.WeaponSlot >= WeaponSlots.SlotCount || w.Hero.Weapons[r.WeaponSlot].Def?.Pattern
            is not ("fan" or "homing" or "charged_bolt" or "ricochet" or "ice_volley" or "turret" or "sentry");
    }

    /// <summary>바닥에서 <paramref name="from"/>부터 <paramref name="to"/>까지 돈 각(−π~π).</summary>
    private static float Turn(Vector2 from, Vector2 to) => MathF.Atan2(Cross(from, to), Vector2.Dot(from, to));
}

public sealed record CaptainThrallParams;

/// <summary>점호받는 해골. 스스로 싸우지 않고 대장의 둘레를 따라다니다가 종이 울리면 줄을 서서 찌른다.</summary>
public sealed class CaptainThrall(CaptainThrallParams p) : IAbilityPart, IPositioningPart
{
    /// <summary>사슬에 들려 있음(높이는 <see cref="Enemy.Aloft"/>), 점호에 나가 찌름.</summary>
    public const byte Hung = 0, Stab = 1;
    /// <summary>줄을 다 서는 때(대장의 점호 시각, 초).</summary>
    private const float Lined = 1f;

    public CaptainThrallParams Params => p;

    public bool TryBegin(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action)
    {
        var e = ctx.Self;
        if (Captain.Master(ctx.World, e) is not { } captain) return false;
        if (e.Aloft > 0f) action.Stage = Hung;
        else if (Called(captain)) action.Stage = Stab;
        else return false;
        action.Dir = action.Stage == Hung ? e.Facing : ctx.DirToHero;
        e.Anim.Play(action.Stage == Hung ? ClipKind.Idle : ClipKind.Walk, loop: true);
        return true;
    }

    private static bool Called(Enemy captain) =>
        Captain.Acting(captain, out var stage) && stage == Captain.Bell && captain.Action.T < Captain.Windup(Captain.Bell) + .35f;

    public ActionStatus Tick(in EnemyCtx ctx, ref PartSlot slot, ref ActionState a)
    {
        var e = ctx.Self;
        a.T += ctx.Dt;
        ctx.AdvanceClip();
        if (Captain.Master(ctx.World, e) is not { } captain) return ActionStatus.Done;
        if (a.Stage == Hung) return e.Aloft > 0f ? ActionStatus.Running : ActionStatus.Done;
        var s = Captain.Slot(captain);
        int chain = Captain.Chain(s, e.Id);
        if (chain < 0 || e.Aloft > 0f || !Called(captain)) return ActionStatus.Done;
        float t = captain.Action.T, strike = Captain.Windup(Captain.Bell);
        var file = Captain.File(captain, s, chain);
        var step = captain.Pos + new Vector2(file.X, file.Y / FacingMath.IsoYScale) - e.Pos;
        float far = step.Length(), speed = MathF.Min(t < Lined ? far / MathF.Max(ctx.Dt, Lined - t) : far / ctx.Dt, t < strike - .1f ? 320f : 1100f);
        a.Dir = t < Lined * .8f && far > 14f ? step / far : captain.Action.Dir;
        if (!a.Hit && t >= strike - MathF.Max(.1f, ctx.EventTime(ClipKind.Attack)))
        {
            a.Hit = true;
            e.Anim.Play(ClipKind.Attack, loop: false);
        }
        a.DashLength = 1f;      // 나아가는 동안 주인공의 몸을 밀지 않는다
        e.Vel = Vector2.Zero;
        if (far > .5f) e.Intent = MoveIntent.Straight(step / far, speed / MathF.Max(1f, e.MoveSpeed));
        return ActionStatus.Running;
    }

    public bool TryPosition(in EnemyCtx ctx, ref PartSlot slot, out MoveIntent intent)
    {
        intent = MoveIntent.Hold;
        var (w, e) = (ctx.World, ctx.Self);
        if (Captain.Master(w, e) is not { } captain) return false;
        var s = Captain.Slot(captain);
        int chain = Captain.Chain(s, e.Id);
        if (chain < 0) return true;
        var off = Captain.Stand(captain, s, chain, guarded: ctx.Tick < s.GuardUntil);
        off.Y /= FacingMath.IsoYScale;
        var at = Captain.Tuck(w, captain, off, e.Radius);
        if (!w.Nav.IsInsideMap(at)) return true;
        float far = Gravedigger.Ground(at - e.Pos).Length();
        if (far > 10f) intent = MoveIntent.SeekPoint(at, 1.2f + 1.4f * Math.Clamp(far / 70f, 0f, 1f));
        return true;
    }
}
