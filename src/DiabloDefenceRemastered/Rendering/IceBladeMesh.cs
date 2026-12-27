using DiabloDefenceRemastered.Core.Art;
using Microsoft.Xna.Framework.Graphics;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

// 프리징 스트라이크의 얼음 검과 냉기 궤적, 얼음가루(2026-12-27). 다른 얼음과 같은 재질이고, 주인공의 몸과 앞뒤를 화소마다 가른다.
public sealed partial class IceShardMesh
{
    // 날의 마디: 밑동 0 → 끝 1 에서의 자리와 반폭. 곧게 뻗으며 조금씩 가늘어지다가 끝에서 뾰족해진다.
    private static readonly (float At, float Width)[] BladeRows =
        [(0f, .78f), (.05f, .98f), (.18f, 1.02f), (.34f, .95f), (.50f, .89f), (.66f, .82f), (.81f, .72f), (.92f, .50f)];

    private IceVertex[] _sweeps = [];
    private int _air;
    private IceVertex[] _back = [], _front = [], _grain = [];
    private int _backs, _fronts, _grains;
    private Texture2D? _cloud;

    public bool Any => _air + _count + _backs + _fronts + _grains > 0;
    public bool Solid => _count > 0;

    private Texture2D? _hero;
    private XnaVector4 _heroRect;
    private XnaVector2 _heroFoot;

    /// <summary>이 메시를 주인공의 몸과 앞뒤로 가른다. <paramref name="data"/> = <see cref="LiveHero.Depths"/>, <paramref name="cell"/> = 그 칸이 놓인 자리(월드 px). null 이면 가르지 않는다.</summary>
    internal void Behind(Texture2D? data, RectF cell, float groundY, float lift)
    {
        _hero = data;
        _heroRect = new XnaVector4(cell.X0, cell.Y0, 1f / (cell.X1 - cell.X0), 1f / (cell.Y1 - cell.Y0));
        _heroFoot = new XnaVector2(groundY, lift);
    }

    private void Shield(EffectParameterCollection p)
    {
        p["HasHero"]?.SetValue(_hero is null ? 0f : 1f);
        if (_hero is null) return;
        p["HeroTexture"]?.SetValue(_hero);
        p["HeroRect"]?.SetValue(_heroRect);
        p["HeroFoot"]?.SetValue(_heroFoot);
    }

    /// <summary>
    /// 얼음 검의 날. 곧은 날이지만 떼어 낸 얼음이라 양 날의 이가 조금씩 어긋나고 마디마다 두께가 다르다. <paramref name="tail"/> = 날의 밑동, <paramref name="side"/> = 날이 선 쪽(단위),
    /// <paramref name="width"/> = 반폭, <paramref name="thick"/> = 등줄기의 반두께(하위 칸). <paramref name="form"/> 이 1 보다 작으면 맺히는 중이다: 밑동부터 서리 낀 얼음이 엉겨 올라가며 굵어지고 맑아진다.
    /// </summary>
    public void AddBlade(Vector3 tail, Vector3 axis, Vector3 side, float length, float width, float thick, uint seed, float alpha, float form = 1f)
    {
        var rows = BladeRows.Length;
        var front = form >= 1f ? 1f : Math.Clamp((form - HeroBlade.Reached(0f)) / (HeroBlade.Reached(1f) - HeroBlade.Reached(0f)), 0f, 1f);
        if (front <= .02f || alpha <= .004f || length <= .01f || _count + (8 * rows + 4) * 3 > _verts.Length) return;
        side = Vector3.Normalize(side - axis * Vector3.Dot(side, axis));
        var flat = Vector3.Cross(axis, side);
        Frame(tail, axis, length, width, seed, 0f);
        (_u, _w, _straight) = (side, flat, .9f);
        float R(int i, uint salt) => StableHash.ToUnit(StableHash.Of(seed, (uint)i, salt));
        Span<Vector3> at = stackalloc Vector3[(rows + 1) * 4];      // 왼 날, 위 등줄기, 오른 날, 아래 등줄기
        Span<Vector3> middle = stackalloc Vector3[rows + 1];
        Span<float> grown = stackalloc float[rows];
        for (var r = 0; r < rows; r++)
        {
            var (t, wide) = BladeRows[r];
            t = MathF.Min(t, front);
            grown[r] = HeroBlade.Grown(form, t);
            wide *= width * grown[r];
            middle[r] = tail + axis * (length * t) + side * (width * .10f * (R(r, 1u) - .5f));
            for (var k = 0; k < 2; k++)
            {
                // 날의 이는 끝 쪽을 보고 비스듬히 선다
                var jag = r == 0 ? 0f : R(r + 16 * k, 2u);
                at[r * 4 + 2 * k] = middle[r] + side * ((k == 0 ? -1f : 1f) * wide * (.90f + .20f * jag)) + axis * (length * .04f * (jag - .35f));
                at[r * 4 + 2 * k + 1] = middle[r] + flat * ((k == 0 ? 1f : -1f) * thick * (.62f * grown[r] + .38f * wide / width) * (.80f + .40f * R(r + 16 * k, 3u))) + side * (wide * .34f * (R(r + 16 * k, 4u) - .5f)) + axis * (length * .05f * (R(r + 16 * k, 5u) - .5f));
            }
        }
        middle[rows] = tail + axis * (length * front) + side * (width * .22f * (R(0, 6u) - .5f));
        for (var k = 0; k < 4; k++) at[rows * 4 + k] = middle[rows];
        for (var r = 0; r < rows; r++)
        {
            var center = (middle[r] + middle[r + 1]) * .5f;
            for (var k = 0; k < 4; k++)
            {
                var j = (k + 1) % 4;
                Vector3 a0 = at[r * 4 + k], b0 = at[r * 4 + j], a1 = at[r * 4 + 4 + k], b1 = at[r * 4 + 4 + j];
                var tone = MathF.Min(1.4f, Math.Clamp(1.5f * (R(r * 4 + k, 7u) - .5f), -.9f, .9f) + 1.5f * (1f - grown[r]));      // 갓 엉긴 얼음은 거칠고 뿌옇다
                var crease = R(r * 4 + k, 8u) < .42f;                // 마디를 가로지르는 금은 군데군데만 보인다
                if (r == rows - 1)
                {
                    Tri(b0, a0, a1, center, alpha, tone, hideAB: !crease);
                    continue;
                }
                Tri(b1, a0, a1, center, alpha, tone, hideAB: true, hideCA: true);
                Tri(a0, b1, b0, center, alpha, tone * .5f + .1f, hideAB: true, hideCA: !crease);
            }
        }
        // 밑동을 막는 면
        Tri(at[0], at[1], at[2], middle[1], alpha, -.2f);
        Tri(at[2], at[3], at[0], middle[1], alpha, -.2f);
    }

