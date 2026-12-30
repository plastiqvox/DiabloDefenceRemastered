using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Tests.Data;

namespace DiabloDefenceRemastered.Tests.Art;

/// <summary>실시간 3D 주인공이 자세를 이어 가는 규칙과, 실제 메시로 푼 사이 자세.</summary>
public class HeroBlendTests
{
    private static HeroMesh Mesh() => HeroMesh.Read(File.OpenRead(Path.Combine(RealData.RepoRoot(), "src", "DiabloDefenceRemastered", "OwnAssets", "heroes", "crow.mesh")));

    [Fact]
    public void Walk_BothPlantedFeetStayOnTheSameTileBetweenFrames()
    {
        var mesh = Mesh();
        var walk = mesh.Find("walk")!;
        var wrap = HeroBlend.Walk(walk, -.25f * walk.Step);
        Assert.Equal(walk.First + walk.Frames - 1, wrap.Cell);
        Assert.Equal(walk.First, wrap.Next);
        Assert.Equal(.75f, wrap.Part, 4);
        foreach (int start in new[] { 0, walk.Frames / 2 })
        {
            float? mark = null;
            for (int i = 0; i <= 24; i++)
            {
                float time = (start + 1f + i / 8f) * walk.Step;
                var (cell, next, part) = HeroBlend.Walk(walk, time);
                mesh.Follow(cell, 1f, next: next, part: part);
                var foot = start == 0 ? mesh.LiveFeet.Left : mesh.LiveFeet.Right;
                float ground = -95f * time + mesh.OnFloor(foot, HeroMesh.Yaw(2)).Ground.X;
                mark ??= ground;
                Assert.InRange(MathF.Abs(ground - mark.Value), 0f, .1f);
            }
        }
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(-1, 0)]
    [InlineData(0, 1)]
    [InlineData(0, -1)]
    [InlineData(1, 1)]
    [InlineData(-1, 1)]
    [InlineData(1, -1)]
    [InlineData(-1, -1)]
    public void Walk_KeepsBothSolesStillUnderLoadInScreenSpace(int x, int y)
    {
        var mesh = Mesh();
        var walk = mesh.Find("walk")!;
        var direction = Vector2.Normalize(new(x, y));
        float yaw = HeroMesh.Yaw(FacingMath.ToColumn(direction, 8));
        var extra = HeroBlend.WalkExtra(direction);
        if (y == 0) Assert.Equal(Vector2.Zero, extra);
        foreach (int start in new[] { 0, walk.Frames / 2 })
        {
            Vector2? heel = null, ball = null;
            for (int i = 0; i <= 24; i++)
            {
                float frame = start + 1.4f + i * .1f;
                float time = frame * walk.Step;
                var (cell, next, part) = HeroBlend.Walk(walk, time);
                var stride = HeroBlend.Plant(walk, frame, extra, 95f / mesh.Size);
                mesh.Follow(cell, 1f, next: next, part: part, stride: stride);
                var foot = start == 0 ? mesh.LiveFeet.Left : mesh.LiveFeet.Right;
                var toe = start == 0 ? mesh.LiveBalls.Left : mesh.LiveBalls.Right;
                Vector2 ground = direction * (95f * time);
                var h = ground + mesh.OnFloor(foot, yaw).Ground;
                var b = ground + mesh.OnFloor(toe, yaw).Ground;
                heel ??= h;
                ball ??= b;
                Assert.InRange(Vector2.Distance(h, heel.Value), 0f, .1f);
                Assert.InRange(Vector2.Distance(b, ball.Value), 0f, .1f);
                Assert.InRange(MathF.Min(foot.Z, toe.Z), -.01f, .2f);
            }
        }
    }

