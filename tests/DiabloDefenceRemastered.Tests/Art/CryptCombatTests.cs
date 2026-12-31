using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Combat;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using DiabloDefenceRemastered.Core.Sim.Weapons;
using DiabloDefenceRemastered.Tests.Enemies;
using DiabloDefenceRemastered.Tests.Sim;

namespace DiabloDefenceRemastered.Tests.Art;

public sealed class CryptCombatTests
{
    [Theory]
    [InlineData("blackash", "volley", 250, 1)]
    [InlineData("blackash", "blazing_volley", 250, .29f)]
    [InlineData("blackash", "piercing_shot", 300, 1)]
    [InlineData("rotfeast", "belly_spray", 80, 1)]
    [InlineData("rotfeast", "belly_spray", 80, .45f)]
    public void Release_matches_each_spawned_wave_including_the_last(string id, string pattern, int distance, float hp)
    {
        var t = Wp4Defs.World(Wp4Data.Defs);
        t.Hero.Hp = t.Hero.MaxHp = 10000;
        var e = Wp4Defs.Spawn(t, id, t.Hero.Pos + Vector2.UnitX * distance, source: SpawnSource.Miniboss);
        e.Hp *= hp;
        for (int i = 0; i < 1800 && BossWarningArt.Current(e)?.Def.Id != pattern; i++) t.Step();
        var attack = BossWarningArt.Current(e);
        Assert.NotNull(attack);
        Assert.Equal(pattern, attack.Def.Id);
        // 한 틱에 여러 발을 쏴도 반동은 한 번이다. 단계별 패턴에 설정된 실제 발사 시각으로 센다.
        int count = attack.Actions.OfType<Barrage>()
            .SelectMany(b => Enumerable.Range(0, b.Params.Waves).Select(b.WaveOffset))
            .Distinct().Count();
        Assert.True(count > 0);
        var shots = Wp4Defs.Spawner(t).Projectiles;
        int waves = 0;
        var released = new List<int>();
        var kicks = new List<float>();
        for (int i = 0; i < 400 && e.Action.Active; i++)
        {
            int before = shots.Count;
            int shotTick = t.World.Tick;
            t.Step();
            var pose = CryptCombatArt.Sample(e, BossWarningArt.Current(e, true), shotTick);
            float kick = id == "blackash" ? IsellaBody.Kick(e, BossWarningArt.Current(e, true), shotTick).Kick : 0f;
            if (waves == 0 && !shots.Skip(before).Any(s => s.Owner == e.Id)) Assert.Equal(0f, kick);
            if (!shots.Skip(before).Any(s => s.Owner == e.Id)) continue;
            waves++;
            if (id == "rotfeast")
            {
                Assert.Equal(shotTick, e.Beat.Tick);
                // 2페이즈에는 반대로 도는 나선이 사이사이에 끼고 파도 간격도 다르다. 배가 꿀렁이는 그림은 어느 쪽이든 파도에 맞는다.
                Assert.Same(CryptSheet.Morden, pose.Sheet);
                Assert.Equal(MordenBody.Spray.At((waves - 1) * (hp < 1 ? .12f : .24f)), pose.Index);
                t.PlaceHero(e.Pos + Vector2.UnitX * 330);
            }
            else
            {
                Assert.Same(CryptSheet.Isella, pose.Sheet);
                released.Add(pose.Index);
                kicks.Add(kick);
            }
        }
        Assert.Equal(count, waves);
        if (id != "blackash") return;
        // 시위를 놓는 틱마다 뒤로 튕기고, 발이 이어질수록 커지다 마지막 발이 가장 크다. 한 발만 쏘는 저격은 제 그림이 있다.
        if (pattern == "piercing_shot") Assert.All(kicks, k => Assert.Equal(0f, k));
        else Assert.All(kicks.Zip(kicks.Skip(1)), pair => Assert.True(pair.First >= 1f && pair.Second > pair.First));
        // 연사 그림은 다섯 발이다. 더 쏘면 가운데 발을 되풀이하고 마지막 발부터 활을 내린다. 그림이 바뀌는 장은 늘 화살을 놓는 장이다.
        Assert.Equal(pattern switch
        {
            "piercing_shot" => [0],
            "volley" => [0, 1, 2, 3, 4],
            _ => new[] { 0, 1, 2, 2, 2, 3, 4 }
        }, released.Select(i => pattern == "piercing_shot" ? i - IsellaBody.Of(e).Snipe.At(0f)
            : Array.FindIndex([0, 1, 2, 3, 4], k => IsellaBody.Of(e).Volley.At(k * IsellaBody.VolleyBeat(e)) == i)));
    }

