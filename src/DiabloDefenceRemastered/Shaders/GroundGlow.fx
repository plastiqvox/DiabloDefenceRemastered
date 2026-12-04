// 바닥 예고 불빛 (2026-11-15 사용자 요청 "붉은 궤적이 여전히 그림판으로 그린 느낌", "바닥에서 붉은 불빛이 나는 느낌으로").
// 예고 하나 = 둘레까지 넉넉한 사각형 하나. 텍스처 없이 픽셀마다 모양을 계산한다:
//  ① 원(G < 0.5): 사각형 -1..1 의 반지름 × CircleSpill — 1 이 판정 경계. 막대(G ≥ 0.5): u = 길이 방향, v = 폭 방향(사각형 폭 = 막대 폭 × BarSpill)
//  ② d = 경계 밖 거리(경계 단위, 안쪽은 0 이하) → 안쪽 은은한 빛 + 진행(R)만큼 더 밝게, 경계에 밝은 테, 바깥으로 지수 번짐
//  ③ 불빛 일렁임: 시간에 따라 흐르는 fbm 노이즈로 밝기를 흔든다
// Mode 0 = 가산(빛 지도·발광 — Tint × 값), 1 = 필터(빛 지도 곱하기 — (1 − Tint) × 값, 블렌드가 빛 × (1 − 이 값))
// 정점 색: R = 진행, G = 모양(0 원·1 막대), B = 막대 길이 / 사각형 길이, A = 세기
// 바닥 면에 맞춤(2026-11-29 사용자 "스킬 붉은 궤적을 바닥 매쉬 면에 맞게", Conform = 1 — 셰이더 빛이면): 판정은 화면 거리라 모양은 그대로 두고, 칠하는 면을 바닥에 맞춘다.
//  바닥 픽셀(바닥 y 버퍼 비어 있음)은 그 자리, 다른 픽셀은 바닥 y 버퍼의 "서 있는 바닥 자리"까지 내려서 모양을 본다(화면 y 로 내린 만큼 ddy(uv) 로 UV 를 옮김 — 수직 투영).
//  Occlude = 1(7층 발광): 위를 향한 면(법선 버퍼 z > 0.6 — 부스러기·석관 윗면)만 칠하고 유닛·세로 벽·앞 벽은 칠하지 않는다(예전엔 그 위에 붉은 띠가 덧칠됐다).
//  Occlude = 0(빛 지도): 유닛·벽도 서 있는 자리의 빛을 받는다 — 예고 안에 선 유닛이 붉게 물듦
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 MatrixTransform;
float3 Tint;
float Time;
float Mode;
float Conform;      // 1 = 바닥 면에 맞춤
float Occlude;      // 1 = 바닥·윗면이 아니면 칠하지 않음
float2 Camera;      // 월드 px
float2 ViewSize;    // 월드 px
float PxPerWorld;   // 타깃 px / 월드 px
#define CIRCLE_SPILL 1.45
#define BAR_SPILL 3.0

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

float Hash(float2 p)
{
    return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
}

float Noise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    float2 u = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(Hash(i), Hash(i + float2(1.0, 0.0)), u.x), lerp(Hash(i + float2(0.0, 1.0)), Hash(i + float2(1.0, 1.0)), u.x), u.y);
}

float Fbm(float2 p)
{
    float v = 0.0;
    float a = 0.5;
    for (int k = 0; k < 3; k++)
    {
        v += a * Noise(p);
        p = p * 2.07 + float2(13.0, 7.0);
        a *= 0.5;
    }
    return v;
}

