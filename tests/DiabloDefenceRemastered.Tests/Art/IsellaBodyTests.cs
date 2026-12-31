using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Tests.Data;
using DiabloDefenceRemastered.Tests.Enemies;
using Clip = DiabloDefenceRemastered.Core.Art.MordenBody.Clip;

namespace DiabloDefenceRemastered.Tests.Art;

/// <summary>이셀라의 몸(1페이즈의 힘없는 동작 한 벌과 광란부터의 동작 한 벌, 여덟 방향)이 시뮬레이션 시계와 맞물려 빠짐없이 나오고, 활과 단검의 자리표가 그림과 맞는지.</summary>
public sealed class IsellaBodyTests
{
    private static readonly Clip[] Clips =
    [
        IsellaBody.Idle, IsellaBody.Walk, IsellaBody.Back, IsellaBody.Fan, IsellaBody.Volley, IsellaBody.Snipe, IsellaBody.Leap, IsellaBody.Rain,
        IsellaBody.Ember, IsellaBody.Raise, IsellaBody.Frenzy, IsellaBody.Die, IsellaBody.Gone, IsellaBody.Drop,
        IsellaBody.Limp.Idle, IsellaBody.Limp.Walk, IsellaBody.Limp.Back, IsellaBody.Limp.Fan, IsellaBody.Limp.Volley, IsellaBody.Limp.Snipe, IsellaBody.Limp.Leap,
        IsellaBody.Limp.Rain, IsellaBody.Limp.Ember, IsellaBody.Limp.Raise, IsellaBody.Limp.Gone, IsellaBody.Limp.Drop,
    ];

    private static bool In(Clip clip, int frame) => frame >= clip.Start && frame < clip.Start + clip.Count;

    [Fact]
    public void Clips_fill_the_sheet_without_gaps_or_overlaps()
    {
        int at = 0;
        foreach (var clip in Clips)
        {
            Assert.Equal(at, clip.Start);
            at += clip.Count;
        }
        Assert.Equal(IsellaBody.Frames, at);
        Assert.Equal(IsellaBody.Frames, CryptSheet.Isella.Frames);
    }

    private static Enemy Archer(TestWorld t, float distance = 200f, Vector2? side = null) =>
        Wp4Defs.Spawn(t, "blackash", t.Hero.Pos + (side ?? Vector2.UnitX) * distance, source: SpawnSource.Miniboss);

    [Theory]
    [InlineData(ClipKind.Idle, 0, 0)]
    [InlineData(ClipKind.Walk, 1, 0)]
    [InlineData(ClipKind.Walk, -1, 0)]
    [InlineData(ClipKind.Idle, 0, 1)]
    [InlineData(ClipKind.Walk, 1, 1)]
    [InlineData(ClipKind.Walk, -1, 1)]
    public void Waiting_and_both_ways_of_walking_show_every_frame_in_order(ClipKind kind, int ahead, int phase)
    {
        var t = Wp4Defs.World(RealArtDefs.Defs);
        var archer = Archer(t);
        // 겨눈 채 물러나면 뒷걸음질 그림을 쓴다.
        archer.Vel = archer.Facing * (62f * ahead);
        archer.PhaseIdx = phase;
        var moves = IsellaBody.Of(archer);
        var set = archer.CurrentSprites;
        var clip = (kind == ClipKind.Walk ? set.Clips.Walk : set.Clips.Idle)!;
        float cycle = clip.Sprite.Def.Frames * (clip.FrameTime ?? set.FrameTime);
        archer.Anim.Play(kind, loop: true);
        var frames = new List<int>();
        // 시계가 되감기는 동안 힘없는 대기는 한 번, 절반 길이인 절도 있는 대기는 두 번 돈다.
        for (float time = 0f; time < cycle; time += 1f / 240f)
        {
            archer.Anim.Time = time;
            int frame = IsellaBody.Frame(archer, null, t.World.Tick);
            if (frames.Count == 0 || frames[^1] != frame) frames.Add(frame);
        }
        var body = kind == ClipKind.Idle ? moves.Idle : ahead > 0 ? moves.Walk : moves.Back;
        int rounds = kind == ClipKind.Idle && phase == 1 ? 2 : 1;
        Assert.Equal(Enumerable.Repeat(Enumerable.Range(body.Start, body.Count), rounds).SelectMany(r => r), frames);
        Assert.Equal(body.Count * rounds * IsellaBody.F, cycle, 3);
    }

