#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif
float4x4 MatrixTransform;
float Exposure;
texture SpriteTexture;
sampler2D Source : register(s0) = sampler_state { Texture=<SpriteTexture>; MinFilter=Linear; MagFilter=Linear; AddressU=Clamp; AddressV=Clamp; };
struct VSOut { float4 Position:SV_POSITION; float2 UV:TEXCOORD0; };
VSOut MainVS(float4 p:POSITION0,float4 c:COLOR0,float2 uv:TEXCOORD0) { VSOut o; o.Position=mul(p,MatrixTransform); o.UV=uv; return o; }
float4 DecodePS(VSOut i):COLOR0
{
    float4 c=tex2D(Source,i.UV);
    float3 decoded=lerp(c.rgb/12.92,pow(max(0,(c.rgb+0.055)/1.055),2.4),step(0.04045,c.rgb));
    return float4(decoded,c.a);
}
float4 ExtractPS(VSOut i):COLOR0
{
    float3 c=max(0,tex2D(Source,i.UV).rgb);
    float peak=max(c.r,max(c.g,c.b));
    return float4(c*(max(0,peak-1)/max(peak,0.0001)),1);
}
float4 TonePS(VSOut i):COLOR0
{
    float3 x=max(0,tex2D(Source,i.UV).rgb*Exposure);
    float3 c=saturate((x*(2.51*x+0.03))/(x*(2.43*x+0.59)+0.14));
    float3 srgb=lerp(c*12.92,1.055*pow(max(0,c),1.0/2.4)-0.055,step(0.0031308,c));
    return float4(srgb,1);
}
technique Decode { pass P0 { VertexShader=compile VS_SHADERMODEL MainVS(); PixelShader=compile PS_SHADERMODEL DecodePS(); } };
technique Extract { pass P0 { VertexShader=compile VS_SHADERMODEL MainVS(); PixelShader=compile PS_SHADERMODEL ExtractPS(); } };
technique Tone { pass P0 { VertexShader=compile VS_SHADERMODEL MainVS(); PixelShader=compile PS_SHADERMODEL TonePS(); } };
