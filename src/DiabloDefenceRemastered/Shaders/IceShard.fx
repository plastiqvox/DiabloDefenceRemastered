// 블리자드 얼음 조각 3D(2026-12-01 사용자 "얼음을 3D 로 만들어 떨어뜨리면" — IceShardMesh). 정점 = 등각 공간 (Tx, Ty, Z)(하위 칸 단위, 방 메시와 같음).
// 화면·깊이는 RoomMesh.fx 와 같은 식이라 방 메시(벽·기둥)가 깊이로 조각을 가린다(깊이는 읽기만).
// 빛 곱한 뒤(7층)에 그리므로 빛은 여기서 직접: 면 법선으로 위쪽 주광 + 시선 반사(번쩍임) + 가장자리 프레넬(푸른 야광 테두리).
// 두 번 그린다: 먼저 뒷면(BackFaces = 1 — 속이 비치는 어두운 안쪽), 다음 앞면. 볼록한 조각이라 이 순서면 반투명이 맞게 겹친다.
// 질감(2026-12-02 사용자 "블리자드 얼음에 텍스처"): 단색 몸은 플라스틱 같았다 → 앞면은 화면 사본(SceneTexture)을 면 법선만큼 휘어 비치고(투명한 얼음),
//  결정 자체 좌표(Local — 돌아도 무늬가 붙어 다님)의 3D 잡음으로 속의 하얀 금·뿌연 기포를 그린다. 사본이 없으면(HasScene 0) 예전처럼 냉기 색 몸.
// 바닥 서리(Frost 기법 — 2026-12-02 "떨어졌을 때 지면이 파랗게 되는 게 이질적"): 바닥을 푸르게 물들이던 눈보라 원화 대신, 착지 자리마다 하얀 서리가
//  가시처럼 퍼졌다 녹아 줄어든다. 빛 곱한 뒤라 사본 밝기를 빛 대신 써서(어두운 곳은 어둡게) 차갑게 밝히고, 바닥 y 버퍼로 앞에 선 유닛·벽은 가린다.
#if OPENGL
    #define SV_POSITION POSITION
    #define VS_SHADERMODEL vs_3_0
    #define PS_SHADERMODEL ps_3_0
#else
    #define VS_SHADERMODEL vs_4_0_level_9_3
    #define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 ToClip;      // 월드 px → 클립
float IsoN;           // 하위 칸 수 N
float IsoH16;         // H + 16
float BackFaces;      // 1 = 뒷면만, 0 = 앞면만
float3 BodyColor;     // 얼음 몸 색(냉기 색)
float3 RimColor;      // 가장자리 야광 색
float Glow;           // 덧더하는 야광 세기
float3 GlowColor;     // 속에서 나는 푸른 빛(덧더함 — 아이스볼트 탄처럼)
float HasScene;       // 1 = SceneTexture(화면 사본) 있음
float SpecScale;      // 면 번쩍임 배율(블리자드·글레이셜 1, 푸른 얼음 탄은 낮게 — 큰 면이 빛을 향할 때 결정 전체가 하얗게 번쩍였다, 2026-12-03)
float2 RefractUv;     // 굴절 1px 의 화면 UV
float2 Camera, ViewSize;
float Occlude;        // 1 = 바닥 y 버퍼로 가림(서리)

