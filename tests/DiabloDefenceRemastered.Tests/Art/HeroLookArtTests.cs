using DiabloDefenceRemastered.Core.Art;

namespace DiabloDefenceRemastered.Tests.Art;

/// <summary>
/// 주인공 겉모습 아홉 벌(v0.9.1 V10, 설계서 6.19 "주인공 겉모습", 단계 2 wp5): 실제 <c>heroes/sorcerer.json</c> 의 <c>looks</c>·<c>look</c> 과 <c>sprites/hero.json</c> 의 묶음,
/// 그리기의 묶음 고르기(<see cref="HeroLookArt"/> — 없는 키 → <c>look</c> → 직업 묶음).
/// </summary>
public class HeroLookArtTests
{
    private static readonly string[] Keys = ["ln", "lu", "lt", "mn", "mu", "mt", "hn", "hu", "ht"];

    [Theory]
    [InlineData(ClipKind.Idle, 16, 1.6f)]
    [InlineData(ClipKind.Walk, 16, .928f)]
    [InlineData(ClipKind.Run, 16, 1.04f)]
    [InlineData(ClipKind.Channel, 12, .6f)]
    [InlineData(ClipKind.Die, 40, 2f)]
    [InlineData(ClipKind.CastFire, 16, .8f)]
    [InlineData(ClipKind.CastLightning, 16, .8f)]
    [InlineData(ClipKind.CastMagic, 16, .8f)]
    public void HeroCadence_KeepsBaseClipDuration(ClipKind kind, int frames, float duration)
    {
        var main = RealArtDefs.Defs.HeroClasses.Get("sorcerer").Sprites.Def;
        var clip = main.Clips.Get(kind)!;
        Assert.Equal(frames, clip.Sprite.Def.Frames);
        Assert.Equal(duration, frames * (clip.FrameTime ?? main.FrameTime), 5);
    }

    [Fact]
    public void RealSorcerer_NineKeys_EachSetSameTimingAsClassSet()
    {
        var defs = RealArtDefs.Defs;
        var sorc = defs.HeroClasses.Get("sorcerer");
        Assert.Equal(Keys.Order(StringComparer.Ordinal), sorc.Looks.Keys.Order(StringComparer.Ordinal));
        Assert.Equal("lt", sorc.Look);
        var main = sorc.Sprites.Def;
        foreach (var key in Keys)
        {
            var set = sorc.Looks[key].Def;
            Assert.Equal($"set_sorcerer_{key}", set.Id);
            Assert.Equal(main.FrameTime, set.FrameTime);
            Assert.Equal(main.BaseSpeed, set.BaseSpeed);
            Assert.Equal(main.BodyHeight, set.BodyHeight);
            // 동작 시간이 묶음마다 같다(시뮬레이션은 직업 묶음 하나만 본다 — 6.19): 클립마다 프레임 수·프레임 시간·이벤트 프레임
            foreach (var kind in Enum.GetValues<ClipKind>())
            {
                var a = main.Clips.Get(kind);
                var b = set.Clips.Get(kind);
                Assert.Equal(a is null, b is null);
                if (a is null || b is null) continue;
                Assert.Equal(a.Sprite.Def.Frames, b.Sprite.Def.Frames);
                Assert.Equal(a.Sprite.Def.Directions, b.Sprite.Def.Directions);
                Assert.Equal(a.FrameTime, b.FrameTime);
                Assert.Equal(a.EventFrame, b.EventFrame);
            }
            // 지팡이 주인공(2026-12-03): 아홉 벌 모두 같은 보라 지팡이 한 벌(대기·걷기·시전·채널·사망)
            const string file = "own/heroes/staff_unified.png";
            Assert.Equal(file, set.Clips.Walk!.Sprite.Def.File);
            Assert.Equal(file, set.Clips.CastFire!.Sprite.Def.File);
            Assert.Equal(file, set.Clips.Die!.Sprite.Def.File);
            Assert.Equal(file, set.Clips.Channel!.Sprite.Def.File);
            Assert.Equal("run", set.Clips.Run!.Sprite.Def.Action);
            Assert.Equal("dash", set.Clips.Dash!.Sprite.Def.Action);
            Assert.Equal(8, set.Clips.Dash.Sprite.Def.Frames);
            Assert.Equal(main.Clips.CastFire!.Phases, set.Clips.CastFire.Phases);
        }
    }

    [Fact]
    public void Pick_KeyThenLookThenClassSet()
    {
        var defs = RealArtDefs.Defs;
        var sorc = defs.HeroClasses.Get("sorcerer");
        Assert.Equal("set_sorcerer_mu", HeroLookArt.Pick(sorc, "mu", _ => true).Id);
        Assert.Equal("set_sorcerer_lt", HeroLookArt.Pick(sorc, "zz", _ => true).Id);                       // 없는 키 → look
        Assert.Equal("set_sorcerer_lt", HeroLookArt.Pick(sorc, "hn", s => s.Id != "set_sorcerer_hn").Id);   // 못 그리는 벌 → look
        Assert.Equal("set_sorcerer", HeroLookArt.Pick(sorc, "hn", _ => false).Id);                          // look 도 못 그리면 직업 묶음

        // 시작 겉모습(장비 없음) = ln(기획 34절 — 맨손 벌)
        var hero = new Hero();
        hero.Reset();
        Assert.Equal(HeroLook.Start, HeroLook.Key(hero.Equipment, defs));
        Assert.Equal("set_sorcerer_ln", HeroLookArt.Pick(sorc, hero, defs, _ => true).Id);

        // looks 가 빈 직업(대체 데이터)은 늘 직업 묶음
        var bare = sorc with { Looks = new Dictionary<string, DefRef<SpriteSetDef>>() };
        Assert.Equal("set_sorcerer", HeroLookArt.Pick(bare, "mu", _ => true).Id);
    }
}
