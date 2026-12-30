using DiabloDefenceRemastered.Core.Art;

namespace DiabloDefenceRemastered.Tests.Art;

/// <summary>주인공 깃 망토의 천 풀이. 등 뒤로 드리운 반원통을 몸통 하나에 걸어 본다.</summary>
public class CapeClothTests
{
    private const int Rows = 14, Columns = 21, Pinned = 2;

    private static Vector3[] Rest()
    {
        var rest = new Vector3[Rows * Columns];
        for (int r = 0; r < Rows; r++)
            for (int c = 0; c < Columns; c++)
            {
                float down = r / (Rows - 1f), a = MathF.PI * (c / (Columns - 1f) - .5f), reach = 11f + 9f * down;
                rest[r * Columns + c] = new Vector3(reach * MathF.Sin(a), -reach * MathF.Cos(a), 62f - 50f * down);
            }
        return rest;
    }

    /// <summary>몸통과, 옆에 세워 둔 지팡이. 나머지 캡슐은 땅 밑에 둔다.</summary>
    private static CapeBody Body(Vector3 at = default)
    {
        var body = new CapeBody { At = at };
        for (int k = 0; k < CapeBody.Capsules; k++) (body.A[k], body.B[k], body.Ra[k], body.Rb[k]) = (new(0f, 0f, -99f), new(0f, 0f, -98f), .1f, .1f);
        (body.A[0], body.B[0], body.Ra[0], body.Rb[0]) = (at + new Vector3(0f, 0f, 10f), at + new Vector3(0f, 0f, 60f), 8f, 9f);
        return body;
    }

    private static CapeCloth Hung(CapeBody body)
    {
        var cloth = new CapeCloth(Rest(), Rows, Columns, Pinned);
        cloth.Reset(body);
        return cloth;
    }

    [Fact]
    public void Turning_GathersOnlyTheLowerFeathersWithoutMovingTheSimulation()
    {
        var cloth = Hung(Body());
        int corner = (Rows - 1) * Columns;
        var hem = cloth.Points[corner];
        var turned = cloth.Trailing(corner, 0f, 1.8f);
        Assert.True(MathF.Abs(turned.X) < MathF.Abs(hem.X));
        Assert.InRange(turned.Z - hem.Z, 7f, 9f);
        Assert.Equal(cloth.Points[4 * Columns], cloth.Trailing(4 * Columns, 0f, 1.8f));
        Assert.Equal(cloth.Points[0], cloth.Trailing(0, 0f, 1.8f));
        Assert.Equal(hem, cloth.Trailing(corner, 0f));
    }

    /// <summary>끝단의 평균 자리.</summary>
    private static Vector3 Hem(CapeCloth cloth)
    {
        var sum = Vector3.Zero;
        foreach (var p in cloth.Points[^Columns..]) sum += p;
        return sum / Columns;
    }

    private static void Whole(CapeCloth cloth, CapeBody body)
    {
        var now = cloth.Points;
        var rest = cloth.Rest;
        for (int i = 0; i < now.Length; i++)
        {
            Assert.True(float.IsFinite(now[i].X + now[i].Y + now[i].Z));
            if (i < Pinned * Columns) { Assert.Equal(0f, Vector3.Distance(body.Carry(rest[i]), now[i]), 2); continue; }
            Assert.True(now[i].Z >= .34f, $"땅 밑 {now[i]}");
            float length = Vector3.Distance(rest[i], rest[i - Columns]), stretched = Vector3.Distance(now[i], now[i - Columns]) / length;
            Assert.True(stretched < 1.12f, $"{i / Columns}줄 {i % Columns}칸이 {stretched:F2}배로 늘어났다");
            // 몸통을 뚫지 않는다
            var trunk = now[i] - body.A[0];
            if (trunk.Z is > 0f and < 50f) Assert.True(new Vector2(trunk.X, trunk.Y).Length() > 7.9f, $"몸속 {trunk}");
        }
    }

