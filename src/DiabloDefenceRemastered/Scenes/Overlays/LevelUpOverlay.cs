using DiabloDefenceRemastered.UI;

namespace DiabloDefenceRemastered.Scenes.Overlays;

/// <summary>
/// 레벨업 선택 창 (설계서 8.1, 기획 12.2) — 마법서·피의 서약 보상 창도 이 창이다(<paramref name="reward"/>, <c>IProgression.RewardOffer</c>).
/// 시뮬레이션이 멈춘 사이(<see cref="PausesBelow"/>)에 <c>IProgression</c> 을 직접 부른다(결정성 영향 없음, 8.1).
/// 입력: 1/2/3, ←→/↑↓ + Enter/Space, 카드 클릭, R 재추첨, X 건너뛰기. 열린 뒤 <c>rules.level_up.input_lock</c>(0.4s) 동안 고르기 입력을 버린다(기획 3절).
/// 카드는 0.2s 동안 아래에서 올라오고, 다 올라온 앱 틱에 화면 신호 <c>levelup</c>·<c>reward</c>(<c>--capture-on</c>).
/// </summary>
public sealed class LevelUpOverlay(GameFlow flow, World world, bool reward) : IScene
{
    /// <summary>카드 올라옴 0.2s(기획 12.2).</summary>
    public const int RiseTicks = 12;
    public const float CardWidth = 220f;
    public const float CardHeight = 150f;
    public const float CardGap = 20f;

    private SceneStack? _stack;
    private IProgression _progression = null!;
    private LevelUpOffer _offer = null!;
    private long _openTick;
    private int _focus;
    private MouseMotion _mouse;
    private bool _signaled;
    private bool _done;
    // 교체 단계(2026-11-15 사용자 결정 "꽉 차면 교체"): 고른 카드의 줄이 꽉 찼으면 그 줄의 칸 중 버릴 것을 고른다. −1 = 카드 고르는 중
    private int _pending = -1;
    private IReadOnlyList<ReplaceOption> _replace = [];

    /// <summary>교체 칸을 고르는 중(카드 <see cref="PendingCard"/> 를 받으려고).</summary>
    public bool Replacing => _pending >= 0;
    public LevelUpCard? PendingCard => _pending >= 0 ? _offer.Cards[_pending] : null;

    public bool PausesBelow => true;
    public bool DrawsBelow => true;
    public bool IsReward => reward;
    public LevelUpOffer Offer => _offer;
    public int Focus => _focus;

    private int LockTicks => (int)MathF.Round((world.Defs.Rules.LevelUp?.InputLock ?? 0.4f) * World.TicksPerSecond);

    private long Age => flow.Now.Value - _openTick;

    public void Enter(SceneStack stack)
    {
        _stack = stack;
        _progression = world.Progression ?? throw new InvalidOperationException("성장 모듈(IProgression)이 없는 월드에서 선택 창");
        _offer = reward ? _progression.RewardOffer() : _progression.Offer();
        _openTick = flow.Now.Value;
        flow.Shade.Cover(_openTick, Theme.DimAlpha);
        flow.LogScene(reward ? "Reward" : "LevelUp");
        if (!reward) flow.App.Audio?.PlayUi("level_up");
    }

    public void Exit() { }

