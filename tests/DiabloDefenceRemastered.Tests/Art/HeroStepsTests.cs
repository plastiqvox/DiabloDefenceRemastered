using System.IO.Compression;
using System.Text;
using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Tests.Combat;
using DiabloDefenceRemastered.Tests.Data;
using DiabloDefenceRemastered.Tests.TestKit;

namespace DiabloDefenceRemastered.Tests.Art;

/// <summary>3D 주인공이 돌아서고 주문을 쏠 때 끊어 보이는 장의 차례와, 그동안 땅에 남는 발.</summary>
public class HeroStepsTests
{
    private static HeroMesh Mesh() => HeroMesh.Read(File.OpenRead(Path.Combine(RealData.RepoRoot(), "src", "DiabloDefenceRemastered", "OwnAssets", "heroes", "crow.mesh")));

    private static Hero Caster(string spell, Vector2 facing)
    {
        var h = new Hero { Facing = facing, CastAnimSpell = RealArtDefs.Defs.Weapons.Get(spell) };
        h.Anim.Play(h.CastAnimSpell.CastClip, false);
        return h;
    }

    private static HeroCast.Shot? Sample(Hero h, float tick) => HeroCast.Sample(h, h.Anim.Clip, h.Facing, tick);

    /// <summary>시전 시작부터 거두기까지 틱마다 보인 장. 나가는 틱은 0, 원소 자세가 아니면 0번 장이다. 판은 틱의 끝에 시계를 올리므로 그 틱을 그릴 때 시계는 하나 앞서 있다.</summary>
    private static List<(int Tick, int Frame)> Cast(Hero h, int total, int start = 100, int after = 24)
    {
        var seen = new List<(int, int)>();
        h.SpellCastTotal = total * World.Dt;
        for (int t = 0; t < total; t++)
        {
            h.SpellCast = (total - t) * World.Dt;
            seen.Add((t - total, Sample(h, start + t + 1)?.Frame ?? 0));
        }
        h.SpellCast = 0f;
        h.CastReleaseTick = start + total;
        for (int t = 0; t < after; t++) seen.Add((t, Sample(h, start + total + t + 1)?.Frame ?? 0));
        return seen;
    }

    /// <summary>실제 판에서 쏴도 <see cref="Cast"/>로 센 것과 같은 장이 같은 때에 보인다.</summary>
    [Fact]
    public void Cast_MatchesTheGame()
    {
        var t = CombatKit.World(RealArtDefs.Defs);
        CombatKit.ClearWeapons(t.World);
        CombatKit.SetWeapon(t.World, 0, "firebolt", 1);
        t.Hero.Facing = Vector2.UnitX;
        t.Step();
        var seen = new List<int>();
        int fired = -1;
        for (int i = 0; i < 60; i++)
        {
            t.World.Command = new PlayerCommand(default, i == 0 ? CommandButtons.Spell1 : CommandButtons.None);
            t.Step();
            seen.Add(HeroBlend.Choose(t.Hero, t.Hero.Anim.Clip, t.Hero.Facing, t.World.Tick, t.Hero.Facing).Cast?.Frame ?? 0);
            if (fired < 0 && t.Hero.CastReleaseTick >= 0) fired = i;
        }
        int total = (int)MathF.Round(t.Hero.SpellCastTotal * World.TicksPerSecond);
        Assert.InRange(total, 4, 30);
        Assert.Equal(HeroCast.Release, seen[fired]);
        var counted = Cast(Caster("firebolt", Vector2.UnitX), total).Select(s => s.Frame).ToList();
        int lead = counted.TakeWhile(f => f != HeroCast.Release).Count();
        var shown = seen.SkipWhile(f => f == 0).TakeWhile(f => f != 0).ToList();
        Assert.Equal(lead, shown.TakeWhile(f => f != HeroCast.Release).Count());
        int same = Math.Min(shown.Count, counted.Count);
        Assert.True(same > lead + 12, $"{shown.Count}틱만 보인다");
        Assert.Equal(counted.Take(same), shown.Take(same));
    }

    /// <summary>주문이 나가는 순간에는 지팡이가 이미 다 나가 있고, 장은 앞에서 뒤로만 넘어가며 한 틱만 번쩍이지 않는다.</summary>
    [Theory]
    [InlineData("firebolt", 12)]
    [InlineData("ice_bolt", 12)]
    [InlineData("lightning", 15)]
    [InlineData("fireball", 18)]
    [InlineData("firebolt", 7)]
    [InlineData("firebolt", 5)]
    [InlineData("firebolt", 4)]
    public void Cast_SwingsBeforeTheSpellLeavesAndPutsTheStaffBack(string spell, int total)
    {
        var seen = Cast(Caster(spell, Vector2.UnitX), total);
        Assert.Equal(HeroCast.Release, seen.Single(s => s.Tick == -1).Frame);
        Assert.Equal(HeroCast.Release, seen.Single(s => s.Tick == 0).Frame);
        Assert.Equal(HeroCast.Plant, seen[^1].Frame);
        for (int i = 1; i < seen.Count; i++) Assert.True(seen[i].Frame >= seen[i - 1].Frame, $"{seen[i - 1]} {seen[i]}");
        foreach (var held in seen.GroupBy(s => s.Frame)) Assert.True(held.Count() >= 2, $"{held.Key}번 장이 {held.Count()}틱");
        Assert.All(Enumerable.Range(HeroCast.Release, 6), f => Assert.Contains(seen, s => s.Frame == f));
        if (total >= 5) Assert.Contains(seen, s => s.Frame == HeroCast.Swing);
        if (total >= 12) Assert.All(Enumerable.Range(1, 4), f => Assert.Contains(seen, s => s.Frame == f));
    }

    /// <summary>긴 주문은 기를 모으는 동작을 먼저 보이고, 들어 올린 채이므로 들기 없이 이어 간다.</summary>
    [Fact]
    public void Cast_GathersFirstWhenTheSpellIsLong()
    {
        var seen = Cast(Caster("blizzard", Vector2.UnitX), 30);
        Assert.Equal(15, seen.TakeWhile(s => s.Frame == 0).Count());
        Assert.Equal(HeroCast.Load, seen.First(s => s.Frame > 0).Frame);
        Assert.DoesNotContain(seen, s => s.Frame == HeroCast.Raise);
        var none = Caster("firebolt", Vector2.UnitX);
        none.CastAnimSpell = RealArtDefs.Defs.Weapons.All.First(w => w.Element is not (Element.Fire or Element.Cold or Element.Lightning));
        Assert.Null(Sample(none, 0));
    }

    /// <summary>잇따라 쏘면 지팡이를 도로 짚거나 다시 들어 올리지 않고, 두 발을 박은 낮은 자세에서 되감는다.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(6)]
    public void Cast_RewindsFromTheKickWhenRepeated(int rest)
    {
        var h = Caster("firebolt", Vector2.UnitX);
        Cast(h, 12, 100, rest);
        var seen = Cast(h, 12, 112 + rest, 3);
        Assert.DoesNotContain(seen, s => s.Frame is HeroCast.Raise or HeroCast.Load or HeroCast.Gather or HeroCast.Return or HeroCast.Lower or HeroCast.Plant);
        Assert.Contains(seen, s => s.Frame == HeroCast.Coil);
        Assert.Contains(seen, s => s.Frame == HeroCast.Swing);
        Assert.Equal(HeroCast.Release, seen.Single(s => s.Tick == 0).Frame);
        foreach (var held in seen.Where(s => s.Tick < 0).GroupBy(s => s.Frame)) Assert.True(held.Count() >= 2 || held.Key is HeroCast.Kick or HeroCast.Brace, $"{held.Key}번 장이 {held.Count()}틱");
    }

