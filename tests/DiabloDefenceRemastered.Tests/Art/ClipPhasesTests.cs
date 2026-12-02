using DiabloDefenceRemastered.Core.Assets;

namespace DiabloDefenceRemastered.Tests.Art;

/// <summary>
/// 시전 단계 재생(2026-12-03 지팡이 주인공 — <see cref="ClipPhases"/>, docs/hero-staff-sprite-spec.md 3.3): 들어 올림 → 모으기 되풀이 → 발사 프레임이 발사 시각 → 마무리,
/// 짧은 시전은 들어 올림 앞부분을 건너뜀. 원화 메타의 <c>phases</c>·<c>tips</c> 읽기·검사.
/// </summary>
public class ClipPhasesTests
{
    private const float Ft = 0.05f;
    private static readonly ClipPhases Cast = new() { Windup = new Int2(1, 4), Charge = new Int2(5, 8), Release = 10, Recover = new Int2(11, 16) };

    [Fact]
    public void LongCast_WindupThenChargeLoops_ThrustJustBeforeRelease_ReleaseAtCastTime()
    {
        const float total = 0.8f;   // 들어 올림 0.2 + 모으기 0.55 + 내지름 0.05
        Assert.Equal(1, Cast.Frame(0f, total, Ft, loop: false));
        Assert.Equal(4, Cast.Frame(0.19f, total, Ft, loop: false));
        Assert.Equal(5, Cast.Frame(0.21f, total, Ft, loop: false));
        Assert.Equal(8, Cast.Frame(0.36f, total, Ft, loop: false));
        Assert.Equal(5, Cast.Frame(0.41f, total, Ft, loop: false));   // 모으기 되풀이 8 → 5
        Assert.Equal(9, Cast.Frame(0.76f, total, Ft, loop: false));   // 발사 0.05초 전 내지름
        Assert.Equal(10, Cast.Frame(0.8f, total, Ft, loop: false));   // 발사 틱 = 10번
        Assert.Equal(11, Cast.Frame(0.86f, total, Ft, loop: false));
        Assert.Equal(16, Cast.Frame(5f, total, Ft, loop: false));     // 끝나면 마지막에 머묾
        Assert.Equal(0.35f, Cast.Tail(Ft), 4);                         // 10..16
    }

    [Fact]
    public void ShortCast_SkipsFrontOfWindup_NoCharge_StillReleasesOnFrame10()
    {
        const float total = 0.15f;  // 들어 올림 + 내지름 0.25 보다 짧음 → 앞 0.1초(2칸) 건너뜀
        Assert.Equal(3, Cast.Frame(0f, total, Ft, loop: false));
        Assert.Equal(4, Cast.Frame(0.06f, total, Ft, loop: false));
        Assert.Equal(9, Cast.Frame(0.11f, total, Ft, loop: false));
        Assert.Equal(10, Cast.Frame(0.15f, total, Ft, loop: false));
        Assert.Equal(10, Cast.Frame(0f, 0f, Ft, loop: false));          // 곧바로 쏘는 주문
    }

    [Fact]
    public void FasterCast_SameRelease_LessCharge()
    {
        // 캐스팅 속도가 시전 시간을 줄여도 들어 올림·마무리 속도는 그대로, 모으기만 줄어 발사는 늘 10번
        foreach (var total in new[] { 1.0f, 0.6f, 0.3f, 0.25f })
        {
            Assert.Equal(10, Cast.Frame(total, total, Ft, loop: false));
            Assert.Equal(9, Cast.Frame(total - 0.01f, total, Ft, loop: false));
        }
    }

    [Fact]
    public void Loop_UsesLoopRange_ElseCharge()
    {
        var channel = new ClipPhases { Loop = new Int2(1, 6) };
        Assert.Equal(1, channel.Frame(0f, 0f, Ft, loop: true));
        Assert.Equal(6, channel.Frame(0.26f, 0f, Ft, loop: true));
        Assert.Equal(1, channel.Frame(0.31f, 0f, Ft, loop: true));
        Assert.Equal(5, Cast.Frame(0.21f, 0f, Ft, loop: true));         // 시전 단계로 되풀이하면 모으기 구간
    }

    [Fact]
    public void Validate_RangesAndOrder()
    {
        Assert.Empty(Cast.Validate(16));
        Assert.NotEmpty(Cast.Validate(12));                                                    // recover 16 > 12
        Assert.NotEmpty((Cast with { Release = 8 }).Validate(16));                            // 모으기 안
        Assert.NotEmpty(new ClipPhases { Windup = new Int2(1, 4) }.Validate(16));             // 단계가 모자람
    }

    [Fact]
    public void Meta_ReadsPhasesAndTips_DownscaleKeepsLogicalTips()
    {
        const string json = """
        { "format": 3, "scale": 4, "pages": [[64, 32]],
          "actions": { "cast": { "cell": [32, 32], "directions": 1, "frames": 2,
            "phases": { "loop": [1, 2] },
            "tips": [[-12.5, -70], [3, -64.25]],
            "rects": [[0, 0, 0, 32, 32, 0, 0], [0, 32, 0, 32, 32, 0, 0]] } } }
        """;
        var meta = SpriteMeta.Parse(json);
        Assert.Empty(meta.Validate());
        var cast = meta.Actions["cast"];
        Assert.Equal(new Int2(1, 2), cast.Phases!.Loop);
        Assert.True(cast.TryTip(0, 2, out var tip));
        Assert.Equal(new Vector2(3f, -64.25f), tip);
        var half = meta.Downscale(2).Actions["cast"];
        Assert.True(half.TryTip(0, 1, out var same));
        Assert.Equal(new Vector2(-12.5f, -70f), same);
        Assert.False(cast.TryTip(0, 3, out _));
        Assert.NotEmpty((meta with { Actions = new Dictionary<string, SpriteMetaAction> { ["cast"] = cast with { Tips = [tip] } } }).Validate());
    }
}