texture SceneTexture;
sampler2D SceneSampler : register(s1) = sampler_state
{
    Texture = <SceneTexture>;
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

// 등각 카메라 쪽(화면 공식에서 자리가 안 바뀌는 방향 — RoomMesh.fx 패럴랙스 시선과 같음)
static const float3 ViewDir = float3(0.6123724, 0.6123724, 0.5);
// 주광: 화면 왼쪽 위·위에서
static const float3 KeyDir = float3(-0.66, 0.16, 0.73);

// 값 잡음(0..1) — 해시 격자 8점 보간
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

struct VSIn
{
    float3 Pos : POSITION0;
    float3 Nrm : NORMAL0;
    float2 Data : TEXCOORD0;   // x = 알파, y = 면마다 밝기 흔들림(−1..1)
    float3 Local : TEXCOORD1;  // 결정 자체 좌표(질감 잡음)
};

struct VSOut
{
    float4 Position : SV_POSITION;
    float3 Nrm : TEXCOORD0;
    float2 Data : TEXCOORD1;
    float3 Local : TEXCOORD2;
    float2 Screen : TEXCOORD3;
};

VSOut MainVS(VSIn i)
{
    VSOut o;
    float tx = i.Pos.x;
    float ty = i.Pos.y;
    float z = i.Pos.z;
    float sx = 32.0 * IsoN + 32.0 * (tx - ty);
    float sy = IsoH16 + 16.0 * (tx + ty) - 39.1918 * z;
    float dmin = -0.6123724 * (2.0 * IsoN + 2.0) - 3.0;
    float dinv = 1.0 / (0.6123724 * 2.0 + 1.0 - dmin);
    float d = -0.6123724 * (tx + ty) - 0.5 * z;
    o.Position = mul(float4(sx, sy, saturate((d - dmin) * dinv), 1), ToClip);
    o.Nrm = i.Nrm;
    o.Data = i.Data;
    o.Local = i.Local;
    o.Screen = float2(o.Position.x / o.Position.w * 0.5 + 0.5, 0.5 - o.Position.y / o.Position.w * 0.5);
    return o;
}

float4 MainPS(VSOut input) : COLOR0
{
    float3 n = normalize(input.Nrm);
    float facing = dot(n, ViewDir);
    clip(BackFaces > 0.5 ? -facing : facing);
    float alpha = input.Data.x;
    float jitter = input.Data.y;

    if (BackFaces > 0.5)
    {
        // 안쪽 면: 어둡고 짙은 냉기 색 — 앞면 너머로 비치는 두께
        float a = 0.22 * alpha;
        return float4(BodyColor * (0.22 + 0.08 * jitter) * a + GlowColor * (HasScene > 0.5 ? 0.18 : 0.06) * alpha, a);
    }

    float ndl = saturate(dot(n, KeyDir));
    float fresnel = pow(1.0 - saturate(facing), 2.5);
    float3 h = normalize(KeyDir + ViewDir);
    float spec = pow(saturate(dot(n, h)), 60.0);
    if (jitter > 1.5)
    {
        // 회전하는 얼음층 안쪽을 따라 휘는 흰 결, 표면에는 조명 방향을 따르는 반사점.
        float3 q = input.Local;
        float turbulence = VNoise(q * 2.5);
        float band = q.z * 2.1 + turbulence + 0.45 * VNoise(q * 5.0);
        float vein = 1.0 - smoothstep(0.0, 0.18, abs(frac(band) - 0.5));
        float core = pow(saturate(facing), 5.0);
        float3 ice = lerp(float3(0.025, 0.10, 0.32), float3(0.22, 0.74, 1.0), turbulence * 0.62 + ndl * 0.35);
        ice += float3(0.55, 0.85, 1.0) * (0.32 * vein + core * 0.68 + fresnel * 1.3) + spec;
        return float4(ice * alpha, 0.92 * alpha);
    }
    if (HasScene < 0.5)
    {
        float vein = 1.0 - smoothstep(0.0, 0.075, abs(VNoise(input.Local * 2.7) - 0.5));
        float a = (0.72 + 0.25 * fresnel) * alpha;
        float3 ice = lerp(BodyColor * float3(0.32, 0.58, 0.64), float3(0.81, 0.98, 1.0),
                          saturate(0.18 + ndl * 0.74 + jitter * 0.28 + vein * 0.42));
        float3 edge = RimColor * fresnel * Glow * 0.65 + spec * 2.2 * SpecScale + GlowColor * 0.045;
        return float4(ice * a + edge * alpha, a);
    }

    // 속: 금(잡음 등고선 0.5 근처의 얇은 판)·뿌연 기포
    float3 L = input.Local;
    float crack = 1.0 - smoothstep(0.0, 0.045, abs(VNoise(L * 2.3) - 0.5));
    float crack2 = 1.0 - smoothstep(0.0, 0.03, abs(VNoise(L * 4.1 + 31.0) - 0.5));
    float cloud = smoothstep(0.55, 0.9, VNoise(L * 6.0 + 17.0));
    // 굴절: 면 법선(등각 → 화면 방향)만큼 뒤 바닥을 휘어 비침, 면마다 조금 다르게
    // 처음 7px·짙은 냉기색 비침은 푸른 단색 덩이처럼 보였다 → 더 휘고(바닥 줄눈이 꺾여 보이게) 옅은 청백으로
    float2 bend = float2(n.x - n.y, (n.x + n.y) * 0.5 - n.z * 0.9) * (14.0 + 5.0 * jitter);
    float3 scene = tex2D(SceneSampler, input.Screen + bend * RefractUv).rgb;
    float3 through = scene * float3(0.82, 0.93, 1.05) * (1.05 + 0.1 * jitter) + BodyColor * 0.03;   // 차갑게 비침
    float3 white = float3(0.88, 0.94, 1.0) * (0.4 + 0.55 * ndl + 0.1 * jitter);   // 금·기포·모서리는 빛을 흩어 하얗게
    float milk = saturate(crack * 0.65 + crack2 * 0.4 + cloud * 0.35 + fresnel * 0.6);
    float3 body = lerp(through, white, milk);
    float a = saturate(0.85 + 0.15 * fresnel) * alpha;
    float3 add = (GlowColor * (0.05 + 0.03 * jitter) + RimColor * fresnel * Glow * 0.5 + spec * 2.2 * SpecScale) * alpha;
    return float4(body * a + add, a);
}

technique IceShard
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL MainPS();
    }
};

