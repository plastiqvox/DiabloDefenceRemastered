// 림라이트(2026-11-29 사용자 "림라이트 추가" — 셰이더 빛일 때, RimLight.cs).
// 유닛 그림 하나 × 빛 하나마다 그린다(더하기 혼합, 빛 지도 곱한 뒤): 몸 픽셀에서 빛 쪽(화면 방향 LightDir)으로 RimPixels 안에 빈 칸이 있으면
// 그 픽셀은 빛을 받는 가장자리 — 빈 표본이 많을수록(가장자리에 가까울수록) 밝다. 색 = 정점 색(CPU 가 빛 색 × 감쇠로 셈).
// 원작 구운 그림자 같은 반투명 픽셀은 몸으로 치지 않는다. 원본 사각형 밖은 빈 칸(아틀라스 옆 그림을 읽지 않게).
// 그 픽셀에 보이는 면의 바닥 y(GroundTexture)가 이 유닛 발 y 보다 앞이면 버린다 — 벽·앞 유닛에 가린 몸에 테가 비치지 않게.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 MatrixTransform;   // 월드 px → 클립
float2 Camera;              // 월드 px
float2 ViewSize;            // 월드 px
float2 SrcMin;              // 원본 사각형(텍스처 uv)
float2 SrcMax;
float2 LightDir;            // 화면 방향(단위 벡터, y 아래로)
float RimPixels;            // 테 두께(타깃 px)
float FootY;                // 이 유닛 발 y(월드 px)

texture SpriteTexture;
sampler2D SpriteSampler : register(s0) = sampler_state
{
    Texture = <SpriteTexture>;
    MinFilter = Point; MagFilter = Point; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

texture GroundTexture;
sampler2D GroundSampler : register(s1) = sampler_state
{
    Texture = <GroundTexture>;
    MinFilter = Point; MagFilter = Point; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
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

float GroundY(float4 g)
{
    return (g.r * 255.0 * 256.0 + g.g * 255.0) / 16.0 - 512.0 + Camera.y;
}

// 몸 정도(0..1): 원본 사각형 밖 0, 반투명(그림자) 픽셀 0
float Body(float2 uv)
{
    float inside = step(SrcMin.x, uv.x) * step(SrcMin.y, uv.y) * step(uv.x, SrcMax.x) * step(uv.y, SrcMax.y);
    return inside * saturate((tex2Dlod(SpriteSampler, float4(uv, 0, 0)).a - 0.55) / 0.35);
}

float4 RimPS(VSOut input) : COLOR0
{
    // 타깃 1px 당 uv(그림 확대와 상관없이 테 두께가 화면에서 같게)
    float2 step1 = float2(ddx(input.Tex.x), ddy(input.Tex.y)) * RimPixels;
    float a = Body(input.Tex);
    float2 off = LightDir * step1;
    float empty = (3.0 - Body(input.Tex + off * 0.34) - Body(input.Tex + off * 0.67) - Body(input.Tex + off)) / 3.0;
    float rim = a * empty;
    float2 screenUv = (input.World - Camera) / ViewSize;
    float4 g = tex2Dlod(GroundSampler, float4(screenUv, 0, 0));
    float surface = g.a > 0.5 ? GroundY(g) : input.World.y;
    if (surface > FootY + 2.0)
        rim = 0.0;
    return float4(input.Color.rgb * rim, 0);
}

technique Rim
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL RimPS();
    }
};
