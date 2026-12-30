// 유닛 그림자(설계서 7.7 — 2026-11-13 셰이더 그림자): 빛 지도(LightRT)에 유닛 실루엣을 빛 반대쪽 바닥에 눕혀 찍어 빛을 깎는다.
// 사각형 네 꼭짓점은 C# 이 기울여 준다(ShaderLight.DrawShadows). 픽셀마다:
//  ① 발에서 멀어질수록 투영한 실루엣의 농도를 낮추고 Soft 설정이면 주변 표본을 넓힌다.
//  ② 바닥 y 버퍼에 값이 있는 픽셀(벽·유닛 그림)은 버림 — 그림자는 바닥에만 진다
// 출력 알파 = 실루엣 × 정점 알파. 혼합은 dest × (1 − 알파)(겹치면 더 어두워짐).
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 MatrixTransform;
float2 Camera;           // 월드 px
float2 ViewSize;         // 월드 px(960×540)
float Soft;

texture SpriteTexture;
sampler2D SpriteSampler : register(s0) = sampler_state { Texture = <SpriteTexture>; };

texture GroundTexture;
sampler2D GroundSampler : register(s1) = sampler_state
{
    Texture = <GroundTexture>;
    MinFilter = Point; MagFilter = Point; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

texture NormalTexture;
sampler2D NormalSampler : register(s2) = sampler_state
{
    Texture = <NormalTexture>;
    MinFilter = Point; MagFilter = Point; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};
float Raised;            // 1 = 층이 진 방: 바닥 y 버퍼에 값이 있어도 위를 보는 방 메시 면은 바닥이다

struct VSOut
{
    float4 Position : SV_POSITION;
    float4 Tex : TEXCOORD0;
    float2 Screen : TEXCOORD1;
    float4 Bounds : TEXCOORD2;
    float2 HeightAlpha : TEXCOORD3;
};

VSOut MainVS(float4 position : POSITION0, float4 tex : TEXCOORD0, float4 bounds : TEXCOORD1)
{
    VSOut o;
    o.Position = mul(float4(position.xy,0,1), MatrixTransform);
    o.HeightAlpha = position.zw;
    o.Bounds = bounds;
    o.Tex = tex;
    o.Screen = (position.xy - Camera) / ViewSize;
    return o;
}

float Body(float2 uv, float4 bounds)
{
    return smoothstep(0.54, 0.87, tex2D(SpriteSampler, clamp(uv,bounds.xy,bounds.zw)).a);
}

float4 MainPS(VSOut input) : COLOR0
{
    float h = max(0,input.HeightAlpha.x);
    float2 uv = input.Tex.xy;
    float a = Body(uv,input.Bounds);
    if (Soft > 0.5)
    {
        float2 r = input.Tex.zw * min(4.2,0.28+h*0.045);
        float2 x = float2(r.x,0), y = float2(0,r.y);
        float2 d = r*0.54, e = float2(d.x,-d.y);
        a = a*0.20 + 0.12*(Body(uv+d,input.Bounds)+Body(uv-d,input.Bounds)+Body(uv+e,input.Bounds)+Body(uv-e,input.Bounds))
            + 0.08*(Body(uv+x,input.Bounds)+Body(uv-x,input.Bounds)+Body(uv+y,input.Bounds)+Body(uv-y,input.Bounds));
    }
    float g = tex2Dlod(GroundSampler, float4(input.Screen, 0, 0)).a;
    if (Raised > 0.5 && g > 0.5)
    {
        // 유닛은 법선 길이가 절반이다(NormalWrite)
        float4 nt = tex2Dlod(NormalSampler, float4(input.Screen, 0, 0));
        float3 raw = nt.rgb * 2.0 - 1.0;
        if (nt.a > 0.5 && dot(raw, raw) > 0.4 && normalize(raw).z > 0.6) g = 0.0;
    }
    float contact = 1.0-smoothstep(0,16,h);
    a *= min(0.76,input.HeightAlpha.y*(1.0+0.21*contact-0.54*smoothstep(6,83,h))) * (1.0 - step(0.5, g));
    return float4(0, 0, 0, a);
}

technique Shadow
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL MainPS();
    }
};