    public void FixedTick(in AppTick t, InputFrame input)
    {
        flow.Now = t;
        if (_done) return;
        if (input.IsPressed(UiButtons.SpellTree))
        {
            var skill = _focus < _offer.Cards.Count && _offer.Cards[_focus].Kind is CardKind.NewWeapon or CardKind.WeaponUpgrade
                or CardKind.NewPassive or CardKind.PassiveUpgrade
                ? _offer.Cards[_focus].Id : null;
            _stack?.Push(new SpellTreeOverlay(flow, world, skill));
            return;
        }
        // 키보드 우선(2026-11-16): 마우스 올림은 마우스가 움직인 틱에만 포커스를 바꾼다 — 잠금 틱에도 자리를 기억
        var mouse = flow.MouseVirtual(input);
        var mouseMoved = _mouse.Moved(mouse);
        if (!_signaled && Age >= RiseTicks)
        {
            _signaled = true;
            if (_offer.Source == OfferSource.Shrine && (_offer.Reward ?? world.Room?.Reward) is { } shrine)
                flow.App.Audio?.PlayUi($"rewards.{shrine.Id}.open");
            flow.Signal(reward ? "reward" : "levelup");
        }
        if (Age < LockTicks) return;
        if (Replacing)
        {
            ReplaceTick(input, mouse, mouseMoved);
            return;
        }

        var n = _offer.Cards.Count;
        if (n > 0)
        {
            var before = _focus;
            if (input.IsPressed(UiButtons.Left) || input.IsPressed(UiButtons.Up)) _focus = (_focus + n - 1) % n;
            if (input.IsPressed(UiButtons.Right) || input.IsPressed(UiButtons.Down)) _focus = (_focus + 1) % n;
            var hovered = mouse is { } m ? CardAt(m, n) : -1;
            if (hovered >= 0 && mouseMoved) _focus = hovered;
            if (_focus != before) flow.App.Audio?.PlayUi("menu_move");

            if (input.IsPressed(UiButtons.Choice1) && n >= 1) { Choose(0); return; }
            if (input.IsPressed(UiButtons.Choice2) && n >= 2) { Choose(1); return; }
            if (input.IsPressed(UiButtons.Choice3) && n >= 3) { Choose(2); return; }
            if (input.IsPressed(UiButtons.Confirm)) { Choose(_focus); return; }
            if (input.IsPressed(UiButtons.Click) && hovered >= 0) { Choose(hovered); return; }
        }
        if (input.IsPressed(UiButtons.Reroll) && _offer.RerollsLeft > 0 && _offer.Rerollable) { Reroll(); return; }
        if (input.IsPressed(UiButtons.Skip)) Skip();
    }

    public void AutoStep(IAutoplayDriver bot)
    {
        if (_done || Age < LockTicks || !bot.Ready(this)) return;
        var pick = bot.PickCard(_offer);
        if (pick >= 0 && pick < _offer.Cards.Count) Choose(pick, auto: true);   // 자동 조작은 교체 창 없이 — 그 줄에서 레벨이 가장 낮은 칸(Build.DefaultReplace)
        else Skip();
    }

    /// <summary>
    /// 카드 하나 고르기(창을 닫는다 — 대기가 더 남았으면 <c>PlayScene</c> 이 다음 앱 틱에 다시 연다).
    /// 보상 창에서 그 카드의 줄이 꽉 찼으면 닫지 않고 교체 단계로(<paramref name="auto"/> 면 기본 교체로 바로).
    /// </summary>
    public void Choose(int index, bool auto = false)
    {
        if (_done) return;
        if (reward && !auto && (uint)index < (uint)_offer.Cards.Count && _progression.ReplaceOptions(_offer.Cards[index]) is { Count: > 0 } options)
        {
            _pending = index;
            _replace = options;
            _focus = 0;
            flow.App.Audio?.PlayUi("menu_select");
            return;
        }
        if (reward) _progression.ChooseReward(index);
        else _progression.Choose(index);
        Close(index);
    }

    /// <summary>교체 단계 입력: 1~4·방향키+Enter·클릭 = 그 칸을 버리고 받기, Esc·X = 카드 고르기로 돌아감.</summary>
    private void ReplaceTick(InputFrame input, Vector2? mouse, bool mouseMoved)
    {
        var n = _replace.Count;
        var before = _focus;
        if (input.IsPressed(UiButtons.Left) || input.IsPressed(UiButtons.Up)) _focus = (_focus + n - 1) % n;
        if (input.IsPressed(UiButtons.Right) || input.IsPressed(UiButtons.Down)) _focus = (_focus + 1) % n;
        var hovered = mouse is { } m ? CardAt(m, n) : -1;
        if (hovered >= 0 && mouseMoved) _focus = hovered;
        if (_focus != before) flow.App.Audio?.PlayUi("menu_move");
        if (input.IsPressed(UiButtons.Cancel) || input.IsPressed(UiButtons.Skip))
        {
            _focus = _pending;
            _pending = -1;
            _replace = [];
            flow.App.Audio?.PlayUi("menu_move");
            return;
        }
        var pick = -1;
        if (input.IsPressed(UiButtons.Choice1)) pick = 0;
        else if (input.IsPressed(UiButtons.Choice2)) pick = 1;
        else if (input.IsPressed(UiButtons.Choice3)) pick = 2;
        else if (input.IsPressed(UiButtons.Choice4)) pick = 3;
        else if (input.IsPressed(UiButtons.Confirm)) pick = _focus;
        else if (input.IsPressed(UiButtons.Click) && hovered >= 0) pick = hovered;
        if (pick < 0 || pick >= n || _done) return;
        _progression.ChooseReward(_pending, _replace[pick].Target);
        Close(_pending);
    }

