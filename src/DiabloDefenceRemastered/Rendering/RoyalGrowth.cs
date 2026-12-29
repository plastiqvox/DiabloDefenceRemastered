using Microsoft.Xna.Framework.Graphics;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>왕묘의 벽과 왕좌, 화로 기둥을 뒤덮은 촉수와 종양.</summary>
internal sealed partial class TendrilArt
{
    private const int WallLinks = 46;
    private readonly TentacleMesh _growth = new();
    private Effect? _fx;
    private BasicEffect? _plain;
    private Texture2D? _skin;
    private Task<Microsoft.Xna.Framework.Color[]>? _skinBake;
    private RenderTarget2D? _standing;
    private SpriteRig? _rig;
    private Vector3 _tint = Vector3.One, _glow;

    internal void LoadGrowth(GraphicsDevice device, string assetRoot, IAppLog log)
    {
        _rig = SpriteRig.Load(assetRoot, "skeleton_king", log);
        try
        {
            _fx = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "RoyalGrowth.mgfxo")));
            // 왕이 변이하는 순간에 멈칫하지 않도록 살결은 미리 구워 둔다.
            _skinBake = Task.Run(TentacleMesh.BakeSkin);
            // 왕의 촉수는 왕의 그림에서 뽑은 살색으로 칠한다.
            var tones = new Microsoft.Xna.Framework.Vector3[4];
            for (int i = 0; i < 4; i++)
                tones[i] = _rig?.Flesh is { Count: 4 } flesh ? new(flesh[i][0] / 255f, flesh[i][1] / 255f, flesh[i][2] / 255f) : new(.26f + .16f * i, .14f + .13f * i, .14f + .13f * i);
            _fx.Parameters["Flesh"].SetValue(tones);
            log.Info("ROYALGROWTH shader=on");
        }
        catch (Exception e)
        {
            log.Info($"ROYALGROWTH shader=off reason=\"{e.Message}\"");
        }
    }

    /// <summary>이번 프레임의 카메라. 색·바닥 y·법선 패스가 같은 값을 쓴다.</summary>
    private void Begin(GraphicsDevice device, Matrix world, Int2 target, WorldFrame f, IsoMath iso)
    {
        var clip = TentacleMesh.RoomDepth(iso) * world * Matrix.CreateOrthographicOffCenter(0, target.X, target.Y, 0, 0, -1);
        if (_fx is null)
        {
            // 셰이더를 읽지 못하면 단색 살로라도 그린다. 공격이 보이지 않으면 피할 수 없다.
            _plain ??= new BasicEffect(device)
            {
                LightingEnabled = true, PreferPerPixelLighting = true,
                AmbientLightColor = new(.35f), DiffuseColor = new(.42f, .12f, .15f), SpecularColor = new(.5f), SpecularPower = 40,
            };
            _plain.DirectionalLight0.Enabled = true;
            _plain.DirectionalLight0.Direction = new(.32f, .62f, -.716f);
            _plain.World = clip;
            return;
        }
        _skin ??= RoomMesh.WithMips(device, (_skinBake ?? Task.Run(TentacleMesh.BakeSkin)).GetAwaiter().GetResult(), TentacleMesh.SkinSize, TentacleMesh.SkinSize);
        _skinBake = null;
        _fx.Parameters["MatrixTransform"].SetValue(clip);
        _fx.Parameters["Camera"].SetValue(f.Camera.ToXna());
        _fx.Parameters["ViewSize"].SetValue(f.World.ViewSize.ToXna());
        _fx.Parameters["Time"].SetValue(_clock);
        _fx.Parameters["SkinTexture"].SetValue(_skin);
    }

    private void Pass(GraphicsDevice device, string technique, TentacleMesh mesh, bool write = true)
    {
        if (mesh.Empty) return;
        device.DepthStencilState = write ? DepthStencilState.Default : DepthStencilState.DepthRead;
        device.BlendState = technique switch { "Skin" or "Body" or "Burn" => BlendState.AlphaBlend, "Glow" or "Frost" or "Flame" => BlendState.Additive, _ => BlendState.Opaque };
        device.RasterizerState = RasterizerState.CullClockwise;
        if (_fx is null)
        {
            if (technique is not ("Skin" or "Body")) return;
            _plain!.CurrentTechnique.Passes[0].Apply();
        }
        else
        {
            _fx.CurrentTechnique = _fx.Techniques[technique];
            _fx.CurrentTechnique.Passes[0].Apply();
        }
        mesh.Draw(device);
    }

    // 색·높이·법선 모두 같은 프레임의 표면을 쓴다. 벽돌 틈의 그림자가 촉수를 가르지 않도록 한다.
    internal void DrawGrowthSurface(GraphicsDevice device, string technique)
    {
        Pass(device, technique, _growth);
        // 바닥을 기는 뿌리는 발등보다 낮아 제 바닥 y 를 따로 적지 않는다.
        if (technique == "Normal") Pass(device, technique, _roots, write: false);
    }

    /// <summary>유닛까지 찍은 바닥 y 버퍼에 왕의 촉수를 더한다. 읽으면서 쓸 수 없으므로 앞뒤는 사본과 견준다.</summary>
    internal void DrawBodyGround(SpriteBatch batch, RenderTarget2D ground)
    {
        if (_body.Empty || _fx is null) return;
        var device = batch.GraphicsDevice;
        if (_standing is null || _standing.Width != ground.Width || _standing.Height != ground.Height)
        {
            _standing?.Dispose();
            _standing = new RenderTarget2D(device, ground.Width, ground.Height, false, SurfaceFormat.Color, DepthFormat.None);
        }
        device.SetRenderTarget(_standing);
        batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.PointClamp, DepthStencilState.None);
        batch.Draw(ground, XnaVector2.Zero, Microsoft.Xna.Framework.Color.White);
        batch.End();
        device.SetRenderTarget(ground);
        _fx.Parameters["GroundTexture"].SetValue(_standing);
        Pass(device, "BodyGround", _body);
        _fx.Parameters["GroundTexture"].SetValue(ground);
    }

    /// <summary>유닛 법선 위에 왕의 촉수 법선을 더한다.</summary>
    internal void DrawBodyNormal(GraphicsDevice device)
    {
        _fx?.Parameters["Life"].SetValue(new XnaVector2(_life, _life < 1f ? 0f : 1f));
        Pass(device, "BodyNormal", _body);
    }

    /// <summary>유닛에 가려지지 않은 왕의 촉수 자리를 지금 걸린 타깃에 찍는다. 적 최소 밝기와 윤곽선 가림에 쓴다.</summary>
    internal void DrawBodyMask(GraphicsDevice device, BlendState blend, DepthStencilState stencil)
    {
        if (_body.Empty || _fx is null) return;
        device.DepthStencilState = stencil;
        device.BlendState = blend;
        device.RasterizerState = RasterizerState.CullClockwise;
        _fx.CurrentTechnique = _fx.Techniques["Mask"];
        _fx.CurrentTechnique.Passes[0].Apply();
        _body.Draw(device);
    }

    /// <summary>유닛을 다 그린 뒤의 색. 앞에 선 유닛과 기둥은 촉수를 가리고, 촉수는 뒤에 선 유닛을 가린다.</summary>
    internal void DrawBody(GraphicsDevice device)
    {
        _fx?.Parameters["Tint"].SetValue(new Microsoft.Xna.Framework.Vector3(_tint.X, _tint.Y, _tint.Z));
        var (hump, open) = (_foot + _socket, _open);
        _fx?.Parameters["Seam"].SetValue(new Microsoft.Xna.Framework.Vector4(hump.X, hump.Y, 1f + 10f * open, 7f + 9f * open));
        Pass(device, _standing is null ? "Skin" : "Body", _body);
    }

    /// <summary>몸에 얹은 가산 덧칠(2페이즈의 붉은 기운, 맞음, 화상 따위) 하나를 촉수에도 얹는다.</summary>
    internal void Glow(Rgb color, float alpha) => _glow += new Vector3(color.R, color.G, color.B) / 255f * (alpha * alpha);

    /// <summary>이번 프레임에 몸을 덮은 서리와 화상.</summary>
    internal RimLight.Affliction Status { get; set; }

    /// <summary>화상 불길의 입체 잡음. 살결보다 늦게 준비되므로 따로 받는다.</summary>
    internal void Kindle(Texture3D? noise)
    {
        if (noise is not null) _fx?.Parameters["NoiseVolume"].SetValue(noise);
    }

    internal void DrawBodyGlow(GraphicsDevice device)
    {
        if (_fx is null || _standing is null) return;
        if (_glow != Vector3.Zero)
        {
            _fx.Parameters["Tint"].SetValue(new Microsoft.Xna.Framework.Vector3(_glow.X, _glow.Y, _glow.Z));
            Pass(device, "Glow", _body, write: false);
        }
        if (Status.Frost > 0f)
        {
            _fx.Parameters["Frost"].SetValue(Status.Frost);
            Pass(device, "Frost", _body, write: false);
        }
        if (Status.BurnAnchor is not { } fire) return;
        _fx.Parameters["Tint"].SetValue(new Microsoft.Xna.Framework.Vector3(_tint.X, _tint.Y, _tint.Z));
        _fx.Parameters["Fire"].SetValue(new Microsoft.Xna.Framework.Vector4(fire.X, fire.Y, Status.Seed, Status.Burn * (1f - .7f * Status.Frost)));
        _fx.Parameters["Soot"].SetValue(Status.Soot);
        _fx.Parameters["FlameReach"].SetValue(RimLight.EmberReach * .75f);
        Pass(device, "Burn", _body, write: false);
        Pass(device, "Flame", _body, write: false);
    }

    /// <summary>3D 방을 그린 직후, 유닛보다 먼저 그린다. 배경 촉수는 깊이를 남겨 그 뒤를 지나는 유닛을 가리고, 왕의 촉수는 바닥 그림자만 먼저 깐다.</summary>
    internal void DrawGrowth(GraphicsDevice device, Matrix world, Int2 target, WorldFrame f, IsoMath iso, RoomMesh? room, RoyalHall? hall)
    {
        if (hall is { Growth: > 0f } corruption && room is not null)
        {
            Spread(f, iso, room, corruption);
            var heart = iso.ToWorld(new((iso.N - 1) * .5f, (iso.N - 1) * .5f));
            if (f.View.Inflate(460).Contains(heart)) Creep(heart, corruption);
        }
        if (_growth.Empty && _roots.Empty && _shade.Empty && _next is null) return;
        Begin(device, world, target, f, iso);
        _fx?.Parameters["Low"].SetValue(1f);
        Pass(device, "Skin", _growth);
        _fx?.Parameters["Low"].SetValue(0f);
        Pass(device, "Skin", _roots, write: false);
        if (_fx is not null) Pass(device, "Skin", _shade, write: false);
    }

    // 벽을 따라 뻗은 가지가 벽면 안팎으로 꿈틀거리고, 기둥은 휘감아 오른다.
    private void Spread(WorldFrame f, IsoMath iso, RoomMesh room, in RoyalHall hall)
    {
        float t = hall.Time, growth = hall.Growth;
        if (f.View.Inflate(252).Contains(hall.Throne))
        {
            // 왕좌 등받이의 양옆으로 뻗는다. 끝이 말렸다가 휘장 쪽으로 다시 풀린다.
            var wall = new Surface(hall.Throne + new Vector2(-7, 7), 47, .5f);
            for (int side = -1; side <= 1; side += 2)
            {
                var arch = Limb(wall, new(side * 34, -102), new(side * 142, -62 + side * 48), new(side * 116, -10 + side * 49), 34, 1.32f, 2 + side);
                var low = Limb(wall, new(side * 49, 65), new(side * 124, -42 + side * 40), new(side * 146, 30 + side * 53), 40, .96f, 5 + side);
                var high = Limb(wall, new(-side * 35, -64), new(side * 65, -36), new(side * 33, -79 + side * 20), 26, .78f, 9 + side);
                Thread(arch.Far, low.Far, side);
                Thread(high.Far, arch.Near, 4 + side);
                var lightFoot = hall.Throne + new Vector2(side * 85 - 7, 51 + side * 42);
                f.ShortLights.Add(new PointLight(lightFoot, 106f, new Rgb(194, 149, 159), growth * .56f, 148f));
            }
            Cluster(wall.Root, wall.Along, Vector3.UnitZ, wall.Out, 11, 3);
        }

        // 양쪽 뒷벽은 횃불 사이, 중앙과 입구에서는 화로 기둥에 붙인다.
        foreach (var tip in room.Torches)
        {
            bool pillar = RoyalHall.IsBrazier(tip);
            if (!pillar && tip.X > 1 && tip.Y > 1) continue;
            bool left = tip.X < tip.Y;
            float along = MathF.Max(tip.X, tip.Y);
            if (!pillar && MathF.Abs(along - 19.5f) < 4) continue;
            float seed = tip.X * 7 + tip.Y * 11;
            var foot = iso.ToWorld(new(tip.X, tip.Y));
            if (!f.View.Inflate(150).Contains(foot)) continue;
            float bend = 13 * MathF.Sin(seed), side = left ? -1 : 1;
            if (pillar)
            {
                var ground = TentacleMesh.FromGround(foot, 0);
                // 앞문 기둥은 0.87칸, 중앙 기둥은 0.72칸 굵기다. 화로 잔은 기둥 위 0.65칸 안에 들어간다.
                bool gate = tip.Z > 2.3f;
                float half = gate ? 20f : 17f, top = (tip.Z - .65f) * CellSize;
                var a = Wrap(ground, half, top, seed, side, .92f, seed);
                var b = Wrap(ground, half, top * .8f, seed + 2.9f, -side, .74f, seed + 2);
                var front = ground + new Vector3(0, half * 1.32f, 40);
                var skirt = new Surface(foot + new Vector2(0, half * .66f), 34, 0);
                var free = Limb(skirt, new(side * 32, -26), new(side * 60, -44), new(side * (40 + bend), 16), 30, .70f, seed + 4);
                Thread(a.Near, free.Near, seed);
                Thread(b.Near, a.Far, seed + 3);
                Cluster(front, Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY, 9, seed);
                // 기둥 속이 아니라 앞면에서 비춘다.
                f.ShortLights.Add(new PointLight(foot + new Vector2(0, 30), 92f, new Rgb(222, 96, 80), growth * .8f, 58f));
            }
            else
            {
                float height = 49 + 18 * MathF.Sin(seed);
                foot += new Vector2(side * 62, 31);
                var wall = new Surface(foot, height, side * .5f);
                Limb(wall, new(side * 32, -30), new(-side * 12, -49), new(side * (25 + bend), -height), 24, .74f, seed);
                var inner = Limb(wall, new(-side * 53, 20), new(side * 19, height + bend), new(-side * 46, height + 6), 30, .80f, seed + 2);
                var outer = Limb(wall, new(side * 30, 12), new(side * 13, height), new(side * (64 - bend), height - 18), 34, .62f, seed + 4);
                Thread(inner.Far, outer.Near, seed);
                Cluster(wall.Root, wall.Along, Vector3.UnitZ, wall.Out, 10 + 3 * MathF.Cos(seed), seed);
                f.ShortLights.Add(new PointLight(foot + new Vector2(-side * 34, 17), 104f, new Rgb(222, 96, 80), growth * .85f, height + 24f));
            }
        }

        // 예전 원화의 화면 좌표로 잡은 곡선을 벽면에 옮기고 벽 바깥으로 부풀린다.
        (Vector3 Near, Vector3 Far) Limb(in Surface wall, Vector2 a, Vector2 b, Vector2 tip, float bulge, float size, float seed)
        {
            Span<Vector3> path = stackalloc Vector3[WallLinks + 1];
            float clench = Clench(t + seed * 1.37f);
            float rest = Writhe(path, wall.Along, wall.Out, wall.Flat(a), wall.Flat(b), wall.Flat(tip), bulge, seed, t, 1.12f, clench, growth);
            path[0] = wall.Root;
            for (int i = 1; i <= WallLinks; i++) path[i] += path[i - 1];
            for (int i = 1; i <= WallLinks; i++)
            {
                float radius = TentacleMesh.Radius(TentacleMesh.Shape.Tentacle, (float)i / WallLinks) * size * growth;
                // 벽과 바닥에 닿으면 파고들지 않고 그 위를 스친다. 사람 키 아래에서는 벽 가까이에 머물러 그 앞에 선 주인공을 가리지 않는다.
                float gap = Vector3.Dot(path[i] - wall.Root, wall.Out), reach = 13f + .17f * Math.Clamp(path[i].Z, 0f, 75f) + .7f * MathF.Max(0f, path[i].Z - 75f);
                path[i] += wall.Out * (Over(reach - Over(reach - gap, 0f), radius * .55f) - gap);
                path[i].Z = Over(path[i].Z, radius * .8f);
            }
            var belly = Vector3.Normalize(wall.Out * .55f - Vector3.UnitZ * .7f + wall.Along * (.3f * MathF.Sign(tip.X)));
            Flesh(_growth, path, belly, 1.5f * MathF.Sin(t * .8f + seed), new(size * growth, rest, seed, 1f), t, clench);
            return (path[13], path[27]);
        }

        // 네모난 기둥을 감고 오르다가 끝은 떨어져 나와 허공을 더듬는다.
        (Vector3 Near, Vector3 Far) Wrap(Vector3 foot, float half, float top, float start, float turn, float size, float seed)
        {
            const float held = .7f;
            Span<Vector3> path = stackalloc Vector3[WallLinks + 1];
            float clock = t * (1.9f + .4f * MathF.Cos(seed)) + seed;
            float clench = Clench(t + seed * 1.37f), rest = 0;
            var step = Vector3.UnitZ;
            int last = (int)(WallLinks * held);
            for (int i = 0; i <= WallLinks; i++)
            {
                float u = (float)i / WallLinks;
                if (i <= last)
                {
                    float v = u / held;
                    // 조였다 풀며 조금씩 미끄러진다. 굽힘은 뿌리에서 끝으로 지나간다.
                    float angle = start + turn * (4.6f * v * growth + .34f * MathF.Sin(clock * .8f - 4.5f * v) + .22f * v * clench);
                    var (sin, cos) = MathF.SinCos(angle);
                    float corner = MathF.Pow(MathF.Pow(cos, 6) + MathF.Pow(sin, 6), -1f / 6f);
                    float radius = TentacleMesh.Radius(TentacleMesh.Shape.Tentacle, u) * size;
                    float loose = (4f + 4f * MathF.Sin(clock * 1.5f - 11f * v)) * (1f - clench) * MathF.Min(1f, v * 4f);
                    float r = half * corner + radius * .75f + loose;
                    float z = 5f + (top - 8f) * (v * growth) + 5.5f * MathF.Sin(clock * 1.2f - 8f * v) * MathF.Min(1f, 2f * v);
                    path[i] = foot + new Vector3((cos - sin) * r * .7071f, (cos + sin) * r * .7071f, z);
                }
                else
                {
                    float c = (u - held) / (1 - held);
                    var away = Vector3.Normalize(new Vector3(path[last].X - foot.X, path[last].Y - foot.Y, 0));
                    var across = Vector3.Cross(Vector3.UnitZ, away) * turn;
                    float yaw = .9f * MathF.Sin(clock * .9f - 2.4f * c) + (2.2f + 1.7f * MathF.Sin(clock * .53f)) * c * c;
                    float pitch = .35f + .75f * MathF.Sin(clock * 1.17f - 3.3f * c + 1f) - .5f * clench;
                    var (sin, cos) = MathF.SinCos(yaw);
                    var aim = (across * cos + away * sin) * MathF.Cos(pitch) + Vector3.UnitZ * MathF.Sin(pitch);
                    step = Vector3.Normalize(Vector3.Lerp(step, aim, .42f));
                    path[i] = path[i - 1] + step * (3.1f * size * growth);
                }
                if (i > 0)
                {
                    float d = Vector3.Distance(path[i], path[i - 1]);
                    rest += d;
                    if (i <= last) step = (path[i] - path[i - 1]) / MathF.Max(d, 1e-3f);
                }
            }
            var inward = Vector3.Normalize(new Vector3(foot.X - path[0].X, foot.Y - path[0].Y, -20));
            Flesh(_growth, path, inward, turn * 1.1f, new(size * growth, rest, seed, 1f), t, clench);
            return (path[14], path[30]);
        }

        void Thread(Vector3 from, Vector3 to, float seed)
        {
            if (growth <= .5f || _fx is null) return;
            float length = Vector3.Distance(from, to);
            float opacity = Math.Clamp((length - 8) / 18, 0, 1) * Math.Clamp((135 - length) / 40, 0, 1) * (growth * 2 - 1);
            if (opacity <= 0) return;
            const int steps = 24;
            Span<Vector3> path = stackalloc Vector3[steps + 1];
            Span<float> widths = stackalloc float[steps + 1], alpha = stackalloc float[steps + 1];
            float sag = length * (.34f + .045f * MathF.Sin(t * 1.6f + seed));
            // 액적은 실이 가장 낮게 처지는 곳으로 모인다. 한쪽이 높아지면 반대쪽으로 밀린다.
            float drop = Math.Clamp(.5f - (to.Z - from.Z) / (8 * sag) + .045f * MathF.Sin(t * 1.1f + seed), .17f, .83f);
            for (int i = 0; i <= steps; i++)
            {
                float u = (float)i / steps, end = 4 * u * (1 - u);
                path[i] = Vector3.Lerp(from, to, u);
                path[i].Z = Over(path[i].Z - sag * end - 2.3f * Lump((u - drop) * 8), 2f);
                widths[i] = 1.12f + 3.1f * MathF.Pow(1 - end, 3) + 1.62f * Lump((u - drop) * 15);
                alpha[i] = opacity;
            }
            _growth.Mucus(path, widths, alpha, drop);
        }

        void Cluster(Vector3 root, Vector3 along, Vector3 up, Vector3 away, float size, float seed)
        {
            const int steps = 12;
            Span<Vector3> path = stackalloc Vector3[steps + 1];
            Span<float> swell = stackalloc float[steps + 1];
            for (int n = 6; n >= 0; n--)
            {
                float angle = seed + n * 2.4f;
                float r = size * growth * (1f - n * .103f) * (1 + .075f * MathF.Sin(2.1f * t + angle));
                var axis = along * MathF.Cos(angle) + up * MathF.Sin(angle);
                var center = root + axis * (size * growth * .62f * MathF.Sqrt(n)) + away * (r * .25f);
                float half = r * (1.35f + .3f * MathF.Sin(angle));
                for (int i = 0; i <= steps; i++)
                {
                    float u = (float)i / steps;
                    // 끝을 촘촘히 나눠 둥글게 닫는다.
                    path[i] = center + axis * (-half * MathF.Cos(MathF.PI * u));
                    swell[i] = 1 + .07f * MathF.Sin(5 * u + angle + t * 1.7f);
                }
                _growth.Tube(path, swell, away, 0, new(r, half * 2, angle, 1f, TentacleMesh.Shape.Bulb));
            }
        }
    }

    /// <summary>한 칸의 길이(3D 공간 px).</summary>
    private const float CellSize = 45.254834f;

    /// <summary>촉수가 붙은 면. 화면에서 가로 1px 마다 바닥선이 <paramref name="slope"/> px 내려간다(북동 벽 .5, 북서 벽 -.5, 기둥 앞면 0).</summary>
    private readonly struct Surface(Vector2 ground, float height, float slope)
    {
        public readonly Vector3 Root = TentacleMesh.FromGround(ground, height);
        public readonly Vector3 Along = Vector3.Normalize(new Vector3(1, 2 * slope, 0));
        public readonly Vector3 Out = Vector3.Normalize(new Vector3(-2 * slope, 1, 0));

        /// <summary>화면 px 간격 → 면을 따라 잰 (가로, 높이).</summary>
        public Vector2 Flat(Vector2 screen) => new(screen.X * MathF.Sqrt(1 + 4 * slope * slope), (slope * screen.X - screen.Y) / Up);
    }
}
