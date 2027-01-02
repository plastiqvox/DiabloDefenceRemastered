using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Combat;
using DiabloDefenceRemastered.Core.Sim.Director;

namespace DiabloDefenceRemastered.Core.Sim.Enemies.Parts;

public sealed record GravediggerParams
{
    public required EffectRef Impact { get; init; }
    public required EffectRef ThrowImpact { get; init; }
    /// <summary>등불이 깨진 뒤 삼연타의 마지막 자리에서 터지는 금.</summary>
    public required EffectRef Fissure { get; init; }
    /// <summary>파내기로 일으키는 적.</summary>
    public required DefRef<EnemyDef> Raises { get; init; }
    public float SlamDamage { get; init; } = 18f;
    public float DirtDamage { get; init; } = 5f;
    public float ThrowDamage { get; init; } = 12f;
    public float HookDamage { get; init; } = 5f;
    public float FissureDamage { get; init; } = 8f;
    public float ThrowRange { get; init; } = 420f;
    public float HookRange { get; init; } = 300f;
    public float HookCooldown { get; init; } = 8f;
    /// <summary>공격 뒤 걷기만 하는 시간과, 등불이 깨진 뒤의 그 시간.</summary>
    public float Rest { get; init; } = 1.2f;
    public float LateRest { get; init; } = .9f;
    /// <summary>파내는 동안 이만큼(최대 체력의 몫) 다치면 끊긴다.</summary>
    public float DigBreak { get; init; } = .08f;
}

/// <summary>파내기로 해골이 올라올 세 자리. <see cref="Open"/>의 비트가 켜진 자리만 살아 있다.</summary>
public struct GraveSites
{
    public Vector2 A, B, C;
    public byte Open;

    public readonly Vector2 this[int i] => i switch { 0 => A, 1 => B, _ => C };
    public readonly bool Has(int i) => (Open & 1 << i) != 0;

    public void Set(int i, Vector2 at)
    {
        if (i == 0) A = at;
        else if (i == 1) B = at;
        else C = at;
        Open |= (byte)(1 << i);
    }

    public void Drop(int i) => Open &= (byte)~(1 << i);
}

/// <summary>
/// 무덤지기(2026-12-31 규칙). 삼연타, 흙 끼얹기, 해골 던지기, 갈고리, 파내기를 거리와 바로 전 공격으로 고른다.
/// 방향은 공격마다 한 번만 굳고, 시작한 공격과 빈틈은 끝까지 간다. 근접과 흙은 바닥 거리로, 던지는 것은 화면 거리로 잰다.
/// </summary>
public sealed class Gravedigger(GravediggerParams p) : IAbilityPart, IPositioningPart
{
    public const string Id = "gravedigger";
    public const byte Sweep = 0, Return = 1, Slam = 2, Dirt = 3, Skull = 4, Hook = 5, Yank = 6, Drop = 7, Miss = 8, Dig = 9, Stagger = 10, Burst = 11;

    public const float SwingReach = 90f, DirtReach = 160f, Near = 90f, Middle = 140f, HookMin = 150f;
    public const float SlamAt = 50f, SlamRadius = 48f, Crater = 38f;
    public const float SkullAim = .55f, SkullFlight = .8f, SkullLead = 40f;
    public const float HookLock = .75f, HookThrow = 1f, HookSpeed = 600f, HookFrom = 60f, HookWidth = 11f;
    /// <summary>파내는 동안 두 손으로 내리박는 때(초). 자세(<c>model/acts.py</c> 의 dig)와 같다.</summary>
    public static ReadOnlySpan<float> Bites => [8f / 15f, 1f, 22f / 15f];
    private const float DragMost = 900f;
    public const float YankTime = .35f, YankTo = 80f, FreeTime = .8f, DropLock = .4f, DirtLock = .4f;
    public const float DigSites = 1.2f, DigRise = 1.6f, Unearth = .6f, LampBreaks = .4f;
    public const float FissureAfter = .6f, FissureLength = 120f, FissureHalf = 16f;
    /// <summary>삼연타에서 발을 들어 내딛는 때부터 칠 때까지(초).</summary>
    public const float StrideTime = 4f / 15f;
    // 어디까지 내디딜지 정하는 때. 발을 드는 장(치기 네 장 전)보다 조금 이르다.
    private const float StrideSet = .3f;
    private const float Follow = .26f, SeenAgain = .3f, HookFirst = 4f, TurnSpeed = 5f;
    /// <summary>얼음이 풀린 뒤 다음 타격까지 적어도 이만큼은 남긴다(초). 붉은 등불이 켜져 있는 동안 안에 든다.</summary>
    public const float ThawWarning = .25f;
    // 문에서 나와 몸이 또렷한 시간과 어둠에 묻히는 시간, 해골을 들 때 드러나는 시간과 던진 뒤 남아 있는 시간(초)
    private const float Arrival = 1.5f, Sink = .4f, Reveal = .25f, Linger = .4f;
    private static readonly float SwingHalf = 65f * MathF.PI / 180f, DirtHalf = 20f * MathF.PI / 180f;

