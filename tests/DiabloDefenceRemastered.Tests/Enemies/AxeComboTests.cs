using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Assets;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Tests.Data;
using DiabloDefenceRemastered.Tests.Sim;

namespace DiabloDefenceRemastered.Tests.Enemies;

/// <summary>도끼 해골의 원투쓰리: 그림과 궤적이 읽는 도끼 표대로 맞고, 보고 피할 수 있는지.</summary>
public sealed class AxeComboTests
{
    private static IEnumerable<Vector2> Directions() =>
        Enumerable.Range(0, 16).Select(i => MathX.FromAngle(i * MathF.PI / 8f));

    private static (TestWorld World, Enemy Bones) Duel(Vector2 dir, float distance, bool presentation = false)
    {
        var t = Wp4Defs.World(Wp4Data.Defs, presentation: presentation);
        t.Hero.Hp = t.Hero.MaxHp = 10000;
        var e = Wp4Defs.Spawn(t, "skeleton", t.Hero.Pos - dir * distance);
        e.Life = LifeState.Active;
        return (t, e);
    }

    /// <summary>연타가 끝날 때까지 돌리며 닳은 체력을 때린 시각과 함께 적는다.</summary>
    private static List<(float Time, float Lost)> Fight(TestWorld t, Enemy e, Action<float>? move = null)
    {
        t.Step(2);
        Assert.True(e.Action.Active, $"{Vector2.Distance(t.Hero.Pos, e.Pos)}");
        var hits = new List<(float, float)>();
        for (int i = 0; i < 200 && e.Action.Active; i++)
        {
            float hp = t.Hero.Hp, time = e.Action.T;
            t.Hero.InvulnTime = 0f;
            move?.Invoke(time);
            t.Step();
            if (t.Hero.Hp < hp) hits.Add((time, hp - t.Hero.Hp));
        }
        Assert.False(e.Action.Active);
        return hits;
    }

    [Fact]
    public void Standing_still_takes_two_light_cuts_and_one_heavy_chop_from_every_side()
    {
        foreach (var dir in Directions())
            foreach (float u in new[] { 0f, .5f, .97f })
            {
                float near = 26f, far = BoneAxe.Approach(dir, 1f);
                var (t, e) = Duel(dir, near + (MathF.Max(near + 1f, far) - near) * u);
                var hits = Fight(t, e);
                Assert.True(hits.Count == 3, $"{dir} {u}: {string.Join(' ', hits)}");
                Assert.True(hits[2].Lost > hits[0].Lost * 2 && hits[0].Lost == hits[1].Lost, string.Join(' ', hits));
                for (int i = 0; i < 3; i++) Assert.InRange(hits[i].Time, BoneAxe.Of(i).On - .05f, BoneAxe.Of(i).Off + .05f);
                Assert.True(Vector2.Distance(t.Hero.Pos, e.Pos) >= t.Hero.Radius + e.Radius - 1f, $"{dir} {Vector2.Distance(t.Hero.Pos, e.Pos)}");
            }
    }

    [Fact]
    public void Seeing_the_wind_up_and_walking_back_avoids_every_strike()
    {
        foreach (var dir in Directions())
        {
            var (t, e) = Duel(dir, MathF.Max(27f, BoneAxe.Approach(dir, 1f)) * .97f);
            // 감아 드는 것을 0.2초 보고 나서 걸어 물러난다.
            var hits = Fight(t, e, time => { if (time > .2f) t.Hero.Pos += dir * (t.Hero.MoveSpeed * World.Dt); });
            Assert.True(hits.Count == 0, $"{dir} 걸음 {t.Hero.MoveSpeed}: {string.Join(' ', hits)}");
        }
    }

    [Fact]
    public void Rolling_behind_the_heavy_wind_up_leaves_it_chopping_the_floor()
    {
        foreach (var dir in Directions())
        {
            var (t, e) = Duel(dir, 30f);
            var hits = Fight(t, e, time => { if (time is > 1.3f and < 1.33f) t.Hero.Pos = e.Pos - e.Action.Dir * 45f; });
            Assert.DoesNotContain(hits, h => h.Time > 1.3f);
        }
    }

    [Theory]
    [InlineData(.45f, 1)]   // 1타를 휘두르는 중에 멀어지면 그 타는 마저 휘두른다
    [InlineData(.9f, 2)]
    [InlineData(1.2f, 2)]
    public void A_target_that_gets_far_away_ends_the_combo_between_swings(float away, int swings)
    {
        foreach (var dir in Directions())
        {
            var (t, e) = Duel(dir, 30f, presentation: true);
            t.Step(2);
            int ticks = 0;
            float last = 0f;
            for (; ticks < 200 && e.Action.Active; ticks++)
            {
                if (e.Action.Sub != AxeCombo.Lowering && e.Action.T > away) t.Hero.Pos = e.Pos + dir * 170f;
                if (e.Action.Sub == AxeCombo.Lowering && last == 0f) last = e.Action.DashLength;
                t.Step();
            }
            Assert.Equal(swings, t.World.Presentation.Cues.AsSpan().ToArray().Count(c => c.Kind == CueKind.EnemyAttack && c.Source == e.Id));
            Assert.True(BoneAxe.Aiming(last), $"{dir} {last}");
            Assert.True(ticks < (away + .6f) * 60f + 10f, $"{dir} {ticks}");
            // 다 내리면 곧 쫓아온다.
            float gap = Vector2.Distance(t.Hero.Pos, e.Pos);
            t.Step(30);
            Assert.True(Vector2.Distance(t.Hero.Pos, e.Pos) < gap - 20f, $"{dir}");
        }
    }

