using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Assets;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Tests.Data;
using DiabloDefenceRemastered.Tests.Enemies;

namespace DiabloDefenceRemastered.Tests.Art;

/// <summary>모르덴의 몸 그림(한 시트 489장 × 여덟 방향)이 시뮬레이션 시계와 맞물려 빠짐없이, 거꾸로 돌지 않고 나오는지.</summary>
public sealed class MordenBodyTests
{
    private static readonly string Own = Path.Combine(RealData.RepoRoot(), "src", "DiabloDefenceRemastered", "OwnAssets");
    private static string Disk(string file) => Path.Combine(Own, file["own/".Length..]);

    [Fact]
    public void Clips_fill_the_sheet_without_gaps_or_overlaps()
    {
        int at = 0;
        foreach (var clip in new[]
        {
            MordenBody.Idle, MordenBody.Walk, MordenBody.Paw, MordenBody.Run, MordenBody.Dive, MordenBody.Turn, MordenBody.Hammer, MordenBody.Sweep, MordenBody.Crush,
            MordenBody.Spit, MordenBody.Spray, MordenBody.Feed, MordenBody.Rupture, MordenBody.Die, MordenBody.Leap, MordenBody.Sink, MordenBody.Emerge,
        })
        {
            Assert.Equal(at, clip.Start);
            at += clip.Count;
        }
        Assert.Equal(MordenBody.Frames, at);
        Assert.Equal(MordenBody.Frames, CryptSheet.Morden.Frames);
    }

    /// <summary>압축은 4×4 픽셀 단위다. 칸이 그 경계에 놓여야 옆 그림이 묻어나지 않는다.</summary>
    [Fact]
    public void Every_frame_is_drawn_in_all_eight_directions_on_block_boundaries()
    {
        var sheet = CryptSheet.Morden;
        var meta = SpriteMeta.Read(Disk(sheet.MetaFile));
        Assert.Empty(meta.Validate());
        var body = meta.Actions["combat"];
        Assert.Equal((8, sheet.Frames, new Int2(sheet.Width, sheet.Height)), (body.Directions, body.Frames, body.Cell));
        Assert.All(body.Rects, r => Assert.True(!r.IsEmpty && (r.X | r.Y | r.W | r.H) % 4 == 0, $"{r}"));
        for (int i = 0; i < meta.Pages.Count; i++) Assert.True(File.Exists(Disk(sheet.Page(i))), sheet.Page(i));
        var (_, width, height) = BlockImage.Unpack(File.ReadAllBytes(Disk(sheet.Page(meta.Pages.Count - 1))));
        Assert.Equal(meta.Pages[^1], new Int2(width, height));
    }

    [Theory]
    [InlineData(ClipKind.Walk)]
    [InlineData(ClipKind.Idle)]
    public void Walking_and_waiting_show_every_frame_in_order(ClipKind kind)
    {
        var t = Wp4Defs.World(RealArtDefs.Defs);
        var rot = Wp4Defs.Spawn(t, "rotfeast", t.Hero.Pos - Vector2.UnitX * 200);
        var set = rot.CurrentSprites;
        var clip = (kind == ClipKind.Walk ? set.Clips.Walk : set.Clips.Idle)!;
        float cycle = clip.Sprite.Def.Frames * (clip.FrameTime ?? set.FrameTime);
        rot.Anim.Play(kind, loop: true);
        var frames = new List<int>();
        for (float time = 0f; time < cycle; time += 1f / 240f)
        {
            rot.Anim.Time = time;
            int frame = MordenBody.Frame(rot, null, t.World.Tick);
            if (frames.Count == 0 || frames[^1] != frame) frames.Add(frame);
        }
        var body = kind == ClipKind.Walk ? MordenBody.Walk : MordenBody.Idle;
        Assert.Equal(Enumerable.Range(body.Start, body.Count), frames);
    }

    public static TheoryData<string, int> Attacks => new()
    {
        { "slam", 40 }, { "sweep", 40 }, { "crush", 40 }, { "spit", 150 }, { "belly_spray", 100 }, { "belly_rush", 230 }, { "pounce", 230 },
    };

    /// <summary>한 공격 안에서 그림은 앞으로만 가고, 여러 장을 건너뛰지 않는다. 달리기만 되풀이한다.</summary>
    [Theory, MemberData(nameof(Attacks))]
    public void An_attack_plays_forward_without_skipping(string id, int distance)
    {
        var t = Wp4Defs.World(RealArtDefs.Defs);
        t.Hero.Hp = t.Hero.MaxHp = 100000;
        var rot = Wp4Defs.Spawn(t, "rotfeast", t.Hero.Pos + Vector2.UnitX * distance, source: SpawnSource.Miniboss);
        BossKit.Ready(t, rot, id);
        var frames = new List<int>();
        for (int i = 0; i < 600 && rot.Action.Active; i++)
        {
            int frame = MordenBody.Frame(rot, BossWarningArt.Current(rot, includeRecovery: true), t.World.Tick);
            if (frames.Count == 0 || frames[^1] != frame) frames.Add(frame);
            t.Step();
        }
        Assert.False(rot.Action.Active);
        static bool Running(int frame) => frame >= MordenBody.Run.Start && frame < MordenBody.Run.Start + MordenBody.Run.Count;
        for (int i = 1; i < frames.Count; i++)
            if (!Running(frames[i]) && !Running(frames[i - 1])) Assert.InRange(frames[i] - frames[i - 1], 1, 2);
        Assert.True(frames.Count >= 28, $"{frames.Count}장");
    }

    [Fact]
    public void Only_leaps_lift_him_off_the_ground()
    {
        var t = Wp4Defs.World(RealArtDefs.Defs);
        t.Hero.Hp = t.Hero.MaxHp = 1000000;
        var rot = Wp4Defs.Spawn(t, "rotfeast", t.Hero.Pos + Vector2.UnitX * 200, source: SpawnSource.Miniboss);
        rot.Hp = rot.MaxHp * .45f;
        Assert.True(BossKit.StepUntil(t, () => rot.RuptureTick >= 0 && !rot.Action.Active, 400));
        var flown = new List<string>();
        foreach (var (id, distance) in BossKit.Repeated(rot).ToArray())
        {
            t.PlaceHero(rot.Pos - Vector2.UnitX * distance);
            BossKit.Ready(t, rot, id);
            float highest = 0f;
            for (int i = 0; i < 600 && rot.Action.Active; i++, t.Step()) highest = MathF.Max(highest, MordenBody.Height(rot) / rot.Def.Scale);
            Assert.InRange(highest, 0f, 50f);
            if (highest > 25f) flown.Add(id);
            else Assert.Equal(0f, highest);
        }
        Assert.Equal(["belly_rush", "pounce", "submerge"], flown.Order());
    }
}