    /// <summary>
    /// 칼이 쓸고 간 띠. <paramref name="inner"/>·<paramref name="outer"/> = 등각 공간의 안쪽·바깥쪽 선, <paramref name="ages"/> = 나이(0 = 지금 날이 있는 곳, 1 = 다 흩어짐),
    /// <paramref name="ways"/> = 처음부터 지나온 길이(결이 제자리에 머물게).
    /// </summary>
    public void AddSweep(ReadOnlySpan<Vector3> inner, ReadOnlySpan<Vector3> outer, ReadOnlySpan<float> ages, ReadOnlySpan<float> powers, ReadOnlySpan<float> ways, float seed, float heavy)
    {
        if (inner.Length < 2) return;
        var needed = _air + (inner.Length - 1) * 6;
        if (needed > _sweeps.Length) Array.Resize(ref _sweeps, Math.Max(needed, Math.Max(1536, _sweeps.Length * 2)));
        for (var i = 1; i < inner.Length; i++)
        {
            IceVertex a = At(i - 1, inner[i - 1], 0f, ages, powers, ways), b = At(i - 1, outer[i - 1], 1f, ages, powers, ways), c = At(i, inner[i], 0f, ages, powers, ways), d = At(i, outer[i], 1f, ages, powers, ways);
            (_sweeps[_air], _sweeps[_air + 1], _sweeps[_air + 2], _sweeps[_air + 3], _sweeps[_air + 4], _sweeps[_air + 5]) = (a, b, c, c, b, d);
            _air += 6;
        }

        IceVertex At(int i, Vector3 p, float v, ReadOnlySpan<float> ages, ReadOnlySpan<float> powers, ReadOnlySpan<float> ways) =>
            new(new XnaVector3(p.X, p.Y, p.Z), XnaVector3.UnitZ, new XnaVector3(powers[i], v, ages[i]), new XnaVector3(ways[i], seed, heavy), XnaVector3.One, XnaVector3.UnitZ);
    }

    /// <summary>가루 덩이를 그릴 준비를 한다(둥글게 뭉친 결의 그림을 만든다).</summary>
    internal IceShardMesh WithPowder(GraphicsDevice device)
    {
        _cloud ??= Cloud(device);
        return this;
    }

