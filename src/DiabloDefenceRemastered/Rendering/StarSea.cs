using Microsoft.Xna.Framework.Graphics;
using XnaVector4 = Microsoft.Xna.Framework.Vector4;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>
/// 섬 아래의 은하수(story.md 5절): 방 메시가 없는 자리에 <c>HdrScene.fx</c> 의 <c>StarDisplay</c> 가 그린다.
/// 별은 제대로 잠든 망자라서 섬 둘레는 성기고, 켜진 별자리 수(<see cref="Lit"/>)만큼 채워진다. 그림은 <c>tools/Room3D/stars.py</c>.
/// </summary>
public sealed class StarSea(Texture2D galaxy, Texture2D signs)
{
    public const string Galaxy = "own/r3d/stars/galaxy.jpg", Signs = "own/r3d/stars/signs.png";
    /// <summary>카메라가 움직일 때 은하와 별자리가 따라 밀리는 몫(섬 = 1).</summary>
    private const float Drift = 0.05f, SignDrift = 0.10f;

    /// <summary>켜진 별자리 수(0~12).</summary>
    public int Lit { get; set; }

    internal void Apply(EffectParameterCollection p, Vector2 camera, Vector2 view, IsoMath iso, float time, float pixel)
    {
        var isle = new Vector2(32f * iso.N, iso.H + 16f + 16f * (iso.N - 1));   // 섬 한가운데
        var off = camera + view * 0.5f - isle;
        var a = off * Drift - view * 0.5f;
        var b = off * SignDrift - view * 0.5f;
        var c = off - view * 0.5f;
        p["StarGalaxy"].SetValue(galaxy);
        p["StarSigns"].SetValue(signs);
        p["StarAt"].SetValue(new XnaVector4(a.X, a.Y, b.X, b.Y));
        p["StarIsle"].SetValue(new XnaVector2(c.X, c.Y));
        p["StarTime"].SetValue(time);
        p["StarLit"].SetValue((float)Lit);
        p["StarPixel"].SetValue(pixel);
    }
}
