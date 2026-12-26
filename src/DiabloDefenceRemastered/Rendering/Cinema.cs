using DiabloDefenceRemastered.Loading;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Matrix = Microsoft.Xna.Framework.Matrix;
using Rectangle = Microsoft.Xna.Framework.Rectangle;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;
using static DiabloDefenceRemastered.Rendering.AwakeningFilm;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>숲길의 여는 그림. 배경, 주인공, 날리는 잎을 따로 그린 뒤 한 번만 색과 화면비를 맞춘다.</summary>
internal sealed class Cinema : IDisposable
{
    private const int W = 960, H = 540;
    private const float GripBlend = .46f;
    private readonly TextureStore _art;
    private readonly Effect _fx;
    private readonly VertexPositionTexture[] _cloth = Cloth();
    private readonly VertexPositionTexture[] _leaves = new VertexPositionTexture[9 * 12];
    private RenderTarget2D? _scene, _outgoing;
    private float _cut = -1f;

    private Cinema(GraphicsDevice device, string root)
    {
        _fx = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "Cinema.mgfxo")));
        _art = new TextureStore(device, root);
    }

    internal static Cinema? TryLoad(GraphicsDevice device, string root, IAppLog log)
    {
        Cinema? film = null;
        try
        {
            film = new Cinema(device, root);
            string[] layers = ["grain", "moon", "moon_clouds", "moon_trees", "grip", "climb", "heap", "rising", "awakening", "staff", "distant_gate", "back"];
            foreach (var name in layers) film._art.Prefetch(PathOf(name));
            foreach (var name in layers)
                if (film._art.Load(PathOf(name)) is null) throw new FileNotFoundException(PathOf(name));
            return film;
        }
        catch (Exception e)
        {
            film?.Dispose();
            log.Warn($"CINEMA off reason=\"{e.GetBaseException().Message}\"");
            return null;
        }
    }

    private static string PathOf(string name) => $"own/cutscene/{name}.png";
    private Texture2D Layer(string name) => _art.Peek(PathOf(name))!;

    internal void Draw(SpriteBatch batch, Texture2D pixel, RenderTarget2D world, float t)
    {
        var device = batch.GraphicsDevice;
        float cut = t < Grip ? 0 : t < Climb ? Grip : t < Rise ? Climb : t < Gate ? Rise : Gate;
        if (_scene is null || _scene.Width != world.Width || _scene.Height != world.Height)
        {
            _scene?.Dispose();
            _outgoing?.Dispose();
            _outgoing = null;
            _scene = new RenderTarget2D(device, world.Width, world.Height);
        }
        else if (cut != _cut)
        {
            // 전환할 때만 직전 그림을 보존한다. 고개와 손의 원화끼리는 겹치지 않는다.
            _outgoing ??= new RenderTarget2D(device, world.Width, world.Height);
            (_scene, _outgoing) = (_outgoing, _scene);
        }
        _cut = cut;
        var camera = Camera(t);
        var frame = Framing(t, camera);
        _fx.Parameters["MatrixTransform"].SetValue(Matrix.CreateOrthographicOffCenter(0, W, H, 0, 0, -1));
        _fx.Parameters["Time"].SetValue(t);
        _fx.Parameters["Light"].SetValue(Light(t));
        _fx.Parameters["StageTime"].SetValue(new XnaVector4(t - Open, t - Grip, t - Summon, t - Lift));
        _fx.Parameters["CutTime"].SetValue(new XnaVector2(Ease(Climb, Rise, t), t - Gate));
        _fx.Parameters["Camera"].SetValue(camera);
        _fx.Parameters["Frame"].SetValue(frame);
        // 손을 짚는 장면과 겹치는 동안에도 하늘의 바람이 멎지 않게 한다.
        if (t >= Grip && t < Grip + GripBlend && _outgoing is not null)
        {
            device.SetRenderTarget(_outgoing);
            Sky(batch, t - Open);
        }
        device.SetRenderTarget(_scene);
        if (t < Grip)
        {
            if (t > Open) Sky(batch, t - Open);
            Plate(batch, "Inside", Layer("grain"), t > Open ? BlendState.AlphaBlend : BlendState.Opaque);
        }
        else if (t < Climb) Plate(batch, "Brace", Layer("grip"));
        else if (t < Rise) Plate(batch, "Clamber", Layer("climb"));
        else if (t < Gate) Plate(batch, "Clearing", Layer("heap"));
        else Plate(batch, "Road", Layer("distant_gate"));

        if (t >= Rise) Figure(device, t);
        Dust(batch, pixel, t, frame);
        device.SetRenderTarget(world);
        float blend = Ease(cut, cut + (cut == Gate ? .65f : cut == Grip ? GripBlend : .32f), t);
        _fx.Parameters["Blend"].SetValue(_outgoing is null ? 1f : blend);
        _fx.Parameters["Previous"].SetValue(_outgoing ?? _scene);
        Plate(batch, "Print", _scene);
    }

    private void Plate(SpriteBatch batch, string name, Texture2D image, BlendState? blend = null)
    {
        _fx.CurrentTechnique = _fx.Techniques[name];
        _fx.Parameters["Source"].SetValue(image);
        batch.Begin(SpriteSortMode.Immediate, blend ?? BlendState.Opaque, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, _fx);
        batch.Draw(image, new Rectangle(0, 0, W, H), Color.White);
        batch.End();
    }

    // 관 안에서 위를 본다. 잎맥에서 접힌 양쪽 면을 돌리고 눈까지 남은 거리로 투영한다.
    private void Sky(SpriteBatch batch, float age)
    {
        var moon = Layer("moon");
        _fx.Parameters["CloudLayer"].SetValue(Layer("moon_clouds"));
        _fx.Parameters["TreeLayer"].SetValue(Layer("moon_trees"));
        Plate(batch, "Canopy", moon);
        const float focal = 700;
        float t = age - 2f;
        int n = 0;
        void Leaf(float x, float y, float depth, float phase, float size)
        {
            float flutter = phase + t * (2.7f + .5f * MathF.Cos(phase));
            float drift = 112 * t + 27 * MathF.Sin(flutter);
            var center = new Vector3((x - W / 2) * depth + drift, (y - H / 2) * depth + 39 * t + 23 * MathF.Cos(flutter),
                focal * (depth - .22f * t));
            var turn = Matrix4x4.CreateFromYawPitchRoll(.69f * MathF.Sin(flutter), flutter * 1.22f, phase + .61f * t);
            var spine = Vector3.TransformNormal(Vector3.UnitX, turn);
            var wing = Vector3.TransformNormal(Vector3.UnitY, turn);
            var fold = Vector3.Cross(spine, wing);
            VertexPositionTexture Point(int u, int v)
            {
                var p = center + size * (u * spine + v * .38f * wing + Math.Abs(v) * .17f * fold);
                var screen = new XnaVector3(W / 2 + p.X * focal / p.Z, H / 2 + p.Y * focal / p.Z, .54f + .46f * Math.Abs(fold.Z));
                // 큰 잎과 작은 잎의 잎맥을 각각 접힌 선에 맞춘다.
                var uv = depth > 1.5f
                    ? new XnaVector2(375 + 46 * u + 15 * v, 381 - 36 * u + 19 * v)
                    : new XnaVector2(165 + 91 * u - 33 * v, 746 + 88 * u + 34 * v);
                return new(screen, new XnaVector2(uv.X / moon.Width, uv.Y / moon.Height));
            }
            for (int v = -1; v <= 0; v++)
            {
                var a = Point(-1, v); var b = Point(1, v);
                var c = Point(-1, v + 1); var d = Point(1, v + 1);
                _leaves[n++] = a; _leaves[n++] = b; _leaves[n++] = c;
                _leaves[n++] = c; _leaves[n++] = b; _leaves[n++] = d;
            }
        }
        Leaf(765, 174, 2.9f, .7f, 26);
        Leaf(452, 380, 2.6f, 2.3f, 25);
        Leaf(278, 104, 2.4f, 4.6f, 19);
        Leaf(855, 356, 2.1f, 3.8f, 33);
        Leaf(486, 215, 1.7f, 5.1f, 27);
        Leaf(306, 420, 1.4f, 3.1f, 27);
        Leaf(700, 90, 1.1f, 1.2f, 30);
        Leaf(182, 237, .85f, 2.7f, 37);
        Leaf(676, 390, .76f, 6.1f, 39);
        var device = batch.GraphicsDevice;
        device.BlendState = BlendState.AlphaBlend;
        _fx.CurrentTechnique = _fx.Techniques["Falling"];
        foreach (var pass in _fx.CurrentTechnique.Passes)
        {
            pass.Apply();
            device.DrawUserPrimitives(PrimitiveType.TriangleList, _leaves, 0, n / 3);
        }
    }

    // 어깨 아래로 늘어지는 깃은 꼭짓점마다 바람이 닿는 시각이 다르다. 머리, 장갑, 발은 고정한다.
    private static VertexPositionTexture[] Cloth()
    {
        const int cols = 36, rows = 48;
        var mesh = new VertexPositionTexture[cols * rows * 6];
        int n = 0;
        for (int y = 0; y < rows; y++)
            for (int x = 0; x < cols; x++)
            {
                VertexPositionTexture V(int i, int j) => new(XnaVector3.Zero, new XnaVector2((x + i) / (float)cols, (y + j) / (float)rows));
                mesh[n++] = V(0, 0); mesh[n++] = V(1, 0); mesh[n++] = V(1, 1);
                mesh[n++] = V(0, 0); mesh[n++] = V(1, 1); mesh[n++] = V(0, 1);
            }
        return mesh;
    }

    // 한 카메라의 중심과 시야 폭으로 바닥과 발, 조명, 손의 화면 좌표를 함께 정한다.
    private static XnaVector3 Camera(float t)
    {
        if (t >= Gate)
        {
            float pan = Ease(Gate, Fade, t);
            return new(.495f + .043f * pan, .495f - .019f * pan, .98f - .086f * pan);
        }
        float s = Ease(Rise + 1f, Turn + 1.2f, t);
        return new(.5f - .023f * s, .49f - .107f * s, .98f - .305f * s);
    }

    private static XnaVector3 Framing(float t, XnaVector3 camera)
    {
        var mark = t >= Gate ? new XnaVector3(258, 116, 570) : new XnaVector3(482, 78, 395);
        return new(W * .5f + (mark.X - camera.X * W) / camera.Z,
            H * .5f + (mark.Y - camera.Y * H) / camera.Z, mark.Z / camera.Z);
    }

    private void Figure(GraphicsDevice device, float t)
    {
        bool rear = t >= Gate;
        int pose = Stand(t);
        _fx.Parameters["Rear"].SetValue(rear ? 1f : 0f);
        _fx.Parameters["Body"].SetValue(Layer(rear ? "back" : "rising"));
        _fx.Parameters["Poses"].SetValue(Layer("awakening"));
        _fx.Parameters["Wand"].SetValue(Layer("staff"));
        int head = Head(t), hand = Glove(t);
        // rising.png는 양발의 중점과 양옆 빈틈, awakening.png는 목과 자루를 기준으로 맞춘다.
        _fx.Parameters["Anchors"].SetValue(pose switch
        {
            0 => new XnaVector4(261, 0, 500, 785),
            1 => new XnaVector4(701, 500, 949, 785),
            2 => new XnaVector4(1152, 949, 1410, 785),
            _ => new XnaVector4(head % 4 * 313.5f + 157, head / 4 * 313.5f + 290,
                hand switch { 0 => 174, 1 => 485, 2 => 797, _ => 1110 }, hand < 0 ? -500 : 1093),
        });
        _fx.CurrentTechnique = _fx.Techniques[rear ? "Away" : pose < 3 ? "Rising" : "Front"];
        device.BlendState = BlendState.AlphaBlend;
        device.RasterizerState = RasterizerState.CullNone;
        device.DepthStencilState = DepthStencilState.None;
        foreach (var pass in _fx.CurrentTechnique.Passes)
        {
            pass.Apply();
            device.DrawUserPrimitives(PrimitiveType.TriangleList, _cloth, 0, _cloth.Length / 3);
        }
    }

    private void Dust(SpriteBatch batch, Texture2D pixel, float t, XnaVector3 frame)
    {
        _fx.CurrentTechnique = _fx.Techniques["Speck"];
        batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, _fx);
        void Draw(float x, float y, float size, float turn, Color color, float alpha, float squash = 1f)
        {
            if (alpha <= 0f) return;
            batch.Draw(pixel, new XnaVector2(x, y), null, color * alpha, turn, new XnaVector2(.5f),
                new XnaVector2(size, size * squash), SpriteEffects.None, 0f);
        }
        // 입자마다 같은 궤도를 유지하되 위치와 속도가 일정 간격으로 줄지어 보이지 않게 섞는다.
        static float R(int i)
        {
            uint n = unchecked((uint)i * 0x9e3779b9u);
            n = unchecked((n ^ (n >> 16)) * 0x85ebca6bu);
            return (n >> 8) / 16777216f;
        }
        if (t >= Summon && t < Summon + 2.8f)
        {
            float scale = frame.Z / 1536, age = t - Summon;
            // 손가락이 닫힐 때는 자루 위아래로 빛이 빠져나간다.
            for (int i = 1; i <= 26; i++)
            {
                float v = R(i), u = R(i * 13), a = age - .28f * u;
                float close = Ease(0, .79f, a), scatter = Ease(.78f, 2.34f, a);
                float angle = v * 6.28f + a * (3 + u * 4), radius = (1 - close) * (140 + u * 145) + 42 + scatter * 50;
                float x = -328 + radius * MathF.Cos(angle);
                float travel = 138 * Ease(.72f, 1.14f, a) + v * scatter * (i % 2 == 0 ? 830 : 135);
                float y = 345 + radius * MathF.Sin(angle) + (i % 2 == 0 ? travel : -travel);
                float shine = Ease(.02f, .32f, a) * (1 - Ease(1.57f, 2.33f, a));
                Draw(frame.X + x * scale, frame.Y + y * scale, 1 + 3 * u, angle, new Color(212, 174, 255), shine, .5f);
            }
        }
        // 손톱자국과 널 사이에서 부스러기가 떨어진다. 밖에서는 찬 바람을 타고 마른 잎이 굴러간다.
        for (int i = 1; i <= 100; i++)
        {
            float u = R(i), v = R(i * 17), z = R(i * 71);
            if (t < Grip)
            {
                float age = t - (1.35f + .75f * (i % 3)) - .14f * v;
                if (age is >= 0 and <= .95f)
                    Draw(170 + 650 * u + 55 * age * (v - .5f), 72 + 210 * z + 550 * age * age, (1 + 4 * z) * (1 + age),
                        7 * u + 3 * age, new Color(212, 179, 147), .66f * (1 - age), .6f);
            }
            else
            {
                float age = t - Grip - .15f * v;
                if (age > 0 && age < 1.2f)
                    Draw(292 + 310 * u + (v - .5f) * 440 * age, 308 - (140 + 320 * z) * age + 660 * age * age,
                        3 + 9 * u, age * 8 + i, new Color(148, 104, 63), .83f * (1 - Ease(.2f, .87f, age)), .52f);
            }
            if (t < Grip) continue;
            float drift = t * (.035f + .09f * z);
            float x = (u + drift) % 1f * 1080 - 60, y = (v + drift * .68f) % 1f * 620 - 40;
            if (i % 9 == 0)
                Draw(x + 27 * MathF.Sin(i + t * 1.3f), y + 42 * MathF.Cos(t * 1.6f + v * 8), 11 + 22 * z, i + t * 1.8f,
                    new Color(82, 51, 32), .86f, .13f + .4f * MathF.Abs(MathF.Sin(i + t * 2.6f)));
            else Draw(x, y + 9 * MathF.Cos(t + i), 1 + 3 * z, i, new Color(225, 229, 238), .20f + .18f * MathF.Sin(3 * t + i));
        }
        batch.End();
    }

    public void Dispose()
    {
        _scene?.Dispose();
        _outgoing?.Dispose();
        _fx.Dispose();
        _art.Dispose();
    }
}
