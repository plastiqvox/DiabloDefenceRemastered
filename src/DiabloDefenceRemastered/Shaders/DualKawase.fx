#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif
float4x4 MatrixTransform;
float2 Texel;
float DetailGain;
texture SpriteTexture,DetailTexture;
sampler2D Source : register(s0) = sampler_state { Texture=<SpriteTexture>; MinFilter=Linear; MagFilter=Linear; AddressU=Clamp; AddressV=Clamp; };
sampler2D Detail : register(s1) = sampler_state { Texture=<DetailTexture>; MinFilter=Linear; MagFilter=Linear; AddressU=Clamp; AddressV=Clamp; };
struct VSOut { float4 Position:SV_POSITION; float2 UV:TEXCOORD0; };
VSOut MainVS(float4 p:POSITION0,float4 c:COLOR0,float2 uv:TEXCOORD0) { VSOut o; o.Position=mul(p,MatrixTransform); o.UV=uv; return o; }
float4 DownPS(VSOut i):COLOR0
{
    float2 d=Texel;
    return (tex2D(Source,i.UV)*4+tex2D(Source,i.UV+d)+tex2D(Source,i.UV-d)+tex2D(Source,i.UV+d*float2(1,-1))+tex2D(Source,i.UV+d*float2(-1,1)))/8;
}
float4 UpPS(VSOut i):COLOR0
{
    float2 d=Texel*0.75;
    float4 c=tex2D(Source,i.UV+float2(-2*d.x,0))+tex2D(Source,i.UV+float2(2*d.x,0))+tex2D(Source,i.UV+float2(0,-2*d.y))+tex2D(Source,i.UV+float2(0,2*d.y));
    c+=2*(tex2D(Source,i.UV+d)+tex2D(Source,i.UV-d)+tex2D(Source,i.UV+d*float2(-1,1))+tex2D(Source,i.UV+d*float2(1,-1)));
    return c/12+tex2D(Detail,i.UV)*DetailGain;
}
technique Down { pass P0 { VertexShader=compile VS_SHADERMODEL MainVS(); PixelShader=compile PS_SHADERMODEL DownPS(); } };
technique Up { pass P0 { VertexShader=compile VS_SHADERMODEL MainVS(); PixelShader=compile PS_SHADERMODEL UpPS(); } };
