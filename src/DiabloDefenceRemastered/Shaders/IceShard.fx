// 얼음 결정 3D(2026-12-01 블리자드 조각에서 시작, 2026-12-24 모든 얼음 주문이 같은 재질 — IceShardMesh). 정점 = 등각 공간 (Tx, Ty, Z)(하위 칸 단위, 방 메시와 같음).
// 화면·깊이는 RoomMesh.fx 와 같은 식이라 방 메시(벽·기둥)가 깊이로 조각을 가린다(깊이는 읽기만). 유닛은 바닥 y 버퍼로 가린다 — 결정 발밑보다 앞에 선 몸 뒤로 들어간다.
// 빛 곱한 뒤(7층)에 그리므로 빛은 여기서 직접: 면 법선으로 위쪽 주광 + 시선 반사 + 가장자리 프레넬.
// 두 번 그린다: 먼저 뒷면(BackFaces = 1 — 앞면 너머로 비치는 반대쪽 모서리), 다음 앞면. 볼록한 조각이라 이 순서면 반투명이 맞게 겹친다.
// 재질(2026-12-24 사용자 "얼음 마법들 그래픽 향상"): 푸른 단색 몸은 플라스틱 보석 같았다. 스킬 아이콘처럼 짙은 청록 속·흰 모서리로 바꾼다.
//  속은 화면 사본(SceneTexture)을 면 법선만큼 휘어 비치고, 모서리 거리(Edge)로 깎인 날을 하얗게 긋는다.
//  금·기포는 결정 자체 좌표(Local — 월드 크기 그대로라 작은 조각에 잔무늬가 끓지 않는다)의 3D 잡음.
// 바닥 서리(Frost 기법): 착지·폭발 자리의 돌바닥에 성에가 끼었다가 갈라진 조각부터 녹는다. 빛 곱한 뒤라 사본 밝기를 빛 대신 써서(어두운 곳은 어둡게) 차갑게 밝힌다.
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
float SelfLight;      // 스스로 내는 냉기 빛(날아가는 탄 1, 떨어지는 블리자드 조각은 낮게)
float HasScene;       // 1 = SceneTexture(화면 사본) 있음
float2 RefractUv;     // 굴절 1px 의 화면 UV
float2 Camera, ViewSize;
float Occlude;        // 1 = 바닥 y 버퍼로 가림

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
// 얼음 색: 두꺼운 속 → 몸 → 얇은 곳 → 깎인 날
static const float3 Deep = float3(0.010, 0.050, 0.085), Body = float3(0.050, 0.275, 0.350), Pale = float3(0.560, 0.870, 0.930), Rime = float3(0.880, 0.970, 1.000);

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

// 화면의 이 자리에 보이는 것이 서 있는 바닥 y(월드 px). 없으면 아주 위쪽(가리지 않음).
float FrontY(float2 world)
{
    float4 g = tex2Dlod(GroundSampler, float4((world - Camera) / ViewSize, 0, 0));
    return g.a > 0.5 ? (g.r * 255.0 * 256.0 + g.g * 255.0) / 16.0 - 512.0 + Camera.y : -1e5;
}

struct VSIn
{
    float3 Pos : POSITION0;
    float3 Nrm : NORMAL0;
    float3 Data : TEXCOORD0;   // x = 알파, y = 면마다 밝기 흔들림(−1..1, 2 = 속이 빛나는 핵), z = 꼬리 0 → 끝 1
    float3 Local : TEXCOORD1;  // 결정 자체 좌표(금·기포 잡음)
    float3 Edge : TEXCOORD2;   // 세 모서리까지의 거리(1 = 날 하나의 폭). 한 면을 나눈 안쪽 선은 큰 값이라 보이지 않는다
};

struct VSOut
{
    float4 Position : SV_POSITION;
    float3 Nrm : TEXCOORD0;
    float3 Data : TEXCOORD1;
    float3 Local : TEXCOORD2;
    float3 Edge : TEXCOORD3;
    float2 Screen : TEXCOORD4;
    float3 World : TEXCOORD5;  // xy = 그려지는 자리, z = 바로 아래 바닥 y(월드 px)
};