    public void Reroll()
    {
        if (reward) _progression.RerollReward();
        else _progression.Reroll();
        _offer = reward ? _progression.RewardOffer() : _progression.Offer();
        _focus = Math.Clamp(_focus, 0, Math.Max(0, _offer.Cards.Count - 1));
        flow.App.Audio?.PlayUi("menu_select");
    }

    /// <summary>건너뛰기를 받나 — 보상 창은 <see cref="Core.Sim.Progression.ProgressionService.CanSkip"/>(시작 마법서는 막힘), 레벨업 창은 늘.</summary>
    private bool CanSkip => !reward || Core.Sim.Progression.ProgressionService.CanSkip(_offer);

    public void Skip()
    {
        if (_done || !CanSkip) return;
        if (reward) _progression.SkipReward();
        else _progression.Skip();
        Close();
    }

    private void Close(int chosen = -1)
    {
        _done = true;
        flow.App.Audio?.PlayUi(ChoiceSound(chosen));
        flow.Shade.Uncover(flow.Now.Value);
        _stack?.Pop();
    }

    private string ChoiceSound(int chosen)
    {
        if ((uint)chosen >= (uint)_offer.Cards.Count) return Core.Audio.UiKeys.MenuSelect;
        var card = _offer.Cards[chosen];
        if (card.Kind is CardKind.NewPassive or CardKind.PassiveUpgrade) return Core.Audio.UiKeys.PassiveSeal;
        if (_offer.Source != OfferSource.Tome || card.Kind is not (CardKind.NewWeapon or CardKind.WeaponUpgrade) ||
            !world.Defs.Weapons.TryGet(card.Id, out var spell)) return Core.Audio.UiKeys.MenuSelect;
        return spell.Element switch
        {
            Element.Fire => Core.Audio.UiKeys.TomeFire,
            Element.Cold => Core.Audio.UiKeys.TomeCold,
            Element.Lightning => Core.Audio.UiKeys.TomeLightning,
            _ => Core.Audio.UiKeys.MenuSelect,
        };
    }

    /// <summary>
    /// 건너뛰기 회복량: 레벨업 = <c>rules.level_up.skip_heal</c>, 보상 = 창이 받은 보상 정의(<c>LevelUpOffer.Reward</c> — v0.9, 단계 2 wp6)의 <c>skip.heal</c>,
    /// 그것이 없으면 그 방 보상의 것(6.18).
    /// </summary>
    private float SkipHeal => reward ? (_offer.Reward ?? world.Room?.Reward)?.Skip?.Heal ?? 0f : world.Defs.Rules.LevelUp?.SkipHeal ?? 0f;

    private static RectF CardRect(int i, int n)
    {
        var total = n * CardWidth + (n - 1) * CardGap;
        var x = Theme.Width / 2 - total / 2 + i * (CardWidth + CardGap);
        var y = Theme.Height / 2 - CardHeight / 2;
        return new RectF(x, y, x + CardWidth, y + CardHeight);
    }

    private static int CardAt(Vector2 m, int n)
    {
        for (var i = 0; i < n; i++)
        {
            var r = CardRect(i, n);
            if (m.X >= r.X0 && m.X < r.X1 && m.Y >= r.Y0 && m.Y < r.Y1) return i;
        }
        return -1;
    }

