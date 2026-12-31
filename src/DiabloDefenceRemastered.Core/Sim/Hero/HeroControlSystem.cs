namespace DiabloDefenceRemastered.Core.Sim.Heroes;

/// <summary>
/// 단계 3 HeroControl (WP3, 설계서 3.5): 능력치 다시 계산(바뀌었으면) → 레벨업 밀어내기(창이 닫힌 다음 틱) → 재생·시간 효과·물약 마시기(<c>Drink</c>)·서서히 회복 →
/// 명령의 이동 벡터 → <c>Hero.Intent</c>·<c>MoveSpeed</c>(무리 끈적임)·바라보는 방향 → 그림 클립(걷기·서기, 시전은 무기가 시작). 위치 적분은 WP2 <c>Locomotion</c>.
/// 물약 뒤에 회피를 우선 처리한다. 달리기는 이동이 가능한 동안만 적용한다.
/// </summary>
public sealed class HeroControlSystem : ISimSystem
{
    public void Tick(World world)
    {
        var hero = world.Hero;
        var state = world.Combat;
        if (state.StatsDirty) HeroStats.Recompute(world);

        if (state.PushPending)
        {
            state.PushPending = false;
            Push(world);
        }

        if (world.TimedEffectsRun && state.SurgeTicks > 0 && --state.SurgeTicks == 0) state.SurgePct = 0f;

        if (hero.Dead)
        {
            hero.Intent = MoveIntent.Hold;
            hero.DashTime = 0f;
            hero.Sprinting = false;
            Weapons.HeroStrike.Drop(world, hero);
            Animate(world, hero, ClipKind.Die, loop: false);
            return;
        }

        Haul(world, hero);
        var regen = hero.Stats[StatKey.Regen];
        if (regen > 0f && hero.Hp < hero.MaxHp && !world.CombatOver) world.ApplyHealing(MathF.Min(hero.MaxHp, hero.Hp + regen * World.Dt));
        // v0.9.1 물약 칸(6.19): 마시기는 이 틱부터 회복 — 서서히 회복은 단계와 상관없이 판 틱마다(시간 효과 시계가 아님)
        if ((world.Command.Buttons & CommandButtons.Drink) != 0 && world.Outcome == RunOutcome.Running) HeroPotions.Drink(world);
        if ((world.Command.Buttons & CommandButtons.DrinkMana) != 0 && world.Outcome == RunOutcome.Running) HeroPotions.DrinkMana(world);
        if ((world.Command.Buttons & CommandButtons.DrinkRejuv) != 0 && world.Outcome == RunOutcome.Running) HeroPotions.DrinkRejuv(world);
        HeroPotions.StepHeal(world);

        var crowd = world.Defs.Rules.Hero?.CrowdSlow;
        var slow = crowd is not null && hero.TouchingCount >= crowd.Touching ? crowd.Mul : 1f;
        if (hero.ChillTime > 0f && world.Defs.Rules.Hero?.Chill is { } chill) slow *= chill.MoveMul;   // 냉기 둔화(기획 9.3) — 붐빔 둔화와 곱
        // 붙잡기는 다른 둔화와 곱하지 않는다. 대시로 빠져나갈 수 있다.
        if (hero.GrabTime > 0f) slow = MathF.Min(slow, .6f);
        hero.MoveSpeed = HeroStats.MoveSpeed(hero) * slow;
        if (hero.ChannelSlot >= 0) hero.MoveSpeed *= hero.ChannelMoveMul;   // 채널 주문 중(2026-12-02 인페르노) — 천천히 걸으며 쏜다
        if (HeroBlink.Step(world))
        {
            Animate(world, hero, ClipKind.Dash, loop: false);
            return;
        }

        // 키 주문 시전 중(2026-11-15 사용자 결정 "시전 중 제자리"): 이동 입력 무시, 대상 쪽을 보고 그 주문의 시전 그림 —
        // 짧은 시전은 그림을 시전 시간 안에 끝나게 빨리, 긴(센) 주문은 원래 속도로 다 보여 준다
        if (hero.SpellCast > 0f && hero.SpellCastSlot >= 0 && hero.Weapons[hero.SpellCastSlot].Def is { } spell)
        {
            hero.Intent = MoveIntent.Hold;
            if (world.Enemies.TryGet(hero.TargetId, out var target) && Vector2.DistanceSquared(target.Pos, hero.Pos) > 1f)
                hero.Facing = Vector2.Normalize(target.Pos - hero.Pos);
            Animate(world, hero, spell.CastClip, loop: false, fitSeconds: hero.SpellCastTotal);
            return;
        }

        // 얼음 검을 휘두르는 중(2026-12-27 프리징 스트라이크): 이동 입력 대신 벤 쪽으로 몸을 실어 내딛는다
        if (Weapons.HeroStrike.Swinging(hero) && world.Outcome == RunOutcome.Running)
        {
            var step = Weapons.HeroStrike.Step(hero);
            hero.Facing = hero.Strike.Dir;
            hero.MoveSpeed = step / World.Dt;
            hero.Intent = step > 1e-4f ? MoveIntent.Heading(hero.Strike.Dir) : MoveIntent.Hold;
            Animate(world, hero, ClipKind.Attack, loop: false);
            return;
        }

        var move = world.Outcome == RunOutcome.Running ? world.Command.Move : Vector2.Zero;
        var len = move.Length();
        // 채널 주문 중 서 있으면: 줄기 쪽을 보고 그 주문의 시전 그림을 되풀이(걸으면 아래 걷기 — 이동 방향이 곧 줄기 방향).
        // 이동 배율 0 이면(2026-12-03 사용자 "인페르노는 시전하는 동안 못 움직이게 — 천천히 걷는 것도 안 됨") 방향을 눌러도 걷지 않고 서서 줄기만 그쪽으로 돈다(FirePatterns 채널 조준)
        if (hero.ChannelSlot >= 0 && (len <= 1e-3f || hero.ChannelMoveMul <= 0f) && hero.Weapons[hero.ChannelSlot].Def is { } channel)
        {
            var angle = hero.Weapons[hero.ChannelSlot].Pattern.Angle;
            hero.Intent = MoveIntent.Hold;
            hero.Facing = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            Animate(world, hero, channel.CastClip, loop: true);
            return;
        }
        if (len > 1e-3f)
        {
            Weapons.HeroStrike.End(hero);
            var dir = move / len;
            if ((world.Command.Buttons & CommandButtons.Sprint) != 0 && !hero.Exhausted && hero.Stamina > 0f
                && hero.ChannelSlot < 0 && hero.KnockbackTime <= 0f && world.Defs.Rules.Hero?.Blink is { } rules)
            {
                hero.Sprinting = true;
                hero.MoveSpeed *= rules.SprintMultiplier;
            }
            var gait = hero.Sprinting ? ClipKind.Run : ClipKind.Walk;
            hero.Footwork = Art.HeroFootwork.Next(hero, gait, dir, world.Tick);
            hero.Facing = dir;
            var pace = MathF.Min(1f, len);
            if (world.Map?.Id == "isle" && world.Arena is { } grid)
                pace *= ShrineStairs.At(ShrineStairs.Floor(grid.Iso, hero.Pos)).Speed(dir);
            hero.Intent = MoveIntent.Heading(dir, pace);
            Animate(world, hero, gait, loop: true);
        }
        else
        {
            hero.Intent = MoveIntent.Hold;
            var casting = IsCastClip(hero.Anim.Clip) && !hero.Anim.Done;
            hero.Footwork = casting ? default : Art.HeroFootwork.Next(hero, ClipKind.Idle, hero.Facing, world.Tick);
            Animate(world, hero, casting ? hero.Anim.Clip : ClipKind.Idle, loop: !casting);
        }
    }