    public GravediggerParams Params => p;

    /// <summary>타격·발사·소환이 일어나는 시각. 늦춘 되베기와 내려찍기는 <see cref="Delay"/>만큼 더 걸린다.</summary>
    public static float Windup(byte stage) => stage switch
    {
        Sweep => .70f, Return => .30f, Slam => .75f, Dirt => 1f, Skull => .85f, Hook => HookThrow, Drop => .8f, Dig => DigRise, Burst => LampBreaks, _ => 0f,
    };

    public static float Delay(in ActionState a) => (a.Sub, a.Stage) switch
    {
        (1, Return) => .32f, (2, Slam) => .4f, _ => 0f
    };

    public static float Windup(in ActionState a) => Windup(a.Stage) + Delay(a);

    public static float Recovery(byte stage) => stage switch
    {
        Sweep => .18f, Return => .20f, Slam or Drop => 1.5f, Dirt => .7f, Skull => .8f, Miss => 1.6f, Dig => .9f, Stagger => 1.8f, Burst => .8f, _ => 0f,
    };

    /// <summary>삼연타의 한 번마다 겨눈 쪽으로 내딛는 거리(바닥 px). 자세(<c>model/acts.py</c> 의 STRIDE)와 같다.</summary>
    public static float Stride(byte stage) => stage switch { Sweep or Return => 26f, Slam => 38f, _ => 0f };

    /// <summary>행동의 시각 <paramref name="t"/>까지 내디딘 거리(바닥 px). 제자리에서 치면 0 이다.</summary>
    public static float Strode(in ActionState a, float t)
    {
        if (a.DashLength <= 0f || Stride(a.Stage) <= 0f) return 0f;
        float u = Math.Clamp(1f + (t - Windup(a)) / StrideTime, 0f, 1f);
        return a.DashLength * u * u * (3f - 2f * u);
    }

    /// <summary>삽으로 베거나 내려찍는 차례인가.</summary>
    public static bool Swings(byte stage) => stage is Sweep or Return or Slam or Drop;

    public static bool Is(Enemy e) => e.Def.Id == Id;

    /// <summary>진행 중인 행동의 단계. 이 적이 무덤지기가 아니거나 쉬고 있으면 거짓.</summary>
    public static bool Acting(Enemy e, out byte stage)
    {
        stage = e.Action.Stage;
        return e.Action.Active && Is(e) && e.Kit.Part(e.PhaseIdx, e.Action.PartIndex) is Gravedigger;
    }

    /// <summary>이 적의 규칙 칸(등불이 깨졌는지, 파내는 자리, 풀린 쇠고리 수).</summary>
    public static ref PartSlot Slot(Enemy e)
    {
        for (var i = 0; i < e.Kit.Count; i++)
            if (e.Kit.Part(e.PhaseIdx, i) is Gravedigger) return ref e.Parts[i];
        return ref e.Parts[0];
    }

    /// <summary>화면의 차이를 바닥에서 잰 차이로 바꾼다. 거꾸로는 <see cref="OnFloor"/>.</summary>
    public static Vector2 Ground(Vector2 v) => new(v.X, v.Y * FacingMath.IsoYScale);

    /// <summary>화면 방향 <paramref name="dir"/>으로 바닥에서 <paramref name="along"/>px 나간 자리의 화면 차이.</summary>
    public static Vector2 OnFloor(Vector2 dir, float along)
    {
        var g = Vector2.Normalize(Ground(dir)) * along;
        return new(g.X, g.Y / FacingMath.IsoYScale);
    }

    /// <summary>삽날이 박히는 자리.</summary>
    public static Vector2 Landing(Vector2 foot, Vector2 dir) => foot + OnFloor(dir, SlamAt);

    /// <summary>걷는 동안에도 상대를 보되 무거운 몸을 천천히 돌린다.</summary>
    internal static Vector2 Watch(Enemy e, Vector2 hero) => RoyalCombo.Turn(e.Facing, hero - e.Pos, TurnSpeed * World.Dt);

    // ── 고르기 ─────────────────────────────────────────────

