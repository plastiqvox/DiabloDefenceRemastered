using DiabloDefenceRemastered.Core.Sim.Combat;
using DiabloDefenceRemastered.Core.Sim.Heroes;

namespace DiabloDefenceRemastered.Core.Sim.Weapons;

/// <summary>
/// 프리징 스트라이크(2026-12-27 사용자 "지팡이가 얼음대검이 돼서 삼타를 날림, 언 상태에서 타를 치면 폭발하게"):
/// 처음 누르면 <see cref="Draw"/> 초에 걸쳐 지팡이에 얼음이 엉겨 검이 될 뿐 베지 않는다(같은 날 사용자 "스킬을 쓰면 바로 나가지 말고 처음에 인챈트를 걸고 3타 연속 쓰게 하자"). 그 칸의 키가 "휘두르기"로 바뀌어,
/// 떼었다 다시 누를 때마다 한 번 벤다. 누르고 있어도 이어 베지 않는다. 박자를 맞춰 눌러야 다음 타가 나가고(사용자 "3타 타이밍에 맞게 콤보 나가도록"),
/// 어긋나게 누르거나 때를 놓치면 검이 부서진다(사용자 "콤보 시작시 타이밍 안 맞게 누르면 스킬이 캔슬", <see cref="OnBeat"/>).
/// 세 번을 다 쓰면 쿨다운이 돌고, 덜 쓰고 부서지면 쓴 횟수만큼만 돈다(사용자 "덜 쓰면 스킬쿨 덜 돌게").
/// 마나와 스태미나는 처음 누를 때 한 번만 낸다. 검을 든 동안 걷기와 대시는 되지만 다른 주문과 방패는 잠긴다(사용자 "세 번 다 써야 다른 마법 사용 가능하게", <see cref="Locks"/>).
/// 칼이 앞을 지날 때마다 파편이 뒤섞인 얼음가루 검기를 놓는다. 세 번째 것이 크고 멀리 가고(같은 날 사용자 "마지막 3타는 얼음가루 검기가 나가게"), 앞의 두 번은 짧게 날아간다("1,2타도 약간 날리게").
/// 칼에 베이지 않은 앞쪽 적이 검기에 맞는다.
/// 상태: 칸의 패턴 상태에 <c>Active</c> 검을 들었나, <c>Counter</c> 쓴 횟수, <c>Timer</c> 남은 시간. 지금 휘두르는 동작은 <see cref="Hero.Strike"/>.
/// </summary>
public static class HeroStrike
{
    public const int Swings = 3;

    /// <summary>얼지 않고 둔화만 걸린 적이 세 번째 타에 터질 때의 피해와 반경(언 적이 터질 때에 대한 비율).</summary>
    public const float ChilledDamage = .5f, ChilledRadius = .7f;

    /// <summary>처음 눌렀을 때 제자리에서 지팡이가 얼음 검이 되는 시간(초). 이 동안 <see cref="StrikeState.Time"/> 은 음수이고, 정신 통일이 다른 시전처럼 줄인다.</summary>
    public const float Draw = .5f;

    // 폭발 그림의 크기를 정한 보통 적의 몸 반지름(px)
    private const float BodyRadius = 12f;

    /// <summary>다음 타로 이어 벨 수 있게 된 뒤로 누르기를 기다리는 시간(초). 지나면 검이 부서진다. 첫 타는 <see cref="Window"/> 동안 기다린다.</summary>
    public const float Grace = .9f;

    /// <summary>검이 다 맺히기 이만큼 앞(초)부터 누른 것은 첫 타로 친다. 그보다 이르면 맺히던 검이 깨진다.</summary>
    public const float Early = .12f;

    /// <summary>늦게 이어 벨 때, 이미 오른쪽 뒤로 되돌린 검을 머리 위로 넘겨 왼쪽에 감는 시간(초). 덜 되돌렸으면 그만큼 짧다.</summary>
    public const float Carry = 8f / 30f;

    /// <summary>넘기는 시간이 이보다 짧으면(초) 앞 타의 검이 아직 왼쪽 뒤에 있다. 넘기는 동작도 소리도 없이 거기서 바로 벤다.</summary>
    public const float Late = .09f;

    // 검이 맺히는 동안 겨눈 쪽을 고쳐 도는 빠르기(라디안/초)
    private const float Track = 7f;

    /// <summary>
    /// 한 번 휘두르기(초). <paramref name="Chain"/> 까지는 몸이 묶이고, 그 뒤에는 다음 타나 걷기로 끊을 수 있다. <paramref name="Length"/> 는 마무리 자세까지의 전체 길이.
    /// 다음 타는 <paramref name="Open"/> 부터 누를 수 있다. 칼이 앞으로 넘어오기 시작하는 때다.
    /// </summary>
    public readonly record struct Swing(float Length, float HitFrom, float HitTo, float Chain, float Open, float ReachMul, float DamageMul,
                                        float Lunge, float LungeFrom, float LungeTo);

