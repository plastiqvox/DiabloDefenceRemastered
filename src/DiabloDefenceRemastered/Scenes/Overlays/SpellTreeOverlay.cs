using DiabloDefenceRemastered.UI;

namespace DiabloDefenceRemastered.Scenes.Overlays;

/// <summary>판을 멈추고 보는 주문과 패시브 목록. 보상 창 위에서도 카드나 난수 상태를 바꾸지 않는다.</summary>
public sealed class SpellTreeOverlay(GameFlow flow, World world, string? focusId = null, bool alreadyPaused = false) : IScene
{
    private readonly SpellTreeView _tree = new(world, focusId);
    private SceneStack? _stack;
    private MouseMotion _mouse;

    public bool PausesBelow => true;
    public bool DrawsBelow => true;

    public void Enter(SceneStack stack)
    {
        _stack = stack;
        flow.LogScene("SpellTree");
        if (!alreadyPaused) flow.App.Audio?.SetPaused(true);
    }

    public void Exit()
    {
        if (!alreadyPaused) flow.App.Audio?.SetPaused(false);
    }

    public void FixedTick(in AppTick t, InputFrame input)
    {
        flow.Now = t;
        var mouse = flow.MouseVirtual(input);
        var click = input.IsPressed(UiButtons.Click);
        if (input.IsPressed(UiButtons.SpellTree) || input.IsPressed(UiButtons.Cancel) || input.IsPressed(UiButtons.Pause)
            || click && mouse is { } m && SpellTreeView.Close.Contains(m))
        {
            _stack?.Pop();
            return;
        }
        if (_tree.Update(input, mouse, _mouse.Moved(mouse))) flow.App.Audio?.PlayUi("menu_move");
    }

    public void Draw(RenderContext rc, float alpha)
    {
        if (flow.Canvas is not { } c) return;
        c.Begin(rc);
        _tree.Draw(c);
        c.End();
    }
}
