// 바닥에 깔리는 냉기 안개(ColdFog — 2026-12-24 사용자 "드라이아이스 냉기 느낌"). 세 번에 나눠 그린다.
//  Field: 가시 밑동마다 흘러나온 덩이를 한 장에 더한다 — xy = 밀려난 거리, z = 두께, w = 짙기(모두 짙기를 곱한 값). 덩이끼리 이어져 한 장의 안개가 된다.
//  Soften: 빛 지도를 16px 칸으로 뭉갠다. 그대로 쓰면 바닥 돌의 파인 자국과 금이 안개 위에 검은 점으로 비친다.
//  Fog  : 화면 점마다 위에서 바닥까지 훑으며 짙기를 쌓는다. 옅어진 데부터 결을 따라 뜯긴다. 윗면 높이로 그리면 윤곽이 딱딱해 눈더미로 보인다.
//         잡음 자리를 밀려난 거리의 절반 남짓 되돌려 읽으므로 무늬가 제자리에서 끓지 않고 안개와 함께 밖으로 기어간다.
//  Vapor: 솟은 가시마다 몸을 감싸고 흘러내리는 김 한 겹(결정 위에 그린다).
// 높이 h 의 안개는 h 만큼 아래쪽 바닥에 떠 있다. 거기가 유닛 발보다 앞이면 덮고 뒤면 가려져, 발목과 가시 밑동만 잠긴다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

#define STEPS 8

float4x4 MatrixTransform;   // 월드 px → 클립
float2 Camera, ViewSize;    // 월드 px
float Time;                 // 스테이지 초
float Top;                  // 훑기 시작하는 높이(월드 px)
float Occlude;              // 1 = 바닥 y 버퍼로 가림

texture FieldTexture;
sampler2D FieldSampler : register(s1) = sampler_state
{
    Texture = <FieldTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};
texture GroundTexture;
sampler2D GroundSampler : register(s2) = sampler_state
{
    Texture = <GroundTexture>;
    MinFilter = Point; MagFilter = Point; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};
texture LightTexture;   // 빛 지도(Fog 에서는 뭉갠 것) — 안개는 스스로 빛나지 않는다
sampler2D LightSampler : register(s3) = sampler_state
{
    Texture = <LightTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};
texture3D NoiseVolume;
sampler3D NoiseSampler : register(s4) = sampler_state
{
    Texture = <NoiseVolume>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Wrap; AddressV = Wrap; AddressW = Wrap;
};

struct VSIn
{
    float3 Pos : POSITION0;
    float4 Shape : TEXCOORD0;   // xy = 덩이 안의 자리(−1..1), z = 처음 반지름 / 지금 반지름, w = 짙기
    float4 Flow : TEXCOORD1;    // xy = 밀려난 거리(월드 px), z = 두께, w = 지금 반지름
};
struct VSOut
{
    float4 Position : SV_POSITION;
    float4 Shape : TEXCOORD0;
    float4 Flow : TEXCOORD1;
    float2 World : TEXCOORD2;
};

VSOut MainVS(VSIn i)
{
    VSOut o;
    o.Position = mul(float4(i.Pos, 1), MatrixTransform);
    o.Shape = i.Shape;
    o.Flow = i.Flow;
    o.World = i.Pos.xy;
    return o;
}

float4 FieldPS(VSOut i) : COLOR0
{
    float fall = saturate(1.0 - dot(i.Shape.xy, i.Shape.xy));
    // 부푸는 만큼 안쪽 무늬도 밖으로 번진다
    float2 moved = i.Flow.xy + i.Shape.xy * float2(1.0, 0.5) * i.Flow.w * (1.0 - i.Shape.z);
    return float4(moved, i.Flow.z, 1.0) * (i.Shape.w * fall * fall);
}

float4 SoftenPS(VSOut i) : COLOR0
{
    float2 uv = (i.World - Camera) / ViewSize;
    float3 sum = 0.0;
    for (int y = 0; y < 4; y++)
        for (int x = 0; x < 4; x++)
            sum += tex2Dlod(LightSampler, float4(uv + (float2(x, y) - 1.5) * 5.0 / ViewSize, 0, 0)).rgb;
    return float4(sum / 16.0, 1.0);
}

