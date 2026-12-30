using DiabloDefenceRemastered.Core.Art;
using Microsoft.Xna.Framework.Graphics;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>주인공과 쓰러진 보스 둘레의 <see cref="Clearing"/>을 셰이더에 넘긴다.</summary>
internal readonly record struct ClearingShade(Clearing Hero, Clearing Fallen)
{
    public void Apply(EffectParameterCollection p)
    {
        p["ClearHero"]?.SetValue(Pack(Hero));
        p["ClearFallen"]?.SetValue(Pack(Fallen));
        p["ClearAmount"]?.SetValue(new XnaVector2(Hero.Amount, Fallen.Amount));
    }

    private static XnaVector4 Pack(Clearing c) => c.Reach.X <= 0f || c.Reach.Y <= 0f ? default : new(c.Center.X, c.Center.Y, 1f / c.Reach.X, 1f / c.Reach.Y);
}
