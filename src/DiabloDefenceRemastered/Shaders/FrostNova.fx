// 프로스트 노바 원화 띠(2026-12-01 — FrostNovaArt). 16칸 원화의 한 칸을 쿼드에 그리되 두 가지로 가린다(사용자 "남은 거 적용" — 벽·기둥 위로 비치던 것):
//  ① 앞에 선 것: 바닥 y 버퍼(ShaderLight.GroundRT — 벽·기둥·유닛이 서 있는 바닥 y, 바닥 픽셀은 비어 있음)가 이 픽셀의 바닥 자리(월드 y)보다 앞(아래)이면
//     그 벽·유닛이 이 바닥 점을 가린다 → 지움. 바닥 위 띠는 그대로(GroundGlow.fx 와 같은 해독).
//  ② 막힌 방향: 벽 너머 방향은 띠도 끊는다. CPU 가 각도마다 중심 → 고리 자리 선 검사로 만든 마스크(2026-12-03 고리 판정 — 예전엔 살아 있는 발 방향)(가로 = 각도 −π..π,
//     바닥 2:1 을 펴서 atan2(2dy, dx))를 곱한다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 MatrixTransform;
float4 FrameRect;   // 아틀라스 안 칸(xy = 왼쪽 위, zw = 크기, 반 텍셀 안쪽)
float2 Camera;      // 월드 px
float2 ViewSize;    // 월드 px
float2 Center;      // 띠 중심(월드 px)
float Occlude;      // 1 = 바닥 y 버퍼로 가림

texture SpriteTexture;
sampler2D SpriteSampler : register(s0) = sampler_state
{
    Texture = <SpriteTexture>;
    MinFilter = Linear; MagFilter = Linear;
    AddressU = Clamp; AddressV = Clamp;
};

texture GroundTexture;
sampler2D GroundSampler : register(s1) = sampler_state
{
    Texture = <GroundTexture>;
    MinFilter = Point; MagFilter = Point; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

texture MaskTexture;
sampler2D MaskSampler : register(s2) = sampler_state
{
    Texture = <MaskTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Wrap; AddressV = Clamp;
};

struct VSOut
{
    float4 Position : SV_POSITION;
    float4 Color : COLOR0;
    float2 Tex : TEXCOORD0;
    float2 World : TEXCOORD1;
};

VSOut MainVS(float4 position : POSITION0, float4 color : COLOR0, float2 tex : TEXCOORD0)
{
    VSOut o;
    o.Position = mul(position, MatrixTransform);
    o.Color = color;
    o.Tex = tex;
    o.World = position.xy;
    return o;
}

float4 MainPS(VSOut input) : COLOR0
{
    float2 uv = saturate(input.Tex);
    float4 c = tex2Dlod(SpriteSampler, float4(FrameRect.xy + uv * FrameRect.zw, 0, 0));
    c *= smoothstep(0.02, 0.16, c.a);   // 생성 잔여 알파(2/255) 버림

    float2 d = input.World - Center;
    float angle = atan2(d.y * 2.0, d.x);   // 바닥 2:1 을 편 각도
    c *= tex2Dlod(MaskSampler, float4(angle / 6.2831853 + 0.5, 0.5, 0, 0)).r;

    if (Occlude > 0.5)
    {
        float2 screenUv = (input.World - Camera) / ViewSize;
        float4 g = tex2Dlod(GroundSampler, float4(screenUv, 0, 0));
        if (g.a > 0.5)
        {
            float groundY = (g.r * 255.0 * 256.0 + g.g * 255.0) / 16.0 - 512.0 + Camera.y;
            if (groundY > input.World.y + 2.0) c = float4(0, 0, 0, 0);
        }
    }
    return c * input.Color;
}

technique FrostNova
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL MainPS();
    }
};