    /// <summary>불과 번개의 당기기와 되감기는 쏘던 두 발을 옮기지 않고, 새로 모을 때보다 골반이 낮다. 내지른 지팡이 끝은 반동부터 되감기까지 뒤로만 온다.</summary>
    [Theory]
    [InlineData("fire")]
    [InlineData("bolt")]
    [InlineData("fire_back")]
    [InlineData("bolt_back")]
    public void Repeat_StaysLowOnBothFeet(string name)
    {
        var mesh = Mesh();
        int first = mesh.Find(name)!.First - 1;
        foreach (int frame in new[] { HeroCast.Draw, HeroCast.Coil })
        {
            for (int side = 0; side < 2; side++)
            {
                Assert.True(mesh.Rests(first + frame, side));
                mesh.Follow(first + HeroCast.Brace, 1f);
                var was = side == 0 ? mesh.LiveBalls.Right : mesh.LiveBalls.Left;
                mesh.Follow(first + frame, 1f);
                Assert.True(Vector3.Distance(was, side == 0 ? mesh.LiveBalls.Right : mesh.LiveBalls.Left) < 1f, $"{frame} {side}");
            }
            Assert.True(mesh.Body(first + frame).A[0].Z < mesh.Body(first + HeroCast.Gather).A[0].Z - 1f, $"{frame}: {mesh.Body(first + frame).A[0].Z} {mesh.Body(first + HeroCast.Gather).A[0].Z}");
        }
        foreach (int[] order in new[] { new[] { HeroCast.Release, HeroCast.Kick, HeroCast.Brace, HeroCast.Return, HeroCast.Lower }, [HeroCast.Brace, HeroCast.Draw, HeroCast.Coil] })
            for (int i = 1; i < order.Length; i++) Assert.True(mesh.Gem(first + order[i]).Y < mesh.Gem(first + order[i - 1]).Y, $"{order[i]}번 장에서 도로 뻗는다");
    }

    /// <summary>시전 시간이 없는 주문도 휘두르는 장이 적어도 한 틱은 보인다. 판을 처음 그릴 때는 쏜 지 이미 한 틱이 지나 있다.</summary>
    [Fact]
    public void InstantSpell_ShowsTheSwing()
    {
        var h = Caster("teleport", Vector2.UnitX);
        h.CastReleaseTick = 10;
        Assert.Equal([HeroCast.Swing, HeroCast.Swing, HeroCast.Release, HeroCast.Release, HeroCast.Kick], new[] { 11f, 12f, 13f, 14f, 15f }.Select(t => Sample(h, t)!.Value.Frame));
    }

    /// <summary>쏘고 걸어 나가면 상체만 거두는 장을 잠깐 얹는다. 걸음은 끊기지 않는다.</summary>
    [Fact]
    public void Cast_PutsTheStaffAwayWhileWalkingOff()
    {
        var h = Caster("firebolt", Vector2.UnitX);
        h.CastReleaseTick = 10;
        h.Anim.Play(ClipKind.Walk, true);
        Assert.Equal([HeroCast.Brace, HeroCast.Return, HeroCast.Lower, 0], new[] { 16f, 20f, 24f, 27f }.Select(t => Sample(h, t)?.Frame ?? 0));
        var mesh = Mesh();
        var (walk, fire) = (mesh.Find("walk")!, mesh.Find("fire")!);
        var shot = new HeroSteps();
        shot.Reset(6);
        shot.Show(mesh, walk, 0, 2.2f, 6, null, default, 0f);
        var pick = shot.Show(mesh, walk, 0, 2.4f, 6, Sample(h, 15), default, World.Dt);
        Assert.True(pick.Walks);
        Assert.Equal(walk.First + 2, pick.Cell);
        Assert.Equal(fire.First + HeroCast.Brace - 1, pick.Over);
        mesh.Follow(pick.Cell, 1f, planted: true);
        var (feet, gem) = (mesh.LiveFeet, mesh.LiveGem);
        mesh.Follow(pick.Cell, 1f, planted: true, over: pick.Over);
        Assert.Equal(feet, mesh.LiveFeet);
        Assert.True(Vector3.Distance(gem, mesh.LiveGem) > 5f);
    }

    /// <summary>등을 보이고 파이어 볼트를 쏠 때 지팡이 끝이 두건 오른쪽에 서서 탄이 나가는 쪽을 가리키고, 두 발은 그대로다.</summary>
    [Theory]
    [InlineData(-.28f)]
    [InlineData(0f)]
    [InlineData(.55f)]
    public void Firebolt_AimsAcrossTheBack(float x)
    {
        var h = Caster("firebolt", Vector2.Normalize(new(x, -1f)));
        (h.SpellCastTotal, h.CastReleaseTick) = (.2f, 40);
        var mesh = Mesh();
        foreach (var (tick, frame) in new[] { (40, HeroCast.Release), (43, HeroCast.Kick), (46, HeroCast.Brace) })
        {
            var shot = Sample(h, tick)!.Value;
            Assert.Equal(frame, shot.Frame);
            Assert.Equal("fire_back", shot.Motion);
            int cell = mesh.Find(shot.Motion)!.First + frame - 1;
            mesh.Follow(cell, 1f, planted: true);
            var feet = mesh.LiveFeet;
            mesh.Follow(cell, 1f, planted: true, aim: shot.Aim);
            Assert.Equal(feet, mesh.LiveFeet);
            // 지팡이 끝의 바닥 자리가 쏘는 쪽 줄에서 벗어난 거리
            var ground = mesh.OnFloor(mesh.LiveGem, HeroMesh.Yaw(4)).Ground;
            Assert.InRange(ground.Y * h.Facing.X - ground.X * h.Facing.Y, 1f, 9f);
        }
        Assert.Equal(0f, Sample(h, 60)!.Value.Aim);
        h.Facing = Vector2.UnitX;
        Assert.Equal(0f, Sample(h, 40)!.Value.Aim);
    }

    /// <summary>쏘고 나서 걷는 쪽을 틀면 다리가 먼저 돌고 상체는 쏜 쪽에 잠깐 남는다. 지팡이는 가슴 앞을 거쳐 거두고, 한 장에 몸 반대쪽으로 건너뛰거나 도로 내지르지 않는다.</summary>
    [Theory]
    [InlineData("walk", 2)]
    [InlineData("walk", 4)]
    [InlineData("run", 3)]
    public void Cast_PullsTheStaffInWhileTurningAway(string name, int turn)
    {
        var mesh = Mesh();
        var (cast, motion, fire) = (mesh.Find("cast")!, mesh.Find(name)!, mesh.Find("fire")!);
        for (int from = 0; from < 8; from++)
        {
            // 등을 보이고 쏘던 자세는 거두는 동안에도 그대로 쓴다
            var set = from == 4 ? mesh.Find("fire_back")! : fire;
            var h = Caster("firebolt", FacingMath.FromColumn(from, 8));
            (h.SpellCastTotal, h.CastReleaseTick) = (.2f, 10);
            var steps = new HeroSteps();
            steps.Reset(from);
            HeroSteps.Shot shot = default;
            for (int t = 11; t < 16; t++) shot = steps.Show(mesh, cast, 1, 0f, from, Sample(h, t), default, World.Dt);
            var gem = Gem(shot);
            int to = (from + turn) % 8;
            h.Anim.Play(name == "run" ? ClipKind.Run : ClipKind.Walk, true);
            h.Facing = FacingMath.FromColumn(to, 8);
            var seen = new List<int>();
            for (int t = 16; t < 44; t++)
            {
                shot = steps.Show(mesh, motion, 0, (t - 15) * World.Dt / motion.Step, to, Sample(h, t), default, World.Dt);
                int upper = shot.Over < 0 ? shot.Cell : shot.Over, frame = upper < set.First || upper >= set.First + set.Frames ? 0 : upper - set.First + 1;
                if (seen.Count == 0 || seen[^1] != frame) seen.Add(frame);
                float moved = Vector2.Distance(gem, Gem(shot));
                Assert.True(moved < 34f, $"{from}쪽에서 {t}틱: {moved}");
                gem = Gem(shot);
            }
            Assert.Equal([HeroCast.Kick, HeroCast.Brace, HeroCast.Return, HeroCast.Lower, 0], seen);      // 다리가 도는 틱에는 팔이 기다린다
            Assert.Equal(0f, shot.Aim);
        }

        Vector2 Gem(in HeroSteps.Shot s)
        {
            mesh.Follow(s.Cell, 1f, stride: s.Feet, planted: true, over: s.Over, aim: s.Aim);
            var at = mesh.OnScreen(mesh.LiveGem, s.Face);
            return new(at.X, at.Y);
        }
    }

