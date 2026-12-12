// 프로스트 노바. 2:1 바닥에 고정한 불규칙한 얼음 결이 앞선에서 얼었다가 뒤쪽부터 녹는다.
// 방향 마스크는 막힌 쪽을 끊고 바닥 y 버퍼는 앞에 선 벽·유닛을 가린다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 MatrixTransform;
float Radius, Strength;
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

float hash21(float2 p)
{
    float3 h = frac(p.xyx * float3(0.1031, 0.1030, 0.0973));
    h += dot(h, h.yzx + 33.33);
    return frac((h.x + h.y) * h.z);
}

float iceNoise(float2 p)
{
    float2 i = floor(p), f = frac(p);
    return lerp(lerp(hash21(i), hash21(i + float2(1,0)), f.x),
                lerp(hash21(i + float2(0,1)), hash21(i + 1.0), f.x), f.y);
}

float4 MainPS(VSOut input) : COLOR0
{
    float2 d = (input.World - Center) * float2(1,2);
    float r = length(d);
    float behind = Radius - r;
    clip(min(behind + 12, 92 - behind));
    float angle = atan2(d.y, d.x + 0.0001);
    float open = tex2Dlod(MaskSampler, float4(angle / 6.2831853 + 0.5, 0.5, 0, 0)).r;

    if (Occlude > 0.5)
    {
        float2 screenUv = (input.World - Camera) / ViewSize;
        float4 g = tex2Dlod(GroundSampler, float4(screenUv, 0, 0));
        if (g.a > 0.5)
        {
            float groundY = (g.r * 255.0 * 256.0 + g.g * 255.0) / 16.0 - 512.0 + Camera.y;
            clip(input.World.y + 2.0 - groundY);
        }
    }

    // 중심에서 뻗는 가는 결정 사이에 짧고 비스듬한 금을 섞는다.
    float2 ray = d * rsqrt(dot(d,d) + 40.0 * 40.0);
    float2 q = d * 0.047 + Center * 0.031;
    float cloud = iceNoise(q);
    float veins = iceNoise(ray * 43.0 + q * 0.58);
    float grain = iceNoise(q * 3.8 + ray * 16.0);
    float depth = behind + (cloud - 0.5) * 19.0 + (grain - 0.5) * 9.0;
    float cover = smoothstep(-2, 6, depth) * (1.0 - smoothstep(9, 78, depth));
    float fissure = 1.0 - smoothstep(0.0, 0.10, abs(grain - 0.5));
    float streak = smoothstep(0.47, 0.88, veins) * (0.35 + 0.65 * cloud);
    float ice = streak + fissure * (0.16 + 0.63 * veins);
    float a = open * Strength * cover * (0.13 + 0.28 * cloud + 0.55 * ice);
    float3 rgb = lerp(float3(0.21, 0.49, 0.69), float3(0.83, 0.98, 1.0), saturate(ice + 0.18 * grain));
    return float4(rgb, 1.0) * saturate(a);
}

technique FrostNova
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL MainPS();
    }
};