    [Fact]
    public void Walk_LiftsTheTrailingToeAndClearsTheStaffThroughTheLoop()
    {
        var mesh = Mesh();
        var walk = mesh.Find("walk")!;
        var extra = HeroBlend.WalkExtra(Vector2.UnitY);
        var last = Vector3.Zero;
        for (int i = -1; i <= walk.Frames * 8; i++)
        {
            var (cell, next, part) = HeroBlend.Walk(walk, i * walk.Step / 8f);
            var stride = HeroBlend.Plant(walk, cell - walk.First + part, extra, 95f / mesh.Size);
            mesh.Follow(cell, 1f, next: next, part: part, stride: stride);
            Assert.True(mesh.LiveHaft.Butt.Z > 0f);
            float left = MathF.Min(mesh.LiveFeet.Left.Z, mesh.LiveBalls.Left.Z);
            float right = MathF.Min(mesh.LiveFeet.Right.Z, mesh.LiveBalls.Right.Z);
            Assert.InRange(MathF.Min(left, right), -.01f, 1.6f);
            if (i >= 0) Assert.InRange(Vector3.Distance(last, mesh.LiveFeet.Left), 0f, 2f);
            last = mesh.LiveFeet.Left;
            if (i == 5 * 8) Assert.True(mesh.LiveBalls.Left.Z > 1f);
            if (i == 13 * 8) Assert.True(mesh.LiveBalls.Right.Z > 1f);
        }
    }

    [Fact]
    public void Walk_PreservesTheHeldBladeAboveTheMovingLegs()
    {
        var mesh = Mesh();
        var walk = mesh.Find("walk")!;
        int held = mesh.Find(HeroBlade.Held)!.First;
        var stride = HeroBlend.Plant(walk, .5f, HeroBlend.WalkExtra(Vector2.UnitY), 95f / mesh.Size);
        mesh.Follow(walk.First, 1f, next: walk.First + 1, part: .5f, stride: stride);
        var feet = mesh.LiveFeet;
        var gem = mesh.LiveGem;
        mesh.Follow(walk.First, 1f, next: walk.First + 1, part: .5f, wield: held, armed: 1f, stride: stride);
        Assert.Equal(feet, mesh.LiveFeet);
        Assert.True(Vector3.Distance(gem, mesh.LiveGem) > 1f);
    }

    [Theory]
    [InlineData(MathF.PI)]
    [InlineData(-MathF.PI)]
    [InlineData(MathF.PI / 2f)]
    public void Pivot_StepsInOrderAndFinishesBeforeFirebolt(float angle)
    {
        var mesh = Mesh();
        int cell = mesh.Find("idle")!.First;
        mesh.Follow(cell, 1f);
        int n = mesh.Pose(cell, 0, default, default, 0f, live: true).Points;
        var idle = mesh.Points[..n].ToArray();
        float last = angle;
        bool right = false, left = false;
        for (int i = 0; i <= 12; i++)
        {
            var pivot = HeroBlend.Pivot.Sample(angle, i / 60f);
            Assert.InRange(pivot.Weight, 0f, 1f);
            if (i is 0 or 12) Assert.Equal(0f, pivot.Weight);
            Assert.True(MathF.Abs(pivot.Remaining) <= MathF.Abs(last));
            Assert.InRange(MathF.Abs(pivot.Remaining - last), 0f, .5f);
            last = pivot.Remaining;
            Assert.True(pivot.Right == 0 || pivot.Left == 0);
            right |= pivot.Right > 2f;
            left |= pivot.Left > 2f;
            mesh.Pose(cell, 0, default, default, 0f, live: true, pivot: pivot);
            foreach (var p in mesh.Points[..n]) Assert.True(float.IsFinite(p.LengthSquared()));
            if (pivot.Dip > 1f) Assert.False(mesh.Points[..n].SequenceEqual(idle));
        }
        Assert.True(right && left);
        Assert.Equal(0f, last);
        Assert.True(mesh.Points[..n].SequenceEqual(idle));
    }

    [Fact]
    public void StairPose_BendsEachLegWithoutChangingTheNextPose()
    {
        var mesh = Mesh();
        var cell = mesh.Find("walk")!.First + 3;
        mesh.Follow(cell, 1f);
        var feet = mesh.LiveFeet;
        var count = mesh.Pose(cell, 0, default, default, 0f, live: true).Points;
        var level = mesh.Points[..count].ToArray();
        mesh.Pose(cell, 0, default, default, 0f, live: true, right: new(0, 0, 5), left: new(0, 0, -2));
        Assert.False(mesh.Points[..count].SequenceEqual(level));
        foreach (var p in mesh.Points[..count]) Assert.True(float.IsFinite(p.LengthSquared()));
        Assert.Equal(feet, mesh.LiveFeet);
        mesh.Pose(cell, 0, default, default, 0f, live: true);
        Assert.True(mesh.Points[..count].SequenceEqual(level));
    }