    /// <summary>등을 보이고 쏜 뒤 어느 쪽으로 걸어 나가도 뻗은 지팡이가 머리 위로 휙 넘어가지 않는다.</summary>
    [Theory]
    [InlineData("walk", "firebolt")]
    [InlineData("run", "firebolt")]
    [InlineData("walk", "lightning")]
    [InlineData("run", "lightning")]
    public void Cast_KeepsTheStaffFromSweepingOverTheHead(string name, string spell)
    {
        var mesh = Mesh();
        var (cast, motion) = (mesh.Find("cast")!, mesh.Find(name)!);
        var worst = (Moved: 0f, Where: "");
        // 화면은 판의 틱과 어긋나게 그려지기도 하고, 쏜 뒤 바로 걷기도 늦게 걷기도 한다
        foreach (int leave in new[] { 13, 15, 16, 18, 21 })
        foreach (float late in new[] { 0f, .3f, .6f })
        for (int to = 0; to < 8; to++)
        {
            if (to == 4) continue;
            var h = Caster(spell, FacingMath.FromColumn(4, 8));
            (h.SpellCastTotal, h.CastReleaseTick) = (.2f, 10);
            var steps = new HeroSteps();
            steps.Reset(4);
            HeroSteps.Shot shot = default;
            float was = 10f;
            float At(int t) => t + (t % 2 == 0 ? late : 0f);
            float Dt(int t) => (At(t) - was) * World.Dt;
            for (int t = 11; t < leave; was = At(t), t++) shot = steps.Show(mesh, cast, 1, 0f, 4, Sample(h, At(t)), default, Dt(t));
            var gem = Gem(shot);
            h.Anim.Play(name == "run" ? ClipKind.Run : ClipKind.Walk, true);
            h.Facing = FacingMath.FromColumn(to, 8);
            for (int t = leave; t < leave + 28; was = At(t), t++)
            {
                shot = steps.Show(mesh, motion, 0, (At(t) - leave + 1f) * World.Dt / motion.Step, to, Sample(h, At(t)), default, Dt(t));
                float moved = Vector2.Distance(gem, Gem(shot));
                if (moved > worst.Moved) worst = (moved, $"{leave}틱에 {to}쪽으로 나가 {t}틱({late}): {moved}");
                gem = Gem(shot);
            }
        }
        Assert.True(worst.Moved < 24f, worst.Where);

        Vector2 Gem(in HeroSteps.Shot s)
        {
            mesh.Follow(s.Cell, 1f, stride: s.Feet, planted: true, over: s.Over, aim: s.Aim);
            var at = mesh.OnScreen(mesh.LiveGem, s.Face);
            return new(at.X, at.Y);
        }
    }

    /// <summary>적을 등지고 걸으며 잇따라 쏴도 시전하는 몸은 내내 적을 본다. 시전을 시작한 틱에는 판의 방향이 아직 걷는 쪽이다.</summary>
    [Fact]
    public void Cast_DoesNotFlickerBetweenShots()
    {
        var t = CombatKit.World(RealArtDefs.Defs);
        CombatKit.ClearWeapons(t.World);
        CombatKit.SetWeapon(t.World, 0, "firebolt", 1);
        t.Step();
        var enemy = t.AddEnemy(t.Hero.Pos - new Vector2(160f, 0f), "zombie");
        int behind = 0;
        for (int i = 0; i < 240; i++)
        {
            (t.Hero.Mana, t.Hero.Hp, enemy.Hp) = (t.Hero.Stats[StatKey.MaxMana], t.Hero.MaxHp, 1e6f);
            t.World.Command = new PlayerCommand(Vector2.UnitX, CommandButtons.Spell1);
            t.Step();
            if (t.Hero.SpellCast <= 0f || i < 2) continue;
            if (t.Hero.Facing.X > 0f) behind++;
            Assert.True(HeroCast.Toward(t.World).X < 0f, $"{i} {t.Hero.SpellCast} {t.Hero.SpellCastTotal} {t.Hero.Facing} {t.World.Enemies.TryGet(t.Hero.TargetId, out _)} {enemy.Pos - t.Hero.Pos} {enemy.Life}");
        }
        Assert.True(behind > 1, "시전을 시작한 틱이 걷는 쪽을 본 적이 없다");
    }

    /// <summary>발소리는 보이는 발이 땅에 닿을 때마다 한 번이다. 걷기와 달리기 모두 한 바퀴에 두 번이고, 서 있거나 막 나타났을 때는 나지 않는다.</summary>
    [Theory]
    [InlineData("walk", 66f)]
    [InlineData("run", 148f)]
    public void Falls_CountTheFeetThatLand(string name, float speed)
    {
        var mesh = Mesh();
        var (idle, motion) = (mesh.Find("idle")!, mesh.Find(name)!);
        var steps = new HeroSteps();
        steps.Reset(6);
        for (int i = 0; i < 30; i++) steps.Show(mesh, idle, 0, 0f, 6, null, default, World.Dt);
        Assert.Equal(0, steps.Falls);
        float clock = HeroGait.First + .4f, perTick = name == "run" ? World.Dt / motion.Step : World.Dt / motion.Step * speed / 95f;
        var pos = Vector2.Zero;
        var ticks = new List<int>();
        for (int i = 0; i < 400; i++)
        {
            pos.X += speed * World.Dt;
            int was = steps.Falls;
            steps.Show(mesh, motion, 0, clock + i * perTick, 6, null, pos, World.Dt, Vector2.UnitX, 95f);
            if (steps.Falls != was) ticks.Add(i);
        }
        float half = motion.Frames / 2f / perTick;
        Assert.InRange(ticks.Count, (int)(400 / half) - 1, (int)(400 / half) + 1);
        for (int i = 2; i < ticks.Count; i++) Assert.InRange(ticks[i] - ticks[i - 1], half - 1.5f, half + 1.5f);
        // 멈추면 떠 있던 발을 한 번 디디고 끝이다
        int walked = steps.Falls;
        for (int i = 0; i < 60; i++) steps.Show(mesh, idle, 0, 0f, 6, null, pos, World.Dt);
        Assert.InRange(steps.Falls - walked, 0, 2);
    }

