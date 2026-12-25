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
        int waves = 0, drawn = 0;
        for (int i = 0; i < 400 && e.Action.Active; i++)
        {
            int before = shots.Count;
            int shotTick = t.World.Tick;
            t.Step();
            var pose = CryptCombatArt.Sample(e, BossWarningArt.Current(e, true), shotTick);
            if (pose.Sheet == CryptSheet.Bow && pose.Index == 2) drawn++;
            if (!shots.Skip(before).Any(s => s.Owner == e.Id)) continue;
            waves++;
            Assert.Equal(shotTick, e.Beat.Tick);
            if (id == "rotfeast")
            {
                // 2페이즈에는 반대로 도는 나선이 사이사이에 끼고 파도 간격도 다르다. 배가 꿀렁이는 그림은 어느 쪽이든 파도에 맞는다.
                Assert.Same(CryptSheet.Morden, pose.Sheet);
                Assert.Equal(MordenBody.Spray.At((waves - 1) * (hp < 1 ? .12f : .24f)), pose.Index);
                t.PlaceHero(e.Pos + Vector2.UnitX * 330);
            }
            else if (pattern == "piercing_shot")
            {
                Assert.Same(CryptSheet.Bow, pose.Sheet);
                Assert.Equal(3, pose.Index);
                Assert.True(drawn > 10);
            }
            else Assert.Equal(12, pose.AttackFrame);
        }
        Assert.Equal(count, waves);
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
    public void Arken_gathers_himself_when_the_second_phase_starts()
    {
        var t = Wp4Defs.World(Wp4Data.Defs);
        var e = Wp4Defs.Spawn(t, "skeleton_king", t.Hero.Pos + Vector2.UnitX * 70, source: SpawnSource.Boss);
        e.Hp *= .49f;
        t.Step(2);
        int start = t.World.Tick;
        CryptPose Phase(int tick) => CryptCombatArt.Sample(e, null, tick, start);
        Assert.Same(CryptSheet.King, Phase(start).Sheet);
        Assert.Equal(10, Phase(start + 43).Index);
        Assert.Null(Phase(e.InvulnUntilTick).Sheet);
    }

    /// <summary>연타는 예고 첫 장부터 후딜 끝까지 모든 그림이 4틱씩이다. 2타를 늦출 때는 젖힌 그림을 되짚을 뿐 간격은 같다.</summary>
    [Theory]
    [InlineData("royal_cuts", false)]
    [InlineData("royal_cuts", true)]
    [InlineData("cursed_cuts", false)]
    [InlineData("cursed_cuts", true)]
    public void Arken_combo_shows_every_drawing_for_four_ticks(string id, bool held)
    {
        var t = Wp4Defs.World(Wp4Data.Defs);
        t.Hero.Hp = t.Hero.MaxHp = 10000;
        var king = Wp4Defs.Spawn(t, "skeleton_king", t.Hero.Pos + Vector2.UnitX * 70, source: SpawnSource.Boss);
        bool second = id == "cursed_cuts";
        if (second) king.Hp *= .49f;
        t.Step(2);
        king.Parts[king.Kit.SequencerSlot] = new PartSlot { Counter = second ? 3 : 1 };
        var seen = new List<(int Frame, int Ticks)>();
        for (int i = 0; i < 320; i++)
        {
            t.Step();
            var pattern = BossWarningArt.Current(king, true);
            if (pattern?.Def.Id != id) { if (seen.Count > 0) break; continue; }
            if (king.Action.Count == 2) king.Action.Sub = held ? (byte)1 : (byte)0;
            var pose = CryptCombatArt.Sample(king, pattern, t.World.Tick);
            Assert.Same(CryptSheet.Combo, pose.Sheet);
            if (seen.Count > 0 && seen[^1].Frame == pose.Index) seen[^1] = (pose.Index, seen[^1].Ticks + 1);
            else seen.Add((pose.Index, 1));
        }
        // 처음과 끝은 예고 길이와 다음 상태에 걸려 짧을 수 있다.
        Assert.All(seen.Skip(1).SkipLast(1), s => Assert.Equal(4, s.Ticks));
        Assert.Equal(CryptSheet.Combo.Frames - 1, seen[^1].Frame);
        Assert.InRange(seen[0].Frame, 0, 1);
        int back = Enumerable.Range(1, seen.Count - 1).Count(i => seen[i].Frame < seen[i - 1].Frame);
        if (!held) Assert.Equal(Enumerable.Range(seen[0].Frame, CryptSheet.Combo.Frames - seen[0].Frame), seen.Select(s => s.Frame));
        else Assert.Equal(2, back);
        Assert.All(Enumerable.Range(1, seen.Count - 1), i => Assert.InRange(Math.Abs(seen[i].Frame - seen[i - 1].Frame), 1, 1));
    }

    [Fact]
    public void Arken_plants_his_feet_and_turns_one_column_at_a_time_after_both_passes()
    {
        var t = Wp4Defs.World(Wp4Data.Defs);
        t.Hero.Hp = t.Hero.MaxHp = 10000;
        var king = Wp4Defs.Spawn(t, "skeleton_king", t.Hero.Pos + Vector2.UnitX * 262, source: SpawnSource.Boss);
        king.Hp *= .49f;
        t.Step(2);
        king.Parts[king.Kit.SequencerSlot] = new PartSlot { Counter = 5 };
        CryptPose last = default;
        int stops = 0;
        for (int i = 0; i < 320; i++)
        {
            int tick = t.World.Tick;
            t.Step();
            var pose = CryptCombatArt.Sample(king, BossWarningArt.Current(king, true), tick);
            if (king.Beat.Kind == BodyCue.Brake)
            {
                int age = tick - king.Beat.Tick;
                if (age == 0)
                {
                    stops++;
                    Assert.Equal(last.Index, pose.Index);
                    Assert.Equal(last.Direction, king.Beat.Direction);
                }
                if (age <= 12 || stops == 2 && age <= 18)
                {
                    Assert.Same(CryptSheet.King, pose.Sheet);
                    int turn = Math.Abs(FacingMath.ToColumn(last.Direction, 8) - FacingMath.ToColumn(pose.Direction, 8));
                    Assert.True(turn <= 1 || turn == 7);
                }
                if (stops == 2 && age == 18)
                {
                    Assert.Equal(14, pose.Index);
                    Assert.Equal(FacingMath.ToColumn(king.Facing, 8), FacingMath.ToColumn(pose.Direction, 8));
                }
                if (stops == 2 && age == 19)
                {
                    Assert.Null(pose.Sheet);
                    return;
                }
            }
            last = pose;
        }
        Assert.Fail("두 번의 연속 돌진과 복귀를 완료하지 못함");
    }

    [Fact]
    public void Isella_carries_last_volley_pose_into_the_snipe()
    {
        var t = Wp4Defs.World(Wp4Data.Defs);
        t.Hero.Hp = t.Hero.MaxHp = 10000;
        var archer = Wp4Defs.Spawn(t, "blackash", t.Hero.Pos + Vector2.UnitX * 250, source: SpawnSource.Miniboss);
        archer.Hp *= .29f;
        CryptPose last = default;
        var poses = new List<int>();
        for (int i = 0; i < 900; i++)
        {
            int tick = t.World.Tick;
            t.Step();
            var pattern = BossWarningArt.Current(archer, true);
            var pose = CryptCombatArt.Sample(archer, pattern, tick);
            if (pattern?.Def.Id == "piercing_shot" && pose.Sheet == CryptSheet.Bow &&
                (last.AttackFrame == 14 || poses.Count != 0))
            {
                if (poses.Count == 0) Assert.Equal(4, pose.Index);
                if (poses.Count == 0 || pose.Index != poses[^1]) poses.Add(pose.Index);
                if (pose.Index == 2) break;
            }
            last = pose;
        }
        Assert.Equal([4, 0, 1, 2], poses.Where(i => i < CryptSheet.Bow.Poses));
        Assert.True(poses.Count >= 18);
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
