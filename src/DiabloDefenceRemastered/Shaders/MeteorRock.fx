// 메테오 돌 3D(2026-12-02 사용자 "메테오 돌을 3D 로, 텍스처도 어울리게" — MeteorRockMesh). 정점 = 등각 공간 (Tx, Ty, Z)(하위 칸 단위, 방 메시와 같음).
// 화면·깊이는 IceShard.fx·RoomMesh.fx 와 같은 식(방 메시가 깊이로 가림, 깊이는 읽기만). 뒷면은 버린다(볼록에 가까운 바위).
// 질감은 그림 대신 바위 자체 좌표(Local — 굴러도 무늬가 붙어 다님)의 3D 잡음:
//  바탕 = 검은 현무암(잡음으로 얼룩·결), 빛 = 왼쪽 위 주광 + 위쪽 불꼬리의 주황 빛 + 가장자리 테,
//  갈라진 틈 = 잡음 등고선 0.5 근처의 가는 줄이 용암처럼 주황·노랑으로 빛남(땅에 가까울수록 = 열 높을수록 밝고 굵게, 살짝 맥동),
//  녹은 자리 = 다른 잡음의 높은 곳이 붉게 달아오름. 빛 곱한 뒤(7층)에 그려 스스로 빛나는 틈이 블룸을 받는다.
// 꼭짓점 Data: x = 세기(나타남·사라짐), y = 열(0..1).
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 ToClip;
float IsoN;
float IsoH16;
float Time;

static const float3 ViewDir = float3(0.6123724, 0.6123724, 0.5);
static const float3 KeyDir = float3(-0.66, 0.16, 0.73);

struct VSIn
{
    float3 Pos : POSITION0;
    float3 Nrm : NORMAL0;
    float2 Data : TEXCOORD0;
    float3 Local : TEXCOORD1;
};

struct VSOut
{
    float4 Position : SV_POSITION;
    float3 Nrm : TEXCOORD0;
    float2 Data : TEXCOORD1;
    float3 Local : TEXCOORD2;
};

VSOut MainVS(VSIn i)
{
    VSOut o;
    float sx = 32.0 * IsoN + 32.0 * (i.Pos.x - i.Pos.y);
    float sy = IsoH16 + 16.0 * (i.Pos.x + i.Pos.y) - 39.1918 * i.Pos.z;
    float dmin = -0.6123724 * (2.0 * IsoN + 2.0) - 3.0;
    float dinv = 1.0 / (0.6123724 * 2.0 + 1.0 - dmin);
    float d = -0.6123724 * (i.Pos.x + i.Pos.y) - 0.5 * i.Pos.z;
    o.Position = mul(float4(sx, sy, saturate((d - dmin) * dinv), 1), ToClip);
    o.Nrm = i.Nrm;
    o.Data = i.Data;
    o.Local = i.Local;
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
float Fbm(float3 p)
{
    return VNoise(p) * 0.55 + VNoise(p * 2.07 + 5.3) * 0.3 + VNoise(p * 4.3 + 11.1) * 0.15;
}

// 용암 빛: 0 = 검붉음 → 1 = 흰 노랑
float3 Lava(float t)
{
    float3 c = lerp(float3(0.45, 0.04, 0.0), float3(1.0, 0.3, 0.03), saturate(t / 0.4));
    c = lerp(c, float3(1.0, 0.62, 0.12), saturate((t - 0.4) / 0.35));
    return lerp(c, float3(1.0, 0.9, 0.6), saturate((t - 0.78) / 0.22));
}

float4 MainPS(VSOut input) : COLOR0
{
    float3 n = normalize(input.Nrm);
    float facing = dot(n, ViewDir);
    clip(facing);
    float alpha = input.Data.x;
    float heat = input.Data.y;
    float3 L = input.Local;

    // 바탕 현무암: 얼룩·결
    float grain = Fbm(L * 3.1);
    float speck = VNoise(L * 11.0);
    float3 basalt = lerp(float3(0.06, 0.05, 0.05), float3(0.16, 0.13, 0.12), grain) * (0.85 + 0.3 * speck);
    // 빛: 주광 + 위(불꼬리)에서 오는 주황 + 가장자리 테
    float ndl = saturate(dot(n, KeyDir));
    float top = saturate(n.z);
    float rim = pow(1.0 - saturate(facing), 3.0);
    float3 lit = basalt * (0.35 + 0.9 * ndl) + float3(0.55, 0.22, 0.06) * top * (0.25 + 0.35 * heat) * basalt * 4.0
               + float3(1.0, 0.45, 0.12) * rim * (0.25 + 0.5 * heat);
    // 갈라진 틈(용암 줄) — 열이 높을수록 굵고 밝음, 살짝 맥동
    // 처음 굵기 0.025~0.065 + 잔 틈 0.6 배는 틈이 바위를 덮어 용암 공처럼 보였다 → 굵은 틈만 가늘게, 잔 틈은 약하게
    float c1 = abs(Fbm(L * 1.8 + 17.0) - 0.5);
    float c2 = abs(VNoise(L * 4.0 + 3.0) - 0.5);
    float width = 0.012 + 0.02 * heat;
    float crack = (1.0 - smoothstep(0.0, width, c1)) + (1.0 - smoothstep(0.0, width * 0.5, c2)) * 0.3;
    float pulse = 0.85 + 0.15 * sin(Time * 7.0 + L.x * 3.0 + L.y * 2.0);
    // 녹은 자리
    float molten = smoothstep(0.74, 0.9, Fbm(L * 1.4 + 31.0)) * heat;
    float glow = saturate(crack) * (0.55 + 0.45 * heat) * pulse + molten * 0.7;
    float3 col = lit * (1.0 - saturate(glow)) + Lava(saturate(glow * (0.6 + 0.5 * heat))) * glow * (1.2 + 0.8 * heat);
    return float4(col * alpha, alpha);
}

technique MeteorRock
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL MainPS();
    }
};