    /// <summary>연사는 발마다 몸짓이 다르고, 내지른 지팡이의 자리는 같다. 서서 다시 쏘면 첫 발부터 센다.</summary>
    [Theory]
    [InlineData("fire")]
    [InlineData("fire_back")]
    public void Repeat_ChangesTheBodyButNotTheAim(string name)
    {
        var mesh = Mesh();
        var (cast, set) = (mesh.Find("cast")!, mesh.Find(name)!);
        var steps = new HeroSteps();
        steps.Reset(6);
        int[] first = [HeroCast.Load, HeroCast.Gather, HeroCast.Swing, HeroCast.Release, HeroCast.Kick], again = [HeroCast.Draw, HeroCast.Coil, HeroCast.Swing, HeroCast.Release, HeroCast.Kick];
        var cells = new List<int>();
        foreach (int[] shot in new[] { first, again, again, again, again, [HeroCast.Brace, HeroCast.Return, HeroCast.Plant], first })
            foreach (int frame in shot)
            {
                int cell = steps.Show(mesh, cast, 1, 0f, 6, new HeroCast.Shot(name, frame), default, World.Dt).Cell;
                if (frame == HeroCast.Release) cells.Add(cell);
                if (frame > HeroCast.Kick && frame < HeroCast.Draw) Assert.Equal(set.First + frame - 1, cell);
            }
        Assert.Equal(6, cells.Count);
        Assert.Equal(set.First + HeroCast.Release - 1, cells[0]);
        Assert.Equal((cells[0], cells[1], cells[2]), (cells[5], cells[3], cells[4]));
        Assert.Equal(3, cells.Distinct().Count());
        foreach (int cell in cells) Assert.InRange(Vector3.Distance(mesh.Gem(cells[0]), mesh.Gem(cell)), 0f, .5f);
        foreach (int cell in new[] { cells[1], cells[2] }) Assert.True((mesh.Body(cells[0]).Y - mesh.Body(cell).Y).Length() > .03f);
    }

    /// <summary>계속 뿜는 동안 몸은 눌렸다 돌아오지만 지팡이 끝은 흔들리지 않는다.</summary>
    [Fact]
    public void Channel_PressesTheBodyAndHoldsTheStaff()
    {
        var mesh = Mesh();
        var channel = mesh.Find("channel")!;
        var cells = Enumerable.Range(channel.First, channel.Frames).ToList();
        Assert.InRange(cells.Max(c => mesh.Waist(c, -1).Z) - cells.Min(c => mesh.Waist(c, -1).Z), 1.8f, 4f);
        Assert.All(cells, c => Assert.InRange(Vector3.Distance(mesh.Gem(c), mesh.Gem(cells[0])), 0f, 2.6f));
    }

    /// <summary>어느 쪽으로 걷고 뛰어도 디딘 발은 옆으로 갈 때만큼 땅에 붙어 있다. 위아래로는 화면에서 같은 빠르기라도 땅을 두 배 가므로, 걸음을 앞당기고 보폭을 늘려 따라잡는다.</summary>
    [Theory]
    [InlineData("walk", 66f, 1, 0, 7.5f)]
    [InlineData("walk", 66f, 0, 1, 7.5f)]
    [InlineData("walk", 66f, 0, -1, 7.5f)]
    [InlineData("walk", 66f, 1, 1, 7.5f)]
    [InlineData("walk", 66f, -1, -1, 7.5f)]
    [InlineData("run", 148f, 1, 0, 1.5f)]
    [InlineData("run", 148f, 0, 1, 1.5f)]
    [InlineData("run", 148f, 0, -1, 1.5f)]
    [InlineData("run", 148f, 1, 1, 1.5f)]
    [InlineData("run", 148f, -1, -1, 1.5f)]
    public void Steps_HoldTheGroundInEveryDirection(string name, float speed, int x, int y, float most)
    {
        var mesh = Mesh();
        var motion = mesh.Find(name)!;
        var way = Vector2.Normalize(new(x, y));
        int dir = FacingMath.ToColumn(way, 8), falls = 0;
        var (steps, pos) = (new HeroSteps(), Vector2.Zero);
        steps.Reset(dir);
        var was = new Vector2?[4];
        float slid = 0f, perTick = name == "run" ? World.Dt / motion.Step : World.Dt / motion.Step * speed / 95f;
        for (int i = 0; i < 480; i++)
        {
            pos += way * speed * World.Dt;
            var shot = steps.Show(mesh, motion, 0, HeroGait.First + .4f + i * perTick, dir, null, pos, World.Dt, way, 95f);
            mesh.Follow(shot.Cell, 1f, next: shot.Next, part: shot.Part, stride: shot.Feet, planted: true);
            if (i == 120) (falls, slid) = (steps.Falls, 0f);
            for (int side = 0; side < 2; side++)
            {
                var (heel, ball) = side == 0 ? (mesh.LiveFeet.Right, mesh.LiveBalls.Right) : (mesh.LiveFeet.Left, mesh.LiveBalls.Left);
                bool down = MathF.Min(heel.Z, ball.Z) < 1.1f;
                Vector2 h = pos + mesh.OnFloor(heel with { Z = 0f }, shot.Face).Ground, b = pos + mesh.OnFloor(ball with { Z = 0f }, shot.Face).Ground;
                // 뒤꿈치와 앞꿈치 가운데 땅에 닿은 쪽
                var (at, held) = heel.Z < ball.Z - .15f ? (h, was[side]) : (b, was[side + 2]);
                if (down && held is { } last) slid += Vector2.Distance(at, last);
                (was[side], was[side + 2]) = (down ? h : null, down ? b : null);
            }
        }
        falls = steps.Falls - falls;
        Assert.InRange(falls, 8, 40);
        Assert.True(slid / falls < most, $"한 걸음에 {slid / falls:F1}px");
    }

    /// <summary>땅을 더 가는 위아래로는 걸음이 잦다. 옆으로는 만들어 둔 걸음 그대로고, 어느 쪽이든 박자는 고르다.</summary>
    [Theory]
    [InlineData("walk", 66f)]
    [InlineData("run", 148f)]
    public void Steps_QuickenWhereTheGroundIsLonger(string name, float speed)
    {
        Assert.Equal(1f, HeroBlend.Cadence(name, Vector2.UnitX), 4);
        Assert.InRange(HeroBlend.Cadence(name, Vector2.UnitY), 1.2f, 1.5f);
        var mesh = Mesh();
        var motion = mesh.Find(name)!;
        foreach (var way in new[] { Vector2.UnitX, Vector2.UnitY, -Vector2.UnitY, Vector2.Normalize(Vector2.One) })
        {
            int dir = FacingMath.ToColumn(way, 8);
            var steps = new HeroSteps();
            steps.Reset(dir);
            var ticks = new List<int>();
            float perTick = name == "run" ? World.Dt / motion.Step : World.Dt / motion.Step * speed / 95f;
            for (int i = 0; i < 600; i++)
            {
                int was = steps.Falls;
                // 판의 시계는 한 바퀴마다 되감긴다
                steps.Show(mesh, motion, 0, (HeroGait.First + .4f + i * perTick) % motion.Frames, dir, null, way * (speed * World.Dt * i), World.Dt, way, 95f);
                if (steps.Falls != was) ticks.Add(i);
            }
            float half = motion.Frames / 2f / perTick / HeroBlend.Cadence(name, way);
            for (int i = 2; i < ticks.Count; i++) Assert.InRange(ticks[i] - ticks[i - 1], half - 1.6f, half + 1.6f);
            Assert.InRange(ticks.Count, (int)(600 / half) - 1, (int)(600 / half) + 1);
        }
    }

    /// <summary>원소 자세가 없는 짧은 주문도 나가기 전에 다 돌아서 있다.</summary>
    [Theory]
    [InlineData(12, 4)]
    [InlineData(6, 3)]
    public void Turn_EndsBeforeAnySpellLeaves(int total, int turn)
    {
        var mesh = Mesh();
        var (idle, cast) = (mesh.Find("idle")!, mesh.Find("cast")!);
        var steps = new HeroSteps();
        steps.Reset(0);
        steps.Show(mesh, idle, 1, 0f, 0, null, default, World.Dt);
        int turned = 0;
        for (int t = 0; t < total; t++)
        {
            var shot = steps.Show(mesh, cast, 1 + t / 2, 0f, turn, null, default, World.Dt, left: (total - t) * World.Dt);
            if (shot.Over >= 0) turned = t + 1;
        }
        Assert.InRange(turned, 2, (int)(.7f * total) + 2);
        Assert.True(turned < total);
    }

