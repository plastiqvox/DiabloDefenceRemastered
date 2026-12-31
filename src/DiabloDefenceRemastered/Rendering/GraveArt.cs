using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Enemies.Parts;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;

namespace DiabloDefenceRemastered.Rendering;

internal static class GraveArt
{
    public const string Impact = "grave_earth";
    /// <summary>무덤지기의 삽이 박힌 자리. 입체 몸이 있으면 흙은 <see cref="GraveDirtArt"/> 가 그리고 여기서는 빛과 흔들림만 쓴다.</summary>
    public const string Dug = "fx_grave_earth";
    public const string SkullImpact = "grave_skull";
    public const string SkullFile = "own/effects/grave_skull/skull.png";
    public static bool IsThrow(Telegraph t) => t.Blast.Effect?.Effect.Def.Procedural == SkullImpact;

    internal readonly record struct Skull(Vector2 Foot, float Lift, Vector2 Velocity, float Age, float Gravity, float Seed);

    // 지면 경로는 경고 원의 중심까지 직선이다. 화면 속도에는 높이 변화도 포함해 불꼬리를 기울인다.
    public static Skull Flight(Telegraph mark, float interpolation)
    {
        float t = Math.Clamp((mark.Age + interpolation * World.Dt) / mark.Duration, 0, 1);
        var dir = MathX.NormalizeOr(mark.Pos - mark.End, Vector2.UnitY);
        // 높이 든 삽날(바닥에서 앞으로 88, 위로 84px)을 떠난다.
        var start = mark.End + dir * MathF.Min(Gravedigger.OnFloor(dir, 88f).Length(), .6f * Vector2.Distance(mark.End, mark.Pos));
        var foot = Vector2.Lerp(start, mark.Pos, t);
        float height = (1f - t) * (84f + 234f * t);
        var velocity = (mark.Pos - start + Vector2.UnitY * (468f * t - 150f)) / mark.Duration;
        return new Skull(foot, height, velocity, t * mark.Duration, 468f / (mark.Duration * mark.Duration),
            StableHash.ToUnit(StableHash.Of(mark.Owner.Key, 37u)));
    }

    /// <param name="footY">벽과 몸에 가리는 깊이를 재는 자리. 비우면 그 해골의 바닥이다.</param>
    public static void DrawSkull(SpriteBatch batch, Texture2D skull, in Skull shot, float alpha = 1f, float? footY = null)
    {
        bool right = shot.Velocity.X > 0f;
        float pitch = MathF.Atan2(shot.Velocity.Y, MathF.Abs(shot.Velocity.X) + 50f) * .43f;
        var center = shot.Foot - Vector2.UnitY * shot.Lift;
        batch.Draw(skull, center.ToXna(), null, Color.White * alpha, right ? pitch : -pitch,
            new XnaVector2(skull.Width, skull.Height) * .5f, 32f / skull.Height,
            right ? SpriteEffects.FlipHorizontally : SpriteEffects.None, footY == 0f ? 0f : Math.Clamp((footY ?? shot.Foot.Y) / 4096f, 1e-5f, 1f));
    }

    // 아르켄 시험: 바닥에 붙어 낮게 튀는 흙과, 촉수가 쓸고 간 자리의 작은 먼지
    internal const string Low = "fx_arken_earth", Scuff = "fx_arken_scuff", Wave = "fx_arken_wave", Brief = "fx_arken_wave_brief", Upheaval = "fx_arken_upheaval";

