namespace DiabloDefenceRemastered.Tests.TestKit;

/// <summary>
/// 할당 0 을 재는 틀. 여러 시험이 한 프로세스에서 같이 돌면 스레드의 할당 집계가 드물게 한 번 튄다 — 정수만 더하는 반복에서도 잡혔다(8KB 안쪽).
/// 그래서 0 이 아니면 재료부터 새로 만들어 다시 잰다. 코드가 할당하면 새 재료에서도 똑같이 나와 매번 걸린다.
/// 프로세스를 통틀어 한 번만 나는 할당(정적 캐시를 처음 채우는 것 등)은 잡지 못한다.
/// </summary>
public static class Allocations
{
    private const int Tries = 3;

    /// <param name="prepare">잴 때마다 부른다. 재료를 새로 만들어 데운 뒤 잴 일을 돌려준다. 바깥에서 만든 것을 나눠 쓰면 처음 한 번만 나는 할당을 놓친다.</param>
    public static void AssertNone(Func<Action> prepare) => Assert.Contains(0L, Measure(prepare));

    /// <summary>잰 값(바이트) 모두. 0 이 나오면 거기서 멈춘다.</summary>
    public static List<long> Measure(Func<Action> prepare)
    {
        var bytes = new List<long>();
        do
        {
            var work = prepare();
            long before = GC.GetAllocatedBytesForCurrentThread();
            work();
            bytes.Add(GC.GetAllocatedBytesForCurrentThread() - before);
        }
        while (bytes[^1] != 0 && bytes.Count < Tries);
        return bytes;
    }
}
