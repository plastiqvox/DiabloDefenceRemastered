// 위로 흐르는 난류를 깊이별로 합성한다. 연료가 줄면 밑동은 고정하고 불길 전체가 작아진다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 MatrixTransform;
float Time;
float Fuel;
float Opacity;
float3 Tint;
float Floating;
float Curse;

struct VSOut
{
    float4 Position : SV_POSITION;
    float4 Color : COLOR0;
    float2 Tex : TEXCOORD0;
};

VSOut MainVS(float4 position : POSITION0, float4 color : COLOR0, float2 tex : TEXCOORD0)
{
    VSOut o;
    o.Position = mul(position, MatrixTransform);
    o.Color = color;
    o.Tex = tex;
    return o;
}

float Hash(float2 p)
{
    p = frac(p * float2(0.1031, 0.1030));
    p += dot(p, p.yx + 33.33);
    return frac((p.x + p.y) * p.x);
}

float Noise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x),
                lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
}

float Fbm(float2 p)
{
    float n = Noise(p) * 0.57;
    p = float2(p.x * 1.62 - p.y * 1.17, p.x * 1.17 + p.y * 1.62) + 7.3;
    n += Noise(p) * 0.29;
    p = float2(p.x * 1.62 - p.y * 1.17, p.x * 1.17 + p.y * 1.62) + 3.7;
    return n + Noise(p) * 0.14;
}

float4 MainPS(VSOut input) : COLOR0
{
    float2 uv = input.Tex;
    float time = Time;
    float fuel = saturate(Fuel);
    float height = max(0.003, pow(fuel, 0.6));
    float width = 0.12 + 0.88 * pow(fuel, 0.45);
    float x = (uv.x - 0.5) / (0.48 * width);
    float y = (0.9 - uv.y) / (0.76 * height);
    float luminance = dot(Tint, float3(0.2126, 0.7152, 0.0722));
    float3 accent = lerp(luminance.xxx, Tint, 0.94);
    accent /= max(0.45, max(accent.r, max(accent.g, accent.b)));
    float3 rgb = 0;
    float opacity = 0;

    if (fuel > 0.0001 && y > -0.04 && y < 1.32)
    {
        float taper = 0.82 * pow(saturate(1.0 - y * 0.78), 0.72);
        float base = smoothstep(-0.04, 0.08 + Floating * 0.08, y);
        float tip = 1.0 - smoothstep(0.76, 1.28, y);
        float bend = sin(y * 7.0 - time * 2.1) * 0.23 * y;
        float curl = Fbm(float2(x * 1.9, y * 2.3 - time * 1.7)) - 0.5;
        float wick = x + bend + curl * (0.26 + 0.53 * y);
        [loop]
        for (int layer = 0; layer < 6; layer++)
        {
            float z = (layer + 0.5) / 3.0 - 1.0;
            float n = Fbm(float2(x * 2.6 + z * 1.8, y * 4.1 - time * 2.6));
            float radius = length(float2(wick + (n - 0.5) * 0.31 * y, z * 0.78));
            float forks = abs(sin(wick * 6.5 + curl * 4.0 - y * 2.1));
            float density = max(0.0, taper - radius + (n - 0.53) * (0.65 + y * 0.46) - forks * y * 0.24);
            density *= base * tip;
            density *= lerp(1.0, 0.62 + 0.38 * Noise(float2(y * 9.0 - time * 3.0, x * 4.0)), Curse);
            float heat = saturate(density * 2.35 + (1.0 - y) * 0.10);
            float3 edge = accent * float3(0.36, 0.25, 0.22);
            float3 body = accent * 0.94;
            float3 emission = lerp(edge, body, smoothstep(0.04, 0.48, heat));
            float3 core = lerp(float3(1.0, 0.91, 0.64), float3(1, 0.68, 0.91), Curse);
            emission = lerp(emission, core, smoothstep(0.6, 1.0, heat) * 0.92);
            float a = 1.0 - exp(-density * 1.6);
            rgb += (1.0 - opacity) * emission * a;
            opacity += (1.0 - opacity) * a;
        }
    }

    // 위로 흩어지는 옅은 그을음. 불길 뒤에서 합성해 밝은 불 속을 회색으로 덮지 않는다.
    if (fuel > 0.0001)
    {
        float sy = (0.9 - uv.y) / (0.12 + height * 0.78);
        float sx = (uv.x - 0.5 + sin(sy * 5.0 - time * 0.7) * 0.025 * sy) / (0.12 + sy * 0.05);
        float sn = Fbm(float2(sx * 2.1, sy * 4.0 - time * 0.8));
        float smokeA = smoothstep(0.4, 0.72, sn) * exp(-sx * sx * 2.0) * lerp(0.12, 0.55, Curse);
        smokeA *= smoothstep(0.2, 0.6, sy) * (1.0 - smoothstep(0.82, 1.08, sy));
        smokeA *= smoothstep(0.0, 0.04, uv.y) * saturate(fuel * 10.0);
        float3 smokeColor = lerp(float3(0.14, 0.125, 0.11), float3(0.018, 0.012, 0.022), Curse);
        rgb += (1.0 - opacity) * smokeColor * smokeA;
        opacity += (1.0 - opacity) * smokeA;
    }

    // 숯 위에 남는 낮은 빛. 0%에서는 밝은 불도 남기지 않는다.
    float coal = exp(-pow((uv.x - 0.5) / 0.17, 2.0) - pow((uv.y - 0.891) / 0.018, 2.0));
    float coalA = coal * saturate(fuel * 18.0) * (0.5 + 0.12 * sin(time * 4.1));
    coalA *= 1.0 - Floating;
    rgb += (1.0 - opacity) * float3(0.5, 0.12, 0.025) * coalA;
    opacity += (1.0 - opacity) * coalA;

    // 색상 검수 화면의 쇠 받침. 실전 HUD에서는 성물함 안에 불길만 그린다.
    float bowlY = (uv.y - 0.905) / 0.065;
    float bowlW = lerp(0.32, 0.23, saturate(bowlY));
    float bowl = (1.0 - smoothstep(bowlW - 0.009, bowlW + 0.009, abs(uv.x - 0.5))) *
                 smoothstep(-0.03, 0.02, bowlY) * (1.0 - smoothstep(0.91, 1.0, bowlY));
    bowl *= 1.0 - Floating;
    float lip = exp(-pow(bowlY * 12.0, 2.0));
    float rough = Noise(uv * float2(96, 48));
    float metal = 0.045 + rough * 0.035 + lip * 0.13;
    float3 iron = metal * float3(1.0, 0.86, 0.7) + accent * lip * fuel * 0.07;
    rgb = rgb * (1.0 - bowl) + iron * bowl;
    opacity = opacity * (1.0 - bowl) + bowl;
    return float4(rgb, opacity) * Opacity * input.Color;
}

technique Sprite
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL MainPS();
    }
};