// 바닥 자리 p, 높이 h 에서 안개의 짙기(0..1).
float Fog3(float2 p, float h, float2 warp)
{
    float4 f = tex2Dlod(FieldSampler, float4((p - Camera) / ViewSize, 0, 0));
    if (f.w < 0.004) return 0.0;
    float2 q = (p - 0.55 * f.xy / f.w) * float2(1.0, 2.0) + warp;   // 다 되돌리면 밀린 거리가 다른 이웃 덩이 사이에서 무늬가 접혀 곧은 주름이 선다
    q = float2(0.82 * q.x - 0.57 * q.y, 0.57 * q.x + 0.82 * q.y);   // 잡음 격자가 화면 가로세로와 나란하면 덩이 가장자리가 곧게 끊긴다
    float3 broad = tex3Dlod(NoiseSampler, float4(q / 210.0, h / 150.0 + Time * 0.07, 0)).rgb;
    // 큰 결이 작은 결을 휘어 끌어 소용돌이가 진다
    float3 fine = tex3Dlod(NoiseSampler, float4((q + (broad.gb - 0.5) * 64.0) / 88.0, h / 70.0 - Time * 0.11, 0)).rgb;
    float n = saturate((dot(broad, float3(0.40, 0.16, 0.06)) + dot(fine, float3(0.22, 0.11, 0.05)) - 0.27) * 2.2);
    float cover = 1.0 - exp(-1.5 * f.w);
    // 짙은 데는 이어져 덮이고, 옅어질수록 결의 등줄기만 남는다
    float body = cover * smoothstep(0.76 - 0.80 * cover, 1.30 - 0.46 * cover, n);
    float tall = f.z / f.w * (0.30 + 0.85 * n);   // 결이 짙은 데가 더 높이 부푼다
    return body * exp(-h * h / (tall * tall + 1.0));
}

static const float3 Key = float3(-0.50, -0.42, 0.757);   // 왼쪽 위에서 드는 빛(x = 오른쪽, y = 화면 아래쪽 바닥, z = 위)
static const float3 Lit = float3(0.80, 0.95, 1.00), Shade = float3(0.25, 0.45, 0.58);

float4 FogPS(VSOut i) : COLOR0
{
    float2 p = i.World;
    float2 uv = (p - Camera) / ViewSize;
    float low = 0.0;   // 이 점에 보이는 면이 바닥에서 떨어진 높이 — 그 위의 안개만 앞에 있다
    if (Occlude > 0.5)
    {
        float4 g = tex2Dlod(GroundSampler, float4(uv, 0, 0));
        if (g.a > 0.5) low = max(0.0, (g.r * 255.0 * 256.0 + g.g * 255.0) / 16.0 - 512.0 + Camera.y - p.y);
        clip(Top - low);
    }
    float2 warp = (tex3Dlod(NoiseSampler, float4(p * float2(1.0, 2.0) / 420.0, 0.37 + Time * 0.03, 0)).rg - 0.5) * 80.0;

    float dh = Top / STEPS;
    float through = 1.0, height = 0.0, sum = 0.0;
    [loop] for (int k = 0; k < STEPS; k++)
    {
        float h = Top - (k + 0.5) * dh;
        if (h + 0.5 * dh < low) break;
        float cover = 1.0 - exp(-Fog3(p + float2(0.0, h), h, warp) * dh * 0.30);
        height += h * cover * through;
        sum += cover * through;
        through *= 1.0 - cover;
    }
    clip(sum - 0.004);
    height /= sum;

    // 빛 쪽이 옅으면 밝고 짙으면 그늘진다 — 결마다 은은한 명암
    float2 at = p + float2(0.0, height);
    float lit = saturate(0.52 + 1.5 * (Fog3(at, height, warp) - Fog3(at + Key.xy * float2(9.0, 4.5), height + 4.0, warp)) + 0.018 * height);

    float3 light = tex2Dlod(LightSampler, float4(uv, 0, 0)).rgb;
    float lum = dot(light, float3(0.299, 0.587, 0.114));
    float3 glow = 0.19 + 0.72 * saturate(lerp(lum, light, 0.16));   // 횃불 색을 다 받으면 흰 김이 회녹색으로 탁해진다
    return float4(lerp(Shade, Lit, lit) * glow, 1.0) * sum;
}

