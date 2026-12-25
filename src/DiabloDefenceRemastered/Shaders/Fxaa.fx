// FXAA(2026-11-29 사용자 "FXAA(가장자리 매끈하게) 반영"): 월드 그림 마지막(블룸·가장자리 흐림 뒤, UI 앞)에 한 번.
// 밝기(luma)로 둘레 넷·가운데의 대비를 보고, 대비가 작으면 그대로(평평한 면·글자 없음 — UI 는 이 뒤에 그림). 크면 가장자리 방향(dir)을 구해
// 그 방향으로 두 겹 섞는다(가까운 둘 = A, 먼 둘까지 = B — B 가 둘레 밝기 범위를 넘으면 A). 3D 방 메시 테두리·패럴랙스 틈 가장자리의 계단을 줄인다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 MatrixTransform;
float2 InvSize;          // 1 / 그림 크기(px)

#define FXAA_SPAN_MAX 8.0
#define FXAA_REDUCE_MUL (1.0 / 8.0)
#define FXAA_REDUCE_MIN (1.0 / 128.0)
#define FXAA_EDGE_MIN 0.04   // 이보다 대비가 작으면 건드리지 않음

texture SpriteTexture;
sampler2D SpriteSampler : register(s0) = sampler_state
{
    Texture = <SpriteTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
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

float3 Tap(float2 uv)
{
    return tex2Dlod(SpriteSampler, float4(uv, 0, 0)).rgb;
}

float4 FxaaPS(VSOut input) : COLOR0
{
    float2 uv = input.Tex;
    float3 luma = float3(0.299, 0.587, 0.114);
    float3 rgbM = Tap(uv);
    float lumaNW = dot(Tap(uv + float2(-1.0, -1.0) * InvSize), luma);
    float lumaNE = dot(Tap(uv + float2(1.0, -1.0) * InvSize), luma);
    float lumaSW = dot(Tap(uv + float2(-1.0, 1.0) * InvSize), luma);
    float lumaSE = dot(Tap(uv + float2(1.0, 1.0) * InvSize), luma);
    float lumaM = dot(rgbM, luma);
    float lumaMin = min(lumaM, min(min(lumaNW, lumaNE), min(lumaSW, lumaSE)));
    float lumaMax = max(lumaM, max(max(lumaNW, lumaNE), max(lumaSW, lumaSE)));
    if (lumaMax - lumaMin < max(FXAA_EDGE_MIN, lumaMax * 0.125))
        return float4(rgbM, 1.0);

    float2 dir;
    dir.x = -((lumaNW + lumaNE) - (lumaSW + lumaSE));
    dir.y = ((lumaNW + lumaSW) - (lumaNE + lumaSE));
    float dirReduce = max((lumaNW + lumaNE + lumaSW + lumaSE) * (0.25 * FXAA_REDUCE_MUL), FXAA_REDUCE_MIN);
    float rcpDirMin = 1.0 / (min(abs(dir.x), abs(dir.y)) + dirReduce);
    dir = clamp(dir * rcpDirMin, -FXAA_SPAN_MAX, FXAA_SPAN_MAX) * InvSize;

    float3 rgbA = 0.5 * (Tap(uv + dir * (1.0 / 3.0 - 0.5)) + Tap(uv + dir * (2.0 / 3.0 - 0.5)));
    float3 rgbB = rgbA * 0.5 + 0.25 * (Tap(uv + dir * -0.5) + Tap(uv + dir * 0.5));
    float lumaB = dot(rgbB, luma);
    return float4((lumaB < lumaMin || lumaB > lumaMax) ? rgbA : rgbB, 1.0);
}

technique Fxaa
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL FxaaPS();
    }
};