    public bool TryBegin(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action)
    {
        if (!slot.Fired)
        {
            slot.Fired = true;
            slot.NextSink = ctx.Tick + Ticks(HookFirst);
        }
        bool dark = !ctx.SeenClearly;
        if (dark && !InSight(ctx) || !ctx.World.Nav.ProjectileLineClear(ctx.Self.Pos, ctx.HeroPos))
        {
            // 처음 만날 때는 기다리지 않는다. 놓쳤다가 다시 볼 때만 곧바로 치지 않는다.
            if (slot.Next != 0) slot.NextBy = ctx.Tick + Ticks(SeenAgain);
            return false;
        }
        // 어둠에서 등불 안으로 막 들어섰을 때도 마찬가지다.
        if (slot.Held && !dark && slot.Next != 0) slot.NextBy = Math.Max(slot.NextBy, ctx.Tick + Ticks(SeenAgain));
        slot.Held = dark;
        if (ctx.Tick < slot.NextBy) return false;

        byte stage;
        if (dark)
        {
            // 어둠 속에서는 해골만 던진다. 드는 동안 몸과 등불이 드러난다(Shown).
            if (slot.Cooldown > 0f || ctx.DistToHero > p.ThrowRange || slot.Next == Skull + 1 && ctx.Tick < slot.NextJab) return false;
            stage = Skull;
        }
        else if (slot is { Form: 2, Limp: false }) stage = Burst;
        else if (Due(ctx.Self, slot.Form) is > 0 and var form)
        {
            slot.Form = form;
            stage = Dig;
        }
        else
        {
            if (slot.Cooldown > 0f || Pick(ctx, slot) is not { } pick) return false;
            stage = pick;
        }

        action.Dir = ctx.DirToHero;
        if (stage == Sweep) action.Sub = (byte)(slot.Counter++ % 3);
        if (stage == Hook) slot.NextSink = ctx.Tick + Ticks(p.HookCooldown);
        Enter(ctx, ref slot, ref action, stage);
        return true;
    }

    /// <summary>지금 해야 할 파내기의 차례(1·2). 한꺼번에 둘을 넘었으면 마지막 하나만 한다.</summary>
    private static byte Due(Enemy e, byte done)
    {
        float share = e.Hp / MathF.Max(1f, e.MaxHp);
        return share <= .35f && done < 2 ? (byte)2 : share <= .70f && done == 0 ? (byte)1 : (byte)0;
    }

    private byte? Pick(in EnemyCtx ctx, in PartSlot slot)
    {
        float floor = Ground(ctx.HeroPos - ctx.Self.Pos).Length(), dist = ctx.DistToHero;
        int last = slot.Next - 1;
        if (floor <= Near) return last == Slam ? Dirt : Sweep;
        if (floor <= Middle) return last == Dirt ? Skull : Dirt;
        if (floor >= HookMin && dist <= p.HookRange && ctx.Tick >= slot.NextSink && ctx.Decoy == null &&
            PackTactics.HookOpen(ctx, ctx.Self.Pos + OnFloor(ctx.DirToHero, YankTo))) return Hook;
        if (dist > p.ThrowRange) return null;
        if (last != Skull) return Skull;
        // 같은 해골을 이어 던지지 않는다. 가까우면 흙으로 바꾸고, 멀면 걷는 시간만큼 더 걷는다.
        return floor <= DirtReach ? Dirt : ctx.Tick >= slot.NextJab ? Skull : null;
    }

    /// <summary>주인공의 화면 안에 온몸이 들어와 있는가. 등불이 닿는지는 보지 않는다.</summary>
    private static bool InSight(in EnemyCtx ctx) => ctx.World.Visibility.InView(ctx.Self.Pos, ctx.Self.BodyTop);

    /// <summary>어둠 속에서도 보이는 정도(0~1). 문에서 막 나왔을 때와 해골을 들어 던질 때 몸과 등불이 드러난다.</summary>
    public static float Shown(Enemy e, int tick)
    {
        float since = (tick - e.SpawnTick) * World.Dt, shown = Math.Clamp((Arrival + Sink - since) / Sink, 0f, 1f);
        if (Acting(e, out var stage) && stage == Skull)
        {
            float t = e.Action.T;
            shown = MathF.Max(shown, e.Action.Hit ? Math.Clamp((Windup(Skull) + Recovery(Skull) - t) / (Recovery(Skull) - Linger), 0f, 1f) : Math.Clamp(t / Reveal, 0f, 1f));
        }
        return shown;
    }

    public bool TryPosition(in EnemyCtx ctx, ref PartSlot slot, out MoveIntent intent)
    {
        // 몸이 커서 주인공을 민다. 닿기 전에 서서 노려본다.
        intent = MoveIntent.Hold;
        return ctx.SeenClearly && ctx.DistToHero < ctx.Contact + 12f;
    }

    // ── 진행 ───────────────────────────────────────────────

    private static void Enter(in EnemyCtx ctx, ref PartSlot slot, ref ActionState a, byte stage)
    {
        a.Stage = stage;
        a.T = 0f;
        a.Hit = false;
        a.Count = 0;
        if (stage is not (Yank or Drop or Miss)) a.Point = ctx.HeroPos;
        slot.Next = (byte)(stage + 1);
        if (Stride(stage) > 0f) a.DashLength = -1f;      // 아직 정하지 않았다
        switch (stage)
        {
            case Dig:
                slot.Wound = ctx.Self.Hp;
                slot.JabsLeft = 0;
                slot.Sites = default;
                break;
            case Stagger:
                slot.Sites.Open = 0;
                break;
        }
        // 3D 몸은 행동의 시계를 읽는다. 클립은 입체 자료가 없을 때 쓰는 그림의 자세만 고른다.
        ctx.Self.Anim.Play(stage is Slam or Drop or Dig ? ClipKind.Channel : stage is Dirt or Skull or Hook ? ClipKind.Special : ClipKind.Attack, loop: false);
        Pose(ctx, a);
    }