// 가시 몸을 감싼 김: Shape = 옆(−1..1), 높이(밑동 0 → 끝 1), 반폭(월드 px), 짙기 / Flow = 가시 밑동의 반폭, 밑동의 바닥 y, 김이 남은 높이, 밑동에서 김이 가시 축을 벗어난 거리
float4 VaporPS(VSOut i) : COLOR0
{
    float2 p = i.World;
    float2 uv = (p - Camera) / ViewSize;
    if (Occlude > 0.5)
    {
        // 가시보다 앞에 선 몸과 벽은 덮지 않는다
        float4 g = tex2Dlod(GroundSampler, float4(uv, 0, 0));
        if (g.a > 0.5) clip(i.Flow.y + 5.0 - ((g.r * 255.0 * 256.0 + g.g * 255.0) / 16.0 - 512.0 + Camera.y));
    }
    float v = i.Shape.y;
    // 무늬는 아래로 흘러내린다. 큰 결이 작은 결을 옆으로 휘어 곧은 세로줄이 서지 않는다
    float2 q = p * float2(1.0, 0.72);
    float3 broad = tex3Dlod(NoiseSampler, float4((q - float2(0.0, 42.0 * Time)) / 96.0, 0.61 + Time * 0.10, 0)).rgb;
    float3 fine = tex3Dlod(NoiseSampler, float4((q - float2(0.0, 64.0 * Time) + (broad.gb - 0.5) * 22.0) / 54.0, 0.23 - Time * 0.16, 0)).rgb;
    float n = saturate((dot(broad, float3(0.20, 0.10, 0.04)) + dot(fine, float3(0.38, 0.20, 0.08)) - 0.30) * 2.5);

    // 끝에서는 몸에 얇게 붙고 내려올수록 부풀어 바닥 안개로 이어진다
    float low = saturate(1.0 - v);
    float wide = i.Flow.x * low + 2.0 + (i.Shape.z - i.Flow.x - 2.0) * low * sqrt(low);
    float side = i.Shape.x * i.Shape.z;
    // 결정 위는 얇게 덮어 면을 살리고, 몸 밖으로 새어 나온 가닥이 짙다
    float body = abs(side + i.Flow.w * low) / (i.Flow.x * low + 2.5);
    side += (broad.r - 0.5) * 16.0 * low;
    float wrap = saturate(1.0 - side * side / (wide * wide));
    float fall = smoothstep(i.Flow.z, i.Flow.z - 0.32, v) * smoothstep(-0.22, 0.10, v);
    // 무거운 김은 밑동에 고인다: 바닥에서 22px 남짓까지 짙고 그 위는 옅은 가닥만 남아 뾰족한 끝이 드러난다(2026-12-24 사용자 "아래쪽이 짙고 위는 안개가 덜하게").
    // 가시 길이의 몫으로 재면 긴 가시는 허리까지 잠기므로 바닥에서 잰 높이로 나눈다
    float up = max(i.Flow.y - p.y, 0.0);
    float d = i.Shape.w * wrap * fall * (0.10 * low + 1.60 * exp(-up * up / 480.0)) * smoothstep(0.16, 0.90, n) * lerp(0.25, 1.0, smoothstep(0.5, 1.5, body));
    float a = 1.0 - exp(-2.3 * d);
    clip(a - 0.004);

    float3 light = tex2Dlod(LightSampler, float4(uv, 0, 0)).rgb;
    float lum = dot(light, float3(0.299, 0.587, 0.114));
    float3 glow = 0.19 + 0.72 * saturate(lerp(lum, light, 0.16));
    return float4(lerp(Shade, Lit, saturate(0.45 + 0.55 * n)) * glow, 1.0) * a;
}

technique Field
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL FieldPS();
    }
};
technique Soften
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL SoftenPS();
    }
};
technique Fog
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL FogPS();
    }
};
technique Vapor
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL VaporPS();
    }
};