    /// <summary>광란에 든 이셀라. 폭발이 끝난 직후라 바로 다음 공격을 고를 수 있다.</summary>
    private static void Enrage(TestWorld t, Enemy archer)
    {
        archer.Hp = archer.MaxHp * .49f;
        Assert.True(BossKit.StepUntil(t, () => archer.PhaseIdx == 1 && BossWarningArt.Current(archer)?.Def.Id == "frenzy", 60));
        Assert.True(BossKit.StepUntil(t, () => !archer.Action.Active, 420));
    }

    private static List<int> Play(TestWorld t, Enemy archer)
    {
        var frames = new List<int>();
        for (int i = 0; i < 900 && archer.Action.Active; i++)
        {
            // 화면은 방금 처리한 틱을 읽는다.
            int frame = IsellaBody.Frame(archer, BossWarningArt.Current(archer, includeRecovery: true), t.World.Tick - 1);
            if (frames.Count == 0 || frames[^1] != frame) frames.Add(frame);
            t.Step();
        }
        Assert.False(archer.Action.Active);
        return frames;
    }

    public static TheoryData<string, int, bool> Attacks => new()
    {
        { "fire_fan", 160, false }, { "volley", 220, false }, { "piercing_shot", 300, false }, { "fire_rain", 220, false }, { "fire_trap", 220, false },
        { "backstep", 60, false }, { "ambush", 220, false },
        { "fire_fan", 120, true }, { "blazing_volley", 150, true }, { "piercing_shot", 220, true }, { "fire_rain", 150, true }, { "fire_trap", 150, true }, { "ambush", 150, true },
    };

    /// <summary>한 공격 안에서 그림은 앞으로만 가고 여러 장을 건너뛰지 않는다. 다섯 발을 넘는 연사는 가운데 발을 되풀이하고, 사라졌다 나타나면 다른 묶음으로 이어진다.</summary>
    [Theory, MemberData(nameof(Attacks))]
    public void An_attack_plays_forward_without_skipping(string id, int distance, bool enraged)
    {
        var t = Wp4Defs.World(RealArtDefs.Defs);
        t.Hero.Hp = t.Hero.MaxHp = 100000;
        var archer = Archer(t, distance);
        if (enraged)
        {
            Enrage(t, archer);
            t.PlaceHero(archer.Pos - Vector2.UnitX * distance);
        }
        BossKit.Ready(t, archer, id);
        var frames = Play(t, archer);
        var moves = IsellaBody.Of(archer);
        int again = 0;
        for (int i = 1; i < frames.Count; i++)
        {
            var (from, to) = (frames[i - 1], frames[i]);
            if (In(moves.Gone, from) && In(moves.Drop, to) || In(moves.Drop, from) && In(moves.Gone, to)) again++;
            else if (enraged && id is "blazing_volley" or "piercing_shot" && to < from) again++;
            else Assert.InRange(to - from, 1, 2);
        }
        // 연사는 두 번 되돌아가고, 저격은 두 번 옮겨 쏘며, 내려찍기는 사라짐과 내려옴이 번갈아 온다.
        Assert.Equal((id, enraged) switch { ("ambush", false) => 1, ("ambush", true) => 5, ("piercing_shot" or "blazing_volley", true) => 2, _ => 0 }, again);
        Assert.True(frames.Count >= 17, $"{frames.Count}장");
    }