    public ActionStatus Tick(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action)
    {
        ref var a = ref action;
        if (slot.Field)
        {
            slot.Field = false;
            Thaw(ref a);
        }
        float was = a.T;
        a.T += ctx.Dt;
        float now = a.T;
        bool Passed(float at) => now + 1e-5f >= at && was + 1e-5f < at;
        float windup = Windup(a);
        bool strikes = Passed(windup);

        switch (a.Stage)
        {
            case Sweep or Return or Slam:
                // 긴 준비 자세가 끝나고 삽이 가속할 때만 소리를 낸다.
                if (Passed(windup - .11f)) Cue(ctx, CueKind.EnemyAttack);
                Tread(ctx, ref a, was, now);
                if (strikes) Strike(ctx, ref a, slot.Limp);
                break;
            case Drop:
                if (now < DropLock) a.Dir = ctx.DirToHero;
                if (Passed(windup - .11f)) Cue(ctx, CueKind.EnemyAttack);
                if (strikes) Strike(ctx, ref a, burning: false);
                break;
            case Dirt:
                if (now < DirtLock) a.Dir = ctx.DirToHero;
                if (Passed(DirtLock)) Cue(ctx, CueKind.EnemySpecial);
                if (Passed(windup - .06f)) Cue(ctx, CueKind.GraveDirt);
                if (strikes)
                {
                    a.Hit = true;
                    if (Touches(ctx, a.Dir, DirtReach, DirtHalf)) Hurt(ctx, p.DirtDamage, a.Dir, 0f);
                }
                break;
            case Skull:
                if (Passed(.25f)) Cue(ctx, CueKind.EnemySpecial);
                AimSkull(ctx, ref a, Passed(SkullAim - .25f), Passed(SkullAim));
                if (strikes) Throw(ctx, ref a);
                break;
            case Hook:
                if (now < HookLock) a.Dir = ctx.DirToHero;
                if (strikes)
                {
                    a.Hit = true;
                    a.DashLength = HookFrom;
                    a.Point = ctx.Self.Pos + a.Dir * HookFrom;
                    Cue(ctx, CueKind.GraveHook);
                }
                if (a.Hit) Fly(ctx, ref slot, ref a, strikes);
                Pose(ctx, a);
                return ActionStatus.Running;
            case Yank:
                a.Dir = ctx.DirToHero;
                a.Point = ctx.HeroPos;
                if (now + 1e-5f >= YankTime)
                {
                    Cue(ctx, CueKind.GraveCatch, "loose");
                    Enter(ctx, ref slot, ref a, Ground(ctx.HeroPos - ctx.Self.Pos).Length() <= YankTo * 1.5f && !ctx.World.Hero.Dead ? Drop : Miss);
                }
                else Drag(ctx, YankTime - now);
                return ActionStatus.Running;
            case Dig:
                if (Dug(ctx, ref slot, ref a, Passed(.15f), Passed(DigSites), strikes)) return ActionStatus.Running;
                foreach (float bite in Bites) if (Passed(bite - .03f)) Cue(ctx, CueKind.GraveDirt, "dig");
                // 마지막 파내기를 마치면 쉬지 않고 등불이 깨진다.
                if (strikes && (slot.Form == 2 || ctx.Self.Hp <= ctx.Self.MaxHp * .35f))
                {
                    slot.Form = 2;
                    Enter(ctx, ref slot, ref a, Burst);
                    return ActionStatus.Running;
                }
                break;
            case Burst:
                if (strikes)
                {
                    a.Hit = true;
                    slot.Limp = true;
                    Cue(ctx, CueKind.GraveLamp);
                }
                break;
        }
        Pose(ctx, a);
        if (now + 1e-5f < windup + Recovery(a.Stage)) return ActionStatus.Running;

        switch (a.Stage)
        {
            case Sweep or Return:
                a.Dir = Lean(a.Dir, ctx.HeroPos - ctx.Self.Pos);
                Enter(ctx, ref slot, ref a, (byte)(a.Stage + 1));
                return ActionStatus.Running;
            case Stagger when slot.Form == 2 || ctx.Self.Hp <= ctx.Self.MaxHp * .35f:
                slot.Form = 2;
                Enter(ctx, ref slot, ref a, Burst);
                return ActionStatus.Running;
            case Dig or Stagger or Burst:
                slot.Cooldown = 0f;
                return ActionStatus.Done;
        }
        // 벽에 막혀 헛던진 뒤에는 두 배로 걷는다. 같은 해골을 막는 시간과 겹쳐 늘어나지 않는다.
        float rest = ctx.Cooldown(slot.Limp ? p.LateRest : p.Rest);
        slot.Cooldown = a.Count > 0 ? rest * 2f : rest;
        if (a.Stage == Skull) slot.NextJab = ctx.Tick + Ticks(rest * 2f);
        return ActionStatus.Done;
    }

