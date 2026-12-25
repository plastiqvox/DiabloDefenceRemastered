using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Assets;
using DiabloDefenceRemastered.Core.Sim.Combat;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Tests.Data;
using DiabloDefenceRemastered.Tests.Sim;

namespace DiabloDefenceRemastered.Tests.Enemies;

/// <summary>좀비: 팔과 입이 닿을 때만 맞는지, 보고 피할 수 있는지, 처음 쓰러진 뒤 기어오는지.</summary>
public sealed class ZombieMaulTests
{
    private const float Near = 28f;

    private static IEnumerable<Vector2> Directions() =>
        Enumerable.Range(0, 16).Select(i => MathX.FromAngle(i * MathF.PI / 8f));

    private static (TestWorld World, Enemy Zombie) Duel(Vector2 dir, float distance, bool presentation = false)
    {
        var t = Arena(presentation);
        t.Hero.Hp = t.Hero.MaxHp = 10000;
        var e = Wp4Defs.Spawn(t, "zombie", t.Hero.Pos - dir * distance);
        e.Life = LifeState.Active;
        return (t, e);
    }

    /// <summary>쓰러짐과 붙들기는 실제 피해 계산이 정하므로 가짜 피해 대신 그것을 넣는다.</summary>
    private static TestWorld Arena(bool presentation)
    {
        var m = new ModuleContext();
        new EnemyModule().Register(m);
        m.AddWorldInstaller((w, b) =>
        {
            w.Nav = new StraightNav(w.MapSize) { HeroPos = () => w.Hero.Pos };
            w.Spatial = new BruteForceSpatial(w);
            w.Spawner = new RecordingSpawner(w);
            w.Hero.MoveSpeed = 95f;
            b.Add(SimPhase.Locomotion, new FakeMotion());
            b.Add(SimPhase.DamageResolve, new DamageResolveSystem());
            b.Add(SimPhase.Pickups, new FakePickups());
        });
        return new TestWorldBuilder().WithDefs(Wp4Data.Defs).WithSeed(1).WithPresentation(presentation).WithModules(m).Build();
    }

    private static ZombieMove Move(Enemy e) => (ZombieMove)e.Action.Sub;

    /// <summary>덮치기를 시작하는 거리. 바닥이 세로로 눌려 있어 위아래로는 짧다.</summary>
    private static float LungeGap(Vector2 dir) => (82f * ZombieBody.Squash(dir) + 9f) * .97f;

    /// <summary>다음 공격 하나가 끝날 때까지 돌리며 맞은 때를 적는다.</summary>
    private static List<float> Fight(TestWorld t, Enemy e, ZombieMove first, Action<float>? act = null)
    {
        Assert.True(BossKit.StepUntil(t, () => e.Action.Active && Move(e) != ZombieMove.Feign, 400));
        Assert.Equal(first, Move(e));
        var hits = new List<float>();
        for (int i = 0; i < 400 && e.Action.Active; i++)
        {
            float hp = t.Hero.Hp, time = e.Action.T;
            t.Hero.InvulnTime = 0f;
            act?.Invoke(time);
            t.Step();
            if (t.Hero.Hp < hp) hits.Add(time);
        }
        Assert.False(e.Action.Active);
        return hits;
    }

    private static void Topple(TestWorld t, Enemy e, float over = 0f)
    {
        t.World.Damage.ToEnemy(e.Id, e.Hp + e.Armor + over, 0f, 0f, -1);
        t.Step();
    }

    [Fact]
    public void Flail_hits_a_standing_target_once_from_every_side()
    {
        foreach (var dir in Directions())
        {
            var (t, e) = Duel(dir, Near);
            var hits = Fight(t, e, ZombieMove.Flail);
            Assert.True(hits.Count == 1, $"{dir}: {string.Join(' ', hits)}");
            Assert.InRange(hits[0], ZombieBody.Flail.Contact - .1f, ZombieBody.Flail.Contact + .13f);
        }
    }

