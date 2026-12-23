// 프로스트 노바가 지나간 바닥. 앞선이 닿는 순간 돌에 성에가 끼고, 잠시 뒤 조각마다 다른 때에 녹는다(2026-12-24 — 앞선 뒤 얇은 띠만 남던 것을 바꿈).
// 방향 마스크는 막힌 쪽을 막힌 거리에서 끊고, 바닥 y 버퍼는 앞에 선 벽·유닛을 가린다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 MatrixTransform;
float Radius;       // 앞선(월드 px)
float Speed;        // 앞선 빠르기(px/초)
float Since;        // 앞선이 멈춘 뒤 지난 시간(초)
float Life;         // 닿은 자리의 서리가 남는 시간(초)
float MaskRange;    // 마스크 1 의 거리(월드 px)
float2 Camera;      // 월드 px
float2 ViewSize;    // 월드 px
float2 Center;      // 시전 중심(월드 px)
float Occlude;      // 1 = 바닥 y 버퍼로 가림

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

texture LightTexture;   // 빛 지도 — 서리는 스스로 빛나지 않고 방의 빛을 받는다
sampler2D LightSampler : register(s3) = sampler_state
{
    Texture = <LightTexture>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};
float HasLight;

struct VSOut
{
    float4 Position : SV_POSITION;
    float2 World : TEXCOORD0;
};

VSOut MainVS(float4 position : POSITION0, float4 color : COLOR0, float2 tex : TEXCOORD0)
{
    VSOut o;
    o.Position = mul(position, MatrixTransform);
    o.World = position.xy;
    return o;
}

float Hash3(float3 p)
{
    p = frac(p * 0.3183099 + 0.1);
    p *= 17.0;
    return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
}
float VNoise(float3 x)
{
    float3 i = floor(x);
    float3 f = frac(x);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(lerp(Hash3(i), Hash3(i + float3(1, 0, 0)), f.x), lerp(Hash3(i + float3(0, 1, 0)), Hash3(i + float3(1, 1, 0)), f.x), f.y),
                lerp(lerp(Hash3(i + float3(0, 0, 1)), Hash3(i + float3(1, 0, 1)), f.x), lerp(Hash3(i + float3(0, 1, 1)), Hash3(i + float3(1, 1, 1)), f.x), f.y), f.z);
}

// 성에 무늬 — IceShard.fx FrostGrain 과 같은 식
float3 FrostGrain(float2 p)
{
    p += 7.0 * (float2(VNoise(float3(p * 0.055, 3.0)), VNoise(float3(p * 0.055, 11.0))) - 0.5);
    float2 cell = p / 21.0, base = floor(cell);
    float near = 9.0, next = 9.0;
    float2 id = base, to = 0;
    for (int y = -1; y <= 1; y++)
        for (int x = -1; x <= 1; x++)
        {
            float2 c = base + float2(x, y);
            float2 v = c + float2(Hash3(float3(c, 1.0)), Hash3(float3(c, 2.0))) - cell;
            float d = dot(v, v);
            if (d < near) { next = near; near = d; id = c; to = v; }
            else next = min(next, d);
        }
    float a = Hash3(float3(id, 5.0)) * 6.2831853;
    float2 q = float2(dot(to, float2(cos(a), sin(a))), dot(to, float2(-sin(a), cos(a)))) * 21.0;
    float barb = abs(frac((q.y - abs(q.x) * 0.85) / 3.6 + 0.35 * VNoise(float3(p * 0.21, 8.0))) - 0.5) * 2.0;
    float fern = smoothstep(0.45, 0.95, barb) * (1.0 - smoothstep(2.0, 11.0, abs(q.x))) + (1.0 - smoothstep(0.4, 1.5, abs(q.x)));
    float grain = VNoise(float3(p * 0.62, 4.0));
    return float3(saturate(fern * (0.35 + 0.8 * grain)) * 0.75 + 0.35 * smoothstep(0.5, 0.95, grain), Hash3(float3(id, 9.0)), sqrt(next) - sqrt(near));
}

float4 MainPS(VSOut input) : COLOR0
{
    float2 d = (input.World - Center) * float2(1, 2);
    float r = length(d);
    clip(Radius + 14.0 - r);
    float angle = atan2(d.y, d.x + 0.0001);
    float reach = tex2Dlod(MaskSampler, float4(angle / 6.2831853 + 0.5, 0.5, 0, 0)).r * MaskRange;
    clip(reach + 4.0 - r);
    float2 screenUv = (input.World - Camera) / ViewSize;
    if (Occlude > 0.5)
    {
        float4 g = tex2Dlod(GroundSampler, float4(screenUv, 0, 0));
        if (g.a > 0.5)
        {
            float groundY = (g.r * 255.0 * 256.0 + g.g * 255.0) / 16.0 - 512.0 + Camera.y;
            clip(input.World.y + 2.0 - groundY);
        }
    }

    float2 ground = input.World * float2(1, 2);
    float3 g = FrostGrain(ground);
    float cloud = VNoise(float3(ground * 0.031, 2.0));
    // 앞선은 성에 조각을 따라 들쭉날쭉하다
    float behind = Radius - r + (g.x - 0.4) * 9.0 + (cloud - 0.5) * 22.0;
    float cover = smoothstep(-2.0, 5.0, behind);
    float age = max(0.0, behind) / Speed + Since;
    float melt = age / Life + 0.45 * (g.y - 0.5) + 0.30 * (cloud - 0.5);
    cover *= 1.0 - smoothstep(0.62, 1.0, melt);
    float fresh = exp(-age * 9.0);   // 막 언 자리의 하얀 결
    float seam = 1.0 - smoothstep(0.02, 0.10, g.z);
    float frost = saturate(0.16 + 0.30 * cloud + 0.70 * g.x + 0.18 * seam + 0.30 * fresh);
    float3 light = HasLight > 0.5 ? tex2Dlod(LightSampler, float4(screenUv, 0, 0)).rgb : 0.6;
    float lum = dot(light, float3(0.299, 0.587, 0.114));
    float3 rgb = lerp(float3(0.16, 0.42, 0.56), float3(0.80, 0.96, 1.0), frost) * (0.12 + 0.60 * saturate(lum) + 0.50 * fresh);
    float a = saturate(cover * frost * 0.66) * smoothstep(8.0, 30.0, r);
    return float4(rgb * a, a);
}

technique FrostNova
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL MainPS();
    }
};