VSOut MainVS(VSIn i)
{
    VSOut o;
    float tx = i.Pos.x;
    float ty = i.Pos.y;
    float z = i.Pos.z;
    float ground = IsoH16 + 16.0 * (tx + ty);
    float sx = 32.0 * IsoN + 32.0 * (tx - ty);
    float sy = ground - 39.1918 * z;
    float dmin = -0.6123724 * (2.0 * IsoN + 2.0) - 3.0;
    float dinv = 1.0 / (0.6123724 * 2.0 + 1.0 - dmin);
    float d = -0.6123724 * (tx + ty) - 0.5 * z;
    o.Position = mul(float4(sx, sy, saturate((d - dmin) * dinv), 1), ToClip);
    o.Nrm = i.Nrm;
    o.Data = i.Data;
    o.Local = i.Local;
    o.Edge = i.Edge;
    o.Screen = float2(o.Position.x / o.Position.w * 0.5 + 0.5, 0.5 - o.Position.y / o.Position.w * 0.5);
    o.World = float3(sx, sy, ground);
    return o;
}

float4 MainPS(VSOut input) : COLOR0
{
    float3 n = normalize(input.Nrm);
    float facing = dot(n, ViewDir);
    clip(BackFaces > 0.5 ? -facing : facing);
    if (Occlude > 0.5) clip(input.World.z + 4.0 - FrontY(input.World.xy));
    float alpha = input.Data.x, jitter = input.Data.y, along = input.Data.z;

    // 깎인 날: 화면 한 칸보다 가늘어지지 않게 하고, 결정이 작아지면 옅어진다
    float3 step1 = max(fwidth(input.Edge), 1e-4);
    float3 lines = 1.0 - smoothstep(0.35, 1.0 + step1, input.Edge);
    float steepest = max(step1.x, max(step1.y, step1.z));
    float edge = max(lines.x, max(lines.y, lines.z)) / (1.0 + 0.35 * steepest) * (1.0 - 0.8 * smoothstep(1.3, 3.2, steepest));   // 화면에서 한 점보다 좁은 면은 점선으로 끓는다

    if (BackFaces > 0.5)
    {
        // 반대쪽 면: 짙은 속과 그 너머의 모서리
        float a = 0.30 * alpha;
        return float4(Deep * a + Pale * edge * 0.12 * alpha, a);
    }

    float ndl = saturate(dot(n, KeyDir));
    float fresnel = pow(1.0 - saturate(facing), 3.0);
    float3 h = normalize(KeyDir + ViewDir);
    float spec = pow(saturate(dot(n, h)), 34.0);
    float3 L = input.Local;
    float broad = VNoise(L * 0.9 + 7.0);
    float fine = VNoise(L * 3.1);
    // 금: 넓은 잡음의 얇은 등고선. 군데군데만 보여 무늬가 되지 않는다
    float crack = (1.0 - smoothstep(0.0, 0.035 + fwidth(broad), abs(broad - 0.5))) * smoothstep(0.35, 0.65, fine);

    if (jitter > 1.5)
    {
        // 프로즌 오브의 핵: 면마다 명암이 다른 짙은 얼음이고, 가운데에서 나온 빛은 갈라진 틈과 모서리로만 샌다
        float face = Hash3(n * 3.7 + 1.3);
        float heart = pow(saturate(facing), 4.0) * smoothstep(0.40, 0.80, VNoise(normalize(L) * 4.0));
        float3 orb = lerp(Deep, Body * 1.1, saturate(0.18 + 0.95 * ndl + 0.55 * (face - 0.4)));
        orb = lerp(orb, Pale, saturate(1.5 * ndl + 0.5 * face - 0.95));
        orb += Pale * (0.34 * heart + 0.42 * crack + 0.30 * fresnel) + Rime * (0.22 * heart + 0.62 * edge * (0.25 + 0.75 * fine) + 0.6 * spec);
        return float4(orb * alpha, 0.94 * alpha);
    }

    // 면마다 다른 밝기 — 빛을 받는 면과 짙은 면이 나란히 있어야 깎인 덩어리로 읽힌다
    float tone = saturate(0.10 + 0.72 * ndl + 0.17 * jitter + 0.30 * (broad - 0.5));
    float3 ice = lerp(Deep, Body, saturate(tone * 2.0));
    ice = lerp(ice, Pale, saturate(tone * 1.8 - 0.80));
    // 스스로 내는 냉기: 두꺼운 밑동은 짙게 두고 얇아지는 끝으로 갈수록 빛이 비친다
    float thin = along * along;
    ice += SelfLight * (Body * (0.12 + 0.30 * facing * facing) * (0.4 + 1.1 * broad) + Pale * 0.30 * thin * thin * (0.5 + 0.8 * fine));
    if (HasScene > 0.5)
    {
        // 굴절: 면 법선(등각 → 화면 방향)만큼 뒤를 휘어 비침, 면마다 조금 다르게
        float2 bend = float2(n.x - n.y, (n.x + n.y) * 0.5 - n.z * 0.9) * (11.0 + 5.0 * jitter);
        float3 scene = tex2D(SceneSampler, input.Screen + bend * RefractUv).rgb;
        ice = lerp(ice, scene * float3(0.62, 0.95, 1.08) + ice * 0.62, 0.55);
    }
    // 꼬리(밑동)는 기포와 성에로 뿌옇다
    float milk = saturate(smoothstep(0.42, 0.80, fine) * (1.0 - smoothstep(0.05, 0.55, along)) * 0.55 + crack * 0.55);
    ice = lerp(ice, Rime * (0.34 + 0.46 * ndl), milk);
    // 날은 빛을 받는 쪽만 하얗고 군데군데 끊긴다. 모든 모서리가 고르게 빛나면 철사로 엮은 것처럼 보인다
    float glint = edge * saturate(0.10 + 1.05 * ndl + 0.25 * jitter + 0.25 * thin) * (0.22 + 0.95 * smoothstep(0.28, 0.70, fine));
    float3 add = Rime * (glint * 0.95 + spec * (0.35 + 0.65 * fine) * 0.75) + Pale * fresnel * 0.40;
    float a = saturate(0.72 + 0.28 * fresnel + 0.25 * milk + 0.4 * edge) * alpha;
    return float4(ice * a + add * alpha, a);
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

// 성에 무늬: x = 결(0..1), y = 조각마다 다른 값(녹는 차례), z = 조각 사이 틈까지의 거리.
// 바닥에 붙은 좌표(월드 px, 세로 2배)라 서리끼리 겹쳐도 무늬가 이어진다. FrostNova.fx 와 같은 식.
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
    // 조각마다 방향이 다른 깃털: 줄기 하나에서 양옆으로 비스듬히 돋은 잔결
    float a = Hash3(float3(id, 5.0)) * 6.2831853;
    float2 q = float2(dot(to, float2(cos(a), sin(a))), dot(to, float2(-sin(a), cos(a)))) * 21.0;
    float barb = abs(frac((q.y - abs(q.x) * 0.85) / 3.6 + 0.35 * VNoise(float3(p * 0.21, 8.0))) - 0.5) * 2.0;
    float fern = smoothstep(0.45, 0.95, barb) * (1.0 - smoothstep(2.0, 11.0, abs(q.x))) + (1.0 - smoothstep(0.4, 1.5, abs(q.x)));
    float grain = VNoise(float3(p * 0.62, 4.0));
    return float3(saturate(fern * (0.35 + 0.8 * grain)) * 0.75 + 0.35 * smoothstep(0.5, 0.95, grain), Hash3(float3(id, 9.0)), sqrt(next) - sqrt(near));
}

