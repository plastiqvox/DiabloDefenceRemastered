using Microsoft.Xna.Framework.Input;
using ButtonState = Microsoft.Xna.Framework.Input.ButtonState;
using Point = Microsoft.Xna.Framework.Point;

namespace DiabloDefenceRemastered.Input;

/// <summary>
/// 키·버튼 → <see cref="InputFrame"/> (기획 3절 키, 설계서 3.2). <c>FrameLoop</c>(WP7)이 프레임마다 한 번 <see cref="Sample"/> 을 부른다 — <c>--autoplay</c> 면 부르지 않는다(장치를 읽지 않음).
/// 한 번만 일어나야 하는 버튼은 "이번에 눌림"(앞 프레임에 안 눌림 → 이번 프레임에 눌림)만 <see cref="InputFrame.Pressed"/> 에 넣는다.
/// 장치 상태 → 프레임 변환은 <see cref="Map"/>(순수 함수)로 나눠 그래픽·창 없이 돈다.
/// </summary>
public sealed class InputMap
{
    private KeyboardState _prevKeys;
    private bool _prevLeft;
    private bool _first = true;

    /// <summary>
    /// 장치를 읽어 <paramref name="frame"/> 을 채운다. <paramref name="windowSize"/> = 창 클라이언트 크기(마우스가 창 안인지), <paramref name="active"/> = 창이 앞에 있음
    /// (비활성 창이면 키·버튼을 읽지 않고 이동을 0 으로 — 다른 창에 치는 키가 게임에 들어가지 않게).
    /// </summary>
    public void Sample(InputFrame frame, Point windowSize, bool active)
    {
        var keys = active ? Keyboard.GetState() : default;
        var mouse = active ? Mouse.GetState() : default;
        Map(frame, keys, _first ? keys : _prevKeys, mouse.LeftButton == ButtonState.Pressed, _prevLeft, mouse.Position, windowSize);
        _prevKeys = keys;
        _prevLeft = mouse.LeftButton == ButtonState.Pressed;
        _first = false;
    }