    /// <summary>
    /// 부풀어 오른 얼음가루 한 줌. 늘 화면을 보는 판이고 앞뒤는 <paramref name="center"/> 바로 아래 바닥으로 가른다. <paramref name="along"/> = 날아가는 쪽 반길이(화면 px, 위가 +), <paramref name="across"/> = 그 옆 반너비,
    /// <paramref name="grain"/> = 태어난 화면 자리(이웃한 줌끼리 결이 이어진다), <paramref name="age"/> = 0 → 1 로 흩어짐, <paramref name="shine"/> = 빛 받은 쪽의 밝기. <paramref name="front"/> = 파편보다 앞에 그린다.
    /// </summary>
    public void AddPuff(Vector3 center, Vector2 along, float across, Vector2 grain, float age, float shine, float alpha, float seed, bool front)
    {
        if (alpha <= .004f || across < 1f) return;
        if (front) Facing(ref _front, ref _fronts, center, along, across, grain, new XnaVector3(alpha, age, shine), seed);
        else Facing(ref _back, ref _backs, center, along, across, grain, new XnaVector3(alpha, age, shine), seed);
    }

    /// <summary>가루 사이로 날아가는 얼음 알갱이 하나. 인자는 <see cref="AddPuff"/> 와 같다.</summary>
    public void AddGrain(Vector3 center, Vector2 along, float across, float age, float shine, float alpha, float seed)
    {
        if (alpha > .02f) Facing(ref _grain, ref _grains, center, along, across, default, new XnaVector3(alpha, age, shine), seed);
    }

    // 늘 화면을 보는 판 하나
    private static void Facing(ref IceVertex[] list, ref int count, Vector3 center, Vector2 along, float across, Vector2 grain, XnaVector3 data, float seed)
    {
        if (count + 6 > list.Length) Array.Resize(ref list, Math.Max(1200, list.Length * 2));
        var side = Vector2.Normalize(new Vector2(-along.Y, along.X)) * across;
        IceVertex a = At(-1f, -1f), b = At(1f, -1f), c = At(-1f, 1f), d = At(1f, 1f);
        (list[count], list[count + 1], list[count + 2], list[count + 3], list[count + 4], list[count + 5]) = (a, b, c, c, b, d);
        count += 6;

        IceVertex At(float u, float v)
        {
            var off = along * u + side * v;
            float x = off.X / 64f, z = center.Z + off.Y / PxPerZ;
            // 땅 밑으로 내려가는 아래쪽은 바닥 깊이에 잘리므로 화면 자리를 그대로 두고 앞쪽 바닥으로 옮긴다
            var near = MathF.Max(0f, .02f - z) * PxPerZ / 32f;
            return new(new XnaVector3(center.X + x + near, center.Y - x + near, MathF.Max(.02f, z)), XnaVector3.UnitZ, data, new XnaVector3(u, v, seed),
                new XnaVector3(grain.X + off.X * .8f, grain.Y + off.Y * .8f, 0f) / 150f, XnaVector3.UnitZ);
        }
    }

    /// <summary>모은 가루 덩이를 그린다. 인자는 <see cref="Draw"/> 와 같다.</summary>
    public void DrawPuffs(GraphicsDevice device, Matrix toClip, IsoMath iso, DepthStencilState? depth, Texture2D? ground, Vector2 camera, Vector2 viewSize, bool front)
    {
        var (list, count) = front ? (_front, _fronts) : (_back, _backs);
        if (count == 0 || _cloud is null) return;
        _fx.Parameters["CloudTexture"]?.SetValue(_cloud);
        Strips(device, toClip, iso, depth, ground, camera, viewSize, "Powder", list, count);
    }

    /// <summary>모은 알갱이를 그린다. 인자는 <see cref="DrawSweeps"/> 와 같다.</summary>
    public void DrawGrains(GraphicsDevice device, Matrix toClip, IsoMath iso, DepthStencilState? depth, Texture2D? ground, Vector2 camera, Vector2 viewSize, float time)
    {
        if (_grains == 0) return;
        _fx.Parameters["Time"]?.SetValue(time);
        Strips(device, toClip, iso, depth, ground, camera, viewSize, "Grain", _grain, _grains);
    }

