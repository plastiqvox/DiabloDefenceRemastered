using DiabloDefenceRemastered.Core.Sim.Heroes;
using Microsoft.Xna.Framework.Graphics;
using Matrix = Microsoft.Xna.Framework.Matrix;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>등불의 힘이 옮겨붙는 순간과 잔불을 월드 시계로 그린다. 버프 판정은 Lantern이 맡는다.</summary>
internal sealed class LanternAura : IDisposable
{
    private Effect? _shader;
    private Lamp? _source;
    private int _kindles, _start;
    private LampBuffDef? _buff;
    private float _age, _fuel, _heal;
    private static readonly Rgb HealingLight = new(91, 247, 165);
    public float Surge { get; private set; }
    public Rgb Color => _buff?.Color ?? Rgb.White;

    public void Load(GraphicsDevice device, IAppLog log, Texture3D? noise)
    {
        if (noise is null) return;
        try
        {
            _shader = new Effect(device, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Shaders", "LanternAura.mgfxo")));
            _shader.Parameters["NoiseVolume"].SetValue(noise);
            log.Info("LANTERNAURA shader=on");
        }
        catch (Exception e)
        {
            Dispose();
            log.Info($"LANTERNAURA shader=off reason=\"{e.Message}\"");
        }
    }

    public void Clear()
    {
        _buff = null;
        _source = null;
        Surge = _fuel = _heal = 0f;
    }

    public void Update(WorldFrame f, float interpolation)
    {
        var w = f.World;
        if (w.Hero.Dead || Lantern.ActiveBuff(w) is not { } buff || Lantern.LampRules(w) is not { } rules)
        {
            Clear();
            return;
        }
        var lamp = Lantern.HeroLamp(w);
        // 같은 종류의 다른 등불을 켜도 한 번 더 발동한다. 잔불로 넘어갈 때는 시계를 잇는다.
        if (buff != _buff || f.StageTick < _start ||
            (lamp != null && (lamp != _source || lamp.Kindles != _kindles)))
            _start = f.StageTick;
        _buff = buff;
        if (lamp != null)
        {
            _source = lamp;
            _kindles = lamp.Kindles;
        }
        _age = (f.StageTick - _start + interpolation) * World.Dt;
        _fuel = lamp != null ? 1f : Math.Clamp(w.Hero.LampBuffTime / MathF.Max(.01f, rules.Linger), 0f, 1f);
        float rise = Math.Clamp(_age / .18f, 0, 1);
        float fade = Math.Clamp((_age - .34f) / .95f, 0, 1);
        Surge = rise * (1f - fade * fade * (3f - 2f * fade)) * _fuel;

        // 실제로 체력을 돌려받은 점화에만 한 번. 이미 타는 다른 진의 버프를 밟아도 치유는 재생하지 않는다.
        _heal = 0f;
        if (_age < 1.05f && lamp is { LastHeal: > 0f } && lamp == Lantern.HeldLamp(w) && rules.Burn - lamp.Burn < 1.05f)
        {
            var strength = Math.Min(1f, lamp.LastHeal / MathF.Max(1f, w.Hero.MaxHp * .3f));
            _heal = (.78f + .22f * strength) * Math.Clamp((1.05f - _age) / .48f, 0, 1);
            var pulse = MathF.Sin(MathF.Min(1f, _age / .86f) * MathF.PI);
            if (pulse > 0f)
                f.ShortLights.Add(new PointLight(f.HeroDraw, 103f, HealingLight, .52f * pulse * _heal, 12f + 32f * rise));
        }
    }

    public void Draw(SpriteBatch batch, Primitives prim, Matrix world, Int2 size, Texture2D? ground, WorldFrame f)
    {
        if (_buff == null || _fuel <= 0f) return;
        if (_shader is null)
        {
            // 입체 불꽃을 쓸 수 없는 환경에서도 발밑에 버프 색이 남는다.
            batch.Begin(SpriteSortMode.Deferred, BlendState.Additive, SamplerState.LinearClamp, transformMatrix: world);
            batch.Draw(prim.Light, f.HeroDraw.ToXna(), null, Color.ToXna((.5f + .45f * Surge) * _fuel), 0,
                new XnaVector2(Primitives.LightSize * .5f), new XnaVector2(72, 36) / Primitives.LightSize, SpriteEffects.None, 0);
            if (_heal > 0f)
            {
                var lift = MathF.Min(1f, _age / .45f);
                batch.Draw(prim.Light, (f.HeroDraw - new Vector2(0, 42f * lift)).ToXna(), null,
                    HealingLight.ToXna(_heal), 0, new XnaVector2(Primitives.LightSize * .5f),
                    new XnaVector2(40, 62) / Primitives.LightSize, SpriteEffects.None, 0);
            }
            batch.End();
            return;
        }
        var p = _shader.Parameters;
        p["MatrixTransform"].SetValue(world * Matrix.CreateOrthographicOffCenter(0, size.X, size.Y, 0, 0, -1));
        p["Camera"].SetValue(f.Camera.ToXna());
        p["ViewSize"].SetValue(f.World.ViewSize.ToXna());
        p["Foot"].SetValue(f.HeroDraw.ToXna());
        p["Time"].SetValue(_age);
        p["Surge"].SetValue(Surge);
        p["Heal"].SetValue(_heal);
        p["Fuel"].SetValue(_fuel);
        p["Curse"].SetValue(_buff.Curse ? 1f : 0f);
        p["Occlude"].SetValue(ground is null ? 0f : 1f);
        if (ground is not null) p["GroundTexture"].SetValue(ground);
        batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, RasterizerState.CullNone, _shader);
        batch.Draw(prim.Pixel, f.HeroDraw.ToXna(), null, Color.ToXna(1f), 0f,
            new XnaVector2(.5f, .75f), new XnaVector2(116, 144), SpriteEffects.None, 0);
        batch.End();
    }

    public void Dispose()
    {
        _shader?.Dispose();
        _shader = null;
    }
}