    [Fact]
    public void Flail_misses_whoever_walks_back_or_goes_behind()
    {
        foreach (var dir in Directions())
        {
            var (t, e) = Duel(dir, Near);
            var hits = Fight(t, e, ZombieMove.Flail, time => { if (time > .4f) t.Hero.Pos += dir * (t.Hero.MoveSpeed * World.Dt); });
            Assert.True(hits.Count == 0, $"뒤로 {dir}: {string.Join(' ', hits)}");

            (t, e) = Duel(dir, Near);
            hits = Fight(t, e, ZombieMove.Flail, time => { if (time is > .7f and < .73f) t.Hero.Pos = e.Pos - e.Action.Dir * 40f; });
            Assert.True(hits.Count == 0, $"등 뒤 {dir}: {string.Join(' ', hits)}");
        }
    }

    [Fact]
    public void Lunge_catches_a_standing_target_and_bites_twice()
    {
        foreach (var dir in Directions())
            foreach (bool near in new[] { false, true })
            {
                float gap = near ? Near : LungeGap(dir);
                if (!near && gap < 60f) continue;   // 위아래로는 이 거리에서 이미 팔이 닿아 후려친다
                var (t, e) = Duel(dir, gap, presentation: true);
                if (near) e.Parts[e.Kit.GroupMeleeSlot].Counter = 2;   // 두 번 후려친 다음
                var hits = Fight(t, e, ZombieMove.Lunge);
                Assert.True(hits.Count == 3, $"{dir} {near}: {string.Join(' ', hits)}");
                Assert.InRange(hits[0], ZombieBody.Lunge.Contact - .15f, ZombieBody.Lunge.Contact + .05f);
                for (int i = 0; i < 2; i++) Assert.InRange(hits[i + 1], ZombieBody.Bites[i] - .05f, ZombieBody.Bites[i] + .05f);
                Assert.Contains(t.World.Presentation.Cues.AsSpan().ToArray(), c => c.Kind == CueKind.ZombieGrab);
            }
    }

    [Fact]
    public void Sidestepping_the_lunge_leaves_the_zombie_on_the_floor()
    {
        foreach (var dir in Directions())
            foreach (int side in new[] { -1, 1 })
            {
                float gap = LungeGap(dir);
                if (gap < 60f) continue;
                var (t, e) = Duel(dir, gap);
                var aside = new Vector2(-dir.Y, dir.X) * side;
                float missed = 0f;
                var hits = Fight(t, e, ZombieMove.Lunge, time =>
                {
                    if (Move(e) == ZombieMove.Miss) missed = time;
                    else if (time > .75f) t.Hero.Pos += aside * (t.Hero.MoveSpeed * World.Dt);
                });
                Assert.True(hits.Count == 0, $"{dir} {side}: {string.Join(' ', hits)}");
                Assert.True(missed > 1.9f, $"{dir} {side} {missed}");
            }
    }

    [Fact]
    public void Evading_slips_the_grab_and_breaks_a_hold()
    {
        var (t, e) = Duel(Vector2.UnitX, LungeGap(Vector2.UnitX));
        Assert.Empty(Fight(t, e, ZombieMove.Lunge, time => { if (time is > 1f and < 1.05f) t.Hero.BlinkInvulnTime = .5f; }));

        (t, e) = Duel(Vector2.UnitX, LungeGap(Vector2.UnitX));
        var hits = Fight(t, e, ZombieMove.Lunge, time =>
        {
            // 첫 입에 물린 뒤 회피로 뿌리친다.
            if (Move(e) == ZombieMove.Hold && time > ZombieBody.Bites[0] + .1f && t.Hero.GrabTime > 0f)
            {
                t.Hero.GrabTime = 0f;
                t.Hero.Pos += Vector2.UnitX * 110f;
            }
        });
        Assert.Equal(2, hits.Count);
    }

    [Fact]
    public void First_fall_leaves_a_crawler_and_only_the_second_counts_as_a_kill()
    {
        foreach (var dir in Directions())
        {
            var (t, e) = Duel(dir, 170f, presentation: true);
            Topple(t, e);
            Assert.True(e.Downed && !e.Dead);
            Assert.Equal(MathF.Round(e.MaxHp * .4f), e.Hp);
            Assert.Empty(t.World.Presentation.Corpses.AsSpan().ToArray());

            // 쓰러진 자리에서 죽은 척한다.
            var fell = e.Pos;
            Assert.True(ZombieMaul.Feigning(e));
            t.Step(60);
            Assert.True(ZombieMaul.Feigning(e) && Vector2.Distance(fell, e.Pos) < 30f, $"{dir} {Vector2.Distance(fell, e.Pos)}");

            var hits = Fight(t, e, ZombieMove.Snatch);
            Assert.True(hits.Count == 2, $"{dir}: {string.Join(' ', hits)}");
            Assert.True(Vector2.Distance(fell, e.Pos) > 60f, $"{dir}");

            Topple(t, e);
            t.Step();
            Assert.Single(t.World.Presentation.Corpses.AsSpan().ToArray());
        }
    }