    /// <summary>갈고리에 끌려가는 동안 들어 두는 구르기 입력(초).</summary>
    private const float HaulBuffer = .15f;

    // 끌려가는 동안에는 물약 말고는 듣지 않는다. 끝나기 직전에 누른 구르기는 풀리는 틱에 나간다.
    private static void Haul(World world, Hero hero)
    {
        const CommandButtons drinks = CommandButtons.Drink | CommandButtons.DrinkMana | CommandButtons.DrinkRejuv;
        var command = world.Command;
        if (hero.HaulTime > 0f)
        {
            if ((command.Buttons & CommandButtons.Blink) != 0 && hero.HaulTime <= HaulBuffer + 1e-4f) hero.HaulDash = true;
            world.Command = command with { Move = Vector2.Zero, Buttons = command.Buttons & drinks };
            return;
        }
        if (!hero.HaulDash) return;
        hero.HaulDash = false;
        world.Command = command with { Buttons = command.Buttons | CommandButtons.Blink };
    }

    private static bool IsCastClip(ClipKind clip) => clip is ClipKind.CastFire or ClipKind.CastLightning or ClipKind.CastMagic or ClipKind.Attack;

    /// <summary>클립 고르기·진행. 고른 직업의 그림 묶음이 없으면(시험 월드) 클립 이름만 바꾼다.</summary>
    private static void Animate(World world, Hero hero, ClipKind clip, bool loop, float fitSeconds = 0f)
    {
        // 서서 채널을 시작하면 쏘는 순간의 한 번짜리 재생이 남아 있다. 되풀이로 바꾸지 않으면 겨누는 자세가 나오지 않는다
        if (hero.Anim.Clip != clip || loop && (hero.Anim.Done || !hero.Anim.Loop))
        {
            var (from, time) = (hero.Anim.Clip, hero.Anim.Time);
            hero.Anim.Play(clip, loop);
            if (clip is ClipKind.Walk or ClipKind.Run)
            {
                // 두 보행 클립의 발 교대 시점이 같다. Shift 전환에서 디딘 발을 유지한다(한 장의 시간이 서로 달라 장 번호로 옮긴다).
                // 서 있다가 나서면 앞에 둔 발이 이미 디디고 있는 장부터 걷는다.
                float Step(ClipKind c) => world.HeroClass?.Sprites is { IsBound: true } art ? art.Def.Clips.Get(c)?.FrameTime ?? art.Def.FrameTime : 0f;
                hero.Anim.Time = from switch
                {
                    ClipKind.Walk or ClipKind.Run => Step(from) > 0f ? time / Step(from) * Step(clip) : time,
                    ClipKind.Idle => (clip == ClipKind.Run ? Art.HeroBlend.RunFrom : Art.HeroBlend.WalkFrom) * Step(clip),
                    _ => 0f,
                };
            }
        }
        if (world.HeroClass?.Sprites is not { IsBound: true } setRef) return;
        var set = setRef.Def;
        if (set.Clips.Get(clip) is not { } def || !def.Sprite.IsBound) return;
        if (clip == ClipKind.Dash && world.Defs.Rules.Hero?.Blink is { } rules)
        {
            // 첫 틱은 0번 포즈. 감속·벽까지의 거리와 무관하게 대시 전체에 맞춘다.
            hero.Anim.Time = (1f - hero.DashTime / rules.Duration) * def.Sprite.Def.Frames * (def.FrameTime ?? set.FrameTime);
            return;
        }
        // 단계 시전 그림(2026-12-03 지팡이 주인공 — ClipDef.Phases): 시간 = 시전 시작부터 흐른 초(배율 1), 발사 = 시전 시간(SpellCastTotal),
        // 동작 끝 = 발사 + 마무리(Tail). 어느 프레임을 그릴지는 그리기가 같은 시간으로 ClipPhases.Frame 에 묻는다(캐스팅 속도는 시전 시간만 줄이면 그림이 따라감)
        if (def.Phases is { IsCast: true } phases && IsCastClip(clip))
        {
            var ft = def.FrameTime ?? set.FrameTime;
            hero.Anim.Rate = 1f;
            hero.Anim.Time += World.Dt;
            if (!loop && hero.Anim.Time >= MathF.Max(0f, hero.SpellCastTotal) + phases.Tail(ft)) hero.Anim.Done = true;
            return;
        }
        // 주인공 이동은 화면 단위 속도다. 같은 입력 세기에 방향별 등각 배율을 더하면 발 교대만 빨라진다.
        var rate = clip is ClipKind.Walk or ClipKind.Run && set.BaseSpeed > 0f
            ? hero.MoveSpeed * hero.Intent.SpeedMul / set.BaseSpeed : 1f;
        // 시전 그림을 fitSeconds 안에 끝냄(빨라지기만 — 원래보다 느리게 늘이지 않음)
        if (fitSeconds > 0f) rate = MathF.Max(1f, def.Sprite.Def.Frames * (def.FrameTime ?? set.FrameTime) / fitSeconds);
        hero.Anim.Rate = rate;
        hero.Anim.Advance(World.Dt, def.FrameTime ?? set.FrameTime, def.Sprite.Def.Frames);
    }