    public static void Burst(SpriteBatch batch, Primitives prim, MeteorArt? rocks, in FxEvent fx, float age, Func<Vector2, Vector2, float>? veil = null)
    {
        if (fx.Def.Id is Wave or Brief)
        {
            Ripple(batch, prim, rocks, fx, age, veil);
            return;
        }
        if (fx.Def.Id == Upheaval)
        {
            Heave(batch, prim, rocks, fx, age, veil);
            return;
        }
        if (fx.Def.Id is Low or Scuff)
        {
            bool scuff = fx.Def.Id == Scuff;
            float life = scuff ? .17f : .42f;
            if (age < 0f || age >= life) return;
            for (uint i = 0; i < (scuff ? 7u : 16u); i++)
            {
                uint key = StableHash.Of((uint)fx.Tick, (uint)(int)fx.Pos.X, i);
                float k = StableHash.ToUnit(key), t = MathF.Min(1f, age / (life * (.6f + .4f * k))), alpha = 1f - t * t;
                var dir = MathX.FromAngle(i * 2.4f + k) * new Vector2(1f, .5f);
                var foot = fx.Pos + dir * (fx.Radius * (.5f + k) * (1f - alpha * alpha));
                float lift = (scuff ? 6f + 12f * k : 14f + 30f * k) * t * (1f - t);
                var center = foot - Vector2.UnitY * lift;
                alpha *= veil?.Invoke(center, foot) ?? 1f;
                if (alpha <= .02f) continue;
                float wide = (scuff ? 11f + t * 12f : 20f + t * 30f);
                BatchX.Centered(batch, prim.Light, center, new Vector2(wide, wide * .62f), new Color(150, 116, 78) * ((scuff ? .20f : .24f * fx.Def.Alpha) * alpha));
                if (i % 2 == 0) BatchX.Centered(batch, prim.Diamond, center, new Vector2(scuff ? 2f : 2.4f + k), new Color(104, 72, 46) * alpha);
                else if (!scuff && i % 5 == 0) Stone(batch, prim, rocks, foot, lift, 1.4f + 1.4f * k, age * 9f, alpha, key);
            }
            return;
        }
        if (age is < 0f or >= .48f) return;
        bool skull = fx.Def.Procedural == SkullImpact;
        for (uint i = 0; i < 18; i++)
        {
            uint key = StableHash.Of((uint)fx.Tick, i);
            float k = StableHash.ToUnit(key);
            float t = MathF.Min(1f, age / (.28f + k * .20f));
            float alpha = 1f - t * t;
            var dir = MathX.FromAngle(i * 2.4f + k);
            var foot = fx.Pos + dir * (fx.Radius * (.55f + k) * (1f - alpha * alpha));
            float lift = (skull ? 78f + k * 104f : 34f + k * 74f) * t * (1f - t);
            var center = foot - Vector2.UnitY * lift;
            if (skull)
            {
                if (i % 3 == 0) Bone(batch, prim, center, MathX.FromAngle(age * 23f + i), 3f + k * 2f, alpha);
                else
                {
                    var ember = Color.Lerp(new Color(255, 223, 132), new Color(226, 54, 8), t);
                    BatchX.Centered(batch, prim.Light, center, new Vector2(13f), ember * (.72f * alpha));
                    BatchX.Line(batch, prim.Pixel, center - dir * (5f * alpha), center, 1.25f, ember * alpha);
                }
                continue;
            }
            BatchX.Centered(batch, prim.Light, center, new Vector2(22f + t * 32f), new Color(163, 123, 78) * (.24f * fx.Def.Alpha * alpha));
            if (i % 4 == 0) Bone(batch, prim, center, MathX.FromAngle(age * 17f + i), 4f, alpha);
            else if (i % 2 == 0) Stone(batch, prim, rocks, foot, lift, 2f + 3f * k, age * 9f, alpha, key);
            else BatchX.Centered(batch, prim.Diamond, center, new Vector2(3f), new Color(119, 81, 50) * alpha);
        }
    }

    /// <summary>한꺼번에 터지는 자리의 모양. 0 은 솟는 먼지, 1 은 바깥으로 쏟아지는 흙, 2 는 튀는 돌.</summary>
    public static int Shape(int tick, int spot) => (spot + spot / 3 + (int)(StableHash.Of((uint)tick, 5u) % 3u)) % 3;