    private static HeroBlend.Pick Choose(Hero h, float tick, int frame = 0) => HeroBlend.Choose(h, h.Anim.Clip, frame, h.Facing, tick, Vector2.UnitY);

    [Theory]
    [InlineData(ClipKind.Walk, true)]
    [InlineData(ClipKind.Run, true)]
    [InlineData(ClipKind.Idle, false)]
    public void Hit_LeavesTheLegsWalking(ClipKind clip, bool moving)
    {
        var h = new Hero { Facing = Vector2.UnitX, RecoilTick = 10, RecoilDir = -Vector2.UnitX, RecoilFacing = Vector2.UnitX };
        h.Anim.Play(clip, true);
        var pick = Choose(h, 11);
        Assert.Equal(moving, pick.Extra is null);
        Assert.Equal(moving, pick.Hit >= HeroResponse.Recoil);
        Assert.Equal(!moving, pick.Extra?.Frame >= HeroResponse.Recoil);
        Assert.Equal(0, Choose(h, 40).Hit);
    }

    /// <summary>구르기에서 일어서면 상체가 구르던 쪽으로 남았다가 돌아온다. 바로 주문을 쏘면 시전이 먼저다.</summary>
    [Fact]
    public void Landing_CarriesTheUpperBodyOnward()
    {
        var h = new Hero { Facing = Vector2.UnitX, LandingTick = 10, BlinkDir = Vector2.UnitX };
        h.Anim.Play(ClipKind.Idle, true);
        var pick = Choose(h, 11);
        Assert.Null(pick.Extra);
        Assert.True(pick.Hit >= HeroResponse.Recoil);
        Assert.InRange(pick.Share, .4f, HeroBlend.CarryShare);
        Assert.True(Choose(h, 18).Share < pick.Share);
        Assert.Equal(0, Choose(h, 10 + HeroBlend.Carry).Hit);
        h.SpellCast = .2f;
        Assert.Equal(0, Choose(h, 11).Hit);
    }

    /// <summary>크게 맞으면 두 배로 오래 젖히고, 주문을 모으거나 막 내보낸 때에도 상체는 젖힌다. 작은 피격은 시전에 가려진다.</summary>
    [Fact]
    public void HeavyHit_ShowsThroughACast()
    {
        var h = new Hero { Facing = Vector2.UnitX, RecoilTick = 10, RecoilDir = -Vector2.UnitX, RecoilFacing = Vector2.UnitX, RecoilHeavy = true };
        h.Anim.Play(ClipKind.Walk, true);
        float walking = Choose(h, 14).Share;
        Assert.Equal(HeroResponse.Recoil + HeroResponse.Steps + 1, Choose(h, 14).Hit);       // 서쪽으로 밀리는 둘째 장
        Assert.True(Choose(h, 25).Hit > 0);
        Assert.Equal(0, Choose(h, 26).Hit);

        var spell = RealArtDefs.Defs.Weapons.Get("firebolt");
        (h.CastAnimSpell, h.SpellCastTotal, h.SpellCast) = (spell, .3f, .2f);
        h.Anim.Play(spell.CastClip, false);
        var casting = Choose(h, 14, 9);
        Assert.True(casting.Action && casting.Extra is not null);
        Assert.True(casting.Hit > 0);
        Assert.InRange(casting.Share, .1f, walking - .1f);
        h.RecoilHeavy = false;
        Assert.Equal(0, Choose(h, 11, 9).Hit);
        (h.RecoilHeavy, h.DashTime) = (true, .3f);
        h.Anim.Play(ClipKind.Dash, false);
        Assert.Equal(0, Choose(h, 14).Hit);
    }

    /// <summary>쏘고 나서 걸을 때 거두는 사이 그림 대신 걸음의 시계가 바로 보인다. 그래야 이어진 뒤에 발이 바뀌지 않는다.</summary>
    [Fact]
    public void WalkingAfterACast_ShowsTheStride()
    {
        var h = new Hero { Facing = Vector2.UnitX, CastReleaseTick = 10, CastAnimSpell = RealArtDefs.Defs.Weapons.Get("firebolt") };
        h.Anim.Play(ClipKind.Walk, true);
        Assert.Equal(HeroResponse.Retract, HeroResponse.Sample(h, 15, Vector2.UnitY)?.Frame);
        var pick = Choose(h, 15);
        Assert.Null(pick.Extra);
        Assert.Equal(0, pick.Hit);
        Assert.Equal(Vector2.UnitY, pick.Facing);                       // 몸은 아직 쏜 쪽을 본다
    }