    /// <summary>얼음에 갇힌 틱마다 부른다. 풀린 뒤 첫 진행이 이것을 보고 예고를 되돌린다.</summary>
    internal static void Freeze(Enemy e) => Slot(e).Field = true;

    /// <summary>치기 직전에 얼었다가 풀리면 준비 자세를 조금 되돌려 <see cref="ThawWarning"/>만큼 다시 알린다. 이미 치거나 던졌으면 그대로다.</summary>
    private static void Thaw(ref ActionState a)
    {
        if (a.Hit || a.Stage is not (Sweep or Return or Slam or Dirt or Skull or Hook or Drop)) return;
        a.T = MathF.Min(a.T, Windup(a) - ThawWarning);
    }

    public void Interrupt(in EnemyCtx ctx, ref PartSlot slot, ref ActionState action, InterruptReason why)
    {
        slot.Sites.Open = 0;
        if (action.Stage == Yank) ctx.World.Hero.Release();
    }

    /// <summary>옆으로 움직인 상대는 벌어진 각의 26%만 따라간다. 등 뒤로 넘어간 상대를 향해 돌아서지 않는다.</summary>
    private static Vector2 Lean(Vector2 dir, Vector2 to)
    {
        float left = Angle(dir, to);
        return left > MathF.PI * .5f ? dir : RoyalCombo.Turn(dir, to, left * Follow);
    }

    internal static float Angle(Vector2 a, Vector2 b)
    {
        var (x, y) = (MathX.NormalizeOr(Ground(a), Vector2.UnitX), MathX.NormalizeOr(Ground(b), Vector2.UnitX));
        return MathF.Acos(Math.Clamp(Vector2.Dot(x, y), -1f, 1f));
    }

    // ── 삽 ─────────────────────────────────────────────────

    // 칠 때마다 겨눈 쪽으로 한 걸음 밀고 들어간다. 옆으로 빠진 상대를 좇아 꺾지는 않는다.
    private static void Tread(in EnemyCtx ctx, ref ActionState a, float was, float now)
    {
        if (a.DashLength < 0f && now + 1e-5f >= Windup(a) - StrideSet) a.DashLength = Room(ctx, a);
        // 다 디딘 다음 틱까지 빠르기를 직접 정한다. 몸이 관성으로 더 밀리면 디딘 발이 미끄러진다.
        if (a.DashLength <= 0f || was > Windup(a) + ctx.Dt) return;
        float step = (Strode(a, now) - Strode(a, was)) * OnFloor(a.Dir, 1f).Length();
        if (Vector2.Dot(ctx.HeroPos - ctx.Self.Pos, a.Dir) > 0f && ctx.DistToHero - step <= ctx.Contact) step = 0f;
        ctx.Self.Intent = MoveIntent.Straight(a.Dir, step / ctx.Dt / MathF.Max(1f, ctx.Self.MoveSpeed));
    }

    // 벽이나 주인공의 몸에 닿기 전까지 내디딜 수 있는 거리. 반걸음도 안 되면 제자리에서 친다.
    private static float Room(in EnemyCtx ctx, in ActionState a)
    {
        float full = Stride(a.Stage), most = full;
        var (self, to, floor) = (ctx.Self, ctx.HeroPos - ctx.Self.Pos, OnFloor(a.Dir, 1f));
        float along = Vector2.Dot(to, a.Dir), touch = ctx.Contact * ctx.Contact - (to.LengthSquared() - along * along);
        if (along > 0f && touch > 0f) most = MathF.Min(most, (along - MathF.Sqrt(touch)) / floor.Length());
        return most >= full * .5f && ctx.World.Nav.HasClearLine(self.Pos, self.Pos + floor * most, self.Radius) ? most : 0f;
    }

    private void Strike(in EnemyCtx ctx, ref ActionState a, bool burning)
    {
        a.Hit = true;
        if (a.Stage is not (Slam or Drop))
        {
            if (Touches(ctx, a.Dir, SwingReach, SwingHalf)) Hurt(ctx, null, a.Dir, 0f);
            return;
        }
        var self = ctx.Self.Pos;
        var at = Landing(self, a.Dir);
        var nav = ctx.World.Nav;
        if (!nav.ProjectileLineClear(self, at)) return;
        a.Point = at;
        CombatFx.Effect(ctx.World, p.Impact, at, 24f, a.Dir);
        if (Ground(ctx.HeroPos - at).Length() <= SlamRadius + Body(ctx) && nav.ProjectileLineClear(self, ctx.HeroPos))
            Hurt(ctx, p.SlamDamage, a.Dir, 22f);
        if (!burning) return;
        // 불붙은 삽날이 땅에 옮긴 불이 한 박자 뒤에 금을 따라 터진다. 벽 앞에서 끊긴다.
        var end = at;
        for (float d = 20f; d <= FissureLength; d += 20f)
        {
            var next = at + OnFloor(a.Dir, d);
            if (!nav.ProjectileLineClear(at, next)) break;
            end = next;
        }
        if (end == at) return;
        ctx.World.Spawner.SpawnTelegraph(new TelegraphSpawn(null, TelegraphShape.Line, at, end, FissureHalf * 2f, FissureAfter, Faction.Enemy, ctx.Self.Id,
            new BlastSpec(FissureHalf, ctx.FinalDamage(p.FissureDamage), p.Fissure)));
    }