    // 아르켄 시험: 여진이 들어 올린 땅 한 자리. 자리마다 피어오르는 먼지, 바깥으로 길게 쏟아지는 흙, 튀는 돌 가운데 하나가 두드러진다. Level 은 몇 번째 자리인가.
    private static void Heave(SpriteBatch batch, Primitives prim, MeteorArt? rocks, in FxEvent fx, float age, Func<Vector2, Vector2, float>? veil)
    {
        uint seed = StableHash.Of((uint)fx.Tick, 83u, (uint)fx.Level);
        int kind = Shape(fx.Tick, fx.Level);
        float vary = StableHash.ToUnit(seed), life = (kind switch { 0 => .74f, 1 => .46f, _ => .34f }) * (.85f + .3f * vary), out0 = MathF.Atan2(fx.Dir.Y * FacingMath.IsoYScale, fx.Dir.X);
        if (age < 0f || age >= .85f) return;
        // 두꺼운 먼지는 MeteorArt.AddHeave 가 그린다. 여기서는 그 둘레의 옅은 먼지와 흙줄기, 튀는 돌만 더한다
        int puffs = kind switch { 0 => 9, 1 => 15, _ => 5 }, stones = kind switch { 0 => 2, 1 => 4, _ => 9 };
        for (uint i = 0; i < puffs; i++)
        {
            uint key = StableHash.Of(seed, i);
            float k = StableHash.ToUnit(key), m = StableHash.ToUnit(StableHash.Of(key, 2u)), t = age / (life * (.6f + .4f * m));
            if (t >= 1f) continue;
            float push = 1f - MathF.Pow(1f - t, kind == 1 ? 2.2f : 3f), turn, far, lift, wide, flat;
            if (kind == 1)
            {
                // 바깥으로 쏟아지는 흙. 멀리 간 것일수록 가늘고 낮다
                turn = out0 + (k - .5f) * .95f;
                far = fx.Radius * (-.35f + (.5f + 2.1f * m) * push);
                lift = (10f + 26f * k) * 4f * t * (1f - t) * (1f - .4f * m);
                (wide, flat) = ((15f + 15f * k) * (.7f + .8f * push), .50f);
            }
            else
            {
                // 가운데부터 채우며 피어오른다. 한가운데를 비우면 고리가 된다
                turn = i * 2.4f + 5f * vary;
                far = fx.Radius * MathF.Sqrt((i + .3f) / puffs) * (.35f + .75f * push);
                lift = (kind == 0 ? 8f + 24f * m : 4f) * push;
                (wide, flat) = ((kind == 0 ? 26f + 22f * k : 17f) * (.6f + .9f * push), .68f);
            }
            var foot = fx.Pos + new Vector2(MathF.Cos(turn), MathF.Sin(turn) * .5f) * far;
            var center = foot - Vector2.UnitY * lift;
            float dense = MathF.Min(1f, age * 34f) * MathF.Pow(1f - t, 1.4f) * (veil?.Invoke(center, foot) ?? 1f);
            if (dense <= .02f) continue;
            BatchX.Centered(batch, prim.Light, center, new Vector2(wide, wide * flat), Color.Lerp(new Color(156, 128, 96), new Color(112, 96, 80), t) * ((kind == 0 ? .40f : .46f) * fx.Def.Alpha * dense));
            if (kind == 1)
            {
                // 흙줄기: 날아가는 쪽으로 늘어진 알갱이
                var tail = new Vector2(MathF.Cos(turn), MathF.Sin(turn) * .5f) * (7f + 9f * m) * (1f - t);
                BatchX.Line(batch, prim.Pixel, center - tail, center, 1.4f + 1.3f * k, new Color(92, 66, 46) * (.85f * dense));
            }
        }
        for (uint i = 0; i < stones; i++)
        {
            uint key = StableHash.Of(seed, 40u + i);
            float k = StableHash.ToUnit(key), m = StableHash.ToUnit(StableHash.Of(key, 2u)), up = kind == 2 ? 120f + 130f * m : 80f + 70f * m, fly = 2f * up / 620f;
            if (age >= fly) continue;
            float turn = kind == 1 ? out0 + (k - .5f) * 1.2f : i * 2.4f + k, hop = up * age - 310f * age * age;
            var foot = fx.Pos + new Vector2(MathF.Cos(turn), MathF.Sin(turn) * .5f) * (fx.Radius * (.2f + (.5f + 1.1f * k) * age / fly));
            float solid = Math.Clamp((fly - age) / .08f, 0f, 1f) * (veil?.Invoke(foot - Vector2.UnitY * hop, foot) ?? 1f);
            if (solid > .02f) Stone(batch, prim, rocks, foot, hop, 1.4f + 2.4f * m * k, age * (6f + 9f * k), solid, key);
        }
    }