    public void Draw(RenderContext rc, float alpha)
    {
        if (flow.Canvas is not { } c) return;
        c.Begin(rc);
        Ui.Dim(c, flow.Shade.Depth(flow.Now.Value));
        // 쓰러진 보스의 유언은 창이 떠도 끝까지 이어진다.
        PlayScene.DrawSubtitle(c, flow.App.Audio?.Subtitle, Replacing ? 466f : 432f);
        if (Replacing)
        {
            DrawReplace(c);
            c.End();
            return;
        }
        var shrine = _offer.Source == OfferSource.Shrine ? (_offer.Reward ?? world.Room?.Reward)?.Shrine : null;
        Ui.Centered(c, RunText.OfferTitle(_offer.Source, _offer.Reward, _offer.Tag), Theme.Width / 2, shrine is null ? 110 : 94, Theme.TitleText, Theme.Gold);
        if (shrine is not null)
            Ui.Centered(c, RunText.ShrineLine(shrine), Theme.Width / 2, 148, Theme.BodyText, new Rgb(244, 169, 148));
        var rise = Math.Clamp(Age / (float)RiseTicks, 0f, 1f);
        var n = _offer.Cards.Count;
        for (var i = 0; i < n; i++)
        {
            var card = _offer.Cards[i];
            var r = CardRect(i, n);
            var lift = (1f - rise) * 60f + (i == _focus ? -4f : 0f);
            r = new RectF(r.X0, r.Y0 + lift, r.X1, r.Y1 + lift);
            var weapon = card.Kind is CardKind.NewWeapon or CardKind.WeaponUpgrade || _offer.Source != OfferSource.LevelUp;
            Ui.CardFrame(c, r, shrine is not null ? Theme.Red : weapon ? Theme.WeaponBand : Theme.PassiveBand, i == _focus, rise);
            if (card.Rare) Ui.Outline(c, r.Inflate(3), Theme.Gold, rise);   // 희귀 능력치 카드(2026-12-03 gdd 74.2) — 금색 바깥 테두리
            Ui.Icon(c, world.Defs, card.Icon, new RectF(r.X0 + 10, r.Y0 + 14, r.X0 + 58, r.Y0 + 62), rise);
            CardKey(c, r, i, rise);
            var nameAt = new Vector2(r.X0 + 66, r.Y0 + 16);
            if (shrine is not null) ShopWindow.FitText(c, card.Name, nameAt, r.X1 - 30 - nameAt.X, Theme.BodyText, Theme.Text, rise);
            else c.Text(card.Name, nameAt, Theme.BodyText, Theme.Text, rise);
            var level = RunText.CardLevel(card, showGain: shrine is not null);
            c.Text(level, new Vector2(r.X0 + 66, r.Y0 + 38), Theme.SmallText, shrine is null ? Theme.TextDim : Theme.Focus, rise);
            CardLines(c, card, r, rise);
        }
        var bottom = Theme.Height / 2 + CardHeight / 2 + 30;
        var spacing = CanSkip ? CardWidth + CardGap : 140f;
        Ui.HintCentered(c, $"[R] 다시 뽑기 ({_offer.RerollsLeft})", Theme.Width / 2 - spacing, bottom, Theme.BodyText, _offer.RerollsLeft > 0 && _offer.Rerollable ? Theme.Text : Theme.Grey);
        Ui.HintCentered(c, "[K] 스킬 트리", Theme.Width / 2 + (CanSkip ? 0f : spacing), bottom, Theme.BodyText, Theme.TextDim);
        if (CanSkip) Ui.HintCentered(c, RunText.SkipLine(SkipHeal), Theme.Width / 2 + spacing, bottom, Theme.BodyText, Theme.Text);
        c.End();
    }

    /// <summary>카드 효과 글자 크기(2026-11-28 UI 리뷰 — 고를 때 보는 효과 수치가 카드에서 가장 작은 글자였다).</summary>
    private const float EffectText = 17f;

    /// <summary>카드 번호 키캡(오른쪽 위 — 상인 카드와 같은 자리).</summary>
    private static void CardKey(Rendering.UiCanvas c, RectF r, int i, float alpha) =>
        Ui.Keycap(c, new RectF(r.X1 - 26, r.Y0 + 14, r.X1 - 10, r.Y0 + 30), (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), alpha);