    /// <summary>
    /// 키 상태 둘(이번·앞)과 마우스로 프레임 하나를 만든다. 이동은 방향키(8방향, 대각선 정규화), 반대 키를 같이 누르면 그 축은 0.
    /// <para>2026-11-15 사용자 결정 "방향키로 이동하고 QWER ASDF 로 스킬": WASD 이동을 없애고 Q W E R = 액티브 칸 1~4(누르고 있는 동안 — <see cref="InputFrame.SpellsHeld"/>),
    /// A 체력·S 마나·D 회복 물약(사용자 결정 "ASD 로 포션 단축키"), F 대상 바꾸기("다른 콘솔 게임처럼" — 처음엔 E, 그다음 S), Shift 달리기, Space 회피 대시. C 방패(2026-12-24).</para>
    /// </summary>
    public static void Map(InputFrame frame, KeyboardState keys, KeyboardState prev, bool leftDown, bool prevLeftDown, Point mouse, Point windowSize)
    {
        var x = 0f;
        var y = 0f;
        if (keys.IsKeyDown(Keys.Left)) x -= 1f;
        if (keys.IsKeyDown(Keys.Right)) x += 1f;
        if (keys.IsKeyDown(Keys.Up)) y -= 1f;
        if (keys.IsKeyDown(Keys.Down)) y += 1f;
        var move = new Vector2(x, y);
        frame.Move = move.LengthSquared() > 1f ? Vector2.Normalize(move) : move;

        frame.MouseScreen = mouse;
        frame.MouseInWindow = mouse.X >= 0 && mouse.Y >= 0 && mouse.X < windowSize.X && mouse.Y < windowSize.Y;
        frame.MouseDown = leftDown && frame.MouseInWindow;

        var pressed = UiButtons.None;
        bool Hit(Keys k) => keys.IsKeyDown(k) && !prev.IsKeyDown(k);
        if (Hit(Keys.Up)) pressed |= UiButtons.Up;
        if (Hit(Keys.Down)) pressed |= UiButtons.Down;
        if (Hit(Keys.Left)) pressed |= UiButtons.Left;
        if (Hit(Keys.Right)) pressed |= UiButtons.Right;
        var alt = keys.IsKeyDown(Keys.LeftAlt) || keys.IsKeyDown(Keys.RightAlt);
        if (Hit(Keys.Enter) && alt) pressed |= UiButtons.Fullscreen;
        else if (Hit(Keys.Enter) || Hit(Keys.Space)) pressed |= UiButtons.Confirm;
        if (Hit(Keys.Space)) pressed |= UiButtons.Blink;   // 보스 묶음 B(6.20 ⑳): Space 는 Confirm 과 Blink 둘 다(Enter 는 Confirm 만) — 창이면 창이, 판이면 대시가 받는다(2026-11-15 잠깐 D 도 — 다시 Space 만)
        if (Hit(Keys.F11)) pressed |= UiButtons.Fullscreen;
        if (Hit(Keys.Escape)) pressed |= UiButtons.Pause | UiButtons.Cancel;
        if (Hit(Keys.P)) pressed |= UiButtons.Pause;
        if (Hit(Keys.Back)) pressed |= UiButtons.Cancel;
        if (Hit(Keys.D1) || Hit(Keys.NumPad1)) pressed |= UiButtons.Choice1;
        if (Hit(Keys.D2) || Hit(Keys.NumPad2)) pressed |= UiButtons.Choice2;
        if (Hit(Keys.D3) || Hit(Keys.NumPad3)) pressed |= UiButtons.Choice3;
        if (Hit(Keys.D4) || Hit(Keys.NumPad4)) pressed |= UiButtons.Choice4;   // 교체 창 넷째 칸
        if (Hit(Keys.F)) pressed |= UiButtons.TargetNext;                        // 대상 바꾸기(2026-11-15 — F)
        if (Hit(Keys.R)) pressed |= UiButtons.Reroll;                            // 창에서만 — 판에서 R 은 주문 칸 4(SpellsHeld)
        if (Hit(Keys.X)) pressed |= UiButtons.Skip;
        if (Hit(Keys.Tab)) pressed |= UiButtons.Minimap;
        if (Hit(Keys.K)) pressed |= UiButtons.SpellTree;
        if (Hit(Keys.A)) pressed |= UiButtons.Drink;
        if (Hit(Keys.S)) pressed |= UiButtons.DrinkMana;
        if (Hit(Keys.D)) pressed |= UiButtons.DrinkRejuv;
        if (Hit(Keys.C)) pressed |= UiButtons.Guard;
        var held = 0;
        if (keys.IsKeyDown(Keys.Q)) held |= 1;
        if (keys.IsKeyDown(Keys.W)) held |= 2;
        if (keys.IsKeyDown(Keys.E)) held |= 4;
        if (keys.IsKeyDown(Keys.R)) held |= 8;
        frame.SpellsHeld = held;
        frame.TargetHeld = keys.IsKeyDown(Keys.F);
        frame.SprintHeld = keys.IsKeyDown(Keys.LeftShift) || keys.IsKeyDown(Keys.RightShift);
        if (Hit(Keys.OemTilde)) pressed |= UiButtons.Console;   // 치트 콘솔(2026-11-15 임시)
        if (leftDown && !prevLeftDown && frame.MouseInWindow) pressed |= UiButtons.Click;
        frame.Pressed = pressed;
        frame.Typed = TypedText(keys, prev);
    }

    /// <summary>이번에 눌린 글자 키(영문 → 소문자, 숫자 줄·숫자판, 띄어쓰기) — 치트 콘솔용. 한글 입력기 상태와 상관없이 키 자리로 읽는다.</summary>
    public static string TypedText(KeyboardState keys, KeyboardState prev)
    {
        var s = "";
        var shift = keys.IsKeyDown(Keys.LeftShift) || keys.IsKeyDown(Keys.RightShift);
        foreach (var k in keys.GetPressedKeys())
        {
            if (prev.IsKeyDown(k)) continue;
            if (k is >= Keys.A and <= Keys.Z) s += (char)('a' + (k - Keys.A));
            else if (k is >= Keys.D0 and <= Keys.D9) s += (char)('0' + (k - Keys.D0));
            else if (k is >= Keys.NumPad0 and <= Keys.NumPad9) s += (char)('0' + (k - Keys.NumPad0));
            else if (k == Keys.Space) s += ' ';
            // 2026-11-28 콘솔 sight +N / -N: 부호·소수점(= 키는 Shift 없이도 + 로 — 콘솔에 = 를 쓰는 명령이 없다)
            // Shift+- = _ (spawn skeleton_archer·weapon ice_bolt 같은 id)
            else if (k == Keys.OemMinus && shift) s += '_';
            else if (k is Keys.OemMinus or Keys.Subtract) s += '-';
            else if (k is Keys.OemPlus or Keys.Add) s += '+';
            else if (k is Keys.OemPeriod or Keys.Decimal) s += '.';
        }
        return s;
    }
}
