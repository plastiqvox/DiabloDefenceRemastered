using DiabloDefenceRemastered.UI;

namespace DiabloDefenceRemastered.Input;

/// <summary>
/// 사람 조작 명령 (설계서 11.1 WP6 계약, 기획 3절): 키보드 이동(방향키) 우선, 키 이동이 없고 왼쪽 버튼을 누르고 있으면 커서 쪽으로 걷기.
/// <c>PlayScene</c> 이 앱 틱마다 <see cref="Frame"/> 에 그 틱의 <see cref="InputFrame"/> 을 넣고 <see cref="Next"/> 를 부른다.
/// 마우스 창 좌표 → 월드는 <see cref="AppServices.Render"/>.<c>ScreenToWorld</c>(WP5) 하나 — 그리기 맥락이 없으면(그래픽 없는 실행) 마우스 이동은 없다.
/// <para>단계 2 wp6: <c>Q</c>(<see cref="UiButtons.Drink"/>) → <see cref="CommandButtons.Drink"/>(한 번짜리 버튼이라 프레임의 첫 틱에만 — 3.2. 레벨업·상자·보상 창은 판을 멈추는
/// 오버레이라 그동안 여기까지 오지 않는다). 상인 창이 열려 있으면(<c>Room.Shop.Open</c>) 이동 없이 <see cref="ShopWindow.Buttons"/> 의 명령 비트
/// (<c>Choice1~4</c>·<c>Reroll</c>·<c>Skip</c>) — 사기는 Core <c>ShopInput</c> 이 같은 명령 길(자동 조작·재생과 같음)로 한다.</para>
/// <para>보스 묶음 B(6.20 ⑳): <c>Space</c>(<see cref="UiButtons.Blink"/>) → <see cref="CommandButtons.Blink"/> + 이번 이동(방향). 상인 창이 열려 있으면 넣지 않는다(<c>Space</c> = 창 고르기).
/// 레벨업·상자·보상·일시정지 오버레이는 <c>PausesBelow</c> 라 그 프레임의 입력을 오버레이가 먹고 <c>PlayScene.FixedTick</c> 이 돌지 않는다 — 창을 닫은 그 누름은
/// 오버레이의 <c>Pop</c> 이 그 앱 틱 끝에 적용되고 <c>FrameLoop</c> 이 첫 틱 뒤 눌림을 지우므로 여기까지 오지 않는다(13장 보스 묶음 B 기록).</para>
/// </summary>
public sealed class KeyboardMouseSource(AppServices app) : IInputSource
{
    /// <summary>커서가 이 거리(px) 안이면 서 있는다 — 커서 위에서 떨지 않게.</summary>
    public const float MouseDeadZone = 6f;

    /// <summary>이번 앱 틱의 입력(<c>PlayScene</c> 이 넣음).</summary>
    public InputFrame? Frame { get; set; }

    /// <summary>상인 창(<c>PlayScene</c> 이 넣음 — 없으면 창 입력 없음).</summary>
    public ShopWindow? Shop { get; set; }

    /// <summary>입력의 마우스 → 가상 좌표(상인 창 카드·단추 판정, <c>GameFlow.MouseVirtual</c>). 없으면 마우스로 고르지 않는다.</summary>
    public Func<InputFrame, Vector2?>? MouseVirtual { get; set; }

    /// <summary>창 좌표 → 월드(시험이 바꿔 끼움). 기본은 <see cref="AppServices.Render"/>.</summary>
    public Func<Microsoft.Xna.Framework.Point, Vector2?> ScreenToWorld { get; set; } =
        p => app.Render?.ScreenToWorld(p);

    public PlayerCommand Next(World world)
    {
        if (Frame is not { } f) return PlayerCommand.None;
        var drink = f.IsPressed(UiButtons.Drink) ? CommandButtons.Drink : CommandButtons.None;
        if (f.IsPressed(UiButtons.DrinkMana)) drink |= CommandButtons.DrinkMana;    // S — 마나 물약(2026-11-15)
        if (f.IsPressed(UiButtons.DrinkRejuv)) drink |= CommandButtons.DrinkRejuv;  // D — 회복 물약
        if (world.Room?.Shop is { Open: true } shop && Shop is { } window)
            return new PlayerCommand(Vector2.Zero, window.Buttons(f, MouseVirtual?.Invoke(f), shop) | drink);   // 대시 없음 — Space 는 창 고르기
        var move = f.Move;
        if (move == Vector2.Zero && f.MouseDown && f.MouseInWindow && ScreenToWorld(f.MouseScreen) is { } target)
            move = Toward(world.Hero.Pos, target);
        var buttons = drink | TargetKey(f.TargetHeld);
        if (f.IsPressed(UiButtons.Blink)) buttons |= CommandButtons.Blink;
        if (f.IsPressed(UiButtons.Guard)) buttons |= CommandButtons.Guard;
        if (f.SprintHeld) buttons |= CommandButtons.Sprint;
        for (var i = 0; i < Core.Sim.Weapons.WeaponsSystem.SpellButtons.Length; i++)
            if ((f.SpellsHeld & (1 << i)) != 0) buttons |= Core.Sim.Weapons.WeaponsSystem.SpellButtons[i];
        return new PlayerCommand(move, buttons);
    }

    /// <summary>F 를 이만큼(앱 틱) 누르고 있으면 잠금 해제 — 그 전에 떼면 짧게(잠금·다음). 0.4초.</summary>
    public const int TargetHoldTicks = 24;
    private int _targetHeldTicks;
    private bool _targetHoldFired;

    /// <summary>
    /// 대상 키 짧게·길게(2026-11-29 소프트 타깃 + 잠금): 떼는 틱에 <see cref="CommandButtons.TargetNext"/>(짧게 — 잠금·다음), 누른 채 <see cref="TargetHoldTicks"/> 가 되는 틱에
    /// <see cref="CommandButtons.TargetUnlock"/>(길게 — 그 뒤 떼도 짧게로 치지 않음). 짧게를 뗄 때 내므로 누른 순간보다 조금 늦다(가르려면 어쩔 수 없음).
    /// </summary>
    private CommandButtons TargetKey(bool held)
    {
        if (held)
        {
            _targetHeldTicks++;
            if (_targetHeldTicks == TargetHoldTicks)
            {
                _targetHoldFired = true;
                return CommandButtons.TargetUnlock;
            }
            return CommandButtons.None;
        }
        var tap = _targetHeldTicks > 0 && !_targetHoldFired;
        _targetHeldTicks = 0;
        _targetHoldFired = false;
        return tap ? CommandButtons.TargetNext : CommandButtons.None;
    }

    /// <summary>주인공 → 커서 단위 벡터(데드존 안이면 0).</summary>
    public static Vector2 Toward(Vector2 from, Vector2 to)
    {
        var d = to - from;
        var len = d.Length();
        return len <= MouseDeadZone || !float.IsFinite(len) ? Vector2.Zero : d / len;
    }
}
