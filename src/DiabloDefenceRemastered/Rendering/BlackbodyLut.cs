using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Graphics.PackedVector;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;

namespace DiabloDefenceRemastered.Rendering;

/// <summary>Planck 분광 분포를 CIE 1931 XYZ로 적분한 선형 RGB 색온도 표. 셰이더는 표만 조회한다.</summary>
internal static class BlackbodyLut
{
    public const float MinKelvin = 1000f, MaxKelvin = 7500f;
    public static Texture2D Create(GraphicsDevice device)
    {
        const int count = 256;
        var values = new HalfVector4[count];
        for (var i = 0; i < count; i++)
        {
            var rgb = Color(MinKelvin + (MaxKelvin - MinKelvin) * i / (count - 1));
            values[i] = new HalfVector4(rgb.X, rgb.Y, rgb.Z, 1f);
        }
        var texture = new Texture2D(device, count, 1, false, SurfaceFormat.HalfVector4);
        texture.SetData(values);
        return texture;
    }

    // CIE 곡선 근사 계수: Wyman·Sloan·Shirley, JCGT 2013, 식 4와 표 1.
    // https://jcgt.org/published/0002/02/01/
    internal static XnaVector3 Color(float kelvin)
    {
        double x = 0, y = 0, z = 0;
        for (var wavelength = 380; wavelength <= 780; wavelength += 5)
        {
            var micrometers = wavelength * 0.001;
            var radiance = 1.0 / (Math.Pow(micrometers, 5) * (Math.Exp(14387.76877 / (micrometers * kelvin)) - 1.0));
            x += radiance * (0.362 * Gaussian(wavelength, 442, 0.0624, 0.0374)
                + 1.056 * Gaussian(wavelength, 599.8, 0.0264, 0.0323) - 0.065 * Gaussian(wavelength, 501.1, 0.0490, 0.0382));
            y += radiance * (0.821 * Gaussian(wavelength, 568.8, 0.0213, 0.0247) + 0.286 * Gaussian(wavelength, 530.9, 0.0613, 0.0322));
            z += radiance * (1.217 * Gaussian(wavelength, 437, 0.0845, 0.0278) + 0.681 * Gaussian(wavelength, 459, 0.0385, 0.0725));
        }
        var rgb = XnaVector3.Max(XnaVector3.Zero, new XnaVector3(
            (float)(3.2406 * x - 1.5372 * y - 0.4986 * z),
            (float)(-0.9689 * x + 1.8758 * y + 0.0415 * z),
            (float)(0.0557 * x - 0.2040 * y + 1.0570 * z)));
        return rgb / Math.Max(1e-20f, Math.Max(rgb.X, Math.Max(rgb.Y, rgb.Z)));
    }

    private static double Gaussian(double wavelength, double center, double left, double right)
    {
        var t = (wavelength - center) * (wavelength < center ? left : right);
        return Math.Exp(-0.5 * t * t);
    }
}
