// 썬더 스톰 먹구름(StormArt). 판 하나를 시선 따라 훑어(STEPS) 납작하게 깔린 비구름을 부피로 쌓는다.
//  지난 판들: Whirlwind.fx 의 등각 타원 잡음(2026-12-07)은 바닥에 깔린 원반으로, 둥근 덩이를 붙인 것은 그림책 구름으로 읽혔다(사용자 "구름이 좀 더 자연스럽게").
//  그래서 덩이 없이 뒤틀린 잡음으로 살을 떼어 내, 윤곽이 찢기고 가장자리가 어둠에 풀리게 한다.
//  빛 = 왼쪽 위에서 드는 옅은 빛(윗면만 밝고 밑은 짙다) + 구름 속 번개(Flash·Glow — 사이가 짙으면 가려진다).
// 좌표: 구름 반지름을 1 로 둔 공간. x = 화면 오른쪽, y = 화면 안쪽(바닥 깊이), z = 위.
// 꼭짓점 색: a = 세기(켜짐·꺼짐).
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

#define STEPS 28

float4x4 MatrixTransform;
float Time;
float Depth3D, IsoN, IsoH16;
float2 Reach;         // 판 반폭·반높이(구름 반지름 배)
float Rise;           // 0 → 1 뭉쳐 오름
float3 Field;         // 잡음 속 자리(씨앗 + 주인공이 걸은 만큼)
float2 Grain;         // 판의 화면 px 크기 — 훑기 시작을 점마다 어긋나게
float4 Flash, Glow;   // xyz = 구름 속 불빛 자리, w = 세기(Flash = 내리친 벼락, Glow = 치기 전 달아오름·속에서만 도는 번쩍임)

texture3D NoiseVolume;
sampler3D NoiseSampler : register(s1) = sampler_state
{
    Texture = <NoiseVolume>;
    MinFilter = Linear; MagFilter = Linear; MipFilter = Point;
    AddressU = Wrap; AddressV = Wrap; AddressW = Wrap;
};

struct VSOut
{
    float4 Position : SV_POSITION;
    float4 Color : COLOR0;
    float2 Tex : TEXCOORD0;
};

VSOut MainVS(float4 position : POSITION0, float4 color : COLOR0, float2 uv : TEXCOORD0)
{
    VSOut o;
    if (Depth3D > 0.5)
    {
        float ground = position.z * 4096.0;
        float height = (ground - position.y) / 39.1918;
        float dmin = -0.6123724 * (2.0 * IsoN + 2.0) - 3.0;
        float dinv = 1.0 / (0.6123724 * 2.0 + 1.0 - dmin);
        float d = -0.6123724 * (ground - IsoH16) / 16.0 - 0.5 * height;
        d = min(d, -0.6123724 * (position.y - IsoH16) / 16.0 - 0.02);
        position.z = saturate((d - dmin) * dinv);
    }
    o.Position = mul(position, MatrixTransform);
    o.Color = color;
    o.Tex = uv;
    return o;
}

// 시선(화면 안쪽·아래로 30도)과 화면 위쪽
static const float3 View = float3(0.0, 0.8660254, -0.5);
static const float3 Up = float3(0.0, 0.5, 0.8660254);
static const float3 Key = float3(-0.42, -0.30, 0.86);
static const float3 Under = float3(0.020, 0.019, 0.019), Shade = float3(0.060, 0.058, 0.057), Crown = float3(0.460, 0.448, 0.432);

static const float3 Spark = float3(0.50, 0.70, 1.00);

// 한 번 읽어 크기가 절반씩 줄어드는 세 겹을 얻는다(잡음 부피의 R·G·B = 격자 4·8·16)
float Fbm(float3 p) { return dot(tex3Dlod(NoiseSampler, float4(p, 0)).rgb, float3(0.52, 0.30, 0.18)); }