float4 MainPS(VSOut input) : COLOR0
{
    float progress = input.Color.r;
    float bar = input.Color.g;
    float strength = input.Color.a * 4.0;   // 정점 알파 = 세기 / 4
    float2 uv = input.Tex;
    float2 uvPerPx = ddy(input.Tex);   // 화면 아래로 타깃 1px 당 UV(분기 밖에서)
    if (Conform > 0.5)
    {
        float2 screenUv = (input.World - Camera) / ViewSize;
        float4 g = tex2Dlod(GroundSampler, float4(screenUv, 0, 0));
        if (g.a > 0.5)
        {
            float4 nt = tex2Dlod(NormalSampler, float4(screenUv, 0, 0));
            float up = (nt.a > 0.5 && nt.b * 2.0 - 1.0 > 0.6) ? 1.0 : 0.0;
            if (Occlude > 0.5 && up < 0.5)
                return float4(0, 0, 0, 1);
            float groundY = (g.r * 255.0 * 256.0 + g.g * 255.0) / 16.0 - 512.0 + Camera.y;
            uv += uvPerPx * ((groundY - input.World.y) * PxPerWorld);
        }
    }

    float d;          // 경계 밖 거리(경계 단위)
    float filled;     // 진행 안이면 1
    float2 np;        // 노이즈 자리
    if (bar < 0.5)
    {
        float r = length(uv * 2.0 - 1.0) * CIRCLE_SPILL;
        d = r - 1.0;
        filled = r <= progress ? 1.0 : 0.0;
        np = uv * 6.0;
    }
    else
    {
        float lenFrac = max(input.Color.b, 0.01);
        float pad = (1.0 - lenFrac) * 0.5;
        float s = (uv.x - pad) / lenFrac;                   // 0..1 = 막대 안 길이 방향
        float across = abs(uv.y - 0.5) * BAR_SPILL * 2.0;    // 1 = 막대 폭 경계
        float along = max(max(-s, s - 1.0), 0.0) / max(lenFrac, 0.01) * 0.5 * BAR_SPILL;   // 끝 밖 거리(대략 폭 단위)
        d = max(across - 1.0, along);
        filled = (s >= 0.0 && s <= progress) ? 1.0 : 0.0;
        np = float2(uv.x * 10.0 / max(lenFrac, 0.2), uv.y * 3.0);
    }

    float flick = 0.75 + 0.5 * Fbm(np + float2(Time * 0.9, -Time * 1.3));   // 불빛 일렁임
    float inside = d <= 0.0 ? (0.35 + 0.45 * filled) * flick : 0.0;
    float rim = exp(-(d * d) / 0.006) * (0.6 + 0.2 * flick);
    float spill = exp(-max(d, 0.0) * 5.0) * 0.45 * flick * (d > 0.0 ? 1.0 : 0.0);
    float v = (inside + rim + spill) * strength;

    float3 c = Mode < 0.5 ? Tint * v : (1.0 - Tint) * saturate(v);
    return float4(c, 1.0);
}

// 바닥 무늬 빛(Decal — 2026-12-04 촛불 주술진): 그림 × 정점 색(premultiplied)을 가산으로. Occlude 와 같은 판정으로 유닛·세로 벽·앞 벽 픽셀은 칠하지 않는다
// (7층 가산으로 그렸더니 진 안에 선 주인공 다리와 앞 철창 위로 무늬가 덧칠됐다). 바닥 면에 맞추지 않은 화면(Conform 0)은 그대로.
float4 DecalPS(VSOut input) : COLOR0
{
    float4 c = tex2D(SpriteSampler, input.Tex) * input.Color;
    if (Conform > 0.5)
    {
        float2 screenUv = (input.World - Camera) / ViewSize;
        float4 g = tex2Dlod(GroundSampler, float4(screenUv, 0, 0));
        if (g.a > 0.5)
        {
            float4 nt = tex2Dlod(NormalSampler, float4(screenUv, 0, 0));
            if (!(nt.a > 0.5 && nt.b * 2.0 - 1.0 > 0.6))
                return float4(0, 0, 0, 0);
        }
    }
    return c;
}

technique GroundGlow
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL MainPS();
    }
};

// 기본 기법(Techniques[0])은 GroundGlow 로 둔다 — Decal 은 이름으로 고른다
technique Decal
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL DecalPS();
    }
};