    /// <summary>앞으로 벌어진 부채꼴에 주인공 몸이 조금이라도 닿는가.</summary>
    private static bool Touches(in EnemyCtx ctx, Vector2 dir, float reach, float half)
    {
        var to = ctx.HeroPos - ctx.Self.Pos;
        float d = Ground(to).Length(), body = Body(ctx);
        return d <= reach + body && Angle(dir, to) <= half + MathF.Asin(MathF.Min(1f, body / MathF.Max(1f, d))) &&
            ctx.World.Nav.ProjectileLineClear(ctx.Self.Pos, ctx.HeroPos);
    }

    private static void Hurt(in EnemyCtx ctx, float? amount, Vector2 dir, float push)
    {
        int damage = ctx.FinalDamage(amount);
        if (ctx.Decoy is { } golem) Weapons.SummonPattern.Hurt(ctx.World, golem, damage);
        else ctx.HitHero(damage, dir, push);
    }

    internal static float Body(in EnemyCtx ctx) => ctx.Decoy is { } decoy ? decoy.Radius * .5f : ctx.World.Hero.Radius;

    // ── 해골 ───────────────────────────────────────────────

    /// <summary>마지막으로 던질 수 있던 자리를 기억하다가, 굳는 때에 최근 0.25초의 걸음으로 조금 앞을 노린다.</summary>
    private void AimSkull(in EnemyCtx ctx, ref ActionState a, bool measure, bool locks)
    {
        if (a.T > SkullAim + 1e-5f && !locks) return;
        var nav = ctx.World.Nav;
        var self = ctx.Self.Pos;
        var hero = ctx.HeroPos;
        if (measure) a.From = hero;
        if (InSight(ctx) && ctx.DistToHero <= p.ThrowRange && nav.ProjectileLineClear(self, hero))
        {
            a.Point = hero;
            if (locks && ctx.Decoy == null)
            {
                var lead = (hero - a.From) / .25f * SkullAim;
                if (lead.Length() > SkullLead) lead = Vector2.Normalize(lead) * SkullLead;
                var at = hero + lead;
                if (Vector2.Distance(self, at) <= p.ThrowRange && nav.HasClearLine(hero, at, ctx.World.Hero.Radius) && nav.ProjectileLineClear(self, at)) a.Point = at;
            }
        }
        a.Dir = MathX.NormalizeOr(a.Point - self, a.Dir);
    }

