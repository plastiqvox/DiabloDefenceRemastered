using DiabloDefenceRemastered.Core.Art;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Rectangle = Microsoft.Xna.Framework.Rectangle;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>불정령 원화와 소환 지점에서 뻗는 불길을 빛 곱셈 뒤에 함께 그린다.</summary>
internal sealed class HydraArt
{
    private readonly record struct Spirit(Vector2 Root, Vector2 Foot, Texture2D Texture, RectI Src, RectF Dest, Color Heat);
    private readonly List<Spirit> _spirits = new(3);

    public void Clear() => _spirits.Clear();

    public void Add(WorldFrame f, Hazard head, Vector2 foot, float age, float sinceShot, Texture2D texture, RectI src, RectF dest)
    {
        var life = HydraPose.Visibility(age, head.TimeLeft);
        if (life <= 0f) return;
        var root = foot;
        if ((uint)head.WeaponSlot < WeaponSlots.SlotCount)
        {
            ref var slot = ref f.World.Hero.Weapons[head.WeaponSlot];
            if (slot.Def?.Effect?.Effect.Id == HydraPose.EffectId && slot.Pattern.Active)
                root = slot.Pattern.Pos;
        }
        var seed = StableHash.ToUnit(StableHash.Of(head.Id.Key, (uint)head.SpawnTick));
        var flash = HydraPose.Flash(sinceShot);
        _spirits.Add(new Spirit(root, foot, texture, src, dest, new Color(seed, flash, 0f, life)));

        var mouth = HydraPose.Mouth(head.Facing);
        var flicker = 0.48f + 0.07f * MathF.Sin(seed * MathF.Tau + age * 7f);
        f.ShortLights.Add(new PointLight(foot, 72f, new Rgb(255, 79, 16), flicker * life, 16f));
        f.ShortLights.Add(new PointLight(foot + new Vector2(mouth.X, 0f), 86f, new Rgb(255, 129, 40),
            life * (0.32f + 0.8f * flash), -mouth.Y / HydraPose.Projection));
    }

    public void Draw(SpriteBatch batch, Texture2D pixel, Effect effect, DepthStencilState? depth)
    {
        if (_spirits.Count == 0) return;
        _spirits.Sort(static (a, b) => a.Foot.Y.CompareTo(b.Foot.Y));
        var span = effect.Parameters["SpiritSpan"];
        var footY = effect.Parameters["FootY"];
        batch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.LinearClamp, depth, RasterizerState.CullNone, effect);
        effect.CurrentTechnique = effect.Techniques["HydraRoot"];
        foreach (var s in _spirits)
        {
            var min = Vector2.Min(s.Root, s.Foot);
            var max = Vector2.Max(s.Root, s.Foot);
            span.SetValue(new Microsoft.Xna.Framework.Vector4(s.Root.X, s.Root.Y, s.Foot.X, s.Foot.Y));
            BatchX.Blit(batch, pixel, new RectF(min.X - 20f, min.Y - 30f, max.X + 20f, max.Y + 12f),
                pixel.Bounds, s.Heat, Math.Clamp(max.Y / 4096f, 0f, 1f));
        }
        effect.CurrentTechnique = effect.Techniques["Hydra"];
        foreach (var s in _spirits)
        {
            footY.SetValue(s.Foot.Y);
            BatchX.Blit(batch, s.Texture, s.Dest, new Rectangle(s.Src.X0, s.Src.Y0, s.Src.Width, s.Src.Height),
                s.Heat, Math.Clamp(s.Foot.Y / 4096f, 0f, 1f));
        }
        batch.End();
    }
}