    // 오른쪽 뒤에서 왼쪽으로 비스듬히 베고, 되돌려 베고, 땅을 구른 뒤 한 바퀴 돌며 크게 긋는다. 위아래 어느 쪽으로 기우는지는 그림만의 일이다(HeroBlade.Cut).
    // 타마다 크게 한 걸음 내디뎌, 디딘 발에 체중을 실으며 벤다(2026-12-27 사용자 "모션이 어색한데", "도가니 기사 모션 참조해"). 앞의 둘은 벤 뒤 검을 오른쪽 뒤로 되돌려 들며 끝난다.
    // 발은 그림(tools/HeroModel/swings.py)에서 땅에 박혀 있으므로 나아가는 거리와 때를 고치면 거기도 고친다
    private static readonly Swing[] Table =
    [
        new(1.1f, .28f, .48f, .58f, .30f, 1f, 1f, 50f, .06f, .38f),
        new(1.033f, .24f, .43f, .54f, .26f, 1f, 1f, 50f, .05f, .35f),
        new(1.2f, .38f, .69f, .84f, 0f, 1.2f, 1.6f, 66f, .08f, .58f),
    ];

    // 칼날이 지나가는 때(초)와 각도(도). 각도는 바라보는 쪽에서 잰 바닥 각도이고 화면에서 시계 방향, 곧 주인공의 오른쪽이 +다.
    // 그림(tools/HeroModel/swings.py 의 strike1~3·strike1b~3b 와 Art/HeroBlade 의 Turn)에서 잰 값이라 보이는 날과 맞는 때가 같다.
    private static readonly (float Time, float Angle)[][] Arcs =
    [
        [(.28f, 117f), (.313f, 91f), (.347f, 40f), (.38f, -8f), (.413f, -49f), (.447f, -77f), (.48f, -97f)],
        [(.24f, -103f), (.272f, -67f), (.303f, -20f), (.335f, 30f), (.367f, 65f), (.398f, 87f), (.43f, 103f)],
        [(.38f, 146f), (.419f, 164f), (.458f, 186f), (.496f, 218f), (.535f, 261f), (.574f, 332f), (.612f, 391f), (.651f, 428f), (.69f, 448f)],
    ];

    /// <summary>
    /// 휘두를 때 놓는 검기. 칼이 앞을 지나는 <paramref name="Cue"/> 초에, 칼이 닿는 거리만 한 초승달이 떨어져 나가 <paramref name="Life"/> 초에 걸쳐 <paramref name="Run"/> px 을 느려지며 나아간다.
    /// 판정은 초승달의 두께 <paramref name="Band"/> px 와 앞쪽 양옆 <paramref name="Spread"/> 도 안이다.
    /// </summary>
    public readonly record struct Gust(float Cue, float Life, float Run, float Band, float Spread, float DamageMul)
    {
        /// <summary>놓은 지 <paramref name="time"/> 초 뒤까지 나아간 바닥 거리(px).</summary>
        public float Travel(float time)
        {
            var left = 1f - Math.Clamp(time / Life, 0f, 1f);
            return Run * (1f - left * left);
        }
    }

    private static readonly Gust[] Gusts =
    [
        new(.37f, .22f, 70f, 40f, 48f, .6f),
        new(.31f, .22f, 70f, 40f, 48f, .6f),
        new(.585f, .5f, 190f, 56f, 58f, 1.2f),
    ];

    public static ref readonly Gust WaveOf(int step) => ref Gusts[Math.Clamp(step, 1, Swings) - 1];

    /// <summary>화면에서 <paramref name="dir"/> 쪽으로 바닥 거리 1 을 가는 벡터.</summary>
    public static Vector2 Along(Vector2 dir) => dir / MathF.Max(1e-4f, Ground(dir));

    /// <param name="cut">베는 모양(<see cref="StrikeState.Cut"/>). 거리와 피해는 몇 번째인지로 물어도 같다.</param>
    public static ref readonly Swing Of(int cut) => ref Table[Math.Clamp(cut, 1, Swings) - 1];

    /// <summary>검을 맺거나 베는 중이라 발이 묶였나(다음 타나 걷기로 끊을 수 있는 때부터 거짓).</summary>
    public static bool Swinging(Hero hero) => hero.Strike.Forging || hero.Strike.Step > 0 && hero.Strike.Time < Of(hero.Strike.Cut).Chain;

    /// <summary>
    /// 이번 타에 그 적이 터지는 세기(0 = 터지지 않음). 언 적은 어느 타에든 다 터지고, 둔화만 걸린 적은 세 번째 타에 약하게 터진다
    /// (2026-12-27 사용자 "슬로우가 된 상태에서는 언 상태보단 약하게", "동결 상태에 따라서 폭발 데미지가 더 들어가는 걸로"). 얼지 않는 보스가 터지는 길이 이것이다.
    /// </summary>
    public static float Blast(Enemy e, int step) => e.FrozenTime > 0f ? 1f : step == Swings && e.SlowTime > 0f ? ChilledDamage : 0f;