    /// <summary>서서 크게 돌면 45도마다 발을 바꿔 딛는 장이 보이고, 정반대로는 앞을 보이며 돈다.</summary>
    [Theory]
    [InlineData(0, 2, 2)]
    [InlineData(0, 5, 3)]
    [InlineData(2, 6, 4)]
    [InlineData(6, 2, 4)]
    [InlineData(0, 4, 4)]
    public void Turn_StepsAroundInPlace(int from, int to, int count)
    {
        var mesh = Mesh();
        var (idle, pivot) = (mesh.Find("idle")!, mesh.Find("pivot")!);
        var steps = new HeroSteps();
        steps.Reset(from);
        steps.Show(mesh, idle, 1, 0f, from, null, default, World.Dt);
        var cells = new List<int>();
        var faces = new List<float> { HeroMesh.Yaw(from) };
        int ticks = 0;
        for (; ticks < 30; ticks++)
        {
            var shot = steps.Show(mesh, idle, 1, 0f, to, null, default, World.Dt);
            if (shot.Cell == idle.First) { Assert.Equal(HeroMesh.Yaw(to), shot.Face, 3); break; }
            Assert.InRange(shot.Cell, pivot.First, pivot.First + pivot.Frames - 1);
            if (cells.Count > 0 && cells[^1] == shot.Cell) continue;
            cells.Add(shot.Cell);
            faces.Add(shot.Face);
        }
        Assert.Equal(count, cells.Count);
        Assert.InRange(ticks, 2 * count - 1, 2 * count + 1);
        for (int i = 1; i < cells.Count; i++) Assert.Equal(cells[i - 1] + 1, cells[i]);
        for (int i = 1; i < faces.Count; i++) Assert.Equal(MathF.PI / 4f, MathF.Abs(MathF.IEEERemainder(faces[i] - faces[i - 1], MathF.Tau)), 3);
        if (count == 4 && from != 0) Assert.Contains(faces, f => MathF.Abs(MathF.IEEERemainder(f - HeroMesh.Yaw(0), MathF.Tau)) < .01f);
    }

    /// <summary>등 뒤로 쏠 때 다리는 돌아서고 상체는 지팡이를 든다. 휘두르기 전에 다 돌아서 있다.</summary>
    [Theory]
    [InlineData(12)]
    [InlineData(8)]
    public void Turn_EndsBeforeTheSwing(int total)
    {
        var mesh = Mesh();
        var (idle, cast, pivot, fire) = (mesh.Find("idle")!, mesh.Find("cast")!, mesh.Find("pivot")!, mesh.Find("fire_back")!);
        var h = Caster("firebolt", -Vector2.UnitY);
        h.SpellCastTotal = total * World.Dt;
        var steps = new HeroSteps();
        steps.Reset(0);
        steps.Show(mesh, idle, 1, 0f, 0, null, default, World.Dt);
        int turned = 0;
        for (int t = 0; t < total; t++)
        {
            h.SpellCast = (total - t) * World.Dt;
            var pick = Sample(h, t)!.Value;
            var shot = steps.Show(mesh, cast, 1, 0f, 4, pick, default, World.Dt, left: h.SpellCast);
            if (shot.Over >= 0)
            {
                turned++;
                Assert.InRange(shot.Cell, pivot.First, pivot.First + pivot.Frames - 1);
                Assert.Equal(fire.First + pick.Frame - 1, shot.Over);
                Assert.True(pick.Frame < HeroCast.Swing || total < 12, $"{t}: {pick.Frame}");
            }
            else Assert.Equal(HeroMesh.Yaw(4), shot.Face, 3);
            if (pick.Frame == HeroCast.Release) Assert.Equal(-1, shot.Over);
        }
        Assert.InRange(turned, 4, 9);
    }

    /// <summary>걷거나 뛰다 돌아서는 동안 디딘 발은 땅에서 밀리지 않고, 걸음으로 돌아올 때도 그 자리에서 잇는다.</summary>
    [Theory]
    [InlineData("walk", 66f)]
    [InlineData("run", 148f)]
    public void Turn_KeepsThePlantedFootOnTheGround(string name, float speed)
    {
        var mesh = Mesh();
        var motion = mesh.Find(name)!;
        var turning = mesh.Find("turn_" + name)!;
        // 다리가 닿지 않을 만큼 몸이 멀어지면 발은 몸에 끌려간다. 한 틱에 몸이 가는 거리보다 많이 밀리지 않는다
        float most = 2f * speed * World.Dt, turns = 0f, joint = 0f;
        for (int phase = 0; phase < 16; phase++)
            foreach (int turn in new[] { 2, -2, 3, -3, 4 })
            {
                const int from = 6;
                int to = (from + turn + 8) % 8;
                var way = FacingMath.FromColumn(to, 8);
                var (steps, pos) = (new HeroSteps(), Vector2.Zero);
                steps.Reset(from);
                steps.Show(mesh, motion, 0, phase, from, null, pos, World.Dt);
                Vector2? last = null;
                int side = -1;
                for (int i = 1; i < 24; i++)
                {
                    pos += way * speed * World.Dt;
                    var shot = steps.Show(mesh, motion, 0, phase + i * World.Dt / motion.Step, to, null, pos, World.Dt, way, speed);
                    bool still = shot.Cell >= turning.First && shot.Cell < turning.First + turning.Frames;
                    Assert.True(still || side >= 0, $"{name} {phase} {turn}");
                    if (side < 0) side = mesh.Rests(shot.Cell, 1) ? 1 : 0;
                    mesh.Follow(shot.Cell, 1f, next: shot.Walks ? shot.Next : -1, part: shot.Walks ? shot.Part : 0f, stride: shot.Feet, planted: true);
                    var at = pos + mesh.OnFloor(side == 1 ? mesh.LiveFeet.Left : mesh.LiveFeet.Right, shot.Face).Ground;
                    float slid = last is { } was ? ((at - was) * new Vector2(1f, 2f)).Length() : 0f;
                    last = at;
                    if (still) turns = MathF.Max(turns, slid);
                    else
                    {
                        joint = MathF.Max(joint, slid);
                        break;
                    }
                }
            }
        Assert.True(turns < most + 1.3f, $"돌아서는 동안 {turns}");
        Assert.True(joint < most + 3f, $"걸음으로 이을 때 {joint}");
    }

