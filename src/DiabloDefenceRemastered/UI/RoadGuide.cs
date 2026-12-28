using DiabloDefenceRemastered.Core.Sim.Heroes;
using DiabloDefenceRemastered.Rendering;

namespace DiabloDefenceRemastered.UI;

/// <summary>
/// 길 스테이지의 조작 안내. 키 그림과 짧은 한 줄을 한 번에 하나만 띄우고, 그 동작을 하면 사라져 다시 나오지 않는다.
/// 길에서 대시를 연습할 시간을 주고, 아직 해 보지 않았다면 첫 근접 공격 때 다시 알려 준다.
/// </summary>
public sealed class RoadGuide
{
    private enum Step { None, Walk, Run, Dash, Cast, Evade, Mana, Heal }
    private readonly record struct Hint(string Key, string Action, bool Hold = false, RectF? Slot = null);

    /// <summary>나타나고 사라지는 시간(틱).</summary>
    internal const int FadeTicks = 14;
    /// <summary>걷기를 익혔다고 보는 거리(px), 달리기 시간(틱), 주문 횟수.</summary>
    private const float Walked = 90f;
    private const int Ran = 24, Casts = 3;
    private const int PracticeTicks = 5 * World.TicksPerSecond, EvadeTicks = 2 * World.TicksPerSecond;

    private readonly HashSet<Step> _done = [];
    private Step _step;
    private Hint _hint;
    private int _shown, _age;
    private float _walked;
    private int _ran, _casts;
    private bool _casting;

    public void Tick(World world)
    {
        if (world.Road is not { } road) return;
        var hero = world.Hero;
        _walked += Vector2.Distance(hero.Pos, hero.PrevPos);
        if (_walked >= Walked) _done.Add(Step.Walk);
        if (hero.Sprinting && ++_ran >= Ran) _done.Add(Step.Run);
        if (_step != Step.None) _age++;
        if (_step is Step.Run or Step.Dash && _age >= PracticeTicks) _done.Add(_step);
        if (hero.SpellCast > 0f && !_casting && ++_casts >= Casts) _done.Add(Step.Cast);
        _casting = hero.SpellCast > 0f;
        if (hero.DashTime > 0f)
        {
            _done.Add(Step.Dash);
            _done.Add(Step.Evade);
        }
        if (hero.ManaHeal.Active) _done.Add(Step.Mana);
        if (hero.Heal.Active) _done.Add(Step.Heal);

        var next = hero.Dead || world.Outcome != RunOutcome.Running ? Step.None : Pick(world, road);
        if (next == _step)
        {
            if (_step != Step.None) _shown = Math.Min(_shown + 1, FadeTicks);
            return;
        }
        // 첫 공격 때는 이전 안내가 사라지기를 기다리지 않는다.
        if (_shown > 0 && next != Step.Evade) _shown--;
        else (_step, _hint, _shown, _age) = (next, Words(next, hero), next == Step.Evade ? FadeTicks : 0, 0);
    }

    private Step Pick(World world, Core.Sim.Road.RoadState road)
    {
        var hero = world.Hero;
        var fight = road.Fighting;
        var ready = world.Defs.Rules.Hero?.Blink is { } blink && hero.Stamina + HeroBlink.Eps >= HeroBlink.Cost(hero, blink);
        if (fight is not null && road.SlowedTick >= 0 && world.Tick - road.SlowedTick < EvadeTicks &&
            ready && !_done.Contains(Step.Evade)) return Step.Evade;
        if (hero.Potions > 0 && hero.Hp < hero.MaxHp * .6f && !_done.Contains(Step.Heal)) return Step.Heal;
        if (hero.ManaPotions > 0 && hero.Mana < hero.Stats[StatKey.MaxMana] * .4f && !_done.Contains(Step.Mana)) return Step.Mana;
        if (fight is not null) return world.Tick - fight.ShutTick > 40 && !_done.Contains(Step.Cast) ? Step.Cast : Step.None;
        if (!_done.Contains(Step.Walk)) return Step.Walk;
        if (!_done.Contains(Step.Run)) return Step.Run;
        return ready && !_done.Contains(Step.Dash) && road.SlowedTick < 0 ? Step.Dash : Step.None;
    }