    /// <summary>검을 들고 있는 칸(없으면 −1). 같은 주문을 두 칸에 넣을 수 없어 많아야 하나다.</summary>
    public static int HeldSlot(Hero hero)
    {
        for (var i = 0; i < WeaponSlots.SlotCount; i++)
            if (hero.Weapons[i].Def is { Strike: true } && hero.Weapons[i].Pattern.Active) return i;
        return -1;
    }

    /// <summary>
    /// 검을 든 동안 잠긴 칸인가(2026-12-27 사용자 "이거 시전한 상태에서 다른 불마법이나 다른 마법 쓰면 꼬일 것 같은데", "세 번 다 써야 다른 마법 사용 가능하게").
    /// 세 번을 다 베거나 시간이 지나 검이 부서지면 풀린다. 쿨다운은 잠긴 동안에도 돈다.
    /// </summary>
    public static bool Locks(Hero hero, in WeaponSlot slot) => HeldSlot(hero) >= 0 && !(slot.Def is { Strike: true } && slot.Pattern.Active);

    /// <summary>칸의 남은 휘두르기 수(검을 들지 않았으면 0). HUD 가 읽는다.</summary>
    public static int Left(in WeaponSlot slot) => slot.Def is { Strike: true } && slot.Pattern.Active ? Math.Max(0, Swings - slot.Pattern.Counter) : 0;

    /// <summary>
    /// 지금 누르면 다음 타가 나가는 박자인가. 검이 맺힐 무렵부터, 그 뒤로는 벨 때마다 칼이 앞으로 넘어올 때부터 검이 부서질 때까지다.
    /// 검을 들고 있는데 이것이 거짓일 때 누르면 검이 깨진다. 이미 눌러 둔 뒤이거나 세 번째를 베는 중이면 거짓이어도 깨지지 않는다.
    /// </summary>
    public static bool OnBeat(World world)
    {
        var hero = world.Hero;
        ref readonly var s = ref hero.Strike;
        return HeldSlot(hero) is >= 0 and var i && hero.Weapons[i].Pattern.Counter < Swings && !s.Next && !Hasty(world, s);
    }

    // 아직 누를 때가 아닌가: 검이 덜 맺혔거나, 방금 벤 칼이 앞으로 넘어오기 전이다
    private static bool Hasty(World world, in StrikeState s) =>
        s.Step > 0 ? s.Time < Of(s.Cut).Open : Forming(world, s) < -Early * s.Rate - 1e-4f;

    /// <summary>칼이 닿는 바닥 거리(가로 px — 세로는 절반). 냉기가 칼끝 너머로 번지는 만큼까지 친다.</summary>
    public static float Reach(in WeaponStats stats, int step) => stats.Radius * Of(step).ReachMul;