    /// <summary>돌다가 멈추면 돌던 몸짓을 마저 하고 선다. 그동안 디딘 발은 그 자리에 있고, 멈추는 장은 그 발이 있던 걸음의 것이다.</summary>
    [Theory]
    [InlineData("walk", 66f)]
    [InlineData("run", 148f)]
    public void Turn_StopsOnThePlantedFoot(string name, float speed)
    {
        var mesh = Mesh();
        var (idle, motion, turning, off) = (mesh.Find("idle")!, mesh.Find(name)!, mesh.Find("turn_" + name)!, mesh.Find(name + "_off")!);
        var starts = new HashSet<int>();
        for (int phase = 0; phase < 16; phase++)
            foreach (int turn in new[] { 2, -2, 3, -3, 4 })
                for (int after = 1; after <= 6; after++)
                {
                    int to = (6 + turn + 8) % 8;
                    var way = FacingMath.FromColumn(to, 8);
                    var (steps, pos) = (new HeroSteps(), Vector2.Zero);
                    steps.Reset(6);
                    steps.Show(mesh, motion, 0, phase, 6, null, pos, World.Dt);
                    HeroSteps.Shot shot = default;
                    for (int i = 1; i <= after; i++)
                    {
                        pos += way * speed * World.Dt;
                        shot = steps.Show(mesh, motion, 0, phase + i * World.Dt / motion.Step, to, null, pos, World.Dt, way, speed);
                    }
                    if (shot.Walks) continue;
                    int side = mesh.Rests(shot.Cell, 1) ? 1 : 0;
                    for (int i = 0; i < 60; i++)
                    {
                        var was = Ground(shot, side, pos);
                        bool turned = shot.Cell >= turning.First && shot.Cell < turning.First + turning.Frames;
                        shot = steps.Show(mesh, idle, 1, 0f, to, null, pos, World.Dt);
                        if (!turned) continue;
                        float slid = ((Ground(shot, side, pos) - was) * new Vector2(1f, 2f)).Length();
                        // 다리가 닿지 않을 때만 조금 끌려간다
                        Assert.True(slid < 4f, $"{phase} {turn} {after}: {slid}");
                        if (shot.Cell >= turning.First && shot.Cell < turning.First + turning.Frames) continue;
                        Assert.InRange(shot.Cell, off.First, off.First + off.Frames - 1);
                        starts.Add((shot.Cell - off.First) / (off.Frames / HeroGait.Phases));
                    }
                    Assert.Equal((idle.First, HeroMesh.Yaw(to), default(HeroBlend.Stride)), (shot.Cell, shot.Face, shot.Feet));
                }
        Assert.True(starts.Count > 2, string.Join(' ', starts));

        Vector2 Ground(HeroSteps.Shot s, int side, Vector2 at)
        {
            mesh.Follow(s.Cell, 1f, stride: s.Feet, planted: true);
            return at + mesh.OnFloor(side == 1 ? mesh.LiveFeet.Left : mesh.LiveFeet.Right, s.Face).Ground;
        }
    }

    /// <summary>도는 도중에 다시 돌려도 보이는 각은 45도보다 크게 뛰지 않고, 마지막에 누른 쪽에서 끝난다.</summary>
    [Theory]
    [InlineData("idle")]
    [InlineData("walk")]
    public void Turn_CanChangeItsMind(string name)
    {
        var mesh = Mesh();
        var motion = mesh.Find(name)!;
        for (int from = 0; from < 8; from++)
            for (int mid = 0; mid < 8; mid++)
                for (int to = 0; to < 8; to++)
                    for (int after = 1; after < 8; after += 2)
                    {
                        var steps = new HeroSteps();
                        steps.Reset(from);
                        float face = steps.Show(mesh, motion, 1, 0f, from, null, default, World.Dt).Face;
                        for (int i = 1; i < 40; i++)
                        {
                            var shot = steps.Show(mesh, motion, 1, i * .3f, i <= after ? mid : to, null, default, World.Dt);
                            Assert.InRange(shot.Cell, 0, mesh.Motions.Sum(m => m.Frames) - 1);
                            Assert.True(MathF.Abs(MathF.IEEERemainder(shot.Face - face, MathF.Tau)) < MathF.PI / 2f + .01f, $"{from} {mid} {to} {after} {i}");
                            face = shot.Face;
                        }
                        Assert.Equal(0f, MathF.IEEERemainder(face - HeroMesh.Yaw(to), MathF.Tau), 3);
                    }
    }

    /// <summary>돌아선 뒤에는 그림의 걸음 시계가 판의 것보다 여러 바퀴 앞서거나 뒤질 수 있다. 발의 보폭은 그래도 같다.</summary>
    [Fact]
    public void WalkClock_WrapsBothWays()
    {
        var walk = Mesh().Find("walk")!;
        var extra = HeroBlend.WalkExtra("walk", -Vector2.UnitY);
        for (float at = 0f; at < 16f; at += .25f)
        {
            var here = HeroBlend.Plant(walk, at, extra, 66f);
            foreach (int turns in new[] { -3, -2, -1, 1, 4 })
            {
                var there = HeroBlend.Plant(walk, at + 16f * turns, extra, 66f);
                Assert.True(Vector3.Distance(here.Left, there.Left) + Vector3.Distance(here.Right, there.Right) + MathF.Abs(here.Dip - there.Dip) < .01f, $"{at} {turns}");
            }
        }
    }

    /// <summary>방을 옮겨 포탈에서 걸어 나올 때는 걷는 쪽이 없다. 앞 방에서 비스듬히 걷던 보폭을 쓰지 않는다.</summary>
    [Fact]
    public void Walk_ForgetsTheLastStride()
    {
        var mesh = Mesh();
        var walk = mesh.Find("walk")!;
        HeroSteps steps = new(), other = new();
        steps.Reset(4);
        other.Reset(0);
        for (int i = 0; i < 20; i++) steps.Show(mesh, walk, 0, 2f + i * .2f, 4, null, default, World.Dt, -Vector2.UnitY, 66f);
        steps.Reset(0);
        for (int i = 0; i < 20; i++)
            Assert.Equal(other.Show(mesh, walk, 0, 2f + i * .2f, 0, null, default, World.Dt), steps.Show(mesh, walk, 0, 2f + i * .2f, 0, null, default, World.Dt));
    }

    /// <summary>나서고 멈추고 돌아서고 쏘는 장이 없는 메시로는 원래 동작만 보이고, 멈춘 뒤 걸리는 데가 없다.</summary>
    [Fact]
    public void Mesh_WithoutTheAddedPosesStillWorks()
    {
        var raw = new MemoryStream();
        using (var zip = new GZipStream(File.OpenRead(Path.Combine(RealData.RepoRoot(), "src", "DiabloDefenceRemastered", "OwnAssets", "heroes", "crow.mesh")), CompressionMode.Decompress)) zip.CopyTo(raw);
        var bytes = raw.ToArray();
        string[] added = ["walk_on", "run_on", "walk_off", "run_off", "jog", "pivot", "turn_walk", "turn_run", "push_walk", "push_run", "fire", "cold", "bolt", "fire_back", "bolt_back", "channel_on", "channel_off", "fire_2", "fire_3", "fire_back_2", "fire_back_3", "rein"];
        foreach (var name in added)
        {
            int at = bytes.AsSpan().IndexOf([(byte)name.Length, .. Encoding.ASCII.GetBytes(name)]);
            Assert.True(at > 0, name);
            bytes[at + 1] = (byte)'~';
        }
        var packed = new MemoryStream();
        using (var zip = new GZipStream(packed, CompressionLevel.Fastest, true)) zip.Write(bytes);
        packed.Position = 0;
        var mesh = HeroMesh.Read(packed);
        Assert.All(added, name => Assert.Null(mesh.Find(name)));
        var (idle, walk, run, cast, channel) = (mesh.Find("idle")!, mesh.Find("walk")!, mesh.Find("run")!, mesh.Find("cast")!, mesh.Find("channel")!);
        var steps = new HeroSteps();
        steps.Reset(0);
        HeroMesh.Motion[] order = [idle, walk, run, walk, idle, cast, walk, idle, channel, idle, run, idle];
        for (int i = 0; i < order.Length * 9; i++)
        {
            var motion = order[i / 9];
            var shot = steps.Show(mesh, motion, 1, i * .3f, i / 9 * 3 % 8, motion == cast ? new HeroCast.Shot("fire", 5) : null, new Vector2(i, 0f), World.Dt, Vector2.UnitX, 66f);
            Assert.InRange(shot.Cell, motion.First, motion.First + motion.Frames - 1);
        }
        var gait = new HeroGait();
        gait.Show(mesh, walk, 3f, World.Dt);
        gait.Show(mesh, idle, 0f, World.Dt);
        Assert.False(gait.Settling);
    }