    [Fact]
    public void Firebolt_HoldsTheThrustAndKicksWithoutMovingTheFeet()
    {
        var spell = RealArtDefs.Defs.Weapons.Get("firebolt");
        var h = new Hero { Facing = Vector2.UnitX, CastAnimSpell = spell, CastReleaseTick = 40 };
        h.Anim.Play(spell.CastClip, false);
        var mesh = Mesh();
        int cell = mesh.Find("action")!.First + HeroAction.Fire + 1;
        mesh.Follow(cell, 1f);
        var feet = mesh.LiveFeet;
        var tip = mesh.LiveGem;
        Assert.Equal(default, Choose(h, 40, 10).Thrust);
        var peak = Choose(h, 43, 11).Thrust;
        Assert.Equal(0f, peak.Aim);
        Assert.True(peak.Kick > Choose(h, 42, 11).Thrust.Kick);
        Assert.True(peak.Kick > Choose(h, 46, 11).Thrust.Kick);
        mesh.Follow(cell, 1f, thrust: peak);
        Assert.Equal(feet, mesh.LiveFeet);
        Assert.True(mesh.LiveGem.Z > tip.Z);
        Assert.Equal(1f, mesh.LiveHaft.Axis.Length(), 4);
        Assert.Equal(HeroAction.Fire + 2, Choose(h, 49, 12).Extra?.Frame);
        Assert.Equal(HeroAction.Fire + 3, Choose(h, 50, 13).Extra?.Frame);
        Assert.Equal(HeroAction.Fire + 3, Choose(h, 54, 14).Extra?.Frame);
        Assert.Equal(HeroAction.Settle, Choose(h, 59, 16).Extra?.Frame);
        mesh.Follow(cell, 1f, thrust: Choose(h, 50, 13).Thrust);
        Assert.Equal(tip, mesh.LiveGem);
        h.SpellCast = .2f;
        Assert.Equal(default, Choose(h, 45, 1).Thrust);
        Assert.Equal(HeroAction.Fire, Choose(h, 45, 1).Extra?.Frame);
        h.SpellCast = 0f;
        h.CastAnimSpell = RealArtDefs.Defs.Weapons.Get("ice_bolt");
        h.Anim.Play(h.CastAnimSpell.CastClip, false);
        Assert.Equal(default, Choose(h, 46, 11).Thrust);
        Assert.Equal(HeroAction.Cold + 3, Choose(h, 51, 13).Extra?.Frame);
    }

    [Theory]
    [InlineData(-.28f)]
    [InlineData(0f)]
    [InlineData(.55f)]
    public void Firebolt_AimsAcrossTheBackBeforeRelease(float x)
    {
        var spell = RealArtDefs.Defs.Weapons.Get("firebolt");
        var h = new Hero { Facing = Vector2.Normalize(new(x, -1f)), CastAnimSpell = spell, SpellCast = HeroBlend.Lead };
        h.Anim.Play(spell.CastClip, false);
        var aim = Choose(h, 36, 9).Thrust;
        Assert.Equal(0f, aim.Kick);
        Assert.True(aim.RearTime > HeroBlend.Lead);
        h.SpellCast = 0f;
        h.CastReleaseTick = 40;
        Assert.Equal(aim, Choose(h, 40, 10).Thrust);
        var mesh = Mesh();
        int cell = mesh.Find("action")!.First + HeroAction.Fire + 1;
        mesh.Follow(cell, 1f);
        var feet = mesh.LiveFeet;
        mesh.Follow(cell, 1f, thrust: aim);
        var gem = mesh.LiveGem;
        Assert.InRange(MathF.Abs(gem.X - gem.Y * x / FacingMath.IsoYScale), 0f, 5f);
        Assert.Equal(feet, mesh.LiveFeet);
        mesh.Follow(cell, 1f, thrust: aim);
        Assert.Equal(gem, mesh.LiveGem);
        var back = Choose(h, 50, 13).Thrust;
        Assert.Equal(0f, back.Aim);
        Assert.Equal(0f, back.Kick);
        Assert.True(back.RearTime > HeroBlend.Time("action", HeroAction.Fire + 3));
        h.Anim.Play(ClipKind.Walk, true);
        Assert.Equal(default, Choose(h, 43, 1).Thrust);
    }

