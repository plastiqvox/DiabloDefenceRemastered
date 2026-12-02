namespace DiabloDefenceRemastered.Core.Common;

/// <summary>
/// 시전 동작의 단계(2026-12-03 지팡이 주인공 — <c>docs/hero-staff-sprite-spec.md</c> 3.3·5장). 프레임 번호는 1부터.
/// 원화 메타(<c>actions.cast.phases</c>)와 그림 묶음 클립(<c>sprite_sets[].clips.cast_*.phases</c>)이 같은 모양을 쓴다.
/// <code>
/// "phases": { "windup": [1, 4], "charge": [5, 8], "release": 10, "recover": [11, 16] }   // 시전
/// "phases": { "loop": [1, 6] }                                                           // 채널
/// </code>
/// 모으기 끝(<see cref="Charge"/>.Y)과 발사(<see cref="Release"/>) 사이 프레임(지금 9번)이 내지름이다.
/// </summary>
public sealed record ClipPhases
{
    public Int2? Windup { get; init; }
    public Int2? Charge { get; init; }
    public int? Release { get; init; }
    public Int2? Recover { get; init; }
    public Int2? Loop { get; init; }

    /// <summary>아무 단계도 없나 — 원화 메타가 단계 없는 동작에 빈 <c>"phases": {}</c> 를 쓴다(없음과 같게 본다).</summary>
    public bool IsEmpty => Windup is null && Charge is null && Release is null && Recover is null && Loop is null;

    /// <summary>시전 단계가 다 있나(들어 올림·모으기·발사·마무리).</summary>
    public bool IsCast => Windup is not null && Charge is not null && Release is not null && Recover is not null;

    /// <summary>문제 목록(프레임 수 <paramref name="frames"/> 기준). 없으면 빈 목록.</summary>
    public IReadOnlyList<string> Validate(int frames)
    {
        var errors = new List<string>();
        void Range(string name, Int2? r)
        {
            if (r is not { } v) return;
            if (v.X < 1 || v.Y > frames || v.X > v.Y) errors.Add($"{name} [{v.X}, {v.Y}] 가 1..{frames} 안의 오름차순 구간이 아니다");
        }
        Range("windup", Windup);
        Range("charge", Charge);
        Range("recover", Recover);
        Range("loop", Loop);
        if (Release is { } r && (r < 1 || r > frames)) errors.Add($"release {r} 가 1..{frames} 밖이다");
        if (Loop is null && !IsCast) errors.Add("시전 단계(windup·charge·release·recover)가 모두 있거나 loop 가 있어야 한다");
        if (IsCast && errors.Count == 0)
        {
            var (w, c, rel, rec) = (Windup!.Value, Charge!.Value, Release!.Value, Recover!.Value);
            if (!(w.Y < c.X && c.Y < rel && rel < rec.X))
                errors.Add($"단계 순서가 windup < charge < release < recover 가 아니다({w.Y} < {c.X}, {c.Y} < {rel} < {rec.X})");
        }
        return errors;
    }

    /// <summary>발사 전에 꼭 보이는 시간(들어 올림 + 내지름, 초) — 이보다 짧은 시전은 들어 올림 앞부분을 건너뛴다.</summary>
    public float Lead(float frameTime) => (Count(Windup) + Thrust) * frameTime;

    /// <summary>발사부터 마무리 끝까지(초) — 발사 프레임 한 칸 + 마무리 프레임.</summary>
    public float Tail(float frameTime) => Release is { } r && Recover is { } rec ? (rec.Y - r + 1) * frameTime : 0f;

    /// <summary>지난 칸 수 — 0.1 / 0.05 = 1.9999 같은 부동소수 오차로 한 칸 덜 세지 않게 아주 작게 올린다.</summary>
    private static int Steps(float time, float ft) => (int)(time / ft + 1e-3f);
    private int Thrust => Charge is { } c && Release is { } r ? Math.Max(0, r - c.Y - 1) : 0;
    private static int Count(Int2? r) => r is { } v ? v.Y - v.X + 1 : 0;

    /// <summary>
    /// 단계 재생 — 지금 그릴 프레임(1부터). <paramref name="t"/> = 시전 시작부터 흐른 시간(초), 발사는 <paramref name="total"/> 초(시전 시간 — 캐스팅 속도가 줄임).
    /// <list type="bullet">
    /// <item>발사 전: 들어 올림을 원래 속도로 → 남는 시간은 모으기 되풀이 → 발사 직전 내지름. 시전이 <see cref="Lead"/> 보다 짧으면 들어 올림 앞부분을 건너뜀.</item>
    /// <item>발사 뒤: 발사 프레임부터 마무리 끝까지 원래 속도(<see cref="Tail"/>), 끝나면 마지막 프레임에 머묾.</item>
    /// <item><paramref name="loop"/>(채널처럼 되풀이): <see cref="Loop"/> 구간, 없으면 모으기 구간을 되풀이.</item>
    /// </list>
    /// </summary>
    public int Frame(float t, float total, float frameTime, bool loop)
    {
        var ft = MathF.Max(1e-4f, frameTime);
        t = MathF.Max(0f, t);
        if (loop || !IsCast)
        {
            var seg = Loop ?? Charge ?? new Int2(1, 1);
            return seg.X + Steps(t, ft) % Count(seg);
        }
        var (w, c, rel, rec) = (Windup!.Value, Charge!.Value, Release!.Value, Recover!.Value);
        total = MathF.Max(0f, total);
        if (t >= total)
            return Math.Min(rec.Y, rel + Steps(t - total, ft));
        var lead = Lead(ft);
        var thrustLen = Thrust * ft;
        // 짧은 시전: 들어 올림 앞부분을 건너뛴 만큼 앞당긴 시각으로 본다(모으기 없음)
        var local = total < lead ? t + (lead - total) : t;
        var windupLen = Count(Windup) * ft;
        if (local < windupLen) return w.X + Steps(local, ft);
        var thrustStart = (total < lead ? lead : total) - thrustLen;
        if (local >= thrustStart) return Math.Min(rel - 1, c.Y + 1 + Steps(local - thrustStart, ft));
        return c.X + Steps(local - windupLen, ft) % Count(Charge);
    }
}
