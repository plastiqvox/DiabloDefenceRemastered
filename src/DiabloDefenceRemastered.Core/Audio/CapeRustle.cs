namespace DiabloDefenceRemastered.Core.Audio;

/// <summary>
/// 망토가 낼 소리를 고른다. 걸음마다 똑같이 찍지 않고 천 풀이의 끝단 빠르기(<see cref="Art.CapeCloth.Sweep"/>)를 따라, 자락이 갑자기 휘날리는 순간
/// (뛰어나갈 때·돌아설 때)에 크게 쓸고, 걸어 나서거나 쏘거나 멎을 때는 깃이 비벼진다. 고르게 걷고 뛰는 동안은 자락이 거의 처져 있어 발을 디딘 조금 뒤에 작게만 낸다.
/// 판이 진행된 틱마다 한 번 부른다.
/// </summary>
public struct CapeRustle
{
    // 끝단 빠르기(px/초). 서서 바람에 흔들릴 때 60 안팎, 고르게 뛸 때 90 까지, 나서거나 돌 때 200 을 넘는다(2026-12-30 잼)
    private const float Moving = 110f, Standing = 75f;
    private const float Surge = 1.5f;               // 잦아들었던 빠르기의 이만큼을 넘어야 새로 휘날린 것으로 본다
    private const int Apart = 21, Clear = 18;       // 크게 스친 뒤 다음 큰 소리와 걸음 소리까지 비우는 틱
    private const int Rest = 42;                    // 서서 잇따라 쏠 때는 지팡이를 들고 거둘 때마다 내지 않게 더 비운다
    private const int Early = 15;                   // 걸어 나선 지 이만큼까지는 작은 움직임으로 본다
    private const int Lag = 6;                      // 발소리에 묻히지 않게 디딘 뒤로 미루는 틱

    private float _last, _low;
    private bool _known, _rising;
    private int _since, _wait, _falls, _strode;

    public void Reset() => this = default;

    /// <param name="sweep">끝단 빠르기.</param>
    /// <param name="falls">보이는 몸이 지금까지 디딘 걸음의 수.</param>
    /// <returns>이번 틱에 낼 소리(<see cref="UiKeys"/>). 없으면 null.</returns>
    public string? Advance(float sweep, int falls, bool walking, bool running)
    {
        if (!_known) (_known, _rising, _last, _low, _falls, _since) = (true, true, sweep, sweep, falls, Rest);
        _since++;
        _strode = walking ? _strode + 1 : 0;
        // 휘날리는 동안은 바닥을 따라 올리고, 잦아들면 가장 처졌던 때를 기억한다
        if (sweep <= _last) _rising = false;
        float low = _low;
        _low = _rising ? sweep : MathF.Min(_low, sweep);
        _last = sweep;
        bool fell = falls != _falls;
        _falls = falls;
        if (!_rising && _since > (walking ? Apart : Rest) && sweep >= (walking ? Moving : Standing) && sweep >= Surge * low)
        {
            (_rising, _low, _since, _wait) = (true, sweep, 0, 0);
            // 바람을 크게 가르는 소리는 뛰어나가거나 돌아설 때만. 걸어 나서는 정도로는 깃끼리 비빈다
            return walking && (running || _strode > Early) ? UiKeys.CapeSweep : UiKeys.CapeBrush;
        }
        if (!walking) _wait = 0;
        else if (fell) _wait = Lag;
        else if (_wait > 0 && --_wait == 0 && _since > Clear) return running ? UiKeys.CapeRun : UiKeys.CapeWalk;
        return null;
    }
}