    [Fact]
    public void Firebolt_RearAimAndReturnSpreadTheStaffArcAcrossFrames()
    {
        var spell = RealArtDefs.Defs.Weapons.Get("firebolt");
        var h = new Hero { Facing = Vector2.Normalize(new(-.46f, -1f)), CastAnimSpell = spell, SpellCastTotal = .2f };
        h.Anim.Play(spell.CastClip, false);
        h.SpellCast = 10f * World.Dt;
        var reach = Choose(h, 30, 3);
        Assert.Equal(HeroAction.Fire + 2, reach.Extra?.Frame);
        Assert.Equal(h.SpellCast, reach.Thrust.RearTime);
        var mesh = Mesh();
        int prep = mesh.Find("action")!.First + HeroAction.Fire - 1;
        mesh.Follow(prep, 1f);
        Sweep(prep + 2, reach.Thrust);
        h.SpellCast = 0f;
        h.CastReleaseTick = 40;
        var tip = mesh.LiveGem;
        mesh.Follow(prep + 2, 1f, thrust: Choose(h, 40, 10).Thrust);
        Assert.Equal(tip, mesh.LiveGem);
        Sweep(prep + 3, Choose(h, 50, 13).Thrust);
        Assert.Equal(mesh.Gem(prep + 3), mesh.LiveGem);

        h.SpellCast = h.SpellCastTotal = 5f * World.Dt;
        Assert.Equal(h.SpellCast, Choose(h, 80, 1).Thrust.RearTime);

        void Sweep(int cell, HeroBlend.Thrust thrust)
        {
            mesh.Hold();
            int ticks = (int)MathF.Round(thrust.RearTime * World.TicksPerSecond);
            Assert.InRange(ticks, 8, 10);
            var previous = mesh.OnScreen(mesh.LiveGem, HeroMesh.Yaw(4));
            for (int i = 1; i <= ticks; i++)
            {
                mesh.Follow(cell, 1f - HeroBlend.Ease(1f - (float)i / ticks, true), thrust: thrust);
                if (i % 2 != 0) continue;
                var current = mesh.OnScreen(mesh.LiveGem, HeroMesh.Yaw(4));
                var delta = current - previous;
                // 30fps의 두 장 사이에 지팡이가 호의 절반을 한꺼번에 지나지 않는다.
                Assert.InRange(new Vector2(delta.X, delta.Y).Length() / mesh.Size, 0f, 14f);
                previous = current;
            }
        }
    }

    [Theory]
    [InlineData(MathF.PI)]
    [InlineData(-MathF.PI)]
    public void RearAim_KeepsTheStaffCloseUntilTheTurnOpens(float angle)
    {
        float previous = 0f;
        for (int i = 0; i <= 10; i++)
        {
            float left = 1f - i / 10f;
            var pivot = HeroBlend.Pivot.Sample(angle, (i + 2) * World.Dt);
            float reach = 1f - HeroBlend.Ease(left, true, pivot.Remaining);
            Assert.InRange(reach, previous, 1f);
            if (i == 3) Assert.True(reach < 1f - HeroBlend.Ease(left, true));
            previous = reach;
        }
        Assert.Equal(1f, previous);
    }

    /// <summary>주문이 나가는 순간에는 지팡이가 이미 다 나가 있도록 그만큼 먼저 휘두른다.</summary>
    [Fact]
    public void Release_SwingsBeforeTheSpellLeaves()
    {
        var spell = RealArtDefs.Defs.Weapons.Get("firebolt");
        var h = new Hero { Facing = Vector2.UnitX, CastAnimSpell = spell, SpellCastTotal = .3f };
        h.Anim.Play(spell.CastClip, false);
        h.SpellCast = HeroBlend.Lead + .01f;
        Assert.Equal(HeroAction.Fire + 1, Choose(h, 0, 9).Extra?.Frame);
        h.SpellCast = HeroBlend.Lead;
        Assert.Equal(HeroAction.Fire + 2, Choose(h, 0, 9).Extra?.Frame);
        Assert.Equal(HeroAction.Fire + 1, HeroAction.Sample(h, spell.CastClip, 9, Vector2.UnitX, 0, null)?.Frame);      // 스프라이트는 나가는 순간에 갈아 끼운다
        Assert.True(HeroBlend.Time("action", HeroAction.Fire + 2) <= HeroBlend.Lead);
    }

