// 0~5층 그리기(설계서 7.7 — 2026-11-13 셰이더 그림자): SpriteBatch 기본 그리기와 같고, 원작 그림에 구워진 그림자 픽셀만 버린다.
// 원작 그림자 = 팔레트 색인 0 을 "검정 × 알파 0.5" 로 구운 픽셀(가져오기 shadow_alpha). 몸은 알파 1 이라
// "그림 알파 < 0.7 이면서 거의 검정" 인 픽셀만 버리면 그림자만 빠진다 — 빛 텍스처처럼 흰색에 부드러운 알파인 그림은 그대로.
// 대신 그림자는 UnitShadow.fx 가 빛 반대쪽으로 다시 드리운다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 MatrixTransform;
// 실시간 3D 배경 시험판(2026-11-22): 방 메시가 깊이를 썼으면, layerDepth(정점 z) = 발 y ÷ 4096 인 그림은 "발 자리에 세운 세로 판" 깊이로 —
// 픽셀 y 마다 D = −0.6124 × (발 y − (H+16)) ÷ 16 − 0.5 × (발 y − y) ÷ 39.19(RoomMesh.fx 와 같은 D·같은 범위 — N 으로 셰이더 안에서), 깊이를 입력 z 로 넣고 행렬로 통과. z = 0 인 그림은 깊이 0(늘 위).
float Depth3D;
float IsoH16;
float IsoN;
// 벽 뒤 윤곽 판정(Mask)만: 세로 판을 발 y + FootBias(월드 px) 자리로 당긴다(2026-11-28 — 발 아래로 내려온 발끝 픽셀·아래로 민 테가 바닥 아래로 들어가 바닥에 가린 것으로 쳐져
// 다리에만 윤곽이 생겼다). 벽은 두께가 있어 벽 뒤 유닛의 발은 앞면보다 이보다 멀리 있다. 본 그리기는 0
float FootBias;
float4 AshFront; // 불투명한 몸의 윗면, 높이 역수, 진행도, 크기 역수
#define FloorEps 0.02   // 바닥보다 앞으로 둘 여유(시선 깊이 D — 화면 바닥 0.5px 남짓)

texture SpriteTexture;
sampler2D SpriteSampler : register(s0) = sampler_state { Texture = <SpriteTexture>; };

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
    float4 p = position;
    if (Depth3D > 0.5)
    {
        float foot = position.z * 4096.0 + FootBias;
        float dmin = -0.6123724 * (2.0 * IsoN + 2.0) - 3.0;
        float dinv = 1.0 / (0.6123724 * 2.0 + 1.0 - dmin);
        float d = -0.6123724 * (foot - IsoH16) / 16.0 - 0.5 * (foot - position.y) / 39.1918;
        // 판 아래 꼭짓점은 그 화면 y 의 바닥보다 깊게 두지 않는다(2026-11-29 사용자 "몬스터 발 부분에 외곽선") — 발 기준점보다 FootBias 넘게 내려온 발끝 픽셀이
        // 바닥 메시 아래로 들어가 가린 것으로 쳐졌다. 위 꼭짓점은 세로 판 그대로라(바닥보다 훨씬 앞) 사이 픽셀도 모두 바닥 앞. 벽 가림은 그대로
        d = min(d, -0.6123724 * (position.y - IsoH16) / 16.0 - FloorEps);
        p.z = position.z > 0.0 ? saturate((d - dmin) * dinv) : 0.0;
    }
    o.Position = mul(p, MatrixTransform);
    o.Color = color;
    o.Tex = tex;
    o.World = position.xy;
    return o;
}

float4 MainPS(VSOut input) : COLOR0
{
    float4 c = tex2D(SpriteSampler, input.Tex);
    clip(c.a < 0.7 && max(c.r, max(c.g, c.b)) < 0.02 ? -1 : 1);
    return c * input.Color;
}

// 벽 뒤 윤곽선(UnitOutlines — 2026-11-27 3D 방 메시 깊이로 가림 판정): 같은 세로 판 깊이, 거의 불투명한 몸 픽셀만(원작 그림자·반투명 가장자리 제외 — UnitOutlines.UnitAlphaRef 와 같은 200/255)
float4 MaskPS(VSOut input) : COLOR0
{
    float4 c = tex2D(SpriteSampler, input.Tex);
    clip(c.a - 0.785);
    return c * input.Color;
}

// 월드 좌표에 고정한 두 크기의 결을 따라 타들어간다. 접촉 그림자에는 불씨를 넣지 않는다.
float AshGrain(float2 p)
{
    float3 h = frac(floor(p).xyx * float3(0.1031, 0.11369, 0.13787));
    h += dot(h, h.yzx + 19.19);
    return frac((h.x + h.y) * h.z);
}

float4 AshPS(VSOut input) : COLOR0
{
    float4 c = MainPS(input);
    float2 p = input.World * AshFront.w;
    float y = saturate((input.World.y - AshFront.x) * AshFront.y);
    float grain = 0.65 * AshGrain(p * 0.32) + 0.35 * AshGrain(p * 1.15);
    float edge = y + (grain - 0.5) * 1.9 * AshFront.z * (1.0 - AshFront.z) - AshFront.z;
    clip(edge);
    float heat = (1.0 - smoothstep(0.0, 0.085, edge)) * saturate(AshFront.z * 8.0);
    c.rgb += float3(1.0, 0.30, 0.045) * heat * c.a * saturate(input.Color.r * 6.0);
    return c;
}

technique Sprite
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL MainPS();
    }
};

technique Ash
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL AshPS();
    }
};

technique Mask
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL MaskPS();
    }
};