    /// <summary>레벨업 밀어내기(<c>level_up_push</c> — 선택 창이 닫힌 다음 틱, 반경 안 적을 거리만큼, 피해 0 — 기획 12.6).</summary>
    private static void Push(World world)
    {
        if (world.Defs.Rules.LevelUpPush is not { Radius: > 0f, Distance: > 0f } push || world.Spatial is null) return;
        var hero = world.Hero;
        // 공간 해시를 쓰지 않고 적 목록을 다 본다. 이 단계(HeroControl)는 SpatialRebuild 앞이라 해시가 지난 틱 것이고, 그 뒤 EndTick 이 적 목록을
        // 당겨 써(Compact) 칸의 번호가 어긋난다 — 다른 적을 밀거나 목록 밖 번호로 터졌다(RealSpawnGapTests seed 7, 레벨업 창이 닫힌 틱). 레벨업마다 한 번이라 싸다.
        var r2 = push.Radius * push.Radius;
        for (var i = 0; i < world.Enemies.Count; i++)
        {
            var e = world.Enemies[i];
            var d = e.Pos - hero.Pos;
            if (d.LengthSquared() > r2) continue;
            world.Damage.Push(e.Id, Faction.Hero, d.LengthSquared() > 1e-6f ? Vector2.Normalize(d) : new Vector2(0, 1), push.Distance);
        }
    }
}
