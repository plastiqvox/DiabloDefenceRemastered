// 번개의 심과 번짐(LightningArcs — 썬더 스톰·감전의 줄기, 라이트닝·체인 라이트닝·차지드 볼트의 빛). 그림 없이 줄기 가운데에서의 거리로 밝기를 셈한다.
//  심 띠  = 하얗게 달아오른 가는 심 + 바로 둘레의 짙은 색 막. 힘이 빠지면 심부터 식어 색만 남는다(이온화된 길의 잔광).
//  번짐 띠 = 마디를 무디게 이은 넓은 띠. 심과 따로 그려야 꺾인 자리에 밝은 구슬이 맺히지 않는다.
// 정점: Pos = 화면에 놓인 월드 px + 서 있는 바닥 y / 4096, Color = 색·힘, Shape = (길이 px, 가운데에서 px, 심 반폭, 번짐 반폭 — 0 이면 심 띠).
// 방 벽·기둥은 방 메시 깊이로 가린다(Whirlwind.fx 와 같은 식).
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 MatrixTransform;
float Depth3D, IsoN, IsoH16;

struct VSIn
{
    float3 Pos : POSITION0;
    float4 Color : COLOR0;
    float4 Shape : TEXCOORD0;
};

struct VSOut
{
    float4 Position : SV_POSITION;
    float4 Color : COLOR0;
    float4 Shape : TEXCOORD0;
};

VSOut MainVS(VSIn i)
{
    VSOut o;
    float4 position = float4(i.Pos, 1);
    if (Depth3D > 0.5)
    {
        float ground = position.z * 4096.0;
        float height = (ground - position.y) / 39.1918;
        float dmin = -0.6123724 * (2.0 * IsoN + 2.0) - 3.0;
        float dinv = 1.0 / (0.6123724 * 2.0 + 1.0 - dmin);
        float d = -0.6123724 * (ground - IsoH16) / 16.0 - 0.5 * height;
        d = min(d, -0.6123724 * (position.y - IsoH16) / 16.0 - 0.02);
        position.z = saturate((d - dmin) * dinv);
    }
    o.Position = mul(position, MatrixTransform);
    o.Color = i.Color;
    o.Shape = i.Shape;
    return o;
}

float Hash1(float x) { return frac(sin(x * 12.9898) * 43758.5453); }
float Ripple(float x)
{
    float k = floor(x), f = frac(x);
    return lerp(Hash1(k), Hash1(k + 1.0), f * f * (3.0 - 2.0 * f));
}

float4 MainPS(VSOut i) : COLOR0
{
    float power = i.Color.a;
    float d = abs(i.Shape.y);
    if (i.Shape.w > 0.0)
    {
        // 번짐: 가운데로 갈수록 가파르게 — 고르게 칠하면 형광등이 된다
        float g = saturate(1.0 - d / i.Shape.w);
        g = g * g * (0.30 + 0.70 * g * g) * (0.75 + 0.25 * Ripple(i.Shape.x * 0.045));
        return float4(i.Color.rgb * g * 0.34 * power, 1);
    }
    // 심: 화면 한 점보다 가늘어지면 굵기를 붙들고 밝기를 낮춘다(먼 잔가지가 점선으로 끓지 않게)
    float pixel = max(fwidth(i.Shape.y), 1e-3);
    float core = max(i.Shape.z, 0.55 * pixel);
    float keep = saturate(i.Shape.z / core);
    float pulse = 0.72 + 0.42 * Ripple(i.Shape.x * 0.11);          // 길이를 따라 굵고 밝은 데가 옮겨 다닌다
    float hot = exp(-d * d / (core * core * pulse));
    float sheath = exp(-d / (core * 1.7)) * smoothstep(5.0, 3.0, d / core);
    float heat = smoothstep(0.18, 0.75, power);
    float3 col = lerp(i.Color.rgb, float3(1, 1, 1), 0.92 * heat) * hot * 1.15 + i.Color.rgb * sheath * 0.62;
    return float4(col * power * keep, 1);
}

technique Arc
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL MainPS();
    }
}
