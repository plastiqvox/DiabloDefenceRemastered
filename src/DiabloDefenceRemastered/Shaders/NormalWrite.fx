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
float4 FrameUV;
float2 Texel;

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

float SpriteHeight(float2 uv)
{
    float4 c=tex2D(SpriteSampler,clamp(uv,FrameUV.xy+Texel*0.5,FrameUV.zw-Texel*0.5));
    return dot(c.rgb,float3(0.2126,0.7152,0.0722))*c.a;
}
float4 UnitPS(VSOut input):COLOR0
{
    float4 c=tex2D(SpriteSampler,input.Tex); clip(c.a-0.5);
    float dx=SpriteHeight(input.Tex+float2(Texel.x,0))-SpriteHeight(input.Tex-float2(Texel.x,0));
    float dy=SpriteHeight(input.Tex+float2(0,Texel.y))-SpriteHeight(input.Tex-float2(0,Texel.y));
    float3 n=normalize(float3(0,0.8660254,0.5)+float3(-dx,dy*0.5,-dy*0.8660254)*1.6);
    float luminance=dot(c.rgb,float3(0.2126,0.7152,0.0722))/max(c.a,0.001);
    float shine=0.10+0.18*smoothstep(0.35,0.80,luminance);
    // 길이 절반으로 적는다 = 유닛 표시(2026-12-02) — LightAdd 가 유닛만 감싸는 빛으로(뒤에서 오는 횃불에 새까매지지 않게), Ao 는 유닛을 건너뜀
    return float4(n*0.25+0.5,1-0.4*shine);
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
technique Unit { pass P0 { VertexShader=compile VS_SHADERMODEL MainVS(); PixelShader=compile PS_SHADERMODEL UnitPS(); } };
