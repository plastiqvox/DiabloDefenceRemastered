using Point = Microsoft.Xna.Framework.Point;

namespace DiabloDefenceRemastered.App.Contracts;

/// <summary>화면 조작 버튼(기획 3). 시뮬레이션 명령은 <see cref="PlayerCommand"/> 로 따로 간다.</summary>
[Flags]
public enum UiButtons : uint
{
    None = 0,
    Up = 1 << 0,
    Down = 1 << 1,
    Left = 1 << 2,
    Right = 1 << 3,
    Confirm = 1 << 4,     // Enter / Space
    Cancel = 1 << 5,
    Pause = 1 << 6,       // Esc / P
    Choice1 = 1 << 7,
    Choice2 = 1 << 8,
    Choice3 = 1 << 9,
    Reroll = 1 << 10,     // R
    Skip = 1 << 11,       // X
    Minimap = 1 << 12,    // Tab
    Fullscreen = 1 << 13, // F11 / Alt+Enter
    Click = 1 << 14,      // 왼쪽 버튼을 이번에 눌렀다
    Drink = 1 << 15,      // Q — 물약 마시기(v0.9.1 V9, 기획 3절). 판 명령 CommandButtons.Drink 로 간다(단계 2 wp6 — WP1h 요청)
    Blink = 1 << 16,      // Space — 회피 대시(보스 묶음 B, 6.20 ⑳). Confirm 과 함께 눌림 — 창이 열려 있으면 창 고르기, 판에서만 CommandButtons.Blink 로 간다
    Console = 1 << 17,    // ` — 치트 콘솔(2026-11-15 임시, 퀘이크처럼)
    Choice4 = 1 << 18,    // 4 — 창에서 넷째 고르기(교체 창 — 2026-11-15. 판의 주문 칸은 QWER 로 옮김)
    TargetNext = 1 << 19, // F — 잡은 대상 바꾸기(2026-11-15, E → S → F)
    DrinkMana = 1 << 20,  // S — 마나 물약(2026-11-15, 없으면 회복 물약). 판 명령 CommandButtons.DrinkMana
    DrinkRejuv = 1 << 21, // D — 회복 물약(2026-11-15). 판 명령 CommandButtons.DrinkRejuv
    SpellTree = 1 << 22, // K — 스킬 트리
    Guard = 1 << 23,      // C — 방패(2026-12-24). 판 명령 CommandButtons.Guard
}

/// <summary>
/// 프레임 하나의 입력 (설계서 3.2). 사람 입력은 프레임마다 한 번 읽어 그 프레임의 모든 앱 틱에 같은 이동을 주고,
/// 한 번만 일어나야 하는 버튼(<see cref="Pressed"/>)은 첫 틱에만 넣는다(FrameLoop 이 첫 틱 뒤 <see cref="ClearPressed"/>).
/// --autoplay 면 실제 장치를 읽지 않으므로 늘 비어 있다.
/// </summary>
public sealed class InputFrame
{
    /// <summary>키보드 이동(길이 ≤ 1, 대각선 정규화).</summary>
    public Vector2 Move { get; set; }

    public Point MouseScreen { get; set; }
    public bool MouseInWindow { get; set; }
    /// <summary>왼쪽 버튼을 누르고 있다(커서 쪽으로 걷기).</summary>
    public bool MouseDown { get; set; }

    /// <summary>이번 틱에 새로 눌린 버튼.</summary>
    public UiButtons Pressed { get; set; }

    public bool IsPressed(UiButtons button) => (Pressed & button) != 0;

    /// <summary>
    /// 누르고 있는 주문 키(비트 0..3 = Q·W·E·R → 액티브 칸 1~4, 2026-11-15 사용자 결정 "방향키 이동, QWER 주문"). 이동처럼 누르는 동안 계속 —
    /// 쿨·시전 중에 눌러 둬도 되는 대로 시전한다.
    /// </summary>
    public int SpellsHeld { get; set; }

    /// <summary>대상 키(F)를 누르고 있나(2026-11-29 — 짧게 = 잠금·다음, 길게 = 잠금 해제, <c>KeyboardMouseSource</c> 가 가름).</summary>
    public bool TargetHeld { get; set; }
    public bool SprintHeld { get; set; }

    /// <summary>이번 프레임에 새로 친 글자(영문 소문자·숫자·띄어쓰기 — 치트 콘솔용). 한 번만 일어나는 값이라 <see cref="ClearPressed"/> 가 같이 비운다.</summary>
    public string Typed { get; set; } = "";

    public void ClearPressed()
    {
        Pressed = UiButtons.None;
        Typed = "";
    }

    public void Clear()
    {
        Move = Vector2.Zero;
        MouseScreen = Point.Zero;
        MouseInWindow = false;
        MouseDown = false;
        Pressed = UiButtons.None;
        SpellsHeld = 0;
        SprintHeld = false;
        Typed = "";
    }
}