float4 FrostPS(FrostOut i) : COLOR0
{
    float seed = i.Color.r * 61.0;
    float age = i.Color.g;
    float strength = i.Color.a;
    float2 P = i.Tex * 2.0 - 1.0;   // 바닥 원(반지름 1)
    float r = length(P);
    if (r >= 1.0) return float4(0, 0, 0, 0);
    if (Occlude > 0.5 && FrontY(i.World) > i.World.y + 2.0) return float4(0, 0, 0, 0);
    float3 g = FrostGrain(i.World * float2(1, 2));
    // 퍼짐(처음 0.1) → 조각마다 다른 때에 가장자리부터 녹음
    float grow = 1.0 - pow(1.0 - saturate(age / 0.1), 2.0);
    float melt = smoothstep(0.35, 1.0, age);
    float lump = VNoise(float3(P * 2.4, seed)) * 0.6 + VNoise(float3(P * 5.3, seed + 3.0)) * 0.4;
    float field = lump + 0.60 - r * 1.15 - 0.45 * melt * g.y;
    float t0 = 0.95 - 0.55 * grow + 0.55 * melt;
    float mask = smoothstep(t0, t0 + 0.16, field);
    if (mask <= 0.001) return float4(0, 0, 0, 0);
    float seam = 1.0 - smoothstep(0.02, 0.10, g.z);
    float frost = saturate(0.24 + 0.72 * g.x + 0.30 * seam + 0.25 * saturate((field - t0) * 1.6));
    float a = mask * frost * strength * (1.0 - smoothstep(0.8, 1.0, age)) * 0.80;
    // 빛 대신 사본 밝기: 비친 곳만큼 차갑게 밝음(어둠에서 하얗게 뜨지 않게)
    float3 scene = tex2D(SceneSampler, i.Screen).rgb;
    float lum = dot(scene, float3(0.299, 0.587, 0.114));
    float3 col = float3(0.74, 0.93, 1.0) * (lum * 1.9 + 0.045);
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
