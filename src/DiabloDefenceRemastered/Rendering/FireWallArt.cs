using DiabloDefenceRemastered.Core.Art;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>벽 한 줄에 입체 화염 한 개. 불이 닿는 두 끝은 피해 장판의 실제 중심에서 읽는다.</summary>
public sealed class FireWallArt
{
    private readonly List<FireWallSpan> _walls = [];

    public void Prepare(WorldFrame frame, float interpolation, SpriteBatch batch, Texture2D pixel, bool volume)
    {
        FireWallSpan.Collect(frame.World.Hazards.Items, frame.StageTick, interpolation, _walls);
        var time = (frame.StageTick + interpolation) * World.Dt;
        foreach (var wall in _walls)
        {
            var delta = wall.End - wall.Start;
            var length = delta.Length();
            if (!volume)
            {
                // 셰이더를 읽지 못해도 위험 구간은 바닥에 표시한다.
                var edge = (length > 0f ? delta / length : Vector2.UnitX) * wall.Radius;
                BatchX.Line(batch, pixel, wall.Start - edge, wall.End + edge, wall.Radius * 0.9f,
                    new Rgb(255, 106, 29).ToXna(0.75f * wall.Fade));
            }
            if (wall.Light is not { } light) continue;
            // 등각 바닥에서 같은 간격이 되도록 빛을 겹친다. 간격이 좁아져도 총 밝기는 길이에 비례한다.
            var span = new Vector2(delta.X, delta.Y * 2f).Length() / wall.Radius;
            var count = Math.Clamp(1 + (int)MathF.Ceiling(span / 1.65f), 1, 16);
            var gain = wall.Fade * light.Intensity * (1f + span * 0.53f) / count;
            for (var i = 0; i < count; i++)
            {
                var u = count == 1 ? 0.5f : i / (count - 1f);
                var phase = wall.Seed * MathF.Tau + u * span;
                var heat = 0.88f + 0.08f * MathF.Sin(phase + time * 7f) + 0.04f * MathF.Sin(phase * 2.3f - time * 13f);
                var source = new PointLight(wall.Start + delta * u, wall.Radius * light.RadiusMul,
                    light.Color, gain * heat, wall.Radius * (0.18f + 0.6f * wall.Rise * heat));
                frame.ShortLights.Add(source);
                frame.HeatLights.Add(source);
            }
        }
    }

    public void Draw(SpriteBatch batch, Texture2D pixel, Effect effect)
    {
        if (_walls.Count == 0) return;
        effect.CurrentTechnique = effect.Techniques["FireWall"];
        batch.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone, effect);
        foreach (var wall in _walls)
        {
            var r = wall.Radius;
            var min = Vector2.Min(wall.Start, wall.End) - new Vector2(1.5f, 3.8f) * r;
            var max = Vector2.Max(wall.Start, wall.End) + new Vector2(1.5f, 0.85f) * r;
            var axis = (wall.End - wall.Start) / r;
            axis.Y *= 2f;
            var length = axis.Length();
            effect.Parameters["WallStart"].SetValue(wall.Start.ToXna());
            effect.Parameters["WallAxis"].SetValue((length > 0f ? axis / length : Vector2.UnitX).ToXna());
            effect.Parameters["WallSize"].SetValue(new XnaVector2(length, r));
            batch.Draw(pixel, min.ToXna(), null, new Color(wall.Seed, wall.Rise, 0f, wall.Fade),
                0f, XnaVector2.Zero, new XnaVector2((max.X - min.X) / pixel.Width, (max.Y - min.Y) / pixel.Height), SpriteEffects.None, 0f);
        }
        batch.End();
    }
}