    private static Hint Words(Step step, Hero hero) => step switch
    {
        Step.Walk => new("방향키", "이동"),
        Step.Run => new("Shift", "달리기", Hold: true),
        Step.Dash => new("Space", "대시"),
        Step.Cast => new("Q", hero.Weapons[0].Def?.Name ?? "주문", Hold: true,
            Slot: Hud.ActiveBox(0, Math.Clamp(hero.WeaponSlotsOpen, 1, WeaponSlots.ActiveSlots))),
        Step.Evade => new("Space", "대시로 피하기"),
        Step.Mana => new("S", "마나 물약 마시기", Slot: Hud.ManaPotionBox),
        Step.Heal => new("A", "체력 물약 마시기", Slot: Hud.PotionBox),
        _ => default,
    };

    public void Draw(UiCanvas c, AppServices app)
    {
        if (_step == Step.None || _shown == 0) return;
        DrawHint(c, app, _hint, _shown, _step, _age);
    }

    internal static void DrawAltar(UiCanvas c, AppServices app, float shown) =>
        DrawHint(c, app, new Hint("F", "어둠 파편을 바쳐 영구히 강해지기"), shown, Step.None, 0);

    private static void DrawHint(UiCanvas c, AppServices app, Hint hint, float shown, Step step, int age)
    {
        const float KeyHeight = 31, Gap = 11, HoldSize = 13;
        const string Hold = "길게 누르기";
        var t = shown / FadeTicks;
        var alpha = t * t * (3f - 2f * t);
        var urgent = step == Step.Evade;
        var keyWidth = Width(hint.Key);
        var direction = step == Step.Dash ? Width("방향키") + 22 : 0;
        var hold = hint.Hold ? c.MeasureText(Hold, HoldSize).X + Gap : 0;
        var actionWidth = c.MeasureText(hint.Action, 18).X;
        var half = (direction + keyWidth + Gap + hold + actionWidth) / 2;
        var anchor = step == Step.None ? new Vector2(Theme.Width / 2, 402)
            : RoadHintLayout.Center(new Vector2(Theme.Width / 2, Hud.ActiveTop), hint.Slot, half, step is Step.Heal or Step.Mana);
        var center = anchor.X;
        var y = anchor.Y;
        var x = center - half;

        // 글자 뒤만 그늘지게 하고 양끝은 경험치 막대의 황동 장식으로 닫는다.
        if (app.Render is GameRenderContext render)
        {
            var light = render.Primitives.Light;
            var src = new RectI(0, 0, light.Width, light.Height);
            for (var side = -1; side <= 1; side += 2)
            {
                var offset = side * half * .5f;
                c.Texture(light, src, new RectF(x + offset - 68, y - 43, center + half + offset + 68, y + 43), Theme.Black, .94f * alpha);
            }
            if (urgent)
            {
                var glow = .30f + .32f * MathF.Exp(-age * .12f);
                c.Texture(light, src, new RectF(x - 28, y - 35, x + keyWidth + 28, y + 35), Theme.WeaponBand, glow * alpha);
            }
        }
        Hud.DrawWings(c, app, x - 5, center + half + 5, y, alpha);
        if (direction > 0)
        {
            Key("방향키", direction - 22);
            Ink("+", x + direction - 11, 16, Theme.Brass);
            x += direction;
        }
        Key(hint.Key, keyWidth);
        x += keyWidth + Gap;
        if (hint.Hold) Ink(Hold, x + (hold - Gap) / 2, HoldSize, Theme.Brass);
        Ink(hint.Action, x + hold + actionWidth / 2, 18, urgent ? Theme.Focus : Theme.Text);

        float Width(string key) => MathF.Max(KeyHeight, c.MeasureText(key, 15).X + 19);

        void Key(string key, float width)
        {
            var box = new RectF(x, y - KeyHeight / 2, x + width, y + KeyHeight / 2);
            UiRelief.Panel(c, box, alpha);
            Ink(key, box.Center.X, 15, Theme.Focus);
        }

        void Ink(string label, float cx, float size, Rgb color)
        {
            var pos = new Vector2(cx, y - 1.5f) - c.MeasureText(label, size) / 2;
            c.Text(label, pos + Vector2.One, size, Theme.Black, alpha);
            c.Text(label, pos, size, color, alpha);
        }
    }
}