    internal static void Press(World world, Hero hero, int i, ref WeaponSlot slot, WeaponDef def, IFirePattern pattern, in WeaponStats stats)
    {
        ref var s = ref hero.Strike;
        if (s.WaveTime >= 0f) Wave(world, hero, i, def, stats, World.Dt * s.Rate);
        if (!slot.Pattern.Active && slot.Cooldown > 0f) slot.Cooldown = MathF.Max(0f, slot.Cooldown - World.Dt);
        var key = WeaponsSystem.SpellIndex(hero, i);
        var down = key >= 0 && (world.Command.Buttons & WeaponsSystem.SpellButtons[key]) != 0;
        var pressed = down && !s.Down;
        s.Down = down;
        if (!down) s.Spent = false;
        else if (pressed && slot.Pattern.Active) s.Spent = true;     // 베거나 깨뜨린 키는 떼었다 눌러야 다시 맺는다
        if (pressed && slot.Pattern.Active && slot.Pattern.Counter < Swings && !s.Next)
        {
            if (Hasty(world, s))
            {
                Break(world, hero, ref slot, stats);
                return;
            }
            s.Next = true;      // 몸이 풀리면 벤다
        }

        // 대시로 맺는 자세를 끊어도 얼음은 자란다. 그 전에 깨졌다면 굳는 소리도 없다.
        var formed = Forming(world, s);
        if (slot.Pattern.Active && formed >= -1e-4f && formed < World.Dt * s.Rate - 1e-4f)
            world.Presentation.Cue(new CueEvent(world.Tick, CueKind.StrikeReady, hero.Pos, def));
        if (s.Forging) Forge(world, hero, stats);
        else if (s.Step > 0)
        {
            Advance(world, hero, i, def, stats);
            if (Swinging(hero)) return;
            if (s.Time >= Of(s.Cut).Length) End(hero);
        }
        else if (s.Cut > 0) s.Time += World.Dt * s.Rate;      // 걸어서 끊었다. 상체는 검을 마저 되돌린다
        if (s.Cut > 0 && s.Time >= Of(s.Cut).Length) s.Cut = 0;
        // 세 번을 다 쓴 검은 부서진다. 마지막 타를 대시로 끊었어도 남지 않는다
        if (slot.Pattern.Active && slot.Pattern.Counter >= Swings && !Swinging(hero)) Close(world, hero, ref slot, stats);

        var free = hero.SpellCastSlot < 0 && hero.ChannelSlot < 0 && hero.DashTime <= 0f && !Swinging(hero);
        if (slot.Pattern.Active)
        {
            if (!Formed(world, s)) return;
            if (free && s.Next) { Begin(world, hero, i, ref slot, stats); return; }
            if (s.Next || hero.DashTime > 0f) return;       // 구르는 동안에는 박자도 멈춘다
            slot.Pattern.Timer -= World.Dt;
            if (slot.Pattern.Timer <= 1e-5f) Close(world, hero, ref slot, stats);
            return;
        }

        var ready = free && slot.Cooldown <= 1e-5f;
        if (ready && key >= 0)
        {
            world.Combat.KeyReadyTicks++;
            if (!WeaponsSystem.CanCast(hero, slot)) world.Combat.KeyManaShortTicks++;
        }
        if (!down || s.Spent || !ready) return;
        if (!WeaponsSystem.CanCast(hero, slot))
        {
            world.Presentation.Cue(new CueEvent(world.Tick, CueKind.ManaShort, hero.Pos, def));
            return;
        }
        world.Combat.KeyCasts++;
        hero.Mana -= WeaponStats.NextManaCost(def, hero);
        hero.ReserveTicks = 0;
        hero.ManaIdle = 0f;
        HeroBlink.SpendForCast(world, def.ManaCost);
        pattern.Fire(world, i, ref slot, stats);
        world.RunStats.Cast(def, slot.Level);
        world.Presentation.Cue(new CueEvent(world.Tick, CueKind.WeaponFired, hero.Pos, def));
        s.DrawTick = world.Tick;
        s.MeltTick = -1;
        s.Rate = Pace(hero);
        s.Time = -Draw;
        s.Wind = Draw;
        (s.Forging, s.Spent, s.Next, s.Step, s.Cut, s.Slot, s.Lunge) = (true, true, false, 0, 0, i, 0f);
        s.Dir = Aim(world, hero, stats, 1).Dir;
        hero.Facing = s.Dir;
        hero.CastAnimSpell = def;
        hero.Anim.Play(ClipKind.Attack, loop: false);
    }

    // 정신 통일은 시전처럼 맺기와 휘두르기도 빠르게 한다
    private static float Pace(Hero hero) => 1f / Math.Clamp(1f - hero.Stats[StatKey.CastTimePct], .1f, 1f);

    private static float Forming(World world, in StrikeState s) => (world.Tick - s.DrawTick) * World.Dt * s.Rate - Draw;

    /// <summary>검이 다 맺혔나. 맺다가 대시로 끊어도 얼음은 마저 자란다.</summary>
    private static bool Formed(World world, in StrikeState s) => !s.Forging && Forming(world, s) >= -1e-4f;

    /// <summary>제자리에서 검을 맺는 한 틱. 그 사이에 움직인 적을 따라 몸을 돌린다.</summary>
    private static void Forge(World world, Hero hero, in WeaponStats stats)
    {
        ref var s = ref hero.Strike;
        s.Time = MathF.Min(0f, Forming(world, s));
        var dir = Aim(world, hero, stats, 1).Dir;
        var off = MathF.IEEERemainder(MathF.Atan2(dir.Y, dir.X) - MathF.Atan2(s.Dir.Y, s.Dir.X), MathF.Tau);
        s.Dir = MathF.Abs(off) <= Track * World.Dt ? dir : Vector2.Transform(s.Dir, Matrix3x2.CreateRotation(MathF.CopySign(Track * World.Dt, off)));
        hero.Facing = s.Dir;
        if (s.Time >= -1e-4f) Settle(hero);
    }

    // 맺는 자세를 끝낸다
    private static void Settle(Hero hero)
    {
        hero.Strike.Forging = false;
        if (hero.Anim.Clip == ClipKind.Attack) hero.Anim.Done = true;
    }