    [Fact]
    public void Only_leaping_attacks_lift_her_and_she_always_comes_back_down()
    {
        var t = Wp4Defs.World(RealArtDefs.Defs);
        t.Hero.Hp = t.Hero.MaxHp = 1000000;
        var archer = Archer(t);
        foreach (var (id, distance) in new[] { ("backstep", 60f), ("fire_fan", 160f), ("volley", 220f), ("piercing_shot", 300f), ("fire_rain", 220f), ("ambush", 220f) })
        {
            t.PlaceHero(archer.Pos - Vector2.UnitX * distance);
            float warning = BossKit.Ready(t, archer, id).Def.Telegraph!.Time, highest = 0f, last = 0f;
            for (int i = 0; i < 600 && archer.Action.Active; i++, t.Step()) highest = MathF.Max(highest, last = IsellaBody.Height(archer, warning) / archer.Def.Scale);
            Assert.Equal(0f, last, 3);
            Assert.Equal(id is "backstep" or "ambush", highest > 25f);
            if (id is not ("backstep" or "ambush")) Assert.Equal(0f, highest);
        }
    }

    [Fact]
    public void She_fades_only_while_she_vanishes()
    {
        var t = Wp4Defs.World(RealArtDefs.Defs);
        t.Hero.Hp = t.Hero.MaxHp = 1000000;
        var archer = Archer(t);
        float warning = BossKit.Ready(t, archer, "ambush").Def.Telegraph!.Time, faintest = 1f;
        Assert.Equal(1f, IsellaBody.Solid(archer, warning));
        for (int i = 0; i < 600 && archer.Action.Active; i++, t.Step())
        {
            float solid = IsellaBody.Solid(archer, warning);
            faintest = MathF.Min(faintest, solid);
            if (archer.Action is { Stage: 1, Sub: CinderDrop.Hidden }) Assert.Equal(0f, solid, 3);
            if (archer.Action is { Stage: 1, Sub: CinderDrop.Dropping }) Assert.Equal(1f, solid);
        }
        Assert.Equal(0f, faintest, 3);
    }

    /// <summary>여덟 방향 모두 시위에 걸린 화살이 겨눈 쪽을 향한다. 자리표가 그림의 방향 순서와 어긋나면 여기서 드러난다.</summary>
    [Fact]
    public void The_drawn_arrow_points_where_she_aims()
    {
        var t = Wp4Defs.World(RealArtDefs.Defs);
        var archer = Archer(t);
        for (int d = 0; d < 8; d++)
        {
            archer.Facing = FacingMath.FromColumn(d, 8);
            foreach (var clip in new[] { IsellaBody.Fan, IsellaBody.Volley, IsellaBody.Snipe, IsellaBody.Limp.Fan, IsellaBody.Limp.Volley, IsellaBody.Limp.Snipe })
            {
                int full = clip.At(-.002f);
                var arrow = IsellaBody.Offset(archer, full, IsellaBody.Spot.Tip) - IsellaBody.Offset(archer, full, IsellaBody.Spot.Nock);
                Assert.InRange(BossKit.Between(arrow, archer.Facing), 0f, 24f);
            }
        }
    }

    /// <summary>단검이 지나온 길은 그림의 칼끝을 모두 지난다. 장 사이만 호로 잇는다.</summary>
    [Fact]
    public void The_blade_trail_passes_through_every_drawn_blade_tip()
    {
        var t = Wp4Defs.World(RealArtDefs.Defs);
        var archer = Archer(t);
        for (int d = 0; d < 8; d++)
        {
            archer.Facing = FacingMath.FromColumn(d, 8);
            foreach (var drop in new[] { IsellaBody.Drop, IsellaBody.Limp.Drop })
            for (int frame = drop.Start + 3; frame < drop.Start + drop.Count; frame++)
            {
                Assert.InRange(Vector2.Distance(IsellaBody.Swing(archer, frame, 0f), IsellaBody.Offset(archer, frame, IsellaBody.Spot.Blade)), 0f, .5f);
                Assert.InRange(Vector2.Distance(IsellaBody.Swing(archer, frame, 1f), IsellaBody.Offset(archer, frame - 1, IsellaBody.Spot.Blade)), 0f, .5f);
                Assert.InRange(IsellaBody.SwingReach(frame, 3), 0, 3);
            }
        }
    }
}