// ── 바닥 서리 ── SpriteBatch 판(바닥 원을 감싼 2R × R). 꼭짓점 색: r = 씨앗, g = 나이(0..1), a = 세기.
float4x4 MatrixTransform;

struct FrostOut
{
    float4 Position : SV_POSITION;
    float4 Color : COLOR0;
    float2 Tex : TEXCOORD0;
    float2 World : TEXCOORD1;
    float2 Screen : TEXCOORD2;
};

FrostOut FrostVS(float4 position : POSITION0, float4 color : COLOR0, float2 uv : TEXCOORD0)
{
    FrostOut o;
    o.World = position.xy;
    o.Position = mul(position, MatrixTransform);
    o.Color = color;
    o.Tex = uv;
    o.Screen = float2(o.Position.x * 0.5 + 0.5, 0.5 - o.Position.y * 0.5);
    return o;
}

float4 FrostPS(FrostOut i) : COLOR0
{
    float seed = i.Color.r * 61.0;
    float age = i.Color.g;
    float strength = i.Color.a;
    float2 P = i.Tex * 2.0 - 1.0;   // 바닥 원(반지름 1)
    float r = length(P);
    if (r >= 1.0) return float4(0, 0, 0, 0);
    if (Occlude > 0.5)
    {
        float4 g = tex2Dlod(GroundSampler, float4((i.World - Camera) / ViewSize, 0, 0));
        if (g.a > 0.5)
        {
            float groundY = (g.r * 255.0 * 256.0 + g.g * 255.0) / 16.0 - 512.0 + Camera.y;
            if (groundY > i.World.y + 2.0) return float4(0, 0, 0, 0);
        }
    }
    // 퍼짐(처음 0.1) → 녹으며 얇은 곳부터 조각나 줄어듦(0.45 부터) → 사라짐
    float grow = 1.0 - pow(1.0 - saturate(age / 0.1), 2.0);
    float melt = smoothstep(0.45, 1.0, age);
    // 모양: 울퉁불퉁한 잡음 덩이(가운데 두꺼움) — 처음 가운데서 뻗는 가시 무늬는 둥근 레이스 받침처럼 보였다
    float lump = VNoise(float3(P * 2.4, seed)) * 0.6 + VNoise(float3(P * 5.3, seed + 3.0)) * 0.4;
    float field = lump + 0.55 - r * 1.15;
    float t0 = 0.95 - 0.5 * grow + 0.6 * melt;
    float mask = smoothstep(t0, t0 + 0.14, field);
    if (mask <= 0.001) return float4(0, 0, 0, 0);
    // 결: 자리마다 방향이 다른 깃털 같은 가는 줄(한 방향으로 길게 늘인 잡음) + 고운 알갱이
    float dirA = VNoise(float3(P * 1.3, seed + 5.0)) * 6.2831853;
    float2 q = float2(dot(P, float2(cos(dirA), sin(dirA))), dot(P, float2(-sin(dirA), cos(dirA))));
    // 결이 굵고 길면(26·4 배) 소용돌이 등고선처럼 보였다 → 가늘고 짧게, 약하게
    float feather = smoothstep(0.55, 0.85, VNoise(float3(q.x * 44.0, q.y * 11.0, seed + 9.0)));
    float grain = smoothstep(0.6, 0.9, VNoise(float3(P * 24.0, seed + 11.0)));
    float frost = saturate(0.42 + feather * 0.3 + grain * 0.35 + saturate((field - t0) * 1.5) * 0.15);
    float a = mask * frost * strength * (1.0 - smoothstep(0.75, 1.0, age)) * 0.65;
    // 빛 대신 사본 밝기: 비친 곳만큼 차갑게 밝음(어둠에서 하얗게 뜨지 않게)
    float3 scene = tex2D(SceneSampler, i.Screen).rgb;
    float lum = dot(scene, float3(0.299, 0.587, 0.114));
    float3 col = float3(0.84, 0.91, 1.0) * (lum * 1.8 + 0.03);
    return float4(col * a, a);
}

technique Frost
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL FrostVS();
        PixelShader = compile PS_SHADERMODEL FrostPS();
    }
};