    // 아르켄 시험: 덮쳐 내려앉은 둘레로 흙먼지가 둥글게 밀려 나가고 돌 파편이 튀어 구른다. 이어진 고리 선이 아니라 뭉치마다 빠르기와 굵기가 다르다.
    private static void Ripple(SpriteBatch batch, Primitives prim, MeteorArt? rocks, in FxEvent fx, float age, Func<Vector2, Vector2, float>? veil)
    {
        // 104px 는 온몸으로 덮쳤을 때다. 그보다 작으면 뭉치와 돌의 수, 굵기, 튀는 높이를 함께 줄인다
        float size = MathF.Sqrt(Math.Min(1f, fx.Radius / 104f)), life = .60f + .25f * size;
        int puffs = (int)(84f * size), stones = (int)(26f * size);
        if (age < 0f || age >= life) return;
        for (uint i = 0; i < puffs; i++)
        {
            uint key = StableHash.Of((uint)fx.Tick, 61u, i);
            float k = StableHash.ToUnit(key), m = StableHash.ToUnit(StableHash.Of(key, 2u)), t = age / (life * (.62f + .38f * m));
            if (t >= 1f) continue;
            // 처음에 확 밀려 나가다가 느려지며 두껍게 피어오른다. 셋 중 하나는 뒤에 처져 안쪽을 채운다
            float push = 1f - MathF.Pow(1f - t, 3f), late = i % 3 == 0 ? .62f : 1f;
            var dir = MathX.FromAngle(i * (MathF.Tau / puffs) + .10f * (k - .5f)) * new Vector2(1f, .5f);
            // 뭉치가 진 데와 성긴 데가 번갈아 와서 매끈한 고리로 보이지 않는다
            float lump = .5f + .5f * MathF.Sin(i * .52f + fx.Tick) * MathF.Sin(i * .23f + 1.7f * fx.Tick);
            var foot = fx.Pos + dir * (fx.Radius * (.34f + .20f * m + (.80f + .30f * k + (.22f + 1.1f * (1f - size)) * lump) * late * push));
            float wide = (26f + 34f * k) * size * (.55f + 1.15f * push), lift = (4f + 15f * m) * push, dense = MathF.Min(1f, age * 28f) * MathF.Pow(1f - t, 1.35f) * MathF.Max(0f, .42f - 1.1f * (1f - size) + (.75f + 1.6f * (1f - size)) * lump);      // 작은 고리일수록 뭉치 사이를 비워 매끈한 테로 보이지 않게 한다
            if (fx.Def.Id == Brief) dense *= Math.Clamp((ArkenBody.CalmBy - age) / .20f, 0f, 1f);
            dense *= veil?.Invoke(foot - Vector2.UnitY * lift, foot) ?? 1f;
            if (dense <= .02f) continue;
            BatchX.Centered(batch, prim.Light, foot - Vector2.UnitY * lift, new Vector2(wide, wide * .56f), Color.Lerp(new Color(168, 142, 110), new Color(124, 106, 88), t) * (.54f * dense));
        }
        for (uint i = 0; i < stones; i++)
        {
            uint key = StableHash.Of((uint)fx.Tick, 67u, i);
            float k = StableHash.ToUnit(key), m = StableHash.ToUnit(StableHash.Of(key, 2u)), up = (95f + 150f * m) * size, fly = 2f * up / 620f, t = age / fly;
            var dir = MathX.FromAngle(i * 2.4f + k) * new Vector2(1f, .5f);
            // 한 번 튄 뒤에는 낮게 한 번 더 튀고 멎어 사라진다
            float hop = t < 1f ? up * age - 310f * age * age : MathF.Max(0f, 4f * 5f * (t - 1f) * (1.6f - t) / .36f), went = MathF.Min(t, 1f) + .16f * Math.Clamp((t - 1f) / .6f, 0f, 1f);
            var foot = fx.Pos + dir * (fx.Radius * (.40f + (.55f + .85f * k) * went));
            float solid = Math.Clamp((life - age) / .22f, 0f, 1f) * (veil?.Invoke(foot - Vector2.UnitY * hop, foot) ?? 1f);
            if (solid > .02f) Stone(batch, prim, rocks, foot, hop, 1.5f + 2.6f * m * k, age * (6f + 9f * k), solid, key);
        }
    }

    private static void Stone(SpriteBatch batch, Primitives prim, MeteorArt? rocks, Vector2 foot, float lift, float radius, float spin, float alpha, uint key)
    {
        if (rocks?.AddEarth(foot, lift, radius, spin, alpha, key) == true) return;
        var center = foot - Vector2.UnitY * lift;
        BatchX.Centered(batch, prim.Circle, center, new Vector2(radius * 2), new Color(81, 54, 35) * alpha);
        BatchX.Centered(batch, prim.Light, center - new Vector2(radius * .3f), new Vector2(radius * 1.5f), new Color(199, 157, 108) * (.75f * alpha));
    }

    private static void Bone(SpriteBatch batch, Primitives prim, Vector2 pos, Vector2 dir, float length, float alpha)
    {
        var ivory = new Color(219, 194, 149) * alpha;
        BatchX.Line(batch, prim.Pixel, pos - dir * length, pos + dir * length, 1.8f, ivory);
        BatchX.Centered(batch, prim.Circle, pos + dir * length, new Vector2(3.2f), ivory);
    }
}