    [Fact]
    public void Hanging_SettlesWithoutTearing()
    {
        var body = Body();
        var cloth = Hung(body);
        for (int i = 0; i < 240; i++) cloth.Step(body, body, default);
        Whole(cloth, body);
        var before = cloth.Points.ToArray();
        for (int i = 0; i < 30; i++) cloth.Step(body, body, default);
        for (int i = 0; i < before.Length; i++) Assert.True(Vector3.Distance(before[i], cloth.Points[i]) < .6f, "가만히 서 있는데 떨린다");
    }

    /// <summary>구르기처럼 0.3초에 156 을 가고, 그 사이 반 바퀴를 돌아도 찢기거나 몸을 뚫지 않는다.</summary>
    [Fact]
    public void RushAndTurn_StaysWhole()
    {
        var body = Body();
        var cloth = Hung(body);
        for (int i = 0; i < 90; i++)
        {
            bool rush = i is >= 20 and < 38;
            if (rush) cloth.Turn(MathF.PI / 18f);
            cloth.Step(body, body, rush ? new Vector3(0f, -240f, 0f) : default);
            Whole(cloth, body);
        }
    }

    [Fact]
    public void Wind_LiftsTheHemButNotTheShoulders()
    {
        var body = Body();
        var (still, blown) = (Hung(body), Hung(body));
        for (int i = 0; i < 120; i++)
        {
            still.Step(body, body, default);
            blown.Step(body, body, new Vector3(0f, -90f, 0f));
        }
        Whole(blown, body);
        Assert.True(Hem(blown).Y < Hem(still).Y - 3f && Hem(blown).Z > Hem(still).Z, $"{Hem(still)} → {Hem(blown)}");
        Assert.Equal(0f, Vector3.Distance(still.Points[0], blown.Points[0]), 3);
    }

    /// <summary>든 팔은 망토를 들어 올린다. 팔이 천보다 안쪽에 있어도 천은 바깥에 남는다.</summary>
    [Fact]
    public void RaisedArm_CarriesTheClothOutside()
    {
        var (low, high) = (Body(), Body());
        (low.A[1], low.B[1], low.Ra[1], low.Rb[1], low.Out[1]) = (new(8f, 0f, 58f), new(10f, 0f, 36f), 3f, 2.4f, -Vector3.UnitY);
        (high.A[1], high.B[1], high.Ra[1], high.Rb[1], high.Out[1]) = (new(8f, 0f, 58f), new(26f, -6f, 62f), 3f, 2.4f, -Vector3.UnitY);
        var cloth = Hung(low);
        for (int i = 0; i < 60; i++) cloth.Step(low, low, default);
        float before = cloth.Points.ToArray().Where(p => p.X > 8f).Max(p => p.X);
        var (was, now) = (low, new CapeBody());
        for (int i = 1; i <= 12; i++)
        {
            now = new CapeBody();
            now.Blend(low, high, i / 12f);
            cloth.Step(was, now, default);
            was = now;
        }
        for (int i = 0; i < 40; i++) cloth.Step(high, high, default);
        foreach (var p in cloth.Points[(Pinned * Columns)..])
        {
            Assert.True(float.IsFinite(p.X + p.Y + p.Z));
            float t = Math.Clamp(Vector3.Dot(p - high.A[1], high.B[1] - high.A[1]) / (high.B[1] - high.A[1]).LengthSquared(), 0f, 1f);
            Assert.True(Vector3.Distance(p, high.A[1] + (high.B[1] - high.A[1]) * t) > 2.4f, $"팔 속 {p}");
        }
        Assert.True(cloth.Points.ToArray().Where(p => p.X > 8f).Max(p => p.X) > before + 1f, "팔을 들었는데 자락이 그대로다");
    }

    /// <summary>뒤로 빠지며 들리는 뒤꿈치에는 그쪽 자락이 걸려 올라가고, 반대쪽은 그대로 드리운다. 뒤꿈치가 보여야 뒷모습에서도 걸음이 읽힌다.</summary>
    [Fact]
    public void RisingHeel_LiftsOnlyItsSideOfTheHem()
    {
        CapeBody Heel(float height)
        {
            var body = Body();
            (body.A[1], body.B[1], body.Ra[1], body.Rb[1]) = (new(7f, 0f, 30f), new(7f, -9f, height), 2f, 2f);
            return body;
        }
        var (still, raised) = (Hung(Heel(3f)), Hung(Heel(3f)));
        var was = Heel(3f);
        for (int i = 1; i <= 12; i++)
        {
            var now = Heel(3f + 1.1f * i);
            raised.Step(was, now, default);
            still.Step(Heel(3f), Heel(3f), default);
            was = now;
        }
        float Side(CapeCloth cloth, float side) => cloth.Points[^Columns..].ToArray().Where((_, c) => (Rest()[(Rows - 1) * Columns + c].X * side) is > 3f and < 13f).Average(p => p.Z);
        Assert.True(Side(raised, 1f) > Side(still, 1f) + 1f, $"{Side(still, 1f)} → {Side(raised, 1f)}");
        Assert.InRange(Side(raised, -1f) - Side(still, -1f), -1f, .8f);
    }

