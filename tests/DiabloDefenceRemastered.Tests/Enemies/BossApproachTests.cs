using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Common;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Tests.Combat;
using DiabloDefenceRemastered.Tests.Sim;

namespace DiabloDefenceRemastered.Tests.Enemies;

/// <summary>
/// 보스가 방 전체를 보고 거리를 좁히는 규칙(2026-12-26 사용자 "보스는 전맵을 다 본다고 생각하고 싸워야 할 듯", "거리 좁히는 패턴을 너무 안 씀", "패턴을 모두 활용을 잘 못하는 것 같음").
/// 등불 밖에서도 싸움을 걸지만 벽 너머나 화면 밖에서는 쏘지 않고 다가온다. 붙을 때까지 이어 뛰고, 붙으면 주먹을 잇고, 멀수록 걸음을 재촉하고, 가진 공격을 고루 쓴다.
/// </summary>
public sealed class BossApproachTests
{
    private static TestWorld World()
    {
        var t = new TestWorldBuilder().WithDefs(Wp4Data.Defs).WithModules(FakeArena.Modules(weapons: false)).Build();
        t.Hero.Hp = t.Hero.MaxHp = 1e6f;
        return t;
    }

    private static Enemy Spawn(TestWorld t, string id, Vector2 offset, bool second = false)
    {
        var e = EnemyFactory.Create(t.World, Wp4Data.Defs.Enemies.Get(id), EnemyRank.Normal, [], t.Hero.Pos + offset, new SpawnContext(SpawnSource.Miniboss, EntityId.None));
        if (!second) return e;
        e.Hp = e.MaxHp * .49f;
        Assert.True(BossKit.StepUntil(t, () => e.PhaseIdx == 1 && !e.Action.Active && t.World.Tick > e.InvulnUntilTick, 600));
        return e;
    }

    private static void Rest(Enemy e, float seconds)
    {
        foreach (int i in e.Kit.Abilities[e.PhaseIdx]) e.Parts[i].Cooldown = seconds;
        if (e.Kit.SequencerSlot >= 0) e.Parts[e.Kit.SequencerSlot].Cooldown = seconds;
    }

    [Theory]
    [InlineData("rotfeast")]
    [InlineData("blackash")]
    [InlineData("skeleton_king")]
    public void Bosses_open_the_fight_from_beyond_the_lantern(string id)
    {
        var t = World();
        Assert.True(t.World.Visibility.Enabled);
        var home = t.Hero.Pos + new Vector2(450f, 0f);
        var e = Spawn(t, id, new(450f, 0f));
        Assert.True(BossKit.StepUntil(t, () =>
        {
            if (!e.Action.Active) e.Pos = e.PrevPos = home;
            return e.Action.Active;
        }, 180));
        Assert.False(t.World.Visibility.IsClearlyVisible(e.Pos, e.BodyTop));
    }

    /// <summary>벽 너머나 화면 밖에 있는 동안에는 5초가 지나도 탄이나 토사물을 뿌리지 않는다. 뛰어넘어 오는 것은 괜찮다.</summary>
    [Theory]
    [InlineData("rotfeast", 0f, 200f)]
    [InlineData("blackash", 0f, 200f)]
    [InlineData("rotfeast", 330f, 0f)]
    [InlineData("blackash", 330f, 0f)]
    public void Bosses_do_not_shoot_through_walls_or_from_off_screen(string id, float above, float behindWall)
    {
        var t = World();
        float wall = t.Hero.Pos.X + 60f;
        if (behindWall > 0f) t.World.Nav = new WallNav(t.World.Nav, wall);
        var home = t.Hero.Pos + new Vector2(behindWall, -above);
        var e = Spawn(t, id, home - t.Hero.Pos);
        var spawner = (RecordingSpawner)t.World.Spawner;
        int hidden = 0;
        for (int i = 0; i < 300; i++)
        {
            if (!e.Action.Active) e.Pos = e.PrevPos = home;
            bool away = behindWall > 0f ? e.Pos.X > wall : !t.World.Visibility.InView(e.Pos, e.BodyTop * .5f);
            int before = spawner.Projectiles.Count;
            t.Step();
            if (!away) continue;
            hidden++;
            Assert.Equal(before, spawner.Projectiles.Count);
            Assert.NotEqual("spit", BossWarningArt.Current(e)?.Def.Id);
        }
        Assert.True(hidden > 60, $"숨어 있던 틱 {hidden}");
    }

