namespace DiabloDefenceRemastered.Rendering;

/// <summary>바닥 자국 종류: 그을음(불 폭발), 피 튄 자국(큰 타격).</summary>
public enum FloorMarkKind : byte { Scorch, Blood }

/// <summary>바닥 자국 하나: 바닥 자리(월드 px), 가로 반경(세로는 절반), 모양 씨앗 0..1, 생긴 때(스테이지 초).</summary>
public readonly record struct FloorMark(FloorMarkKind Kind, Vector2 Pos, float Radius, float Seed, float Born);

/// <summary>
/// 그을음·피 자국(2026-11-29 사용자 "파이어볼 맞은 바닥에 탄 자국, 큰 타격 자리에 피가 남음 — 피 웅덩이 기능을 넓혀"). 표시 전용 — 시뮬레이션과 무관(자체 난수).
/// <list type="bullet">
/// <item>그을음: 빛 입자가 불씨(<c>embers</c>)이고 흔들림이 붙은 이펙트(파이어볼·메테오 폭발) 자리, 반경 = 이펙트 반경 × <see cref="ScorchRadiusMul"/>.</item>
/// <item>피: 피가 나는 적(<c>bleeds</c> — 해골·불타는 시체는 거짓)이 치명타를 맞거나 한 방에 최대 체력의 <see cref="BigHitFraction"/> 이상을 잃은 자리(같은 적은 <see cref="BloodGap"/> 초에 한 번),
/// 그리고 쓰러진 자리(죽인 한 방 — 한 방에 죽은 적은 피해 숫자를 볼 때 이미 목록에서 빠져 있다).</item>
/// </list>
/// 오래 남다가(<see cref="ScorchLife"/>·<see cref="BloodLife"/>) 끝 <see cref="FadeTime"/> 동안 옅어진다. 최대 <see cref="Capacity"/> 개 — 가득 차면 가장 오래된 것을 덮는다. 새 월드면 비운다.
/// 그리기는 피 웅덩이와 같은 자리·같은 셰이더(<c>BloodPool.fx</c> Scorch·Splat)라 빛 곱하기 앞 — 어둠 속에서는 거의 안 보이고 빛이 닿을 때 드러난다.
/// </summary>
public sealed class FloorMarks
{
    public const int Capacity = 64;
    public const float ScorchLife = 45f, BloodLife = 60f, FadeTime = 10f;
    public const float ScorchRadiusMul = 0.8f, ScorchMinRadius = 24f;
    public const float BigHitFraction = 0.25f, BloodGap = 0.35f, BloodMinRadius = 12f, BloodMaxRadius = 22f;

    private readonly FloorMark[] _marks = new FloorMark[Capacity];
    private int _count, _next;
    private readonly Dictionary<EntityId, float> _lastBlood = [];
    // 기는 좀비가 끈 자국. 촘촘히 찍히므로 다른 자국을 밀어내지 않게 따로 둔다.
    private readonly FloorMark[] _drags = new FloorMark[128];
    private readonly Dictionary<EntityId, Vector2> _dragged = [];
    private int _dragCount, _dragNext;
    private readonly Random _rng = new(0x5C0C);

    public int Count => _count;
    public ReadOnlySpan<FloorMark> Items => _marks.AsSpan(0, _count);
    public ReadOnlySpan<FloorMark> Drags => _drags.AsSpan(0, _dragCount);

    public void Clear()
    {
        _count = _next = _dragCount = _dragNext = 0;
        _lastBlood.Clear();
        _dragged.Clear();
    }

    public void AddScorch(Vector2 pos, float effectRadius, float now, float life = ScorchLife) =>
        Add(new FloorMark(FloorMarkKind.Scorch, pos, MathF.Max(ScorchMinRadius, effectRadius * ScorchRadiusMul), (float)_rng.NextDouble(), now + life - ScorchLife));

    /// <summary>큰 타격이면 피 자국(같은 적은 <see cref="BloodGap"/> 초에 한 번). 크기는 잃은 체력 비율로.</summary>
    public void AddHit(EntityId target, Vector2 pos, float damage, float maxHp, bool crit, float now)
    {
        var fraction = maxHp > 0f ? damage / maxHp : 0f;
        if (!crit && fraction < BigHitFraction) return;
        if (_lastBlood.TryGetValue(target, out var last) && now - last < BloodGap) return;
        _lastBlood[target] = now;
        var k = Math.Clamp(fraction / 0.6f, 0f, 1f);
        var jitter = new Vector2(((float)_rng.NextDouble() * 2f - 1f) * 6f, ((float)_rng.NextDouble() * 2f - 1f) * 3f);
        Add(new FloorMark(FloorMarkKind.Blood, pos + jitter, BloodMinRadius + (BloodMaxRadius - BloodMinRadius) * MathF.Max(k, crit ? 0.4f : 0f),
                          (float)_rng.NextDouble(), now));
    }

    /// <summary>피가 나는 적이 쓰러진 자리(큰 자국).</summary>
    public void AddDeath(Vector2 pos, float now)
    {
        var jitter = new Vector2(((float)_rng.NextDouble() * 2f - 1f) * 5f, ((float)_rng.NextDouble() * 2f - 1f) * 2.5f);
        Add(new FloorMark(FloorMarkKind.Blood, pos + jitter, BloodMaxRadius * (1.35f + 0.4f * (float)_rng.NextDouble()), (float)_rng.NextDouble(), now));
    }

    /// <summary>엎드려 기는 몸이 지나간 자리에 피를 길게 문지른다. 얇게 묻은 피라 군데군데 끊기고 빨리 마른다.</summary>
    public void AddDrag(EntityId crawler, Vector2 pos, float now)
    {
        if (_dragged.TryGetValue(crawler, out var last))
        {
            var step = pos - last;
            step.Y *= 2f;
            if (step.LengthSquared() < 49f) return;
        }
        _dragged[crawler] = pos;
        if (_rng.NextDouble() < .22) return;
        var jitter = new Vector2((float)_rng.NextDouble() * 9f - 4.5f, (float)_rng.NextDouble() * 4.5f - 2.25f);
        _drags[_dragNext] = new FloorMark(FloorMarkKind.Blood, pos + jitter, 7f + 9f * (float)_rng.NextDouble(), (float)_rng.NextDouble(), now - 7f - 4f * (float)_rng.NextDouble());
        _dragNext = (_dragNext + 1) % _drags.Length;
        _dragCount = Math.Min(_dragCount + 1, _drags.Length);
    }

    private void Add(in FloorMark m)
    {
        _marks[_next] = m;
        _next = (_next + 1) % Capacity;
        if (_count < Capacity) _count++;
    }

    /// <summary>지금 진하기 0..1(수명이 지나면 0).</summary>
    public static float Alpha(in FloorMark m, float now)
    {
        var age = now - m.Born;
        var life = m.Kind == FloorMarkKind.Scorch ? ScorchLife : BloodLife;
        if (age < 0f || age >= life) return 0f;
        return Math.Clamp((life - age) / FadeTime, 0f, 1f);
    }
}