    /// <summary>
    /// 카드 아래 글: 새 주문 카드의 첫 줄(서클·원소·마나)은 작은 흐린 글, 짧은 효과 줄("쿨 감소 +4%")은 <see cref="EffectText"/> 로 크게,
    /// 한 줄에 안 드는 설명(패시브 발동 조건)은 작은 글로 줄을 나눠 — 효과가 카드의 주인공이 되게.
    /// </summary>
    private static void CardLines(Rendering.UiCanvas c, LevelUpCard card, RectF r, float alpha)
    {
        var width = r.Width - 24f;
        var y = r.Y0 + 68;
        for (var li = 0; li < card.Lines.Count; li++)
        {
            var line = card.Lines[li];
            if (li == 0 && card.Kind == CardKind.NewWeapon)
            {
                c.Text(line, new Vector2(r.X0 + 12, y), Theme.SmallText, Theme.TextDim, alpha);
                y += 18;
                continue;
            }
            if (c.MeasureText(line, EffectText).X <= width)
            {
                c.Text(line, new Vector2(r.X0 + 12, y), EffectText, Theme.Focus, alpha);
                y += 22;
                continue;
            }
            foreach (var part in Ui.Wrap(c, line, Theme.SmallText, width))
            {
                c.Text(part, new Vector2(r.X0 + 12, y), Theme.SmallText, Theme.Text, alpha);
                y += 16;
            }
            y += 4;
        }
    }

    /// <summary>교체 단계: 위에 새로 얻을 카드(작게), 가운데 그 줄의 지금 칸들(버릴 것을 고름), 아래 돌아가기 안내.</summary>
    private void DrawReplace(Rendering.UiCanvas c)
    {
        var card = _offer.Cards[_pending];
        var row = card.Kind == CardKind.NewWeapon ? "주문" : "패시브";
        Ui.Centered(c, $"{row} 칸이 가득 찼다 — 버릴 것을 고르라", Theme.Width / 2, 80, Theme.TitleText, Theme.Gold);
        // 새로 얻을 것
        var newBox = new RectF(Theme.Width / 2 - 130, 124, Theme.Width / 2 + 130, 176);
        Ui.Panel(c, newBox);
        Ui.Outline(c, newBox, Theme.Gold);
        Ui.Icon(c, world.Defs, card.Icon, new RectF(newBox.X0 + 8, newBox.Y0 + 6, newBox.X0 + 48, newBox.Y0 + 46));
        c.Text("새로 얻음", new Vector2(newBox.X0 + 58, newBox.Y0 + 6), Theme.SmallText, Theme.TextDim);
        c.Text(card.Name, new Vector2(newBox.X0 + 58, newBox.Y0 + 22), Theme.BodyText, Theme.Text);
        // 버릴 후보
        var n = _replace.Count;
        for (var i = 0; i < n; i++)
        {
            var o = _replace[i];
            var r = CardRect(i, n);
            r = new RectF(r.X0, r.Y0 + 40, r.X1, r.Y0 + 40 + 96);
            Ui.CardFrame(c, r, o.Target.Passive ? Theme.PassiveBand : Theme.WeaponBand, i == _focus);
            if (i == _focus) Ui.Outline(c, r, Theme.Red);
            Ui.Icon(c, world.Defs, o.Icon, new RectF(r.X0 + 10, r.Y0 + 14, r.X0 + 58, r.Y0 + 62));
            CardKey(c, r, i, 1f);
            c.Text(o.Name, new Vector2(r.X0 + 66, r.Y0 + 16), Theme.BodyText, Theme.Text);
            c.Text($"Lv {o.Level}", new Vector2(r.X0 + 66, r.Y0 + 38), Theme.SmallText, Theme.TextDim);
            if (i == _focus) c.Text("버림", new Vector2(r.X0 + 12, r.Y0 + 70), Theme.SmallText, Theme.Red);
        }
        Ui.HintCentered(c, "[Esc] 카드 고르기로 돌아가기", Theme.Width / 2, Theme.Height / 2 + 150, Theme.BodyText, Theme.Text);
    }
}
