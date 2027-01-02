namespace DiabloDefenceRemastered.UI;

internal static class RoadHintLayout
{
    // 주문은 칸 한가운데에 맞춘다. 물약은 왼쪽 날개부터 칸 위에 놓아 경험치 막대를 비운다.
    public static Vector2 Center(Vector2 rowTop, RectF? slot, float halfWidth, bool potion)
    {
        var x = slot?.Center.X ?? rowTop.X;
        if (potion && slot is { } box) x = box.X0 + 54 + halfWidth;
        return new Vector2(x, rowTop.Y - 25);
    }
}

/// <summary>싸우는 몸과 겹치는 HUD 를 부드럽게 옅게 한다. 경계를 오갈 때는 어두운 판이 바로 돌아오지 않게 잠시 기다렸다가 천천히 복원한다.</summary>
internal struct CombatFade()
{
    private float _shown = 1f;
    private int _tick = -1, _holdUntil;

    /// <param name="target">지금 겹친 정도(0 = 완전히 겹침, 1 = 떨어짐).</param>
    public float Step(float target, int tick)
    {
        var elapsed = _tick < 0 ? 1 : tick - _tick;
        if (target <= _shown)
        {
            _shown = Math.Max(target, _shown - elapsed / 7f);
            _holdUntil = tick + 18;
        }
        else if (tick > _holdUntil)
            _shown = Math.Min(target, _shown + Math.Min(elapsed, tick - _holdUntil) / 24f);
        _tick = tick;
        return _shown;
    }

    // 방 번호와 시간은 메달보다 진하게 남긴다.
    public (float Text, float Strip) Room(float target, int tick)
    {
        var clear = Step(target, tick);
        return (.65f + .35f * clear, .22f + .78f * clear);
    }
}