    [Fact]
    public void Guard_braces_then_loses_the_shield_on_the_break_tick()
    {
        var t = Wp4Defs.World(Wp4Data.Defs, presentation: true);
        var guard = Wp4Defs.Spawn(t, "skeleton_guard", t.Hero.Pos - Vector2.UnitX * 60);
        guard.Life = LifeState.Active;
        guard.Facing = Vector2.UnitX;
        guard.MaxHp = guard.Hp = 14;
        var resolve = new DamageResolveSystem();
        void Hit()
        {
            t.World.Damage.ToEnemy(guard.Id, 10, 0, 0, -1, -Vector2.UnitX);
            resolve.Tick(t.World);
        }
        CryptPose At(int dt) => CryptCombatArt.Sample(guard, null, t.World.Tick + dt);
        Hit();
        Assert.Equal(1, At(0).Index);
        Assert.Same(CryptSheet.Guard, At(6).Sheet);
        Hit();
        Assert.True(guard.GuardBroken);
        Assert.Equal(2, At(0).Index);
        Assert.Equal(3, At(14).Index);
        Assert.Same(CryptSheet.Bone, At(30).Sheet);
        Assert.Null(At(39).Sheet);
    }

    [Theory]
    [InlineData("skeleton")]
    [InlineData("zombie")]
    public void Rising_thaw_and_recoil_yield_to_fighting(string id)
    {
        var t = Wp4Defs.World(Wp4Data.Defs);
        var e = Wp4Defs.Spawn(t, id, t.Hero.Pos + Vector2.UnitX * 96);
        e.Life = LifeState.Emerging;
        e.WakeTick = e.SpawnTick + 24;
        CryptPose At(int dt) => CryptCombatArt.Sample(e, null, e.SpawnTick + dt);
        Assert.Equal(0, At(0).Index);
        Assert.Equal(1, At(8).Index);
        Assert.Equal(2, At(20).Index);
        Assert.Null(At(24).Sheet);
        e.Life = LifeState.Active;
        e.FrozenTime = .001f;
        Elements.Tick(t.World);
        Assert.Equal(4, At(0).Index);
        Assert.Equal(3, At(6).Index);
        Assert.Null(At(14).Sheet);
        e.Hp = e.MaxHp = 100;
        t.World.Damage.ToEnemy(e.Id, 30, 0, 0, -1, Vector2.UnitX);
        new DamageResolveSystem().Tick(t.World);
        Assert.Equal(3, At(0).Index);
        Assert.Null(At(10).Sheet);
        e.Action.PartIndex = 0;
        // 도끼 해골의 연타와 좀비의 공격은 전용 그림이 있다.
        Assert.Same(id == "skeleton" ? CryptSheet.BoneCombo : CryptSheet.Zombie, At(0).Sheet);
    }

    [Fact]
    public void Every_intermediate_pose_has_the_same_registration_on_the_return_path()
    {
        foreach (var sheet in new[] { CryptSheet.King, CryptSheet.Bow, CryptSheet.Spray, CryptSheet.Bone, CryptSheet.Flesh, CryptSheet.Guard })
        for (int i = sheet.Poses; i < sheet.Frames; i++)
        {
            var step = sheet.Step(i);
            Assert.InRange(step.From, 0, sheet.Poses - 1);
            Assert.InRange(step.To, 0, sheet.Poses - 1);
            Assert.Equal(i, sheet.Between(step.From, step.To, step.T));
            Assert.Equal(i, sheet.Between(step.To, step.From, 1 - step.T));
        }
    }

    [Theory]
    [InlineData("skeleton_king", 16)]
    [InlineData("skeleton_archer", 16)]
    [InlineData("skeleton_captain", 16)]
    [InlineData("skeleton_guard", 20)]
    [InlineData("skeleton", 20)]
    public void Half_steps_keep_the_same_ground_contact_times(string id, int frames)
    {
        var t = Wp4Defs.World(RealArtDefs.Defs);
        var enemy = Wp4Defs.Spawn(t, id, t.Hero.Pos + Vector2.UnitX * 96);
        var set = enemy.CurrentSprites;
        var walk = set.Clips.Walk!;
        Assert.Equal(frames, walk.Sprite.Def.Frames);
        Assert.Equal(.8f, frames * (walk.FrameTime ?? set.FrameTime), 6);
        if (id != "skeleton_guard") return;
        enemy.GuardBroken = true;
        var unarmed = enemy.CurrentSprites.Clips.Walk!;
        Assert.Equal(frames, unarmed.Sprite.Def.Frames);
        Assert.Equal(walk.FrameTime, unarmed.FrameTime);
    }
}
