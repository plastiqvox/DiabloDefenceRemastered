// 법선 버퍼 쓰기 (2026-11-22 3D 배경 A — 법선 빛). 바닥 y 버퍼와 같은 차례로 그린다.
//  Write: 구운 법선 그림(premultiplied)의 불투명 픽셀에 법선(RGB = n × 0.5 + 0.5, 화면 오른쪽·화면 아래(바닥)·위)과 A = 1 을 쓴다.
//  Erase: 법선 없는 그림(유닛·원작 그림)의 불투명 픽셀을 0 으로 — 빛은 그 픽셀에서 법선을 쓰지 않는다(예전 그대로).
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 MatrixTransform;

texture SpriteTexture;
sampler2D SpriteSampler = sampler_state
{
    Texture = <SpriteTexture>;
    MinFilter = Point; MagFilter = Point; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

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

float4 WritePS(VSOut input) : COLOR0
{
    float4 t = tex2D(SpriteSampler, input.Tex);
    clip(t.a - 0.5);
    return float4(t.rgb / t.a, 1);
}

float4 ErasePS(VSOut input) : COLOR0
{
    float a = tex2D(SpriteSampler, input.Tex).a;
    clip(a - 0.5);
    return float4(0, 0, 0, 0);
}

technique Write
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL WritePS();
    }
};

technique Erase
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL ErasePS();
    }
};