    private static void Begin(World world, Hero hero, int i, ref WeaponSlot slot, in WeaponStats stats)
    {
        ref var s = ref hero.Strike;
        // 빨리 이어 베면 앞서 놓은 검기의 남은 길을 한 번에 마저 친다
        if (s.WaveTime >= 0f) Wave(world, hero, i, slot.Def!, stats, WaveOf(s.WaveStep).Life);
        slot.Pattern.Counter++;
        slot.Pattern.Timer = Grace;
        s.Step = slot.Pattern.Counter;
        // 두 번째는 왼쪽에 남은 검으로 벤다. 늦게 이어 벌써 되돌려 들었으면 되돌린 만큼 도로 넘긴 다음에 벤다
        ref readonly var one = ref Of(1);
        s.Wind = s.Step == 2 ? Carry * (s.Cut == 1 ? Math.Clamp((s.Time - World.Dt * s.Rate - one.Chain) / (one.Length - one.Chain), 0f, 1f) : 1f) : 0f;
        s.Cut = s.Step;
        s.Slot = i;
        s.Rate = Pace(hero);
        s.Time = -s.Wind;
        if (s.Wind >= Late)
            world.Presentation.Cue(new CueEvent(world.Tick, CueKind.StrikeCarry, hero.Pos, slot.Def));
        s.Next = false;
        s.StartTick = world.Tick;
        s.WaveTime = -1f;
        hero.StrikeHits.Clear();
        hero.StrikeBursts.Clear();
        (s.Dir, s.Lunge) = Aim(world, hero, stats, s.Step);
        hero.Facing = s.Dir;
        hero.CastAnimSpell = slot.Def;
        hero.Anim.Play(ClipKind.Attack, loop: false);
    }

    /// <summary>겨눌 쪽과 내디딜 거리: 잡은 대상이 닿는 곳에 있으면 그 적, 아니면 가장 가까운 닿는 적, 없으면 누르고 있는 이동 방향, 그다음 잡은 대상이 있는 쪽.</summary>
    private static (Vector2 Dir, float Lunge) Aim(World world, Hero hero, in WeaponStats stats, int step)
    {
        var lunge = Of(step).Lunge;
        var reach = Reach(stats, step) + lunge + WaveOf(step).Run;
        world.Enemies.TryGet(hero.TargetId, out var target);
        if (target is not null && !target.IsTargetable) target = null;
        var best = target is not null && Ground(target.Pos - hero.Pos) <= reach + target.Radius ? target : null;
        if (best is null)
        {
            var near = float.PositiveInfinity;
            var buf = world.Combat.Query;
            var n = Math.Min(world.Spatial.Query(hero.Pos, reach + Projectiles.ProjectilesSystem.MaxEnemyRadius, buf), buf.Length);
            for (var k = 0; k < n; k++)
            {
                var e = world.Enemies[buf[k]];
                if (!e.IsTargetable || !e.IsAlive) continue;
                var d = Ground(e.Pos - hero.Pos) - e.Radius;
                if (d > reach || d >= near || !Clear(world, hero.Pos, e.Pos)) continue;
                near = d;
                best = e;
            }
        }
        if (best is not null)
        {
            // 적 몸 안으로 파고들지 않을 만큼만 내딛는다
            var gap = Vector2.Distance(best.Pos, hero.Pos) - best.Radius - hero.Radius - 10f;
            return (FirePatterns.Dir(hero.Pos, best.Pos, hero.Facing), Math.Clamp(gap, 0f, lunge));
        }
        var move = world.Command.Move;
        if (move.LengthSquared() > 1e-6f) return (Vector2.Normalize(move), lunge);
        return (target is null ? MathX.NormalizeOr(hero.Facing, Vector2.UnitY) : FirePatterns.Dir(hero.Pos, target.Pos, hero.Facing), lunge);
    }

    /// <summary>이번 틱에 내디딜 거리(px). 이동 단계가 무기 단계보다 앞이라 다음 한 틱 몫을 미리 낸다.</summary>
    internal static float Step(Hero hero)
    {
        ref readonly var s = ref hero.Strike;
        return s.Step == 0 ? 0f : s.Lunge * (Gone(s.Cut, s.Time + World.Dt * s.Rate) - Gone(s.Cut, s.Time));
    }

    /// <summary>그때까지 나아간 몫(0~1).</summary>
    /// <param name="cut">베는 모양(<see cref="StrikeState.Cut"/>).</param>
    public static float Gone(int cut, float time)
    {
        ref readonly var w = ref Of(cut);
        var u = Math.Clamp((time - w.LungeFrom) / (w.LungeTo - w.LungeFrom), 0f, 1f);
        return u * u * (3f - 2f * u);
    }

    /// <summary>그때 칼날이 가리키는 바닥 각도(도, 바라보는 쪽에서 오른쪽이 +). 베기 앞뒤는 처음과 끝 각도다.</summary>
    /// <param name="cut">베는 모양(<see cref="StrikeState.Cut"/>).</param>
    public static float Angle(int cut, float time)
    {
        var arc = Arcs[Math.Clamp(cut, 1, Swings) - 1];
        if (time <= arc[0].Time) return arc[0].Angle;
        for (var i = 1; i < arc.Length; i++)
            if (time < arc[i].Time) return float.Lerp(arc[i - 1].Angle, arc[i].Angle, (time - arc[i - 1].Time) / (arc[i].Time - arc[i - 1].Time));
        return arc[^1].Angle;
    }

