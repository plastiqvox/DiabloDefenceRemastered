using DiabloDefenceRemastered.Core.Nav;

namespace DiabloDefenceRemastered.Core.Sim.Heroes;

/// <summary>달리기와 회피 대시. 기존 저장·입력과 호환되도록 규칙과 숙련 키는 blink를 유지한다.</summary>
public static class HeroBlink
{
    public const float Eps = 1e-4f;

    public static float MaxStamina(World world) => world.Defs.Rules.Hero?.Blink is { } rules
        ? MathF.Max(rules.Cost, rules.Stamina + world.Hero.Stats[StatKey.BlinkCharges]) : 0f;

    public static float Cost(Hero hero, BlinkRulesDef rules) =>
        MathF.Max(1f, rules.Cost - hero.Stats[StatKey.DashCostDown]);

    public static float Regen(Hero hero, BlinkRulesDef rules) =>
        rules.Regen * MathF.Max(0.1f, 1f + hero.Stats[StatKey.BlinkRechargePct]);

    public static float Delay(Hero hero, BlinkRulesDef rules) =>
        MathF.Max(0f, rules.RegenDelay + hero.Stats[StatKey.BlinkCast]);

    public static void Fill(World world)
    {
        var hero = world.Hero;
        hero.Stamina = MaxStamina(world);
        hero.StaminaDelay = hero.DashTime = hero.DashDistance = hero.BlinkInvulnTime = 0f;
        hero.Exhausted = hero.Sprinting = false;
    }

    public static void OnMaxChanged(Hero hero, float oldMax, float newMax) =>
        hero.Stamina = Math.Clamp(hero.Stamina + MathF.Max(0f, newMax - oldMax), 0f, newMax);

    public static Vector2 Direction(Hero hero, Vector2 move) =>
        MathX.NormalizeOr(move, MathX.NormalizeOr(hero.Facing, Vector2.UnitY));

    public static float Distance(Hero hero, BlinkRulesDef rules) =>
        MathF.Max(rules.MinDistance, rules.Distance + hero.Stats[StatKey.BlinkDistance]);

    public static float InvulnTime(Hero hero, BlinkRulesDef rules) =>
        Math.Clamp(rules.Invuln + hero.Stats[StatKey.BlinkInvuln], 0f, MathF.Max(0f, rules.Duration - World.Dt));

    public static Vector2 Destination(World world, Vector2 from, Vector2 dir, BlinkRulesDef rules) =>
        world.Nav is { } nav ? PlacementResolver.Throw(nav, from, dir, Distance(world.Hero, rules), world.Hero.Radius) : from;

    // 충돌 해소 후 실제로 전진한 틱에만 달리기 비용을 내고, 소모와 회복은 한 틱에 겹치지 않는다.
    public static void FinishMovement(World world)
    {
        var hero = world.Hero;
        if (hero.Dead || world.Outcome != RunOutcome.Running || world.Defs.Rules.Hero?.Blink is not { } rules) return;
        if (hero.Sprinting && Vector2.Dot(hero.Pos - hero.PrevPos, hero.Intent.Dir) >= 0.01f)
        {
            Spend(hero, rules, rules.SprintDrain * World.Dt);
            return;
        }
        hero.Sprinting = false;
        if (hero.DashTime == rules.Duration) return;   // 대시 시작 틱에 대기 시간을 전부 부여했다.
        if (hero.StaminaDelay > Eps) hero.StaminaDelay = MathF.Max(0f, hero.StaminaDelay - World.Dt);
        else if (hero.DashTime <= 0f)
        {
            var max = MaxStamina(world);
            hero.Stamina = MathF.Min(max, hero.Stamina + Regen(hero, rules) * World.Dt);
            // Shift를 계속 눌러도 소진 직후 뛰기와 걷기가 매 틱 교대하지 않게 한다.
            if (hero.Stamina >= max * 0.2f) hero.Exhausted = false;
        }
    }

    public static int CastCost(float mana) => Math.Clamp((int)MathF.Round(mana * 0.2f), 3, 8);

