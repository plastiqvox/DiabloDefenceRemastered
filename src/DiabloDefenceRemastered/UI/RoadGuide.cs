using DiabloDefenceRemastered.Rendering;

namespace DiabloDefenceRemastered.UI;

/// <summary>
/// 길 스테이지의 조작 안내. 키 그림과 짧은 한 줄을 한 번에 하나만 띄우고, 그 동작을 하면 사라져 다시 나오지 않는다.
/// 걷기와 달리기는 길을 나설 때, 주문과 구르기는 첫 싸움에서, 물약은 지닌 채로 모자랄 때 알려 준다.
/// </summary>
public sealed class RoadGuide
{
    private enum Step { None, Walk, Run, Cast, Roll, Mana, Heal }

    /// <summary>나타나고 사라지는 시간(틱).</summary>
    private const int FadeTicks = 14;
    /// <summary>걷기를 익혔다고 보는 거리(px), 달리기를 익혔다고 보는 시간과 안내를 거두는 시간(틱), 주문을 익혔다고 보는 횟수.</summary>
    private const float Walked = 90f;
    private const int Ran = 24, RunShown = 60 * 9, Casts = 3;

    private readonly HashSet<Step> _done = [];
    private Step _step;
    private string _line = "";
    private int _shown;
    private float _walked;
    private int _ran, _offered, _casts;
    private bool _casting;

    /// <summary>지금 띄운 안내. 없으면 null.</summary>
    public string? Line => _step == Step.None ? null : _line;

    public void Tick(World world)
    {
        if (world.Road is not { } road) return;
        var hero = world.Hero;
        _walked += Vector2.Distance(hero.Pos, hero.PrevPos);
        if (_walked >= Walked) _done.Add(Step.Walk);
        if (hero.Sprinting && ++_ran >= Ran || _step == Step.Run && ++_offered >= RunShown) _done.Add(Step.Run);
        if (hero.SpellCast > 0f && !_casting && ++_casts >= Casts) _done.Add(Step.Cast);
        _casting = hero.SpellCast > 0f;
        if (hero.DashTime > 0f) _done.Add(Step.Roll);
        if (hero.ManaHeal.Active) _done.Add(Step.Mana);
        if (hero.Heal.Active) _done.Add(Step.Heal);

        var next = hero.Dead || world.Outcome != RunOutcome.Running ? Step.None : Pick(world, road);
        if (next == _step)
        {
            if (_step != Step.None) _shown = Math.Min(_shown + 1, FadeTicks);
            return;
        }
        // 앞의 안내가 다 사라진 뒤에 바꾼다. 구르기는 바로 바꿔야 늦지 않는다.
        if (_shown > 0 && next != Step.Roll) _shown--;
        else (_step, _line, _shown) = (next, Words(next, hero), next == Step.Roll ? FadeTicks : 0);
    }

    private Step Pick(World world, Core.Sim.Road.RoadState road)
    {
        var hero = world.Hero;
        var fight = road.Fighting;
        if (fight is not null && road.SlowedTick >= 0 && !_done.Contains(Step.Roll)) return Step.Roll;
        if (hero.Potions > 0 && hero.Hp < hero.MaxHp * .6f && !_done.Contains(Step.Heal)) return Step.Heal;
        if (hero.ManaPotions > 0 && hero.Mana < hero.Stats[StatKey.MaxMana] * .4f && !_done.Contains(Step.Mana)) return Step.Mana;
        if (fight is not null) return world.Tick - fight.ShutTick > 40 && !_done.Contains(Step.Cast) ? Step.Cast : Step.None;
        return !_done.Contains(Step.Walk) ? Step.Walk : !_done.Contains(Step.Run) ? Step.Run : Step.None;
    }

    private static string Words(Step step, Hero hero) => step switch
    {
        Step.Walk => "[방향키]  걷기",
        Step.Run => "[Shift]  누르고 있으면 달리기",
        Step.Cast => $"[Q]  누르고 있으면 {hero.Weapons[0].Def?.Name ?? "주문"}",
        Step.Roll => "[Space]  구르기",
        Step.Mana => "[S]  마나 물약",
        Step.Heal => "[A]  체력 물약",
        _ => "",
    };

    public void Draw(UiCanvas c)
    {
        if (_step == Step.None || _shown == 0) return;
        const float Size = 18f, Top = 388f;
        var alpha = _shown / (float)FadeTicks;
        var half = Ui.Hint(c, _line, 0f, Top, Size, Theme.Text, alpha, draw: false) / 2f + 16f;
        c.Fill(new RectF(Theme.Width / 2 - half, Top - 7f, Theme.Width / 2 + half, Top + 30f), Theme.Black, .55f * alpha);
        Ui.Rule(c, Theme.Width / 2 - half, Theme.Width / 2 + half, Top - 7f, Theme.Brass, alpha);
        Ui.Rule(c, Theme.Width / 2 - half, Theme.Width / 2 + half, Top + 29f, Theme.Brass, alpha);
        Ui.HintCentered(c, _line, Theme.Width / 2, Top, Size, Theme.Text, alpha);
    }
}