    private static void Advance(World world, Hero hero, int i, WeaponDef def, in WeaponStats stats)
    {
        ref var s = ref hero.Strike;
        ref readonly var w = ref Of(s.Cut);
        var before = s.Time;
        s.Time += World.Dt * s.Rate;
        // swings.py 에서 앞발을 디디는 때. 제자리에서 짧게 베어도 세 번째 발구르기는 남는다.
        var plant = s.Step switch { 1 => .28f, 2 => .25f, _ => .24f };
        if (before < plant && s.Time >= plant && (s.Step == Swings || s.Lunge >= w.Lunge * .25f))
            world.Presentation.Cue(new CueEvent(world.Tick, CueKind.StrikeStep, hero.Pos, def, Pattern: s.Step == Swings ? "heavy" : null));
        // 베기 전에 구르면 타수를 돌려받는다. 그때는 칼바람도 내지 않는다.
        if (before <= w.HitFrom && s.Time > w.HitFrom)
            world.Presentation.Cue(new CueEvent(world.Tick, CueKind.StrikeSwing, hero.Pos, def, Pattern: s.Step switch { 2 => "return", Swings => "heavy", _ => null }));
        ref readonly var gust = ref WaveOf(s.Cut);
        if (before < gust.Cue && s.Time >= gust.Cue)
        {
            (s.WaveTime, s.WaveStep, s.WaveFrom, s.WaveDir) = (0f, s.Step, hero.Pos, s.Dir);
            var at = s.WaveFrom + Along(s.WaveDir) * (Reach(stats, s.Step) + gust.Run * .5f);
            world.Presentation.Cue(new CueEvent(world.Tick, CueKind.StrikeWave, at, def, Pattern: s.Step == Swings ? "heavy" : null));
        }
        if (s.Time <= w.HitFrom || before >= w.HitTo) return;
        Cut(world, hero, i, def, stats, Angle(s.Cut, before), Angle(s.Cut, s.Time));
    }

    /// <summary>이번 틱에 칼이 쓸고 간 부채꼴 안의 적을 한 번씩 벤다.</summary>
    private static void Cut(World world, Hero hero, int i, WeaponDef def, in WeaponStats stats, float from, float to)
    {
        ref var s = ref hero.Strike;
        ref readonly var w = ref Of(s.Step);
        var reach = Reach(stats, s.Step);
        var (a, b) = (float.DegreesToRadians(from), float.DegreesToRadians(to));
        var (lo, hi) = a < b ? (a, b) : (b, a);
        var front = MathF.Atan2(s.Dir.Y * 2f, s.Dir.X);
        var buf = world.Combat.Query;
        var n = Math.Min(world.Spatial.Query(hero.Pos, reach + Projectiles.ProjectilesSystem.MaxEnemyRadius, buf), buf.Length);
        for (var k = 0; k < n; k++)
        {
            var e = world.Enemies[buf[k]];
            if (!e.IsTargetable || !e.IsAlive || hero.StrikeHits.Contains(e.Id)) continue;
            var d = e.Pos - hero.Pos;
            var dist = Ground(d);
            if (dist > reach + e.Radius) continue;
            var slack = MathF.Asin(MathF.Min(1f, (e.Radius + 6f) / MathF.Max(1f, dist)));
            if (!Between(MathF.Atan2(d.Y * 2f, d.X) - front, lo - slack, hi + slack) || !Clear(world, hero.Pos, e.Pos)) continue;
            var dir = FirePatterns.Dir(hero.Pos, e.Pos, s.Dir);
            // 언 적을 치면 몸을 감싼 얼음이 터진다. 이 타격으로 새로 얼거나 느려지는 것은 다음 타부터다(피해는 이 뒤 단계에서 들어간다).
            var blast = Contact(world, hero, def, e, s.Step);
            world.Damage.ToEnemy(e.Id, stats.Damage * w.DamageMul, stats.DamagePct, stats.CritChance, (sbyte)i, dir, stats.Knockback * w.DamageMul, Blow(s.Step));
            if (blast > 0f) Burst(world, hero, i, def, stats, e, w.DamageMul, blast);
        }
    }

