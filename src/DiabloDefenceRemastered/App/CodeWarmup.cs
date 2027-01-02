using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace DiabloDefenceRemastered.App;

/// <summary>
/// 게임 코드를 로딩 동안 뒤에서 미리 컴파일한다. .NET 은 처음 부르는 함수를 그 자리에서 컴파일하는데, 첫 적들이 한꺼번에 죽는 장처럼
/// 처음 쓰는 이펙트가 몰리면 한 장에서만 16ms 를 넘겼다(2027-01-02 측정). 함수를 부르지는 않으므로 게임 상태는 바뀌지 않는다.
/// 쓰는 형식마다 따로 컴파일하는 제네릭은 미리 알 수 없어 빠진다.
/// </summary>
internal static class CodeWarmup
{
    private const BindingFlags Own = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    public static void Start(IAppLog log) =>
        new Thread(() => Run(log)) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "CodeWarmup" }.Start();

    private static void Run(IAppLog log)
    {
        // 못 해도 예전처럼 처음 부를 때 컴파일할 뿐이다. 로딩 중에 게임을 꺼 로그가 먼저 닫히는 경우까지 여기서 막는다.
        try
        {
            var start = Stopwatch.GetTimestamp();
            var (done, failed) = (0, 0);
            foreach (var assembly in new[] { typeof(World).Assembly, typeof(CodeWarmup).Assembly })
                foreach (var method in Methods(assembly))
                    try { RuntimeHelpers.PrepareMethod(method.MethodHandle); done++; }
                    catch (Exception) { failed++; }
            log.Info(string.Create(CultureInfo.InvariantCulture,
                $"WARMUP methods={done} failed={failed} ms={Stopwatch.GetElapsedTime(start).TotalMilliseconds:0}"));
        }
        catch (Exception) { }
    }

    /// <summary>미리 컴파일할 수 있는 함수와 생성자. 정적 생성자는 처음 쓰일 때 한 번 도는 것이라 그대로 둔다.</summary>
    private static IEnumerable<MethodBase> Methods(Assembly assembly) =>
        from type in assembly.GetTypes()
        where !type.ContainsGenericParameters
        from method in type.GetMethods(Own).Concat<MethodBase>(type.GetConstructors(Own))
        where !method.IsAbstract && !method.ContainsGenericParameters && method is not ConstructorInfo { IsStatic: true }
            && (method.Attributes & MethodAttributes.PinvokeImpl) == 0
            && (method.MethodImplementationFlags & (MethodImplAttributes.InternalCall | MethodImplAttributes.Runtime)) == 0
        select method;
}