    /// <summary>걷다 멈추면 천에 남은 빠르기로 끝단이 가던 쪽으로 쏠렸다가 돌아온다. 어깨에 붙은 줄은 움직이지 않는다.</summary>
    [Fact]
    public void Stopping_SwingsTheHemOnward()
    {
        var body = Body();
        var cloth = Hung(body);
        for (int i = 0; i < 60; i++) cloth.Step(body, body, default);
        float before = Hem(cloth).X;
        cloth.Nudge(new Vector3(40f, 0f, 0f));
        float most = 0f;
        for (int i = 0; i < 150; i++)
        {
            cloth.Step(body, body, default);
            most = MathF.Max(most, Hem(cloth).X - before);
            Whole(cloth, body);
        }
        Assert.True(most > .8f, $"{most:F2}px 만 쏠렸다");
        Assert.InRange(Hem(cloth).X - before, -1f, 1f);
    }

    /// <summary>보이는 몸이 먼저 돌아도 끝단은 세상에서 제자리에 남고, 어깨에 붙은 줄은 몸과 함께 돈다. 반 바퀴를 돌아도 몸 앞까지 남지는 않는다.</summary>
    [Fact]
    public void BodyAhead_LeavesTheHemBehind()
    {
        var body = Body();
        var cloth = Hung(body);
        for (int i = 0; i < 60; i++) cloth.Step(body, body, default);
        // 몸에서 본 자리를 다시 세상의 자리로
        static Vector3 Out(Vector3 p, float angle) => new(p.X * MathF.Cos(angle) - p.Y * MathF.Sin(angle), p.X * MathF.Sin(angle) + p.Y * MathF.Cos(angle), p.Z);
        foreach (float ahead in (float[])[.4f, -.8f])
            for (int c = 0; c < Columns; c++)
            {
                Assert.Equal(cloth.Points[c], cloth.Trailing(c, ahead));
                int hem = (Rows - 1) * Columns + c;
                Assert.Equal(0f, Vector3.Distance(cloth.Points[hem], Out(cloth.Trailing(hem, ahead), ahead)), 3);
            }
        int end = (Rows - 1) * Columns + Columns / 2;
        Assert.True(cloth.Trailing(end, MathF.PI).Y < 0f, "끝단이 몸 앞으로 넘어왔다");
        Assert.Equal(cloth.Points[end], cloth.Trailing(end, 0f));
    }

    [Fact]
    public void SameMotion_SameCloth_NoGarbage()
    {
        var (a, b) = (Body(), Body(new Vector3(0f, 1.5f, .8f)));
        var (one, two) = (Hung(a), Hung(a));
        one.Step(a, b, new Vector3(20f, -40f, 0f));
        two.Step(a, b, new Vector3(20f, -40f, 0f));
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 60; i++) one.Step(i % 2 == 0 ? b : a, i % 2 == 0 ? a : b, new Vector3(20f, -40f, 0f));
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        for (int i = 0; i < 60; i++) two.Step(i % 2 == 0 ? b : a, i % 2 == 0 ? a : b, new Vector3(20f, -40f, 0f));
        Assert.Equal(one.Points.ToArray(), two.Points.ToArray());
    }

    [Fact]
    public void Grid_MustFit()
    {
        Assert.Throws<ArgumentException>(() => new CapeCloth(Rest(), Rows, Columns - 1, Pinned));
        Assert.Throws<ArgumentException>(() => new CapeCloth(Rest(), Rows, Columns, Rows));
    }
}