    /// <summary>돌아서고 쏘는 장에서도 발이 땅 밑으로 꺼지지 않고 한 발은 땅을 딛는다.</summary>
    [Fact]
    public void AddedPoses_StandOnTheGround()
    {
        var mesh = Mesh();
        foreach (var name in new[] { "fire", "cold", "bolt", "fire_back", "bolt_back", "fire_2", "fire_3", "fire_back_2", "fire_back_3", "channel_on", "channel_off", "pivot", "turn_walk", "turn_run", "push_walk", "push_run" })
        {
            var set = mesh.Find(name)!;
            for (int i = 0; i < set.Frames; i++)
            {
                mesh.Follow(set.First + i, 1f);
                float left = MathF.Min(mesh.LiveFeet.Left.Z, mesh.LiveBalls.Left.Z), right = MathF.Min(mesh.LiveFeet.Right.Z, mesh.LiveBalls.Right.Z);
                Assert.True(MathF.Min(left, right) > -.3f, $"{name} {i}: {left} {right}");
                if (name != "push_run") Assert.True(MathF.Min(left, right) < 1.6f, $"{name} {i}: {left} {right}");
                Assert.True(mesh.LiveHaft.Butt.Z > -.5f, $"{name} {i}: 지팡이 {mesh.LiveHaft.Butt.Z}");
            }
        }
    }

    /// <summary>채널은 겨누는 장으로 시작하고, 멈추면 거두는 장을 거쳐 선다.</summary>
    [Fact]
    public void Channel_OpensAndClosesWithItsOwnPoses()
    {
        var mesh = Mesh();
        var (idle, channel, on, off) = (mesh.Find("idle")!, mesh.Find("channel")!, mesh.Find("channel_on")!, mesh.Find("channel_off")!);
        var steps = new HeroSteps();
        steps.Reset(6);
        steps.Show(mesh, idle, 1, 0f, 6, null, default, World.Dt);
        var seen = new List<int>();
        for (int i = 0; i < 60; i++)
        {
            int cell = steps.Show(mesh, i < 30 ? channel : idle, 1, 0f, 6, null, default, World.Dt).Cell;
            if (seen.Count == 0 || seen[^1] != cell) seen.Add(cell);
        }
        Assert.Equal(Enumerable.Range(on.First, on.Frames).Append(channel.First).Concat(Enumerable.Range(off.First, off.Frames)).Append(idle.First), seen);
    }

    // 화면이 판을 읽는 순서대로 동작 이름과 방향을 고른다(WorldRenderer.HeroPose)
    private static (string Name, Vector2 Facing) Shown(Hero h)
    {
        if (HeroCast.Opening(h) is { } along) return ("channel", along);
        bool casts = h.Anim.Clip is ClipKind.CastFire or ClipKind.CastLightning or ClipKind.CastMagic;
        return (casts ? h.ChannelSlot >= 0 && h.Anim.Loop ? "channel" : "cast" : h.Anim.Clip switch { ClipKind.Walk => "walk", ClipKind.Run => "run", _ => "idle" }, h.Facing);
    }

    /// <summary>실제 판에서 등 뒤의 적에게 인페르노를 뿜기 시작하면 첫 그림부터 그쪽을 겨누는 장이다. 가던 쪽을 본 발사 자세가 번쩍이지 않는다.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Channel_StartsTowardTheFlame(bool walking)
    {
        var mesh = Mesh();
        var (on, channel) = (mesh.Find("channel_on")!, mesh.Find("channel")!);
        var t = CombatKit.World(RealArtDefs.Defs);
        CombatKit.ClearWeapons(t.World);
        CombatKit.SetWeapon(t.World, 0, "inferno", 1);
        var steps = new HeroSteps();
        steps.Reset(6);
        var (seen, early) = (new List<int>(), 0);
        t.AddEnemy(t.Hero.Pos - new Vector2(120f, 0f), "skeleton");
        for (int i = 0; i < 30; i++)
        {
            bool down = i >= 10;
            t.World.Command = new PlayerCommand(walking && !down ? Vector2.UnitX : default, down ? CommandButtons.Spell1 : CommandButtons.None);
            if (!walking && !down) t.Hero.Facing = Vector2.UnitX;
            t.Step();
            Assert.Equal(down, t.Hero.ChannelSlot >= 0);
            if (down && HeroCast.Opening(t.Hero) is not null) early++;
            var (name, facing) = Shown(t.Hero);
            var motion = mesh.Find(name)!;
            var pick = HeroBlend.Choose(t.Hero, t.Hero.Anim.Clip, facing, t.World.Tick, facing);
            var shot = steps.Show(mesh, motion, 1, name == "walk" ? t.Hero.Anim.Time / motion.Step : 0f, FacingMath.ToColumn(facing, 8), pick.Cast, t.Hero.Pos, World.Dt);
            if (!down) continue;
            Assert.Equal("channel", name);
            Assert.Equal(2, FacingMath.ToColumn(facing, 8));
            int upper = shot.Over >= 0 ? shot.Over : shot.Cell;
            if (seen.Count == 0 || seen[^1] != upper) seen.Add(upper);
        }
        Assert.True(early > 0, "판의 클립이 바로 바뀌면 이 규칙이 필요 없다");
        Assert.Equal(Enumerable.Range(on.First, on.Frames).Append(channel.First), seen);
    }

    /// <summary>실제 판에서 인페르노를 누르다 떼면 지팡이를 거두는 장만 보인다. 판에 잠깐 남는 시전 클립이나 짧게 누른 때의 시계가 한 번 쏜 주문처럼 보이게 하지 않는다.</summary>
    [Theory]
    [InlineData(60, false)]
    [InlineData(20, false)]
    [InlineData(6, false)]
    [InlineData(2, false)]
    [InlineData(40, true)]
    [InlineData(5, true)]
    public void Channel_ClosesWhenTheGameStopsIt(int held, bool walksOff)
    {
        var mesh = Mesh();
        var t = CombatKit.World(RealArtDefs.Defs);
        CombatKit.ClearWeapons(t.World);
        CombatKit.SetWeapon(t.World, 0, "inferno", 1);
        t.Hero.Facing = Vector2.UnitX;
        t.Step();
        var steps = new HeroSteps();
        steps.Reset(6);
        var seen = new List<int>();
        for (int i = 0; i < held + 60; i++)
        {
            bool down = i is >= 3 && i < 3 + held;
            t.World.Command = new PlayerCommand(!down && i > 3 && walksOff ? Vector2.UnitX : Vector2.Zero, down ? CommandButtons.Spell1 : CommandButtons.None);
            t.Step();
            Assert.Equal(down, t.Hero.ChannelSlot >= 0);
            var motion = mesh.Find(Shown(t.Hero).Name)!;
            var pick = HeroBlend.Choose(t.Hero, t.Hero.Anim.Clip, t.Hero.Facing, t.World.Tick, t.Hero.Facing);
            var shot = steps.Show(mesh, motion, 1, motion.Name == "walk" ? t.Hero.Anim.Time / motion.Step : 0f, 6, pick.Cast, t.Hero.Pos, World.Dt);
            if (i < 3 + held) continue;
            int upper = shot.Over >= 0 ? shot.Over : shot.Cell;
            if (seen.Count == 0 || seen[^1] != upper) seen.Add(upper);
        }
        var (off, idle, walk) = (mesh.Find(HeroCast.Closing)!, mesh.Find("idle")!, mesh.Find("walk")!);
        Assert.Equal(Enumerable.Range(off.First, off.Frames), seen.Take(off.Frames));
        var on = mesh.Find("walk_on")!;
        if (walksOff) Assert.All(seen.Skip(off.Frames), c => Assert.True(c >= walk.First && c < walk.First + walk.Frames || c >= on.First && c < on.First + on.Frames, $"{c}"));
        else Assert.Equal([idle.First], seen.Skip(off.Frames));
    }

