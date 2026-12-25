// 실제 연속 그림 두 장을 교차 합성한다. 시간에 따른 UV 왜곡·이동은 사용하지 않는다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif
float4x4 MatrixTransform;
float Reveal, Emission, FrameBlend;
float4 FrameRect, NextFrameRect;
float2 FrameOffset, NextFrameOffset;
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
float4 Frame(float2 uv, float4 rect, float2 offset)
{
    // 원화의 밑동 위치 차이만 고정 보정하고 이웃 칸으로 새는 샘플을 막는다.
    uv += offset;
    float inside=step(0,uv.x)*step(uv.x,1)*step(0,uv.y)*step(uv.y,1);
    return tex2D(SpriteSampler,rect.xy+saturate(uv)*rect.zw)*inside;
}
float4 MainPS(VSOut i) : COLOR0
{
    float4 c=lerp(Frame(i.Tex,FrameRect,FrameOffset),Frame(i.Tex,NextFrameRect,NextFrameOffset),FrameBlend);
    float heat=smoothstep(0.22,0.80,max(c.r,max(c.g,c.b)));
    float grow=1-Reveal*0.96;
    c *= smoothstep(0.02,0.16,c.a)*smoothstep(grow-0.08,grow+0.04,i.Tex.y);
    if (Emission>0.5) { c.rgb *= heat*0.16; c.a=0; }
    return c*i.Color;
}
technique FireWall { pass P0 { VertexShader=compile VS_SHADERMODEL MainVS(); PixelShader=compile PS_SHADERMODEL MainPS(); } };
