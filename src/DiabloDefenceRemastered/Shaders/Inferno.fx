// 실제 연소의 연속 그림을 보간한다. 시간에 따른 UV 왜곡은 쓰지 않는다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif
float4x4 MatrixTransform;
float FrameBlend, Emission;
float4 FrameRect, NextFrameRect;
texture SpriteTexture;
sampler2D SpriteSampler : register(s0) = sampler_state
{
    Texture = <SpriteTexture>;
    MinFilter = Linear; MagFilter = Linear;
    AddressU = Clamp; AddressV = Clamp;
};
struct VSOut { float4 Position : SV_POSITION; float4 Color : COLOR0; float2 Tex : TEXCOORD0; };
VSOut MainVS(float4 position : POSITION0, float4 color : COLOR0, float2 uv : TEXCOORD0)
{
    VSOut o; o.Position=mul(position,MatrixTransform); o.Color=color; o.Tex=uv; return o;
}
float4 MainPS(VSOut i) : COLOR0
{
    float4 a=tex2D(SpriteSampler,FrameRect.xy+i.Tex*FrameRect.zw);
    float4 b=tex2D(SpriteSampler,NextFrameRect.xy+i.Tex*NextFrameRect.zw);
    float4 c=lerp(a,b,FrameBlend);
    c *= smoothstep(0.02,0.14,c.a);
    if (Emission>0.5)
    {
        float heat=smoothstep(0.35,0.85,max(c.r,max(c.g,c.b)));
        c.rgb *= heat*0.025;
        c.a=0;
    }
    return c*i.Color;
}
technique Inferno { pass P0 { VertexShader=compile VS_SHADERMODEL MainVS(); PixelShader=compile PS_SHADERMODEL MainPS(); } };