    /// <summary>검기가 <paramref name="dt"/> 초 나아가며 초승달에 걸린 적을 한 번씩 친다. 칼에 이미 베인 적은 치지 않는다. 언 적과 느려진 적은 여기서도 터진다.</summary>
    private static void Wave(World world, Hero hero, int i, WeaponDef def, in WeaponStats stats, float dt)
    {
        ref var s = ref hero.Strike;
        ref readonly var g = ref WaveOf(s.WaveStep);
        var back = g.Travel(s.WaveTime);
        s.WaveTime += dt;
        var gone = g.Travel(s.WaveTime);
        var reach = Reach(stats, s.WaveStep);
        var center = s.WaveFrom + Along(s.WaveDir) * gone;
        var front = MathF.Atan2(s.WaveDir.Y * 2f, s.WaveDir.X);
        var spread = float.DegreesToRadians(g.Spread);
        var buf = world.Combat.Query;
        var n = Math.Min(world.Spatial.Query(center, reach + Projectiles.ProjectilesSystem.MaxEnemyRadius, buf), buf.Length);
        for (var k = 0; k < n; k++)
        {
            var e = world.Enemies[buf[k]];
            if (!e.IsTargetable || !e.IsAlive || hero.StrikeHits.Contains(e.Id)) continue;
            var d = e.Pos - center;
            var dist = Ground(d);
            if (dist > reach + e.Radius || dist < reach - g.Band - (gone - back) - e.Radius) continue;
            var slack = MathF.Asin(MathF.Min(1f, e.Radius / MathF.Max(1f, dist)));
            if (!Between(MathF.Atan2(d.Y * 2f, d.X) - front, -spread - slack, spread + slack) || !Clear(world, s.WaveFrom, e.Pos)) continue;
            var blast = Contact(world, hero, def, e, s.WaveStep);
            world.Damage.ToEnemy(e.Id, stats.Damage * g.DamageMul, stats.DamagePct, stats.CritChance, (sbyte)i, s.WaveDir, stats.Knockback * g.DamageMul, Blow(s.WaveStep));
            if (blast > 0f) Burst(world, hero, i, def, stats, e, g.DamageMul, blast);
        }
        if (s.WaveTime >= g.Life) s.WaveTime = -1f;
    }

    // 세 번째 타는 무거운 한 방이다.
    private static DamageFlags Blow(int step) => step == Swings ? DamageFlags.Blade | DamageFlags.Heavy : DamageFlags.Blade;

    // 칼과 검기를 합쳐 첫 접촉에만 타격음을 낸다. 얼음이 터지면 그 소리로 대신한다.
    private static float Contact(World world, Hero hero, WeaponDef def, Enemy e, int step)
    {
        hero.StrikeHits.Add(e.Id);
        var blast = Blast(e, step);
        if (hero.StrikeHits.Count == 1 && blast == 0f)
            world.Presentation.Cue(new CueEvent(world.Tick, CueKind.StrikeHit, e.Pos, def));
        return blast;
    }

    /// <summary>
    /// 언 적이 터져 둘레 <see cref="WeaponStats.BurstRadius"/> 안의 적(그 적도)에게 냉기 피해. <paramref name="blast"/> 는 <see cref="Blast"/> 가 정한 세기다.
    /// 여럿이 함께 터져도 한 적은 한 번 휘두를 때 한 번만 맞는다. 약한 폭발을 먼저 맞았으면 뒤이은 센 폭발에서 모자란 만큼만 더 맞는다.
    /// 터진 뒤에도 얼음은 남아, 얼려 두고 몰아치면 타마다 터진다. 폭발은 냉기를 쌓지 않는다(<see cref="DamageFlags.Splash"/>).
    /// </summary>
    private static void Burst(World world, Hero hero, int i, WeaponDef def, in WeaponStats stats, Enemy from, float mul, float blast)
    {
        ref var s = ref hero.Strike;
        var radius = stats.BurstRadius * (blast < 1f ? ChilledRadius : 1f);
        var buf = world.Combat.BurstQuery;
        var n = Math.Min(world.Spatial.Query(from.Pos, radius + Projectiles.ProjectilesSystem.MaxEnemyRadius, buf), buf.Length);
        for (var k = 0; k < n; k++)
        {
            var e = world.Enemies[buf[k]];
            if (!e.IsTargetable || !e.IsAlive || Ground(e.Pos - from.Pos) > radius + e.Radius) continue;
            var got = hero.StrikeBursts.GetValueOrDefault(e.Id);
            if (got >= blast) continue;
            hero.StrikeBursts[e.Id] = blast;
            world.Damage.Add(new DamageRequest(e.Id, EntityId.None, Faction.Hero, stats.BurstDamage * mul * (blast - got), stats.DamagePct, stats.CritChance, (sbyte)i,
                                               FirePatterns.Dir(from.Pos, e.Pos, s.Dir), e.Id == from.Id ? 0f : stats.Knockback, DamageFlags.Splash));
        }
        // 몸이 큰 적은 얼음이 몸 안에 묻히지 않게 그만큼 크게 그린다(판정은 그대로)
        if (def.Effect is { } fx) CombatFx.Effect(world, from.Radius > BodyRadius ? fx with { Scale = MathF.Min(2.5f, from.Radius / BodyRadius) } : fx, from.Pos, radius, s.Dir);
        if (s.BurstTick != world.Tick)
            world.Presentation.Cue(new CueEvent(world.Tick, CueKind.StrikeBurst, from.Pos, def, Pattern: blast < 1f ? "chilled" : null));
        s.BurstTick = world.Tick;
    }

    /// <summary>박자를 어긋나게 눌러 스킬이 깨진다. 베던 동작도 그 자리에서 끊기고, 시작한 타까지는 쓴 것으로 친다.</summary>
    private static void Break(World world, Hero hero, ref WeaponSlot slot, in WeaponStats stats)
    {
        ref var s = ref hero.Strike;
        if (s.Forging) Settle(hero);
        End(hero);
        s.Cut = 0;
        Close(world, hero, ref slot, stats, hasty: true);
    }