    [Fact]
    public void Walking_away_all_along_calls_off_the_heavy_chop()
    {
        foreach (var dir in Directions())
        {
            var (t, e) = Duel(dir, MathF.Max(27f, BoneAxe.Approach(dir, 1f)) * .8f, presentation: true);
            bool gaveUp = false, walking = false;
            Fight(t, e, time =>
            {
                gaveUp |= e.Action.Sub == AxeCombo.Lowering;
                if (walking |= time > .2f) t.Hero.Pos += dir * (t.Hero.MoveSpeed * World.Dt);
            });
            Assert.True(gaveUp, $"{dir}");
            Assert.InRange(t.World.Presentation.Cues.AsSpan().ToArray().Count(c => c.Kind == CueKind.EnemyAttack && c.Source == e.Id), 1, 2);
        }
    }

    [Fact]
    public void Stepping_just_out_of_reach_still_draws_the_whole_combo()
    {
        foreach (var dir in Directions())
        {
            var (t, e) = Duel(dir, 30f);
            float start = 0f;
            var hits = Fight(t, e, time =>
            {
                start = MathF.Max(start, time);
                Assert.NotEqual(AxeCombo.Lowering, e.Action.Sub);
                float reach = BoneAxe.Lost(MathF.Min(time, 1.4f), dir, 1f, t.Hero.Radius) - 4f;
                if (time > .5f) t.Hero.Pos = e.Pos + dir * reach;
            });
            Assert.True(start > 2.5f, $"{dir} {start}");
            Assert.DoesNotContain(hits, h => h.Time > .6f);
        }
    }

    [Fact]
    public void The_drawn_trail_ends_past_what_the_blade_touches()
    {
        foreach (var dir in Directions())
            for (int strike = 0; strike < BoneAxe.Strikes - 1; strike++)   // 막타는 돌이 튀는 만큼 조금 더 넓다
            {
                BoneAxe.Pose(BoneAxe.Of(strike).Peak, dir, 1f, out var grip, out var tip, out _);
                var beyond = tip.Floor + Vector2.Normalize(tip.Floor - grip.Floor) * 22f;
                Assert.False(BoneAxe.Touches(Vector2.Zero, 1f, dir, strike, BoneAxe.Of(strike).Peak - .001f, BoneAxe.Of(strike).Peak, beyond + new Vector2(0f, 4f), 14f), $"{dir} {strike}");
                Assert.True(BoneAxe.Touches(Vector2.Zero, 1f, dir, strike, BoneAxe.Of(strike).Peak - .001f, BoneAxe.Of(strike).Peak, tip.Floor + new Vector2(0f, 4f), 14f), $"{dir} {strike}");
            }
    }

    [Fact]
    public void Every_frame_is_held_for_two_ticks_and_each_strike_sounds_once()
    {
        var (t, e) = Duel(Vector2.UnitX, 60f, presentation: true);
        t.Step(2);
        var frames = new List<int>();
        for (int i = 0; i < 200 && e.Action.Active; i++)
        {
            var pose = CryptCombatArt.Sample(e, null, t.World.Tick);
            Assert.Same(CryptSheet.BoneCombo, pose.Sheet);
            frames.Add(pose.Index);
            t.Step();
        }
        var runs = frames.GroupBy(f => f).ToArray();
        Assert.Equal(CryptSheet.BoneCombo.Frames, runs.Length);
        Assert.All(runs.Skip(1).SkipLast(1), r => Assert.Equal(2, r.Count()));
        Assert.Equal(frames.Order(), frames);
        Assert.Equal(3, t.World.Presentation.Cues.AsSpan().ToArray().Count(c => c.Kind == CueKind.EnemyAttack && c.Source == e.Id));
    }

    [Fact]
    public void The_sheet_holds_every_frame_in_eight_directions_on_block_boundaries()
    {
        var own = Path.Combine(RealData.RepoRoot(), "src", "DiabloDefenceRemastered", "OwnAssets");
        var sheet = CryptSheet.BoneCombo;
        string Disk(string file) => Path.Combine(own, file["own/".Length..]);
        var meta = SpriteMeta.Read(Disk(sheet.MetaFile));
        Assert.Empty(meta.Validate());
        var body = meta.Actions["combat"];
        Assert.Equal((8, sheet.Frames, new Int2(sheet.Width, sheet.Height)), (body.Directions, body.Frames, body.Cell));
        Assert.All(body.Rects, r => Assert.True(!r.IsEmpty && (r.X | r.Y | r.W | r.H) % 4 == 0, $"{r}"));
        for (int i = 0; i < meta.Pages.Count; i++) Assert.True(File.Exists(Disk(sheet.Page(i))), sheet.Page(i));
    }
}
