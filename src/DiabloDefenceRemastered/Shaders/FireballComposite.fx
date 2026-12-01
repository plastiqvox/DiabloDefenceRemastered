// 파이어볼 전용 HDR 가중 OIT. 투과율은 곱하고 색·가중치는 더해 제출 순서와 독립적으로 합성한다.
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
sampler2D AccumSampler : register(s0) = sampler_state
{
    Texture=<SpriteTexture>; MinFilter=Linear; MagFilter=Linear; AddressU=Clamp; AddressV=Clamp;
};
texture RevealTexture;
sampler2D RevealSampler : register(s1) = sampler_state
{
    Texture=<RevealTexture>; MinFilter=Linear; MagFilter=Linear; AddressU=Clamp; AddressV=Clamp;
};
texture SceneTexture;
sampler2D SceneSampler : register(s2) = sampler_state
{
    Texture=<SceneTexture>; MinFilter=Point; MagFilter=Point; AddressU=Clamp; AddressV=Clamp;
};
struct VSOut { float4 Position : SV_POSITION; float2 Tex : TEXCOORD0; };
VSOut MainVS(float4 position : POSITION0, float4 color : COLOR0, float2 uv : TEXCOORD0)
{
    VSOut o; o.Position=mul(position,MatrixTransform); o.Tex=uv; return o;
}
float4 ResolvePS(VSOut i) : COLOR0
{
    float4 accum=tex2D(AccumSampler,i.Tex);
    float alpha=1-saturate(tex2D(RevealSampler,i.Tex).r);
    float3 scene=tex2D(SceneSampler,i.Tex).rgb;
    if(alpha<0.0001) return float4(scene,1);
    float3 hdr=accum.rgb/max(accum.a,0.0001);
    float hot=smoothstep(0.1,1,max(hdr.r,max(hdr.g,hdr.b)));
    return float4(scene*(1-alpha*(1-hot*0.8))+hdr*alpha,1);
}
technique Resolve { pass P0 { VertexShader=compile VS_SHADERMODEL MainVS(); PixelShader=compile PS_SHADERMODEL ResolvePS(); } };