    /// <summary>검을 거두고 쓴 횟수만큼 쿨다운을 돌린다.</summary>
    private static void Close(World world, Hero hero, ref WeaponSlot slot, in WeaponStats stats, bool hasty = false)
    {
        slot.Cooldown = stats.HasCooldown ? stats.Cooldown * Math.Min(Swings, slot.Pattern.Counter) / Swings : 0f;
        slot.Pattern.Active = false;
        slot.Pattern.Timer = 0f;
        slot.Pattern.Counter = 0;
        hero.Strike.Next = false;
        Melt(world, hero, slot.Def!, hasty);
    }

    private static void Melt(World world, Hero hero, WeaponDef def, bool hasty = false)
    {
        hero.Strike.MeltTick = world.Tick;
        world.Presentation.Cue(new CueEvent(world.Tick, CueKind.StrikeMelt, hero.Pos, def, Pattern: hasty ? "hasty" : null));
    }

    /// <summary>휘두르는 동작만 끝낸다. 검은 그대로 들고, 상체는 검을 마저 되돌린다(<see cref="StrikeState.Cut"/>).</summary>
    internal static void End(Hero hero)
    {
        if (hero.Strike.Step == 0) return;
        hero.Strike.Step = 0;
        if (hero.Anim.Clip == ClipKind.Attack) hero.Anim.Done = true;
    }

    /// <summary>
    /// 대시가 휘두르기를 끊는다. 아직 베지 않았으면 그 한 번은 쓰지 않은 것으로 돌린다(시전을 끊을 때 쿨을 되돌리는 것과 같은 규칙).
    /// 검을 맺다가 끊으면 자세만 풀리고 얼음은 마저 자란다.
    /// </summary>
    internal static void Cancel(Hero hero)
    {
        ref var s = ref hero.Strike;
        var landed = s.Time > Of(s.Cut).HitFrom;
        s.Cut = 0;
        if (s.Forging)
        {
            s.Next = false;
            Settle(hero);
        }
        if (s.Step == 0) return;
        ref var slot = ref hero.Weapons[s.Slot];
        if (!landed && slot.Pattern.Active && slot.Pattern.Counter > 0 && --slot.Pattern.Counter == 0) slot.Pattern.Timer = Window(slot.Def!);
        s.Next = false;
        End(hero);
    }

    /// <summary>주문을 버리거나 쓰러지면 검도 사라진다.</summary>
    internal static void Drop(World world, Hero hero)
    {
        End(hero);
        (hero.Strike.Forging, hero.Strike.Cut) = (false, 0);
        hero.Strike.WaveTime = -1f;
        if (HeldSlot(hero) is >= 0 and var i)
        {
            hero.Weapons[i].Pattern = default;
            Melt(world, hero, hero.Weapons[i].Def!);
        }
        hero.Strike.Next = false;
    }

    /// <summary>검이 다 맺힌 뒤 첫 타를 기다리는 시간(초).</summary>
    public static float Window(WeaponDef def) => def.Base.GetValueOrDefault("window", 3f);

    /// <summary>바닥 거리(가로 px). 화면 세로는 반으로 눌려 있다.</summary>
    private static float Ground(Vector2 d) => MathF.Sqrt(d.X * d.X + d.Y * d.Y * 4f);

    private static bool Clear(World world, Vector2 from, Vector2 to) => world.Nav is not { } nav || nav.ProjectileLineClear(from, to);

    private static bool Between(float angle, float lo, float hi)
    {
        angle -= MathF.Tau * MathF.Floor((angle - lo) / MathF.Tau);
        return angle <= hi;
    }
}

/// <summary>프리징 스트라이크: 검을 맺는 것만 하고, 휘두르기와 쿨다운은 <see cref="HeroStrike"/> 가 맡는다.</summary>
public sealed class StrikePattern : IFirePattern
{
    public const string Name = "strike";
    public string Id => Name;
    public IReadOnlyList<string> LevelKeys { get; } = ["damage", "burst_damage", "cooldown"];
    public IReadOnlyList<string> NullableKeys { get; } = [];
    public string? CountKey => null;
    public IReadOnlyList<string> DurationKeys { get; } = [];
    public bool HoldsCooldownWhileActive => true;
    public float ActiveRatio(World world, int slotIndex, in WeaponSlot slot, in WeaponStats stats) => FirePatterns.TimerRatio(slot, slot.Pattern.Counter > 0 ? HeroStrike.Grace : HeroStrike.Window(slot.Def!));

    public bool Fire(World world, int slotIndex, ref WeaponSlot slot, in WeaponStats stats)
    {
        slot.Pattern.Active = true;
        slot.Pattern.Counter = 0;
        slot.Pattern.Timer = HeroStrike.Window(slot.Def!);
        slot.Cooldown = 0f;
        return true;
    }
}