    // 공처럼 부푼 알갱이가 겹겹이 모인 결(빨강: 큰 덩이, 초록: 흩어질 때의 가루). 이어 붙여도 이음매가 없다
    private static Texture2D Cloud(GraphicsDevice device)
    {
        const int size = 512;
        float[] lump = new float[size * size], dust = new float[size * size];
        Parallel.For(0, size, y =>
        {
            for (var x = 0; x < size; x++)
            {
                float u = (x + .5f) / size, v = (y + .5f) / size;
                // 골이 자로 그은 듯 곧지 않게 살짝 비튼다
                (u, v) = (u + .016f * MathF.Sin(MathF.Tau * (3f * v + u)) + .007f * MathF.Sin(MathF.Tau * (7f * v - 2f * u)), v + .016f * MathF.Sin(MathF.Tau * (4f * u - v)) + .007f * MathF.Sin(MathF.Tau * (8f * u + 3f * v)));
                lump[y * size + x] = .44f * Ball(u, v, 6, 1u) + .32f * Ball(u, v, 13, 2u) + .24f * Ball(u, v, 29, 3u);
                dust[y * size + x] = .6f * Ball(u, v, 31, 4u) + .4f * Ball(u, v, 53, 5u);
            }
        });
        Even(lump);
        Even(dust);
        var pixels = new Microsoft.Xna.Framework.Color[size * size];
        for (var i = 0; i < pixels.Length; i++) pixels[i] = new Microsoft.Xna.Framework.Color(lump[i], dust[i], 0f);
        var texture = new Texture2D(device, size, size, true, SurfaceFormat.Color);
        for (int level = 0, n = size; n >= 1; level++, n /= 2)
        {
            texture.SetData(level, null, pixels, 0, n * n);
            for (var y = 0; y < n / 2; y++)
                for (var x = 0; x < n / 2; x++)
                {
                    var (a, b, c, d) = (pixels[2 * y * n + 2 * x], pixels[2 * y * n + 2 * x + 1], pixels[(2 * y + 1) * n + 2 * x], pixels[(2 * y + 1) * n + 2 * x + 1]);
                    pixels[y * (n / 2) + x] = new Microsoft.Xna.Framework.Color((a.R + b.R + c.R + d.R) / 4, (a.G + b.G + c.G + d.G) / 4, 0);
                }
        }
        return texture;

        // 평균 0.5, 표준편차 0.2 로 맞춘다
        static void Even(float[] a)
        {
            var mean = a.Average();
            var spread = MathF.Sqrt(a.Average(x => (x - mean) * (x - mean)));
            for (var i = 0; i < a.Length; i++) a[i] = Math.Clamp(.5f + .2f * (a[i] - mean) / spread, 0f, 1f);
        }

        // 가까운 씨앗들까지의 거리로 세운 반구. 이웃 반구와는 둥글게 이어진다
        static float Ball(float u, float v, int cells, uint salt)
        {
            float px = u * cells, py = v * cells, near = 0f;
            int cx = (int)MathF.Floor(px), cy = (int)MathF.Floor(py);
            for (var j = -1; j <= 1; j++)
                for (var i = -1; i <= 1; i++)
                {
                    var key = StableHash.Of((uint)((cx + i + 2 * cells) % cells), (uint)((cy + j + 2 * cells) % cells), salt);
                    float dx = cx + i + .1f + .8f * StableHash.ToUnit(key) - px, dy = cy + j + .1f + .8f * StableHash.ToUnit(StableHash.Of(key, 9u)) - py;
                    near += MathF.Exp(-7f * (dx * dx + dy * dy));
                }
            return MathF.Sqrt(Math.Clamp(1f + MathF.Log(near + 1e-6f) / 7.7f, 0f, 1.2f));
        }
    }

    /// <summary>모은 띠를 그린다. 인자는 <see cref="Draw"/> 와 같다.</summary>
    public void DrawSweeps(GraphicsDevice device, Matrix toClip, IsoMath iso, DepthStencilState? depth, Texture2D? ground, Vector2 camera, Vector2 viewSize, float time)
    {
        if (_air == 0) return;
        _fx.Parameters["Time"]?.SetValue(time);
        _fx.Parameters["CloudTexture"]?.SetValue(_cloud);
        Strips(device, toClip, iso, depth, ground, camera, viewSize, "Sweep", _sweeps, _air);
    }

    private void Strips(GraphicsDevice device, Matrix toClip, IsoMath iso, DepthStencilState? depth, Texture2D? ground, Vector2 camera, Vector2 viewSize, string technique, IceVertex[] list, int count)
    {
        var p = _fx.Parameters;
        Shield(p);
        p["Occlude"]?.SetValue(ground is null ? 0f : 1f);
        if (ground is not null) p["GroundTexture"]?.SetValue(ground);
        p["Camera"]?.SetValue(camera.ToXna());
        p["ViewSize"]?.SetValue(viewSize.ToXna());
        p["ToClip"]?.SetValue(toClip);
        p["IsoN"]?.SetValue((float)iso.N);
        p["IsoH16"]?.SetValue(iso.H + 16f);
        _fx.CurrentTechnique = _fx.Techniques[technique];
        device.BlendState = BlendState.AlphaBlend;
        device.DepthStencilState = depth ?? DepthStencilState.None;
        device.RasterizerState = RasterizerState.CullNone;
        foreach (var pass in _fx.CurrentTechnique.Passes)
        {
            pass.Apply();
            device.DrawUserPrimitives(PrimitiveType.TriangleList, list, 0, count / 3);
        }
    }
}