    /// <summary>위에서 기어온 몸이 주인공에게 가려지지 않게 어느 쪽에서든 떨어져서 상체를 세운다.</summary>
    [Fact]
    public void Snatch_rears_up_clear_of_the_target()
    {
        foreach (var dir in Directions())
        {
            var (t, e) = Duel(dir, 170f);
            Topple(t, e);
            Assert.True(BossKit.StepUntil(t, () => e.Action.Active && Move(e) == ZombieMove.Snatch, 700));
            float gap = Vector2.Distance(e.Pos, t.Hero.Pos);
            Assert.True(gap > 52f, $"{dir} {gap}");
        }
    }

    [Fact]
    public void Snatch_misses_whoever_steps_back()
    {
        foreach (var dir in Directions())
        {
            var (t, e) = Duel(dir, 80f);
            Topple(t, e);
            var hits = Fight(t, e, ZombieMove.Snatch, time => { if (time > .3f) t.Hero.Pos += dir * (t.Hero.MoveSpeed * World.Dt); });
            Assert.True(hits.Count == 0, $"{dir}: {string.Join(' ', hits)}");
        }
    }

    [Theory]
    [InlineData(1.5f, 0f, true)]
    [InlineData(1.7f, 0f, false)]   // 몸이 부서질 만큼 맞음
    [InlineData(0f, 1f, false)]     // 얼어 깨짐
    public void Shattered_bodies_do_not_get_up(float over, float frozen, bool crawls)
    {
        var (t, e) = Duel(Vector2.UnitX, 170f, presentation: true);
        e.FrozenTime = frozen;
        Topple(t, e, e.MaxHp * over);
        t.Step();
        Assert.Equal(crawls, e.Downed);
        Assert.Equal(crawls ? 0 : 1, t.World.Presentation.Corpses.AsSpan().Length);
    }

    [Fact]
    public void Crawling_moves_as_far_as_the_drawn_arms_pull()
    {
        foreach (var dir in Directions())
        {
            var (t, e) = Duel(dir, 260f);
            Topple(t, e);
            Assert.True(BossKit.StepUntil(t, () => !e.Action.Active, 300));
            t.Step(20);
            float turned = 0f, last = e.Haul;
            var from = e.Pos;
            for (int i = 0; i < 150; i++)
            {
                t.Step();
                turned += (e.Haul - last + 1f) % 1f;
                last = e.Haul;
            }
            float drawn = turned * ZombieBody.Stroke * ZombieBody.Squash(dir), moved = Vector2.Distance(from, e.Pos);
            Assert.True(MathF.Abs(drawn - moved) < .1f * moved && moved > 30f, $"{dir} 그림 {drawn} 몸 {moved}");
        }
    }

    [Fact]
    public void The_sheet_holds_every_frame_the_table_describes()
    {
        var clips = new[] { ZombieBody.Flail, ZombieBody.Lunge, ZombieBody.Miss, ZombieBody.Feign, ZombieBody.Crawl, ZombieBody.Snatch };
        int next = 0;
        foreach (var clip in clips)
        {
            Assert.Equal(next, clip.First);
            next += clip.Count;
        }
        Assert.Equal(ZombieBody.Frames, ZombieBody.Perish.First + ZombieBody.Perish.Count);
        // 한 바퀴의 끝은 처음과 이어진다: 평균 1 이고, 팔을 당길 때 빠르다.
        var pulls = Enumerable.Range(0, 200).Select(i => ZombieBody.Pull(i / 200f)).ToArray();
        Assert.InRange(pulls.Average(), .95f, 1.05f);
        Assert.True(pulls.Max() > 1.4f && pulls.Min() > -.3f, $"{pulls.Min()} {pulls.Max()}");
    }
}