    private void Throw(in EnemyCtx ctx, ref ActionState a)
    {
        a.Hit = true;
        var from = ctx.Self.Pos;
        if (!ctx.World.Nav.ProjectileLineClear(from, a.Point))
        {
            a.Count = 1;
            return;
        }
        ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, CueKind.GraveFlight, Vector2.Lerp(from, a.Point, .65f), ctx.Self.Def, ctx.Self.Id));
        // 원형 예고의 중심이 착탄점, End는 투척 원점이다. 발사 후에는 시전자와 독립적으로 진행한다.
        ctx.World.Spawner.SpawnTelegraph(new TelegraphSpawn(null, TelegraphShape.Circle, a.Point, from,
            Crater + ctx.World.Hero.Radius, SkullFlight, Faction.Enemy, ctx.Self.Id,
            new BlastSpec(Crater, ctx.FinalDamage(p.ThrowDamage), p.ThrowImpact, 12f)));
    }

    // ── 갈고리 ─────────────────────────────────────────────

    private void Fly(in EnemyCtx ctx, ref PartSlot slot, ref ActionState a, bool leaves)
    {
        var w = ctx.World;
        var hero = w.Hero;
        var self = ctx.Self.Pos;
        // 손을 떠나는 틱에는 몸에서 손까지도 함께 본다.
        var from = leaves ? self : self + a.Dir * a.DashLength;
        a.DashLength = MathF.Min(p.HookRange, a.DashLength + HookSpeed * ctx.Dt);
        var to = self + a.Dir * a.DashLength;
        if (!w.Nav.ProjectileLineClear(from, to))
        {
            Enter(ctx, ref slot, ref a, Miss);
            a.Count = 1;
            return;
        }
        a.Point = to;
        float reach = HookWidth + hero.Radius;
        bool touches = !hero.Dead && MathX.DistanceSqToSegment(hero.Pos, from, to) <= reach * reach;
        // 구르는 중이거나 방금 맞았으면 몸을 스쳐 지나간다.
        if (touches && hero.BlinkInvulnTime <= 0f && hero.InvulnTime <= 0f)
        {
            // 방패에 걸리면 피해만 방패로 가고 끌려가지 않는다.
            bool shield = Weapons.HeroGuard.Holding(hero) || Weapons.HeroGuard.Parrying(hero);
            if (!Weapons.HeroGuard.Parrying(hero)) ctx.HitHero(ctx.FinalDamage(p.HookDamage), a.Dir);
            if (shield)
            {
                Cue(ctx, CueKind.GraveCatch, "shield");
                Enter(ctx, ref slot, ref a, Miss);
                return;
            }
            Cue(ctx, CueKind.GraveCatch);
            hero.Haul(default, YankTime, FreeTime);
            Drag(ctx, YankTime);
            Weapons.WeaponsSystem.CancelCast(hero);
            a.Point = hero.Pos;
            Enter(ctx, ref slot, ref a, Yank);
            return;
        }
        if (a.DashLength >= p.HookRange) Enter(ctx, ref slot, ref a, Miss);
    }

    /// <summary>남은 시간에 앞자리까지 닿을 빠르기로 당긴다. 모서리에 걸린 몸은 벽을 타고 돌아 나오고, 끝내 못 오면 뒤따르는 내려찍기도 없다.</summary>
    private static void Drag(in EnemyCtx ctx, float left)
    {
        var hero = ctx.World.Hero;
        if (hero.HaulTime <= 0f) return;
        var pull = hero.Pos - ctx.Self.Pos;
        var go = Ground(pull).Length() <= YankTo ? Vector2.Zero : (ctx.Self.Pos + OnFloor(pull, YankTo) - hero.Pos) / MathF.Max(left, World.Dt);
        // 벽에 붙잡혀 늦은 만큼을 한꺼번에 따라잡지 않는다.
        hero.KnockbackVel = go.Length() is > DragMost and var fast ? go * (DragMost / fast) : go;
    }

    // ── 파내기 ─────────────────────────────────────────────

    /// <summary>끊겨서 비틀거리기 시작했으면 참.</summary>
    private bool Dug(in EnemyCtx ctx, ref PartSlot slot, ref ActionState a, bool starts, bool picks, bool rises)
    {
        var e = ctx.Self;
        if (starts) Cue(ctx, CueKind.EnemySpecial, "dig");
        if (a.Hit) return false;
        // 같은 틱에 피해와 소환이 겹치면 피해를 먼저 센다.
        float need = MathF.Max(1f, e.MaxHp * p.DigBreak), taken = slot.Wound - e.Hp;
        var loose = (byte)Math.Clamp((int)(taken * 3f / need + 1e-4f), 0, 3);
        if (loose > slot.JabsLeft)
        {
            slot.JabsLeft = loose;
            Cue(ctx, CueKind.GraveBand, slot.Form == 2 ? "drop" : null);
        }
        if (loose >= 3)
        {
            Enter(ctx, ref slot, ref a, Stagger);
            return true;
        }
        if (picks) PickSites(ctx, ref slot, a.Dir);
        if (rises)
        {
            a.Hit = true;
            Raise(ctx, ref slot);
        }
        return false;
    }

    private void PickSites(in EnemyCtx ctx, ref PartSlot slot, Vector2 dir)
    {
        var w = ctx.World;
        var self = ctx.Self.Pos;
        var to = ctx.DirToHero;
        var side = new Vector2(-to.Y, to.X) * 55f;
        float r = EnemyFactory.BodyRadius(w, p.Raises.Def, EnemyRank.Normal);
        var reach = new Nav.PlaceReach(self, w.Defs.Rules.Spawn?.PathDetour ?? 1.5f);
        slot.Sites = default;
        for (var i = 0; i < 3; i++)
        {
            var wish = i switch { 0 => self + dir * 70f, 1 => self + to * 110f + side, _ => self + to * 110f - side };
            if (!EnemyPlacement.TryPlace(w.Nav, self, wish, r, reach, out var at) || Vector2.Distance(at, w.Hero.Pos) < 65f) continue;
            slot.Sites.Set(i, at);
        }
    }

    private void Raise(in EnemyCtx ctx, ref PartSlot slot)
    {
        var w = ctx.World;
        var def = p.Raises.Def;
        float r = EnemyFactory.BodyRadius(w, def, EnemyRank.Normal);
        for (var i = 0; i < 3; i++)
        {
            if (!slot.Sites.Has(i)) continue;
            var at = slot.Sites[i];
            // 그 위에 서 있으면 그 자리만 올라오지 못한다.
            if (Vector2.Distance(at, w.Hero.Pos) < r + w.Hero.Radius || SpawnGate.Reserve(w, SpawnSource.Summon, 1) == 0)
            {
                slot.Sites.Drop(i);
                continue;
            }
            var e = EnemyFactory.Create(w, def, EnemyRank.Normal, [], at, new SpawnContext(SpawnSource.Summon, ctx.Self.Id), LifeState.Emerging);
            e.Summoner = ctx.Self.Id;
            e.WakeTick = w.Tick + Ticks(Unearth);
            EnemyFx.Effect(w, p.Impact, at, r);
        }
    }

    // ── 자동 조작이 읽는 몸짓 ───────────────────────────────

    /// <summary>바닥 표시 없이 몸으로만 알리는 다음 타격. 던진 해골과 불붙은 금은 예고로 따로 읽힌다.</summary>
    internal static bool Danger(Enemy e, Vector2 hero, float heroRadius, out Vector2 from, out Vector2 to, out float reach, out float time)
    {
        (from, to, reach, time) = (e.Pos, e.Pos, 0f, 0f);
        if (!Acting(e, out var stage) || e.Action.Hit && stage != Hook) return false;
        ref readonly var a = ref e.Action;
        time = MathF.Max(0f, Windup(a) - a.T);
        // 바닥 거리를 그 방향의 화면 거리로 줄인다.
        float squash = Ground(MathX.NormalizeOr(hero - e.Pos, a.Dir)).Length();
        // 삼연타는 치기 전에 더 내디딘 자리에서 닿는다. 정하기 전에는 몸이 닿을 때까지 다 나온다고 본다.
        float left = a.DashLength < 0f ? MathF.Min(Stride(stage), MathF.Max(0f, Vector2.Distance(hero, e.Pos) - e.Radius - heroRadius) * squash) : Strode(a, Windup(a)) - Strode(a, a.T);
        var foot = e.Pos + OnFloor(a.Dir, left);
        switch (stage)
        {
            case Sweep or Return when Angle(a.Dir, hero - e.Pos) < SwingHalf + .5f:
                from = to = foot;
                reach = SwingReach / squash + heroRadius;
                return true;
            case Slam or Drop:
                from = to = Landing(foot, a.Dir);
                reach = SlamRadius / Ground(MathX.NormalizeOr(hero - from, a.Dir)).Length() + heroRadius;
                return true;
            case Dirt when Ground(hero - e.Pos).Length() < DirtReach + 30f:
                to = e.Pos + OnFloor(a.Dir, DirtReach);
                reach = MathF.Tan(DirtHalf) * Vector2.Distance(hero, e.Pos) + heroRadius;
                return true;
            case Hook when a.T >= HookLock:
                to = e.Pos + a.Dir * 300f;
                reach = HookWidth + heroRadius;
                time = a.Hit ? MathF.Max(0f, (Vector2.Distance(hero, e.Pos) - a.DashLength) / HookSpeed) : time + MathF.Max(0f, Vector2.Distance(hero, e.Pos) - HookFrom) / HookSpeed;
                return true;
        }
        return false;
    }

    // ── 그림 묶음의 자세 ────────────────────────────────────

    // 삽날이 정면을 통과하는 시각이 타격 시점이다. 궤적과 동작은 같은 시계를 사용한다.
    public static float SwingPhase(byte stage, float time) =>
        Math.Clamp(.5f + (time - Windup(stage)) / (stage == Sweep ? .32f : .28f), 0f, 1f);

    private static void Pose(in EnemyCtx ctx, in ActionState a)
    {
        float windup = MathF.Max(.01f, Windup(a)), t = a.T / windup;
        float phase = SwingPhase(a.Stage, a.T - Delay(a));
        int frame = a.Stage switch
        {
            Sweep => t < .20f ? 0 : t < .46f ? 1 : t < .76f ? 2 :
                phase < .25f ? 3 : phase < .54f ? 4 : phase < .74f ? 5 : phase < .9f ? 6 : 7,
            Return => phase < .08f ? 7 : phase < .30f ? 6 : phase < .48f ? 5 :
                phase < .66f ? 4 : phase < .84f ? 3 : phase < 1f ? 2 : a.T < windup + .17f ? 1 : 0,
            Slam or Drop or Dig => a.Hit ? (a.T < windup + .48f ? 3 : 4) : t < .14f ? 0 : t < .46f ? 1 : 2,
            Dirt or Skull or Hook => a.Hit ? (a.T < windup + .30f ? 3 : 4) : t < .17f ? 0 : t < .78f ? 1 : 2,
            _ => 0,
        };
        ctx.Self.Anim.Time = (frame + .5f) * ctx.ClipInfo(ctx.Self.Anim.Clip).FrameTime;
    }

    private static int Ticks(float seconds) => MathX.SecondsToTicks(seconds, World.Dt);

    private static void Cue(in EnemyCtx ctx, CueKind kind, string? pattern = null) =>
        ctx.World.Presentation.Cue(new CueEvent(ctx.Tick, kind, ctx.Self.Pos, ctx.Self.Def, ctx.Self.Id, pattern));
}
