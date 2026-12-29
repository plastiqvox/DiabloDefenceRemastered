using System.Runtime.InteropServices;
using DiabloDefenceRemastered.Core.Art;
using DiabloDefenceRemastered.Core.Sim.Enemies;
using DiabloDefenceRemastered.Core.Sim.Projectiles;
using Microsoft.Xna.Framework.Graphics;
using Matrix = Microsoft.Xna.Framework.Matrix;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 아르켄 연타의 검기와 균열. 자리와 모양은 판정(<see cref="BladeWave"/>)을 그대로 읽는다.
/// 검기는 구슬이 그리던 호의 높이와 기울기를 이어받아 떠나고, 균열은 머리가 지나간 뒤에도 바닥에 남았다가 닫힌다.
/// </summary>
internal sealed class BladeWaveArt : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Vertex(Vector2 at, XnaVector4 data, XnaVector4 more) : IVertexType
    {
        public XnaVector2 Position = new(at.X, at.Y);
        public XnaVector4 Data = data, More = more;

        private static readonly VertexDeclaration Declaration = new(
            new VertexElement(0, VertexElementFormat.Vector2, VertexElementUsage.Position, 0),
            new VertexElement(8, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 0),
            new VertexElement(24, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 1));
        readonly VertexDeclaration IVertexType.VertexDeclaration => Declaration;
    }

    private sealed class Wave
    {
        public required EntityId Id;
        public required WaveDef Shape;
        public required CarriedLightDef? Light;
        public Vector2 From, Dir, Front;
        public float Speed, Range, Length, Seed, Born;
        public float[] Lanes = [];
        /// <summary>구슬이 호의 두 끝을 지날 때의 높이(옆쪽 −1, +1).</summary>
        public float Low, High;
        /// <summary>날아간 거리. 끝난 뒤에도 같은 속도로 늘어나 지난 시간을 잰다.</summary>
        public float Travel, Seen, Last;
        public bool Flying;
        /// <summary>투사체 없이 그림만 있는 균열. 무늬를 이 배율로 줄여 그린다.</summary>
        public bool Loose;
        public float Size = 1f;
        /// <summary>벌레가 나오는 자리(바닥에서 달린 거리)와 머리가 보이는 시각.</summary>
        public readonly List<(float At, float Time)> Holes = [];
    }

    /// <summary>밑에서 밀려 깨진 땅. 넓이와 돌판의 크기는 땅 기준 px, 높이와 깊이는 화면 px.</summary>
    /// <param name="Inner">안쪽 반지름. 0 이면 둥근 자리다.</param>
    /// <param name="Swell">땅이 부푼 높이.</param>
    /// <param name="Open">0~1. 갈라져 나간 정도이자 벌어진 정도.</param>
    /// <param name="Heat">틈 속의 불.</param>
    /// <param name="Stir">돌판이 들썩이는 높이.</param>
    public readonly record struct Break(Vector2 At, float Inner, float Outer, float Cell, float Swell, float Open, float Heat, float Stir, float Rise, float Depth, uint Seed);

    private const float Lift = .8660254f, Afoot = BladeWave.Sole;   // 높이가 눌리는 비율, 주인공의 자리에서 몸이 선 바닥까지
    private const float Tail = 120f, Dissolve = .17f, RiftLife = 2.7f, Cruise = 27f;
    private const int Columns = 60, Rows = 14, Holes = 6;

    private readonly Effect _fx;
    private readonly Texture3D? _ownedNoise;
    private readonly List<Wave> _waves = [];
    private readonly List<Break> _breaks = [];
    private readonly List<Vertex> _verts = [];
    private readonly List<int> _index = [];
    private readonly XnaVector2[] _holes = new XnaVector2[Holes];
    private readonly ShockRingArt _ring;
    private readonly RoyalArcArt _arc;
    private RenderTarget2D? _scene;

    private BladeWaveArt(GraphicsDevice device, Texture3D? noise)
    {
        _fx = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "BladeWave.mgfxo")));
        noise ??= _ownedNoise = VolumeFireArt.NoiseTexture(device);
        _fx.Parameters["NoiseVolume"].SetValue(noise);
        // 드라이버는 셰이더를 처음 그릴 때 마저 번역한다. 넓이가 없는 삼각형을 미리 그려 첫 검기에서 화면이 멈칫하지 않게 한다.
        device.BlendState = BlendState.AlphaBlend;
        device.DepthStencilState = DepthStencilState.None;
        device.RasterizerState = RasterizerState.CullNone;
        foreach (var technique in _fx.Techniques)
        {
            technique.Passes[0].Apply();
            device.DrawUserPrimitives(PrimitiveType.TriangleList, new Vertex[3], 0, 1);
        }
        _ring = new ShockRingArt(device, noise);
        _arc = new RoyalArcArt(device, noise);
    }

    public static BladeWaveArt? TryLoad(GraphicsDevice device, Texture3D? noise, IAppLog log)
    {
        try
        {
            var art = new BladeWaveArt(device, noise);
            log.Info("BLADEWAVE shader=on");
            return art;
        }
        catch (Exception e)
        {
            log.Info($"BLADEWAVE shader=off reason=\"{e.Message}\"");
            return null;
        }
    }

    public void Clear()
    {
        _waves.Clear();
        _breaks.Clear();
        _ring.Clear();
        _arc.Clear();
    }

    /// <summary>날아가는 검기와 남아 있는 균열·파장을 맞춘다. 바닥이 새로 깨지면 <paramref name="stones"/> 에 튀는 돌을 맡긴다.</summary>
    public void Update(WorldFrame f, float interpolation, MeteorArt? stones)
    {
        _breaks.Clear();
        _ring.Update(f, interpolation, stones, _fx.GraphicsDevice);
        _arc.Update(f, interpolation);
        float time = (f.StageTick + interpolation) * World.Dt;
        foreach (var w in _waves) w.Flying = false;
        foreach (var p in f.World.Projectiles.Items)
        {
            if (p.Removed || p.Def.Wave is not { Ring: false } shape || p.WaveLanes is not { } lanes) continue;
            var wave = _waves.Find(w => w.Id == p.Id);
            if (wave is null)
            {
                wave = new Wave { Id = p.Id, Shape = shape, Light = p.Def.Light, From = p.WaveFrom, Dir = Vector2.Normalize(p.Vel), Speed = p.Speed,
                    Range = p.Def.Range ?? 1f, Lanes = [.. lanes], Seed = BladeWave.Seed(p), Born = p.SpawnTick * World.Dt };
                wave.Front = BladeWave.Front(wave.Dir);
                wave.Length = BladeWave.Reach(lanes, 0f);
                (wave.Low, wave.High) = Heights(f.World.Enemies.Get(p.Owner), wave);
                _waves.Add(wave);
                if (shape.Ground)
                {
                    var key = StableHash.Of(p.Id.Key, (uint)p.SpawnTick);
                    stones?.AddRift(wave.From, wave.Dir, wave.Length, wave.Speed, p.SpawnTick, key, f.World.Arena);
                    Brood(f.World, p, wave, key, stones);
                }
            }
            wave.Travel = Vector2.Distance(wave.From, Vector2.Lerp(p.PrevPos, p.Pos, interpolation));
            wave.Seen = time;
            wave.Last = wave.Travel;
            wave.Flying = true;
        }
        for (int i = _waves.Count - 1; i >= 0; i--)
        {
            var w = _waves[i];
            if (w.Flying) continue;
            if (w.Loose)
            {
                w.Travel = w.Speed * MathF.Max(0f, time - w.Born);
                if (time < w.Born - 1f || w.Travel > w.Length + w.Speed * RiftLife) _waves.RemoveAt(i);
                continue;
            }
            float since = time - w.Seen;
            // 받아쳐지거나 지워진 자리에서 멈춘다.
            w.Length = MathF.Min(w.Length, w.Last + 6f);
            w.Travel = w.Last + w.Speed * since;
            if (since < 0f || since > (w.Shape.Ground ? RiftLife : Dissolve)) _waves.RemoveAt(i);
        }
    }

    private static readonly WaveDef Ground = new() { Ground = true };
    private static readonly CarriedLightDef Glow = new() { Radius = 46f, Color = new(216, 36, 28), Intensity = .55f, Height = 6f };

    /// <summary>투사체 없이 <paramref name="from"/> 에서 <paramref name="to"/> 까지 <paramref name="run"/> 초에 갈라지는 좁은 균열.</summary>
    public void Rend(Vector2 from, Vector2 to, int tick, float run, float size, uint seed, MeteorArt? stones, ArenaGrid? arena)
    {
        var way = to - from;
        float far = way.Length();
        if (far < 16f) return;
        var dir = way / far;
        var wave = new Wave { Id = default, Shape = Ground, Light = Glow, From = from + new Vector2(0f, Afoot), Dir = dir, Front = BladeWave.Front(dir), Speed = far / run,
            Range = far, Length = far + 14f * size, Seed = StableHash.ToUnit(seed), Born = tick * World.Dt, Loose = true, Size = size };
        _waves.Add(wave);
        stones?.AddRift(from, dir, far, wave.Speed, tick, seed, arena);
    }

    /// <summary>이번 장에만 보이는 깨진 땅. 장마다 다시 넣는다.</summary>
    public void Crack(in Break spot)
    {
        if (spot.Open > .01f) _breaks.Add(spot);
    }

    // 같은 틱에 이 틈에서 나오기로 정해진 벌레. 머리가 나올 때 가장자리의 돌이 밀려난다.
    private static void Brood(World world, Projectile p, Wave wave, uint key, MeteorArt? stones)
    {
        List<(Vector2 Foot, Vector2 Dir, float Delay)> spills = [];
        foreach (var e in world.Enemies.Items)
        {
            if (!e.Crawling || e.Summoner != p.Owner || e.SpawnTick != p.SpawnTick || wave.Holes.Count == Holes) continue;
            var (dir, start) = e.Crawl;
            var hole = e.Pos - new Vector2(dir.X, dir.Y * .5f) * CrawlClock.Reach;
            wave.Holes.Add((Vector2.Dot(BladeWave.Floor(hole + new Vector2(0f, Afoot) - wave.From), wave.Front), start * World.Dt));
            spills.Add((hole, dir, (start - p.SpawnTick) * World.Dt));
        }
        if (spills.Count > 0) stones?.AddSpill(spills, p.SpawnTick, key, world.Arena);
    }

    /// <summary>벌어진 틈 위에 나중에 쓰러진 몸인가. 균열은 시체보다 뒤에 그리므로, 그런 몸은 유닛처럼 틈을 가려야 한다.</summary>
    public bool Covers(Vector2 at, float fell)
    {
        foreach (var w in _waves)
        {
            if (!w.Shape.Ground || fell < w.Born) continue;
            var g = BladeWave.Floor(at - w.From);
            float along = Vector2.Dot(g, w.Front);
            if (along > -40f && along < w.Length * BladeWave.Floor(w.Dir).Length() + 40f && MathF.Abs(Vector2.Dot(g, BladeWave.Side(w.Front))) < 100f * w.Size) return true;
        }
        return false;
    }

    // 1타는 위에서 아래로, 2타는 아래에서 위로 쓸고 지나간다. 검기의 두 끝도 그때의 구슬 높이에서 떠난다.
    private static (float Low, float High) Heights(Enemy? king, Wave w)
    {
        if (w.Shape.Ember) return (44f, 44f);
        if (king is null || w.Shape.Ground) return (Cruise, Cruise);
        float at = king.Action.Count == 2 ? .575f : 0f;
        float low = Cruise, high = Cruise;
        for (int i = -2; i <= 2; i++)
        {
            float t = at + i * World.Dt;
            var orb = RoyalStaff.At(t, w.Dir, RoyalStaff.Frame(t)).OrbFloor;
            float side = Vector2.Dot(new Vector2(orb.X, orb.Y * 2f + 88f), BladeWave.Side(w.Front)) * .5f;
            if (side < -40f) low = orb.Z * .5f / Lift;
            if (side > 40f) high = orb.Z * .5f / Lift;
        }
        return (Math.Clamp(low, 16f, 84f), Math.Clamp(high, 16f, 84f));
    }

    private static float Smooth(float x) { x = Math.Clamp(x, 0f, 1f); return x * x * (3f - 2f * x); }

    private static float Height(Wave w, float traveled, float v)
    {
        float settle = Smooth(traveled / 300f), start = w.Low + (w.High - w.Low) * (v + 1f) * .5f;
        return start + (Cruise - start) * settle;
    }

    // 벽에 걸린 갈래는 그 자리에서 짧게 부서져 사라진다.
    private static float Strength(Wave w, float v, float time)
    {
        float x = (v + 1f) * .5f * (BladeWave.Lanes - 1);
        int i = Math.Min((int)x, BladeWave.Lanes - 2);
        float a = Math.Clamp(1f + (w.Lanes[i] - w.Travel) / 26f, 0f, 1f), b = Math.Clamp(1f + (w.Lanes[i + 1] - w.Travel) / 26f, 0f, 1f);
        float far = 1f - .8f * Smooth((w.Travel / w.Range - .86f) / .14f);
        return float.Lerp(a, b, x - i) * far * (w.Flying ? 1f : 1f - Math.Clamp((time - w.Seen) / Dissolve, 0f, 1f));
    }

    public void AddLights(WorldFrame f, float interpolation)
    {
        _ring.AddLights(f);
        _arc.AddLights(f);
        foreach (var b in _breaks)
        {
            // 둥근 자리는 가운데 하나, 고리는 둘레를 따라 여덟
            float power = b.Heat * b.Open;
            if (power < .03f) continue;
            if (b.Inner <= 0f) f.ShortLights.Add(new PointLight(b.At, b.Outer * 1.7f, Glow.Color, power * .62f, 5f));
            else
                for (var i = 0; i < 8; i++)
                {
                    var (sin, cos) = MathF.SinCos((i + .5f) * MathF.Tau / 8f);
                    f.ShortLights.Add(new PointLight(b.At + new Vector2(cos, sin * .5f) * ((b.Inner + b.Outer) * .5f), (b.Outer - b.Inner) * .95f, Glow.Color, power * .60f, 5f));
                }
        }
        float time = (f.StageTick + interpolation) * World.Dt;
        foreach (var w in _waves)
        {
            if (w.Light is not { } light) continue;
            if (!w.Shape.Ground)
            {
                foreach (float v in (ReadOnlySpan<float>)[-.78f, -.3f, .3f, .78f])
                {
                    float power = Strength(w, v, time) * light.Intensity;
                    if (power < .02f) continue;
                    var at = w.From + w.Dir * MathF.Max(0f, w.Travel - 10f) + BladeWave.Offset(w.Shape, w.Front, w.Travel / w.Range, v);
                    f.ShortLights.Add(new PointLight(at, light.Radius, light.Color, power, Height(w, w.Travel, v)));
                }
                continue;
            }
            // 머리 하나와, 식어 가는 틈을 따라 셋
            for (int i = 0; i < 4; i++)
            {
                float at = MathF.Min(w.Travel, w.Length) - i * 92f, age = (w.Travel - at) / w.Speed;
                if (at < 0f) break;
                float power = light.Intensity * MathF.Exp(-age * (i == 0 ? 9f : 4.2f)) * (i == 0 ? 1f : .7f);
                if (power > .02f) f.ShortLights.Add(new PointLight(w.From + w.Dir * at, light.Radius * (i == 0 ? 1.2f : .9f), light.Color, power, light.Height));
            }
        }
    }

    private void Setup(Matrix world, Int2 size, Texture2D ground, Vector2 camera, Vector2 viewSize, float time) =>
        Setup(world * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1), ground, camera, viewSize, time);

    private void Setup(Matrix toClip, Texture2D ground, Vector2 camera, Vector2 viewSize, float time)
    {
        var p = _fx.Parameters;
        p["MatrixTransform"].SetValue(toClip);
        p["Camera"].SetValue(camera.ToXna());
        p["ViewSize"].SetValue(viewSize.ToXna());
        p["GroundTexture"].SetValue(ground);
        p["Time"].SetValue(time);
    }

    private void Pass(GraphicsDevice device, string technique, Wave w, BlendState? blend = null)
    {
        if (_index.Count == 0) return;
        device.BlendState = blend ?? BlendState.AlphaBlend;
        device.DepthStencilState = DepthStencilState.None;
        device.RasterizerState = RasterizerState.CullNone;
        _fx.Parameters["Seed"].SetValue(w.Seed);
        _fx.Parameters["Tinder"].SetValue(w.Shape.Ember ? 1f : 0f);
        _fx.CurrentTechnique = _fx.Techniques[technique];
        _fx.CurrentTechnique.Passes[0].Apply();
        device.DrawUserIndexedPrimitives(PrimitiveType.TriangleList, _verts.ToArray(), 0, _verts.Count, _index.ToArray(), 0, _index.Count / 3);
        _verts.Clear();
        _index.Clear();
    }

    /// <summary>빛 합성이 끝난 바닥에 갈라진 틈과 검기의 빛을 그린다.</summary>
    public void DrawFloor(SpriteBatch batch, Matrix world, Int2 size, Texture2D ground, Vector2 camera, Vector2 viewSize, RenderTarget2D scene, float time)
    {
        var device = batch.GraphicsDevice;
        if (_ring.Busy)
            _ring.DrawFloor(device, world, size, ground, camera, viewSize, time, area =>
            {
                CopyScene(batch, world, scene, area);
                return _scene!;
            });
        _arc.Draw(device, world * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1), "Cast", ground, camera, viewSize);
        if (_waves.Count == 0 && _breaks.Count == 0) return;
        Setup(world, size, ground, camera, viewSize, time);
        Shatter(batch, world, camera, viewSize, scene);
        foreach (var w in _waves)
        {
            if (!w.Shape.Ground)
            {
                Sheet(w, time, 0f);
                Pass(device, "Cast", w);
                continue;
            }
            Strip(w, 0f, 78f * w.Size);
            CopyScene(batch, world, scene, Bounds());
            Aim(w, time);
            Pass(device, "Rift", w);
        }
    }

    // 겹치지 않는 자리들이라 화면은 한 번만 복사한다
    private void Shatter(SpriteBatch batch, Matrix world, Vector2 camera, Vector2 view, RenderTarget2D scene)
    {
        RectF seen = new(camera.X, camera.Y, camera.X + view.X, camera.Y + view.Y), all = default;
        int count = 0;
        foreach (var b in _breaks) if (Seen(b)) all = count++ == 0 ? Area(b) : new RectF(MathF.Min(all.X0, Area(b).X0), MathF.Min(all.Y0, Area(b).Y0), MathF.Max(all.X1, Area(b).X1), MathF.Max(all.Y1, Area(b).Y1));
        if (count == 0) return;
        CopyScene(batch, world, scene, all);
        var device = batch.GraphicsDevice;
        device.BlendState = BlendState.AlphaBlend;
        device.DepthStencilState = DepthStencilState.None;
        device.RasterizerState = RasterizerState.CullNone;
        _fx.CurrentTechnique = _fx.Techniques["Break"];
        var p = _fx.Parameters;
        foreach (var b in _breaks)
        {
            var area = Area(b);
            if (!Seen(b)) continue;
            p["From"].SetValue(b.At.ToXna());
            p["Seed"].SetValue(StableHash.ToUnit(b.Seed));
            p["Plot"].SetValue(new XnaVector4(b.Inner, b.Outer, b.Cell, b.Swell));
            p["Work"].SetValue(new XnaVector4(b.Open, b.Heat, b.Stir, b.Rise));
            p["Pit"].SetValue(b.Depth);
            _fx.CurrentTechnique.Passes[0].Apply();
            device.DrawUserPrimitives(PrimitiveType.TriangleStrip,
                new[] { new Vertex(new(area.X0, area.Y0), default, default), new Vertex(new(area.X1, area.Y0), default, default), new Vertex(new(area.X0, area.Y1), default, default), new Vertex(new(area.X1, area.Y1), default, default) }, 0, 2);
        }

        bool Seen(in Break b) => Area(b) is var a && a.X0 < seen.X1 && a.X1 > seen.X0 && a.Y0 < seen.Y1 && a.Y1 > seen.Y0;

        static RectF Area(in Break b)
        {
            float wide = b.Outer + b.Cell * .5f, tall = wide * .5f + b.Depth;
            return new RectF(b.At.X - wide, b.At.Y - tall - b.Swell - b.Rise * 2f - b.Stir, b.At.X + wide, b.At.Y + tall);
        }
    }

    /// <summary>날과, 균열에서 솟는 먼지와 빛.</summary>
    public void DrawAir(GraphicsDevice device, Matrix world, Int2 size, Texture2D? ground, Vector2 camera, Vector2 viewSize, float time)
    {
        if (ground is null) return;
        _ring.DrawAir(device, world, size, ground, camera, viewSize, time);
        _arc.Draw(device, world * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1), "Arc", ground, camera, viewSize);
        if (_waves.Count == 0) return;
        Setup(world, size, ground, camera, viewSize, time);
        foreach (var w in _waves)
        {
            if (w.Shape.Ground)
            {
                if (w.Travel - w.Length > w.Speed) continue;   // 먼지는 1초 안에 가라앉는다
                Strip(w, 52f * w.Size, 96f * w.Size);
                Aim(w, time);
                _fx.Parameters["Fade"].SetValue(1f);
                Pass(device, "Plume", w);
                continue;
            }
            Sheet(w, time, 1f);
            Pass(device, "Slash", w);
        }
    }

    /// <summary>지팡이의 궤적과 날아가는 검기 뒤로 비치는 것을 비튼다(<see cref="Distortion"/> 의 왜곡 지도).</summary>
    public bool DrawBend(GraphicsDevice device, Matrix toMap, Texture2D? ground, Vector2 camera, Vector2 viewSize, float time)
    {
        if (ground is null) return false;
        bool any = _arc.Draw(device, toMap, "Bend", ground, camera, viewSize);
        foreach (var w in _waves)
        {
            if (w.Shape.Ground) continue;
            Setup(toMap, ground, camera, viewSize, time);
            _fx.Parameters["Front"].SetValue(w.Front.ToXna());
            Sheet(w, time, 1f);
            Pass(device, "SlashBend", w, Distortion.Add);
            any = true;
        }
        return any;
    }

    private void Aim(Wave w, float time)
    {
        float pace = BladeWave.Floor(w.Dir).Length() / w.Size;   // 화면 1px 이 바닥에서 몇 px 인지
        var p = _fx.Parameters;
        p["Size"].SetValue(w.Size);
        p["From"].SetValue((w.From - new Vector2(0f, Afoot)).ToXna());
        p["Front"].SetValue(w.Front.ToXna());
        p["Head"].SetValue(w.Travel * pace);
        p["Extent"].SetValue(w.Length * pace);
        p["Pace"].SetValue(w.Speed * pace);
        Array.Clear(_holes);
        for (int i = 0; i < w.Holes.Count; i++) _holes[i] = new(w.Holes[i].At, Smooth((time - w.Holes[i].Time + .12f) / .35f));
        p["Holes"].SetValue(_holes);
    }

    // 앞날에서 뒤로 끌리는 면. 뒤쪽 자리는 날이 조금 전에 있던 자리라 넓어지고 낮아진 길을 그대로 따라간다.
    private void Sheet(Wave w, float time, float raised)
    {
        float tail = MathF.Min(Tail, w.Travel + 26f), ground = BladeWave.Floor(w.Dir).Length();
        for (int r = 0; r <= Rows; r++)
        {
            float u = (float)r / Rows, back = tail * u * u;
            float at = w.Travel - back, ratio = MathF.Max(0f, at) / w.Range;
            for (int c = 0; c <= Columns; c++)
            {
                float v = 2f * c / Columns - 1f;
                // 끝으로 갈수록 휨이 크므로 촘촘히 나눈다
                v = MathF.Sin(v * MathF.PI * .5f);
                var foot = w.From + w.Dir * at + BladeWave.Offset(w.Shape, w.Front, ratio, v) - new Vector2(0f, Afoot);
                float strength = Strength(w, v, time);
                _verts.Add(new Vertex(foot - new Vector2(0f, raised * Height(w, MathF.Max(0f, at), v) * Lift),
                    new(v, back * ground, BladeWave.Width(w.Shape, ratio) * v, strength), new(foot.Y, at * ground, 0f, 0f)));
            }
        }
        for (int r = 0; r < Rows; r++)
        for (int c = 0; c < Columns; c++)
        {
            int a = r * (Columns + 1) + c, b = a + Columns + 1;
            _index.AddRange([a, b, a + 1, a + 1, b, b + 1]);
        }
    }

    // 균열을 덮는 띠. 먼지는 위로 솟으므로 띠를 들어 올린 자리까지 감싼 볼록한 면으로 그린다.
    private void Strip(Wave w, float rise, float half)
    {
        float pace = BladeWave.Floor(w.Dir).Length(), end = MathF.Min(w.Travel, w.Length) * pace + 24f;
        var side = BladeWave.Side(w.Front);
        Span<Vector2> points = stackalloc Vector2[8];
        for (int i = 0; i < 4; i++)
        {
            var g = w.Front * (i is 0 or 3 ? -28f : end) + side * (i < 2 ? -half : half);
            points[i] = w.From + new Vector2(g.X, g.Y * .5f - Afoot);
            points[i + 4] = points[i] - new Vector2(0f, rise);
        }
        points.Sort(static (a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y));
        Span<Vector2> hull = stackalloc Vector2[16];
        int n = 0;
        for (int pass = 0, floor = 0; pass < 2; pass++, floor = n - 1)
            for (int i = 0; i < 8; i++)
            {
                var q = points[pass == 0 ? i : 7 - i];
                while (n >= floor + 2 && Cross(hull[n - 1] - hull[n - 2], q - hull[n - 2]) <= 0f) n--;
                hull[n++] = q;
            }
        for (int i = 0; i < n - 1; i++) _verts.Add(new Vertex(hull[i], default, default));
        for (int i = 1; i < n - 2; i++) _index.AddRange([0, i, i + 1]);

        static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;
    }

    private RectF Bounds()
    {
        XnaVector2 low = new(float.MaxValue), high = new(float.MinValue);
        foreach (var v in _verts)
        {
            low = XnaVector2.Min(low, v.Position);
            high = XnaVector2.Max(high, v.Position);
        }
        return new RectF(low.X, low.Y, high.X, high.Y);
    }

    // 밀려난 석판에 원래 바닥 그림을 싣기 위해 깨진 자리 둘레의 화면만 복사한다.
    private void CopyScene(SpriteBatch batch, Matrix world, RenderTarget2D scene, RectF bounds)
    {
        var device = batch.GraphicsDevice;
        if (_scene is null || _scene.Width != scene.Width || _scene.Height != scene.Height || _scene.Format != scene.Format)
        {
            _scene?.Dispose();
            _scene = new RenderTarget2D(device, scene.Width, scene.Height, false, scene.Format, DepthFormat.None, 0, RenderTargetUsage.DiscardContents);
        }
        XnaVector2 low = XnaVector2.Transform(bounds.Min.ToXna(), world), high = XnaVector2.Transform(bounds.Max.ToXna(), world);
        var area = Microsoft.Xna.Framework.Rectangle.Intersect(scene.Bounds,
            new((int)low.X - 6, (int)low.Y - 6, (int)(high.X - low.X) + 13, (int)(high.Y - low.Y) + 13));
        device.SetRenderTarget(_scene);
        batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.PointClamp);
        if (!area.IsEmpty) batch.Draw(scene, area, area, Microsoft.Xna.Framework.Color.White);
        batch.End();
        device.SetRenderTarget(scene);
        _fx.Parameters["SceneTexture"].SetValue(_scene);
    }

    public void Dispose()
    {
        _ring.Dispose();
        _arc.Dispose();
        _fx.Dispose();
        _scene?.Dispose();
        _ownedNoise?.Dispose();
    }
}