    /// <summary>디딘 발은 몸이 나아간 만큼 물러나야 땅에서 미끄러지지 않는다. 그림의 보폭과 판의 재생 빠르기가 함께 맞아야 한다.</summary>
    [Theory]
    [InlineData("walk", ClipKind.Walk, 95f)]
    [InlineData("run", ClipKind.Run, 148f)]
    public void PlantedFoot_StaysOnTheGround(string name, ClipKind clip, float speed)
    {
        var mesh = Mesh();
        var motion = mesh.Find(name)!;
        var set = RealArtDefs.Defs.HeroClasses.Get("sorcerer").Sprites.Def;
        float step = (set.Clips.Get(clip)!.FrameTime ?? set.FrameTime) * set.BaseSpeed / speed;
        Assert.Equal(motion.Step, step, 3);
        int planted = 0;
        for (int i = 0; i < motion.Frames; i++)
        {
            var (right, left) = Feet(motion.First + i);
            var (rightNext, leftNext) = Feet(motion.First + (i + 1) % motion.Frames);
            foreach (var (a, b) in new[] { (right, rightNext), (left, leftNext) })
            {
                if (a.Z > .9f || b.Z > .9f) continue;
                planted++;
                Assert.InRange((a.Y - b.Y) * mesh.Size, speed * step * .93f, speed * step * 1.07f);
            }
        }
        Assert.True(planted >= 4);

        (Vector3 Right, Vector3 Left) Feet(int cell) { mesh.Follow(cell, 1f); return mesh.LiveFeet; }
    }

    [Theory]
    [InlineData("idle", 1, "run", 2)]
    [InlineData("run", 10, "idle", 1)]
    [InlineData("dash", 8, "run", 1)]
    [InlineData("action", 6, "walk", 5)]
    public void Follow_RunsFromTheHeldPoseToTheNext_WithoutLeaps(string from, int a, string to, int b)
    {
        var mesh = Mesh();
        int start = mesh.Find(from)!.First + a - 1, end = mesh.Find(to)!.First + b - 1;
        mesh.Follow(end, 1f);
        var (goal, goalGem) = (mesh.LiveFeet, mesh.LiveGem);
        Assert.Equal(0f, Vector3.Distance(mesh.Gem(end), goalGem), 3);
        mesh.Follow(start, 1f);
        var held = mesh.LiveFeet;
        mesh.Hold();
        mesh.Follow(end, 0f);
        Assert.Equal(0f, Vector3.Distance(held.Right, mesh.LiveFeet.Right), 2);
        Assert.Equal(0f, Vector3.Distance(held.Left, mesh.LiveFeet.Left), 2);
        const int steps = 20;
        float farRight = Vector3.Distance(held.Right, goal.Right), farLeft = Vector3.Distance(held.Left, goal.Left);
        var last = mesh.LiveFeet;
        for (int i = 1; i <= steps; i++)
        {
            mesh.Follow(end, i / (float)steps);
            var now = mesh.LiveFeet;
            Assert.InRange(Vector3.Distance(last.Right, now.Right), 0f, farRight / steps + 1.2f);     // 옮기는 발을 드는 몫까지
            Assert.InRange(Vector3.Distance(last.Left, now.Left), 0f, farLeft / steps + 1.2f);
            last = now;
        }
        Assert.Equal(0f, Vector3.Distance(goal.Right, last.Right), 3);
        Assert.Equal(0f, Vector3.Distance(goal.Left, last.Left), 3);
    }

    [Fact]
    public void Follow_AllocatesNothing()
    {
        var mesh = Mesh();
        int hit = mesh.Find("response")!.First + HeroResponse.Recoil;
        void Play(int i) { if (i % 16 == 0) mesh.Hold(); mesh.Follow(i % 40, i % 16 / 15f, hit, .7f); mesh.Pose(i % 40, i % 8, default, default, i, live: true); }
        for (int i = 0; i < 32; i++) Play(i);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 32; i++) Play(i);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