// 구름의 짙기. 윤곽을 만드는 도형은 없다 — 가운데가 두껍고 가장자리로 얇아지는 바탕에서 뒤틀린 잡음이 살을 떼어 낸다.
// fine = 1 이면 가장자리를 잔결로 한 번 더 찢는다(먼 그림자를 볼 때는 뺀다).
float Cloud(float3 p, float fine)
{
    float3 q = p + Field;                                                     // 잡음은 방에 반쯤 묶인다 — 걸으면 구름이 앞에서 생기고 뒤에서 풀린다
    float3 warp = tex3Dlod(NoiseSampler, float4(q * 0.21 + float3(0, 0, Time * 0.012), 0)).rgb - 0.5;
    q += warp * float3(0.50, 0.50, 0.42);
    float2 flat = float2(p.x / 1.26, p.y / 0.62);
    float rim = dot(flat, flat);
    float top = 0.46 * (1.0 - rim) + 0.60 * warp.x, base = -0.20 + 0.34 * warp.y;
    float body = min(top - p.z, (p.z - base) * 1.5);                          // 위는 솟고 밑은 처지되 반듯하지 않다
    body = min(body, 0.40 * (1.0 - rim));
    if (body < -0.34) return 0.0;
    float big = Fbm(q * float3(0.34, 0.42, 0.50) + float3(Time * 0.010, 0, -Time * 0.016));
    float dens = body * 2.7 + (big - 0.49) * 2.6;
    if (dens < -0.05) return 0.0;
    if (fine > 0.5)
    {
        float small = Fbm(q * float3(1.30, 1.45, 1.75) + warp.zxy * 0.5 + float3(-Time * 0.022, 0, -Time * 0.030));
        dens += (small - 0.52) * lerp(3.8, 2.0, saturate(dens));               // 옅은 데일수록 더 많이 뜯긴다
    }
    return saturate(dens * 1.5);
}

float4 MainPS(VSOut i) : COLOR0
{
    float2 s = float2(i.Tex.x * 2.0 - 1.0, 1.0 - i.Tex.y * 2.0) * Reach;
    float3 from = float3(s.x, 0, 0) + Up * s.y;
    float jump = frac(52.9829189 * frac(dot(floor(i.Tex * Grain), float2(0.06711056, 0.00583715))));
    float step = 1.44 / STEPS;
    float gather = 0.60 + 0.40 * Rise;                                        // 작게 뭉쳐 부풀며 자란다
    float through = 1.0;
    float3 sum = 0;
    [loop] for (int k = 0; k < STEPS; k++)
    {
        float3 p = (from + View * (-0.72 + (k + 0.5 + 0.35 * (jump - 0.5)) * step)) / gather;
        float dens = Cloud(p, 1.0) * saturate(Rise * 1.6 - 0.45 * length(p.xy));   // 가운데부터 짙어진다
        if (dens > 0.01)
        {
            float shadow = 0.8 * Cloud(p + Key * 0.09, 1.0) + Cloud(p + Key * 0.26, 0.0);
            float lit = exp(-2.0 * shadow) * saturate(0.45 + 1.4 * p.z);
            float3 col = lerp(lerp(Under, Shade, saturate(0.40 + 1.5 * p.z)), Crown, lit);
            // 속에서 비치는 번개: 불빛과 이 자리 사이가 짙으면 가려져, 번쩍일 때 구름의 결이 드러난다
            float3 a = Flash.xyz - p, b = Glow.xyz - p;
            float inside = Flash.w * 5.0 / (1.0 + 11.0 * dot(a, a)) * exp(-1.3 * Cloud(p + a * 0.30, 1.0))
                         + Glow.w * 6.5 / (1.0 + 15.0 * dot(b, b)) * exp(-1.3 * Cloud(p + b * 0.30, 1.0));
            col += lerp(Spark, 1.0, saturate(inside * 0.30)) * inside * 0.50;
            float cover = 1.0 - exp(-dens * step * 15.0);
            sum += col * cover * through;
            through *= 1.0 - cover;
            if (through < 0.03) break;
        }
    }
    // 판 가장자리에서 잘린 선이 보이지 않게
    float2 edge = saturate((1.0 - abs(i.Tex * 2.0 - 1.0)) * 7.0);
    return float4(sum, 1.0 - through) * i.Color.a * edge.x * edge.y;
}

technique StormCloud
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL MainPS();
    }
}