    // 주문은 회피 한 번을 남기고 쓴다. 거절·환불할 때는 실제로 낸 양만 돌려준다.
    public static float SpendForCast(World world, float mana)
    {
        var hero = world.Hero;
        if (world.Defs.Rules.Hero?.Blink is not { } rules || hero.Stamina <= Cost(hero, rules)) return 0f;
        var paid = MathF.Min(CastCost(mana), hero.Stamina - Cost(hero, rules));
        Spend(hero, rules, paid);
        return paid;
    }

    private static void Spend(Hero hero, BlinkRulesDef rules, float cost)
    {
        hero.Stamina = MathF.Max(0f, hero.Stamina - cost);
        hero.StaminaDelay = Delay(hero, rules);
        if (hero.Stamina <= Eps) hero.Exhausted = true;
    }

    /// <summary>물약 뒤, 주문과 보행 앞에서 실행한다. 회피가 이동을 맡은 틱만 참이다.</summary>
    public static bool Step(World world)
    {
        var hero = world.Hero;
        hero.Sprinting = false;
        var pressed = (world.Command.Buttons & CommandButtons.Blink) != 0;
        if (world.Outcome != RunOutcome.Running || hero.Dead) return false;
        if (world.Defs.Rules.Hero?.Blink is not { } rules)
        {
            if (pressed) Denied(world);
            return false;
        }

        bool wasDashing = hero.DashTime > 0f;
        hero.DashTime = MathF.Max(0f, hero.DashTime - World.Dt);
        if (hero.DashTime < Eps || hero.KnockbackTime > 0f) hero.DashTime = 0f;

        if (wasDashing && hero.DashTime <= 0f && hero.KnockbackTime <= 0f)
        {
            hero.LandingTick = world.Tick;
            world.Presentation.Cue(new CueEvent(world.Tick, CueKind.DashLanded, hero.Pos, null));
        }

        if (pressed)
        {
            var dir = Direction(hero, world.Command.Move);
            var length = hero.DashTime > 0f || hero.Stamina + Eps < Cost(hero, rules)
                ? 0f : Vector2.Distance(hero.Pos, Destination(world, hero.Pos, dir, rules));
            if (length <= Eps || length + Eps < rules.MinDistance) Denied(world);
            else
            {
                Spend(hero, rules, Cost(hero, rules));
                hero.DashTime = rules.Duration;
                hero.GrabTime = 0f;
                hero.DashDistance = length;
                hero.BlinkDir = dir;
                hero.BlinkInvulnTime = InvulnTime(hero, rules);
                hero.KnockbackTime = 0f;
                hero.KnockbackVel = Vector2.Zero;
                Weapons.WeaponsSystem.CancelCast(hero);
                hero.CastAnimSpell = null;
                hero.LandingTick = hero.RecoilTick = -1;
                world.RunStats.Blinks++;
                world.Presentation.Cue(new CueEvent(world.Tick, CueKind.Blink, hero.Pos, null));
            }
        }

        if (hero.DashTime <= 0f) return false;
        // 남은 거리 = 전체 거리 × 남은 시간 비율². 첫 틱부터 전진하고 끝에서 감속한다.
        // 위치는 보행과 같은 Locomotion → Collision 경로에서 갱신해 보간과 벽 판정을 유지한다.
        var t = hero.DashTime / rules.Duration;
        var next = MathF.Max(0f, (hero.DashTime - World.Dt) / rules.Duration);
        var step = hero.DashDistance * (t * t - next * next);
        hero.Facing = hero.BlinkDir;
        hero.MoveSpeed = step / World.Dt;
        hero.Intent = MoveIntent.Heading(hero.BlinkDir);
        return true;
    }

    private static void Denied(World world)
    {
        world.Hero.BlinkDeniedTick = world.Tick;
        world.Presentation.Cue(new CueEvent(world.Tick, CueKind.BlinkDenied, world.Hero.Pos, null));
    }
}