    /// <summary>찍을 때마다 다시 멀어지는 상대에게는 1페이즈에 두 번, 2페이즈에 세 번 이어 뛴다. 가만히 있는 상대에게는 한 번이면 붙는다.</summary>
    [Theory]
    [InlineData(false, true, 2)]
    [InlineData(true, true, 3)]
    [InlineData(false, false, 1)]
    [InlineData(true, false, 1)]
    public void Morden_leaps_again_only_while_the_hero_keeps_away(bool second, bool flees, int leaps)
    {
        var t = World();
        var center = t.Hero.Pos;
        var rot = Spawn(t, "rotfeast", new(170f, 0f), second);
        rot.Pos = rot.PrevPos = center + new Vector2(170f, 0f);
        t.PlaceHero(center - new Vector2(130f, 0f));
        BossKit.Ready(t, rot, "pounce");
        int jumps = 0, landings = 0, crouches = 0;
        for (int i = 0; i < 900 && rot.Action.Active; i++)
        {
            t.Step();
            if (rot.Action.Stage == 0) continue;
            jumps = Math.Max(jumps, rot.Action.Count);
            if (rot.Action.Sub == Pounce.Crouching) crouches = Math.Max(crouches, rot.Action.Count);
            if (rot.Action.Sub != Pounce.Landed || rot.Action.Count == landings) continue;
            landings = rot.Action.Count;
            if (flees) t.PlaceHero(center + new Vector2(rot.Pos.X < center.X ? 150f : -150f, 0f));
        }
        Assert.Equal(leaps, jumps);
        Assert.Equal(leaps, landings);
        Assert.Equal(leaps - 1, crouches);   // 다시 뛰기 전에는 반드시 웅크린다
    }

    /// <summary>뛰어들어 붙었으면 다른 공격이 모두 준비돼 있어도 주먹부터 잇는다.</summary>
    [Theory]
    [InlineData("pounce", 300f)]
    [InlineData("belly_rush", 240f)]
    public void Morden_follows_a_landed_approach_with_his_fists(string id, float distance)
    {
        var t = World();
        var rot = Spawn(t, "rotfeast", new(distance, 0f));
        BossKit.Ready(t, rot, id);
        Assert.True(BossKit.StepUntil(t, () => rot.Action.Stage == 1));
        Rest(rot, 0f);
        Assert.True(BossKit.StepUntil(t, () => !rot.Action.Active));
        Assert.True(BossKit.StepUntil(t, () => rot.Action.Active, 60));
        Assert.IsType<FistBlow>(Assert.Single(BossWarningArt.Current(rot)!.Actions));
    }

    /// <summary>가까우면 제 걸음, 멀거나 벽을 돌아가야 하면 재촉하는 걸음.</summary>
    [Theory]
    [InlineData("rotfeast", 120f, false, 1f)]
    [InlineData("rotfeast", 290f, false, 1.8f)]
    [InlineData("rotfeast", 120f, true, 1.8f)]
    [InlineData("skeleton_king", 130f, false, 1f)]
    [InlineData("skeleton_king", 330f, false, 1.35f)]
    [InlineData("skeleton_king", 130f, true, 1.35f)]
    [InlineData("blackash", 400f, false, 1.5f)]
    public void Bosses_hurry_when_far_or_walled_off(string id, float distance, bool wall, float expected)
    {
        var t = World();
        var e = Spawn(t, id, new(distance, 0f));
        if (wall) t.World.Nav = new WallNav(t.World.Nav, t.Hero.Pos.X + 60f);
        Rest(e, 1000f);
        t.Step(2);
        var from = e.Pos;
        t.Step(12);
        Assert.False(e.Action.Active);
        Assert.InRange((from.X - e.Pos.X) / (12 * Core.Sim.World.Dt * e.MoveSpeed), expected - .03f, expected + .03f);
    }

    /// <summary>이리저리 걸어 다니는 상대와 1분 반을 싸우면 가진 공격을 빠짐없이 쓴다. 한 공격이 절반을 넘지 않는다.</summary>
    [Theory]
    [InlineData("rotfeast", false)]
    [InlineData("rotfeast", true)]
    [InlineData("blackash", false)]
    [InlineData("blackash", true)]
    public void Minibosses_show_every_attack_they_own(string id, bool second)
    {
        var t = World();
        var center = t.Hero.Pos;
        var e = Spawn(t, id, new(260f, 0f), second);
        var used = e.Kit.Abilities[e.PhaseIdx].Select(i => e.Kit.Part(e.PhaseIdx, i)).OfType<PatternAbility>()
            .Where(p => p.Def.HpOnce is null).ToDictionary(p => p.Def.Id!, _ => 0);
        bool acting = false;
        for (int i = 0; i < 90 * 60; i++)
        {
            float a = i * .3f / 60f;
            t.PlaceHero(center + new Vector2(260f * MathF.Cos(a), 130f * MathF.Sin(2f * a)));
            e.Hp = e.MaxHp * (second ? .45f : 1f);
            t.Step();
            if (e.Action.Active && !acting && BossWarningArt.Current(e)?.Def.Id is { } begun && used.ContainsKey(begun)) used[begun]++;
            acting = e.Action.Active;
        }
        string all = string.Join(", ", used.Select(p => $"{p.Key} {p.Value}"));
        Assert.All(used, p => Assert.True(p.Value > 0, all));
        Assert.True(used.Values.Max() * 2 <= used.Values.Sum(), all);
    }
}
