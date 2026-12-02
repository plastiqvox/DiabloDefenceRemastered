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
// 표시 색 구간(2026-12-02 — 빛 받은 뒤 그리는 효과는 HDR 전 표시 색 기준으로 만들어져, 선형 월드에 그대로 그리면 옅고 뿌옇게 보이고 블룸도 잃었다):
//  ToDisplay = 마지막 톤매핑과 똑같이(노출 × ACES → sRGB) 표시 색으로 바꾼다 — 그 위에 효과를 예전처럼 그린다.
//  FromDisplay = 정확히 거꾸로(sRGB → 선형, ACES 역함수 ÷ 노출) 되돌린다 — 월드 바탕은 그대로이고, 하얗게 그린 효과는 1 을 넘어 블룸을 받는다.
float3 Aces(float3 x) { return saturate((x*(2.51*x+0.03))/(x*(2.43*x+0.59)+0.14)); }
float3 InvAces(float3 c)
{
    c=clamp(c,0,0.999);
    float3 a=2.43*c-2.51, b=0.59*c-0.03, k=0.14*c;
    return (-b-sqrt(max(0,b*b-4*a*k)))/(2*a);
}
float4 ToDisplayPS(VSOut i):COLOR0
{
    float4 s=tex2D(Source,i.UV);
    float3 c=Aces(max(0,s.rgb*Exposure));
    return float4(lerp(c*12.92,1.055*pow(max(0,c),1.0/2.4)-0.055,step(0.0031308,c)),s.a);
}
float4 FromDisplayPS(VSOut i):COLOR0
{
    float4 s=tex2D(Source,i.UV);
    float3 d=saturate(s.rgb);
    float3 c=lerp(d/12.92,pow((d+0.055)/1.055,2.4),step(0.04045,d));
    return float4(InvAces(c)/Exposure,s.a);
}
technique ToDisplay { pass P0 { VertexShader=compile VS_SHADERMODEL MainVS(); PixelShader=compile PS_SHADERMODEL ToDisplayPS(); } };
technique FromDisplay { pass P0 { VertexShader=compile VS_SHADERMODEL MainVS(); PixelShader=compile PS_SHADERMODEL FromDisplayPS(); } };
technique Decode { pass P0 { VertexShader=compile VS_SHADERMODEL MainVS(); PixelShader=compile PS_SHADERMODEL DecodePS(); } };
technique Extract { pass P0 { VertexShader=compile VS_SHADERMODEL MainVS(); PixelShader=compile PS_SHADERMODEL ExtractPS(); } };
technique Tone { pass P0 { VertexShader=compile VS_SHADERMODEL MainVS(); PixelShader=compile PS_SHADERMODEL TonePS(); } };
