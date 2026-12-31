using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Tests.Combat;
using DiabloDefenceRemastered.Tests.Sim;

namespace DiabloDefenceRemastered.Tests.Enemies;

/// <summary>공격을 준비하는 모르덴의 살 속 담즙. 밖에서 모여들지 않고 몸 안에서만 부풀고 비친다.</summary>
public sealed class MordenBileTests
{
    /// <summary>한 번 공격하는 동안 틱마다의 덩어리들. 시각은 공격이 나가는 때가 0 이다.</summary>
    private static List<(float T, MordenBile.Lump[] Lumps)> Watch(string id)
    {
        var def = Wp4Data.Defs.Enemies.Get("rotfeast");
        var pattern = def.Patterns.First(p => p.Id == id);
        var t = new TestWorldBuilder().WithDefs(Wp4Data.Defs).WithModules(FakeArena.Modules(weapons: false)).Build();
        t.Hero.Hp = t.Hero.MaxHp = 100000;
        var home = t.Hero.Pos;
        var boss = EnemyFactory.Create(t.World, def with { Behaviors = [], Phases = [], Patterns = [pattern with { ClearSight = false, RangeBand = [0f, 900f], PreferredRange = null, Cooldown = 60f }] },
            EnemyRank.Normal, [], home, new SpawnContext(SpawnSource.Miniboss, EntityId.None));
        var seen = new List<(float, MordenBile.Lump[])>();
        float windup = pattern.Telegraph!.Time;
        Span<MordenBile.Lump> lumps = stackalloc MordenBile.Lump[MordenBile.Count];
        for (int i = 0; i < 600; i++)
        {
            t.PlaceHero(boss.Pos + new Vector2(-90f, 20f));
            t.Step();
            if (!MordenBile.Fill(t.World, boss, 1f, lumps)) { if (seen.Count > 0) break; continue; }
            seen.Add((boss.Action.Stage == 0 ? boss.Action.T - windup : (t.World.Tick - boss.Action.BeginTick) * World.Dt, lumps.ToArray()));
        }
        Assert.True(seen.Count > windup * .8f / World.Dt, $"{id} {seen.Count}");
        return seen;
    }

    private static float Glow(MordenBile.Lump[] lumps) => lumps.Max(l => l.Glow);

    [Theory, InlineData("spit"), InlineData("belly_spray"), InlineData("crush")]
    public void Bile_wells_up_inside_the_body_and_never_jumps(string id)
    {
        var seen = Watch(id);
        Assert.True(Glow(seen[0].Lumps) < .3f);
        Assert.True(seen.Max(s => Glow(s.Lumps)) > .6f);
        foreach (var (_, lumps) in seen)
            Assert.All(lumps, l =>
            {
                Assert.InRange(l.Height, -.01f, 5f);
                Assert.InRange(l.Glow, 0f, 1.001f);
                if (l.Height <= 0f && l.Glow <= 0f) return;
                // 살의 높이(발 0, 머리 끝 약 75)와 몸통·오른팔의 폭 안이다. 왼쪽 어깨 뿔로는 가지 않는다. 등까지 끓는 것은 사방으로 뿌릴 때뿐이다.
                Assert.InRange(l.At.Z, 14f, 62f);
                Assert.InRange(l.At.X, -18f, 29f);
                Assert.InRange(l.At.Y, id == "belly_spray" ? -13f : 3f, 24f);
            });
    }

    /// <summary>담즙 내려찍기: 주먹에서 배어 나오기 전에 첫 덩어리가 팔을 타고 주먹에 닿는다.</summary>
    [Fact]
    public void Crush_carries_the_bile_through_the_right_arm_to_the_fist()
    {
        var seen = Watch("crush");
        float windup = Wp4Data.Defs.Enemies.Get("rotfeast").Patterns.First(p => p.Id == "crush").Telegraph!.Time;
        float reached = seen.First(s => s.Lumps.Skip(2).Any(l => l.Glow > .1f && l.At.X > 24f && l.At.Z < 26f)).T + windup;
        Assert.InRange(reached, MordenBile.Reach * .7f, MordenBile.Reach + .02f);
        Assert.All(seen, s => Assert.True(s.T < 0f));   // 내리찍은 뒤에는 살에 남지 않는다
    }

    /// <summary>사방 분사: 준비의 절반이 지나기 전에 앞뒤와 양옆이 모두 끓어, 어느 쪽에서 봐도 배만 부푸는 토하기와 갈린다.</summary>
    [Fact]
    public void Spray_boils_all_around_the_body_early()
    {
        float windup = Wp4Data.Defs.Enemies.Get("rotfeast").Patterns.First(p => p.Id == "belly_spray").Telegraph!.Time;
        var half = Watch("belly_spray").First(s => s.T >= -.5f * windup).Lumps.Where(l => l.Glow > .5f).ToArray();
        Assert.Contains(half, l => l.At.Y > 15f);
        Assert.Contains(half, l => l.At.Y < -7f);
        Assert.Contains(half, l => l.At.X > 12f);
        Assert.Contains(half, l => l.At.X < -12f);
    }

    /// <summary>토하기: 쏟아지기 직전 목과 입에 덩어리가 차 있다.</summary>
    [Fact]
    public void Retch_fills_the_mouth_just_before_it_pours()
    {
        var before = Watch("spit").Last(s => s.T <= 0f).Lumps;
        Assert.Contains(before, l => l.Glow > .6f && l.At.Z > 57f);
    }
}
