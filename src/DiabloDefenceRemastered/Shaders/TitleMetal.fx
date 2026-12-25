// 글꼴의 알파를 그대로 쓰고 대문자 두 줄 안에 낡은 황동과 모서리 빛을 입힌다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 MatrixTransform;
float4 Bands;
float Scale;
texture SpriteTexture;
sampler2D SpriteSampler : register(s0) = sampler_state { Texture = <SpriteTexture>; };

struct VSOut
{
    float4 Position : SV_POSITION;
    float4 Color : COLOR0;
    float2 Tex : TEXCOORD0;
    float2 Pixel : TEXCOORD1;
};

VSOut MainVS(float4 position : POSITION0, float4 color : COLOR0, float2 tex : TEXCOORD0)
{
    VSOut o;
    o.Position = mul(position, MatrixTransform);
    o.Color = color;
    o.Tex = tex;
    o.Pixel = position.xy;
    return o;
}

float Grain(float2 p)
{
    float3 q = frac(float3(p.xyx) * float3(0.1031, 0.11369, 0.13787));
    q += dot(q, q.yzx + 19.19);
    return frac((q.x + q.y) * q.z) - 0.5;
}

float4 MainPS(VSOut input) : COLOR0
{
    float2 p = input.Pixel;
    float2 band = p.y < Bands.z - 3.0 * Scale ? Bands.xy : Bands.zw;
    float t = saturate((p.y - band.x) / band.y);
    float2 offset = (ddx(input.Tex) * 0.45 + ddy(input.Tex)) * Scale;
    float edge = tex2D(SpriteSampler, input.Tex + offset).a - tex2D(SpriteSampler, input.Tex - offset).a;

    // 위쪽은 밝은 상아색, 아래쪽은 구릿빛. 아래 모서리에 좁은 반사광을 남긴다.
    float3 metal = lerp(float3(1.0, 0.93, 0.78), float3(0.60, 0.43, 0.25), smoothstep(0.12, 0.85, t));
    metal += float3(0.25, 0.21, 0.15) * smoothstep(0.76, 1.0, t);
    float2 q = p / Scale;
    float wear = Grain(floor(q * 1.8)) * 0.09 + Grain(floor(q * float2(0.27, 1.1))) * 0.06;
    metal += wear + 0.045 * sin(q.x * 0.14 + q.y * 0.09) + edge * 0.39;
    return float4(saturate(metal), 1.0) * input.Color * tex2D(SpriteSampler, input.Tex).a;
}

technique Sprite
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL MainPS();
    }
}