    /// <summary>인페르노를 멈추고 다른 쪽으로 걸으면 상체도 곧 걷는 쪽을 본다. 판에는 다음 주문을 쏠 때까지 인페르노가 남아 있는데,
    /// 그동안 내내 불 쏘던 쪽으로 틀어 두면 걷는 쪽에서는 그리지 않는 얼굴과 어깨가 빠져 보인다.</summary>
    /// <param name="stands">멈추고 나서 서 있다 걷는 틱.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(30)]
    public void Channel_LetsTheShouldersFollowTheWalk(int stands)
    {
        var mesh = Mesh();
        static Vector2 Way(int d) => new(MathF.Cos(d * MathF.PI / 4f), MathF.Sin(d * MathF.PI / 4f));
        for (int from = 0; from < 8; from++)
        {
            var t = CombatKit.World(RealArtDefs.Defs);
            CombatKit.ClearWeapons(t.World);
            CombatKit.SetWeapon(t.World, 0, "inferno", 1);
            t.Hero.Facing = Way(from);
            t.Step();
            var steps = new HeroSteps();
            steps.Reset(FacingMath.ToColumn(t.Hero.Facing, 8));
            float Play(Vector2 move, bool fires)
            {
                t.World.Command = new PlayerCommand(move, fires ? CommandButtons.Spell1 : CommandButtons.None);
                t.Step();
                var (name, facing) = Shown(t.Hero);
                var motion = mesh.Find(name)!;
                var pick = HeroBlend.Choose(t.Hero, t.Hero.Anim.Clip, facing, t.World.Tick, facing);
                return steps.Show(mesh, motion, 1, name == "walk" ? t.Hero.Anim.Time / motion.Step : 0f, FacingMath.ToColumn(facing, 8), pick.Cast, t.Hero.Pos, World.Dt).Aim;
            }
            for (int to = 0; to < 8; to++)
            {
                t.Hero.Mana = t.Hero.Stats[StatKey.MaxMana];
                for (int i = 0; i < 20; i++) Play(default, true);
                Assert.True(t.Hero.ChannelSlot >= 0);
                for (int i = 0; i < stands; i++) Play(default, false);
                // 처음 나설 때와, 걷다가 다시 틀 때
                foreach (int way in new[] { to, to + 2 })
                    for (int i = 0; i < 40; i++)
                    {
                        float aim = Play(Way(way), false);
                        if (i >= 20) Assert.True(aim == 0f, $"{from * 45}도로 쏘고 {way * 45}도로 걸은 지 {i}틱: 상체가 {aim * 180f / MathF.PI:F0}도 틀어져 있다");
                    }
                for (int i = 0; i < 20; i++) Play(default, false);
            }
        }
    }

    /// <summary>채널을 멈추자마자 다른 주문을 쏘면 그 주문의 장으로 넘어간다.</summary>
    [Fact]
    public void Channel_GivesWayToTheNextSpell()
    {
        var mesh = Mesh();
        var (cast, channel, fire) = (mesh.Find("cast")!, mesh.Find("channel")!, mesh.Find("fire")!);
        var h = Caster("inferno", Vector2.UnitX);
        h.CastReleaseTick = 0;
        var steps = new HeroSteps();
        steps.Reset(6);
        for (int i = 0; i < 20; i++) steps.Show(mesh, channel, 1, 0f, 6, null, default, World.Dt);
        Assert.Equal(mesh.Find(HeroCast.Closing)!.First, steps.Show(mesh, cast, 1, 0f, 6, Sample(h, 20), default, World.Dt).Cell);
        (h.CastAnimSpell, h.SpellCast, h.SpellCastTotal) = (RealArtDefs.Defs.Weapons.Get("firebolt"), .2f, .2f);
        var pick = Sample(h, 21)!.Value;
        Assert.Equal(fire.First + pick.Frame - 1, steps.Show(mesh, cast, 1, 0f, 6, pick, default, World.Dt).Cell);
    }

    /// <summary>시전 시간이 없는 주문을 걸으며 쓰면 걷던 쪽을 본 채 쏜다. 앞서 쏘던 쪽으로 돌았다 오지 않는다.</summary>
    [Fact]
    public void InstantSpell_KeepsLookingWhereTheHeroWalks()
    {
        var t = CombatKit.World(RealArtDefs.Defs);
        CombatKit.ClearWeapons(t.World);
        CombatKit.SetWeapon(t.World, 0, "firebolt", 1);
        CombatKit.SetWeapon(t.World, 1, "teleport", 1);
        t.Step();
        t.Hero.Mana = t.Hero.Stats[StatKey.MaxMana];
        t.Hero.Facing = -Vector2.UnitX;
        var look = (Facing: Vector2.UnitY, Fired: -1);
        void Step(Vector2 move, CommandButtons buttons)
        {
            t.World.Command = new PlayerCommand(move, buttons);
            t.Step();
            look = HeroCast.Look(t.Hero, HeroCast.Toward(t.World), t.Hero.Anim.Clip, t.Hero.Anim.Done, look);
        }
        Step(default, CommandButtons.Spell1);
        for (int i = 0; i < 40; i++) Step(default, CommandButtons.None);
        Assert.Equal(-Vector2.UnitX, look.Facing);
        for (int i = 0; i < 10; i++) Step(Vector2.UnitX, CommandButtons.None);
        Assert.Equal(-Vector2.UnitX, look.Facing);          // 쏜 뒤 걸어도 쏘던 쪽을 기억한다
        int fired = t.Hero.CastReleaseTick;
        Step(Vector2.UnitX, CommandButtons.Spell2);
        Assert.True(t.Hero.CastReleaseTick > fired);
        Assert.Equal(ClipKind.Walk, t.Hero.Anim.Clip);
        Assert.Equal(Vector2.UnitX, look.Facing);
    }

    [Fact]
    public void Show_AllocatesNothing()
    {
        var mesh = Mesh();
        HeroMesh.Motion[] order = [.. new[] { "idle", "walk", "cast", "run", "channel", "cast", "walk", "idle" }.Select(n => mesh.Find(n)!)];
        var steps = new HeroSteps();
        var body = new CapeBody();
        var h = Caster("firebolt", Vector2.UnitX);
        steps.Reset(0);
        void Play(int i)
        {
            var motion = order[i / 12 % order.Length];
            h.CastReleaseTick = i / 12 * 12 - 4;
            h.Anim.Clip = motion.Name switch { "walk" => ClipKind.Walk, "run" => ClipKind.Run, "cast" => ClipKind.CastFire, _ => ClipKind.Idle };
            var pick = HeroCast.Opening(h) is null ? Sample(h, i) : null;
            var shot = steps.Show(mesh, motion, 1, i * .2f, i / 9 * 3 % 8, pick, new Vector2(i, 0f), World.Dt, Vector2.UnitX, 66f, .1f);
            mesh.Body(shot.Cell, shot.Over, body);
            body.Twist(mesh.Waist(shot.Cell, shot.Over), shot.Aim);
            mesh.Follow(shot.Cell, 1f, stride: shot.Feet, planted: true, over: shot.Over, aim: shot.Aim);
            mesh.Pose(shot.Cell, i % 8, default, default, i, live: true, over: shot.Over);
        }
        for (int i = 0; i < 288; i++) Play(i);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 288; i++) Play(i);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
